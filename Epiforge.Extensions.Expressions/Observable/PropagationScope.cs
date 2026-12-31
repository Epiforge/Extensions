namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Marks the thread as propagating a change through the graph for the lifetime of the scope, holding each affected observation's notification back until the outermost scope ends so that no consumer sees an evaluation which was never simultaneously true of the graph's inputs
/// </summary>
readonly ref struct PropagationScope
{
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
    /// Gets what announces the change this thread is propagating
    /// </summary>
    [field: ThreadStatic]
    internal static object? Source { get; private set; }

    /// <summary>
    /// Records an observation to be notified when the outermost scope ends, which each observation may do only once per propagation
    /// </summary>
    internal static void Enlist(IEvaluationAnnouncer announcer) =>
        (pending ??= []).Add(announcer);

    /// <summary>
    /// Begins a scope for the engine whose made values are specified, which counts the thread, or for none where nothing is left to be told of the change
    /// </summary>
    /// <param name="source">What announces the change</param>
    internal PropagationScope(object? source)
    {
        sourceBefore = Source;
        Source = source;
        ++depth;
    }

    readonly object? sourceBefore;

    [SuppressMessage("Code Analysis", "CA1822: Mark members as static", Justification = "the using statement binds to an instance method, so a scope whose whole state is thread-static still cannot be static")]
    public void Dispose()
    {
        Source = sourceBefore;
        End();
    }

    /// <summary>
    /// Ends this scope, evaluating what was recorded and announcing what was held back where it is the outermost
    /// </summary>
    [SuppressMessage("Code Analysis", "CA1508: Avoid dead conditional code", Justification = "raising a notification can reenter this scope and assign the field, which the analyzer cannot see")]
    static void End()
    {
        if (--depth != 0)
            return;
        if (pending is { Count: > 0 } flushing)
            Flush(flushing);
        Discards.Sweep();
    }

    /// <summary>
    /// Announces to each query what of it changed, and to one of which several elements did only once, since those changed together
    /// </summary>
    static void Flush(List<IEvaluationAnnouncer> flushing)
    {
        pending = null;
        if (flushing is [var only])
        {
            only.ClearPendingNotification();
            only.RaisePendingNotification(false);
            flushing.Clear();
            pending ??= flushing;
            return;
        }
        var elements = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        foreach (var announcer in flushing)
        {
            announcer.ClearPendingNotification();
            ++CollectionsMarshal.GetValueRefOrAddDefault(elements, announcer.Owner, out _);
        }
        foreach (var announcer in flushing)
            if (elements.Remove(announcer.Owner, out var count))
                announcer.RaisePendingNotification(count > 1);
        flushing.Clear();
        pending ??= flushing;
    }
}

/// <summary>
/// Announces a change of an evaluation once the change which led to it has reached everything it reaches
/// </summary>
interface IEvaluationAnnouncer
{
    /// <summary>
    /// The query which reads the evaluation
    /// </summary>
    object Owner { get; }

    void ClearPendingNotification();

    void RaisePendingNotification(bool isForAll);
}
