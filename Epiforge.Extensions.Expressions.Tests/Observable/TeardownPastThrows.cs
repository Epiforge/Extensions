namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An observation, or a query, being let go of which meets a handler whose removal throws still lets go of everything else, and what the removal threw is reported, not thrown into the caller
/// </summary>
[TestClass]
public class TeardownPastThrows
{
    static string Described(Exception? thrown) =>
        thrown is null ? "nothing was thrown" : $"what was thrown: {thrown.GetType().Name} at {thrown.StackTrace}";

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationLetsGoOfEverythingItReadsThoughRemovingItsHandlerFromTwoOfThemThrows(bool useDirectSubscription)
    {
        var partner = new Query.ElementChangeClaims.Claimed(7);
        var element = new Query.ElementChangeClaims.Claimed(5) { Partner = partner };
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observation = observer.Observe(claimed => claimed.Rank + claimed.Partner!.Rank, element);
        Assert.AreEqual(12, observation.Evaluation.Result);
        Assert.AreNotEqual(0, element.HandlerCount, "nothing subscribed to the element, so this row does not try what it is for");
        Assert.AreNotEqual(0, partner.HandlerCount, "nothing subscribed to the partner, so this row does not try what it is for");
        using var reported = Query.QueryTeardownPastThrows.ExpectRemovals(element, partner);
        element.ThrowOnNextRemove();
        partner.ThrowOnNextRemove();
        var thrown = Query.QueryTeardownPastThrows.AssertRemovalsReported(reported, Caught(observation.Dispose), "letting go", element, partner);
        Assert.AreEqual(0, element.HandlerCount, $"the observation kept a handler on the element; {Described(thrown)}");
        Assert.AreEqual(0, partner.HandlerCount, $"the observation kept a handler on the partner, removing one from the element having thrown first; {Described(thrown)}");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationLetsGoOfASharedValueThoughRemovingItsHandlerFromTheElementThrows(bool useDirectSubscription)
    {
        var element = new Query.ElementChangeClaims.Claimed(5);
        var gate = new Query.ElementChangeClaims.Gate();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observation = observer.Observe(claimed => claimed.Rank + gate.Rank, element);
        Assert.AreEqual(5, observation.Evaluation.Result);
        Assert.AreNotEqual(0, gate.HandlerCount, "nothing subscribed to the shared value, so this row does not try what it is for");
        using var reported = Query.QueryTeardownPastThrows.ExpectRemovals(element);
        element.ThrowOnNextRemove();
        var thrown = Query.QueryTeardownPastThrows.AssertRemovalsReported(reported, Caught(observation.Dispose), "letting go", element);
        Assert.AreEqual(0, element.HandlerCount, $"the observation kept a handler on the element; {Described(thrown)}");
        Assert.AreEqual(0, gate.HandlerCount, $"the observation kept a handler on the shared value, removing one from the element having thrown first; {Described(thrown)}");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationLetsGoOfTheSecondOfTwoValuesThoughLettingGoOfTheFirstThrows(bool useDirectSubscription)
    {
        var element = new Query.ElementChangeClaims.Claimed(5);
        var first = new Query.ElementChangeClaims.Gate();
        var second = new Query.ElementChangeClaims.Gate();
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var observation = observer.Observe(claimed => claimed.Rank + first.Rank + second.Rank, element);
        Assert.AreEqual(5, observation.Evaluation.Result);
        Assert.AreNotEqual(0, first.HandlerCount, "nothing subscribed to the first value, so this row does not try what it is for");
        Assert.AreNotEqual(0, second.HandlerCount, "nothing subscribed to the second value, so this row does not try what it is for");
        using var reported = Query.QueryTeardownPastThrows.ExpectRemovals(first);
        first.ThrowOnNextRemove();
        Exception? reached = null;
        try
        {
            observation.Dispose();
        }
        catch (Exception ex)
        {
            reached = ex;
        }
        var thrown = Query.QueryTeardownPastThrows.AssertRemovalsReported(reported, reached, "letting go of the first value", first);
        Assert.AreEqual(0, first.HandlerCount, $"the observation kept a handler on the first value; {Described(thrown)}");
        Assert.AreEqual(0, second.HandlerCount, $"the observation kept a handler on the second value, letting go of the first having thrown; {Described(thrown)}");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryLetsGoOfTheSecondOfTwoSharedValuesThoughLettingGoOfTheFirstThrows(string kind)
    {
        var element = new Query.ElementChangeClaims.Claimed(5);
        var first = new Query.ElementChangeClaims.Gate();
        var second = new Query.ElementChangeClaims.Gate();
        var source = new ObservableRangeCollection<Query.ElementChangeClaims.Claimed>(new[] { element, new Query.ElementChangeClaims.Claimed(3) });
        var sourceQuery = Query.ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(claimed => claimed.Rank + first.Rank + second.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(claimed => claimed.Rank + first.Rank + second.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(claimed => (IComparable)(claimed.Rank + first.Rank + second.Rank))
        };
        element.Rank = 6;
        using var reported = Query.QueryTeardownPastThrows.ExpectRemovals(first);
        first.ThrowOnNextRemove();
        Exception? reached = null;
        try
        {
            query.Dispose();
        }
        catch (Exception ex)
        {
            reached = ex;
        }
        sourceQuery.Dispose();
        var thrown = Query.QueryTeardownPastThrows.AssertRemovalsReported(reported, reached, "letting go of the first shared value", first);
        Assert.AreEqual(0, first.HandlerCount, $"the query kept a handler on the first shared value; {Described(thrown)}");
        Assert.AreEqual(0, second.HandlerCount, $"the query kept a handler on the second shared value, letting go of the first having thrown; {Described(thrown)}");
    }
}
