namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
public class CollectionOrderByLargeChanges
{
    static readonly string[] names = ["Bill", "A", "Erin", "Georgie", "Cliff", "Jo", "Nan", "Hunt", "Erin", "Jo", "Al", "Bea"];

    static void ApplyToMirror(List<TestPerson> mirror, NotifyCollectionChangedEventArgs e, IEnumerable<TestPerson> query)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                for (var i = 0; i < e.NewItems!.Count; ++i)
                    mirror.Insert(e.NewStartingIndex + i, (TestPerson)e.NewItems[i]!);
                break;
            case NotifyCollectionChangedAction.Remove:
                for (var i = 0; i < e.OldItems!.Count; ++i)
                    Assert.AreSame(e.OldItems[i], mirror[e.OldStartingIndex + i], "a removal announced an element which was not where it said");
                mirror.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                break;
            case NotifyCollectionChangedAction.Replace:
                mirror.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                for (var i = 0; i < e.NewItems!.Count; ++i)
                    mirror.Insert(e.OldStartingIndex + i, (TestPerson)e.NewItems[i]!);
                break;
            case NotifyCollectionChangedAction.Move:
                var moved = mirror.GetRange(e.OldStartingIndex, e.OldItems!.Count);
                mirror.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                mirror.InsertRange(e.NewStartingIndex, moved);
                break;
            case NotifyCollectionChangedAction.Reset:
                mirror.Clear();
                mirror.AddRange(query);
                break;
        }
    }

    static TestPerson CreatePerson(Random random) =>
        random.Next(10) == 0 ? new TestPerson() : new TestPerson(names[random.Next(names.Length)]);

    static void ExpectInsertion(List<TestPerson> expected, IEnumerable<TestPerson> arriving)
    {
        foreach (var group in arriving.GroupBy(person => person))
        {
            var person = group.Key;
            if (person.Name is null)
                continue;
            var count = group.Count();
            var block = expected.FindIndex(other => ReferenceEquals(other, person));
            if (block < 0)
            {
                var key = person.Name.Length;
                block = 0;
                while (block < expected.Count && expected[block].Name!.Length <= key)
                    ++block;
            }
            expected.InsertRange(block, Enumerable.Repeat(person, count));
        }
    }

    static void ExpectRemoval(List<TestPerson> expected, IEnumerable<TestPerson> leaving)
    {
        foreach (var person in leaving)
            if (person.Name is not null)
                expected.RemoveAt(expected.FindIndex(other => ReferenceEquals(other, person)));
    }

    [TestMethod]
    public void ElementsWithEqualKeysStayInTheOrderTheyArrivedAcrossLargeChanges()
    {
        var source = new ObservableRangeCollection<string>(Enumerable.Range(0, 40).Select(i => $"{(char)('a' + i % 5)}{i}"));
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var orderByQuery = sourceQuery.ObserveOrderBy(value => value[0]))
            {
                var expected = source.OrderBy(value => value[0]).ToList();
                CollectionAssert.AreEqual(expected, orderByQuery.ToList(), "built");
                var arriving = Enumerable.Range(100, 30).Select(i => $"{(char)('a' + i % 5)}{i}").ToList();
                source.InsertRange(10, arriving);
                expected = expected.Concat(arriving).OrderBy(value => value[0]).ToList();
                CollectionAssert.AreEqual(expected, orderByQuery.ToList(), "after a large insertion, elements with equal keys did not keep the order they arrived in");
                var leaving = source.Skip(5).Take(30).ToList();
                source.RemoveRange(5, 30);
                expected = expected.Where(value => !leaving.Contains(value)).ToList();
                CollectionAssert.AreEqual(expected, orderByQuery.ToList(), "after a large removal, the elements which stayed did not keep their order");
                source.InsertRange(0, leaving);
                expected = expected.Concat(leaving).OrderBy(value => value[0]).ToList();
                CollectionAssert.AreEqual(expected, orderByQuery.ToList(), "after reinserting, elements with equal keys did not keep the order they arrived in");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    [Timeout(300000)]
    public void LargeChangesAreFollowedInStepsASubscriberFindsTheOrderingConsistentWith()
    {
        for (var seed = 0; seed < 30; ++seed)
        {
            var random = new Random(seed);
            var source = new ObservableRangeCollection<TestPerson>(Enumerable.Range(0, 40).Select(_ => CreatePerson(random)));
            var collectionObserver = CollectionObserverHelpers.Create();
            using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
            {
                using (var orderByQuery = sourceQuery.ObserveOrderBy(person => person.Name!.Length))
                {
                    var expected = new List<TestPerson>();
                    ExpectInsertion(expected, source);
                    CollectionAssert.AreEqual(expected, orderByQuery.ToList(), $"seed {seed}: built");
                    var mirror = new List<TestPerson>(orderByQuery);
                    var notifications = 0;
                    void collectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
                    {
                        ++notifications;
                        ApplyToMirror(mirror, e, orderByQuery);
                        Assert.AreEqual(mirror.Count, orderByQuery.Count, $"seed {seed}: a subscriber found a count other than the notifications so far give");
                        for (var i = 0; i < mirror.Count; ++i)
                            Assert.AreSame(mirror[i], orderByQuery[i], $"seed {seed}: a subscriber found an element at {i} other than the notifications so far give");
                    }
                    orderByQuery.CollectionChanged += collectionChanged;
                    for (var step = 0; step < 60; ++step)
                    {
                        var before = source.ToList();
                        var operation = MutateSource(random, source);
                        var context = $"seed {seed}, step {step}, after {operation}";
                        var after = source.ToList();
                        var leaving = new List<TestPerson>(before);
                        foreach (var person in after)
                            leaving.Remove(person);
                        var arriving = new List<TestPerson>(after);
                        foreach (var person in before)
                            arriving.Remove(person);
                        ExpectRemoval(expected, leaving);
                        ExpectInsertion(expected, arriving);
                        CollectionAssert.AreEqual(expected, orderByQuery.ToList(), $"{context}: the ordering is not where placing and removing one element at a time leaves it");
                        CollectionAssert.AreEqual(expected, mirror, $"{context}: the notification mirror diverged");
                    }
                    orderByQuery.CollectionChanged -= collectionChanged;
                    Assert.IsTrue(notifications > 0, $"seed {seed}: nothing was announced");
                }
                Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
            }
            Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
            Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
        }
    }

    static string MutateSource(Random random, ObservableRangeCollection<TestPerson> source)
    {
        var count = source.Count;
        var choice = random.Next(100);
        if (count < 8 || choice < 40)
        {
            var index = random.Next(count + 1);
            var added = Enumerable.Range(0, random.Next(2, 30)).Select(_ => count > 0 && random.Next(4) == 0 ? source[random.Next(count)] : CreatePerson(random)).ToList();
            source.InsertRange(index, added);
            return $"insert {added.Count} at {index}";
        }
        if (choice < 80)
        {
            var removeCount = random.Next(2, count + 1);
            var index = random.Next(count - removeCount + 1);
            source.RemoveRange(index, removeCount);
            return $"remove {removeCount} at {index}";
        }
        if (choice < 92)
        {
            var replaceCount = random.Next(2, count + 1);
            var index = random.Next(count - replaceCount + 1);
            var replacements = Enumerable.Range(0, random.Next(2, 30)).Select(_ => CreatePerson(random)).ToList();
            source.ReplaceRange(index, replaceCount, replacements);
            return $"replace {replaceCount} at {index} with {replacements.Count}";
        }
        var moveCount = random.Next(2, Math.Min(10, count) + 1);
        var oldIndex = random.Next(count - moveCount + 1);
        var newIndex = random.Next(count - moveCount + 1);
        source.MoveRange(oldIndex, newIndex, moveCount);
        return $"move {moveCount} from {oldIndex} to {newIndex}";
    }
}
