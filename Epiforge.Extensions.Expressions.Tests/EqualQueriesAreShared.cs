namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class EqualQueriesAreShared
{
    static readonly string[] shared = ["ObserveAll", "ObserveAny", "ObserveAppend", "ObserveAverage", "ObserveCast", "ObserveConcat", "ObserveCount", "ObserveDistinct", "ObserveElementAt", "ObserveElementAtOrDefault", "ObserveFirst", "ObserveFirstOrDefault", "ObserveGroupBy", "ObserveIndividualChanges", "ObserveLast", "ObserveLastOrDefault", "ObserveMax", "ObserveMaxBy", "ObserveMin", "ObserveMinBy", "ObserveOfType", "ObserveOrderBy", "ObservePrepend", "ObserveSelect", "ObserveSelectMany", "ObserveSingle", "ObserveSingleOrDefault", "ObserveSkip", "ObserveSlice", "ObserveSum", "ObserveTake", "ObserveToLookup", "ObserveWhere"];

    static readonly Counted inside = new();
    static int threshold;

    public static int Threshold =>
        threshold;

    readonly IReadOnlyList<int> hundred = [.. Enumerable.Range(0, 100)];
    readonly Meeting meeting = new(4);
    readonly CollectionObserver observer = new();

    static bool HasOne(List<int> numbers, Expression<Func<int, bool>> condition) =>
        numbers.Exists(new(condition.Compile()));

    static bool HasAny(IReadOnlyList<int> all, Expression<Func<int, bool>> condition) =>
        all.Any(condition.Compile());

    static Expression<Func<int, bool>> By(Counted counted)
    {
        var number = Expression.Parameter(typeof(int));
        return Expression.Lambda<Func<int, bool>>(Expression.Call(Expression.Constant(counted), nameof(Counted.IsEven), null, number), number);
    }

    /// <summary>
    /// How often two filters which are asked for one after the other have a lambda evaluated
    /// </summary>
    int Evaluations<T>(IObservableCollectionQuery<T> all, Func<Expression<Func<T, bool>>> make, Action? between = null)
    {
        var before = Counting<T>.Calls;
        using var first = all.ObserveWhere(Counting<T>.In(make()));
        between?.Invoke();
        using var second = all.ObserveWhere(Counting<T>.In(make()));
        CollectionAssert.AreEqual(all.Where(make().Compile()).ToList(), second.ToList());
        return Counting<T>.Calls - before;
    }

    static Expression<Func<int, bool>> Above(int number)
    {
        var parameter = Expression.Parameter(typeof(int));
        return Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(parameter, Expression.Constant(number)), parameter);
    }

    [TestMethod]
    public void SoThatALambdaIsEvaluatedOnceForAll()
    {
        var numbers = new ObservableCollection<int>(Enumerable.Range(0, 100));
        var counted = new Counted();
        using var all = observer.ObserveReadOnlyList(numbers);
        using var first = all.ObserveWhere(By(counted));
        using var second = all.ObserveWhere(By(counted));
        Assert.AreEqual(100, counted.Calls);
        numbers.Add(100);
        Assert.AreEqual(101, counted.Calls);
        CollectionAssert.AreEqual(first.ToList(), second.ToList());
    }

    /// <summary>
    /// C# writes the lambda inside anew each time, as it does the one around it
    /// </summary>
    [TestMethod]
    public void AndSoIsOneInsideAnother()
    {
        using var all = observer.ObserveReadOnlyList(Enumerable.Range(0, 100).ToList());
        IObservableCollectionQuery<int> asked(int limit)
        {
            var body = Above(limit);
            return all.ObserveWhere(Expression.Lambda<Func<int, bool>>(Expression.Call(typeof(EqualQueriesAreShared), nameof(HasAny), null, Expression.Constant(hundred), Expression.Quote(body)), Expression.Parameter(typeof(int))));
        }
        using var first = asked(50);
        using var second = asked(50);
        using var third = asked(200);
        Assert.AreSame(CoreOf(first), CoreOf(second));
        Assert.AreNotSame(CoreOf(first), CoreOf(third));
        Assert.HasCount(100, second);
        Assert.IsEmpty(third);
    }

    /// <summary>
    /// The one inside may read the element which the one around it is given
    /// </summary>
    [TestMethod]
    public void AlsoWhereItReadsTheElement()
    {
        using var all = observer.ObserveReadOnlyList(Enumerable.Range(0, 100).ToList());
        IObservableCollectionQuery<int> above() => all.ObserveWhere(number => HasAny(hundred, other => other > number));
        IObservableCollectionQuery<int> below() => all.ObserveWhere(number => HasAny(hundred, other => other < number));
        using var first = above();
        using var second = above();
        using var third = below();
        Assert.AreSame(CoreOf(first), CoreOf(second));
        Assert.AreNotSame(CoreOf(first), CoreOf(third));
        Assert.AreEqual((0, 1), (second[0], third[0]));
    }

    /// <summary>
    /// Whoever disposed of their groupings may go on hearing from them, as in 8.0.0, until the last of those who have equal ones does
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndSoAreGroupings(bool isLookup)
    {
        var runners = new ObservableCollection<Runner> { new("one", 1), new("two", 2) };
        using var all = observer.ObserveReadOnlyList(runners);
        (IDisposable Groups, IObservableGrouping<int, Runner> OfTwo) Ask()
        {
            if (isLookup)
            {
                var lookup = all.ObserveToLookup(one => one.Minutes);
                return (lookup, lookup[2]);
            }
            var groups = all.ObserveGroupBy(one => one.Minutes);
            return (groups, groups[1]);
        }
        var (others, _) = Ask();
        var (mine, ofTwo) = Ask();
        var (heard, ended) = (0, 0);
        ofTwo.CollectionChanged += (_, _) => ++heard;
        ofTwo.Disposed += (_, _) => ++ended;
        mine.Dispose();
        runners[0].Minutes = 2;
        Assert.AreEqual((1, 0), (heard, ended));
        others.Dispose();
        runners[1].Minutes = 1;
        Assert.AreEqual((1, 1), (heard, ended));
    }

    [TestMethod]
    public void ButNotWithAnotherComparerOrAsAnotherKind()
    {
        using var all = observer.ObserveReadOnlyList(["a", "A"]);
        using var strict = all.ObserveGroupBy(text => text, StringComparer.Ordinal);
        using var loose = all.ObserveGroupBy(text => text, StringComparer.OrdinalIgnoreCase);
        using var lookup = all.ObserveToLookup(text => text, StringComparer.Ordinal);
        using var again = all.ObserveToLookup(text => text, StringComparer.Ordinal);
        Assert.AreEqual((2, 1), (strict.Count, loose.Count));
        Assert.AreNotSame(CoreOf(strict), CoreOf(lookup));
        Assert.AreSame(lookup["a"], again["a"]);
        Assert.AreSame(lookup["b"], again["b"]);
    }

    [TestMethod]
    public void AndProjectionsWhichMakeNothing()
    {
        var runners = new ObservableCollection<Runner> { new("one", 1), new("two", 2) };
        using var all = observer.ObserveReadOnlyList(runners);
        var first = all.ObserveSelect(one => new KeyValuePair<string, int>(one.Name, one.Minutes));
        using var second = all.ObserveSelect(one => new KeyValuePair<string, int>(one.Name, one.Minutes));
        Assert.AreSame(CoreOf(first), CoreOf(second));
        first.Dispose();
        runners[0].Minutes = 3;
        Assert.AreEqual(3, second[0].Value);
    }

    /// <summary>
    /// What a method hands out without a mark is the same for all who ask alike, but what is to be disposed of is handed to each
    /// </summary>
    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndWhatAMethodYieldsUnlessItIsMarked()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        using var first = all.ObserveSelect(number => HolderOf(number));
        using var second = all.ObserveSelect(number => HolderOf(number));
        Assert.AreSame(first[0], second[0]);
        using var mine = all.ObserveSelect(number => HandedFor(number));
        var others = all.ObserveSelect(number => HandedFor(number));
        Assert.AreNotSame(mine[0], others[0]);
        others.Dispose();
        Assert.AreEqual(0, mine[0].TimesDisposed);
    }

    static Holder HolderOf(int number) =>
        new() { Least = number };

    [return: DisposeWhenDiscarded]
    static Handed HandedFor(int number) =>
        new(number);

    sealed class Handed(int number) :
        IDisposable
    {
        internal int Number =>
            number;

        internal int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;
    }

    [TestMethod]
    public void ThoughFiltersOfOneGroupingAre()
    {
        using var all = observer.ObserveReadOnlyList<Runner>([new("one", 1), new("two", 2)]);
        using var lookup = all.ObserveToLookup(one => one.Minutes);
        using var first = lookup[2].ObserveWhere(one => one.Name != null);
        using var second = lookup[2].ObserveWhere(one => one.Name != null);
        Assert.AreSame(CoreOf(first), CoreOf(second));
    }

    /// <summary>
    /// A list which throws when it is read doesn't keep this thread from sharing later
    /// </summary>
    [TestMethod]
    public void AlsoAfterSomethingCouldNotBeRead()
    {
        var refusing = new Refusing();
        Assert.ThrowsExactly<InvalidOperationException>(() => observer.ObserveReadOnlyList<int>(refusing));
        Assert.ThrowsExactly<InvalidOperationException>(() => observer.ObserveReadOnlyDictionary<int, int>(refusing));
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        using var first = all.ObserveWhere(number => number > 0);
        using var second = all.ObserveWhere(number => number > 0);
        Assert.AreSame(CoreOf(first), CoreOf(second));
    }

    sealed class Refusing :
        IReadOnlyList<int>,
        IReadOnlyDictionary<int, int>
    {
        public int Count =>
            throw new InvalidOperationException("no");

        public int this[int index] =>
            throw new InvalidOperationException("no");

        public IEnumerable<int> Keys =>
            throw new InvalidOperationException("no");

        public IEnumerable<int> Values =>
            throw new InvalidOperationException("no");

        public bool ContainsKey(int key) =>
            throw new InvalidOperationException("no");

        public IEnumerator<int> GetEnumerator() =>
            throw new InvalidOperationException("no");

        IEnumerator<KeyValuePair<int, int>> IEnumerable<KeyValuePair<int, int>>.GetEnumerator() =>
            throw new InvalidOperationException("no");

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public bool TryGetValue(int key, out int value) =>
            throw new InvalidOperationException("no");
    }

    [TestMethod]
    public void UntilTheLastOfThemIsDisposedOf()
    {
        var runners = new ObservableCollection<Runner> { new("one", 1), new("two", 2) };
        var all = observer.ObserveReadOnlyList(runners);
        var told = new List<string>();
        var first = all.ObserveWhere(one => one.Minutes > 1);
        var second = all.ObserveWhere(one => one.Minutes > 1);
        first.CollectionChanged += (_, _) => told.Add("first");
        second.CollectionChanged += (_, _) => told.Add("second");
        first.Disposed += (_, _) => told.Add("first disposed");
        Assert.AreNotSame(first, second);
        Assert.AreEqual(3, observer.QueriesHeld);
        runners[0].Minutes = 3;
        first.Dispose();
        runners[0].Minutes = 0;
        CollectionAssert.AreEqual(new[] { "first", "second", "first disposed", "second" }, told);
        Assert.HasCount(1, second);
        second.Dispose();
        all.Dispose();
        Assert.AreEqual(0, observer.QueriesHeld);
        Assert.IsFalse(runners[0].IsHeard);
        all = observer.ObserveReadOnlyList(runners);
        using var third = all.ObserveWhere(one => one.Minutes > 1);
        runners[0].Minutes = 5;
        Assert.HasCount(2, third);
    }

    [TestMethod]
    public void AndNothingOfThemStays()
    {
        var runner = new Runner("one", 1);
        using var all = observer.ObserveReadOnlyList<Runner>([runner]);
        var limit = LetGoOfAQueryWithALimit(all);
        var list = LetGoOfAListOfWhichSomeWere<Runner>(observer);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(limit.IsAlive);
        Assert.IsFalse(list.IsAlive);
        var others = observer.ObserveReadOnlyList<Runner>([runner]);
        others.ObserveCount(one => one.Minutes > 1).Dispose();
        others.Dispose();
        Assert.AreEqual(1, observer.QueriesHeld);
        Assert.IsFalse(runner.IsHeard);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference LetGoOfAListOfWhichSomeWere<T>(CollectionObserver observer)
    {
        var list = new ObservableCollection<object> { 1, "one" };
        using var all = observer.ObserveReadOnlyList(list);
        all.ObserveOfType<T>().Dispose();
        return new(list);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference LetGoOfAQueryWithALimit(IObservableCollectionQuery<Runner> all)
    {
        var (limit, runner) = (new Runner("limit", 0), Expression.Parameter(typeof(Runner)));
        all.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.GreaterThan(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Property(Expression.Constant(limit), nameof(Runner.Minutes))), runner)).Dispose();
        return new(limit);
    }

    /// <summary>
    /// Whoever builds a query anew after a chain of changes without end gets a new one, though somebody still holds the old
    /// </summary>
    [TestMethod]
    public void NorOnceAChainOfChangesWasEnded()
    {
        var numbers = new ObservableCollection<int> { 0 };
        using var all = observer.ObserveReadOnlyList(numbers);
        using var before = all.ObserveWhere(number => number >= 0);
        var isEnded = false;
        before.CollectionChanged += (_, _) =>
        {
            if (!isEnded)
                ++numbers[0];
        };
        all.CollectionObserver.UnhandledException += (_, e) => isEnded = e.Handled = e.Kind is ObserverFaultKind.HandlerLoop;
        ++numbers[0];
        Assert.IsTrue(isEnded);
        using var anew = all.ObserveWhere(number => number >= 0);
        Assert.AreNotSame(CoreOf(before), CoreOf(anew));
    }

    [TestMethod]
    public void AndSoIsWhatIsMadeOverThem()
    {
        var runners = new ObservableCollection<Runner> { new("one", 3), new("two", 2) };
        using var all = observer.ObserveReadOnlyList(runners);
        IObservableCollectionQuery<Runner> Chain()
        {
            using var those = all.ObserveWhere(one => one.Minutes > 0);
            return those.ObserveOrderBy(Counting<Runner>.In<IComparable>(one => one.Minutes));
        }
        var before = Counting<Runner>.Calls;
        using var first = Chain();
        using var second = Chain();
        Assert.AreEqual(2, Counting<Runner>.Calls - before);
        CollectionAssert.AreEqual(new[] { "two", "one" }, second.Select(one => one.Name).ToList());
    }

    /// <summary>
    /// A local, a field or a static which was given another value in between was announced by nobody
    /// </summary>
    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void ButNotWhereTheLambdaReadsWhatMayChangeUnsaid()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int>(Enumerable.Range(0, 10)));
        var least = 5;
        Expression<Func<int, bool>> byLocal = number => number > least;
        Assert.AreEqual(20, Evaluations(all, () => byLocal, () => least = 7));
        var holder = new Holder { Least = 5 };
        var ofHolder = Expression.Parameter(typeof(int));
        var byField = Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(ofHolder, Expression.Field(Expression.Constant(holder), nameof(Holder.Least))), ofHolder);
        Assert.AreEqual(20, Evaluations(all, () => byField, () => holder.Least = 7));
        threshold = 5;
        Assert.AreEqual(20, Evaluations(all, () => number => number > threshold, () => threshold = 7));
        Assert.AreEqual(20, Evaluations(all, () => number => number > Threshold, () => threshold = 2));
        var limits = new[] { 5 };
        var ofLimits = Expression.Parameter(typeof(int));
        var byLimits = Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(ofLimits, Expression.ArrayIndex(Expression.Constant(limits), Expression.Constant(0))), ofLimits);
        Assert.AreEqual(20, Evaluations(all, () => byLimits, () => limits[0] = 7));
        var table = new[,] { { 5 } };
        var byTable = Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(ofLimits, Expression.ArrayAccess(Expression.Constant(table), Expression.Constant(0), Expression.Constant(0))), ofLimits);
        Assert.AreEqual(20, Evaluations(all, () => byTable, () => table[0, 0] = 7));
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void NorWhereALambdaInsideReadsIt()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<List<int>> { new() { 1, 2 }, new() { 6 } });
        var least = 5;
        Expression<Func<List<int>, bool>> byLocal = numbers => numbers.AsQueryable().Any(number => number > least);
        Assert.AreEqual(4, Evaluations(all, () => byLocal, () => least = 1));
        Expression<Func<int, bool>> condition = number => number > least;
        var numbers = Expression.Parameter(typeof(List<int>));
        var byHeld = Expression.Lambda<Func<List<int>, bool>>(Expression.Call(typeof(EqualQueriesAreShared), nameof(HasOne), null, numbers, Expression.Constant(condition)), numbers);
        Assert.AreEqual(4, Evaluations(all, () => byHeld, () => least = 5));
    }

    [NotByTheGraph("The graph reads as often as it needs to, which is not as often")]
    [TestMethod]
    public void ButWhereItReadsAnObjectWhichAnnounces()
    {
        var captain = new Runner("captain", 5);
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int>(Enumerable.Range(0, 10)));
        Expression<Func<int, bool>> Slower()
        {
            var number = Expression.Parameter(typeof(int));
            return Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(number, Expression.Property(Expression.Constant(captain), nameof(Runner.Minutes))), number);
        }
        Assert.AreEqual(20, Evaluations(all, Slower, () => captain.Minutes = 7));
        using var first = all.ObserveWhere(Slower());
        captain.Minutes = 2;
        using var second = all.ObserveWhere(Slower());
        Assert.HasCount(7, first);
        Assert.HasCount(7, second);
    }

    [TestMethod]
    public void OnlyWhereAllTheyWereGivenIsAlike()
    {
        var number = Expression.Parameter(typeof(decimal));
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<decimal> { 1, 2 });
        Expression<Func<decimal, bool>> Texts(decimal scale) =>
            Expression.Lambda<Func<decimal, bool>>(Expression.Equal(Expression.Call(Expression.Constant(scale), nameof(decimal.ToString), null), Expression.Constant("1.0")), number);
        using var one = all.ObserveWhere(Texts(1.0m));
        using var other = all.ObserveWhere(Texts(1.00m));
        Assert.AreEqual((2, 0), (one.Count, other.Count));
        using var numbers = observer.ObserveReadOnlyList(new ObservableCollection<int>(Enumerable.Range(0, 10)));
        using var above3 = numbers.ObserveWhere(Above(3));
        using var above4 = numbers.ObserveWhere(Above(4));
        Assert.AreEqual((6, 5), (above3.Count, above4.Count));
    }

    [TestMethod]
    public void AndTheirDirectionsAndTypes()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<object> { 2, "b", 1, "a" });
        using var numbers = all.ObserveOfType<int>();
        using var texts = all.ObserveOfType<string>();
        Assert.AreEqual("2 1 b a", $"{string.Join(' ', numbers)} {string.Join(' ', texts)}");
        using var up = numbers.ObserveOrderBy(number => number);
        using var down = numbers.ObserveOrderBy(number => number, true);
        using var bothUp = texts.ObserveOrderBy((text => text.Length, false), (text => text, false));
        using var oneDown = texts.ObserveOrderBy((text => text.Length, false), (text => text, true));
        Assert.AreEqual("1 2, 2 1, a b, b a", $"{string.Join(' ', up)}, {string.Join(' ', down)}, {string.Join(' ', bothUp)}, {string.Join(' ', oneDown)}");
        var before = Counting<string>.Calls;
        using var first = texts.ObserveOrderBy((Counting<string>.In<IComparable>(text => text.Length), false), (text => text, true));
        using var second = texts.ObserveOrderBy((Counting<string>.In<IComparable>(text => text.Length), false), (text => text, true));
        Assert.AreEqual(2, Counting<string>.Calls - before);
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void AndTheCultureTheyWereAskedForIn()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            using var all = observer.ObserveReadOnlyList(new ObservableCollection<double> { 1.5 });
            using var english = In("en-US");
            using var german = In("de-DE");
            Assert.AreEqual((1, 0), (english.Count, german.Count));

            IObservableCollectionQuery<double> In(string culture)
            {
                CultureInfo.CurrentCulture = new(culture);
                return all.ObserveWhere(number => number.ToString() == "1.5");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>
    /// A twin may not have heard of the change yet
    /// </summary>
    [TestMethod]
    public void ButNotWhileAChangeIsTold()
    {
        var runner = new Runner("one", 1);
        var runners = new ObservableCollection<Runner> { runner };
        using var all = observer.ObserveReadOnlyList(runners);
        using var older = all.ObserveWhere(one => one.Minutes > 5);
        using var minutes = all.ObserveSelect(one => one.Minutes);
        var seen = new List<int>();
        minutes.CollectionChanged += (_, _) =>
        {
            using var again = all.ObserveWhere(one => one.Minutes > 5);
            seen.Add(again.Count);
        };
        runner.Minutes = 10;
        runner.Minutes = 2;
        CollectionAssert.AreEqual(new[] { 1, 0 }, seen);
        Assert.IsEmpty(older);
    }

    [TestMethod]
    public void NorWhereAGroupingIsDisposedOfInTheMiddleOfIt()
    {
        var runner = new Runner("one", 1);
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<Runner> { runner });
        using var ones = all.ObserveWhere(one => one.Minutes == 1);
        using var groups = all.ObserveGroupBy(one => one.Minutes);
        var seen = -1;
        groups[0].Disposed += (_, _) =>
        {
            using var again = all.ObserveWhere(one => one.Minutes == 1);
            seen = again.Count;
        };
        runner.Minutes = 2;
        Assert.AreEqual(0, seen);
    }

    /// <summary>
    /// One which was made while a change was told doesn't take the place of the one there was
    /// </summary>
    [TestMethod]
    public void ButAgainAfterIt()
    {
        var runner = new Runner("one", 1);
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<Runner> { runner });
        using var first = all.ObserveWhere(one => one.Minutes > 5);
        using var minutes = all.ObserveSelect(one => one.Minutes);
        minutes.CollectionChanged += (_, _) => all.ObserveWhere(one => one.Minutes > 5).Dispose();
        runner.Minutes = 10;
        using var second = all.ObserveWhere(one => one.Minutes > 5);
        Assert.AreSame(CoreOf(first), CoreOf(second));
    }

    [TestMethod]
    public void AlsoWhereTheLambdaOfAnotherMakesThemWhileItIsBuilt()
    {
        var before = inside.Calls;
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2, 3 });
        using var sums = all.ObserveSelect(number => number + EvenOnes(all, number).Count);
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, sums.ToList());
        Assert.AreEqual(3, inside.Calls - before);
    }

    [return: DisposeWhenDiscarded]
    static IObservableCollectionQuery<int> EvenOnes(IObservableCollectionQuery<int> all, int number) =>
        all.ObserveWhere(other => inside.IsEven(other));

    /// <summary>
    /// What threw is evaluated once more only for one which is made after the last of them was disposed of
    /// </summary>
    [TestMethod]
    public void AlsoWithAFault()
    {
        var isThrowing = true;
        var strict = new Strict(() => isThrowing);
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        Expression<Func<int, bool>> Passes()
        {
            var number = Expression.Parameter(typeof(int));
            return Expression.Lambda<Func<int, bool>>(Expression.Call(Expression.Constant(strict), nameof(Strict.Passes), null, number), number);
        }
        var first = all.ObserveWhere(Passes());
        Assert.IsNotNull(first.OperationFault);
        isThrowing = false;
        var second = all.ObserveWhere(Passes());
        Assert.AreSame(first.OperationFault, second.OperationFault);
        first.Dispose();
        second.Dispose();
        using var third = all.ObserveWhere(Passes());
        Assert.IsNull(third.OperationFault);
        Assert.HasCount(1, third);
    }

    /// <summary>
    /// Two people would get the same objects, and what one does to them, the other would see
    /// </summary>
    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void NorWhatMakesSomething()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        using var first = all.ObserveSelect(number => new Holder { Least = number });
        using var second = all.ObserveSelect(number => new Holder { Least = number });
        Assert.AreNotSame(first[0], second[0]);
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<int>, IObservableCollectionQuery<int>, IDisposable>> withoutLambda = new()
    {
        ["all of them"] = static (all, _) => all.ObserveAll(number => number > 0),
        ["any"] = static (all, _) => all.ObserveAny(),
        ["any such"] = static (all, _) => all.ObserveAny(number => number > 0),
        ["append"] = static (all, _) => all.ObserveAppend(3),
        ["average"] = static (all, _) => all.ObserveAverage(),
        ["concat"] = static (all, more) => all.ObserveConcat(more),
        ["count"] = static (all, _) => all.ObserveCount(),
        ["distinct"] = static (all, _) => all.ObserveDistinct(),
        ["distinct by a comparer"] = static (all, _) => all.ObserveDistinct(EqualityComparer<int>.Default),
        ["element at"] = static (all, _) => all.ObserveElementAt(1),
        ["first"] = static (all, _) => all.ObserveFirst(),
        ["first such"] = static (all, _) => all.ObserveFirst(number => number > 0),
        ["greatest"] = static (all, _) => all.ObserveMax(),
        ["last or none"] = static (all, _) => all.ObserveLastOrDefault(),
        ["least"] = static (all, _) => all.ObserveMin(),
        ["one by one"] = static (all, _) => all.ObserveIndividualChanges(),
        ["prepend"] = static (all, _) => all.ObservePrepend(3),
        ["single or none"] = static (all, _) => all.ObserveSingleOrDefault(),
        ["slice"] = static (all, _) => all.ObserveSlice(1..),
        ["sum"] = static (all, _) => all.ObserveSum()
    };

    public static IEnumerable<object[]> OperatorsWithoutLambda =>
        withoutLambda.Keys.Select(static name => new object[] { name });

    [DynamicData(nameof(OperatorsWithoutLambda))]
    [TestMethod]
    public void AndThoseOfAnOperatorWhichIsGivenNoLambda(string name)
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 2, 1 });
        using var more = observer.ObserveReadOnlyList(new ObservableCollection<int> { 5 });
        using var first = withoutLambda[name](all, more);
        using var second = withoutLambda[name](all, more);
        Assert.AreNotSame(first, second);
        Assert.AreSame(CoreOf(first), CoreOf(second));
    }

    [TestMethod]
    public void ButNotIfTheyWereGivenSomethingElse()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 2, 1, 2 });
        using var more = observer.ObserveReadOnlyList(new ObservableCollection<int> { 5 });
        using var after = all.ObserveConcat(more);
        using var before = more.ObserveConcat(all);
        using var appended = all.ObserveAppend(5);
        using var prepended = all.ObservePrepend(5);
        using var another = all.ObservePrepend(6);
        CollectionAssert.AreEqual(new[] { 2, 1, 2, 5 }, after.ToList());
        CollectionAssert.AreEqual(new[] { 5, 2, 1, 2 }, before.ToList());
        CollectionAssert.AreEqual(new[] { 2, 1, 2, 5 }, appended.ToList());
        CollectionAssert.AreEqual(new[] { 5, 2, 1, 2 }, prepended.ToList());
        CollectionAssert.AreEqual(new[] { 6, 2, 1, 2 }, another.ToList());
        using var first = all.ObserveElementAtOrDefault(0);
        using var last = all.ObserveElementAtOrDefault(-1);
        using var none = all.ObserveElementAtOrDefault(3);
        using var outside = all.ObserveElementAt(3);
        using var single = all.ObserveSingleOrDefault();
        using var rest = all.ObserveSkip(1);
        using var least = all.ObserveMin();
        using var greatest = all.ObserveMax();
        using var sum = all.ObserveSum();
        using var average = all.ObserveAverage();
        using var backwards = all.ObserveMax(Comparer<int>.Create(static (x, y) => y.CompareTo(x)));
        Assert.AreEqual((2, 2, 0, 1, 2, 5, 1, 1), (first.Evaluation.Result, last.Evaluation.Result, none.Evaluation.Result, least.Evaluation.Result, greatest.Evaluation.Result, sum.Evaluation.Result, average.Evaluation.Result, backwards.Evaluation.Result));
        Assert.IsNull(none.Evaluation.Fault);
        Assert.IsNotNull(outside.Evaluation.Fault);
        Assert.IsNotNull(single.Evaluation.Fault);
        CollectionAssert.AreEqual(new[] { 1, 2 }, rest.ToList());
    }

    [TestMethod]
    public void ButAnElementPutThereIsTheOneWhichWasGiven()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<Expression>());
        var (one, equal) = (Expression.Constant(1), Expression.Constant(1));
        using var first = all.ObserveAppend(one);
        using var second = all.ObserveAppend(equal);
        Assert.AreSame(one, first[0]);
        Assert.AreSame(equal, second[0]);
    }

    [TestMethod]
    public void SoWhatIsMadeOverListsPutTogetherIsEvaluatedOnce()
    {
        var numbers = new ObservableCollection<int>(Enumerable.Range(0, 100));
        using var all = observer.ObserveReadOnlyList(numbers);
        using var more = observer.ObserveReadOnlyList(new ObservableCollection<int> { 100 });
        var counted = new Counted();
        using var first = Those();
        using var second = Those();
        Assert.AreEqual(103, counted.Calls);
        numbers.Add(102);
        Assert.AreEqual(104, counted.Calls);
        CollectionAssert.AreEqual(first.ToList(), second.ToList());

        IObservableCollectionQuery<int> Those()
        {
            using var both = all.ObserveConcat(more);
            using var after = both.ObserveAppend(101);
            using var before = after.ObservePrepend(-1);
            return before.ObserveWhere(By(counted));
        }
    }

    [DataRow(false)]
    [DataRow(true)]
    [TestMethod]
    public void AndThoseOverAListWhichAnnouncesNothing(bool isASequence)
    {
        var numbers = new List<int> { 1, 2 };
        using var first = Of(numbers);
        using var second = Of(numbers);
        Assert.AreSame(CoreOf(first), CoreOf(second));
        using var none = Of([]);
        numbers[1] = 3;
        using var third = Of(numbers);
        CollectionAssert.AreEqual(new[] { 1, 2 }, first.ToList());
        CollectionAssert.AreEqual(new[] { 1, 3 }, third.ToList());
        using var fourth = Of(numbers);
        Assert.AreSame(CoreOf(third), CoreOf(fourth));

        IObservableCollectionQuery<int> Of(List<int> list) =>
            isASequence ? observer.ObserveEnumerable(list) : observer.ObserveReadOnlyList(list);
    }

    [TestMethod]
    public void AndThoseOverADictionary()
    {
        var silent = new Dictionary<string, int> { ["one"] = 1 };
        using var first = observer.ObserveReadOnlyDictionary(silent);
        using var second = observer.ObserveReadOnlyDictionary(silent);
        Assert.AreSame(CoreOf(first), CoreOf(second));
        using var value = first.ObserveValueFor("one");
        using var again = second.ObserveValueFor("one");
        Assert.AreSame(CoreOf(value), CoreOf(again));
        using var orDefault = second.ObserveValueForOrDefault("one");
        Assert.AreNotSame(CoreOf(value), CoreOf(orDefault));
        using var values = first.ObserveToCollection();
        using var more = second.ObserveToCollection();
        Assert.AreSame(CoreOf(values), CoreOf(more));
        silent["one"] = 2;
        using var third = observer.ObserveReadOnlyDictionary(silent);
        Assert.AreEqual((1, 2), (first["one"], third["one"]));
    }

    /// <summary>
    /// What an element says may have changed since, and nobody announced it
    /// </summary>
    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [DataRow(false)]
    [DataRow(true)]
    [TestMethod]
    public void ButNotIfItsElementsMayHaveChangedUnsaid(bool isASequence)
    {
        var named = new List<Named> { new() { Name = "a" }, new() { Name = "b" } };
        using var first = Those();
        using var names = Names();
        named[0].Name = "one";
        using var second = Those();
        using var namesNow = Names();
        Assert.HasCount(1, second);
        CollectionAssert.AreEqual(new[] { "one", "b" }, namesNow.ToList());

        IObservableCollectionQuery<Named> Of() =>
            isASequence ? observer.ObserveEnumerable(named) : observer.ObserveReadOnlyList(named);
        IObservableCollectionQuery<string> Names()
        {
            using var all = Of();
            return all.ObserveSelect(one => one.Name);
        }
        IObservableCollectionQuery<Named> Those()
        {
            using var all = Of();
            return all.ObserveWhere(one => one.Name.Length > 1);
        }
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void NorIfTheValuesOfADictionaryMay()
    {
        var named = new Dictionary<int, Named> { [1] = new() { Name = "a" } };
        using var first = Names();
        named[1].Name = "one";
        using var second = Names();
        Assert.AreEqual("one", second[0]);

        IObservableCollectionQuery<string> Names()
        {
            using var all = observer.ObserveReadOnlyDictionary(named);
            using var values = all.ObserveToCollection();
            return values.ObserveSelect(one => one.Name);
        }
    }

    /// <summary>
    /// A total which was there before may have rounded for an element that is gone, or keep the digits of one
    /// </summary>
    [TestMethod]
    public void NorATotalWhichMayHaveRounded()
    {
        Assert.AreEqual("0.1, 0.1", After(0.1, 1e16, static all => all.ObserveSum(), static all => all.ObserveAverage()));
        Assert.AreEqual("0.1, 0.1", After(0.1F, 1e16F, static all => all.ObserveSum(), static all => all.ObserveAverage()));
        Assert.AreEqual("1, 1", After(1M, 1.000M, static all => all.ObserveSum(), static all => all.ObserveAverage()));

        string After<T>(T stays, T goes, params Func<IObservableCollectionQuery<T>, IObservableScalarQuery<T>>[] totals)
        {
            var numbers = new ObservableCollection<T> { stays };
            using var all = observer.ObserveReadOnlyList(numbers);
            return string.Join(", ", totals.Select(total =>
            {
                using var older = total(all);
                numbers.Add(goes);
                numbers.RemoveAt(1);
                using var anew = total(all);
                return Convert.ToString(anew.Evaluation.Result, CultureInfo.InvariantCulture);
            }));
        }
    }

    /// <summary>
    /// Whether one is too long goes by the order in which they are added
    /// </summary>
    [TestMethod]
    public void NorATotalOfTimes()
    {
        var spans = new ObservableCollection<TimeSpan> { TimeSpan.MaxValue, TimeSpan.FromTicks(-1) };
        using var all = observer.ObserveReadOnlyList(spans);
        using var older = all.ObserveSum();
        spans.Insert(1, TimeSpan.FromTicks(1));
        using var anew = all.ObserveSum();
        Assert.IsInstanceOfType<OverflowException>(anew.Evaluation.Fault);
    }

    /// <summary>
    /// Which of several that are equal is the greatest goes by their places, and which text is by the culture
    /// </summary>
    [TestMethod]
    public void NorTheGreatestIfAnotherIsAsGreat()
    {
        var noon = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var times = new ObservableCollection<DateTimeOffset> { noon };
        using var all = observer.ObserveReadOnlyList(times);
        using var older = all.ObserveMax();
        times.Insert(0, noon.ToOffset(TimeSpan.FromHours(5)));
        using var anew = all.ObserveMax();
        Assert.AreEqual(TimeSpan.FromHours(5), anew.Evaluation.Result.Offset);
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var texts = new ObservableCollection<string> { "a" };
            using var allTexts = observer.ObserveReadOnlyList(texts);
            using var olderText = allTexts.ObserveMax();
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("da-DK");
            texts.Add("z");
            texts.Add("å");
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            using var text = allTexts.ObserveMax();
            Assert.AreEqual("z", text.Evaluation.Result);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>
    /// The app's own equality may say something else by now
    /// </summary>
    [TestMethod]
    public void NorWhatTheAppsOwnEqualityTells()
    {
        var those = new ObservableCollection<Named> { new() { Name = "one" }, new() { Name = "two" } };
        using var all = observer.ObserveReadOnlyList(those);
        using var older = all.ObserveDistinct();
        those[1].Name = "one";
        using var anew = all.ObserveDistinct();
        Assert.HasCount(1, anew);
        var isThrowing = true;
        observer.UnhandledException += (_, e) => e.Handled = true;
        var comparer = new Hesitant(() => isThrowing);
        using var numbers = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2 });
        using var refused = numbers.ObserveDistinct(comparer);
        isThrowing = false;
        using var now = numbers.ObserveDistinct(comparer);
        CollectionAssert.AreEqual(new[] { 1, 2 }, now.ToList());
    }

    [TestMethod]
    public void NorTheValueForAKeyWhichChangedUnsaid()
    {
        var key = new Named { Name = "one" };
        using var all = observer.ObserveReadOnlyDictionary(new ObservableDictionary<Named, int> { [key] = 7 });
        using var older = all.ObserveValueForOrDefault(key);
        key.Name = "two";
        using var anew = all.ObserveValueForOrDefault(key);
        Assert.AreEqual((7, 0), (older.Evaluation.Result, anew.Evaluation.Result));
    }

#if NET7_0_OR_GREATER
    /// <summary>
    /// The app's own operators add and compare these
    /// </summary>
    [TestMethod]
    public void NorATotalOfWhatIsOfTheApp()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<Amount> { new(1), new(2) });
        using var sum = all.ObserveSum();
        using var again = all.ObserveSum();
        Assert.AreNotSame(CoreOf(sum), CoreOf(again));
        using var greatest = all.ObserveMax();
        using var greatestAgain = all.ObserveMax();
        Assert.AreNotSame(CoreOf(greatest), CoreOf(greatestAgain));
        using var some = observer.ObserveReadOnlyList(new ObservableCollection<Amount?> { new(1), null });
        using var ofSome = some.ObserveMax();
        using var ofSomeAgain = some.ObserveMax();
        Assert.AreNotSame(CoreOf(ofSome), CoreOf(ofSomeAgain));
    }

#endif
    /// <summary>
    /// A structure of the app's may call itself a tuple, and hold what changes unsaid
    /// </summary>
    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void NorWhatOnlyLooksLikeATuple()
    {
        var name = new Named { Name = "a" };
        var tagged = new List<Tagged<int>> { new(1, name) };
        using var first = Those();
        name.Name = "one";
        using var second = Those();
        Assert.HasCount(1, second);
        var announced = new ObservableCollection<Tagged<int>>(tagged);
        using var all = observer.ObserveReadOnlyList(announced);
        using var older = all.ObserveMax();
        var other = new Named();
        announced.Insert(0, new(1, other));
        using var anew = all.ObserveMax();
        Assert.AreSame(other, anew.Evaluation.Result.Tag);

        IObservableCollectionQuery<Tagged<int>> Those()
        {
            using var all = observer.ObserveReadOnlyList(tagged);
            return all.ObserveWhere(one => one.Tag.Name.Length > 1);
        }
    }

    /// <summary>
    /// Who has one already goes on seeing the old of two which are equal, but who asks for it now doesn't
    /// </summary>
    [TestMethod]
    public void NorTheElementAtAPlaceWhichAnEqualOneTook()
    {
        var numbers = new ObservableCollection<decimal> { 1M };
        using var all = observer.ObserveReadOnlyList(numbers);
        using var first = all.ObserveFirst();
        using var last = all.ObserveLastOrDefault();
        numbers[0] = 1.00M;
        using var firstNow = all.ObserveFirst();
        using var lastNow = all.ObserveLastOrDefault();
        Assert.AreEqual("1.00, 1.00", string.Join(", ", new[] { firstNow, lastNow }.Select(one => one.Evaluation.Result.ToString(CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    public void NorOneWhichIsHeldAsAnObject()
    {
        var numbers = new ObservableCollection<decimal> { 1M };
        using var all = observer.ObserveReadOnlyList(numbers);
        using var objects = all.ObserveCast<object>();
        using var first = objects.ObserveFirst();
        numbers[0] = 1.00M;
        using var firstNow = objects.ObserveFirst();
        Assert.AreEqual("1.00", string.Format(CultureInfo.InvariantCulture, "{0}", firstNow.Evaluation.Result));
    }

    [TestMethod]
    public void NorOneOfAnAnonymousType()
    {
        var prices = ListOf(new { Id = 1, Price = 1M });
        using var all = observer.ObserveReadOnlyList(prices);
        using var last = all.ObserveLast();
        prices[0] = new { Id = 1, Price = 1.00M };
        using var lastNow = all.ObserveLast();
        Assert.AreSame(prices[0], lastNow.Evaluation.Result);

        static ObservableCollection<TOne> ListOf<TOne>(TOne one) =>
            [one];
    }

    [TestMethod]
    public void NorTheValueForAKeyWhichAnEqualOneTook()
    {
        var prices = new ObservableDictionary<string, decimal> { ["a"] = 1M };
        using var all = observer.ObserveReadOnlyDictionary(prices);
        using var price = all.ObserveValueFor("a");
        prices["a"] = 1.00M;
        using var priceNow = all.ObserveValueFor("a");
        Assert.AreEqual("1.00", priceNow.Evaluation.Result.ToString(CultureInfo.InvariantCulture));
    }

    static class Within<T>
    {
        internal enum Side
        {
            Left
        }
    }

#if NET10_0_OR_GREATER
    /// <summary>
    /// A value which stays because an equal one took its place costs no more for a structure of several fields than for a number
    /// </summary>
    [TestMethod]
    public void AndToKeepAValueTakesNoMemory()
    {
        var ofNumbers = BytesOfKeeping(1);
        var ofDecimals = BytesOfKeeping(1M);
        Assert.IsLessThanOrEqualTo(ofNumbers + 100, ofDecimals, $"{ofDecimals:N0} bytes, {ofNumbers:N0} for numbers");

        static long BytesOfKeeping<T>(T value)
        {
            return BytesOf(true) - BytesOf(false);

            long BytesOf(bool isFirstHeld)
            {
                var values = new ObservableCollection<T> { value };
                using var all = new CollectionObserver().ObserveReadOnlyList(values);
                using var first = isFirstHeld ? all.ObserveFirst() : null;
                for (var i = 0; i < 200; ++i)
                    values[0] = value;
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 100; ++i)
                    values[0] = value;
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }
    }
#endif

    /// <summary>
    /// Only what has kept an old value is no longer handed out, so the next one is
    /// </summary>
    [TestMethod]
    public void ButTheOneMadeInsteadIsSharedAgain()
    {
        var numbers = new ObservableCollection<decimal> { 1M };
        using var all = observer.ObserveReadOnlyList(numbers);
        using var first = all.ObserveFirst();
        numbers[0] = 1.00M;
        using var firstNow = all.ObserveFirst();
        using var another = all.ObserveFirst();
        Assert.AreSame(CoreOf(firstNow), CoreOf(another));
    }

    /// <summary>
    /// Where clocks are put back, the same hour comes twice, and a time knows which of the two it is
    /// </summary>
    [TestMethod]
    public void NorATimeWhichComesTwiceInANight()
    {
        var times = new List<DateTime> { new(2026, 11, 1, 5, 0, 0, DateTimeKind.Utc), new(2026, 11, 1, 6, 0, 0, DateTimeKind.Utc) }.ConvertAll(static time => time.ToLocalTime());
        var areAlike = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.Same`1")!.MakeGenericType(typeof(DateTime)).GetProperty("Are", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null) as Func<DateTime, DateTime, bool>;
        Assert.AreEqual(times[0].ToUniversalTime() == times[1].ToUniversalTime(), areAlike!(times[0], times[1]));
    }

    /// <summary>
    /// What can't change is compared down to its bits, and so its filters are evaluated once
    /// </summary>
    [TestMethod]
    public void ButThoseOverASilentListOfNumbersAre()
    {
        AreShared(new List<double> { 0.5, double.NaN });
        AreShared(new List<decimal> { 1.0M });
        AreShared(new List<DateTimeOffset?> { DateTimeOffset.UnixEpoch, null });
        AreShared(new List<(int, DateTime)> { (1, DateTime.UnixEpoch) });
        AreShared(new List<(string, double)> { ("a", 0.5) });
        AreShared(new List<KeyValuePair<int, double>> { new(1, 0.5) });
        AreShared(new List<(double, Within<int>.Side)> { (0.5, Within<int>.Side.Left) });
        AreShared(new List<string> { "a" });
        var numbers = new List<decimal> { 1.0M };
        using var first = observer.ObserveReadOnlyList(numbers);
        numbers[0] = 1.00M;
        using var second = observer.ObserveReadOnlyList(numbers);
        Assert.AreEqual("1.00", second[0].ToString(CultureInfo.InvariantCulture));

        void AreShared<T>(List<T> list)
        {
            using var one = observer.ObserveReadOnlyList(list);
            using var other = observer.ObserveReadOnlyList(list);
            Assert.AreSame(CoreOf(one), CoreOf(other));
        }
    }

    [TestMethod]
    public void AndSoAreThoseWhichGoByAComparerOfTexts()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<string> { "a", "A" });
        foreach (var comparer in new[] { StringComparer.Ordinal, StringComparer.OrdinalIgnoreCase })
        {
            using var one = all.ObserveDistinct(comparer);
            using var other = all.ObserveDistinct(comparer);
            Assert.AreSame(CoreOf(one), CoreOf(other));
        }
        using var strict = all.ObserveDistinct(StringComparer.Ordinal);
        using var loose = all.ObserveDistinct(StringComparer.OrdinalIgnoreCase);
        Assert.AreEqual((2, 1), (strict.Count, loose.Count));
        using var days = observer.ObserveReadOnlyList(new ObservableCollection<DayOfWeek> { DayOfWeek.Friday });
        using var last = days.ObserveMax();
        using var again = days.ObserveMax();
        Assert.AreSame(CoreOf(last), CoreOf(again));
    }

    /// <summary>
    /// Each key has to be found among the others without looking at all of them
    /// </summary>
    [TestMethod]
    public void AndTheirKeysAreToldApartByTheirHashCodes()
    {
        var over = new object();
        var likeness = typeof(CollectionObserver).Assembly.GetType($"{typeof(CollectionObserver).Namespace}.Likeness")!.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Single();
        var codes = Enumerable.Range(0, 100).Select(number => likeness.Invoke([over, typeof(int), null, null, new object?[] { (number, "one") }]).GetHashCode()).Distinct();
        Assert.HasCount(100, codes);
    }

#if NET9_0_OR_GREATER
    /// <summary>
    /// The values of a dictionary aren't its pairs cast to their type, though both are over the same
    /// </summary>
    [DataRow(false)]
    [DataRow(true)]
    [TestMethod]
    public void ButTheValuesOfADictionaryAreNotACast(bool isCastFirst)
    {
        observer.UnhandledException += (_, e) => e.Handled = true;
        var numbers = new System.Collections.Generic.OrderedDictionary<int, int> { [1] = 10, [2] = 20 };
        using var all = observer.ObserveReadOnlyDictionary(numbers);
        using var pairs = observer.ObserveReadOnlyList<KeyValuePair<int, int>>(numbers);
        using var first = isCastFirst ? pairs.ObserveCast<int>() : all.ObserveToCollection();
        using var second = isCastFirst ? all.ObserveToCollection() : pairs.ObserveCast<int>();
        var (cast, values) = isCastFirst ? (first, second) : (second, first);
        CollectionAssert.AreEqual(new[] { 10, 20 }, values.ToList());
        Assert.IsNull(values.OperationFault);
        Assert.IsNotNull(cast.OperationFault);
    }

#endif
    readonly struct Tagged<T>(T id, Named tag) :
        IComparable<Tagged<T>>,
        ITuple
    {
        internal T Id =>
            id;

        public int Length =>
            2;

        public Named Tag =>
            tag;

        public object? this[int index] =>
            index == 0 ? id : tag;

        public int CompareTo(Tagged<T> other) =>
            Comparer<T>.Default.Compare(id, other.Id);
    }

    sealed class Hesitant(Func<bool> isThrowing) :
        IEqualityComparer<int>
    {
        public bool Equals(int x, int y) =>
            x == y;

        public int GetHashCode(int number) =>
            isThrowing() ? throw new InvalidOperationException("not yet") : number;
    }

    sealed class Named
    {
        internal string Name { get; set; } = "";

        public override bool Equals(object? obj) =>
            obj is Named other && other.Name == Name;

        public override int GetHashCode() =>
            Name.GetHashCode(StringComparison.Ordinal);
    }

#if NET7_0_OR_GREATER
    readonly record struct Amount(int Number) :
        IAdditionOperators<Amount, Amount, Amount>,
        ISubtractionOperators<Amount, Amount, Amount>,
        IAdditiveIdentity<Amount, Amount>,
        IComparable<Amount>
    {
        public static Amount AdditiveIdentity =>
            default;

        public int CompareTo(Amount other) =>
            Number.CompareTo(other.Number);

        public static Amount operator +(Amount left, Amount right) =>
            new(left.Number + right.Number);

        public static Amount operator -(Amount left, Amount right) =>
            new(left.Number - right.Number);
    }

#endif
    /// <summary>
    /// Whoever adds an operator says here whether two consumers may have the same
    /// </summary>
    [TestMethod]
    public void ForTheseOperatorsAlone()
    {
        var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 2, 1 });
        var found = new List<string>();
        foreach (var method in typeof(IObservableCollectionQuery<int>).GetMethods().Where(method => method.Name.StartsWith("Observe", StringComparison.Ordinal)))
        {
            var made = method.IsGenericMethodDefinition ? method.MakeGenericMethod(Array.ConvertAll(method.GetGenericArguments(), _ => typeof(int))) : method;
            var arguments = Array.ConvertAll(made.GetParameters(), parameter => Given(parameter.ParameterType));
            var (first, second) = ((IDisposable)made.Invoke(all, arguments)!, (IDisposable)made.Invoke(all, arguments)!);
            if (CoreOf(first) == CoreOf(second) && CoreOf(first) != CoreOf(all))
                found.Add(method.Name);
            first.Dispose();
            second.Dispose();
        }
        CollectionAssert.AreEqual(shared.Where(name => name != "ObserveCast").ToList(), found.Distinct().OrderBy(name => name, StringComparer.Ordinal).ToList());
        using var one = all.ObserveCast<object>();
        using var other = all.ObserveCast<object>();
        Assert.AreSame(CoreOf(one), CoreOf(other));

        object? Given(Type type) =>
            type == typeof(int) ? 1
            : type == typeof(bool) ? false
            : type == typeof(object) ? new object()
            : type == typeof(Range) ? 0..1
            : type == typeof(SynchronizationContext) ? new SynchronizationContext()
            : type == typeof(IComparer<int>) ? Comparer<int>.Default
            : type == typeof(IEqualityComparer<int>) ? EqualityComparer<int>.Default
            : type == typeof(IObservableCollectionQuery<int>) ? all
            : type == typeof(CollectionSynchronizationCallback) ? (CollectionSynchronizationCallback)((_, _, access, _) => access())
            : type == typeof(Func<int>) ? (Func<int>)(() => 0)
            : type == typeof(Func<int, int>) ? (Func<int, int>)(number => number)
            : type == typeof(Func<int, int, int>) ? (Func<int, int, int>)((sum, number) => sum + number)
            : type == typeof(Expression<Func<int, bool>>) ? (Expression<Func<int, bool>>)(number => number > 0)
            : type == typeof(Expression<Func<int, int>>) ? (Expression<Func<int, int>>)(number => number)
            : type == typeof(Expression<Func<int, IComparable>>) ? (Expression<Func<int, IComparable>>)(number => number)
            : type == typeof(Expression<Func<int, IEnumerable<int>>>) ? (Expression<Func<int, IEnumerable<int>>>)(number => Alone(number))
            : type == typeof((Expression<Func<int, IComparable>>, bool)[]) ? new (Expression<Func<int, IComparable>>, bool)[] { (number => number, false), (number => -number, true) }
            : throw new NotSupportedException($"say what to give for {type}");
    }

    static int[] Alone(int number) =>
        [number];

    static object? CoreOf(object handle)
    {
        for (var type = handle.GetType(); type is not null; type = type.BaseType)
            if (type.GetProperty("Query", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } query)
                return query.GetValue(handle);
        return handle;
    }

    [TestMethod]
    public void ThoughManyBuildThemAtOnce()
    {
        var runners = new ObservableCollection<Runner>(Enumerable.Range(0, 50).Select(number => new Runner($"{number}", number)));
        using var all = observer.ObserveReadOnlyList(runners);
        var made = new IObservableCollectionQuery<Runner>[4];
        var threads = Array.ConvertAll(new[] { 0, 1, 2, 3 }, number => new Thread(() =>
            made[number] = all.ObserveWhere(one => meeting.Attend() && one.Minutes >= 10)));
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.IsTrue(meeting.HaveAllMet);
        Assert.AreEqual(1, made.Select(CoreOf).Distinct().Count());
        for (var i = 0; i < 3; ++i)
            made[i].Dispose();
        runners[0].Minutes = 10;
        Assert.HasCount(41, made[3]);
        made[3].Dispose();
        Assert.AreEqual(1, observer.QueriesHeld);
    }

    /// <summary>
    /// Has each thread which attends for the first time wait for the others, so that all of them make a query before any has made one
    /// </summary>
    sealed class Meeting(int threads)
    {
        readonly Barrier all = new(threads);
        readonly ThreadLocal<bool> isAttended = new();

        public bool HaveAllMet { get; private set; }

        public bool Attend()
        {
            if (!isAttended.Value)
            {
                isAttended.Value = true;
                if (all.SignalAndWait(TimeSpan.FromSeconds(10)))
                    HaveAllMet = true;
            }
            return true;
        }
    }

    sealed class Counted
    {
        public int Calls { get; private set; }

        public bool IsEven(int number)
        {
            ++Calls;
            return number % 2 == 0;
        }
    }

    sealed class Holder
    {
        public int Least;
    }

    sealed class Strict(Func<bool> isThrowing)
    {
        public bool Passes(int number) =>
            !isThrowing() && number > 0 ? true : throw new InvalidOperationException("not yet");
    }

    /// <summary>
    /// Counts how often lambdas are evaluated
    /// </summary>
    static class Counting<T>
    {
        internal static int Calls { get; private set; }

        internal static Expression<Func<T, TResult>> In<TResult>(Expression<Func<T, TResult>> lambda) =>
            Expression.Lambda<Func<T, TResult>>(Expression.Call(typeof(Counting<T>), nameof(Of), [typeof(TResult)], lambda.Body), lambda.Parameters);

        public static TResult Of<TResult>(TResult value)
        {
            ++Calls;
            return value;
        }
    }
}
