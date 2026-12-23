namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An observation, and a query whether it observes its elements itself or builds an observation of each, keeps nothing alive which what it reads no longer leads to, though nothing changes afterward
/// </summary>
[TestClass]
public class ObjectsNoLongerReached
{
    /// <summary>
    /// An element which announces every change, holds a reference to another of its kind and a collection of them, counts the handlers it was given, and does what it is told to as a handler is removed from it
    /// </summary>
    public sealed class Linked :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Linked? next;
        int rank;

        public int Added { get; private set; }

        public ObservableRangeCollection<Linked> Items { get; } = [];

        public Linked? Next
        {
            get => next;
            set
            {
                next = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public Action? Removing { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                handlers += value;
                ++Added;
            }
            remove
            {
                handlers -= value;
                Removing?.Invoke();
            }
        }
    }

    internal static Expression<Func<Linked, int>> Guarded(string shape) =>
        shape switch
        {
            "conditional" => linked => linked.Next != null ? linked.Next.Rank : 0,
            "conditional the other way" => linked => linked.Next == null ? 0 : linked.Next.Rank,
            "and" => linked => linked.Next != null && linked.Next.Rank > 0 ? 1 : 0,
            "or" => linked => linked.Next == null || linked.Next.Rank < 1 ? 0 : 1,
            "two deep" => linked => linked.Next != null && linked.Next.Next != null ? linked.Next.Next.Rank : 0,
            "coalesce" => linked => (linked.Next ?? linked).Rank,
            "collection" => linked => linked.Items.Count > 0 ? linked.Items[0].Rank : 0,
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

    internal static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    internal static Linked Reached() =>
        new() { Rank = 1, Next = new() { Rank = 1 } };

    internal static void Reach(Linked from, Linked? to)
    {
        from.Next = to;
        if (to is null)
            from.Items.Clear();
        else
            from.Items.Add(to);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static WeakReference[] ReachAndLeave(Linked subject)
    {
        var reached = Reached();
        Reach(subject, reached);
        Reach(subject, null);
        return [new(reached), new(reached.Next)];
    }

    [TestMethod]
    [DataRow("conditional", true)]
    [DataRow("conditional", false)]
    [DataRow("conditional the other way", true)]
    [DataRow("conditional the other way", false)]
    [DataRow("and", true)]
    [DataRow("and", false)]
    [DataRow("or", true)]
    [DataRow("or", false)]
    [DataRow("two deep", true)]
    [DataRow("coalesce", true)]
    [DataRow("coalesce", false)]
    public void AnObservationKeepsNothingAReferenceNoLongerHolds(string shape, bool direct)
    {
        var subject = new Linked();
        var observer = ExpressionObserverHelpers.Create(direct);
        using var observation = observer.Observe(Guarded(shape), subject);
        var left = ReachAndLeave(subject);
        Collect();
        Assert.IsFalse(left.Any(reference => reference.IsAlive), "an observation kept alive what the reference it reads through no longer held");
        Assert.AreEqual(0, observation.Evaluation.Result);
        var reached = Reached();
        Reach(subject, reached);
        Assert.AreEqual(1, observation.Evaluation.Result, "an observation did not hold what was reached once the operand was entered again");
        (shape is "two deep" ? reached.Next! : reached).Rank = 0;
        Assert.AreEqual(0, observation.Evaluation.Result, "an observation did not follow what was reached once the operand was entered again");
    }

    internal static IDisposable Query(IObservableCollectionQuery<Linked> source, string kind, string shape)
    {
        var read = Guarded(shape);
        switch (kind)
        {
            case "filter":
                return source.ObserveWhere(Expression.Lambda<Func<Linked, bool>>(Expression.GreaterThan(read.Body, Expression.Constant(-1)), read.Parameters));
            case "projection":
                return source.ObserveSelect(read);
            default:
                return source.ObserveOrderBy(Expression.Lambda<Func<Linked, IComparable>>(Expression.Convert(read.Body, typeof(IComparable)), read.Parameters));
        }
    }

    static IEnumerable<object[]> Queries =>
        from kind in new[] { "filter", "projection", "ordering" }
        from shape in new[] { "conditional", "conditional the other way", "and", "or", "two deep", "coalesce", "collection" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { kind, shape, observesElementsDirectly };

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static ObservableRangeCollection<Linked> Three(bool secondReaches) =>
        [new(), secondReaches ? Reached() : new(), new()];

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static WeakReference[] ReachAndRemove(ObservableRangeCollection<Linked> source)
    {
        var removed = source[1];
        Reach(source[0], removed);
        Reach(source[0], null);
        source.RemoveAt(1);
        return [new(removed)];
    }

    static IEnumerable<object[]> QueriesReadingNoCollection =>
        Queries.Where(row => row[1] is not "collection");

    [TestMethod]
    [DynamicData(nameof(QueriesReadingNoCollection))]
    public void AQueryKeepsNoElementRemovedWhichAnotherNoLongerReaches(string kind, string shape, bool observesElementsDirectly)
    {
        var source = Three(true);
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        using var observed = observer.ObserveReadOnlyList(source);
        using var query = Query(observed, kind, shape);
        var removed = ReachAndRemove(source);
        Collect();
        Assert.IsFalse(removed.Any(reference => reference.IsAlive), "a query kept alive an element removed from its source which another of its elements no longer reached");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference[] ReachOnAndRemove(ObservableRangeCollection<Linked> source)
    {
        var removed = source[1];
        var reached = Reached();
        Reach(removed, reached);
        removed.Rank = 3;
        source.RemoveAt(1);
        return [new(removed), new(reached), new(reached.Next)];
    }

    [TestMethod]
    [DynamicData(nameof(Queries))]
    public void AQueryKeepsNothingAnElementRemovedReached(string kind, string shape, bool observesElementsDirectly)
    {
        var source = Three(false);
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        using var observed = observer.ObserveReadOnlyList(source);
        using var query = Query(observed, kind, shape);
        var removed = ReachOnAndRemove(source);
        Collect();
        Assert.IsFalse(removed.Any(reference => reference.IsAlive), "a query kept alive an element removed from its source, or what the element reached");
    }

    [TestMethod]
    public void AnObservationStaysOnWhatAnOperandNotEnteredReadsThroughWhereNothingReplacedIt()
    {
        var reached = Reached();
        var subject = new Linked { Rank = 1, Next = reached };
        var observer = ExpressionObserverHelpers.Create(true);
        using var observation = observer.Observe(linked => linked.Rank > 0 ? linked.Next!.Rank : 0, subject);
        var added = reached.Added;
        for (var i = 0; i < 4; ++i)
        {
            subject.Rank = 0;
            Assert.AreEqual(0, observation.Evaluation.Result);
            subject.Rank = 1;
            Assert.AreEqual(1, observation.Evaluation.Result);
        }
        Assert.AreEqual(added, reached.Added, "an observation let go of, and was attached again to, what nothing had replaced");
    }

    [TestMethod]
    public void AnObservationFollowsWhatAReferenceIsGivenAsItLetsGoOfWhatItHeld()
    {
        var reached = Reached();
        var subject = new Linked { Next = reached };
        var other = new Linked { Rank = 2 };
        var observer = ExpressionObserverHelpers.Create(true);
        using var observation = observer.Observe(linked => linked.Next != null ? linked.Next.Rank : 0, subject);
        reached.Removing = () =>
        {
            reached.Removing = null;
            subject.Next = other;
        };
        subject.Next = null;
        Assert.IsNull(reached.Removing, "the observation did not let go of what the reference held, so this row did not try what it is for");
        Assert.AreEqual(2, observation.Evaluation.Result);
        other.Rank = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, "an observation did not follow what the reference was given while it let go of what it held");
    }

    static Linked Refusing(ThrownOnPurpose onPurpose, int rank)
    {
        var refusing = new Linked { Rank = rank };
        refusing.Removing = () => throw onPurpose.Keep(new InvalidOperationException("the accessor refused"), refusing);
        return refusing;
    }

    static void AssertReported(UnhandledReports.Expectation expected, params Linked[] refusing)
    {
        Assert.AreEqual(refusing.Length, expected.Reports.Count, "what the accessors threw was not reported once for each");
        Assert.IsTrue(expected.Reports.All(report => report.Kind == ObserverFaultKind.EventAccessor), "what an accessor threw was not reported as an accessor's");
        CollectionAssert.AreEquivalent(refusing, expected.Reports.Select(report => report.Subject).ToArray(), "what an accessor threw was not reported with the object it is of");
    }

    [TestMethod]
    [DataRow("conditional")]
    [DataRow("conditional the other way")]
    [DataRow("and")]
    [DataRow("or")]
    [DataRow("two deep")]
    public void AnAccessorWhichThrowsAsAReferenceIsMadeNullIsReportedAndTheChangeGoesOn(string shape)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        var reached = Refusing(onPurpose, 1);
        var further = Refusing(onPurpose, 1);
        reached.Next = further;
        var subject = new Linked { Next = reached };
        var observer = ExpressionObserverHelpers.Create(true);
        using var observation = observer.Observe(Guarded(shape), subject);
        Assert.AreEqual(1, observation.Evaluation.Result);
        var told = 0;
        observation.PropertyChanged += (_, _) => ++told;
        using (var expected = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor))
        {
            subject.Next = null;
            AssertReported(expected, shape is "two deep" ? [reached, further] : [reached]);
        }
        Assert.IsNull(observation.Evaluation.Fault);
        Assert.AreEqual(0, observation.Evaluation.Result);
        Assert.AreEqual(1, told, "the change was not announced once");
        reached.Removing = null;
        further.Removing = null;
        subject.Next = reached;
        Assert.AreEqual(1, observation.Evaluation.Result);
        (shape is "two deep" ? further : reached).Rank = 0;
        Assert.AreEqual(0, observation.Evaluation.Result, "an observation did not follow what an accessor had refused to let go of once it was reached again");
    }

    [TestMethod]
    [DataRow("filter")]
    [DataRow("projection")]
    [DataRow("ordering")]
    public void AQueryReportsAnAccessorWhichThrowsAsAReferenceIsMadeNullAndTheChangeGoesOn(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        var reached = Refusing(onPurpose, 5);
        var source = new ObservableRangeCollection<Linked>([new() { Next = reached }, new() { Next = new() { Rank = 1 } }]);
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = false }));
        using var observed = observer.ObserveReadOnlyList(source);
        using var filtered = kind is "filter" ? observed.ObserveWhere(linked => linked.Next != null && linked.Next.Rank > 0) : null;
        using var projected = kind is "projection" ? observed.ObserveSelect(linked => linked.Next != null ? linked.Next.Rank : 0) : null;
        using var ordered = kind is "ordering" ? observed.ObserveOrderBy(linked => linked.Next != null ? linked.Next.Rank : 0) : null;
        using (var expected = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor))
        {
            source[0].Next = null;
            AssertReported(expected, reached);
        }
        reached.Removing = null;
        switch (kind)
        {
            case "filter":
                CollectionAssert.AreEqual(new[] { source[1] }, filtered!.ToArray());
                break;
            case "projection":
                CollectionAssert.AreEqual(new[] { 0, 1 }, projected!.ToArray());
                break;
            default:
                CollectionAssert.AreEqual(new[] { source[0], source[1] }, ordered!.ToArray());
                break;
        }
    }
}
