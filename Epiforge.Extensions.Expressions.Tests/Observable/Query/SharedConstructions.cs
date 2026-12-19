namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A call or construction a lambda makes reading nothing of its element is made once for every element of a query, as the graph's one node for it is shared by every element's observation, so that the elements hold the same instance by either mechanism
/// </summary>
[TestClass]
public class SharedConstructions
{
    public sealed class Marker
    {
    }

    public static class Factory
    {
        public static Marker Make() =>
            new();
    }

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
    }

    static void AssertOneInstance(IReadOnlyList<(int Rank, Marker Marker)> held, string what)
    {
        Assert.AreEqual(3, held.Count);
        Assert.IsTrue(held.All(pair => ReferenceEquals(pair.Marker, held[0].Marker)), $"the elements do not hold the same {what}");
    }

    /// <summary>
    /// A factory call reading nothing of the element gives every element the same instance, as it does as elements change
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true, IgnoreMessage = "waits for the release which shares among a query's elements what a call reading nothing of them returns")]
    public void AFactoryCallReadingNothingGivesEveryElementTheSameInstance(bool useDirectSubscription)
    {
        var items = new ObservableRangeCollection<Item>([new Item(1), new Item(2), new Item(3)]);
        using var source = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription)).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => ValueTuple.Create(x.Rank, Factory.Make()));
        AssertOneInstance(query.ToList(), "instance of a factory call");
        items[1].Rank = 5;
        AssertOneInstance(query.ToList(), "instance of a factory call once an element changed");
    }

    /// <summary>
    /// A construction reading nothing of the element gives every element the same instance, as it does as elements change
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true, IgnoreMessage = "waits for the release which shares among a query's elements what its lambda constructs without reading them")]
    public void AConstructionReadingNothingGivesEveryElementTheSameInstance(bool useDirectSubscription)
    {
        var items = new ObservableRangeCollection<Item>([new Item(1), new Item(2), new Item(3)]);
        using var source = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription)).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => ValueTuple.Create(x.Rank, new Marker()));
        AssertOneInstance(query.ToList(), "construction");
        items[1].Rank = 5;
        AssertOneInstance(query.ToList(), "construction once an element changed");
    }
}
