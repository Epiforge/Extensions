namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself, let go of on another thread while one of its consumers' handlers runs, calls no handler of its consumers once that letting go has returned
/// </summary>
[TestClass]
public class DisposalAcrossThreads
{
    public sealed class Item(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public string Label { get; } = label;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// The first of two handlers of an element's change has the query let go of on another thread and waits for that to return; the second handler is not then called
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void NoHandlerIsCalledOnceTheQueryWasLetGoOfOnAnotherThread(string kind)
    {
        var a = new Item("a", 1);
        var b = new Item("b", 2);
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);
        IDisposable query = kind switch
        {
            "where" => source.ObserveWhere(x => x.Rank > 0),
            "select" => source.ObserveSelect(x => x.Rank),
            _ => source.ObserveOrderBy(x => (IComparable)x.Rank)
        };
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
        var notifier = (INotifyCollectionChanged)query;
        var armed = 1;
        var returned = 0;
        var calledAfterReturn = 0;
        using var disposed = new ManualResetEventSlim();
        notifier.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Exchange(ref armed, 0) != 1)
                return;
            var disposer = new Thread(() =>
            {
                query.Dispose();
                Volatile.Write(ref returned, 1);
                disposed.Set();
            }) { IsBackground = true };
            disposer.Start();
            disposed.Wait(TimeSpan.FromSeconds(2));
        };
        notifier.CollectionChanged += (_, _) =>
        {
            if (Volatile.Read(ref returned) == 1)
                Interlocked.Increment(ref calledAfterReturn);
        };
        a.Rank = kind == "where" ? 0 : 3;
        Assert.AreEqual(0, Volatile.Read(ref armed), "the change was not announced, so this row does not try what it is for");
        Assert.IsTrue(disposed.Wait(TimeSpan.FromSeconds(10)), "letting go of the query on another thread did not return");
        Assert.AreEqual(0, Volatile.Read(ref calledAfterReturn), "a handler was called once letting go of the query on another thread had returned");
    }
}
