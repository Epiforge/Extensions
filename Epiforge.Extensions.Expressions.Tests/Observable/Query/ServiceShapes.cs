namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself, given a lambda which reaches what it reads of an element through a call on a captured service
/// </summary>
[TestClass]
public class ServiceShapes
{
    public sealed class Item(int rank) :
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

        public override string ToString() =>
            $"{rank}";
    }

    public sealed class Held :
        INotifyPropertyChanged
    {
        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class Service
    {
        readonly Dictionary<Item, Held> held = [];

        public int Traversals { get; private set; }

        public IReadOnlyList<int> Traverse(Item item)
        {
            ++Traversals;
            return [item.Rank, item.Rank + 1];
        }

        public Held Query(Item item)
        {
            if (!held.TryGetValue(item, out var found))
            {
                found = new Held { Value = item.Rank };
                held.Add(item, found);
            }
            return found;
        }
    }

    static IObservableCollectionQuery<Item> Source(ObservableRangeCollection<Item> items) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);

    /// <summary>
    /// A call on a captured service, given the element, is observed by the query itself, the service being a pin of the base every unit shares, and an arriving element is evaluated alone
    /// </summary>
    [TestMethod]
    public void ACallOnACapturedServiceGivenTheElementIsObservedByTheQueryItself()
    {
        var service = new Service();
        var a = new Item(1);
        var b = new Item(5);
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => service.Traverse(x));
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("1,2;5,6", string.Join(";", query.Select(traversed => string.Join(",", traversed))));
        var traversals = service.Traversals;
        items.Add(new Item(9));
        Assert.AreEqual("1,2;5,6;9,10", string.Join(";", query.Select(traversed => string.Join(",", traversed))), "the query does not hold what an arriving element gives");
        Assert.AreEqual(traversals + 1, service.Traversals, "the query did not call the service once for the arriving element alone");
        items.Remove(a);
        Assert.AreEqual("5,6;9,10", string.Join(";", query.Select(traversed => string.Join(",", traversed))), "the query does not hold what its source does once an element left");
    }

    /// <summary>
    /// A member read on what a call on a captured service yields for the element is heard as what was yielded announces it, each unit following its own target
    /// </summary>
    [TestMethod]
    public void AMemberReadOnWhatACallOnACapturedServiceYieldsIsHeard()
    {
        var service = new Service();
        var a = new Item(1);
        var b = new Item(5);
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => service.Query(x).Value);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("1,5", string.Join(",", query));
        service.Query(a).Value = 9;
        Assert.AreEqual("9,5", string.Join(",", query), "the query did not hear what the call yielded for the element announce its change");
        service.Query(b).Value = 7;
        Assert.AreEqual("9,7", string.Join(",", query), "the query did not hear another unit's target announce its change");
    }
}
