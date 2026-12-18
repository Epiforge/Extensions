namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query let go of while another thread commits a change to it announces that it is disposed of on the thread which let go of it, and nothing of that enters what the other thread has yet to announce
/// </summary>
[TestClass]
public class DisposalAnnouncedDuringACommit
{
    static object Field(object query, string name)
    {
        for (var type = query.GetType(); type is not null; type = type.BaseType)
            if (type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } field)
                return field.GetValue(query)!;
        throw new MissingFieldException(query.GetType().Name, name);
    }

    [TestMethod]
    [DataRow("Where")]
    [DataRow("Select")]
    [DataRow("OrderBy")]
    public void IsAnnouncedByTheThreadDisposing(string kind)
    {
        var observer = ElementObservation.Observer(true);
        var reports = new List<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        };
        var items = new[] { new OwedWorkDoneAsQueriesAreRead.Item("a", 1), new OwedWorkDoneAsQueriesAreRead.Item("b", 5) };
        using var root = observer.ObserveReadOnlyList(new ObservableRangeCollection<OwedWorkDoneAsQueriesAreRead.Item>(items));
        IObservableQuery query = kind switch
        {
            "Where" => root.ObserveWhere(item => item.Rank > 4),
            "Select" => root.ObserveSelect(item => item.Rank),
            _ => root.ObserveOrderBy(item => item.Rank)
        };
        var built = Field(query, "query");
        var access = Field(built, "access");
        var announcing = new List<(string? Name, int Thread)>();
        ((INotifyPropertyChanging)built).PropertyChanging += (_, e) => announcing.Add((e.PropertyName, Environment.CurrentManagedThreadId));
        ((INotifyPropertyChanged)built).PropertyChanged += (_, e) => announcing.Add((e.PropertyName, Environment.CurrentManagedThreadId));
        var changing = new Thread(() => items[0].Rank = 9) { IsBackground = true };
        Monitor.Enter(access);
        (string? Name, int Thread)[] announced;
        try
        {
            changing.Start();
            Assert.IsTrue(SpinWait.SpinUntil(() => (changing.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, 10000), "the thread never came to wait within its commit");
            query.Dispose();
            announced = [.. announcing];
        }
        finally
        {
            Monitor.Exit(access);
        }
        Assert.IsTrue(changing.Join(TimeSpan.FromSeconds(30)), "the thread did not end");
        CollectionAssert.AreEqual(new (string? Name, int Thread)[] { (nameof(IDisposalStatus.IsDisposed), Environment.CurrentManagedThreadId), (nameof(IDisposalStatus.IsDisposed), Environment.CurrentManagedThreadId) }, announced, "the disposal was not announced as it was made");
        Assert.AreEqual(2, announcing.Count(announcement => announcement.Name == nameof(IDisposalStatus.IsDisposed)));
        Assert.AreEqual(0, reports.Count, string.Join(" | ", reports));
    }
}
