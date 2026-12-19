namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query which keeps a total of its source, as a sum, an average, a greatest and a least value do, reads the source whole as a fault of it clears, when the source already holds the change which cleared it and has yet to announce it, so the change must not be counted again as it is announced
/// </summary>
[TestClass]
public class TotalsPastAFaultClearing
{
    sealed class Divisor(int value) :
        PropertyChangeNotifier
    {
        int value = value;

        public int Value
        {
            get => value;
            set => SetBackedProperty(ref this.value, in value);
        }
    }

    /// <summary>
    /// Compares values in their own order, counting how often it is asked to
    /// </summary>
    sealed class CountingComparer :
        IComparer<int>
    {
        public int Comparisons { get; set; }

        public int Compare(int x, int y)
        {
            ++Comparisons;
            return x.CompareTo(y);
        }
    }

    /// <summary>
    /// A number which counts how often the thread adds one to another or takes one from another
    /// </summary>
    readonly record struct Counted(int Value)
    {
        [ThreadStatic]
        static int operations;

        public static int Operations
        {
            get => operations;
            set => operations = value;
        }

        public static Counted operator +(Counted left, Counted right)
        {
            ++operations;
            return new(left.Value + right.Value);
        }

        public static Counted operator -(Counted left, Counted right)
        {
            ++operations;
            return new(left.Value - right.Value);
        }
    }

    static int Same(int value) =>
        value;

    static void AssertTotals(IObservableScalarQuery<int> query, string total, IEnumerable<int> values, string when)
    {
        var expected = total switch
        {
            "sum" => values.Sum(),
            "average" => values.Sum() / values.Count(),
            "max" => values.Max(),
            _ => values.Min()
        };
        var (fault, result) = query.Evaluation;
        Assert.IsNull(fault, $"the {total} was faulted {when}");
        Assert.AreEqual(expected, result, $"the {total} was wrong {when}");
    }

    static CollectionObserver Create(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static IObservableScalarQuery<int> Observe(IObservableCollectionQuery<Divisor> source, string total, Expression<Func<Divisor, int>> selector) =>
        total switch
        {
            "sum" => source.ObserveSum(selector),
            "average" => source.ObserveAverage(selector),
            "max" => source.ObserveMax(selector),
            _ => source.ObserveMin(selector)
        };

    [TestMethod]
    [DataRow("sum", 1, 6, false)]
    [DataRow("sum", 1, 6, true)]
    [DataRow("average", 1, 6, false)]
    [DataRow("average", 1, 6, true)]
    [DataRow("max", 1, 6, false)]
    [DataRow("max", 1, 6, true)]
    [DataRow("min", 6, 1, false)]
    [DataRow("min", 6, 1, true)]
    public void AnElementWhichRecoversIsCountedOnce(string total, int recovered, int then, bool observesElementsDirectly)
    {
        var elements = new Divisor[] { new(2), new(3), new(0) };
        using var source = Create(observesElementsDirectly).ObserveReadOnlyList(new ObservableRangeCollection<Divisor>(elements));
        using var query = Observe(source, total, element => 12 / element.Value);
        Assert.IsNotNull(query.Evaluation.Fault);
        elements[2].Value = recovered;
        AssertTotals(query, total, elements.Select(element => 12 / element.Value), "as the element recovered");
        elements[2].Value = then;
        AssertTotals(query, total, elements.Select(element => 12 / element.Value), "as the element changed after it had recovered");
    }

    [TestMethod]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("average", false)]
    [DataRow("average", true)]
    [DataRow("max", false)]
    [DataRow("max", true)]
    [DataRow("min", false)]
    [DataRow("min", true)]
    public void ElementsWhichRecoverInOneChangeAreCountedOnce(string total, bool observesElementsDirectly)
    {
        var shared = new Divisor(0);
        var elements = new Divisor[] { new(2), new(3), new(3) };
        using var source = Create(observesElementsDirectly).ObserveReadOnlyList(new ObservableRangeCollection<Divisor>(elements));
        using var query = Observe(source, total, element => element.Value + Same(12 / shared.Value));
        Assert.IsNotNull(query.Evaluation.Fault);
        shared.Value = 2;
        AssertTotals(query, total, elements.Select(element => element.Value + 12 / shared.Value), "as the elements recovered");
        foreach (var value in new[] { 1, 9 })
            foreach (var element in elements)
            {
                element.Value = value;
                AssertTotals(query, total, elements.Select(element => element.Value + 12 / shared.Value), $"as an element became {value} after they had recovered");
            }
    }

    [TestMethod]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("average", false)]
    [DataRow("average", true)]
    [DataRow("max", false)]
    [DataRow("max", true)]
    [DataRow("min", false)]
    [DataRow("min", true)]
    public void WhatLeavesWithAFaultedElementIsTakenOutOnce(string total, bool observesElementsDirectly)
    {
        var elements = new ObservableRangeCollection<Divisor>([new(0), new(1), new(6), new(1), new(6), new(3)]);
        using var source = Create(observesElementsDirectly).ObserveReadOnlyList(elements);
        using var query = Observe(source, total, element => 12 / element.Value);
        Assert.IsNotNull(query.Evaluation.Fault);
        elements.RemoveRange(0, 3);
        AssertTotals(query, total, elements.Select(element => 12 / element.Value), "as the faulted element left with two others");
    }

    [TestMethod]
    [DataRow("max by", 1, 6, 0, false)]
    [DataRow("max by", 1, 6, 0, true)]
    [DataRow("min by", 6, 1, 1, false)]
    [DataRow("min by", 6, 1, 1, true)]
    public void AnElementWhichRecoversIsNotGivenForAKeyItNoLongerHas(string which, int recovered, int then, int expected, bool observesElementsDirectly)
    {
        var elements = new Divisor[] { new(2), new(3), new(0) };
        using var source = Create(observesElementsDirectly).ObserveReadOnlyList(new ObservableRangeCollection<Divisor>(elements));
        using var query = which == "max by" ? source.ObserveMaxBy(element => 12 / element.Value) : source.ObserveMinBy(element => 12 / element.Value);
        Assert.IsNotNull(query.Evaluation.Fault);
        elements[2].Value = recovered;
        Assert.IsNull(query.Evaluation.Fault, "the query was still faulted as the element recovered");
        Assert.AreSame(elements[2], query.Evaluation.Result, "the query was wrong as the element recovered");
        elements[2].Value = then;
        Assert.IsNull(query.Evaluation.Fault, "the query was faulted as the element changed after it had recovered");
        Assert.AreSame(elements[expected], query.Evaluation.Result, "the query was wrong as the element changed after it had recovered");
    }

    [TestMethod]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("max", false)]
    [DataRow("max", true)]
    [DataRow("min by", false)]
    [DataRow("min by", true)]
    public void AChangeAfterAMoveDoesNotReadTheSourceWhole(string total, bool observesElementsDirectly)
    {
        var elements = Enumerable.Range(1, 5000).Select(value => new Divisor(value)).ToArray();
        var list = new ObservableRangeCollection<Divisor>(elements);
        using var source = Create(observesElementsDirectly).ObserveReadOnlyList(list);
        var comparer = new CountingComparer();
        using var sum = total == "sum" ? source.ObserveSum(element => new Counted(element.Value)) : null;
        using var max = total == "max" ? source.ObserveMax(element => element.Value, comparer) : null;
        using var minBy = total == "min by" ? source.ObserveMinBy(element => element.Value, comparer) : null;
        elements[10].Value = 12;
        list.Move(0, 4000);
        Counted.Operations = 0;
        comparer.Comparisons = 0;
        elements[10].Value = 6000;
        var values = elements.Select(element => element.Value).ToArray();
        if (sum is not null)
        {
            Assert.AreEqual(values.Sum(), sum.Evaluation.Result.Value);
            Assert.IsTrue(Counted.Operations < 100, $"the sum added and took away {Counted.Operations} times");
        }
        if (max is not null)
            Assert.AreEqual(6000, max.Evaluation.Result);
        if (minBy is not null)
            Assert.AreSame(elements[0], minBy.Evaluation.Result);
        Assert.IsTrue(comparer.Comparisons < 200, $"the query compared {comparer.Comparisons} times");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASumAnnouncesOnceAsItsFaultClears(bool observesElementsDirectly)
    {
        var elements = new Divisor[] { new(2), new(3), new(0) };
        using var source = Create(observesElementsDirectly).ObserveReadOnlyList(new ObservableRangeCollection<Divisor>(elements));
        using var query = source.ObserveSum(element => 12 / element.Value);
        var announced = new List<int>();
        query.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(query.Evaluation))
                announced.Add(query.Evaluation.Result);
        };
        elements[2].Value = 4;
        Assert.AreEqual("13", string.Join(", ", announced));
    }

    [TestMethod]
    public void ADictionaryNotEveryValueOfWhichPassesSaysSoOnceOneWhichFaultedRecovers()
    {
        var value = new Divisor(0);
        using var source = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(new ObservableDictionary<int, Divisor>(new Dictionary<int, Divisor> { [1] = new(2), [2] = value }));
        using var query = source.ObserveAll((key, element) => 12 / element.Value > 4);
        Assert.IsNotNull(query.Evaluation.Fault);
        value.Value = 6;
        var (fault, result) = query.Evaluation;
        Assert.IsNull(fault, "the fault was still reported after it cleared");
        Assert.IsFalse(result);
        value.Value = 0;
        Assert.IsNotNull(query.Evaluation.Fault, "the fault was not reported as it came back");
    }
}
