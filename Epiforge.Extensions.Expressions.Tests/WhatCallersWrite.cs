namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// What a caller writes without a cast, which has to compile
/// </summary>
[TestClass]
public class WhatCallersWrite
{
    [TestMethod]
    public void ListsWhichAreBothKindsOfList()
    {
        var observer = new CollectionObserver();
        var numbers = new ObservableCollection<int> { 1, 2 };
        IObservableCollectionQuery<int> query = observer.ObserveList(numbers);
        IObservableCollectionQuery<int> throughTheInterface = ((ICollectionObserver)observer).ObserveList(numbers);
        IObservableCollectionQuery<int> array = observer.ObserveList(new int[] { 1, 2 });
        IObservableCollectionQuery<object?> untyped = observer.ObserveList(new System.Collections.ArrayList { 1, 2 });
        IList known = numbers;
        IObservableCollectionQuery<object?> byItsType = observer.ObserveList(known);
        IObservableCollectionQuery<object?> byItsTypeThroughTheInterface = ((ICollectionObserver)observer).ObserveList(known);
        var within = new ExpressionObserver().Observe(() => observer.ObserveList(known).ObserveCount().Evaluation.Result + observer.ObserveList(numbers).ObserveCount().Evaluation.Result);
        numbers.Add(3);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, query.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, throughTheInterface.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, array.ToArray());
        CollectionAssert.AreEqual(new object[] { 1, 2 }, untyped.ToArray());
        CollectionAssert.AreEqual(new object[] { 1, 2, 3 }, byItsType.ToArray());
        CollectionAssert.AreEqual(new object[] { 1, 2, 3 }, byItsTypeThroughTheInterface.ToArray());
        Assert.AreEqual(6, within.Evaluation.Result);
    }

    [TestMethod]
    public void HandlersOfDictionariesAndLookups()
    {
        var numbers = new ObservableCollection<int> { 1, 2 };
        var query = new CollectionObserver().ObserveReadOnlyList(numbers);
        var dictionary = query.ObserveToDictionary(number => number, number => $"{number}");
        var lookup = query.ObserveToLookup(number => number);
        var told = new List<string>();
        dictionary.DictionaryChanged += (_, e) => told.Add($"{e.NewItems.Single().Value}");
        lookup.DictionaryChanged += (_, e) => told.Add($"{e.NewItems.Single().Value.Single() * 10}");
        numbers.Add(3);
        CollectionAssert.AreEquivalent(new[] { "3", "30" }, told);
    }
}
