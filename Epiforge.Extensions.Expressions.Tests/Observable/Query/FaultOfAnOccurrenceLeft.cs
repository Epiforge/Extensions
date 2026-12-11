namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose predicate throws for an element occurring more than once keeps reporting the fault while any occurrence of the element remains, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class FaultOfAnOccurrenceLeft
{
    static IObservableCollectionQuery<WatchedMember> Filter(IObservableCollectionQuery<WatchedMember> sourceQuery, WatchedMember shared) =>
        sourceQuery.ObserveWhere(member => 12 / (member.Rank - shared.Rank) > 1);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOccurrenceRemovedLeavesTheFaultOfAnotherOccurrenceOfItsElement(bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var other = new WatchedMember("other", 1);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { faulting, other, faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filter(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNotNull(query.OperationFault, "the filter did not report the fault of an element whose predicate throws");
        source.RemoveAt(0);
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting the fault of an element one of whose occurrences remains, another having been removed");
        source.RemoveAt(1);
        Assert.IsNull(query.OperationFault, "the filter still reported a fault once no occurrence of the element remained");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOccurrenceReplacedLeavesTheFaultOfAnotherOccurrenceOfItsElement(bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var other = new WatchedMember("other", 1);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { faulting, other, faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filter(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        source[0] = other;
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting the fault of an element one of whose occurrences remains, another having been replaced");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOccurrenceRemovedAfterWhatThePredicateSharesMadeItsElementFaultLeavesTheFaultOfAnotherOccurrence(bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var other = new WatchedMember("other", 1);
        var shared = new WatchedMember("shared", 10);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { faulting, other, faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filter(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNull(query.OperationFault, "the filter reported a fault before any element's predicate threw");
        shared.Rank = 7;
        Assert.IsNotNull(query.OperationFault, "the filter did not report the fault of an element whose predicate came to throw as what it shares changed");
        source.RemoveAt(0);
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting the fault of an element one of whose occurrences remains, another having been removed after what the predicate shares made it throw");
    }

    /// <summary>
    /// What the predicate shares changes, and a handler of the filter's announcement of that change sets it back, so that an element occurring twice faults again from within the change; then one occurrence of it is removed
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOccurrenceRemovedAfterAnAnnouncementSetWhatThePredicateSharesBackLeavesTheFaultOfAnotherOccurrence(bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var leaving = new WatchedMember("leaving", 8);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("a", 3), faulting, leaving, new WatchedMember("b", 2), faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filter(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNotNull(query.OperationFault, "the filter did not report the fault of an element whose predicate throws");
        var armed = true;
        query.CollectionChanged += (_, _) =>
        {
            if (armed)
            {
                armed = false;
                shared.Rank = 7;
            }
        };
        shared.Rank = 10;
        Assert.IsFalse(armed, "the filter announced nothing as what it shares changed, so the handler did not set it back");
        Assert.IsNotNull(query.OperationFault, "the filter did not report the fault of an element whose predicate threw again as a handler set what it shares back");
        source.RemoveAt(1);
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting the fault of an element one of whose occurrences remains, another having been removed after a handler set what the predicate shares back");
    }

    /// <summary>
    /// The first ten operations of the soak's seed 331459, after which both paths reported no fault where an occurrence of an element whose predicate throws remained
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSoaksSeed331459KeepsReportingTheFault(bool observesElementsDirectly)
    {
        WatchedMember m(string name, int rank) =>
            new(name, rank);
        var e1 = m("e1", 1);
        var e2 = m("e2", 2);
        var e5 = m("e5", 3);
        var e10 = m("e10", 3);
        var e19 = m("e19", 8);
        var e21 = m("e21", 9);
        var e22 = m("e22", 4);
        var e24 = m("e24", 3);
        var e25 = m("e25", 7);
        var e28 = m("e28", 2);
        var e29 = m("e29", 2);
        var e32 = m("e32", 3);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { e24, e28, e25, e19, e24, e24, e29, e22, e1, e2, e10, e25, e21 });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filter(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var armed = false;
        query.CollectionChanged += (_, _) =>
        {
            if (armed)
            {
                armed = false;
                shared.Rank = 7;
            }
        };
        source.Move(10, 8);
        source.Insert(6, e28);
        source[1] = e5;
        source[13] = e32;
        armed = true;
        shared.Rank = 10;
        armed = false;
        source.RemoveAt(2);
        Assert.AreEqual(7, shared.Rank, "the handler did not set what the predicate shares back, so the row does not play the seed");
        Assert.AreEqual(1, source.Count(element => element == e25), "the row does not leave one occurrence of the element whose predicate throws");
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting the fault of an element one of whose occurrences remains");
    }

    /// <summary>
    /// An element as the soak makes one: reading its rank reads it first and then does what the next read is to do, and setting it to what it holds raises nothing
    /// </summary>
    public sealed class Soaked(string label, int rank) :
        PropertyChangeNotifier
    {
        Action? onRankRead;
        int rank = rank;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                var value = rank;
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                return value;
            }
            set => SetBackedProperty(ref rank, in value);
        }

        public int RankQuietly =>
            rank;

        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public void ReadQuietlyNext() =>
            Volatile.Write(ref onRankRead, null);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// The shortest plan of the soak's seed 982222, played on one thread as the soak plays it, after the last operation of which the direct path reported no fault where an occurrence of an element whose predicate throws remained: a handler of the filter's announcement and a getter of an element's rank each change that element's rank as an occurrence is removed
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSoaksSeed982222KeepsReportingTheFault(bool observesElementsDirectly)
    {
        var e0 = new Soaked("e0", 8);
        var e1 = new Soaked("e1", 7);
        var e2 = new Soaked("e2", 3);
        var e3 = new Soaked("e3", 6);
        Soaked[] pool = [e0, e1, e2, e3];
        var shared = new Soaked("shared", 11);
        var source = new ObservableRangeCollection<Soaked>(new[] { e3, e3, e1, e0, e3, e1, e0, e0, e0, e3, e1, e0, e3, e2, e1, e1 });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(element => 12 / (element.Rank - shared.Rank) > 1);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Action? armed = null;
        query.CollectionChanged += (_, _) =>
        {
            if (armed is { } act)
            {
                armed = null;
                act();
            }
        };
        string? Inconsistency()
        {
            var expected = new List<string>();
            var faulted = false;
            foreach (var element in source)
            {
                var rank = element.RankQuietly;
                if (rank == shared.RankQuietly)
                    faulted = true;
                else if (12 / (rank - shared.RankQuietly) > 1)
                    expected.Add(element.Label);
            }
            var held = string.Join(",", query.Select(element => element.Label));
            if (held != string.Join(",", expected))
                return $"held {held} where the source makes {string.Join(",", expected)}";
            if ((query.OperationFault is not null) != faulted)
                return faulted ? "reported no fault" : "reported a fault";
            return null;
        }
        var operations = new (string Description, Action Act, bool Quiets)[]
        {
            ("insert e2 at 73", () => source.Insert(73 % (source.Count + 1), e2), true),
            ("insert e1 at 17", () => source.Insert(17 % (source.Count + 1), e1), true),
            ("remove at 90", () => source.RemoveAt(90 % source.Count), true),
            ("insert e3 at 35", () => source.Insert(35 % (source.Count + 1), e3), true),
            ("move 3 to 68", () => source.Move(3 % source.Count, 68 % source.Count), true),
            ("insert e1 at 94", () => source.Insert(94 % (source.Count + 1), e1), true),
            ("remove at 63", () => source.RemoveAt(63 % source.Count), true),
            ("shared.Rank = 3", () => shared.Rank = 3, true),
            ("move 42 to 39", () => source.Move(42 % source.Count, 39 % source.Count), true),
            ("remove at 96", () => source.RemoveAt(96 % source.Count), true),
            ("next announcement sets e2.Rank = 2", () => armed = () => e2.Rank = 2, false),
            ("next read of e2.Rank sets e2.Rank = 3", () => e2.OnNextRankRead(() => e2.Rank = 3), false),
            ("remove at 50", () => source.RemoveAt(50 % source.Count), true),
            ("remove at 68", () => source.RemoveAt(68 % source.Count), true)
        };
        var log = new List<string>();
        string? found = null;
        for (var i = 0; i < operations.Length; ++i)
        {
            var (description, act, quiets) = operations[i];
            try
            {
                act();
            }
            catch (Exception ex)
            {
                log.Add($"{description} threw {ex.GetType().Name}");
            }
            if (quiets)
            {
                armed = null;
                foreach (var element in pool)
                    element.ReadQuietlyNext();
            }
            if (found is null && Inconsistency() is { } inconsistency)
                found = $"after operation {i} ({description}), {inconsistency}";
        }
        Assert.IsNull(found, $"the filter did not hold what LINQ makes of the source: {found}; {string.Join("; ", log)}");
    }

    /// <summary>
    /// What a projection's selector or an ordering's key shares changes, and a handler of the query's announcement of that change sets it back, so that an element occurring twice faults again from within the change; then one occurrence of it is removed, after which the other's fault is still reported
    /// </summary>
    [TestMethod]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    public void AnOccurrenceRemovedAfterAnAnnouncementSetWhatAProjectionOrAnOrderingSharesBackLeavesTheFaultOfAnotherOccurrence(string kind, bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var leaving = new WatchedMember("leaving", 8);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("a", 3), faulting, leaving, new WatchedMember("b", 2), faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IDisposable query;
        Func<Exception?> operationFault;
        if (kind == "select")
        {
            var projected = sourceQuery.ObserveSelect(member => 12 / (member.Rank - shared.Rank));
            query = projected;
            operationFault = () => projected.OperationFault;
        }
        else
        {
            var ordered = sourceQuery.ObserveOrderBy(member => (IComparable)(12 / (member.Rank - shared.Rank)));
            query = ordered;
            operationFault = () => ordered.OperationFault;
        }
        using var disposing = query;
        if (kind == "select")
            ElementObservation.AssertObserves(query, observesElementsDirectly);
        else
            OrderingObservedDirectly.AssertObserves(query, observesElementsDirectly);
        Assert.IsNotNull(operationFault(), "the query did not report the fault of an element whose lambda throws");
        var armed = true;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
        {
            if (armed)
            {
                armed = false;
                shared.Rank = 7;
            }
        };
        shared.Rank = 10;
        Assert.IsFalse(armed, "the query announced nothing as what it shares changed, so the handler did not set it back");
        Assert.IsNotNull(operationFault(), "the query did not report the fault of an element whose lambda threw again as a handler set what it shares back");
        source.RemoveAt(1);
        Assert.IsNotNull(operationFault(), "the query stopped reporting the fault of an element one of whose occurrences remains, another having been removed after a handler set what it shares back");
    }

    /// <summary>
    /// An element with a rank, equal to another by its identifier alone
    /// </summary>
    public sealed class EqualById(string label, int id, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Id { get; } = id;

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

        public override bool Equals(object? obj) =>
            obj is EqualById other && other.Id == Id;

        public override int GetHashCode() =>
            Id;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// Two elements equal but not the same object both fault; the second is removed, and then what the predicate shares changes so that the first no longer faults, after which no fault is reported
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFaultIsWithdrawnForAnElementEqualToOneRemovedOnceItNoLongerFaults(bool observesElementsDirectly)
    {
        var first = new EqualById("first", 1, 7);
        var second = new EqualById("second", 1, 7);
        var other = new EqualById("other", 2, 1);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<EqualById>(new[] { first, other, second });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(element => 12 / (element.Rank - shared.Rank) > 1);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNotNull(query.OperationFault, "the filter did not report the fault of elements whose predicate throws");
        source.RemoveAt(2);
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting the fault of an element which remains, one equal to it having been removed");
        shared.Rank = 10;
        Assert.IsNull(query.OperationFault, $"the filter still reported a fault once no element faulted: {query.OperationFault?.Message}");
    }

    static int FaultsReported(Exception? fault) =>
        fault switch
        {
            null => 0,
            AggregateException aggregate => aggregate.InnerExceptions.Count,
            _ => 1
        };

    /// <summary>
    /// An element occurring three times faults once for each occurrence, and as its occurrences leave one by one, after a handler of the filter's announcement set what the predicate shares back within a change of it, the faults reported step down one by one to none
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheFaultsOfAnElementOccurringThriceStepDownAsItsOccurrencesLeave(bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var leaving = new WatchedMember("leaving", 8);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { faulting, leaving, faulting, new WatchedMember("b", 2), faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filter(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var armed = true;
        query.CollectionChanged += (_, _) =>
        {
            if (armed)
            {
                armed = false;
                shared.Rank = 7;
            }
        };
        shared.Rank = 10;
        Assert.IsFalse(armed, "the filter announced nothing as what it shares changed, so the handler did not set it back");
        var steps = new List<int> { FaultsReported(query.OperationFault) };
        while (source.IndexOf(faulting) is var index and >= 0)
        {
            source.RemoveAt(index);
            steps.Add(FaultsReported(query.OperationFault));
        }
        Assert.AreEqual("3,2,1,0", string.Join(",", steps), "the faults reported did not step down one for each occurrence of the element which left");
    }

    static IObservableCollectionQuery<int> Project(IObservableCollectionQuery<WatchedMember> sourceQuery, WatchedMember shared) =>
        sourceQuery.ObserveSelect(member => 12 / (member.Rank - shared.Rank));

    /// <summary>
    /// What a projection's selector shares changes so that an element occurring twice faults, and then one occurrence of it is removed, after which the other's fault is still reported
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionKeepsTheFaultOfAnotherOccurrenceOnceOneIsRemovedAfterWhatItSharesMadeItsElementFault(bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var other = new WatchedMember("other", 1);
        var shared = new WatchedMember("shared", 10);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { faulting, other, faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Project(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNull(query.OperationFault, "the projection reported a fault before any element's selector threw");
        shared.Rank = 7;
        Assert.IsNotNull(query.OperationFault, "the projection did not report the fault of an element whose selector came to throw as what it shares changed");
        source.RemoveAt(0);
        Assert.IsNotNull(query.OperationFault, "the projection stopped reporting the fault of an element one of whose occurrences remains, another having been removed after what the selector shares made it throw");
        source.RemoveAt(1);
        Assert.IsNull(query.OperationFault, $"the projection still reported a fault once no occurrence of the element remained: {query.OperationFault?.Message}");
    }

    /// <summary>
    /// An element occurring three times faults once for each occurrence in a projection, and as its occurrences leave one by one, after a handler of the projection's announcement set what the selector shares back within a change of it, the faults reported step down one by one to none
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheFaultsOfAnElementOccurringThriceInAProjectionStepDownAsItsOccurrencesLeave(bool observesElementsDirectly)
    {
        var faulting = new WatchedMember("faulting", 7);
        var leaving = new WatchedMember("leaving", 8);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { faulting, leaving, faulting, new WatchedMember("b", 2), faulting });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Project(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var armed = true;
        query.CollectionChanged += (_, _) =>
        {
            if (armed)
            {
                armed = false;
                shared.Rank = 7;
            }
        };
        shared.Rank = 10;
        Assert.IsFalse(armed, "the projection announced nothing as what it shares changed, so the handler did not set it back");
        var steps = new List<int> { FaultsReported(query.OperationFault) };
        while (source.IndexOf(faulting) is var index and >= 0)
        {
            source.RemoveAt(index);
            steps.Add(FaultsReported(query.OperationFault));
        }
        Assert.AreEqual("3,2,1,0", string.Join(",", steps), "the faults reported did not step down one for each occurrence of the element which left");
    }

    /// <summary>
    /// The first ten operations of the soak's seed 331459, played on a projection by the filter's predicate's divisor, after which an occurrence of an element whose selector throws remains
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSoaksSeed331459KeepsReportingTheFaultOfAProjection(bool observesElementsDirectly)
    {
        WatchedMember m(string name, int rank) =>
            new(name, rank);
        var e1 = m("e1", 1);
        var e2 = m("e2", 2);
        var e5 = m("e5", 3);
        var e10 = m("e10", 3);
        var e19 = m("e19", 8);
        var e21 = m("e21", 9);
        var e22 = m("e22", 4);
        var e24 = m("e24", 3);
        var e25 = m("e25", 7);
        var e28 = m("e28", 2);
        var e29 = m("e29", 2);
        var e32 = m("e32", 3);
        var shared = new WatchedMember("shared", 7);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { e24, e28, e25, e19, e24, e24, e29, e22, e1, e2, e10, e25, e21 });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Project(sourceQuery, shared);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var armed = false;
        query.CollectionChanged += (_, _) =>
        {
            if (armed)
            {
                armed = false;
                shared.Rank = 7;
            }
        };
        source.Move(10, 8);
        source.Insert(6, e28);
        source[1] = e5;
        source[13] = e32;
        armed = true;
        shared.Rank = 10;
        armed = false;
        source.RemoveAt(2);
        Assert.AreEqual(7, shared.Rank, "the handler did not set what the selector shares back, so the row does not play the seed");
        Assert.AreEqual(1, source.Count(element => element == e25), "the row does not leave one occurrence of the element whose selector throws");
        Assert.IsNotNull(query.OperationFault, "the projection stopped reporting the fault of an element one of whose occurrences remains");
    }

    /// <summary>
    /// The shortest plan of the soak's seed 982222, played on one thread as the soak plays it, on a projection by the filter's predicate's divisor: a handler of the projection's announcement and a getter of an element's rank each change that element's rank as an occurrence is removed; after each operation the projection reports a fault exactly where an occurrence of an element whose selector throws remains
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSoaksSeed982222KeepsReportingTheFaultOfAProjection(bool observesElementsDirectly)
    {
        var e0 = new Soaked("e0", 8);
        var e1 = new Soaked("e1", 7);
        var e2 = new Soaked("e2", 3);
        var e3 = new Soaked("e3", 6);
        Soaked[] pool = [e0, e1, e2, e3];
        var shared = new Soaked("shared", 11);
        var source = new ObservableRangeCollection<Soaked>(new[] { e3, e3, e1, e0, e3, e1, e0, e0, e0, e3, e1, e0, e3, e2, e1, e1 });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(element => 12 / (element.Rank - shared.Rank));
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Action? armed = null;
        query.CollectionChanged += (_, _) =>
        {
            if (armed is { } act)
            {
                armed = null;
                act();
            }
        };
        string? Inconsistency()
        {
            var faulted = false;
            foreach (var element in source)
                if (element.RankQuietly == shared.RankQuietly)
                    faulted = true;
            if ((query.OperationFault is not null) != faulted)
                return faulted ? "reported no fault" : "reported a fault";
            return null;
        }
        var operations = new (string Description, Action Act, bool Quiets)[]
        {
            ("insert e2 at 73", () => source.Insert(73 % (source.Count + 1), e2), true),
            ("insert e1 at 17", () => source.Insert(17 % (source.Count + 1), e1), true),
            ("remove at 90", () => source.RemoveAt(90 % source.Count), true),
            ("insert e3 at 35", () => source.Insert(35 % (source.Count + 1), e3), true),
            ("move 3 to 68", () => source.Move(3 % source.Count, 68 % source.Count), true),
            ("insert e1 at 94", () => source.Insert(94 % (source.Count + 1), e1), true),
            ("remove at 63", () => source.RemoveAt(63 % source.Count), true),
            ("shared.Rank = 3", () => shared.Rank = 3, true),
            ("move 42 to 39", () => source.Move(42 % source.Count, 39 % source.Count), true),
            ("remove at 96", () => source.RemoveAt(96 % source.Count), true),
            ("next announcement sets e2.Rank = 2", () => armed = () => e2.Rank = 2, false),
            ("next read of e2.Rank sets e2.Rank = 3", () => e2.OnNextRankRead(() => e2.Rank = 3), false),
            ("remove at 50", () => source.RemoveAt(50 % source.Count), true),
            ("remove at 68", () => source.RemoveAt(68 % source.Count), true)
        };
        var log = new List<string>();
        string? found = null;
        for (var i = 0; i < operations.Length; ++i)
        {
            var (description, act, quiets) = operations[i];
            try
            {
                act();
            }
            catch (Exception ex)
            {
                log.Add($"{description} threw {ex.GetType().Name}");
            }
            if (quiets)
            {
                armed = null;
                foreach (var element in pool)
                    element.ReadQuietlyNext();
            }
            if (found is null && Inconsistency() is { } inconsistency)
                found = $"after operation {i} ({description}), {inconsistency}";
        }
        Assert.IsNull(found, $"the projection did not report a fault exactly where an element whose selector throws remained: {found}; {string.Join("; ", log)}");
    }
}
