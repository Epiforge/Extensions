namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
public class CollectionWhere
{
    static int ElementFaultCount(Exception? operationFault) =>
        operationFault switch
        {
            null => 0,
            AggregateException aggregateException => aggregateException.InnerExceptions.OfType<EvaluationFaultException>().Count(),
            EvaluationFaultException => 1,
            _ => -1
        };

    [TestMethod]
    public void ElementFaultsAccumulateAcrossSourceChanges()
    {
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(p => p.Name!.Length == 4))
            {
                Assert.IsNull(whereQuery.OperationFault);
                var firstFaulting = new TestPerson();
                var secondFaulting = new TestPerson();
                source.Add(firstFaulting);
                Assert.AreEqual(1, ElementFaultCount(whereQuery.OperationFault));
                source.Add(secondFaulting);
                Assert.AreEqual(2, ElementFaultCount(whereQuery.OperationFault));
                source.Remove(firstFaulting);
                Assert.AreEqual(1, ElementFaultCount(whereQuery.OperationFault));
                source.Remove(secondFaulting);
                Assert.IsNull(whereQuery.OperationFault);
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void ElementFaultsAreCountedPerOccurrence()
    {
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(p => p.Name!.Length == 4))
            {
                var faulting = new TestPerson();
                source.Add(faulting);
                source.Add(faulting);
                Assert.AreEqual(2, ElementFaultCount(whereQuery.OperationFault));
                source.Remove(faulting);
                Assert.AreEqual(1, ElementFaultCount(whereQuery.OperationFault));
                source.Remove(faulting);
                Assert.IsNull(whereQuery.OperationFault);
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void ElementFaultsDoNotDependOnTheOrderOfChanges()
    {
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(p => p.Name!.Length == 4))
            {
                var faulting = new TestPerson();
                source.Add(faulting);
                source.Add(faulting);
                Assert.AreEqual(2, ElementFaultCount(whereQuery.OperationFault));
                faulting.Name = "Bill";
                Assert.IsNull(whereQuery.OperationFault);
                faulting.Name = null;
                Assert.AreEqual(2, ElementFaultCount(whereQuery.OperationFault));
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void ElementFaultsSurviveUnrelatedRemoval()
    {
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(p => p.Name!.Length == 4))
            {
                var faulting = new TestPerson();
                source.Add(faulting);
                Assert.AreEqual(1, ElementFaultCount(whereQuery.OperationFault));
                source.RemoveAt(0);
                Assert.AreEqual(1, ElementFaultCount(whereQuery.OperationFault));
                source.Remove(faulting);
                Assert.IsNull(whereQuery.OperationFault);
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void ElementResultChanges()
    {
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(p => p.Name!.Length == 4))
            {
                Assert.IsNull(whereQuery.OperationFault);
                Assert.IsTrue(new string[] { "John", "Erin" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source[0].Name = "Johnny";
                Assert.IsTrue(new string[] { "Erin" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source[1].Name = "Emilia";
                Assert.IsTrue(new string[] { "Erin" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source[12].Name = "Jack";
                Assert.IsTrue(new string[] { "Erin", "Jack" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                using var whereQuery2 = sourceQuery.ObserveWhere(p => p.Name!.Length == 4);
                Assert.AreNotSame(whereQuery, whereQuery2);
                Assert.AreEqual(1, sourceQuery.CachedObservableQueries);
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
            Assert.AreEqual(1, collectionObserver.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void ElementsAdded()
    {
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(p => p.Name!.Length == 4))
            {
                Assert.IsNull(whereQuery.OperationFault);
                Assert.IsTrue(new string[] { "John", "Erin" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.Add(new TestPerson("Jack"));
                Assert.IsTrue(new string[] { "John", "Erin", "Jack" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.Add(new TestPerson("Chuck"));
                Assert.IsTrue(new string[] { "John", "Erin", "Jack" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.AddRange(new TestPerson[] { new TestPerson("Jill"), new TestPerson("Nick") });
                Assert.IsTrue(new string[] { "John", "Erin", "Jack", "Jill", "Nick" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.AddRange(new TestPerson[] { new TestPerson("Clint"), new TestPerson("Harry") });
                Assert.IsTrue(new string[] { "John", "Erin", "Jack", "Jill", "Nick" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.AddRange(new TestPerson[] { new TestPerson("Dana"), new TestPerson("Ray") });
                Assert.IsTrue(new string[] { "John", "Erin", "Jack", "Jill", "Nick", "Dana" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source[14] = new TestPerson("Tony");
                Assert.IsTrue(new string[] { "John", "Erin", "Tony", "Jill", "Nick", "Dana" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                using var whereQuery2 = sourceQuery.ObserveWhere(p => p.Name!.Length == 4);
                Assert.AreNotSame(whereQuery, whereQuery2);
                Assert.AreEqual(1, sourceQuery.CachedObservableQueries);
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
            Assert.AreEqual(1, collectionObserver.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void ElementsRemoved()
    {
        var source = TestPerson.CreatePeopleCollection();
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(p => p.Name!.Length == 5))
            {
                Assert.IsNull(whereQuery.OperationFault);
                Assert.IsTrue(new string[] { "Emily", "Cliff", "Craig", "Bryan", "James", "Steve" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.RemoveAt(1);
                Assert.IsTrue(new string[] { "Cliff", "Craig", "Bryan", "James", "Steve" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.RemoveAt(0);
                Assert.IsTrue(new string[] { "Cliff", "Craig", "Bryan", "James", "Steve" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.RemoveRange(9, 2);
                Assert.IsTrue(new string[] { "Cliff", "Craig", "Steve" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                source.RemoveRange(8, 2);
                Assert.IsTrue(new string[] { "Cliff", "Craig" }.SequenceEqual(whereQuery.Select(person => person.Name)));
                using var whereQuery2 = sourceQuery.ObserveWhere(p => p.Name!.Length == 5);
                Assert.AreNotSame(whereQuery, whereQuery2);
                Assert.AreEqual(1, sourceQuery.CachedObservableQueries);
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
            Assert.AreEqual(1, collectionObserver.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
    [TestMethod]
    public void EmptyingTheSourceInOneChangeRemovesEveryMatchInOneChange()
    {
        var source = new ObservableRangeCollection<int>(Enumerable.Range(0, 20));
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(value => value % 3 == 0))
            {
                var before = whereQuery.ToList();
                var announcements = new List<NotifyCollectionChangedEventArgs>();
                void collectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
                    announcements.Add(e);
                whereQuery.CollectionChanged += collectionChanged;
                source.RemoveRange(0, source.Count);
                whereQuery.CollectionChanged -= collectionChanged;
                Assert.AreEqual(1, announcements.Count, "emptying the source was not announced as one change");
                Assert.AreEqual(NotifyCollectionChangedAction.Remove, announcements[0].Action);
                Assert.AreEqual(0, announcements[0].OldStartingIndex);
                CollectionAssert.AreEqual(before, announcements[0].OldItems, "the removal did not carry every match in order");
                Assert.AreEqual(0, whereQuery.Count);
                Assert.AreEqual(0, whereQuery.ToList().Count);
                source.AddRange(Enumerable.Range(0, 7));
                CollectionAssert.AreEqual(new[] { 0, 3, 6 }, whereQuery.ToList());
                source[1] = 9;
                CollectionAssert.AreEqual(new[] { 0, 9, 3, 6 }, whereQuery.ToList());
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
    [TestMethod]
    public void RangesOfThousandsAgreeWithLinq()
    {
        var source = new ObservableRangeCollection<int>(Enumerable.Range(0, 5000));
        var collectionObserver = CollectionObserverHelpers.Create();
        using (var sourceQuery = collectionObserver.ObserveReadOnlyList(source))
        {
            using (var whereQuery = sourceQuery.ObserveWhere(value => value % 3 == 0))
            using (var selectQuery = sourceQuery.ObserveSelect(value => value * 2))
            {
                void check(string context)
                {
                    CollectionAssert.AreEqual(source.Where(value => value % 3 == 0).ToList(), whereQuery.ToList(), $"{context}: the filter diverged");
                    CollectionAssert.AreEqual(source.Select(value => value * 2).ToList(), selectQuery.ToList(), $"{context}: the projection diverged");
                    Assert.AreEqual(source.Count(value => value % 3 == 0), whereQuery.Count, $"{context}: the filter's count diverged");
                    for (var i = 0; i < source.Count; i += 997)
                        Assert.AreEqual(source[i] * 2, selectQuery[i], $"{context}: the projection's indexer diverged at {i}");
                }
                check("built");
                source.InsertRange(1000, Enumerable.Range(10000, 4500));
                check("after inserting 4,500");
                source.RemoveRange(500, 4000);
                check("after removing 4,000");
                source.ReplaceRange(100, 3000, Enumerable.Range(20000, 2500));
                check("after replacing 3,000 with 2,500");
                source.Reset(Enumerable.Range(30000, 6000));
                check("after a reset to 6,000");
            }
            Assert.AreEqual(0, sourceQuery.CachedObservableQueries);
        }
        Assert.AreEqual(0, collectionObserver.CachedObservableQueries);
        Assert.AreEqual(0, collectionObserver.ExpressionObserver.CachedObservableExpressions);
    }
}
