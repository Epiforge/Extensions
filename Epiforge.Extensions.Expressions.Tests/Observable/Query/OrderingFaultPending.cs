namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Holds an ordering which observes its elements itself to publishing a fault left to be published by an earlier step of a source change as it takes a change of an element's key, though the key is as it was
/// </summary>
[TestClass]
public class OrderingFaultPending
{
    /// <summary>
    /// An element whose key can be made to throw when read, and which can announce a change of its key though the key is as it was
    /// </summary>
    public sealed class Keyed(int key) :
        INotifyPropertyChanged
    {
        public bool IsUnreadable { get; set; }

        public int Key =>
            IsUnreadable ? throw new InvalidOperationException("the key cannot be read") : key;

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Announce()
        {
            Interlocked.MemoryBarrier();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
        }

        public override string ToString() =>
            $"{key}";
    }

    [TestMethod]
    public void AFaultAnEarlierStepOfASourceChangeLeftToBePublishedIsPublishedAsAKeyLeftAsItWasIsTaken()
    {
        var staying = new Keyed(1);
        var faulting = new Keyed(0) { IsUnreadable = true };
        var arriving = new Keyed(2);
        var source = new ObservableRangeCollection<Keyed>(new[] { staying, faulting });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(keyed => (IComparable)keyed.Key);
        Assert.IsNotNull(query.OperationFault);
        var read = false;
        Exception? seen = null;
        query.CollectionChanged += (sender, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Add)
                return;
            staying.Announce();
            seen = query.OperationFault;
            read = true;
        };
        source[1] = arriving;
        Assert.IsTrue(read, "the arrival was never announced");
        Assert.IsNull(seen, "the fault of the element which left was still published once a change of another element's key had been taken");
        Assert.IsNull(query.OperationFault);
        CollectionAssert.AreEqual(new[] { staying, arriving }, query.ToList());
    }
}
