namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose element changes move an element in and out announces each change of its count to a subscriber listening only for the count, while another thread adds and removes a handler of its collection changes
/// </summary>
/// <remarks>
/// Whether anything listens for the collection's changes was read once to make the change and again to announce its count, so that a handler added between the two left the count never announced; the source is large so that the two reads are apart
/// </remarks>
[TestClass]
public class CountOfAFlipWhileAHandlerOfChangesIsAdded
{
    public sealed class Ranked(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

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

    const int elements = 200_000;
    const int flips = 20_000;

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ACountListenerSeesEveryFlipWhileAnotherThreadTogglesAHandlerOfChanges(bool observesElementsDirectly)
    {
        var flipped = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>(Enumerable.Range(0, elements).Select(_ => new Ranked(9)).Prepend(flipped));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        var announced = query.Count;
        ((INotifyPropertyChanged)query).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(query.Count))
                announced = query.Count;
        };
        NotifyCollectionChangedEventHandler handler = (_, _) => { };
        var stop = false;
        var toggles = 0L;
        var toggler = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                ((INotifyCollectionChanged)query).CollectionChanged += handler;
                ((INotifyCollectionChanged)query).CollectionChanged -= handler;
                Interlocked.Increment(ref toggles);
            }
        })
        {
            IsBackground = true
        };
        toggler.Start();
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => Interlocked.Read(ref toggles) > 0, 30_000), "no handler was added or removed before the first flip");
            for (var flip = 0; flip < flips; ++flip)
            {
                flipped.Rank = flip % 2 == 0 ? 0 : 9;
                Assert.AreEqual(query.Count, announced, $"the count flip {flip} left was not announced");
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            toggler.Join();
        }
        Assert.IsTrue(Interlocked.Read(ref toggles) > 0, "no handler was added or removed meanwhile, so this row does not try what it is for");
    }
}
