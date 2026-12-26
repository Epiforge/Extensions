namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class QueryOracleRegister
{
    /// <summary>
    /// One call of CopyTo while other threads change what a query holds copies one state the query held, or fails as Array.SetValue would where the array is too small; an ordering reads its count and then each place by its indexer under separate holds, so a copy made while a writer moves its elements tears; removed by S1
    /// </summary>
    [Soak]
    [Timeout(300000)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void ACopyOfAnOrderingMadeWhileWritersMoveItsElementsTears(bool observesElementsDirectly, bool typed) =>
        Assert.IsNotNull(CopyWhileWriting(observesElementsDirectly, typed, true, true));

    /// <summary>
    /// A filter copies the elements it keeps for reading them in order under one hold, so one call of CopyTo copies one state it held however writers change it
    /// </summary>
    [Soak]
    [Timeout(300000)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void ACopyOfAFilterMadeWhileWritersChangeItIsWhole(bool observesElementsDirectly, bool typed) =>
        Assert.IsNull(CopyWhileWriting(observesElementsDirectly, typed, true, false));

    /// <summary>
    /// An observation of a lambda of two parameters, begun on one thread as another changes the element it reads, holds what the element holds once nothing changes, under the direct option as under the graph's, where the element makes its value visible before it raises
    /// </summary>
    /// <remarks>
    /// Like <see cref="FirstListeningOnTheConsumersEvent.AnObservationFirstListeningToAnObjectAsAnotherThreadChangesItIsNotStaleAtRest"/>, a row which passes has not met the fault rather than proved its absence: an element which raised with no barrier after it stored was seen to leave an observation stale about three times in 3.4 million rounds
    /// </remarks>
    [Soak]
    [Timeout(300000)]
    public void ATwoParameterObservationBegunAsAnotherThreadChangesItsElementHoldsWhatTheElementHoldsUnderTheDirectOption()
    {
        var (stale, rounds, thrown) = ChangesFromSeveralThreads.BeginObservationsAsAnotherThreadChanges(true, true, TimeSpan.FromSeconds(60));
        Assert.IsNull(thrown, "the thread changing the element threw");
        Assert.AreEqual(0, stale, $"an observation rested stale at round {rounds}");
    }

    [Soak]
    [Timeout(300000)]
    public void ATwoParameterObservationBegunAsAnotherThreadChangesItsElementHoldsWhatTheElementHoldsUnderTheGraphsOption()
    {
        var (stale, rounds, thrown) = ChangesFromSeveralThreads.BeginObservationsAsAnotherThreadChanges(false, true, TimeSpan.FromSeconds(10));
        Assert.IsNull(thrown, "the thread changing the element threw");
        Assert.AreEqual(0, stale, $"an observation rested stale at round {rounds}");
    }
}
