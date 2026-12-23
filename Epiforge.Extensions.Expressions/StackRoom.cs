namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Refuses to walk further down an expression too deeply nested for the thread's stack, by throwing <see cref="InsufficientExecutionStackException"/>, which a caller can catch, where going on would end the process
/// </summary>
/// <remarks>
/// <para>The library answers for its own recursion, and never for the consumer's: what is refused is a walk which has itself used much of the stack. One the consumer's code begins, though within another walk, as where a getter observes the expression it is read by, is a walk of its own, so that a recursion of the consumer's ends as it would without the library, by overflowing the stack where it never ends.</para>
/// <para>The runtime answers whether so much of the stack is left as it holds in reserve, 128 KiB where a pointer is 64 bits wide and half of that where it is 32, which a small thread never has however short the expression is; so what is refused is a walk which has used three eighths as much as the reserve itself, a quarter as much having been used since the runtime first answered that it was not left. Throwing the exception needs up to half of the reserve on the older runtimes, so a walk begun where less than about the whole of it is left may overflow the stack before it is refused.</para>
/// </remarks>
static class StackRoom
{
    /// <summary>
    /// A walk under way on the calling thread, which gives way to the one it was begun within as it is disposed of
    /// </summary>
    internal readonly ref struct Walk(nuint outer)
    {
        public void Dispose() =>
            walkFrom = outer;
    }

    /// <summary>
    /// The highest place of the thread's stack from which the runtime answered that its reserve was not left, the stack growing toward lower ones, or zero where it has not
    /// </summary>
    [ThreadStatic]
    static nuint shortFrom;
    /// <summary>
    /// The place of the thread's stack where the innermost walk under way began, zero where none is, or <see cref="unrefused"/>, nothing being refused in either case
    /// </summary>
    [ThreadStatic]
    static nuint walkFrom;

    /// <summary>
    /// What <see cref="walkFrom"/> is while nothing is refused, not even what is made meanwhile, which no place of a stack is
    /// </summary>
    const nuint unrefused = 1;

    /// <summary>
    /// Begins a walk on the calling thread, which lasts until what is returned is disposed of
    /// </summary>
    internal static Walk BeginWalk()
    {
        var outer = walkFrom;
        walkFrom = Place();
        return new(outer);
    }

    /// <summary>
    /// Begins a walk as <see cref="BeginWalk"/> does, unless nothing is refused, as where the consumer's selector makes a query as a change is taken
    /// </summary>
    internal static Walk BeginMake() =>
        walkFrom == unrefused ? new(unrefused) : BeginWalk();

    /// <summary>
    /// Goes on with the walk under way, if any
    /// </summary>
    internal static Walk ContinueWalk() =>
        new(walkFrom);

    /// <summary>
    /// Has nothing refused on the calling thread until what is returned is disposed of, which is for what the library does that has nobody to throw to, as when it takes a change of a source: what it walks then was accepted already, and refusing it would leave a query out of step with its source where going on may well succeed
    /// </summary>
    internal static Walk RefuseNothing()
    {
        var outer = walkFrom;
        walkFrom = unrefused;
        return new(outer);
    }

    internal static void Ensure()
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            EnsureWithinReserve();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void EnsureWithinReserve()
    {
        var place = Place();
        if (place > shortFrom)
            shortFrom = place;
        else if (shortFrom - place > (nuint)UIntPtr.Size * 4 * 1_024 && walkFrom > place && walkFrom - place > (nuint)UIntPtr.Size * 6 * 1_024)
            throw new InsufficientExecutionStackException();
    }

    static nuint Place()
    {
        byte here = 0;
        return (nuint)(nint)Unsafe.ByteOffset(ref Unsafe.NullRef<byte>(), ref here);
    }
}
