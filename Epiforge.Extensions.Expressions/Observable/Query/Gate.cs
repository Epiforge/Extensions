namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Lets threads change what queries show, or take queries down, but never both at once
/// </summary>
/// <remarks>
/// Whoever lets go of a query during a change leaves it to the thread which ends that, so nobody who disposes ever waits.
/// A change waits only while others take queries down, in which none of the app's code runs.
/// Nothing of a query runs, but to make it, unless the thread is inside that query's own gate. A query over those of two observers hears from beyond its gate, and enters it then.
/// </remarks>
sealed class Gate
{
    static readonly ConditionalWeakTable<object, Gate> gates = new();
    static volatile bool haveMet;

    /// <summary>
    /// The gates of which this thread is taking down what waits, each inside the one before it
    /// </summary>
    [ThreadStatic]
    static List<Gate>? emptying;

    readonly ConcurrentStack<IEnds> leaving = new();

    /// <summary>
    /// How many changes are under way, or, below none, how many threads take queries down
    /// </summary>
    int inside;

    /// <summary>
    /// Whether any query hears from beyond its gate, so that threads inside of two may meet at one element
    /// </summary>
    internal static bool HaveMet =>
        haveMet;

    /// <summary>
    /// Begins a change, which ends as what this yields is disposed of
    /// </summary>
    internal Change Enter(bool isFromOutside = true)
    {
        var chain = Chain.Current;
        if (isFromOutside)
            chain.Begin();
        ++chain.Entered;
        var wait = default(SpinWait);
        for (var seen = Volatile.Read(ref inside); seen < 0 || Interlocked.CompareExchange(ref inside, seen + 1, seen) != seen; seen = Volatile.Read(ref inside))
            if (seen < 0)
                wait.SpinOnce(-1);
        return new(this, chain);
    }

    void Empty()
    {
        (emptying ??= []).Add(this);
        try
        {
            while (leaving.TryPop(out var next))
                next.End();
        }
        finally
        {
            emptying.RemoveAt(emptying.Count - 1);
        }
    }

    /// <summary>
    /// Enters this for as long as a query hears one which goes by another gate, inside of which the thread is
    /// </summary>
    internal Change EnterFrom(Gate other) =>
        other == this ? default : Enter(false);

    /// <summary>
    /// Takes a query down now, or, during a change, has that done as it ends
    /// </summary>
    internal void Leave(IEnds one)
    {
        if (!TryTakeDown(one))
            leaving.Push(one);
        TakeDown();
    }

    /// <summary>
    /// Notes that a query which goes by this is to hear one which goes by another
    /// </summary>
    internal void Meet(Gate other)
    {
        if (other != this)
            haveMet = true;
    }

    /// <summary>
    /// Yields the one for all that is changed where a context has it changed
    /// </summary>
    internal static Gate Of(object? context) =>
        context is null ? new() : gates.GetValue(context, static _ => new());

    /// <summary>
    /// Takes down what waits, unless this thread is at that already, which then comes to it
    /// </summary>
    void TakeDown()
    {
        while (!leaving.IsEmpty && emptying?.Contains(this) != true && TryTakeDown(null))
        {
        }
    }

    bool TryTakeDown(IEnds? one)
    {
        for (var seen = Volatile.Read(ref inside); seen > 0 || Interlocked.CompareExchange(ref inside, seen - 1, seen) != seen; seen = Volatile.Read(ref inside))
            if (seen > 0)
                return false;
        Discards.BeginLeaving();
        try
        {
            if (one is null)
                Empty();
            else
                one.End();
        }
        finally
        {
            Discards.EndLeaving();
            Interlocked.Increment(ref inside);
        }
        Discards.Sweep();
        return true;
    }

    internal readonly struct Change(Gate gate, Chain chain) :
        IDisposable
    {
        public void Dispose()
        {
            if (gate is null)
                return;
            if (Interlocked.Decrement(ref gate.inside) == 0)
                gate.TakeDown();
            chain.Leave();
        }
    }
}

/// <summary>
/// Is taken down once nobody uses it any more
/// </summary>
interface IEnds
{
    void End();
}
