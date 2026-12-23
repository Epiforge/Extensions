namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Refuses to walk further down an expression once the thread's stack is nearly used, by throwing <see cref="InsufficientExecutionStackException"/>, which a caller can catch, where going on would end the process
/// </summary>
/// <remarks>
/// The runtime answers whether so much of the stack is left as it holds in reserve, 128 KiB where a pointer is 64 bits wide and half of that where it is 32, which a small thread never has however short the expression is; so what is refused is a walk which has used a quarter as much as the reserve since the runtime first answered that it was not left, throwing the exception needing up to half of it on the older runtimes
/// </remarks>
static class StackRoom
{
    /// <summary>
    /// The highest place of the thread's stack from which the runtime answered that its reserve was not left, the stack growing toward lower ones, or zero where it has not
    /// </summary>
    [ThreadStatic]
    static nint shortFrom;

    internal static void Ensure()
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            EnsureWithinReserve();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void EnsureWithinReserve()
    {
        byte here = 0;
        var place = Unsafe.ByteOffset(ref Unsafe.NullRef<byte>(), ref here);
        if (place > shortFrom)
            shortFrom = place;
        else if (shortFrom - place > IntPtr.Size * 4 * 1_024)
            throw new InsufficientExecutionStackException();
    }
}
