namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Every occurrence of an element in a filter or a projection observing its elements itself shares the values the element pinned, from the arrival of its first occurrence until its last leaves, including an occurrence which arrives while the element's evaluation throws ahead of what it pinned; one observing each element gives each occurrence an observation of its own, and so what that occurrence pinned
/// </summary>
[TestClass]
public class OccurrencesSharePins
{
    public sealed class Holder
    {
        public int Threshold;
    }

    public sealed class Item :
        INotifyPropertyChanged
    {
        int rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int Weight;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// An element of a value type, each occurrence of which is a copy of its own, reading through to an item
    /// </summary>
    public readonly struct Pair(Item inner)
    {
        public Item Inner { get; } = inner;
    }

    static CollectionObserver Create(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    /// <summary>
    /// Plays the case: an element present with a pinned value faults ahead of it, another occurrence of it arrives, the pinned value is assigned, and the element stops faulting
    /// </summary>
    static (Item Element, Item Other, System.Collections.ObjectModel.ObservableCollection<Item> Source) Play(Holder holder, Action<System.Collections.ObjectModel.ObservableCollection<Item>> observe)
    {
        var element = new Item { Rank = 5, Weight = 9 };
        var other = new Item { Rank = 4, Weight = 1 };
        var source = new System.Collections.ObjectModel.ObservableCollection<Item> { other, element };
        observe(source);
        element.Rank = 3;
        source.Insert(0, element);
        element.Weight = 3;
        holder.Threshold = 3;
        element.Rank = 8;
        return (element, other, source);
    }

    /// <summary>
    /// A projection gives an occurrence which arrived while the element faulted what the element's first occurrence pinned
    /// </summary>
    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AProjectionGivesEveryOccurrenceOfAnElementTheValuesItPinned(bool throughTheElement, bool observesElementsDirectly)
    {
        var holder = new Holder { Threshold = 9 };
        Expression<Func<Item, int>> selector = throughTheElement ? x => 12 / (x.Rank - 3) + x.Weight : x => 12 / (x.Rank - 3) + holder.Threshold;
        var observer = Create(observesElementsDirectly);
        IObservableCollectionQuery<Item>? sourceQuery = null;
        IObservableCollectionQuery<int>? query = null;
        try
        {
            Play(holder, source =>
            {
                sourceQuery = observer.ObserveReadOnlyList(source);
                query = sourceQuery.ObserveSelect(selector);
            });
            CollectionAssert.AreEqual(new[] { 11, throughTheElement ? 13 : 21, 11 }, query!.ToArray(), "an occurrence of the element did not use what the element pinned");
        }
        finally
        {
            query?.Dispose();
            sourceQuery?.Dispose();
        }
    }

    /// <summary>
    /// A filter decides an occurrence which arrived while the element faulted by what the element's first occurrence pinned
    /// </summary>
    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AFilterDecidesEveryOccurrenceOfAnElementByTheValuesItPinned(bool throughTheElement, bool observesElementsDirectly)
    {
        var holder = new Holder { Threshold = 9 };
        Expression<Func<Item, bool>> predicate = throughTheElement ? x => 12 / (x.Rank - 3) + x.Weight > 10 : x => 12 / (x.Rank - 3) + holder.Threshold > 10;
        var observer = Create(observesElementsDirectly);
        IObservableCollectionQuery<Item>? sourceQuery = null;
        IObservableCollectionQuery<Item>? query = null;
        Item? element = null;
        Item? other = null;
        try
        {
            (element, other, _) = Play(holder, source =>
            {
                sourceQuery = observer.ObserveReadOnlyList(source);
                query = sourceQuery.ObserveWhere(predicate);
            });
            CollectionAssert.AreEqual(new[] { element, other, element }, query!.ToArray(), "an occurrence of the element was not decided by what the element pinned");
        }
        finally
        {
            query?.Dispose();
            sourceQuery?.Dispose();
        }
    }

    /// <summary>
    /// A projection and a filter observing each element give an occurrence which arrived while the element faulted what is there to be pinned once it stops, and the element's first occurrence what it pinned before
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryObservingEachElementGivesEachOccurrenceWhatItPinned(bool throughTheElement)
    {
        var holder = new Holder { Threshold = 9 };
        Expression<Func<Item, int>> selector = throughTheElement ? x => 12 / (x.Rank - 3) + x.Weight : x => 12 / (x.Rank - 3) + holder.Threshold;
        Expression<Func<Item, bool>> predicate = throughTheElement ? x => 12 / (x.Rank - 3) + x.Weight > 10 : x => 12 / (x.Rank - 3) + holder.Threshold > 10;
        IObservableCollectionQuery<Item>? sourceQuery = null;
        IObservableCollectionQuery<int>? projection = null;
        IObservableCollectionQuery<Item>? filter = null;
        try
        {
            var (element, other, _) = Play(holder, source =>
            {
                sourceQuery = Create(false).ObserveReadOnlyList(source);
                projection = sourceQuery.ObserveSelect(selector);
                filter = sourceQuery.ObserveWhere(predicate);
            });
            CollectionAssert.AreEqual(new[] { 5, throughTheElement ? 13 : 21, 11 }, projection!.ToArray(), "an occurrence of the element did not use what it pinned");
            CollectionAssert.AreEqual(new[] { other, element }, filter!.ToArray(), "an occurrence of the element was not decided by what it pinned");
        }
        finally
        {
            filter?.Dispose();
            projection?.Dispose();
            sourceQuery?.Dispose();
        }
    }

    /// <summary>
    /// A projection over elements of a value type gives each occurrence what its own copy pinned, a copy being an element of its own however equal to another: a field read through the copy's item is pinned when that copy's evaluation first reads it, so a copy arriving while the item faults ahead of the field pins the field as it is once the item stops faulting, while the copy which read it before keeps what it read
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionGivesEachCopyOfAValueTypeElementWhatThatCopyPinned(bool observesElementsDirectly)
    {
        var element = new Item { Rank = 5, Weight = 9 };
        var other = new Item { Rank = 4, Weight = 1 };
        var source = new System.Collections.ObjectModel.ObservableCollection<Pair> { new(other), new(element) };
        var observer = Create(observesElementsDirectly);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(x => 12 / (x.Inner.Rank - 3) + x.Inner.Weight);
        element.Rank = 3;
        source.Insert(0, new(element));
        element.Weight = 3;
        element.Rank = 8;
        CollectionAssert.AreEqual(new[] { 5, 13, 11 }, query.ToArray(), "a copy did not use what it pinned when its evaluation first read the field");
    }
}
