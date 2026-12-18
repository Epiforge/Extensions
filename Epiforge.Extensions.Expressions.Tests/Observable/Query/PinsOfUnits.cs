namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself pins each value nothing announces when a unit's evaluation first reads it: a unit keeps what it read, a unit arriving after the value moved reads the new one, and a unit whose evaluation faulted before it reached the read reads the value when an evaluation of its own first does
/// </summary>
[TestClass]
public class PinsOfUnits
{
    /// <summary>
    /// Makes a collection observer whose queries observe their elements themselves, without the optimizer the suite's observers carry, which folds a captured value into a constant before the query sees its lambda
    /// </summary>
    static CollectionObserver Observer() =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));

    static string Held(string kind, object query, IReadOnlyList<ElementChangeClaims.Claimed> labeled)
    {
        string Label(ElementChangeClaims.Claimed element) =>
            ((char)('a' + labeled.ToList().IndexOf(element))).ToString();
        return kind switch
        {
            "where" => string.Join(",", ((IEnumerable<ElementChangeClaims.Claimed>)query).Select(Label)),
            "select" => string.Join(",", (IEnumerable<int>)query),
            _ => string.Join(",", ((IEnumerable<ElementChangeClaims.Claimed>)query).Select(Label))
        };
    }

    [TestMethod]
    [DataRow("where", "")]
    [DataRow("select", "-4,-90")]
    [DataRow("order by", "a,b")]
    public void AUnitWhoseArrivalFaultedBeforeItReachedACapturedValueReadsTheValueWhenItsEvaluationFirstDoes(string kind, string expected)
    {
        var threshold = 5;
        var a = new ElementChangeClaims.Claimed(0, 0);
        var b = new ElementChangeClaims.Claimed(0, 10);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>([b]);
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(x => 10 / x.Other > threshold),
            "select" => sourceQuery.ObserveSelect(x => 10 / x.Other - threshold),
            _ => sourceQuery.ObserveOrderBy(x => (IComparable)(10 / x.Other - threshold))
        };
        using (query)
        {
            if (kind == "order by")
                OrderingObservedDirectly.AssertObserves(query, true);
            else
                ElementObservation.AssertObserves(query, true);
            source.Add(a);
            threshold = 100;
            a.Other = 1;
            Assert.AreEqual(expected, Held(kind, query, [a, b]), "the unit used a value read at its arrival, which its evaluation never reached");
        }
    }

    [TestMethod]
    [DataRow("where", "a|a|a,b")]
    [DataRow("select", "2,-3|3,-2|3,1")]
    [DataRow("order by", "b,a|b,a|b,a")]
    public void UnitsWhoseArrivalsACapturedValueMovedBetweenEachKeepWhatTheyRead(string kind, string expected)
    {
        var threshold = 5;
        var a = new ElementChangeClaims.Claimed(7);
        var b = new ElementChangeClaims.Claimed(7);
        var source = new ObservableRangeCollection<ElementChangeClaims.Claimed>();
        using var sourceQuery = Observer().ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(x => x.Rank > threshold),
            "select" => sourceQuery.ObserveSelect(x => x.Rank - threshold),
            _ => sourceQuery.ObserveOrderBy(x => (IComparable)(x.Rank - threshold))
        };
        using (query)
        {
            if (kind == "order by")
                OrderingObservedDirectly.AssertObserves(query, true);
            else
                ElementObservation.AssertObserves(query, true);
            var held = new List<string>();
            source.Add(a);
            threshold = 10;
            source.Add(b);
            held.Add(Held(kind, query, [a, b]));
            a.Rank = 8;
            b.Rank = 8;
            held.Add(Held(kind, query, [a, b]));
            b.Rank = 11;
            held.Add(Held(kind, query, [a, b]));
            Assert.AreEqual(expected, string.Join("|", held), "a unit did not keep the value it read at its arrival");
        }
    }
}
