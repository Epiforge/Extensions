namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Two threads, one having a query over a dictionary announce its fault and the other having a query over that one read it again, neither of which ever waits for what the other holds; the queries are disposed of only once both threads have ended, since a thread which waits for the other would keep the disposal waiting too
/// </summary>
[TestClass]
public class FaultsToldAsTheirReadersReadAgain
{
    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static void AssertNeitherWaitsForTheOther(INotifyPropertyChanging told, string property, INotifyPropertyChanging above, Action tell, Action readAgain)
    {
        var telling = new ManualResetEventSlim();
        var reading = new ManualResetEventSlim();
        var teller = new Thread(() => tell()) { IsBackground = true };
        var reader = new Thread(() =>
        {
            telling.Wait(TimeSpan.FromSeconds(10));
            readAgain();
        }) { IsBackground = true };
        told.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName != property || !ReferenceEquals(Thread.CurrentThread, teller) || telling.IsSet)
                return;
            telling.Set();
            reading.Wait(TimeSpan.FromSeconds(10));
        };
        above.PropertyChanging += (_, _) =>
        {
            if (ReferenceEquals(Thread.CurrentThread, reader))
                reading.Set();
        };
        teller.Start();
        reader.Start();
        var ended = teller.Join(TimeSpan.FromSeconds(15)) & reader.Join(TimeSpan.FromSeconds(5));
        Assert.IsTrue(telling.IsSet && reading.IsSet, "the threads never met");
        Assert.IsTrue(ended, "the two threads waited for each other");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultIsToldAsAConcatenationIsReadAgain(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var dictionary = new ObservableDictionary<int, int> { [1] = 1, [2] = 2 };
        var other = new ObservableRangeCollection<int>([5, 6]);
        var faulting = observer.ObserveReadOnlyDictionary(dictionary).ObserveWhere((key, value) => 10 / value > 0);
        var values = faulting.ObserveToCollection();
        var otherQuery = observer.ObserveReadOnlyList(other);
        var concatenation = values.ObserveConcat(otherQuery);
        var select = concatenation.ObserveSelect(value => value + 1);
        AssertNeitherWaitsForTheOther(values, nameof(IObservableCollectionQuery<>.OperationFault), concatenation, () => dictionary[1] = 0, () => other.Reset([5, 6, 7]));
        CollectionAssert.AreEqual(new[] { 3, 6, 7, 8 }, select.ToArray());
        foreach (var query in new IDisposable[] { select, concatenation, otherQuery, values, faulting })
            query.Dispose();
    }
}
