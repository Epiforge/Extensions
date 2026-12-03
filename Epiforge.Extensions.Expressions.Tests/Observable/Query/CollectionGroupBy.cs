namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
public class CollectionGroupBy
{
    [TestMethod]
    public void GroupingsForSurvivingKeysSurviveAReset()
    {
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { new("Ben"), new("Erin") });
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var groupByQuery = sourceQuery.ObserveGroupBy(person => person.Name!.Length))
            {
                var threeLength = groupByQuery.Single(grouping => grouping.Key == 3);
                var announcements = 0;
                void collectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
                    ++announcements;
                threeLength.CollectionChanged += collectionChanged;
                source.Reset(new TestPerson[] { new("Bob"), new("Amy"), new("Charles") });
                Assert.AreSame(threeLength, groupByQuery.Single(grouping => grouping.Key == 3), "the grouping the caller was holding was replaced by the reset");
                CollectionAssert.AreEquivalent(new string?[] { "Bob", "Amy" }, threeLength.Select(person => person.Name).ToList(), "the grouping the caller was holding does not contain the elements which joined it");
                Assert.AreNotEqual(0, announcements, "the grouping the caller was holding announced nothing when its contents changed");
                Assert.IsFalse(groupByQuery.Any(grouping => grouping.Key == 4), "a grouping was retained for a key which no longer has any elements");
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
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var groupByQuery = sourceQuery.ObserveGroupBy(person => person.Name!.Length))
            {
                Assert.IsNull(groupByQuery.OperationFault);
                void checkMergedNames(string against) =>
                    Assert.AreEqual(against, string.Join(";", groupByQuery.OrderBy(group => group.Key).Select(group => $"{group!.Key}:{string.Join(",", group.OrderBy(person => person.Name).Select(person => person.Name))}")));
                checkMergedNames("3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source[0].Name = "Adam";
                checkMergedNames("3:Ben;4:Adam,Erin;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source[0].Name = "J";
                checkMergedNames("1:J;3:Ben;4:Erin;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source[0].Name = "John";
                checkMergedNames("3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
                source.Add(new TestPerson("Daniel"));
                checkMergedNames("3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:Daniel,George,Hunter;7:Bridget,Charles,Nanette");
                source.RemoveAt(source.Count - 1);
                checkMergedNames("3:Ben;4:Erin,John;5:Bryan,Cliff,Craig,Emily,James,Steve;6:George,Hunter;7:Bridget,Charles,Nanette");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
            Assert.AreEqual(1, collectionObserver.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
    [TestMethod]
    public void EmptyingTheSourceInOneChangeEmptiesEveryGroupThenRemovesEveryGrouping()
    {
        var source = new ObservableRangeCollection<int>(Enumerable.Range(0, 20));
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var groupByQuery = sourceQuery.ObserveGroupBy(value => value % 4))
            {
                var groupings = groupByQuery.ToList();
                Assert.AreEqual(4, groupings.Count);
                var elementsRemovedFromGroupings = 0;
                var groupingCountsWhenRemoved = new List<int>();
                foreach (var grouping in groupings)
                    grouping.CollectionChanged += (_, e) =>
                    {
                        if (e.Action is NotifyCollectionChangedAction.Remove)
                            elementsRemovedFromGroupings += e.OldItems!.Count;
                        else if (e.Action is NotifyCollectionChangedAction.Reset)
                            Assert.Fail("a grouping announced a reset");
                    };
                var groupingsRemoved = new List<IObservableGrouping<int, int>>();
                void groupingsChanged(object? sender, NotifyCollectionChangedEventArgs e)
                {
                    Assert.AreEqual(NotifyCollectionChangedAction.Remove, e.Action, "the grouping announced something other than a removal");
                    foreach (IObservableGrouping<int, int> grouping in e.OldItems!)
                    {
                        groupingsRemoved.Add(grouping);
                        groupingCountsWhenRemoved.Add(grouping.Count);
                    }
                }
                groupByQuery.CollectionChanged += groupingsChanged;
                source.RemoveRange(0, source.Count);
                groupByQuery.CollectionChanged -= groupingsChanged;
                Assert.AreEqual(20, elementsRemovedFromGroupings, "the groupings did not announce every element leaving");
                CollectionAssert.AreEquivalent(groupings, groupingsRemoved, "not every grouping was announced removed");
                Assert.IsTrue(groupingCountsWhenRemoved.All(count => count == 0), "a grouping was removed before it was emptied");
                Assert.AreEqual(0, groupByQuery.Count);
                Assert.AreEqual(0, groupByQuery.ToList().Count);
                source.AddRange(Enumerable.Range(0, 6));
                Assert.AreEqual(4, groupByQuery.Count);
                CollectionAssert.AreEquivalent(new[] { 0, 4 }, groupByQuery.Single(grouping => grouping.Key == 0).ToList());
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
}
