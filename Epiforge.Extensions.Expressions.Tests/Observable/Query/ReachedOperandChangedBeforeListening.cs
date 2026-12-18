namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element whose change leads its evaluation to read a member it did not read before, which another thread changes after it is read and before it is listened to, has only the result read again once it is listened to committed and announced, never the one read before
/// </summary>
[TestClass]
public class ReachedOperandChangedBeforeListening
{
    public sealed class Gated(bool open, int value) :
        INotifyPropertyChanged
    {
        bool isOpen = open;
        int held = value;

        public bool Open
        {
            get => Volatile.Read(ref isOpen);
            set
            {
                Volatile.Write(ref isOpen, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Open)));
            }
        }

        public int Value
        {
            get => Volatile.Read(ref held);
            set
            {
                Volatile.Write(ref held, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    [DataRow("where", "")]
    [DataRow("select", "Replace [-1]>[2]")]
    [DataRow("orderBy", "")]
    public void AMemberReachedAnewAndChangedOnAnotherThreadBeforeItIsListenedToAnnouncesOnlyTheResultReadOnceListened(string kind, string expected)
    {
        var patience = TimeSpan.FromSeconds(10);
        var gated = new Gated(false, kind == "orderBy" ? 10 : 1);
        var source = new ObservableRangeCollection<Gated>(kind == "orderBy" ? [gated, new Gated(true, 5)] : [gated]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var log = new List<string>();
        IDisposable query;
        if (kind == "orderBy")
        {
            var ordering = sourceQuery.ObserveOrderBy(g => g.Open ? g.Value : -1);
            ordering.CollectionChanged += (_, e) => log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex}");
            query = ordering;
        }
        else if (kind == "select")
        {
            var projection = sourceQuery.ObserveSelect(g => g.Open ? g.Value : -1);
            projection.CollectionChanged += (_, e) => log.Add($"{e.Action} [{string.Join(",", e.OldItems?.Cast<int>() ?? [])}]>[{string.Join(",", e.NewItems?.Cast<int>() ?? [])}]");
            query = projection;
        }
        else
        {
            var filter = sourceQuery.ObserveWhere(g => g.Open && g.Value > 0);
            filter.CollectionChanged += (_, e) => log.Add($"{e.Action} [{e.OldItems?.Count ?? 0}]>[{e.NewItems?.Count ?? 0}]");
            query = filter;
        }
        using (query)
        {
            if (kind == "orderBy")
                OrderingObservedDirectly.AssertObserves(query, true);
            else
                ElementObservation.AssertObserves(query, true);
            var changedBeforeListening = 0;
            var seam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("EvaluatedBeforeListening", BindingFlags.Static | BindingFlags.NonPublic)!;
            seam.SetValue(null, new Action<object?>(_ =>
            {
                if (gated.Open && Interlocked.Exchange(ref changedBeforeListening, 1) == 0)
                    Assert.IsTrue(Task.Run(() => gated.Value = kind == "select" ? 2 : 0).Wait(patience), "the change on the other thread did not end");
            }));
            try
            {
                gated.Open = true;
            }
            finally
            {
                seam.SetValue(null, null);
            }
            Assert.AreEqual(1, Volatile.Read(ref changedBeforeListening), "the reached member was never changed before it was listened to");
            Assert.AreEqual(expected, string.Join(" ", log), "a result read before the reached member was listened to was announced");
        }
    }
}
