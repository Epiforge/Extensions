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
        ThrownOnPurpose? throwsOnRemove;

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
                    if (throwsOnRemove is { } onPurpose)
                        throw onPurpose.Keep(new InvalidOperationException("removing a handler threw"), this);
                    handlers -= value;
                }
            }
        }

        internal void ThrowOnRemove(ThrownOnPurpose? onPurpose)
        {
            lock (this)
                throwsOnRemove = onPurpose;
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
    /// Hands the test the array of units the first take of a change of a shared value by the query specified rents, until disposed of
    /// </summary>
    public sealed class Renting :
        IDisposable
    {
        static readonly FieldInfo seam = library.GetType("Epiforge.Extensions.Expressions.Observable.Query.SharedChangeSeams")!.GetField("Rented", BindingFlags.Static | BindingFlags.NonPublic)!;

        public Renting(object query)
        {
            var taking = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
            seam.SetValue(null, (Action<object, Array, Array>)((taker, units, order) =>
            {
                if (ReferenceEquals(taker, taking))
                    Interlocked.CompareExchange(ref this.units, units, null);
            }));
        }

        Array? units;

        public Array? Units =>
            Volatile.Read(ref units);

        public void Dispose() =>
            seam.SetValue(null, null);
    }

    static void AssertHoldsNothing(Renting renting)
    {
        var units = renting.Units;
        Assert.IsNotNull(units, "no take of a change of the shared value rented anything, so this row does not try what it is for");
        for (var i = 0; i < units.Length; ++i)
            Assert.IsNull(units.GetValue(i), $"once the change had ended, its units still held something at {i}");
    }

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
        using var renting = new Renting(query);
        var removals = 0;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Remove)
                return;
            if (handlerThrows && ++removals == 2)
                throw onPurpose.Keep(new InvalidOperationException("a handler threw part way through the shared change"));
        });
        try
        {
            shared.Rank = 5;
        }
        catch (InvalidOperationException) when (handlerThrows)
        {
        }
        AssertHoldsNothing(renting);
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
        using var renting = new Renting(query);
        shared.Rank = 6;
        AssertHoldsNothing(renting);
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
        using var renting = new Renting(query);
        var replacements = 0;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Replace)
                return;
            if (handlerThrows && ++replacements == 2)
                throw onPurpose.Keep(new InvalidOperationException("a handler threw part way through the shared change"));
        });
        try
        {
            shared.Rank = 5;
        }
        catch (InvalidOperationException) when (handlerThrows)
        {
        }
        AssertHoldsNothing(renting);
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
        using var renting = new Renting(query);
        var replacements = 0;
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Replace)
                return;
            if (++replacements == 1)
                query.Dispose();
        };
        shared.Rank = 6;
        AssertHoldsNothing(renting);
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
        using var renting = new Renting(query);
        var disposed = 0;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        foreach (var partner in partners)
            onPurpose.About(partner);
        using var reported = onPurpose.Expect();
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Replace || Interlocked.Exchange(ref disposed, 1) != 0)
                return;
            query.Dispose();
            foreach (var partner in partners)
                partner.ThrowOnRemove(onPurpose);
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
                partner.ThrowOnRemove(null);
        }
        onPurpose.AssertReported(reported, surfaced, "the change");
        AssertHoldsNothing(renting);
    }
}
