namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a change of a shared value which moves several places or occurrences, taken by a filter or a projection observing its elements itself, leaves in the arrays it rented once it has ended: nothing, wherever the change joined places, threw part way or was left as its query was disposed
/// </summary>
[TestClass]
public class SharedChangeTeardown
{
    static readonly Assembly library = typeof(ExpressionObserverOptions).Assembly;

    /// <summary>
    /// What an element reaches beyond itself for, which can be made to throw as a handler is removed from it
    /// </summary>
    public sealed class Severing :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        bool throwsOnRemove;

        public int Value { get; } = 1;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                {
                    if (throwsOnRemove)
                        throw new InvalidOperationException("removing a handler threw");
                    handlers -= value;
                }
            }
        }

        public void ThrowOnRemove(bool throws)
        {
            lock (this)
                throwsOnRemove = throws;
        }
    }

    /// <summary>
    /// An element which reaches a partner
    /// </summary>
    public sealed class Partnered(int rank, Severing partner) :
        INotifyPropertyChanged
    {
        public Severing Partner { get; } = partner;

        public int Rank { get; } = rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    /// <summary>
    /// The arrays the calling thread's innermost change of a shared value rented, by name, for the query type specified
    /// </summary>
    static Dictionary<string, Array> RentedByTake(Type query, params string[] names)
    {
        var take = query.GetField("currentTake", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
        Assert.IsNotNull(take, "no change of the shared value was being taken where its arrays were to be read");
        var rented = new Dictionary<string, Array>();
        foreach (var name in names)
            rented[name] = (Array)take.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(take)!;
        return rented;
    }

    static void AssertHoldNothing(Dictionary<string, Array>? rented)
    {
        Assert.IsNotNull(rented, "the change's arrays were never read while it was taken");
        foreach (var (name, array) in rented)
        {
            var type = array.GetType().GetElementType()!;
            var nothing = type.IsValueType ? Activator.CreateInstance(type) : null;
            for (var i = 0; i < array.Length; ++i)
                Assert.AreEqual(nothing, array.GetValue(i), $"once the change had ended, {name} still held something at {i}");
        }
    }

    static Type WhereQuery<TElement>() =>
        library.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableCollectionElementWhereQuery`1")!.MakeGenericType(typeof(TElement));

    static Type SelectQuery<TElement, TResult>() =>
        library.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableCollectionElementSelectQuery`2")!.MakeGenericType(typeof(TElement), typeof(TResult));

    static SharedChangeRuns.Counted[] Ranked(int count, Func<int, int> rank)
    {
        var elements = new SharedChangeRuns.Counted[count];
        for (var i = 0; i < count; ++i)
            elements[i] = new SharedChangeRuns.Counted($"e{i}", rank(i));
        return elements;
    }

    /// <summary>
    /// A filter's change of a shared value which moves some places, gives others faults, and whose handler throws part way through announcing it, leaves nothing in what it rented
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFiltersSharedChangeWhichJoinsSomePlacesAndThrowsPartWayLeavesNothingInWhatItRented(bool handlerThrows)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = Ranked(40, i => i % 5 == 0 ? 0 : i % 3 == 0 ? 1 : 10);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(counted => 10 / counted.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, true);
        Dictionary<string, Array>? rented = null;
        var removals = 0;
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Remove)
                return;
            rented ??= RentedByTake(WhereQuery<SharedChangeRuns.Counted>(), "Changes", "Faults");
            if (handlerThrows && ++removals == 2)
                throw new InvalidOperationException("a handler threw part way through the shared change");
        };
        try
        {
            shared.Rank = 5;
        }
        catch (InvalidOperationException) when (handlerThrows)
        {
        }
        AssertHoldNothing(rented);
    }

    /// <summary>
    /// A filter's change of a shared value whose predicate reads a member of its element in an operand not always evaluated, which moves a few places and leaves the rest as they were, leaves nothing in what it rented
    /// </summary>
    [TestMethod]
    public void AFiltersSharedChangeWhichLeavesMostPlacesAsTheyWereLeavesNothingInWhatItRented()
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = new SelfAnnouncingElements.Echoing[40];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = new SelfAnnouncingElements.Echoing(i % 10 == 0 ? 5 : 10) { Other = 1 };
        var source = new ObservableRangeCollection<SelfAnnouncingElements.Echoing>(elements);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(echoing => echoing.Rank > shared.Rank && echoing.Other > 0);
        ElementObservation.AssertObserves(query, true);
        Dictionary<string, Array>? rented = null;
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Remove)
                rented ??= RentedByTake(WhereQuery<SelfAnnouncingElements.Echoing>(), "Changes", "Faults");
        };
        shared.Rank = 6;
        AssertHoldNothing(rented);
        CollectionAssert.AreEqual(elements.Where(echoing => echoing.Rank > shared.Rank && echoing.Other > 0).ToList(), query.ToList(), "the filter does not hold what its source does");
    }

    /// <summary>
    /// A projection's change of a shared value which moves several occurrences, gives others faults, and whose handler throws part way through announcing it, leaves nothing in what it rented
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionsSharedChangeWhichJoinsSomeOccurrencesAndThrowsPartWayLeavesNothingInWhatItRented(bool handlerThrows)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = Ranked(40, i => i % 5 == 0 ? 0 : i % 3 == 0 ? 1 : 10);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(counted => $"{counted.Label}:{(10 / counted.Rank > shared.Rank ? 1 : 0)}");
        ElementObservation.AssertObserves(query, true);
        Dictionary<string, Array>? rented = null;
        var replacements = 0;
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Replace)
                return;
            rented ??= RentedByTake(SelectQuery<SharedChangeRuns.Counted, string>(), "Changes", "ComparingThrew", "Faults", "Results");
            if (handlerThrows && ++replacements == 2)
                throw new InvalidOperationException("a handler threw part way through the shared change");
        };
        try
        {
            shared.Rank = 5;
        }
        catch (InvalidOperationException) when (handlerThrows)
        {
        }
        AssertHoldNothing(rented);
    }

    /// <summary>
    /// A projection's change of a shared value which moves several occurrences, whose handler disposes the projection as the first of them is announced, leaves nothing in what it rented, the occurrences it never committed included
    /// </summary>
    [TestMethod]
    public void AProjectionsSharedChangeLeftAsAHandlerDisposesTheProjectionLeavesNothingInWhatItRented()
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = Ranked(40, i => i % 2 == 0 ? 5 : 10);
        var source = new ObservableRangeCollection<SharedChangeRuns.Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelect(counted => $"{counted.Label}:{(counted.Rank > shared.Rank ? 1 : 0)}");
        ElementObservation.AssertObserves(query, true);
        Dictionary<string, Array>? rented = null;
        var replacements = 0;
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Replace)
                return;
            ++replacements;
            if (rented is null)
            {
                rented = RentedByTake(SelectQuery<SharedChangeRuns.Counted, string>(), "Changes", "ComparingThrew", "Faults", "Results");
                query.Dispose();
            }
        };
        shared.Rank = 6;
        AssertHoldNothing(rented);
        Assert.IsTrue(replacements < 20, "the projection announced every occurrence the change moved, so none was left uncommitted");
    }

    /// <summary>
    /// A projection's change of a shared value which has its occurrences reach beyond their elements, left as a handler disposes the projection, where letting go of what was built for an occurrence never committed throws, leaves nothing in what it rented
    /// </summary>
    [TestMethod]
    public void AProjectionsSharedChangeWhereLettingGoOfWhatWasBuiltThrowsLeavesNothingInWhatItRented()
    {
        var shared = new ElementChangeClaims.Claimed(20);
        var partners = new Severing[8];
        var elements = new Partnered[partners.Length];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = new Partnered(10, partners[i] = new Severing());
        var source = new ObservableRangeCollection<Partnered>(elements);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelect(partnered => partnered.Rank > shared.Rank ? partnered.Partner.Value : -1);
        ElementObservation.AssertObserves(query, true);
        Dictionary<string, Array>? rented = null;
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Replace || rented is not null)
                return;
            rented = RentedByTake(SelectQuery<Partnered, int>(), "Changes");
            query.Dispose();
            foreach (var partner in partners)
                partner.ThrowOnRemove(true);
        };
        Exception? surfaced = null;
        try
        {
            shared.Rank = 5;
        }
        catch (Exception ex)
        {
            surfaced = ex;
        }
        finally
        {
            foreach (var partner in partners)
                partner.ThrowOnRemove(false);
        }
        var removing = surfaced;
        while (removing is not null && removing.Message != "removing a handler threw")
            removing = removing.InnerException;
        Assert.IsNotNull(removing, $"letting go of what was built for an occurrence never committed did not throw as the change ended; what surfaced was {surfaced?.ToString() ?? "nothing"}");
        AssertHoldNothing(rented);
    }
}
