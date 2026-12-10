namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Marks the thread as propagating a change through the graph for the lifetime of the scope, holding each affected observation's notification back until the outermost scope ends so that no consumer sees an evaluation which was never simultaneously true of the graph's inputs
/// </summary>
readonly ref struct PropagationScope
{
    [ThreadStatic]
    static List<DirectObservableExpression>? deferred;
    [ThreadStatic]
    static int depth;
    [ThreadStatic]
    static List<IEvaluationAnnouncer>? pending;

    /// <summary>
    /// Gets whether the calling thread is within a propagation
    /// </summary>
    internal static bool IsPropagating =>
        depth != 0;

    /// <summary>
    /// Records an observation to be evaluated when the outermost scope ends, before anything it holds back is announced, unless it is recorded already, yielding whether the calling thread is propagating and so could record it
    /// </summary>
    /// <remarks>
    /// An observation reading several shared subexpressions which one change moves is thereby evaluated once, after every one of them has taken that change, rather than once for each of them and part of the time against one which has yet to take it
    /// </remarks>
    internal static bool Defer(DirectObservableExpression observation)
    {
        if (depth == 0)
            return false;
        if (observation.MarkDeferred())
            (deferred ??= []).Add(observation);
        return true;
    }

    /// <summary>
    /// Evaluates every observation recorded to be evaluated, and every one recorded while doing so, as the outermost scope ends, going past what an evaluation throws so that no observation is left unevaluated or marked as recorded, and throwing the first exception once every one has been evaluated
    /// </summary>
    [SuppressMessage("Code Analysis", "CA1508: Avoid dead conditional code", Justification = "evaluating an observation can record another, which assigns the field, and the analyzer cannot see that")]
    static void EvaluateDeferred()
    {
        ExceptionDispatchInfo? thrown = null;
        while (deferred is { Count: > 0 } evaluating)
        {
            deferred = null;
            for (int i = 0, ii = evaluating.Count; i < ii; ++i)
                try
                {
                    evaluating[i].EvaluateDeferred();
                }
                catch (Exception ex)
                {
                    thrown ??= ExceptionDispatchInfo.Capture(ex);
                }
            evaluating.Clear();
            deferred ??= evaluating;
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Records an observation to be notified when the outermost scope ends, which each observation may do only once per propagation
    /// </summary>
    internal static void Enlist(IEvaluationAnnouncer announcer) =>
        (pending ??= []).Add(announcer);

    public PropagationScope() =>
        ++depth;

    [SuppressMessage("Code Analysis", "CA1508: Avoid dead conditional code", Justification = "raising a notification can reenter this scope and assign the field, which the analyzer cannot see")]
    [SuppressMessage("Code Analysis", "CA1822: Mark members as static", Justification = "the using statement binds to an instance method, so a scope whose whole state is thread-static still cannot be static")]
    public void Dispose()
    {
        ExceptionDispatchInfo? thrown = null;
        if (depth == 1 && deferred is { Count: > 0 })
            try
            {
                EvaluateDeferred();
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        if (--depth != 0 || pending is not { Count: > 0 } flushing)
        {
            thrown?.Throw();
            return;
        }
        pending = null;
        for (int i = 0, ii = flushing.Count; i < ii; ++i)
            flushing[i].ClearPendingNotification();
        for (int i = 0, ii = flushing.Count; i < ii; ++i)
            try
            {
                flushing[i].RaisePendingNotification();
            }
            catch (Exception ex)
            {
                thrown ??= ExceptionDispatchInfo.Capture(ex);
            }
        flushing.Clear();
        pending ??= flushing;
        thrown?.Throw();
    }
}
