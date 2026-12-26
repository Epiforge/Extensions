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
    public void DictionaryIndexerSetter() =>
        Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            var collectionObserver = CollectionObserverHelpers.Create();
            using var sourceQuery = collectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<TestPerson>());
            using var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!.Length);
            ((IDictionary<int, IObservableGrouping<int, TestPerson>>)lookupQuery)[3] = null!;
        });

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

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementAddedWhoseKeyIsNullIsLeftOutAndReportedUntilItLeaves(bool useDirectSubscription)
    {
        var keyless = new TestPerson();
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { new("Ben") });
        var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!))
            {
                Assert.IsNull(lookupQuery.OperationFault, "the lookup reported a fault before any key was null");
                source.Add(keyless);
                Assert.IsTrue(lookupQuery.OperationFault is EvaluationFaultException { InnerException: ArgumentNullException } fault && ReferenceEquals(fault.Element, keyless), "the lookup did not report the element whose key was null as a fault");
                Assert.IsFalse(((IEnumerable<IObservableGrouping<string, TestPerson>>)lookupQuery).Any(grouping => grouping.Contains(keyless)), "an element whose key is null was put in a grouping");
                source.Remove(keyless);
                Assert.IsNull(lookupQuery.OperationFault, "the lookup still reported a fault after the element whose key was null left");
                CollectionAssert.AreEqual(new string?[] { "Ben" }, lookupQuery["Ben"].Select(person => person.Name).ToList(), "an element whose key was null disturbed the grouping of another");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseKeyBecomesNullIsLeftOutAndReportedUntilItLeaves(bool useDirectSubscription)
    {
        var erin = new TestPerson("Erin");
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { new("Ben"), erin });
        var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!))
            {
                Assert.IsNull(lookupQuery.OperationFault, "the lookup reported a fault before any key was null");
                erin.Name = null;
                Assert.IsTrue(lookupQuery.OperationFault is EvaluationFaultException { InnerException: ArgumentNullException } fault && ReferenceEquals(fault.Element, erin), "the lookup did not report the element whose key was null as a fault");
                Assert.IsFalse(((IEnumerable<IObservableGrouping<string, TestPerson>>)lookupQuery).Any(grouping => grouping.Contains(erin)), "an element whose key is null was put in a grouping");
                Assert.HasCount(0, lookupQuery["Erin"], "an element stayed in the grouping of a key it no longer has");
                source.Remove(erin);
                Assert.IsNull(lookupQuery.OperationFault, "the lookup still reported a fault after the element whose key was null left");
                CollectionAssert.AreEqual(new string?[] { "Ben" }, lookupQuery["Ben"].Select(person => person.Name).ToList(), "an element whose key was null disturbed the grouping of another");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseKeyIsNullWhenTheLookupIsBuiltIsLeftOutAndReportedUntilItLeaves(bool useDirectSubscription)
    {
        var keyless = new TestPerson();
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { new("Ben"), keyless });
        var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!))
            {
                Assert.IsTrue(lookupQuery.OperationFault is EvaluationFaultException { InnerException: ArgumentNullException } fault && ReferenceEquals(fault.Element, keyless), "the lookup did not report the element whose key was null as a fault");
                Assert.IsFalse(((IEnumerable<IObservableGrouping<string, TestPerson>>)lookupQuery).Any(grouping => grouping.Contains(keyless)), "an element whose key is null was put in a grouping");
                source.Remove(keyless);
                Assert.IsNull(lookupQuery.OperationFault, "the lookup still reported a fault after the element whose key was null left");
                CollectionAssert.AreEqual(new string?[] { "Ben" }, lookupQuery["Ben"].Select(person => person.Name).ToList(), "an element whose key was null disturbed the grouping of another");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void AGroupingIsFoundByAKeyTheLookupsComparerHoldsEqual()
    {
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { new("ben") });
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!, StringComparer.OrdinalIgnoreCase))
            {
                var groupings = ((IEnumerable<IObservableGrouping<string, TestPerson>>)lookupQuery).ToList();
                Assert.HasCount(1, groupings, "the element was not grouped to begin with");
                Assert.AreSame(groupings[0], lookupQuery["BEN"], "the indexer did not find the grouping of a key the lookup's comparer holds equal");
                Assert.IsTrue(lookupQuery.ContainsKey("BEN"), "the lookup did not contain a key its comparer holds equal to one it has");
                Assert.IsTrue(lookupQuery.TryGetValue("BEN", out var found), "the lookup did not find a key its comparer holds equal to one it has");
                Assert.AreSame(groupings[0], found, "the lookup found another grouping for a key its comparer holds equal");
                Assert.HasCount(1, lookupQuery.Keys, "asking for a key the lookup's comparer holds equal to one it has made another grouping");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AKeyChangingToOneItsComparerHoldsEqualLeavesTheElementWhereItIs(bool useDirectSubscription)
    {
        var first = new TestPerson("ben");
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { first, new("Ben") });
        var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!, StringComparer.OrdinalIgnoreCase))
            {
                var groupings = ((IEnumerable<IObservableGrouping<string, TestPerson>>)lookupQuery).ToList();
                Assert.HasCount(1, groupings, "the two elements were not grouped together to begin with");
                var grouping = groupings[0];
                Assert.HasCount(2, grouping, "the two elements were not grouped together to begin with");
                Assert.AreSame(first, grouping[0], "the element whose key will change was not the first of its grouping to begin with");
                var announcements = 0;
                void collectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
                    ++announcements;
                grouping.CollectionChanged += collectionChanged;
                ((INotifyCollectionChanged)lookupQuery).CollectionChanged += collectionChanged;
                first.Name = "BEN";
                ((INotifyCollectionChanged)lookupQuery).CollectionChanged -= collectionChanged;
                grouping.CollectionChanged -= collectionChanged;
                Assert.AreEqual(0, announcements, "the grouping or the lookup announced a change when an element's key changed to one the lookup's comparer holds equal");
                Assert.AreEqual("ben", grouping.Key, "the grouping's key changed when an element's key changed to one the lookup's comparer holds equal");
                Assert.HasCount(2, grouping);
                Assert.AreSame(first, grouping[0], "the element moved within its grouping when its key changed to one the lookup's comparer holds equal");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    /// <summary>
    /// An element which announces every assignment of its tag, including of one equal to the tag it had
    /// </summary>
    public sealed class Tagged(string tag) :
        INotifyPropertyChanged
    {
        string tag = tag;

        public string Tag
        {
            get => tag;
            set
            {
                tag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tag)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void AKeyChangingToOneOnlyItsComparerTellsApartMovesTheElement()
    {
        var before = new string('a', 2);
        var after = new string('a', 2);
        var element = new Tagged(before);
        var source = new ObservableRangeCollection<Tagged>(new[] { element });
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(tagged => tagged.Tag, (IEqualityComparer<string>)ReferenceEqualityComparer.Instance))
            {
                IObservableGrouping<string, Tagged>? groupingOf(string key) =>
                    ((IEnumerable<IObservableGrouping<string, Tagged>>)lookupQuery).SingleOrDefault(grouping => ReferenceEquals(grouping.Key, key));
                CollectionAssert.AreEqual(new[] { element }, groupingOf(before)?.ToList(), "the element was not grouped by its key to begin with");
                element.Tag = after;
                CollectionAssert.AreEqual(new[] { element }, groupingOf(after)?.ToList(), "the element did not join the grouping of a key the lookup's comparer tells apart from the one it had");
                Assert.HasCount(0, groupingOf(before)!, "the element stayed in the grouping of a key it no longer has");
                Assert.IsNull(lookupQuery.OperationFault, "the lookup reported a fault for two keys its comparer tells apart");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseKeyIsNoLongerNullJoinsItsGroupingAndIsNoLongerReported(bool useDirectSubscription)
    {
        var keyless = new TestPerson();
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { new("Ben"), keyless });
        var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!))
            {
                Assert.IsNotNull(lookupQuery.OperationFault, "the lookup reported no fault while an element's key was null");
                keyless.Name = "Erin";
                Assert.IsNull(lookupQuery.OperationFault, "the lookup still reported a fault after the key which was null became one it can hold");
                CollectionAssert.AreEqual(new[] { keyless }, lookupQuery["Erin"].ToList(), "an element whose key is no longer null did not join the grouping of its key");
                CollectionAssert.AreEqual(new string?[] { "Ben" }, lookupQuery["Ben"].Select(person => person.Name).ToList(), "an element whose key was null disturbed the grouping of another");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    /// <summary>
    /// A comparer which holds two numbers equal where they have the same tens, and so holds every number below ten equal to zero
    /// </summary>
    sealed class ByTens :
        IEqualityComparer<int>
    {
        public bool Equals(int x, int y) =>
            x / 10 == y / 10;

        public int GetHashCode(int obj) =>
            obj / 10;
    }

    [TestMethod]
    public void AGroupingsKeyIsItsFirstElementsWhereTheComparerHoldsThatKeyEqualToTheDefaultValue()
    {
        var source = new ObservableRangeCollection<TestPerson>(new TestPerson[] { new("Ben") });
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var lookupQuery = sourceQuery.ObserveToLookup(person => person.Name!.Length, new ByTens()))
            {
                var groupings = ((IEnumerable<IObservableGrouping<int, TestPerson>>)lookupQuery).ToList();
                Assert.HasCount(1, groupings, "the element was not grouped");
                Assert.AreEqual(3, groupings[0].Key, "the grouping's key is not the key of the element it was made for");
                source[0].Name = "Erin";
                Assert.AreEqual(3, groupings[0].Key, "the grouping's key changed when an element's key changed to one the lookup's comparer holds equal");
                Assert.HasCount(1, groupings[0], "the element left its grouping when its key changed to one the lookup's comparer holds equal");
                source[0].Name = "Christopher";
                Assert.HasCount(0, groupings[0], "the element stayed in the grouping of a key the lookup's comparer tells apart from the one it now has");
                Assert.AreEqual(11, ((IEnumerable<IObservableGrouping<int, TestPerson>>)lookupQuery).Single(grouping => grouping.Count == 1).Key, "the grouping the element joined does not have the element's key");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
}
