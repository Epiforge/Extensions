namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Which queries observe their elements themselves and which build an observation of each, told by what subscribes to the elements
/// </summary>
[TestClass]
public class ElementObservationEligibility
{
    /// <summary>
    /// A value which is not of any element and which nothing announces a change to
    /// </summary>
    public static class Unannounced
    {
        public static int Threshold;
    }

    static (WatchedMember Element, ObservableRangeCollection<WatchedMember> Source) Elements()
    {
        var element = new WatchedMember("element", 5);
        return (element, new ObservableRangeCollection<WatchedMember>(new[] { element, new WatchedMember("other", 1) }));
    }

    [TestMethod]
    public void ElementsAreObservedDirectlyOnlyWhenTheOptionsSaySo()
    {
        Assert.IsFalse(new ExpressionObserverOptions().ObservesElementsDirectly);
        Assert.IsFalse(new ExpressionObserver().ObservesElementsDirectly);
        Assert.IsTrue(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }).ObservesElementsDirectly);
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryReadingOnlyMembersOfItsElementsObservesThemItself(string kind)
    {
        var (element, source) = Elements();
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank > 3),
            "select" => sourceQuery.ObserveSelect(member => member.Rank + 1),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)member.Rank)
        };
        Assert.IsTrue(ElementObservation.IsObservedDirectly(element), $"the element's subscribers were [{string.Join(", ", element.Subscribers)}]");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryReadingAValueSharedByItsElementsObservesThemItself(string kind)
    {
        var gate = new WatchedMember("gate", 3);
        var (element, source) = Elements();
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank > gate.Rank),
            "select" => sourceQuery.ObserveSelect(member => member.Rank + gate.Rank),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)(member.Rank * gate.Rank))
        };
        Assert.IsTrue(ElementObservation.IsObservedDirectly(element), $"the element's subscribers were [{string.Join(", ", element.Subscribers)}]");
    }

    [TestMethod]
    [DataRow("where", "the option")]
    [DataRow("select", "the option")]
    [DataRow("order by", "the option")]
    [DataRow("where", "direct subscription")]
    [DataRow("select", "direct subscription")]
    [DataRow("order by", "direct subscription")]
    public void AQueryBuildsAnObservationOfEachElementWhereItsObserverIsToldTo(string kind, string turnedOff)
    {
        var (element, source) = Elements();
        var options = new ExpressionObserverOptions();
        if (turnedOff == "the option")
            options.ObservesElementsDirectly = false;
        else
            options.UseObservationAcceleration = false;
        using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(options)).ObserveReadOnlyList(source);
        using IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank > 3),
            "select" => sourceQuery.ObserveSelect(member => member.Rank + 1),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)member.Rank)
        };
        Assert.IsFalse(ElementObservation.IsObservedDirectly(element), $"the element's subscribers were [{string.Join(", ", element.Subscribers)}]");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementArrivingAfterAValueNothingAnnouncesHasMovedHasAnObservationOfItsOwn(string kind)
    {
        var (element, source) = Elements();
        Unannounced.Threshold = 3;
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank > Unannounced.Threshold),
            "select" => sourceQuery.ObserveSelect(member => member.Rank + Unannounced.Threshold),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)(member.Rank * Unannounced.Threshold))
        };
        Assert.IsTrue(ElementObservation.IsObservedDirectly(element), $"the element which was there when the query was built was not observed by the query itself; its subscribers were [{string.Join(", ", element.Subscribers)}]");
        var sameValue = new WatchedMember("arriving while the value is what it was", 4);
        source.Add(sameValue);
        Assert.IsTrue(ElementObservation.IsObservedDirectly(sameValue), $"an element arriving while the value was what it had been was not observed by the query itself; its subscribers were [{string.Join(", ", sameValue.Subscribers)}]");
        Unannounced.Threshold = 7;
        var movedValue = new WatchedMember("arriving after the value moved", 4);
        source.Add(movedValue);
        Assert.IsTrue(ElementObservation.IsObservedDirectly(movedValue), $"an element arriving after the value moved was not observed by the query itself; its subscribers were [{string.Join(", ", movedValue.Subscribers)}]");
        Assert.IsFalse(movedValue.Subscribers.Contains("DirectSubscriptionAttachment"), $"an element arriving after the value moved had an observation of its own; its subscribers were [{string.Join(", ", movedValue.Subscribers)}]");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementReadThroughAReferenceToAnotherObjectHasAnObservationOfItsOwn(string kind)
    {
        var (element, source) = Elements();
        var alone = source[1];
        element.Partner = new WatchedMember("partner", 7);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Partner != null && member.Partner.Rank > 3),
            "select" => sourceQuery.ObserveSelect(member => member.Partner != null ? member.Partner.Rank : member.Rank),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)(member.Partner != null ? member.Partner.Rank : member.Rank))
        };
        Assert.IsTrue(ElementObservation.IsObservedDirectly(element), $"the element with a partner was not followed by the query itself; its subscribers were [{string.Join(", ", element.Subscribers)}]");
        Assert.IsFalse(element.Subscribers.Contains("DirectSubscriptionAttachment"), $"the element with a partner had an observation of its own; its subscribers were [{string.Join(", ", element.Subscribers)}]");
        Assert.IsTrue(ElementObservation.IsObservedDirectly(alone), $"the element with no partner was not observed by the query itself; its subscribers were [{string.Join(", ", alone.Subscribers)}]");
    }
}
