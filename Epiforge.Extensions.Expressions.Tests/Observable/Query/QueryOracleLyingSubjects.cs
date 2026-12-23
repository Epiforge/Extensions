namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The oracle against subjects which lie in one way each: it names the check each lie fails, and finds nothing wrong with a subject which tells the truth
/// </summary>
[TestClass]
public class QueryOracleLyingSubjects
{
    /// <summary>
    /// An element, compared by reference unless made with an identity, and a made value which records its disposal and any read after it
    /// </summary>
    public sealed class Thing(string name, int identity = 0)
    {
        bool disposed;

        public bool IsDisposed =>
            disposed;

        public int Identity { get; } = identity;

        public string Name { get; } = name;

        public bool ReadAfterDisposal { get; private set; }

        public void Dispose() =>
            disposed = true;

        public override bool Equals(object? obj) =>
            Identity != 0 ? obj is Thing other && other.Identity == Identity : ReferenceEquals(this, obj);

        public override int GetHashCode() =>
            Identity != 0 ? Identity : RuntimeHelpers.GetHashCode(this);

        public string Read()
        {
            if (disposed)
                ReadAfterDisposal = true;
            return Name;
        }

        public override string ToString() =>
            Name;
    }

    /// <summary>
    /// A subject whose contents, count, fault and notifications the test sets one by one
    /// </summary>
    sealed class Subject<T> :
        IOracleSubject<T>
    {
        public int? CountOverride { get; set; }

        public Exception? Fault { get; set; }

        public List<T> Items { get; } = [];

        public int Count =>
            CountOverride ?? Items.Count;

        public Exception? OperationFault =>
            Fault;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Add(T item, int index)
        {
            Items.Insert(index, item);
            Notice(nameof(Count));
            Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item, index));
        }

        public IEnumerator<T> GetEnumerator() =>
            Items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public void Notice(string propertyName) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        public void Raise(NotifyCollectionChangedEventArgs e) =>
            CollectionChanged?.Invoke(this, e);

        public void Remove(int index)
        {
            var item = Items[index];
            Items.RemoveAt(index);
            Notice(nameof(Count));
            Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item, index));
        }

        public void Replace(int index, T item)
        {
            var old = Items[index];
            Items[index] = item;
            Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, item, old, index));
        }
    }

    static readonly Thing a = new("a");
    static readonly Thing b = new("b");
    static readonly Thing c = new("c");
    static readonly Thing[] universe = [a, b, c];

    /// <summary>
    /// What a filter over the universe is owed holding the specified elements, in order, with the specified elements faulted
    /// </summary>
    static OracleState<Thing> Filter(Thing[] held, params Thing[] faulted)
    {
        var contributions = new Dictionary<object, object?>(ReferenceEqualityComparer.Instance);
        foreach (var thing in universe.Concat(held))
            contributions[thing] = held.Contains(thing) ? thing : null;
        return new OracleState<Thing>(held, contributions, faulted);
    }

    /// <summary>
    /// What a plain projection is owed holding the specified results, its occurrences numbered from zero in source order unless numbered otherwise
    /// </summary>
    static OracleState<string> Projection(string[] results, int[]? numbers = null)
    {
        var contributions = new Dictionary<object, object?>();
        for (var i = 0; i < results.Length; ++i)
            contributions[numbers?[i] ?? i] = results[i];
        return new OracleState<string>(results, contributions, []);
    }

    static (Subject<Thing> Subject, QueryOracle<Thing> Oracle) Filtering(params Thing[] held)
    {
        var subject = new Subject<Thing>();
        subject.Items.AddRange(held);
        return (subject, new QueryOracle<Thing>(subject, thing => thing, isDisposed: thing => thing.IsDisposed, anyReadAfterDisposal: () => universe.Any(thing => thing.ReadAfterDisposal)));
    }

    static void AssertFailed<T>(QueryOracle<T> oracle, string check)
        where T : notnull =>
        Assert.IsTrue(oracle.Failures.Any(failure => failure.StartsWith(check + ":", StringComparison.Ordinal)), $"expected {check}; failed: {string.Join(" | ", oracle.Failures)}");

    [TestMethod]
    public void ASubjectTellingTheTruthFailsNothing()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Add(b, 1);
        oracle.EndStep();
        oracle.BeginStep(new(), Filter([a, b]));
        oracle.Record(Filter([b]));
        subject.Remove(0);
        oracle.EndStep();
        Assert.AreEqual(0, oracle.Failures.Count, string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void AnAnnouncementAtTheWrongIndexIsInvalid()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Items.Add(b);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, b, 3));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: valid");
    }

    [TestMethod]
    public void AChangeMissedWithConsistentAnnouncementsIsAWrongState()
    {
        var (_, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        oracle.EndStep();
        AssertFailed(oracle, "rest: state");
        Assert.IsFalse(oracle.Failures.Any(failure => failure.StartsWith("announcement", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void AUnitAnnouncedTwiceForOneChangeIsTooMany()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Add(b, 1);
        subject.Remove(1);
        subject.Add(b, 1);
        oracle.EndStep();
        AssertFailed(oracle, "announcement: touches");
    }

    [TestMethod]
    public void AReplaceOfAnEqualResultChangesNothing()
    {
        var subject = new Subject<string>();
        subject.Items.Add("x");
        var oracle = new QueryOracle<string>(subject, null);
        oracle.BeginStep(new(), Projection(["x"]));
        oracle.Record(Projection(["x"]));
        subject.Replace(0, "x");
        oracle.EndStep();
        AssertFailed(oracle, "announcement: nothing changed");
    }

    [TestMethod]
    public void EveryChangeAnnouncedAsAResetIsNotAllowed()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Items.Add(b);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: reset");
        Assert.AreEqual(1, oracle.Failures.Count, string.Join(" | ", oracle.Failures));
    }

    /// <summary>
    /// A replacement the source announced with no index allows one Reset, and a second in the same step is needless
    /// </summary>
    [TestMethod]
    public void AReplacementWithNoIndexAllowsOneResetAndNoMore()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([b]));
        oracle.NoteIndexlessSourceChange();
        subject.Items.Clear();
        subject.Items.Add(b);
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        Assert.AreEqual(0, oracle.Failures.Count, string.Join(" | ", oracle.Failures));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: reset");
        Assert.AreEqual(1, oracle.Failures.Count, string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void AnAllowedResetShowingAStateRecordedEarlierInTheStepIsRight()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(SourceResets: 1), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        subject.Items.Add(b);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, b, 1));
        oracle.EndStep();
        Assert.AreEqual(0, oracle.Failures.Count, string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void AWrongStateBehindAnAllowedResetIsWrong()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(SourceResets: 1), Filter([a]));
        oracle.Record(Filter([b, c]));
        subject.Items.Clear();
        subject.Items.Add(b);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: reset state");
    }

    [TestMethod]
    public void ARecoveryResetWithTheRightStateInAReentrantStepIsAllowed()
    {
        var subject = new Subject<Thing>();
        subject.Items.Add(a);
        var oracle = new QueryOracle<Thing>(subject, thing => thing, recoversWithReset: true);
        oracle.BeginStep(new(ReentrantSourceChange: true), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Items.Add(b);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        oracle.EndStep();
        Assert.AreEqual(0, oracle.Failures.Count, string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void OneFaultForTwoFaultingOccurrencesIsCountedWrong()
    {
        var (subject, oracle) = Filtering();
        oracle.BeginStep(new(), Filter([]));
        oracle.Record(Filter([], a, a));
        subject.Fault = new EvaluationFaultException(a, new InvalidOperationException());
        subject.Notice(nameof(subject.OperationFault));
        oracle.EndStep();
        AssertFailed(oracle, "rest: faults");
    }

    [TestMethod]
    public void AFaultOfAnotherKindThanTheModelsIsWrong()
    {
        var (subject, oracle) = Filtering();
        var state = Filter([]) with { FaultedElements = [new OracleFault(a, OracleFault.KindOf(new DivideByZeroException()))] };
        oracle.BeginStep(new(), Filter([]));
        oracle.Record(state);
        subject.Fault = new EvaluationFaultException(a, new InvalidOperationException());
        subject.Notice(nameof(subject.OperationFault));
        oracle.EndStep();
        AssertFailed(oracle, "rest: fault kind");
        Assert.IsFalse(oracle.Failures.Any(failure => failure.StartsWith("rest: faults", StringComparison.Ordinal)), string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void AMoveToItsOwnIndexIsNothingEvenWhereTheSourceMovedTheUnit()
    {
        var (subject, oracle) = Filtering(a, b);
        oracle.BeginStep(new(PassedOn: [a]), Filter([a, b]));
        oracle.Record(Filter([a, b]));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, a, 0, 0));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: nothing changed");
    }

    [TestMethod]
    public void AResetInAStepWithNoReentrantChangeFromASubjectWhichRecoversWithOneIsNotAllowed()
    {
        var subject = new Subject<Thing>();
        subject.Items.Add(a);
        var oracle = new QueryOracle<Thing>(subject, thing => thing, recoversWithReset: true);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Items.Add(b);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: reset");
    }

    [TestMethod]
    public void AResetInAReentrantStepFromASubjectWhichDoesNotRecoverWithOneIsNotAllowed()
    {
        var subject = new Subject<Thing>();
        subject.Items.Add(a);
        var oracle = new QueryOracle<Thing>(subject, thing => thing, recoversWithReset: false);
        oracle.BeginStep(new(ReentrantSourceChange: true), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Items.Add(b);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: reset");
    }

    [TestMethod]
    public void AnOrderingWithholdingAnElementWhoseKeyFaultsUnderAnotherValueOfAnIgnoredMemberMayReportTheFault()
    {
        var item = new OracleItem("e") { Quiet = 2 };
        var model = new OracleModel<OracleItem>((Expression<Func<OracleItem, IComparable>>)(x => 12 / (x.Quiet - 1)), OracleOperator.OrderBy, OracleObservers.Ignored);
        var previous = OracleWorld.Current;
        OracleWorld.Current = new OracleWorld { Changing = (target, member, e) => model.NoteIgnored() };
        try
        {
            model.Build([item]);
            item.Quiet = 1;
        }
        finally
        {
            OracleWorld.Current = previous;
        }
        var subject = new Subject<OracleItem>();
        subject.Items.Add(item);
        var oracle = new QueryOracle<OracleItem>(subject, held => held, ReferenceEqualityComparer.Instance, keyOrder: model.KeyOrder);
        oracle.BeginStep(new(), model.State<OracleItem>([item], [0]));
        oracle.Record(model.State<OracleItem>([item], [0]));
        subject.Items.Clear();
        subject.Fault = new EvaluationFaultException(item, new DivideByZeroException());
        subject.Notice(nameof(subject.Count));
        subject.Notice(nameof(subject.OperationFault));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item, 0));
        oracle.EndStep();
        Assert.AreEqual(0, oracle.Failures.Count, string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void AProjectionKeepingAnEqualResultForAValueEqualElementIsRight()
    {
        var kept = new OracleValued("kept", 0) { Rank = 5 };
        var arrived = new OracleValued("arrived", 0) { Rank = 5 };
        var model = new OracleModel<OracleItem>((Expression<Func<OracleItem, OracleIdentified<int>>>)(x => OracleIdentified<int>.Of(x, x.Rank)), OracleOperator.Select, OracleObservers.Ignored, true);
        model.Build([arrived]);
        var subject = new Subject<OracleIdentified<int>>();
        subject.Items.Add(OracleIdentified<int>.Of(kept, 5));
        var oracle = new QueryOracle<OracleIdentified<int>>(subject, result => result.Source, model.ResultEquality<OracleIdentified<int>>());
        var state = model.State<OracleIdentified<int>>([arrived], [0]);
        oracle.BeginStep(new(), state);
        oracle.Record(state);
        oracle.EndStep();
        Assert.IsFalse(oracle.Failures.Any(failure => failure.StartsWith("rest: state", StringComparison.Ordinal)), string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void AnInAndOutNoSourceStateGivesIsAGlitch()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a]));
        subject.Add(b, 1);
        subject.Remove(1);
        oracle.EndStep();
        AssertFailed(oracle, "glitch: no source state");
    }

    [TestMethod]
    public void AUnitMovedWithoutAChangeOfItsContributionIsTooMany()
    {
        var (subject, oracle) = Filtering(a, b);
        oracle.BeginStep(new(), Filter([a, b]));
        oracle.Record(Filter([a, b]));
        subject.Items.Reverse();
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, b, 0, 1));
        subject.Items.Reverse();
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, b, 1, 0));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: touches");
    }

    /// <summary>
    /// What an ordering over the universe is owed holding the specified elements, in order, each keyed as specified
    /// </summary>
    static OracleState<Thing> Ordering(Thing[] held, params int[] keys)
    {
        var contributions = new Dictionary<object, object?>(ReferenceEqualityComparer.Instance);
        foreach (var thing in universe)
            contributions[thing] = null;
        for (var i = 0; i < held.Length; ++i)
            contributions[held[i]] = new OracleKey(keys[i]);
        return new OracleState<Thing>(held, contributions, []);
    }

    static (Subject<Thing> Subject, QueryOracle<Thing> Oracle) Ordered(params Thing[] held)
    {
        var subject = new Subject<Thing>();
        subject.Items.AddRange(held);
        return (subject, new QueryOracle<Thing>(subject, thing => thing, ReferenceEqualityComparer.Instance, keyOrder: Comparer<object?>.Create((x, y) => ((int)((OracleKey)x!).Key!).CompareTo((int)((OracleKey)y!).Key!))));
    }

    [TestMethod]
    public void AnOrderingMovingAUnitAmongTiesWithoutAKeyChangeIsTooMany()
    {
        var (subject, oracle) = Ordered(a, b);
        oracle.BeginStep(new(), Ordering([a, b], 1, 1));
        oracle.Record(Ordering([a, b], 1, 1));
        subject.Items.Reverse();
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, b, 0, 1));
        oracle.EndStep();
        AssertFailed(oracle, "announcement: touches");
        Assert.IsFalse(oracle.Failures.Any(failure => failure.StartsWith("glitch", StringComparison.Ordinal)), string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void AnOrderingAnnouncedOutOfKeyOrderIsAGlitch()
    {
        var (subject, oracle) = Ordered(a, b);
        oracle.BeginStep(new(), Ordering([a, b], 1, 3));
        oracle.Record(Ordering([a, b], 2, 3));
        subject.Items.Reverse();
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, b, 0, 1));
        subject.Items.Reverse();
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, b, 1, 0));
        oracle.EndStep();
        AssertFailed(oracle, "glitch: order");
    }

    [TestMethod]
    public void AnEqualResultPublishedAsANewInstanceIsWrong()
    {
        var old = new Thing("v", 7);
        var remade = new Thing("v", 7);
        var subject = new Subject<Thing>();
        subject.Items.Add(old);
        var oracle = new QueryOracle<Thing>(subject, thing => a);
        var state = new OracleState<Thing>([old], new Dictionary<object, object?>(ReferenceEqualityComparer.Instance) { [a] = old }, []);
        oracle.BeginStep(new(), state);
        oracle.Record(state);
        subject.Items[0] = remade;
        oracle.EndStep();
        AssertFailed(oracle, "rest: instance");
    }

    [TestMethod]
    public void ADisposedValueLeftPublishedIsWrong()
    {
        var made = new Thing("made");
        var subject = new Subject<Thing>();
        subject.Items.Add(made);
        var oracle = new QueryOracle<Thing>(subject, thing => thing, isDisposed: thing => thing.IsDisposed);
        var state = new OracleState<Thing>([made], new Dictionary<object, object?>(ReferenceEqualityComparer.Instance) { [made] = made }, []);
        oracle.BeginStep(new(), state);
        oracle.Record(state);
        made.Dispose();
        oracle.EndStep();
        AssertFailed(oracle, "rest: disposed published");
    }

    [TestMethod]
    public void AReplaceAndItsUndoOnAPlainProjectionInAValueStepIsTooMany()
    {
        var subject = new Subject<string>();
        subject.Items.AddRange(["x", "p"]);
        var oracle = new QueryOracle<string>(subject, null);
        oracle.BeginStep(new(), Projection(["x", "p"]));
        oracle.Record(Projection(["x", "q"]));
        subject.Replace(0, "y");
        subject.Replace(0, "x");
        subject.Replace(1, "q");
        oracle.EndStep();
        AssertFailed(oracle, "announcement: touches");
    }

    [TestMethod]
    public void AStateAheadOfItsAnnouncementInAHandlerIsWrongThere()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        oracle.Record(Filter([a, b, c]));
        subject.Items.Add(b);
        subject.Items.Add(c);
        subject.Notice(nameof(subject.Count));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, b, 1));
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, c, 2));
        oracle.EndStep();
        AssertFailed(oracle, "handler: state");
        Assert.IsFalse(oracle.Failures.Any(failure => failure.StartsWith("rest", StringComparison.Ordinal)), string.Join(" | ", oracle.Failures));
    }

    [TestMethod]
    public void ValueEqualInstancesSwappedAreAWrongState()
    {
        var first = new Thing("first", 9);
        var second = new Thing("second", 9);
        var subject = new Subject<Thing>();
        subject.Items.Add(second);
        var oracle = new QueryOracle<Thing>(subject, null, ReferenceEqualityComparer.Instance);
        var state = new OracleState<Thing>([first], new Dictionary<object, object?> { [0] = first }, []);
        oracle.BeginStep(new(), state);
        oracle.Record(state);
        oracle.EndStep();
        AssertFailed(oracle, "rest: state");
    }

    [TestMethod]
    public void ACountUpdatedAfterItsAnnouncementIsWrongInTheHandler()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Items.Add(b);
        subject.CountOverride = 1;
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, b, 1));
        subject.CountOverride = null;
        subject.Notice(nameof(subject.Count));
        oracle.EndStep();
        AssertFailed(oracle, "handler: count");
    }

    [TestMethod]
    public void ACountChangedWithoutANoticeIsWrong()
    {
        var (subject, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a, b]));
        subject.Items.Add(b);
        subject.Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, b, 1));
        oracle.EndStep();
        AssertFailed(oracle, "rest: count notice");
    }

    [TestMethod]
    public void AnInAndOutOfOneOccurrenceHiddenByAnothersChurnIsTooMany()
    {
        var subject = new Subject<string>();
        subject.Items.AddRange(["u0", "v"]);
        var oracle = new QueryOracle<string>(subject, null);
        oracle.BeginStep(new(Arriving: [2]), Projection(["u0", "v"]));
        oracle.Record(Projection(["u0", "v", "n"], [0, 1, 2]));
        oracle.Record(Projection(["u1", "v", "n"], [0, 1, 2]));
        oracle.Record(Projection(["u2", "v", "n"], [0, 1, 2]));
        oracle.Record(Projection(["u3", "v", "n"], [0, 1, 2]));
        subject.Add("n", 2);
        subject.Replace(0, "u3");
        subject.Replace(1, "w");
        subject.Replace(1, "v");
        oracle.EndStep();
        AssertFailed(oracle, "announcement: touches");
    }

    [TestMethod]
    public void ADisposedValueReadAgainIsWrong()
    {
        var held = new Thing("held");
        var (_, oracle) = Filtering(a);
        oracle.BeginStep(new(), Filter([a]));
        oracle.Record(Filter([a]));
        held.Dispose();
        held.Read();
        oracle.EndStep();
        Assert.IsTrue(held.ReadAfterDisposal);
        var subject = new Subject<Thing>();
        var watching = new QueryOracle<Thing>(subject, thing => thing, anyReadAfterDisposal: () => held.ReadAfterDisposal);
        watching.BeginStep(new(), Filter([]));
        watching.Record(Filter([]));
        watching.EndStep();
        AssertFailed(watching, "rest: read after disposal");
    }
}
