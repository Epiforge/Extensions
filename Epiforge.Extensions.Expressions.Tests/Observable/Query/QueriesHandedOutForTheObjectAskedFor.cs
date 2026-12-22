namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query built with an object is handed out again only for that object, and not for another which merely equals it, wherever the query gives the object back, locks it, posts to it or finds something by it
/// </summary>
[TestClass]
public class QueriesHandedOutForTheObjectAskedFor
{
    sealed class CountingSynchronizationContext(int id) :
        SynchronizationContext
    {
        int sent;

        public int Id { get; } = id;

        public int Sent =>
            Volatile.Read(ref sent);

        public override bool Equals(object? obj) =>
            obj is CountingSynchronizationContext other && other.Id == Id;

        public override int GetHashCode() =>
            Id;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref sent);
            d(state);
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref sent);
            d(state);
        }
    }

    readonly struct Holding(Tagged held)
    {
        public Tagged Held { get; } = held;

        public override bool Equals(object? obj) =>
            obj is Holding other && other.Held.Equals(Held);

        public override int GetHashCode() =>
            Held.GetHashCode();
    }

    sealed class Tagged(int id, int rank = 0)
    {
        public int Id { get; set; } = id;

        public int Rank { get; } = rank;

        public override bool Equals(object? obj) =>
            obj is Tagged other && other.Id == Id;

        public override int GetHashCode() =>
            Id;
    }

    sealed class RefusingComparer<TKey> :
        IEqualityComparer<TKey>
        where TKey : notnull
    {
        internal bool Refuses;

        public bool Equals(TKey? x, TKey? y) =>
            Refuses ? throw new InvalidOperationException("asked") : EqualityComparer<TKey>.Default.Equals(x, y);

        public int GetHashCode(TKey obj) =>
            Refuses ? throw new InvalidOperationException("asked") : obj.GetHashCode();
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    static TElement Added<TElement>(IObservableCollectionQuery<TElement> query, bool prepends) =>
        prepends ? query[0] : query[query.Count - 1];

    static IObservableCollectionQuery<TElement> Adding<TElement>(IObservableCollectionQuery<TElement> source, bool prepends, TElement element) =>
        prepends ? source.ObservePrepend(element) : source.ObserveAppend(element);

    static void AssertEachIsAddedAsAskedFor<TElement>(bool prepends, TElement element, TElement equal, Func<TElement, TElement, bool> areOne)
    {
        Assert.AreEqual(element, equal);
        Assert.IsFalse(areOne(element, equal), "nothing tells the two apart, so this row does not try what it is for");
        var observer = CollectionObserverHelpers.Create();
        using (var source = observer.ObserveReadOnlyList(new ObservableRangeCollection<TElement>()))
        {
            using (var first = Adding(source, prepends, element))
            using (var second = Adding(source, prepends, equal))
            {
                Assert.IsTrue(areOne(element, Added(first, prepends)), "the first query does not hold what it was asked for");
                Assert.IsTrue(areOne(equal, Added(second, prepends)), "the second query holds what the first was asked for");
                first.Dispose();
                using var third = Adding(source, prepends, element);
                Assert.IsTrue(areOne(element, Added(third, prepends)), "a query asked for again does not hold what it was asked for");
                Assert.IsTrue(areOne(equal, Added(second, prepends)), "letting go of one query changed the other");
            }
            Assert.AreEqual(0, source.CachedObservableQueries, "a query let go of was kept");
        }
        Assert.AreEqual(0, observer.CachedObservableQueries);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObjectEqualToAnotherIsAddedItself(bool prepends) =>
        AssertEachIsAddedAsAskedFor(prepends, new Tagged(1), new Tagged(1), ReferenceEquals);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStringEqualToAnotherIsAddedItself(bool prepends) =>
        AssertEachIsAddedAsAskedFor(prepends, new string('a', 2), new string('a', 2), ReferenceEquals);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABoxedValueEqualToAnotherIsAddedItself(bool prepends) =>
        AssertEachIsAddedAsAskedFor<object>(prepends, 1, 1, ReferenceEquals);

    static void AssertOneQueryIsShared<TElement>(bool prepends, TElement element) =>
        AssertOneQueryIsShared(prepends, element, element);

    static void AssertOneQueryIsShared<TElement>(bool prepends, TElement element, TElement equal)
    {
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<TElement>());
        using (var first = Adding(source, prepends, element))
        using (var second = Adding(source, prepends, equal))
        {
            Assert.AreEqual(1, source.CachedObservableQueries, "a query was built again for what another was built for");
            first.Dispose();
            Assert.AreEqual(1, source.CachedObservableQueries, "a query still observed was let go of, or was never the one shared");
            Assert.AreEqual(element, Added(second, prepends));
        }
        Assert.AreEqual(0, source.CachedObservableQueries, "a query let go of was kept");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryIsSharedByThoseWhoAskForTheSame(bool prepends)
    {
        AssertOneQueryIsShared(prepends, new Tagged(1));
        AssertOneQueryIsShared(prepends, "a");
        AssertOneQueryIsShared<string?>(prepends, null);
        AssertOneQueryIsShared<object>(prepends, 1);
        AssertOneQueryIsShared(prepends, 1);
        AssertOneQueryIsShared(prepends, 1.0m);
        AssertOneQueryIsShared(prepends, Guid.NewGuid());
        AssertOneQueryIsShared<int?>(prepends, null);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryOfAStructureHoldingAReferenceIsSharedByEqualOnes(bool prepends) =>
        AssertOneQueryIsShared(prepends, new Holding(new Tagged(1)), new Holding(new Tagged(1)));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryOfATupleWithAStringIsSharedByEqualOnes(bool prepends) =>
        AssertOneQueryIsShared(prepends, (new string('a', 2), 1), (new string('a', 2), 1));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryOfAKeyValuePairIsSharedByEqualOnes(bool prepends) =>
        AssertOneQueryIsShared(prepends, new KeyValuePair<string, int>(new string('a', 2), 1), new KeyValuePair<string, int>(new string('a', 2), 1));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryOfAnObjectWhoseHashCodeChangedIsLetGoOf(bool prepends)
    {
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<Tagged>());
        var element = new Tagged(1);
        var query = Adding(source, prepends, element);
        element.Id = 2;
        query.Dispose();
        Assert.AreEqual(0, source.CachedObservableQueries, "the query let go of was kept");
    }

    [TestMethod]
    public void ARankOfAnObjectEqualToAnotherIsItsOwn()
    {
        var low = new Tagged(1, 10);
        var high = new Tagged(1, 20);
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<Tagged>([low, high]));
        using (var rankOfLow = source.ObserveRank(low, element => element.Rank, false))
        using (var rankOfHigh = source.ObserveRank(high, element => element.Rank, false))
        using (var rankOfNeither = source.ObserveRank(new Tagged(1, 30), element => element.Rank, false))
        {
            Assert.AreEqual((null, (0, 1)), rankOfLow.Evaluation);
            Assert.AreEqual((null, (1, 1)), rankOfHigh.Evaluation, "the rank of one object was handed out for another which equals it");
            Assert.IsNotNull(rankOfNeither.Evaluation.Fault, "the rank of one object was handed out for another which equals it and is not in the source");
        }
        Assert.AreEqual(0, source.CachedObservableQueries);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryUsingASyncRootUsesTheOneAskedFor(bool eventually)
    {
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<int>([1]));
        IObservableCollectionQuery<int> Using(object syncRoot) =>
            eventually ? source.ObserveUsingSyncRootEventually(syncRoot) : source.ObserveUsingSyncRoot(syncRoot);
        var firstRoot = new Tagged(1);
        var secondRoot = new Tagged(1);
        using (var first = Using(firstRoot))
        using (var second = Using(secondRoot))
        using (var again = Using(secondRoot))
        {
            Assert.AreSame(firstRoot, ((ICollection)first).SyncRoot);
            Assert.AreSame(secondRoot, ((ICollection)second).SyncRoot, "the query locks an object which merely equals the one it was asked to lock");
            Assert.AreEqual(2, source.CachedObservableQueries);
        }
        Assert.AreEqual(0, source.CachedObservableQueries);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryUsingASynchronizationCallbackPassesTheContextAskedFor(bool eventually)
    {
        var collection = new ObservableRangeCollection<int>([1]);
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyList(collection);
        var passed = new ConcurrentQueue<object>();
        CollectionSynchronizationCallback callback = (synchronized, context, accessMethod, writeAccess) =>
        {
            passed.Enqueue(context);
            accessMethod();
        };
        IObservableCollectionQuery<int> Using(object context) =>
            eventually ? source.ObserveUsingSynchronizationCallbackEventually(context, callback) : source.ObserveUsingSynchronizationCallback(context, callback);
        var firstContext = new Tagged(1);
        var secondContext = new Tagged(1);
        using (var first = Using(firstContext))
        using (var second = Using(secondContext))
        using (var again = Using(secondContext))
        {
            Assert.AreEqual(2, source.CachedObservableQueries, "a query passing one context was handed out for another which equals it");
            collection.Add(2);
            Assert.IsTrue(SpinWait.SpinUntil(() => passed.Any(context => ReferenceEquals(context, firstContext)) && passed.Any(context => ReferenceEquals(context, secondContext)), patience), "a context asked for was never passed");
        }
        Assert.AreEqual(0, source.CachedObservableQueries);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACollectionQueryUsingASynchronizationContextUsesTheOneAskedFor(bool eventually)
    {
        var collection = new ObservableRangeCollection<int>([1]);
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyList(collection);
        IDisposable Using(SynchronizationContext context) =>
            eventually ? source.ObserveUsingSynchronizationContextEventually(context) : source.ObserveUsingSynchronizationContext(context);
        AssertEachContextIsUsed(Using, () => collection.Add(2), () => source.CachedObservableQueries);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADictionaryQueryUsingASynchronizationContextUsesTheOneAskedFor(bool eventually)
    {
        var dictionary = new ObservableDictionary<int, int> { { 1, 1 } };
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(dictionary);
        IDisposable Using(SynchronizationContext context) =>
            eventually ? source.ObserveUsingSynchronizationContextEventually(context) : source.ObserveUsingSynchronizationContext(context);
        AssertEachContextIsUsed(Using, () => dictionary.Add(2, 2), () => source.CachedObservableQueries);
    }

    static void AssertEachContextIsUsed(Func<SynchronizationContext, IDisposable> observeUsing, Action change, Func<int> cached)
    {
        var firstContext = new CountingSynchronizationContext(1);
        var secondContext = new CountingSynchronizationContext(1);
        using (observeUsing(firstContext))
        using (observeUsing(secondContext))
        using (observeUsing(secondContext))
        {
            Assert.AreEqual(2, cached(), "a query using one context was handed out for another which equals it");
            var (sentToFirst, sentToSecond) = (firstContext.Sent, secondContext.Sent);
            change();
            Assert.IsTrue(SpinWait.SpinUntil(() => firstContext.Sent > sentToFirst && secondContext.Sent > sentToSecond, patience), "the change was not sent to a context asked for");
        }
        Assert.AreEqual(0, cached());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AValueForAKeyTheDictionaryHoldsApartFromAnEqualOneIsItsOwn(bool notFoundIsDefault)
    {
        var one = new Tagged(1);
        var two = new Tagged(1);
        var source = new ObservableDictionary<Tagged, string>((IEqualityComparer<Tagged>)(object)ReferenceEqualityComparer.Instance) { { one, "one" }, { two, "two" } };
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
        IObservableScalarQuery<string> ValueFor(Tagged key) =>
            notFoundIsDefault ? sourceQuery.ObserveValueForOrDefault(key) : sourceQuery.ObserveValueFor(key);
        using (var valueForOne = ValueFor(one))
        using (var valueForTwo = ValueFor(two))
        using (var again = ValueFor(two))
        {
            Assert.AreEqual("one", valueForOne.Evaluation.Result);
            Assert.AreEqual("two", valueForTwo.Evaluation.Result, "the value for one key was handed out for another the dictionary holds apart from it");
            Assert.AreEqual(2, sourceQuery.CachedObservableQueries);
            source[two] = "zwei";
            Assert.AreEqual("one", valueForOne.Evaluation.Result);
            Assert.AreEqual("zwei", valueForTwo.Evaluation.Result);
        }
        Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
    }

    static void AssertAValueForAKeyAsksNothingOfTheDictionarysComparer<TKey>(TKey key)
        where TKey : notnull
    {
        var comparer = new RefusingComparer<TKey>();
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(new ObservableDictionary<TKey, int>(comparer) { { key, 1 } });
        var first = sourceQuery.ObserveValueFor(key);
        comparer.Refuses = true;
        var second = sourceQuery.ObserveValueFor(key);
        first.Dispose();
        second.Dispose();
        comparer.Refuses = false;
        Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
    }

    [TestMethod]
    public void AValueForAKeyIsFoundAgainAndLetGoOfWithoutAskingTheDictionarysComparer()
    {
        AssertAValueForAKeyAsksNothingOfTheDictionarysComparer("a");
        AssertAValueForAKeyAsksNothingOfTheDictionarysComparer(1);
    }

    [TestMethod]
    public void AValueForAKeyHeldByReferenceWhoseHashCodeChangedIsLetGoOf()
    {
        var one = new Tagged(1);
        var source = new ObservableDictionary<Tagged, string>((IEqualityComparer<Tagged>)(object)ReferenceEqualityComparer.Instance) { { one, "one" } };
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
        var valueFor = sourceQuery.ObserveValueFor(one);
        one.Id = 2;
        valueFor.Dispose();
        Assert.AreEqual(0, sourceQuery.CachedObservableQueries, "the query let go of was kept");
        one.Id = 1;
        using var again = sourceQuery.ObserveValueFor(one);
        source[one] = "uno";
        Assert.AreEqual("uno", again.Evaluation.Result, "the query handed out does not follow the dictionary");
    }

    [TestMethod]
    public void AValueForAKeyIsSharedByEqualKeysTheDictionaryHoldsAsOne()
    {
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(new ObservableDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "aa", 1 } });
        using (var first = sourceQuery.ObserveValueFor(new string('a', 2)))
        using (var second = sourceQuery.ObserveValueFor(new string('a', 2)))
            Assert.AreEqual(1, sourceQuery.CachedObservableQueries, "a query was built again for a key equal to another's");
        Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
    }
}
