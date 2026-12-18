namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself, given a lambda whose shared part reads a captured value, makes its base of what the first arrival reads and puts every unit reading the same value on it
/// </summary>
[TestClass]
public class SharedPartsOnTheBase
{
    public sealed class Holder(int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;
        int adds;
        int reads;
        int removes;

        public int Adds =>
            Volatile.Read(ref adds);

        public int Reads =>
            Volatile.Read(ref reads);

        public int Removes =>
            Volatile.Read(ref removes);

        public int Rank
        {
            get
            {
                Interlocked.Increment(ref reads);
                return rank;
            }
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Interlocked.Increment(ref adds);
                handlers += value;
            }
            remove
            {
                Interlocked.Increment(ref removes);
                handlers -= value;
            }
        }
    }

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

        public override string ToString() =>
            Label;
    }

    static IObservableCollectionQuery<Item> Source(ObservableRangeCollection<Item> items) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);

    static int ObservedApart(object query)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var holder = query;
        for (var type = holder.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetField("listener", flags) is { } listenerField && listenerField.GetValue(holder) is { } listener)
                return listener.GetType().GetField("apart", flags)!.GetValue(listener) is System.Collections.ICollection apart ? apart.Count : 0;
            if (type.GetField("query", flags) is { } queryField && queryField.GetValue(holder) is { } inner && !ReferenceEquals(inner, holder))
                return ObservedApart(inner);
        }
        Assert.Fail($"{query.GetType().Name} holds no listener, so this row does not try what it is for");
        return -1;
    }

    /// <summary>
    /// Every unit reading the same captured value through a shared part is on the base, none observed apart
    /// </summary>
    [TestMethod]
    public void UnitsReadingTheSameCapturedValueThroughASharedPartAreOnTheBase()
    {
        var shared = new Holder(2);
        var items = new ObservableRangeCollection<Item>([new Item("a", 1), new Item("b", 5)]);
        using var source = Source(items);
        using var query = source.ObserveWhere(x => x.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("b", string.Join(",", query));
        Assert.AreEqual(0, ObservedApart(query), "a unit reading the same captured value was observed apart");
    }

    /// <summary>
    /// The first arrival makes the base of the shared part it took, which is built once, subscribed to once and never let go of while the base holds it
    /// </summary>
    [TestMethod]
    public void TheFirstArrivalBuildsTheSharedPartOnce()
    {
        var shared = new Holder(2);
        var items = new ObservableRangeCollection<Item>([new Item("a", 1), new Item("b", 5)]);
        using var source = Source(items);
        using var query = source.ObserveWhere(x => x.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual(1, shared.Adds, "the shared part subscribed to the captured value more than once");
        Assert.AreEqual(0, shared.Removes, "the shared part was let go of and built again");
        Assert.AreEqual(1, shared.Reads, "the shared part read the captured value more than once");
        shared.Rank = 0;
        Assert.AreEqual("a,b", string.Join(",", query), "the query did not hear the shared part's change");
    }

    /// <summary>
    /// An element arriving at a base no unit is on, having read a captured value other than the base's, is evaluated with what it read, the base being made again of it
    /// </summary>
    [TestMethod]
    public void AnArrivalReadingAnotherCapturedValueWhereNoUnitIsOnTheBaseIsEvaluatedWithIt()
    {
        var shared = new Holder(2);
        var a = new Item("a", 5);
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveWhere(x => x.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("a", string.Join(",", query));
        items.Remove(a);
        var replaced = new Holder(10);
        shared = replaced;
        items.Add(new Item("b", 5));
        Assert.AreEqual("", string.Join(",", query), "the arrival was evaluated with the shared part of the base's captured value rather than the one it read");
        replaced.Rank = 0;
        Assert.AreEqual("b", string.Join(",", query), "the query did not hear the captured value the base was made again of");
        Assert.AreEqual(0, ObservedApart(query), "the arrival was observed apart rather than made the base");
    }
}
