namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What lambdas made and no longer need, which is disposed of once no handler this thread is in may still be using it
/// </summary>
static class Discards
{
    /// <summary>
    /// The one of those which wait to let go that came last, unless something else came after it
    /// </summary>
    [ThreadStatic]
    static ILeaves? last;

    [ThreadStatic]
    static int leaving;

    /// <summary>
    /// What the sweep this thread is in has yet to take, or nothing while it is in none
    /// </summary>
    [ThreadStatic]
    static Queue<(CollectionObserver? Observer, object Value)>? sweeping;

    [ThreadStatic]
    static int telling;

    /// <summary>
    /// Values, each with the observer of the query which made it, and what else runs the app's code
    /// </summary>
    [ThreadStatic]
    static Queue<(CollectionObserver? Observer, object Value)>? waiting;

    /// <summary>
    /// How many places are kept for the next to wait
    /// </summary>
    const int MostKept = 4_096;

    internal static void Add(CollectionObserver observer, object value) =>
        Wait(observer, value);

    /// <summary>
    /// Begins to take queries down, during which none of the app's code may run
    /// </summary>
    internal static void BeginLeaving()
    {
        ++leaving;
        ++telling;
    }

    internal static void BeginTelling() =>
        ++telling;

    internal static void EndLeaving()
    {
        --leaving;
        --telling;
    }

    internal static void EndTelling() =>
        --telling;

    /// <summary>
    /// Has something no longer hear the app's objects, though not while this thread takes queries down
    /// </summary>
    /// <remarks>
    /// Those which wait one right after the other hang in a chain, of which only the first waits here, so that a query of many elements needs no room to leave.
    /// </remarks>
    internal static void LetGo(ILeaves one)
    {
        if (leaving == 0)
            one.StopHearing();
        else if (last is { } before)
            last = before.NextToLeave = one;
        else
        {
            Wait(null, one);
            last = one;
        }
    }

    /// <summary>
    /// Runs what may call the app's code, though not while this thread takes queries down
    /// </summary>
    internal static void Run(Action act)
    {
        if (leaving == 0)
            act();
        else
            Wait(null, act);
    }

    /// <summary>
    /// Disposes of what waits, unless this thread is telling of a change
    /// </summary>
    /// <remarks>
    /// Disposing of one thing may take a query down, which sweeps as well. That sweep has the query let go of the app's objects at once, and leaves what lambdas made to the one under way, which takes it after all that waited before, so the depth of calls doesn't grow with how much waits.
    /// </remarks>
    internal static void Sweep()
    {
        if (telling > 0 || waiting is not { Count: > 0 } taken)
            return;
        last = null;
        waiting = null;
        if (sweeping is { } outer)
            LetGo(taken, outer);
        else
            Sweep(taken);
        if (waiting is null && taken.EnsureCapacity(0) <= MostKept)
            waiting = taken;
    }

    static void Sweep(Queue<(CollectionObserver? Observer, object Value)> taken)
    {
        sweeping = taken;
        try
        {
            while (taken.TryDequeue(out var one))
            {
                if (IsMade(one.Value))
                    one.Observer!.Discard(one.Value);
                else
                    LetGo(one.Value, taken);
                TakeWaiting(taken);
            }
        }
        finally
        {
            sweeping = null;
            if (taken.Count > 0)
            {
                TakeWaiting(taken);
                waiting = taken;
            }
        }
    }

    static void TakeWaiting(Queue<(CollectionObserver? Observer, object Value)> taken)
    {
        last = null;
        while (waiting is not null && waiting.TryDequeue(out var next))
            taken.Enqueue(next);
    }

    static void Wait(CollectionObserver? observer, object value)
    {
        last = null;
        (waiting ??= []).Enqueue((observer, value));
    }

    static void LetGo(Queue<(CollectionObserver? Observer, object Value)> taken, Queue<(CollectionObserver? Observer, object Value)> outer)
    {
        for (var left = taken.Count; left > 0; --left)
        {
            var one = taken.Dequeue();
            (IsMade(one.Value) ? outer : taken).Enqueue(one);
        }
        try
        {
            while (taken.TryDequeue(out var one))
                LetGo(one.Value, outer);
        }
        finally
        {
            while (taken.TryDequeue(out var one))
                outer.Enqueue(one);
        }
    }

    /// <summary>
    /// Runs what waits, or has one after the other let go; if that throws, the others go on waiting
    /// </summary>
    static void LetGo(object value, Queue<(CollectionObserver? Observer, object Value)> left)
    {
        if (value is not ILeaves next)
        {
            ((Action)value)();
            return;
        }
        for (ILeaves? one = next; one is not null; one = next)
        {
            next = one.NextToLeave!;
            one.NextToLeave = null;
            var hasLeft = false;
            try
            {
                one.StopHearing();
                hasLeft = true;
            }
            finally
            {
                if (!hasLeft && next is not null)
                    left.Enqueue((null, next));
            }
        }
    }

    static bool IsMade(object value) =>
        value is not (ILeaves or Action);
}

/// <summary>
/// Is told of the app's objects
/// </summary>
interface IHears
{
    /// <summary>
    /// Takes one of the app's events, whichever it is
    /// </summary>
    void Hear(object? sender, EventArgs e);
}

/// <summary>
/// Has handlers on the app's objects
/// </summary>
interface ILeaves
{
    /// <summary>
    /// Who waits to let go right after this
    /// </summary>
    ILeaves? NextToLeave { get; set; }

    void StopHearing();
}
