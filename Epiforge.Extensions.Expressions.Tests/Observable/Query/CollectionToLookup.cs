namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
public class CollectionToLookup
{
    [TestMethod]
    public void DictionaryIndexerGetter()
    {
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<TestPerson>()))
        using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!.Length))
        {
            Assert.HasCount(0, lookupQuery.Keys);
            var threeLength = ((IDictionary<int, IObservableGrouping<int, TestPerson>>)lookupQuery)[3];
            Assert.AreEqual(3, threeLength.Key);
            Assert.HasCount(1, lookupQuery.Keys);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
    }

    [TestMethod]
    [ExpectedException(typeof(NotSupportedException))]
    public void DictionaryIndexerSetter()
    {
        var collectionObserver = CollectionObserverHelpers.Create();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<TestPerson>());
        using var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!.Length);
        ((IDictionary<int, IObservableGrouping<int, TestPerson>>)lookupQuery)[3] = null!;
    }

    [TestMethod]
    public void RetainedGroupingsSurviveAReset()
    {
        var source = new ObservableRangeCollection<TestPerson>();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!.Length))
            {
                var threeLength = ((IReadOnlyObservableRangeDictionary<int, IObservableGrouping<int, TestPerson>>)lookupQuery)[3];
                var announcements = 0;
                void collectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
                    ++announcements;
                threeLength.CollectionChanged += collectionChanged;
                source.Reset(new TestPerson[] { new("Ben") });
                Assert.AreSame(threeLength, ((IReadOnlyObservableRangeDictionary<int, IObservableGrouping<int, TestPerson>>)lookupQuery)[3], "the grouping the caller was holding was replaced by the reset");
                CollectionAssert.AreEqual(new string?[] { "Ben" }, threeLength.Select(person => person.Name).ToList(), "the grouping the caller was holding does not contain the element which joined it");
                Assert.AreNotEqual(0, announcements, "the grouping the caller was holding announced nothing when its contents changed");
                threeLength.CollectionChanged -= collectionChanged;
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void SourceManipulation()
    {
        var source = new ObservableRangeCollection<TestPerson>();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!.Length))
            {
                Assert.IsNull(lookupQuery.OperationFault);
                void checkMergedNames(string against) =>
                    Assert.AreEqual(against, string.Join(";", lookupQuery.Values.OrderBy(group => group.Key).Select(group => $"{group!.Key}:{string.Join(",", group.OrderBy(person => person.Name).Select(person => person.Name))}")));
                Assert.HasCount(0, lookupQuery.Keys);
                var threeLength = ((IReadOnlyObservableRangeDictionary<int, IObservableGrouping<int, TestPerson>>)lookupQuery)[3];
                Assert.HasCount(1, lookupQuery.Keys);
                Assert.HasCount(0, threeLength);
                source.AddRange(TestPerson.CreatePeopleCollection());
                checkMergedNames("3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source[0].Name = "Adam";
                checkMergedNames("3:Ben;4:Adam,Erin;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source[0].Name = "J";
                checkMergedNames("1:J;3:Ben;4:Erin;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source[0].Name = "John";
                checkMergedNames("1:;3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source.Add(new TestPerson("Daniel"));
                checkMergedNames("1:;3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:Daniel,George,Hunter;7:Bridget,Charles,Nanette");
                source.RemoveAt(source.Count - 1);
                checkMergedNames("1:;3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
            Assert.AreEqual(1, collectionObserver.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
    [TestMethod]
    public void EmptyingTheSourceInOneChangeEmptiesEveryGroupAndKeepsEveryGrouping()
    {
        var source = new ObservableRangeCollection<int>(Enumerable.Range(0, 20));
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(value => value % 4))
            {
                var groupings = ((IEnumerable<IObservableGrouping<int, int>>)lookupQuery).ToList();
                Assert.AreEqual(4, groupings.Count);
                var elementsRemovedFromGroupings = 0;
                foreach (var grouping in groupings)
                    grouping.CollectionChanged += (_, e) =>
                    {
                        if (e.Action is NotifyCollectionChangedAction.Remove)
                            elementsRemovedFromGroupings += e.OldItems!.Count;
                        else if (e.Action is NotifyCollectionChangedAction.Reset)
                            Assert.Fail("a grouping announced a reset");
                    };
                var lookupChanges = 0;
                void groupingsChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
                    ++lookupChanges;
                ((INotifyCollectionChanged)lookupQuery).CollectionChanged += groupingsChanged;
                source.RemoveRange(0, source.Count);
                ((INotifyCollectionChanged)lookupQuery).CollectionChanged -= groupingsChanged;
                Assert.AreEqual(20, elementsRemovedFromGroupings, "the groupings did not announce every element leaving");
                Assert.AreEqual(0, lookupChanges, "the lookup changed its groupings when only their elements left");
                CollectionAssert.AreEquivalent(groupings, ((IEnumerable<IObservableGrouping<int, int>>)lookupQuery).ToList(), "the lookup did not keep its groupings");
                Assert.IsTrue(groupings.All(grouping => grouping.Count == 0), "a grouping kept an element");
                Assert.IsTrue(lookupQuery.ContainsKey(0), "the lookup dropped a key its grouping should have kept");
                source.AddRange(Enumerable.Range(0, 6));
                CollectionAssert.AreEquivalent(new[] { 0, 4 }, lookupQuery[0].ToList());
                CollectionAssert.AreEquivalent(new[] { 3 }, lookupQuery[3].ToList());
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
}
