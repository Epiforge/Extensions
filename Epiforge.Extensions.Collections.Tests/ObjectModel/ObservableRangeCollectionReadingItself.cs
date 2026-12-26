namespace Epiforge.Extensions.Collections.Tests.ObjectModel;

/// <summary>
/// A range collection told to replace its elements by those of a sequence which reads the collection itself, or which a handler changes as the collection does, takes the sequence as it was when the method was called, while one told to add or remove those of a sequence reads it as it goes
/// </summary>
[TestClass]
public class ObservableRangeCollectionReadingItself
{
    static IEnumerable<int> SequenceOver(ObservableRangeCollection<int> collection, string shape) =>
        shape switch
        {
            "itself" => collection,
            "a filter" => collection.Where(item => item % 2 == 0),
            "a view" => new System.Collections.ObjectModel.ReadOnlyCollection<int>(collection),
            "an array" => collection.Where(item => item % 2 == 0).ToArray(),
            _ => collection.Where(item => item % 2 == 0).ToList()
        };

    static void AssertTakesTheSequenceAsItWas(string shape, bool individually, Action<ObservableRangeCollection<int>, IEnumerable<int>> operation, Func<IReadOnlyList<int>, IReadOnlyList<int>, IEnumerable<int>> expected)
    {
        var collection = new ObservableRangeCollection<int>([1, 2, 3, 4], individually);
        var mirror = collection.ToList();
        collection.CollectionChanged += (_, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                mirror.Clear();
                mirror.AddRange(collection);
                return;
            }
            if (e.OldItems is { } oldItems)
                mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
            if (e.NewItems is { } newItems)
                mirror.InsertRange(e.NewStartingIndex, newItems.Cast<int>());
        };
        var sequence = SequenceOver(collection, shape);
        var after = expected([.. collection], [.. sequence]).ToArray();
        operation(collection, sequence);
        CollectionAssert.AreEqual(after, collection.ToArray(), $"the collection holds {string.Join(", ", collection)}");
        CollectionAssert.AreEqual(after, mirror, $"what was announced comes to {string.Join(", ", mirror)}");
    }

    [TestMethod]
    [DataRow("itself", false)]
    [DataRow("a filter", false)]
    [DataRow("a view", false)]
    [DataRow("an array", false)]
    [DataRow("a list", false)]
    [DataRow("itself", true)]
    [DataRow("a filter", true)]
    [DataRow("a view", true)]
    [DataRow("an array", true)]
    [DataRow("a list", true)]
    public void AResetTakesTheSequenceAsItWas(string shape, bool individually) =>
        AssertTakesTheSequenceAsItWas(shape, individually, (collection, items) => collection.Reset(items), (_, items) => items);

    [TestMethod]
    [DataRow("itself", false)]
    [DataRow("a filter", false)]
    [DataRow("a view", false)]
    [DataRow("itself", true)]
    [DataRow("a filter", true)]
    [DataRow("a view", true)]
    [DataRow("a list", true)]
    public void AReplacementOfAllTakesTheSequenceAsItWas(string shape, bool individually) =>
        AssertTakesTheSequenceAsItWas(shape, individually, (collection, items) => collection.ReplaceAll(items), (_, items) => items);

    [TestMethod]
    [DataRow("itself", false)]
    [DataRow("a filter", false)]
    [DataRow("a view", false)]
    [DataRow("itself", true)]
    [DataRow("a filter", true)]
    [DataRow("a view", true)]
    [DataRow("a list", true)]
    public void AReplacementOfARangeTakesTheSequenceAsItWas(string shape, bool individually) =>
        AssertTakesTheSequenceAsItWas(shape, individually, (collection, items) => collection.ReplaceRange(1, 2, items), (before, items) => [before[0], .. items, before[3]]);

    [TestMethod]
    [DataRow("itself", false)]
    [DataRow("a filter", false)]
    [DataRow("a view", false)]
    public void AnInsertionTakesTheSequenceAsItWas(string shape, bool individually) =>
        AssertTakesTheSequenceAsItWas(shape, individually, (collection, items) => collection.InsertRange(1, items), (before, items) => [before[0], .. items, .. before.Skip(1)]);

    [TestMethod]
    [DataRow("itself", false)]
    [DataRow("a filter", false)]
    [DataRow("a view", false)]
    public void AnAdditionTakesTheSequenceAsItWas(string shape, bool individually) =>
        AssertTakesTheSequenceAsItWas(shape, individually, (collection, items) => collection.AddRange(items), (before, items) => [.. before, .. items]);

    [TestMethod]
    [DataRow("itself", false)]
    [DataRow("a filter", false)]
    [DataRow("a view", false)]
    public void ARemovalTakesTheSequenceAsItWas(string shape, bool individually) =>
        AssertTakesTheSequenceAsItWas(shape, individually, (collection, items) => collection.RemoveRange(items), (before, items) => before.Where(item => !items.Contains(item)));

    sealed class Exposing(IEnumerable<int> items) :
        ObservableRangeCollection<int>(items)
    {
        public IEnumerable<int> Elements =>
            Items;
    }

    [TestMethod]
    public void AResetToTheListHoldingTheElementsKeepsThem()
    {
        var collection = new Exposing([1, 2, 3, 4]);
        collection.Reset(collection.Elements);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, collection.ToArray());
    }

    [TestMethod]
    public void AResetToASequenceWhichThrowsLeavesTheCollectionAsItWas()
    {
        var collection = new ObservableRangeCollection<int>([1, 2, 3, 4]);
        var announced = 0;
        collection.CollectionChanged += (_, _) => ++announced;
        Assert.ThrowsException<DivideByZeroException>(() => collection.Reset(new[] { 1, 0 }.Select(item => 1 / item)));
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, collection.ToArray());
        Assert.AreEqual(0, announced);
    }

    static readonly Dictionary<string, Action<ObservableRangeCollection<int>, IEnumerable<int>>> operations = new()
    {
        ["AddRange"] = (collection, items) => collection.AddRange(items),
        ["InsertRange"] = (collection, items) => collection.InsertRange(1, items),
        ["RemoveRange"] = (collection, items) => collection.RemoveRange(items),
        ["ReplaceAll"] = (collection, items) => collection.ReplaceAll(items),
        ["ReplaceRange"] = (collection, items) => collection.ReplaceRange(1, 2, items),
        ["Reset"] = (collection, items) => collection.Reset(items)
    };

    /// <summary>
    /// A collection which can be enumerated but neither counted nor copied
    /// </summary>
    sealed class OnlyEnumerable(params int[] items) :
        ICollection<int>
    {
        public int Count =>
            throw new NotSupportedException();

        public bool IsReadOnly =>
            true;

        public void Add(int item) =>
            throw new NotSupportedException();

        public void Clear() =>
            throw new NotSupportedException();

        public bool Contains(int item) =>
            throw new NotSupportedException();

        public void CopyTo(int[] array, int arrayIndex) =>
            throw new NotSupportedException();

        public IEnumerator<int> GetEnumerator() =>
            items.AsEnumerable().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public bool Remove(int item) =>
            throw new NotSupportedException();
    }

    [TestMethod]
    [DataRow("AddRange", true, "1,2,3,4,2,4,9")]
    [DataRow("InsertRange", true, "1,2,4,9,2,3,4")]
    [DataRow("RemoveRange", false, "1,3")]
    [DataRow("RemoveRange", true, "1,3")]
    [DataRow("ReplaceAll", true, "2,4,9")]
    [DataRow("ReplaceRange", true, "1,2,4,9,4")]
    [DataRow("Reset", false, "2,4,9")]
    [DataRow("Reset", true, "2,4,9")]
    public void NothingIsAskedOfACollectionButToBeEnumerated(string operation, bool individually, string expected)
    {
        var collection = new ObservableRangeCollection<int>([1, 2, 3, 4], individually);
        operations[operation](collection, new OnlyEnumerable(2, 4, 9));
        Assert.AreEqual(expected, string.Join(",", collection));
    }

    [TestMethod]
    [DataRow("ReplaceAll", "a list", "1,2,3,4")]
    [DataRow("ReplaceAll", "an array", "1,2,3,4")]
    [DataRow("ReplaceRange", "a list", "1,1,2,3,4,4")]
    [DataRow("ReplaceRange", "an array", "1,1,2,3,4,4")]
    [DataRow("Reset", "a list", "1,2,3,4")]
    [DataRow("Reset", "an array", "1,2,3,4")]
    public void WhatAHandlerKeepsInStepWithTheCollectionIsTakenAsItWas(string operation, string shape, string expected)
    {
        var collection = new ObservableRangeCollection<int>([1, 2, 3, 4], true);
        var list = collection.ToList();
        var array = collection.ToArray();
        collection.CollectionChanged += (_, _) =>
        {
            list.Clear();
            list.AddRange(collection);
            for (var i = 0; i < array.Length; ++i)
                array[i] = i < collection.Count ? collection[i] : 0;
        };
        operations[operation](collection, shape is "a list" ? list : array);
        Assert.AreEqual(expected, string.Join(",", collection));
    }

    static IEnumerable<int> Telling(List<string> log, bool throws)
    {
        foreach (var item in new[] { 2, 4 })
        {
            log.Add($"yields {item}");
            yield return item;
        }
        if (throws)
            throw new DivideByZeroException();
    }

    /// <summary>
    /// A range added, inserted or removed with an event for each element is read as it is announced, an element at a time, and what was announced before the sequence threw stays
    /// </summary>
    [TestMethod]
    [DataRow("AddRange", false, "yields 2, Add 2, yields 4, Add 4", "1,2,3,4,2,4")]
    [DataRow("AddRange", true, "yields 2, Add 2, yields 4, Add 4", "1,2,3,4,2,4")]
    [DataRow("InsertRange", false, "yields 2, Add 2, yields 4, Add 4", "1,2,4,2,3,4")]
    [DataRow("InsertRange", true, "yields 2, Add 2, yields 4, Add 4", "1,2,4,2,3,4")]
    [DataRow("RemoveRange", false, "yields 2, Remove 2, yields 4, Remove 4", "1,3")]
    [DataRow("RemoveRange", true, "yields 2, Remove 2, yields 4, Remove 4", "1,3")]
    public void ARangeWithAnEventForEachElementIsReadAsItIsAnnounced(string operation, bool throws, string expectedLog, string expected)
    {
        var collection = new ObservableRangeCollection<int>([1, 2, 3, 4], true);
        var log = new List<string>();
        collection.CollectionChanged += (_, e) => log.Add($"{e.Action} {(e.NewItems ?? e.OldItems)![0]}");
        if (throws)
            Assert.ThrowsException<DivideByZeroException>(() => operations[operation](collection, Telling(log, true)));
        else
            operations[operation](collection, Telling(log, false));
        Assert.AreEqual(expectedLog, string.Join(", ", log));
        Assert.AreEqual(expected, string.Join(",", collection));
    }
}
