namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries built over another query, which must go on holding what that other does though a handler a consumer added to it throws, whenever that handler was added
/// </summary>
[TestClass]
public class QueriesBuiltOverQueriesWhoseHandlersThrow
{
    sealed class Inline :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    static (IDisposable Built, Func<string> Held, string Expected) OverDictionary(string kind, IObservableDictionaryQuery<int, int> query, SynchronizationContext context)
    {
        switch (kind)
        {
            case "where":
                var where = query.ObserveWhere((key, value) => value > 0);
                return (where, () => $"{where.Count}", "1");
            case "select":
                var select = query.ObserveSelect((key, value) => key, (key, value) => value * 2, EqualityComparer<int>.Default);
                return (select, () => $"{select.Count}", "1");
            case "cast":
                var cast = query.ObserveCast<object>();
                return (cast, () => $"{cast.Count}", "1");
            case "of type":
                var ofType = query.ObserveOfType<object>();
                return (ofType, () => $"{ofType.Count}", "1");
            case "concurrently":
                var concurrently = query.ObserveConcurrently();
                return (concurrently, () => $"{concurrently.Count}", "1");
            case "using synchronization context":
                var usingContext = query.ObserveUsingSynchronizationContext(context);
                return (usingContext, () => $"{usingContext.Count}", "1");
            case "using synchronization context eventually":
                var usingContextEventually = query.ObserveUsingSynchronizationContextEventually(context);
                return (usingContextEventually, () => $"{usingContextEventually.Count}", "1");
            case "to collection":
                var toCollection = query.ObserveToCollection();
                return (toCollection, () => $"{toCollection.Count}", "1");
            case "aggregate":
                var aggregate = query.ObserveAggregate(() => 0, (accumulated, key, value) => accumulated + value, accumulated => accumulated);
                return (aggregate, () => $"{aggregate.Evaluation.Result}", "31");
            case "all":
                var all = query.ObserveAll((key, value) => value < 30);
                return (all, () => $"{all.Evaluation.Result}", "False");
            case "any":
                var any = query.ObserveAny();
                return (any, () => $"{any.Evaluation.Result}", "True");
            case "any which":
                var anyWhich = query.ObserveAny((key, value) => value > 30);
                return (anyWhich, () => $"{anyWhich.Evaluation.Result}", "True");
            case "count":
                var count = query.ObserveCount();
                return (count, () => $"{count.Evaluation.Result}", "1");
            case "count which":
                var countWhich = query.ObserveCount((key, value) => value > 30);
                return (countWhich, () => $"{countWhich.Evaluation.Result}", "1");
            case "first or default":
                var first = query.ObserveFirstOrDefault();
                return (first, () => $"{first.Evaluation.Result.Key}", "3");
            case "value for or default":
                var valueFor = query.ObserveValueForOrDefault(3);
                return (valueFor, () => $"{valueFor.Evaluation.Result}", "31");
            case "sum":
                var sum = query.ObserveSum();
                return (sum, () => $"{sum.Evaluation.Result}", "31");
            default:
                var max = query.ObserveMax();
                return (max, () => $"{max.Evaluation.Result}", "31");
        }
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("cast")]
    [DataRow("of type")]
    [DataRow("concurrently")]
    [DataRow("using synchronization context")]
    [DataRow("using synchronization context eventually")]
    [DataRow("to collection")]
    [DataRow("aggregate")]
    [DataRow("all")]
    [DataRow("any")]
    [DataRow("any which")]
    [DataRow("count")]
    [DataRow("count which")]
    [DataRow("first or default")]
    [DataRow("value for or default")]
    [DataRow("sum")]
    [DataRow("max")]
    public void AQueryBuiltOverADictionaryQueryHoldsWhatItDoesThoughAHandlerAddedToItBeforeThrows(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var outer = SynchronizationContext.Current;
        var context = new Inline();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var dictionary = new ObservableDictionary<int, int>();
            using var dictionaryQuery = ElementObservation.Observer(true).ObserveReadOnlyDictionary(dictionary);
            using var query = dictionaryQuery.ObserveSelect((key, value) => key, (key, value) => value + 1, EqualityComparer<int>.Default);
            void throwing(object? sender, NotifyDictionaryChangedEventArgs<int, int> e) =>
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<int, int>>>(throwing);
            var (built, held, expected) = OverDictionary(kind, query, context);
            using (built)
            {
                try
                {
                    dictionary.Add(3, 30);
                }
                catch (InvalidOperationException)
                {
                }
                ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged -= throwing;
                Assert.AreEqual(1, query.Count, "the query whose handler threw did not hold what its source does");
                Assert.AreEqual(expected, held(), "a query built over a dictionary query did not hold what it does, a handler added to it before having thrown");
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(outer);
        }
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("cast")]
    public void ADictionaryQueryDescribesItsChangesWhileAQueryBuiltOverItIsAllThatListens(string kind)
    {
        var dictionary = new ObservableDictionary<int, int>();
        using var dictionaryQuery = ElementObservation.Observer(true).ObserveReadOnlyDictionary(dictionary);
        using var query = kind switch
        {
            "where" => dictionaryQuery.ObserveWhere((key, value) => value > 0),
            "select" => dictionaryQuery.ObserveSelect((key, value) => key, (key, value) => value + 1, EqualityComparer<int>.Default),
            _ => dictionaryQuery.ObserveCast<int>()
        };
        void handling(object? sender, NotifyDictionaryChangedEventArgs<int, int> e)
        {
        }
        using var count = query.ObserveCount();
        dictionary.Add(1, 10);
        Assert.AreEqual(1, count.Evaluation.Result, "a query built over a dictionary query, being all that listened to it, did not hold its change");
        ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged += handling;
        dictionary.Add(2, 20);
        Assert.AreEqual(2, count.Evaluation.Result, "a query built over a dictionary query did not hold its change once a handler had been added to that query as well");
        ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged -= handling;
        dictionary.Add(3, 30);
        Assert.AreEqual(3, count.Evaluation.Result, "a query built over a dictionary query did not hold its change once the only handler of that query had been removed");
        using (var second = query.ObserveAny())
            dictionary.Add(4, 40);
        dictionary.Add(5, 50);
        Assert.AreEqual(5, count.Evaluation.Result, "a query built over a dictionary query did not hold its change once another query built over the same one had been disposed of");
    }

    [TestMethod]
    public void AQueryBuiltOverADictionaryQueryIsBroughtUpToDateBeforeThatQuerysHandlersAreCalled()
    {
        var dictionary = new ObservableDictionary<int, int>();
        using var dictionaryQuery = ElementObservation.Observer(true).ObserveReadOnlyDictionary(dictionary);
        using var query = dictionaryQuery.ObserveSelect((key, value) => key, (key, value) => value + 1, EqualityComparer<int>.Default);
        using var before = query.ObserveWhere((key, value) => value > 0);
        using var countBefore = query.ObserveCount();
        var seen = new List<string>();
        IObservableDictionaryQuery<int, int>? after = null;
        IObservableScalarQuery<int>? countAfter = null;
        void handling(object? sender, NotifyDictionaryChangedEventArgs<int, int> e) =>
            seen.Add($"before {before.Count} {countBefore.Evaluation.Result} after {after!.Count} {countAfter!.Evaluation.Result}");
        ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged += handling;
        using (after = query.ObserveWhere((key, value) => value > 1))
        using (countAfter = query.ObserveAny().ObserveTransform(any => any ? 1 : 0))
        {
            dictionary.Add(3, 30);
            ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged -= handling;
        }
        CollectionAssert.AreEqual(new[] { "before 1 1 after 1 1" }, seen, "a handler of a dictionary query did not find the queries built over it, before and after the handler was added, already holding the change it was told of");
    }

    static (IDisposable Built, Func<string> Held, string Expected) OverCollection(string kind, IObservableCollectionQuery<int> query, SynchronizationContext context)
    {
        switch (kind)
        {
            case "append":
                var append = query.ObserveAppend(9);
                return (append, () => $"{append.Count}", "2");
            case "prepend":
                var prepend = query.ObservePrepend(9);
                return (prepend, () => $"{prepend.Count}", "2");
            case "slice":
                var slice = query.ObserveSlice(0..1);
                return (slice, () => $"{slice.Count}", "1");
            case "individual changes":
                var individualChanges = query.ObserveIndividualChanges();
                return (individualChanges, () => $"{individualChanges.Count}", "1");
            case "using sync root":
                var usingSyncRoot = query.ObserveUsingSyncRoot(new object());
                return (usingSyncRoot, () => $"{usingSyncRoot.Count}", "1");
            case "using sync root eventually":
                var eventualRoot = new object();
                var usingSyncRootEventually = query.ObserveUsingSyncRootEventually(eventualRoot);
                return (usingSyncRootEventually, () => { lock (eventualRoot) return $"{usingSyncRootEventually.Count}"; }, "1");
            case "using synchronization callback":
                var usingCallback = query.ObserveUsingSynchronizationCallback(new object(), (collection, callbackContext, accessMethod, writeAccess) => accessMethod());
                return (usingCallback, () => $"{usingCallback.Count}", "1");
            case "using synchronization callback eventually":
                var eventualAccess = new object();
                var usingCallbackEventually = query.ObserveUsingSynchronizationCallbackEventually(eventualAccess, (collection, callbackContext, accessMethod, writeAccess) => { lock (callbackContext) accessMethod(); });
                return (usingCallbackEventually, () => { lock (eventualAccess) return $"{usingCallbackEventually.Count}"; }, "1");
            case "using synchronization context":
                var usingContext = query.ObserveUsingSynchronizationContext(context);
                return (usingContext, () => $"{usingContext.Count}", "1");
            case "using synchronization context eventually":
                var usingContextEventually = query.ObserveUsingSynchronizationContextEventually(context);
                return (usingContextEventually, () => $"{usingContextEventually.Count}", "1");
            case "aggregate":
                var aggregate = query.ObserveAggregate(() => 0, (accumulated, element) => accumulated + element, accumulated => accumulated);
                return (aggregate, () => $"{aggregate.Evaluation.Result}", "4");
            case "all":
                var all = query.ObserveAll(element => element < 4);
                return (all, () => $"{all.Evaluation.Result}", "False");
            case "any":
                var any = query.ObserveAny();
                return (any, () => $"{any.Evaluation.Result}", "True");
            case "any which":
                var anyWhich = query.ObserveAny(element => element > 3);
                return (anyWhich, () => $"{anyWhich.Evaluation.Result}", "True");
            case "average":
                var average = query.ObserveAverage(element => (double)element);
                return (average, () => $"{average.Evaluation.Result}", "4");
            case "sum":
                var sum = query.ObserveSum();
                return (sum, () => $"{sum.Evaluation.Result}", "4");
            case "max":
                var max = query.ObserveMax();
                return (max, () => $"{max.Evaluation.Result}", "4");
            case "element at or default":
                var elementAt = query.ObserveElementAtOrDefault(0);
                return (elementAt, () => $"{elementAt.Evaluation.Result}", "4");
            case "element at for count":
                var elementAtForCount = query.ObserveElementAt(count => count - 1);
                return (elementAtForCount, () => $"{elementAtForCount.Evaluation.Result}", "4");
            case "first or default":
                var first = query.ObserveFirstOrDefault();
                return (first, () => $"{first.Evaluation.Result}", "4");
            default:
                var rank = query.ObserveRank(4, element => (IComparable)element, false);
                return (rank, () => $"{rank.Evaluation.Result.Tied}", "1");
        }
    }

    [TestMethod]
    [DataRow("append")]
    [DataRow("prepend")]
    [DataRow("slice")]
    [DataRow("individual changes")]
    [DataRow("using sync root")]
    [DataRow("using sync root eventually")]
    [DataRow("using synchronization callback")]
    [DataRow("using synchronization callback eventually")]
    [DataRow("using synchronization context")]
    [DataRow("using synchronization context eventually")]
    [DataRow("aggregate")]
    [DataRow("all")]
    [DataRow("any")]
    [DataRow("any which")]
    [DataRow("average")]
    [DataRow("sum")]
    [DataRow("max")]
    [DataRow("element at or default")]
    [DataRow("element at for count")]
    [DataRow("first or default")]
    [DataRow("rank")]
    public void AQueryBuiltOverACollectionQueryHoldsWhatItDoesThoughAHandlerAddedToItBeforeThrows(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var outer = SynchronizationContext.Current;
        var context = new Inline();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var list = new ObservableRangeCollection<int>();
            using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
            using var query = listQuery.ObserveSelect(element => element + 1);
            void throwing(object? sender, NotifyCollectionChangedEventArgs e) =>
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
            var (built, held, expected) = OverCollection(kind, query, context);
            using (built)
            {
                try
                {
                    list.Add(3);
                }
                catch (InvalidOperationException)
                {
                }
                query.CollectionChanged -= throwing;
                Assert.AreEqual(1, query.Count, "the query whose handler threw did not hold what its source does");
                SpinWait.SpinUntil(() => held() == expected, TimeSpan.FromSeconds(5));
                Assert.AreEqual(expected, held(), "a query built over a collection query did not hold what it does, a handler added to it before having thrown");
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(outer);
        }
    }

    [TestMethod]
    public void AQueryBuiltOverACollectionQueryIsBroughtUpToDateBeforeThatQuerysHandlersAreCalled()
    {
        var list = new ObservableRangeCollection<int>();
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var query = listQuery.ObserveSelect(element => element + 1);
        using var before = query.ObserveAppend(9);
        using var anyBefore = query.ObserveAny();
        var seen = new List<string>();
        IObservableCollectionQuery<int>? after = null;
        IObservableScalarQuery<int>? maxAfter = null;
        void handling(object? sender, NotifyCollectionChangedEventArgs e) =>
            seen.Add($"before {before.Count} {anyBefore.Evaluation.Result} after {after!.Count} {maxAfter!.Evaluation.Result}");
        query.CollectionChanged += handling;
        using (after = query.ObserveIndividualChanges())
        using (maxAfter = query.ObserveMax())
        {
            list.Add(3);
            query.CollectionChanged -= handling;
        }
        CollectionAssert.AreEqual(new[] { "before 2 True after 1 4" }, seen, "a handler of a collection query did not find the queries built over it, before and after the handler was added, already holding the change it was told of");
    }

    [TestMethod]
    [DataRow("collection")]
    [DataRow("collection property")]
    [DataRow("dictionary")]
    [DataRow("dictionary boxed")]
    [DataRow("dictionary as collection")]
    [DataRow("scalar")]
    public void AHandlerAddedThroughOneReferenceToAQueryIsCalledThoughAHandlerAddedThroughAnotherThrows(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>();
        var dictionary = new ObservableDictionary<int, int>();
        var collectionObserver = ElementObservation.Observer(true);
        using var listQuery = collectionObserver.ObserveReadOnlyList(list);
        using var dictionaryQuery = collectionObserver.ObserveReadOnlyDictionary(dictionary);
        using var firstCollection = listQuery.ObserveSelect(element => element + 1);
        using var secondCollection = listQuery.ObserveSelect(element => element + 1);
        using var firstDictionary = dictionaryQuery.ObserveWhere((key, value) => value > 0);
        using var secondDictionary = dictionaryQuery.ObserveWhere((key, value) => value > 0);
        using var firstScalar = listQuery.ObserveCount();
        using var secondScalar = listQuery.ObserveCount();
        var called = 0;
        switch (kind)
        {
            case "collection":
                firstCollection.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
                secondCollection.CollectionChanged += (sender, e) => ++called;
                break;
            case "collection property":
                firstCollection.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
                secondCollection.PropertyChanged += (sender, e) => ++called;
                break;
            case "dictionary":
                ((INotifyDictionaryChanged<int, int>)firstDictionary).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<int, int>>>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
                ((INotifyDictionaryChanged<int, int>)secondDictionary).DictionaryChanged += (sender, e) => ++called;
                break;
            case "dictionary boxed":
                ((INotifyDictionaryChanged)firstDictionary).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
                ((INotifyDictionaryChanged)secondDictionary).DictionaryChanged += (sender, e) => ++called;
                break;
            case "dictionary as collection":
                ((INotifyCollectionChanged)firstDictionary).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
                ((INotifyCollectionChanged)secondDictionary).CollectionChanged += (sender, e) => ++called;
                break;
            default:
                firstScalar.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
                secondScalar.PropertyChanged += (sender, e) => ++called;
                break;
        }
        try
        {
            list.Add(3);
        }
        catch (InvalidOperationException)
        {
        }
        try
        {
            dictionary.Add(3, 30);
        }
        catch (InvalidOperationException)
        {
        }
        Assert.AreNotEqual(0, called, "a handler added through one reference to a query was not called, a handler added through another reference to the same query having thrown");
    }

    [TestMethod]
    [DataRow("all")]
    [DataRow("any which")]
    [DataRow("average")]
    [DataRow("sum")]
    [DataRow("rank")]
    [DataRow("transform")]
    [DataRow("dictionary all")]
    [DataRow("dictionary any which")]
    public void AQueryHoldsWhatItsSourceDoesThoughAHandlerOfAQueryItBuildsForItselfThrows(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>();
        var dictionary = new ObservableDictionary<int, int>();
        var collectionObserver = ElementObservation.Observer(true);
        using var listQuery = collectionObserver.ObserveReadOnlyList(list);
        using var dictionaryQuery = collectionObserver.ObserveReadOnlyDictionary(dictionary);
        void throwing(object? sender, EventArgs e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler threw"));
        IDisposable shared;
        IDisposable built;
        Func<string> held;
        string expected;
        switch (kind)
        {
            case "all":
                var unmatched = listQuery.ObserveWhere(element => !(element < 3));
                unmatched.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
                var all = listQuery.ObserveAll(element => element < 3);
                (shared, built, held, expected) = (unmatched, all, () => $"{all.Evaluation.Result}", "False");
                break;
            case "any which":
                var matched = listQuery.ObserveWhere(element => element > 2);
                matched.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
                var anyWhich = listQuery.ObserveAny(element => element > 2);
                (shared, built, held, expected) = (matched, anyWhich, () => $"{anyWhich.Evaluation.Result}", "True");
                break;
            case "average":
                var averaged = listQuery.ObserveSelect(element => (double)element);
                averaged.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
                var average = listQuery.ObserveAverage(element => (double)element);
                (shared, built, held, expected) = (averaged, average, () => $"{average.Evaluation.Result}", "3");
                break;
            case "sum":
                var summed = listQuery.ObserveSelect(element => element * 2);
                summed.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
                var sum = listQuery.ObserveSum(element => element * 2);
                (shared, built, held, expected) = (summed, sum, () => $"{sum.Evaluation.Result}", "6");
                break;
            case "rank":
                var ordered = listQuery.ObserveOrderBy(element => (IComparable)element);
                ordered.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
                var rank = listQuery.ObserveRank(3, element => (IComparable)element, false);
                (shared, built, held, expected) = (ordered, rank, () => $"{rank.Evaluation.Result.Tied}", "1");
                break;
            case "transform":
                var counted = listQuery.ObserveCount();
                counted.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>(throwing);
                var transform = listQuery.ObserveCount().ObserveTransform(count => count * 2);
                (shared, built, held, expected) = (counted, transform, () => $"{transform.Evaluation.Result}", "2");
                break;
            case "dictionary all":
                var unmatchedPairs = dictionaryQuery.ObserveWhere((key, value) => !(value < 30));
                ((INotifyDictionaryChanged<int, int>)unmatchedPairs).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<int, int>>>(throwing);
                var dictionaryAll = dictionaryQuery.ObserveAll((key, value) => value < 30);
                (shared, built, held, expected) = (unmatchedPairs, dictionaryAll, () => $"{dictionaryAll.Evaluation.Result}", "False");
                break;
            default:
                var matchedPairs = dictionaryQuery.ObserveWhere((key, value) => value > 20);
                ((INotifyDictionaryChanged<int, int>)matchedPairs).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<int, int>>>(throwing);
                var dictionaryAnyWhich = dictionaryQuery.ObserveAny((key, value) => value > 20);
                (shared, built, held, expected) = (matchedPairs, dictionaryAnyWhich, () => $"{dictionaryAnyWhich.Evaluation.Result}", "True");
                break;
        }
        using (shared)
        using (built)
        {
            try
            {
                list.Add(3);
            }
            catch (InvalidOperationException)
            {
            }
            try
            {
                dictionary.Add(3, 30);
            }
            catch (InvalidOperationException)
            {
            }
            Assert.AreEqual(expected, held(), "a query did not hold what its source does, a handler of a query it builds for itself, added through another reference to that query, having thrown");
        }
    }

    [TestMethod]
    [DataRow("rank")]
    [DataRow("transform")]
    [DataRow("lookup")]
    [DataRow("lookup boxed")]
    public void AQueryIsToldOfAChangeThoughAHandlerOfAnotherQueryBuiltOverTheSameOneThrows(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>();
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        void throwing(object? sender, EventArgs e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler threw"));
        var called = 0;
        IDisposable first;
        IDisposable second;
        Func<string> held;
        string expected;
        switch (kind)
        {
            case "rank":
                list.Add(4);
                var firstRank = listQuery.ObserveRank(3, element => (IComparable)element, false);
                firstRank.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>(throwing);
                var secondRank = listQuery.ObserveRank(4, element => (IComparable)element, false);
                (first, second, held, expected) = (firstRank, secondRank, () => $"{secondRank.Evaluation.Result.Ahead}", "1");
                break;
            case "transform":
                var count = listQuery.ObserveCount();
                var firstTransform = count.ObserveTransform(counted => counted * 2);
                firstTransform.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>(throwing);
                var secondTransform = count.ObserveTransform(counted => counted * 3);
                (first, second, held, expected) = (firstTransform, secondTransform, () => $"{secondTransform.Evaluation.Result}", "3");
                break;
            case "lookup":
                var firstLookup = listQuery.ObserveToLookup(element => element % 2);
                ((INotifyDictionaryChanged<int, IObservableGrouping<int, int>>)firstLookup).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<int, IObservableGrouping<int, int>>>>(throwing);
                var secondLookup = listQuery.ObserveToLookup(element => element % 2);
                ((INotifyDictionaryChanged<int, IObservableGrouping<int, int>>)secondLookup).DictionaryChanged += (sender, e) => ++called;
                (first, second, held, expected) = (firstLookup, secondLookup, () => $"{called}", "1");
                break;
            default:
                var firstBoxed = listQuery.ObserveToLookup(element => element % 2);
                ((INotifyDictionaryChanged)firstBoxed).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>>(throwing);
                var secondBoxed = listQuery.ObserveToLookup(element => element % 2);
                ((INotifyDictionaryChanged)secondBoxed).DictionaryChanged += (sender, e) => ++called;
                (first, second, held, expected) = (firstBoxed, secondBoxed, () => $"{called}", "1");
                break;
        }
        using (first)
        using (second)
        {
            try
            {
                list.Add(3);
            }
            catch (InvalidOperationException)
            {
            }
            Assert.AreEqual(expected, held(), "a query was not told of a change, a handler of another query built over the same one having thrown");
        }
    }

    [TestMethod]
    public void ARankIsToldOfAKeyChangingThoughAHandlerOfAnotherRankInTheSameOrderingThrows()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var low = new WatchedMember("low", 1);
        var high = new WatchedMember("high", 5);
        var higher = new WatchedMember("higher", 6);
        var mover = new WatchedMember("mover", 9);
        var list = new ObservableRangeCollection<WatchedMember>(new[] { low, high, higher, mover });
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var first = listQuery.ObserveRank(higher, member => (IComparable)member.Rank, false);
        first.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
        using var second = listQuery.ObserveRank(high, member => (IComparable)member.Rank, false);
        try
        {
            mover.Rank = 3;
        }
        catch (InvalidOperationException)
        {
        }
        Assert.AreEqual(3, first.Evaluation.Result.Ahead, "the rank whose handler threw did not hold what its ordering does");
        Assert.AreEqual(2, second.Evaluation.Result.Ahead, "a rank was not told of a key changing, a handler of another rank in the same ordering having thrown");
    }

    [TestMethod]
    public void AHandlerAddedThroughAnotherReferenceWhileAChangeIsBeingToldIsCalledFromTheNextChange()
    {
        var list = new ObservableRangeCollection<int>();
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var first = listQuery.ObserveSelect(element => element + 1);
        using var second = listQuery.ObserveSelect(element => element + 1);
        var firstCalled = 0;
        var secondCalled = 0;
        void counting(object? sender, NotifyCollectionChangedEventArgs e) =>
            ++secondCalled;
        first.CollectionChanged += (sender, e) =>
        {
            if (++firstCalled == 1)
                second.CollectionChanged += counting;
        };
        list.Add(1);
        Assert.AreEqual(0, secondCalled, "a handler added through another reference to a query while a change was being told was called for that change");
        list.Add(2);
        Assert.AreEqual(1, secondCalled, "a handler added through another reference to a query while a change was being told was not called for the next change");
        Assert.AreEqual(2, firstCalled, "the handler which added another was not called for every change");
    }

    [TestMethod]
    public void AReferenceToAQueryDisposedOfWhileAChangeIsBeingToldIsToldNoMore()
    {
        var list = new ObservableRangeCollection<int>();
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var first = listQuery.ObserveSelect(element => element + 1);
        var second = listQuery.ObserveSelect(element => element + 1);
        using var third = listQuery.ObserveSelect(element => element + 1);
        var firstCalled = 0;
        var secondCalled = 0;
        var thirdCalled = 0;
        first.CollectionChanged += (sender, e) =>
        {
            if (++firstCalled == 1)
                second.Dispose();
        };
        second.CollectionChanged += (sender, e) => ++secondCalled;
        third.CollectionChanged += (sender, e) => ++thirdCalled;
        list.Add(1);
        list.Add(2);
        Assert.AreEqual(0, secondCalled, "a handler of a reference to a query was called though the reference had been disposed of while the change was being told");
        Assert.AreEqual(2, firstCalled, "the handler which disposed of another reference was not called for every change");
        Assert.AreEqual(2, thirdCalled, "a handler of a third reference to a query was not called for every change, a second having been disposed of while a change was being told");
        CollectionAssert.AreEqual(new[] { 2, 3 }, third.ToArray(), "the query did not hold what its source does");
    }

    [TestMethod]
    [DataRow("as collection")]
    [DataRow("boxed")]
    public void AQueryBuiltOverADictionaryThatIsObservedHoldsItsChangeThoughAHandlerOfAnotherDescriptionOfItThrows(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var dictionary = new ObservableDictionary<int, int>();
        using var dictionaryQuery = ElementObservation.Observer(true).ObserveReadOnlyDictionary(dictionary);
        if (kind == "as collection")
            ((INotifyCollectionChanged)dictionaryQuery).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
        else
            ((INotifyDictionaryChanged)dictionaryQuery).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler threw")));
        using var valueFor = dictionaryQuery.ObserveValueForOrDefault(3);
        var typed = 0;
        ((INotifyDictionaryChanged<int, int>)dictionaryQuery).DictionaryChanged += (sender, e) => ++typed;
        try
        {
            dictionary.Add(3, 30);
        }
        catch (InvalidOperationException)
        {
        }
        Assert.AreEqual(30, valueFor.Evaluation.Result, "a query built over a dictionary query did not hold its change, a handler of another description of that change having thrown");
        Assert.AreEqual(1, typed, "a handler of a dictionary query was not called, a handler of another description of the same change having thrown");
    }

    [TestMethod]
    [DataRow("as collection")]
    [DataRow("boxed")]
    [DataRow("typed")]
    public void AHandlerOfEachDescriptionOfADictionaryQuerysChangeFindsAQueryBuiltOverItAsThatDescriptionsTurnLeavesIt(string kind)
    {
        var dictionary = new ObservableDictionary<int, int>();
        using var dictionaryQuery = ElementObservation.Observer(true).ObserveReadOnlyDictionary(dictionary);
        var seen = new List<int>();
        IObservableScalarQuery<int>? valueFor = null;
        switch (kind)
        {
            case "as collection":
                ((INotifyCollectionChanged)dictionaryQuery).CollectionChanged += (sender, e) => seen.Add(valueFor!.Evaluation.Result);
                break;
            case "boxed":
                ((INotifyDictionaryChanged)dictionaryQuery).DictionaryChanged += (sender, e) => seen.Add(valueFor!.Evaluation.Result);
                break;
            default:
                ((INotifyDictionaryChanged<int, int>)dictionaryQuery).DictionaryChanged += (sender, e) => seen.Add(valueFor!.Evaluation.Result);
                break;
        }
        using (valueFor = dictionaryQuery.ObserveValueForOrDefault(3))
            dictionary.Add(3, 30);
        if (kind == "typed")
            CollectionAssert.AreEqual(new[] { 30 }, seen, "a handler of a dictionary query's change, described as a change of a dictionary of its own types, did not find a query built over it already holding that change");
        else
            CollectionAssert.AreEqual(new[] { 0 }, seen, "a handler of a dictionary query's change, described as a collection's or as a dictionary's of any types, found a query built over it already holding that change, though such a description is given before the one queries built over it are told by");
    }

    [TestMethod]
    [DataRow("all")]
    [DataRow("any which")]
    [DataRow("average")]
    [DataRow("sum")]
    public void AQueryIsBroughtUpToDateBeforeAHandlerOfAQueryItBuildsForItselfIsCalled(string kind)
    {
        var list = new ObservableRangeCollection<int>();
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        var seen = new List<string>();
        Func<string>? held = null;
        void handling(object? sender, NotifyCollectionChangedEventArgs e) =>
            seen.Add(held!());
        IDisposable shared;
        IDisposable built;
        string expected;
        switch (kind)
        {
            case "all":
                var unmatched = listQuery.ObserveWhere(element => !(element < 3));
                unmatched.CollectionChanged += handling;
                var all = listQuery.ObserveAll(element => element < 3);
                (shared, built, held, expected) = (unmatched, all, () => $"{all.Evaluation.Result}", "False");
                break;
            case "any which":
                var matched = listQuery.ObserveWhere(element => element > 2);
                matched.CollectionChanged += handling;
                var anyWhich = listQuery.ObserveAny(element => element > 2);
                (shared, built, held, expected) = (matched, anyWhich, () => $"{anyWhich.Evaluation.Result}", "True");
                break;
            case "average":
                var averaged = listQuery.ObserveSelect(element => (double)element);
                averaged.CollectionChanged += handling;
                var average = listQuery.ObserveAverage(element => (double)element);
                (shared, built, held, expected) = (averaged, average, () => $"{average.Evaluation.Result}", "3");
                break;
            default:
                var summed = listQuery.ObserveSelect(element => element * 2);
                summed.CollectionChanged += handling;
                var sum = listQuery.ObserveSum(element => element * 2);
                (shared, built, held, expected) = (summed, sum, () => $"{sum.Evaluation.Result}", "6");
                break;
        }
        using (shared)
        using (built)
            list.Add(3);
        CollectionAssert.AreEqual(new[] { expected }, seen, "a handler of a query did not find a query which builds that same query for itself already holding the change it was told of");
    }

    [TestMethod]
    public void AConcatenationTakesTheFaultOfItsSecondSequenceThoughAHandlerOfThatSequenceThrows()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var firstList = new ObservableRangeCollection<int>();
        var secondList = new ObservableRangeCollection<int>();
        var collectionObserver = ElementObservation.Observer(true);
        using var firstQuery = collectionObserver.ObserveReadOnlyList(firstList);
        using var secondQuery = collectionObserver.ObserveReadOnlyList(secondList);
        using var second = secondQuery.ObserveSelect(element => 10 / element);
        second.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((sender, e) =>
        {
            if (e.PropertyName == nameof(second.OperationFault))
                throw onPurpose.Keep(new InvalidOperationException("a handler threw"));
        });
        using var concatenation = firstQuery.ObserveConcat(second);
        try
        {
            secondList.Add(0);
        }
        catch (InvalidOperationException)
        {
        }
        Assert.IsNotNull(second.OperationFault, "the second sequence did not fault, so this row did not try what it is for");
        Assert.IsNotNull(concatenation.OperationFault, "a concatenation did not take the fault of its second sequence, a handler of that sequence having thrown");
    }

    [TestMethod]
    public void AChangeCostsLessWhileOnlyAPropertyOfAQueryIsListenedForThanWhileItsChangesAre()
    {
        var members = Enumerable.Range(0, 64).Select(index => new WatchedMember($"{index}", 1)).ToArray();
        var list = new ObservableRangeCollection<WatchedMember>(members);
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var where = listQuery.ObserveWhere(member => member.Rank % 2 == 0);
        var propertyChanges = 0;
        var collectionChanges = 0;
        where.PropertyChanged += (sender, e) => ++propertyChanges;
        void handling(object? sender, NotifyCollectionChangedEventArgs e) =>
            ++collectionChanges;
        long allocated()
        {
            foreach (var member in members)
                member.Rank = 2;
            foreach (var member in members)
                member.Rank = 1;
            var before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var member in members)
                member.Rank = 2;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            foreach (var member in members)
                member.Rank = 1;
            return bytes;
        }
        var propertyOnly = allocated();
        Assert.AreEqual(0, collectionChanges);
        where.CollectionChanged += handling;
        var both = allocated();
        Assert.AreEqual(256, collectionChanges, "a handler of a query's changes, added while a handler of its properties was all that listened, was not told of every change");
        where.CollectionChanged -= handling;
        var propertyOnlyAgain = allocated();
        Assert.AreEqual(256, collectionChanges, "a handler of a query's changes was told of a change after it was removed");
        Assert.AreEqual(0, where.Count, "the query did not hold what its source does");
        Assert.AreNotEqual(0, propertyChanges, "a handler of a query's properties, being all that listened, was told of none");
        Assert.IsTrue(propertyOnly < both, $"a change cost as much with only a handler of the query's properties listening ({propertyOnly} B for 64 changes) as with a handler of its changes as well ({both} B)");
        Assert.IsTrue(propertyOnlyAgain < both, $"a change cost as much once the handler of the query's changes was removed ({propertyOnlyAgain} B for 64 changes) as with it ({both} B)");
    }
}
