namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Aggregates and transforms, which can only be evaluated whole, evaluate what they first read without holding what they are built over, again where that changed meanwhile, and holding it once three evaluations were spoiled so, so that a build ends though its source never rests
/// </summary>
[TestClass]
public class QueriesEvaluatedAgainAsTheirSourceChanges
{
    sealed class RefusingDictionary :
        IReadOnlyDictionary<string, int>
    {
        public int Count =>
            1;

        public IEnumerable<string> Keys =>
            ["a"];

        public int this[string key] =>
            1;

        public IEnumerable<int> Values =>
            [1];

        public bool ContainsKey(string key) =>
            key is "a";

        public IEnumerator<KeyValuePair<string, int>> GetEnumerator() =>
            throw new InvalidOperationException("refused");

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public bool TryGetValue(string key, out int value)
        {
            value = 1;
            return ContainsKey(key);
        }
    }

    sealed class RefusingList :
        IReadOnlyList<int>
    {
        public int Count =>
            1;

        public int this[int index] =>
            1;

        public IEnumerator<int> GetEnumerator() =>
            throw new InvalidOperationException("refused");

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A function which, each time it is first called, has another thread change the source and waits a moment for it, keeping whether that thread ended meanwhile
    /// </summary>
    sealed class Spoiler(Action change, int times)
    {
        readonly ConcurrentQueue<Thread> threads = new();
        int calls;

        internal ConcurrentQueue<bool> Ended { get; } = new();

        internal int Pass(int value)
        {
            if (Interlocked.Increment(ref calls) > times)
                return value;
            var thread = new Thread(() => change()) { IsBackground = true };
            threads.Enqueue(thread);
            thread.Start();
            Ended.Enqueue(thread.Join(TimeSpan.FromSeconds(1)));
            return value;
        }

        internal void Settle()
        {
            foreach (var thread in threads)
                Assert.IsTrue(thread.Join(FrozenThreads.Bound));
        }
    }

    const string aggregate = "aggregate";
    const string dictionaryAggregate = "dictionary aggregate";
    const string grouping = "grouping";
    const string transform = "transform";

    static readonly FieldInfo hearing = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("Hearing", BindingFlags.Static | BindingFlags.NonPublic)!;

    static CollectionObserver Observer(bool observesElementsDirectly = false) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    /// <summary>
    /// A source which announces without holding itself, as one observing its elements itself does, may do so just as a query it is being taken up by ends that: the change is then delivered to the query rather than kept where nothing would take it
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [Timeout(60000)]
    [DataRow(aggregate)]
    [DataRow(grouping)]
    public void AChangeAnnouncedAsABuildEndsIsTaken(string kind)
    {
        var observer = Observer(true);
        TestPerson[] people = [new("a"), new("bb"), new("ccc")];
        using var hears = new ManualResetEventSlim();
        using var built = new ManualResetEventSlim();
        var changer = 0;
        var waitedForTheBuild = false;
        hearing.SetValue(null, (Action<object>)(eventArguments =>
        {
            if (eventArguments is NotifyCollectionChangedEventArgs && Environment.CurrentManagedThreadId == Volatile.Read(ref changer))
            {
                hears.Set();
                waitedForTheBuild = built.Wait(FrozenThreads.Bound);
            }
        }));
        try
        {
            using var root = observer.ObserveReadOnlyList(new ObservableCollection<TestPerson>(people));
            using var source = root.ObserveSelect(person => person.Name!.Length);
            Thread? changing = null;
            var isHeard = false;
            Func<int, int> read = value =>
            {
                if (value == 2 && changing is null)
                {
                    changing = new(() =>
                    {
                        Volatile.Write(ref changer, Environment.CurrentManagedThreadId);
                        people[0].Name = "dddddddddd";
                    })
                    { IsBackground = true };
                    changing.Start();
                    isHeard = hears.Wait(FrozenThreads.Bound);
                }
                return value;
            };
            IDisposable query;
            Func<int> total;
            if (kind is grouping)
            {
                var groups = source.ObserveGroupBy(value => read(value));
                (query, total) = (groups, () => groups.Where(group => group.Count > 0).Sum(group => group.Key));
            }
            else
            {
                var sum = source.ObserveAggregate(() => 0, (sum, value) => sum + read(value), sum => sum);
                (query, total) = (sum, () => sum.Evaluation.Result);
            }
            built.Set();
            using (query)
            {
                Assert.IsTrue(isHeard, "the source announced nothing as the query was built");
                Assert.IsTrue(changing!.Join(FrozenThreads.Bound), "the change never ended");
                Assert.IsTrue(waitedForTheBuild, "the change was delivered before the build ended");
                Assert.AreEqual(15, total());
            }
        }
        finally
        {
            hearing.SetValue(null, null);
        }
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(aggregate)]
    [DataRow(dictionaryAggregate)]
    [DataRow(transform)]
    public void ASourceIsHeldOnceThreeEvaluationsWereSpoiled(string kind)
    {
        var observer = Observer();
        var list = new ObservableCollection<int>();
        var dictionary = new ObservableDictionary<int, int>();
        using var listQuery = observer.ObserveReadOnlyList(list);
        using var dictionaryQuery = observer.ObserveReadOnlyDictionary(dictionary);
        using var count = listQuery.ObserveCount();
        var spoiler = new Spoiler(() =>
        {
            if (kind is dictionaryAggregate)
                dictionary.Add(dictionary.Count, 1);
            else
                list.Add(1);
        }, 4);
        using var query = kind switch
        {
            aggregate => listQuery.ObserveAggregate(() => 0, (total, element) => total + element, spoiler.Pass),
            dictionaryAggregate => dictionaryQuery.ObserveAggregate(() => 0, (total, key, value) => total + value, spoiler.Pass),
            _ => count.ObserveTransform(value => spoiler.Pass(value))
        };
        spoiler.Settle();
        Assert.AreEqual("True,True,True,False", string.Join(",", spoiler.Ended));
        Assert.AreEqual((null, 4), query.Evaluation);
    }

    /// <summary>
    /// Builds an aggregate whose function changes the source so many times, one for each evaluation, once another thread has where that is specified, yielding whether the build ended rather than being refused
    /// </summary>
    static bool Builds(int changes, bool isChangedByAnother)
    {
        var list = new ObservableCollection<int>();
        using var source = Observer().ObserveReadOnlyList(list);
        try
        {
            using var query = source.ObserveAggregate(() => 0, (total, element) => total + element, total =>
            {
                if (isChangedByAnother)
                {
                    isChangedByAnother = false;
                    var thread = new Thread(() => list.Add(1)) { IsBackground = true };
                    thread.Start();
                    Assert.IsTrue(thread.Join(FrozenThreads.Bound));
                }
                else if (changes > 0)
                {
                    --changes;
                    list.Add(1);
                }
                return total;
            });
            Assert.AreEqual((null, list.Count), query.Evaluation);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// A build is refused once what it runs has changed its source so many times, each as it takes the change before, and a change another thread makes is none of those
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    public void ABuildMayMakeAsManyChangesWhereAnotherThreadMakesOneToo()
    {
        var most = 1;
        var refused = 1 << 14;
        Assert.IsFalse(Builds(refused, false));
        while (refused - most > 1)
        {
            var changes = (most + refused) / 2;
            if (Builds(changes, false))
                most = changes;
            else
                refused = changes;
        }
        Assert.IsTrue(Builds(most, true));
    }

    [TestMethod]
    [Timeout(60000)]
    public void ThreadsBuildTransformsOfEachOthersSources()
    {
        var observer = Observer();
        using var leftList = observer.ObserveReadOnlyList(new ObservableCollection<int>([1, 2, 3]));
        using var rightList = observer.ObserveReadOnlyList(new ObservableCollection<int>([1, 2, 3, 4]));
        using var left = leftList.ObserveCount();
        using var right = rightList.ObserveCount();
        using var met = new Barrier(2);
        var meetings = 0;
        Func<int, IObservableScalarQuery<int>, int> cross = (value, other) =>
        {
            if (met.SignalAndWait(FrozenThreads.Bound))
                Interlocked.Increment(ref meetings);
            using var read = other.ObserveTransform(count => count + 1);
            return value * 10 + read.Evaluation.Result;
        };
        IObservableScalarQuery<int> ofLeft = null!, ofRight = null!;
        Assert.AreEqual("", FrozenThreads.Run(() => ofLeft = left.ObserveTransform(value => cross(value, right)), () => ofRight = right.ObserveTransform(value => cross(value, left))));
        Assert.AreEqual(2, meetings);
        Assert.AreEqual((null, 35), ofLeft.Evaluation);
        Assert.AreEqual((null, 44), ofRight.Evaluation);
        ofLeft.Dispose();
        ofRight.Dispose();
    }

    /// <summary>
    /// What a source of the consumer's throws as it is read is what the aggregate faults with, and not thrown to whoever builds it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASourceWhichRefusesToBeReadIsAFaultOfTheAggregate(bool isOfDictionary)
    {
        var observer = Observer();
        using var listQuery = observer.ObserveReadOnlyList(new RefusingList());
        using var dictionaryQuery = observer.ObserveReadOnlyDictionary(new RefusingDictionary());
        using var query = isOfDictionary ? dictionaryQuery.ObserveAggregate(() => 0, (total, key, value) => total + value, total => total) : listQuery.ObserveAggregate(() => 0, (total, element) => total + element, total => total);
        Assert.AreEqual("refused", query.Evaluation.Fault?.Message);
    }
}
