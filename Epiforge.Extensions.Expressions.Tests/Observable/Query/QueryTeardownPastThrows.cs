namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query letting go of an element's observation which meets a handler whose removal throws, as it is disposed of or as its source removes or replaces its elements, still lets go of everything else and finishes what it was doing, and what the removal threw is reported, not thrown into the caller
/// </summary>
[TestClass]
public class QueryTeardownPastThrows
{
    static string Described(Exception? thrown) =>
        thrown is null ? "nothing was thrown" : $"what was thrown: {thrown.GetType().Name} at {thrown.StackTrace}";

    static IDisposable Query(string kind, IObservableCollectionQuery<ElementChangeClaims.Claimed> sourceQuery) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Rank > 0),
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(claimed => (IComparable)claimed.Rank)
        };

    static List<int> Ranks(string kind, IDisposable query) =>
        kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<ElementChangeClaims.Claimed>)query).Select(claimed => claimed.Rank)];

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static IReadOnlyList<Exception> Removals(object? removing) =>
        removing switch
        {
            ElementChangeClaims.Claimed claimed => claimed.Removals,
            ElementChangeClaims.Gate gate => gate.Removals,
            _ => []
        };

    /// <summary>
    /// Declares that the row expects every report no handler marks as handled to be of what removing a handler from one of <paramref name="removing"/> threw, as what an event accessor threw, with what threw it as the subject
    /// </summary>
    internal static UnhandledReports.Expectation ExpectRemovals(params object[] removing) =>
        UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor && removing.Any(subject => ReferenceEquals(subject, report.Subject)) && Removals(report.Subject).Contains(report.Exception));

    /// <summary>
    /// Asserts that removing a handler from each of <paramref name="removing"/> threw once, that <paramref name="reached"/>, what the call <paramref name="call"/> threw, is nothing, and that each throw was reported once under <paramref name="expected"/>, and gives back what was reported first
    /// </summary>
    internal static Exception AssertRemovalsReported(UnhandledReports.Expectation expected, Exception? reached, string call, params object[] removing)
    {
        var removals = removing.SelectMany(Removals).ToList();
        Assert.AreEqual(removing.Length, removals.Count, $"removing a handler did not throw as often as {call} asks, so this row does not try what it is for");
        Assert.IsNull(reached, $"{call} threw {reached?.GetType().Name}: {reached?.Message}");
        CollectionAssert.AreEquivalent(removals, expected.Reports.Select(report => report.Exception).ToList(), $"what removing a handler threw in {call} was not each reported once, as what its accessor threw, with what threw it as the subject");
        return expected.Reports[0].Exception;
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryLetsGoOfEveryElementAndItsSourceThoughLettingGoOfOneThrows(string kind, bool observesElementsDirectly)
    {
        var elements = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        Assert.IsTrue(elements.All(element => element.HandlerCount != 0), "the query did not observe every element, so this row does not try what it is for");
        using var reported = ExpectRemovals(elements[1]);
        elements[1].ThrowOnNextRemove();
        var reached = Caught(query.Dispose);
        var thrown = AssertRemovalsReported(reported, reached, "letting go of the element", elements[1]);
        for (var i = 0; i < elements.Length; ++i)
            Assert.AreEqual(0, elements[i].HandlerCount, $"the query kept a handler on element {i}; {Described(thrown)}");
        var added = new ElementChangeClaims.Claimed(9);
        source.Add(added);
        Assert.AreEqual(0, added.HandlerCount, $"the query disposed of still follows its source; {Described(thrown)}");
        sourceQuery.Dispose();
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryWhoseSourceResetsHoldsTheNewElementsThoughLettingGoOfAnOldOneThrows(string kind, bool observesElementsDirectly)
    {
        var elements = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        try
        {
            using var reported = ExpectRemovals(elements[1]);
            elements[1].ThrowOnNextRemove();
            var replacements = new[] { new ElementChangeClaims.Claimed(2), new ElementChangeClaims.Claimed(4) };
            var reached = Caught(() => source.Reset(replacements));
            var thrown = AssertRemovalsReported(reported, reached, "letting go of the element", elements[1]);
            for (var i = 0; i < elements.Length; ++i)
                Assert.AreEqual(0, elements[i].HandlerCount, $"the query kept a handler on old element {i}; {Described(thrown)}");
            Assert.IsTrue(replacements.All(replacement => replacement.HandlerCount != 0), $"the query does not observe the new elements; {Described(thrown)}");
            CollectionAssert.AreEqual(new[] { 2, 4 }, Ranks(kind, query), $"the query does not hold the new elements; {Described(thrown)}");
            replacements[0].Rank = 6;
            CollectionAssert.AreEqual(kind == "order by" ? new[] { 4, 6 } : new[] { 6, 4 }, Ranks(kind, query), $"the query does not follow a new element; {Described(thrown)}");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryWhoseSourceRemovesAnElementFinishesTheRemovalThoughLettingGoOfItThrows(string kind, bool observesElementsDirectly)
    {
        var elements = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        try
        {
            using var reported = ExpectRemovals(elements[1]);
            elements[1].ThrowOnNextRemove();
            var reached = Caught(() => source.RemoveAt(1));
            var thrown = AssertRemovalsReported(reported, reached, "letting go of the element", elements[1]);
            Assert.AreEqual(0, elements[1].HandlerCount, $"the query kept a handler on the element removed; {Described(thrown)}");
            CollectionAssert.AreEqual(new[] { 5, 7 }, Ranks(kind, query), $"the query does not hold what its source does; {Described(thrown)}");
            source.Add(new ElementChangeClaims.Claimed(1));
            CollectionAssert.AreEqual(kind == "order by" ? new[] { 1, 5, 7 } : new[] { 5, 7, 1 }, Ranks(kind, query), $"the query does not follow its source; {Described(thrown)}");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    static IDisposable DictionaryQuery(string kind, IObservableDictionaryQuery<string, ElementChangeClaims.Claimed> sourceQuery) =>
        kind == "where" ? sourceQuery.ObserveWhere((key, value) => value.Rank > 0) : sourceQuery.ObserveSelect((key, value) => key, (key, value) => value.Rank);

    static List<KeyValuePair<string, int>> DictionaryRanks(string kind, IDisposable query) =>
        kind == "where" ? [.. ((IEnumerable<KeyValuePair<string, ElementChangeClaims.Claimed>>)query).Select(pair => new KeyValuePair<string, int>(pair.Key, pair.Value.Rank)).OrderBy(pair => pair.Key)] : [.. ((IEnumerable<KeyValuePair<string, int>>)query).OrderBy(pair => pair.Key)];

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void ADictionaryQueryLetsGoOfEveryValueAndItsSourceThoughLettingGoOfOneThrows(string kind)
    {
        var values = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableDictionary<string, ElementChangeClaims.Claimed>(new Dictionary<string, ElementChangeClaims.Claimed> { ["a"] = values[0], ["b"] = values[1], ["c"] = values[2] });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyDictionary(source);
        var query = DictionaryQuery(kind, sourceQuery);
        Assert.IsTrue(values.All(value => value.HandlerCount != 0), "the query did not observe every value, so this row does not try what it is for");
        using var reported = ExpectRemovals(values[1]);
        values[1].ThrowOnNextRemove();
        var reached = Caught(query.Dispose);
        var thrown = AssertRemovalsReported(reported, reached, "letting go of the value", values[1]);
        for (var i = 0; i < values.Length; ++i)
            Assert.AreEqual(0, values[i].HandlerCount, $"the query kept a handler on value {i}; {Described(thrown)}");
        var added = new ElementChangeClaims.Claimed(9);
        source.Add("d", added);
        Assert.AreEqual(0, added.HandlerCount, $"the query disposed of still follows its source; {Described(thrown)}");
        sourceQuery.Dispose();
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void ADictionaryQueryWhoseSourceRemovesAValueFinishesTheRemovalThoughLettingGoOfItThrows(string kind)
    {
        var values = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableDictionary<string, ElementChangeClaims.Claimed>(new Dictionary<string, ElementChangeClaims.Claimed> { ["a"] = values[0], ["b"] = values[1], ["c"] = values[2] });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyDictionary(source);
        var query = DictionaryQuery(kind, sourceQuery);
        try
        {
            using var reported = ExpectRemovals(values[1]);
            values[1].ThrowOnNextRemove();
            var reached = Caught(() => source.Remove("b"));
            var thrown = AssertRemovalsReported(reported, reached, "letting go of the value", values[1]);
            Assert.AreEqual(0, values[1].HandlerCount, $"the query kept a handler on the value removed; {Described(thrown)}");
            CollectionAssert.AreEqual(new[] { new KeyValuePair<string, int>("a", 5), new KeyValuePair<string, int>("c", 7) }, DictionaryRanks(kind, query), $"the query does not hold what its source does; {Described(thrown)}");
            source.Add("d", new ElementChangeClaims.Claimed(1));
            CollectionAssert.AreEqual(new[] { new KeyValuePair<string, int>("a", 5), new KeyValuePair<string, int>("c", 7), new KeyValuePair<string, int>("d", 1) }, DictionaryRanks(kind, query), $"the query does not follow its source; {Described(thrown)}");
            source.Add("b", new ElementChangeClaims.Claimed(2));
            CollectionAssert.AreEqual(new[] { new KeyValuePair<string, int>("a", 5), new KeyValuePair<string, int>("b", 2), new KeyValuePair<string, int>("c", 7), new KeyValuePair<string, int>("d", 1) }, DictionaryRanks(kind, query), $"the query does not take back the key it removed; {Described(thrown)}");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    static IDisposable Grouping(string kind, IObservableCollectionQuery<ElementChangeClaims.Claimed> sourceQuery) =>
        kind == "lookup" ? sourceQuery.ObserveToLookup(claimed => claimed.Rank % 2) : sourceQuery.ObserveGroupBy(claimed => claimed.Rank % 2);

    static string Groups(IDisposable query) =>
        string.Join(" ", ((IEnumerable<IObservableGrouping<int, ElementChangeClaims.Claimed>>)query).OrderBy(grouping => grouping.Key).Select(grouping => $"{grouping.Key}:{string.Join(",", grouping.Select(claimed => claimed.Rank))}"));

    [TestMethod]
    [DataRow("lookup")]
    [DataRow("group by")]
    public void AGroupingLetsGoOfEveryElementAndItsSourceThoughLettingGoOfOneThrows(string kind)
    {
        var elements = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = Grouping(kind, sourceQuery);
        Assert.IsTrue(elements.All(element => element.HandlerCount != 0), "the query did not observe every element's key, so this row does not try what it is for");
        using var reported = ExpectRemovals(elements[1]);
        elements[1].ThrowOnNextRemove();
        var reached = Caught(query.Dispose);
        var thrown = AssertRemovalsReported(reported, reached, "letting go of the element", elements[1]);
        for (var i = 0; i < elements.Length; ++i)
            Assert.AreEqual(0, elements[i].HandlerCount, $"the query kept a handler on element {i}; {Described(thrown)}");
        var added = new ElementChangeClaims.Claimed(9);
        source.Add(added);
        Assert.AreEqual(0, added.HandlerCount, $"the query disposed of still follows its source; {Described(thrown)}");
        sourceQuery.Dispose();
    }

    [TestMethod]
    [DataRow("lookup")]
    [DataRow("group by")]
    public void AGroupingWhoseSourceResetsHoldsTheNewElementsThoughLettingGoOfAnOldOneThrows(string kind)
    {
        var elements = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = Grouping(kind, sourceQuery);
        try
        {
            using var reported = ExpectRemovals(elements[1]);
            elements[1].ThrowOnNextRemove();
            var replacements = new[] { new ElementChangeClaims.Claimed(2), new ElementChangeClaims.Claimed(4) };
            var reached = Caught(() => source.Reset(replacements));
            var thrown = AssertRemovalsReported(reported, reached, "letting go of the element", elements[1]);
            for (var i = 0; i < elements.Length; ++i)
                Assert.AreEqual(0, elements[i].HandlerCount, $"the query kept a handler on old element {i}; {Described(thrown)}");
            Assert.IsTrue(replacements.All(replacement => replacement.HandlerCount != 0), $"the query does not observe the new elements' keys; {Described(thrown)}");
            Assert.AreEqual(kind == "lookup" ? "0:2,4 1:" : "0:2,4", Groups(query), $"the query does not hold the new elements, a lookup keeping a group its elements left; {Described(thrown)}");
            replacements[0].Rank = 3;
            Assert.AreEqual("0:4 1:3", Groups(query), $"the query does not follow a new element's key; {Described(thrown)}");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    [TestMethod]
    [DataRow("lookup")]
    [DataRow("group by")]
    public void AGroupingWhoseSourceRemovesAnElementFinishesTheRemovalThoughLettingGoOfItThrows(string kind)
    {
        var elements = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = Grouping(kind, sourceQuery);
        try
        {
            using var reported = ExpectRemovals(elements[1]);
            elements[1].ThrowOnNextRemove();
            var reached = Caught(() => source.RemoveAt(1));
            var thrown = AssertRemovalsReported(reported, reached, "letting go of the element", elements[1]);
            Assert.AreEqual(0, elements[1].HandlerCount, $"the query kept a handler on the element removed; {Described(thrown)}");
            Assert.AreEqual("1:5,7", Groups(query), $"the query does not hold what its source does; {Described(thrown)}");
            source.Add(new ElementChangeClaims.Claimed(2));
            Assert.AreEqual("0:2 1:5,7", Groups(query), $"the query does not follow its source; {Described(thrown)}");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    static Dictionary<string, ElementChangeClaims.Claimed> Values(params ElementChangeClaims.Claimed[] values)
    {
        var dictionary = new Dictionary<string, ElementChangeClaims.Claimed>();
        for (var i = 0; i < values.Length; ++i)
            dictionary.Add(((char)('a' + i)).ToString(), values[i]);
        return dictionary;
    }

    static string Sorted(IEnumerable<int> ranks) =>
        string.Join(",", ranks.OrderBy(rank => rank));

    [TestMethod]
    [DataRow("dispose")]
    [DataRow("reset")]
    [DataRow("remove")]
    public void ADictionaryMadeACollectionFinishesWhatItDoesThoughLettingGoOfAValueThrows(string change)
    {
        var values = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableDictionary<string, ElementChangeClaims.Claimed>(Values(values));
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyDictionary(source);
        var query = sourceQuery.ObserveToCollection((key, value) => value.Rank);
        try
        {
            Assert.IsTrue(values.All(value => value.HandlerCount != 0), "the query did not observe every value, so this row does not try what it is for");
            using var reported = ExpectRemovals(values[1]);
            values[1].ThrowOnNextRemove();
            var replacements = new[] { new ElementChangeClaims.Claimed(2), new ElementChangeClaims.Claimed(4) };
            var reached = Caught(change switch
            {
                "dispose" => query.Dispose,
                "reset" => () => source.Reset(Values(replacements)),
                _ => () => source.Remove("b")
            });
            var thrown = AssertRemovalsReported(reported, reached, "letting go of the value", values[1]);
            switch (change)
            {
                case "dispose":
                    for (var i = 0; i < values.Length; ++i)
                        Assert.AreEqual(0, values[i].HandlerCount, $"the query kept a handler on value {i}; {Described(thrown)}");
                    var added = new ElementChangeClaims.Claimed(9);
                    source.Add("z", added);
                    Assert.AreEqual(0, added.HandlerCount, $"the query disposed of still follows its source; {Described(thrown)}");
                    break;
                case "reset":
                    for (var i = 0; i < values.Length; ++i)
                        Assert.AreEqual(0, values[i].HandlerCount, $"the query kept a handler on old value {i}; {Described(thrown)}");
                    Assert.AreEqual("2,4", Sorted(query), $"the query does not hold the new values; {Described(thrown)}");
                    replacements[0].Rank = 6;
                    Assert.AreEqual("4,6", Sorted(query), $"the query does not follow a new value; {Described(thrown)}");
                    break;
                default:
                    Assert.AreEqual("5,7", Sorted(query), $"the query does not hold what its source does; {Described(thrown)}");
                    source.Add("b", new ElementChangeClaims.Claimed(2));
                    Assert.AreEqual("2,5,7", Sorted(query), $"the query does not take back the key it removed; {Described(thrown)}");
                    break;
            }
        }
        finally
        {
            Caught(query.Dispose);
            sourceQuery.Dispose();
        }
    }

    [TestMethod]
    [DataRow("dispose")]
    [DataRow("reset")]
    [DataRow("remove all")]
    [DataRow("remove")]
    public void ACollectionMadeADictionaryFinishesWhatItDoesThoughLettingGoOfAnElementThrows(string change)
    {
        var elements = new[] { new ElementChangeClaims.Claimed(5), new ElementChangeClaims.Claimed(3), new ElementChangeClaims.Claimed(7) };
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>(elements);
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveToDictionary(claimed => claimed.Rank, claimed => claimed.Rank * 10);
        string held() =>
            string.Join(",", query.Keys.OrderBy(key => key));
        try
        {
            Assert.IsTrue(elements.All(element => element.HandlerCount != 0), "the query did not observe every element, so this row does not try what it is for");
            using var reported = ExpectRemovals(elements[1]);
            elements[1].ThrowOnNextRemove();
            var replacements = new[] { new ElementChangeClaims.Claimed(2), new ElementChangeClaims.Claimed(4) };
            var reached = Caught(change switch
            {
                "dispose" => query.Dispose,
                "reset" => () => source.Reset(replacements),
                "remove all" => () => source.RemoveRange(0, 3),
                _ => () => source.RemoveAt(1)
            });
            var thrown = AssertRemovalsReported(reported, reached, "letting go of the element", elements[1]);
            switch (change)
            {
                case "dispose":
                    for (var i = 0; i < elements.Length; ++i)
                        Assert.AreEqual(0, elements[i].HandlerCount, $"the query kept a handler on element {i}; {Described(thrown)}");
                    var added = new ElementChangeClaims.Claimed(9);
                    source.Add(added);
                    Assert.AreEqual(0, added.HandlerCount, $"the query disposed of still follows its source; {Described(thrown)}");
                    break;
                case "reset":
                    for (var i = 0; i < elements.Length; ++i)
                        Assert.AreEqual(0, elements[i].HandlerCount, $"the query kept a handler on old element {i}; {Described(thrown)}");
                    Assert.AreEqual("2,4", held(), $"the query does not hold the new elements; {Described(thrown)}");
                    break;
                case "remove all":
                    for (var i = 0; i < elements.Length; ++i)
                        Assert.AreEqual(0, elements[i].HandlerCount, $"the query kept a handler on element {i}; {Described(thrown)}");
                    Assert.AreEqual("", held(), $"the query does not hold what its source does; {Described(thrown)}");
                    break;
                default:
                    Assert.AreEqual("5,7", held(), $"the query does not hold what its source does; {Described(thrown)}");
                    break;
            }
            source.Add(new ElementChangeClaims.Claimed(1));
            if (change != "dispose")
                Assert.IsTrue(held().Split(',').Contains("1"), $"the query does not follow its source; {Described(thrown)}");
        }
        finally
        {
            Caught(query.Dispose);
            sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// A collection which counts the handlers of its changes and can throw as the next one is removed, once it is removed
    /// </summary>
    public sealed class Inner :
        ObservableCollection<int>
    {
        int handlerCount;
        ThrownOnPurpose? onPurpose;
        int throwOnLastRemove;
        int throwOnRemove;

        public Inner(IEnumerable<int> items) :
            base(items)
        {
        }

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                base.CollectionChanged += value;
                Interlocked.Increment(ref handlerCount);
            }
            remove
            {
                base.CollectionChanged -= value;
                var remaining = Interlocked.Decrement(ref handlerCount);
                if (Interlocked.Exchange(ref throwOnRemove, 0) != 0 || remaining == 0 && Interlocked.Exchange(ref throwOnLastRemove, 0) != 0)
                    throw Volatile.Read(ref onPurpose)!.Keep(new InnerRemovalException(), this);
            }
        }

        internal void ThrowOnNextRemove(ThrownOnPurpose keeping)
        {
            Volatile.Write(ref onPurpose, keeping);
            Volatile.Write(ref throwOnRemove, 1);
        }

        /// <summary>
        /// Has the removal of the last handler throw <see cref="InnerRemovalException"/> once it is removed
        /// </summary>
        internal void ThrowOnLastRemove(ThrownOnPurpose keeping)
        {
            Volatile.Write(ref onPurpose, keeping);
            Volatile.Write(ref throwOnLastRemove, 1);
        }
    }

    public sealed class InnerRemovalException :
        Exception
    {
    }

    [TestMethod]
    public void AFlatteningLetsGoOfEveryInnerCollectionAndItsSourceThoughLettingGoOfOneThrows()
    {
        var inners = new[] { new Inner([1]), new Inner([2]), new Inner([3]) };
        var source = new ObservableRangeCollection<Inner>(inners);
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelectMany(inner => inner);
        Assert.IsTrue(inners.All(inner => inner.HandlerCount != 0), "the query did not follow every inner collection, so this row does not try what it is for");
        Assert.AreNotEqual(0, sourceQuery.CachedObservableQueries, "the query built nothing over its source, so this row does not try what it is for");
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(inners[1]);
        using var reported = onPurpose.Expect();
        inners[1].ThrowOnNextRemove(onPurpose);
        onPurpose.AssertReported(reported, Caught(query.Dispose), "letting go of the inner collection", 1);
        var thrown = onPurpose.Thrown[0];
        for (var i = 0; i < inners.Length; ++i)
            Assert.AreEqual(0, inners[i].HandlerCount, $"the query kept a handler on inner collection {i}; {Described(thrown)}");
        Assert.AreEqual(0, sourceQuery.CachedObservableQueries, $"the query kept what it built over its source; {Described(thrown)}");
        sourceQuery.Dispose();
    }
}
