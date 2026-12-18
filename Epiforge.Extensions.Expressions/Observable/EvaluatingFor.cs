namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// The observation whose compiled evaluation the calling thread is making, and the state that evaluation reads, so that a shared subexpression the evaluation takes for the first time is subscribed to by the observation before the evaluation reads its value
/// </summary>
/// <remarks>
/// An evaluation which takes a shared subexpression builds it, and that build evaluates an observation of its own, so each evaluation keeps the one it interrupts and puts it back as it ends; a read made with any other state, such as that of an element a query listens to, belongs to no observation here and subscribes nothing
/// </remarks>
static class EvaluatingFor
{
    [ThreadStatic]
    static object?[]? evaluatedState;
    [ThreadStatic]
    static DirectObservableExpression? evaluated;

    /// <summary>
    /// Begins the evaluation of an observation reading the specified state, yielding the evaluation it interrupts
    /// </summary>
    internal static Frame Begin(object?[] state, DirectObservableExpression observation)
    {
        var interrupted = new Frame(evaluatedState, evaluated);
        evaluatedState = state;
        evaluated = observation;
        return interrupted;
    }

    /// <summary>
    /// Ends the evaluation reading the specified state, putting back the one it interrupted, which is done once however many times it is asked for, since nothing else evaluates with that state meanwhile
    /// </summary>
    internal static void End(object?[] state, Frame interrupted)
    {
        if (!ReferenceEquals(evaluatedState, state))
            return;
        evaluatedState = interrupted.State;
        evaluated = interrupted.Observation;
    }

    /// <summary>
    /// Yields the observation whose evaluation in progress reads the specified state, if any
    /// </summary>
    internal static DirectObservableExpression? Of(object?[] state) =>
        ReferenceEquals(evaluatedState, state) ? evaluated : null;

    internal readonly struct Frame(object?[]? state, DirectObservableExpression? observation)
    {
        internal readonly object?[]? State = state;
        internal readonly DirectObservableExpression? Observation = observation;
    }
}
