namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The oracle's checks of where an ordering places units tied with one another: each finds the lie it is for, and the orderings the seeds play reach the ties they are about
/// </summary>
[TestClass]
public class QueryOracleTies
{
    /// <summary>
    /// A key which compares by half its rank, while two keys are equal only where they are one object
    /// </summary>
    sealed class Halved(int rank) :
        IComparable
    {
        static readonly Halved[] all = [.. Enumerable.Range(0, 40).Select(rank => new Halved(rank))];

        public static IComparable Of(int rank) =>
            all[rank];

        public int CompareTo(object? obj) =>
            (rank / 2).CompareTo(((Halved)obj!).Rank / 2);

        int Rank =>
            rank;
    }

    sealed class Subject :
        IOracleSubject<string>
    {
        public List<string> Items { get; } = [];

        public int Count =>
            Items.Count;

        public Exception? OperationFault =>
            null;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public event PropertyChangedEventHandler? PropertyChanged;

        public IEnumerator<string> GetEnumerator() =>
            Items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public void Insert(int index, params string[] items)
        {
            Items.InsertRange(index, items);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, items, index));
        }

        public void Move(int from, int to)
        {
            var item = Items[from];
            Items.RemoveAt(from);
            Items.Insert(to, item);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, item, to, from));
        }

        public void Reset(string held)
        {
            var count = Items.Count;
            Items.Clear();
            Items.AddRange(held.Select(name => string.Intern(name.ToString())));
            if (Items.Count != count)
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    /// <summary>
    /// A state of a source whose elements are named with their keys, such as <c>a1 b2</c>
    /// </summary>
    static OracleState<string> State(string described)
    {
        var elements = described.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(element => (Name: string.Intern(element[..1]), Key: element[1] - '0')).ToList();
        var contributions = new Dictionary<object, object?>(ReferenceEqualityComparer.Instance);
        var firstOccurrences = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var multiplicity = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < elements.Count; ++i)
        {
            contributions[elements[i].Name] = new OracleKey(elements[i].Key);
            firstOccurrences.TryAdd(elements[i].Name, i);
            multiplicity[elements[i].Name] = multiplicity.GetValueOrDefault(elements[i].Name) + 1;
        }
        return new([.. elements.OrderBy(element => element.Key).Select(element => element.Name)], contributions, [], _ => true, null, multiplicity, firstOccurrences);
    }

    /// <summary>
    /// The checks failed by a subject holding one order, over a source which went through some states, as it does something
    /// </summary>
    static IReadOnlyList<string> Failures(string held, Action<Subject> act, params string[] states) =>
        Failures(new(), held, act, states);

    static IReadOnlyList<string> FailuresThroughReset(string held, string after, params string[] states) =>
        Failures(new(SourceResets: 1), held, subject => subject.Reset(after), states);

    static IReadOnlyList<string> Failures(OracleStep step, string held, Action<Subject> act, params string[] states)
    {
        var subject = new Subject();
        subject.Items.AddRange(held.Select(name => string.Intern(name.ToString())));
        var oracle = new QueryOracle<string>(subject, item => item, keyOrder: Comparer<object?>.Create((x, y) => ((int)((OracleKey)x!).Key!).CompareTo((int)((OracleKey)y!).Key!)));
        oracle.BeginStep(step, State(states[0]));
        foreach (var state in states.Skip(1))
            oracle.Record(State(state));
        act(subject);
        oracle.EndStep();
        return oracle.Failures;
    }

    static void AssertFails(string check, IReadOnlyList<string> failures) =>
        Assert.IsTrue(failures.Any(failure => failure.StartsWith(check + ":", StringComparison.Ordinal)), $"expected {check}, found [{string.Join(" | ", failures)}]");

    static void AssertFindsNothing(IReadOnlyList<string> failures) =>
        Assert.AreEqual(0, failures.Count, string.Join(" | ", failures));

    [TestMethod]
    public void AUnitMovedInFrontOfATieIsWrong()
    {
        AssertFails("announcement: ties", Failures("xwyz", subject => subject.Move(0, 1), "x1 w1 y2 z2", "x2 w1 y2 z2"));
        AssertFindsNothing(Failures("xwyz", subject => subject.Move(0, 3), "x1 w1 y2 z2", "x2 w1 y2 z2"));
    }

    [TestMethod]
    public void AUnitArrivingInFrontOfATieIsWrong()
    {
        AssertFails("announcement: ties", Failures("ab", subject => subject.Insert(1, "x"), "a1 b1", "x1 a1 b1"));
        AssertFindsNothing(Failures("ab", subject => subject.Insert(2, "x"), "a1 b1", "x1 a1 b1"));
    }

    [TestMethod]
    public void UnitsArrivingTogetherOutOfTheSourcesOrderAreWrong()
    {
        AssertFails("announcement: ties", Failures("a", subject => subject.Insert(1, "q", "p"), "a1", "a1 p1 q1"));
        AssertFindsNothing(Failures("a", subject => subject.Insert(1, "p", "q"), "a1", "a1 p1 q1"));
    }

    [TestMethod]
    public void AUnitMovedInFrontOfOneWhoseOwnChangeIsStillToComeIsRight()
    {
        AssertFindsNothing(Failures("xyz", subject => subject.Move(0, 1), "x1 y2 z3", "x2 y2 z3", "x2 y2 z2"));
        AssertFindsNothing(Failures("xwzv", subject =>
        {
            subject.Move(0, 1);
            subject.Move(2, 0);
        }, "x1 w2 z3 v4", "x2 w2 z1 v4"));
    }

    [TestMethod]
    public void AUnitWhichJoinedATieInFrontOfItSilentlyIsWrong()
    {
        AssertFails("rest: ties", Failures("xyz", _ => { }, "x1 y2 z2", "x2 y2 z2"));
        AssertFindsNothing(Failures("yzx", _ => { }, "x3 y2 z2", "x2 y2 z2"));
    }

    [TestMethod]
    public void UnitsWhoseTieAResetRearrangesAreWrong()
    {
        AssertFails("announcement: reset ties", FailuresThroughReset("bac", "abc", "a1 b1 c1", "a1 b1 c1"));
        AssertFindsNothing(FailuresThroughReset("bac", "bac", "a1 b1 c1", "c1 b1 a1"));
    }

    [TestMethod]
    public void UnitsArrivingInAResetInFrontOfATieOrOutOfTheSourcesOrderAreWrong()
    {
        AssertFails("announcement: reset ties", FailuresThroughReset("ba", "bpa", "a1 b1", "p1 a1 b1"));
        AssertFails("announcement: reset ties", FailuresThroughReset("ba", "baqp", "a1 b1", "p1 a1 b1 q1"));
        AssertFindsNothing(FailuresThroughReset("ba", "bapq", "a1 b1", "p1 a1 b1 q1"));
    }

    [TestMethod]
    public void AUnitWhoseKeyChangedAsTheSourceWasResetIsRightOnEitherSideOfItsTie()
    {
        AssertFindsNothing(FailuresThroughReset("bac", "abc", "a1 b1 c3", "a1 b2 c3", "a1 b1 c3"));
        AssertFindsNothing(FailuresThroughReset("bac", "acb", "a1 b1 c1", "a1 b2 c1"));
    }

    [TestMethod]
    public void OccurrencesOfAUnitHeldApartAreWrong()
    {
        AssertFails("handler: together", Failures("ab", subject => subject.Insert(2, "a"), "a1 b1", "a1 b1 a1"));
        AssertFindsNothing(Failures("ab", subject => subject.Insert(1, "a"), "a1 b1", "a1 b1 a1"));
    }

    [TestMethod]
    public void AnOrderingBuiltWithTiesOutOfTheSourcesOrderIsWrong()
    {
        static IReadOnlyList<string> built(string held)
        {
            var subject = new Subject();
            subject.Items.AddRange(held.Select(name => string.Intern(name.ToString())));
            var oracle = new QueryOracle<string>(subject, item => item, keyOrder: Comparer<object?>.Create((x, y) => ((int)((OracleKey)x!).Key!).CompareTo((int)((OracleKey)y!).Key!)));
            oracle.CheckBuilt(State("c2 a1 b1 a1"));
            return oracle.Failures;
        }
        AssertFails("build: ties", built("baac"));
        AssertFails("handler: together", built("abac"));
        AssertFindsNothing(built("aabc"));
    }

    /// <summary>
    /// An ordering by a key which compares equal to another it does not equal announces nothing as an element goes from one to the other, and the oracle takes an announcement of it for one too many
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeToAKeyComparingEqualIsNoChangeToAnOrdering(bool observesElementsDirectly)
    {
        var plan = new OraclePlan(0, OracleOperator.OrderBy, OracleShape.Plain, OracleResult.Element, false, 4, 4, [0, 1, 2, 3], [new(OracleActionKind.Rank, 0, 3), new(OracleActionKind.Rank, 1, 2), new(OracleActionKind.Rank, 0, 2), new(OracleActionKind.Rank, 3, 3)])
        {
            Lambda = scene => (Expression<Func<OracleItem, IComparable>>)(x => Halved.Of(x.Rank)),
            Setup = scene =>
            {
                foreach (var element in scene.Elements)
                    ((OracleItem)element).Rank = 2;
            }
        };
        var verdict = OracleDriver.Play(plan, observesElementsDirectly);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0 && !verdict.Log.Contains('^', StringComparison.Ordinal), $"{verdict}; announced {verdict.Log}");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSeedsHaveElementsJoinTies(bool observesElementsDirectly)
    {
        var joined = 0;
        for (var seed = 1; seed <= 20; ++seed)
            joined += OracleDriver.Play(OracleGenerator.MakePlan(seed, OracleShape.Plain, OracleOperator.OrderBy, OracleResult.Element), observesElementsDirectly).JoinedTies;
        Assert.IsTrue(joined > 20, $"{joined} elements joined a tie, so the oracle hardly checks where they go");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSeedsHaveTiesGoThroughResets(bool observesElementsDirectly)
    {
        var kept = 0;
        for (var seed = 1; seed <= 300; ++seed)
        {
            var verdict = OracleDriver.Play(OracleGenerator.MakePlan(seed, OracleShape.Plain, OracleOperator.OrderBy, OracleResult.Element) with { Lambda = scene => (Expression<Func<OracleItem, IComparable>>)(x => x.Rank / 5) }, observesElementsDirectly);
            Assert.IsFalse(verdict.Failed("announcement: reset ties"), $"seed {seed}: {verdict}");
            kept += verdict.KeptTies;
        }
        Assert.IsTrue(kept > 20, $"{kept} pairs went through a reset, so the oracle hardly checks how they stand after one");
    }
}
