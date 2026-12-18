namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Counts how many times the library holds each value it is to dispose of, since a method can hand out again an instance it handed out before, as a pool does, or one the library constructed itself, as reading a query does, so that the instance is disposed of only once the library holds it nowhere, and once however many times it was let go of
/// </summary>
/// <remarks>
/// A value is held from when what made it returned until it is let go of (see <see cref="MadeValues.LetGoOf"/>), whichever observer had it made. Each value is counted in the one stripe its identity falls to, under the lock of that stripe alone; everything done here concerns a single value and runs none of the consumer's code, so no thread ever holds the locks of two stripes. An instance handed out by the consumer's code on one thread at the instant the library begins to dispose of it on another is disposed of all the same, as it was open when that code looked
/// </remarks>
static class HeldValues
{
    sealed class Holding
    {
        /// <summary>
        /// How many times the value is held
        /// </summary>
        internal int Held;
        /// <summary>
        /// How many times the value was let go of without having come to its disposal yet
        /// </summary>
        internal int LetGo;
    }

    /// <summary>
    /// The values of one part of all identities, which threads concerned with those of another never wait for
    /// </summary>
    sealed class Stripe
    {
#if IS_NET_9_0_OR_GREATER
        internal readonly Lock Access = new();
#else
        internal readonly object Access = new();
#endif
        internal readonly ConditionalWeakTable<object, Holding> Holdings = new();
    }

    /// <summary>
    /// How many bits of a hash tell the stripes apart
    /// </summary>
    const int countBits = 6;

    static readonly Stripe[] stripes = [.. Enumerable.Range(0, 1 << countBits).Select(_ => new Stripe())];

    /// <summary>
    /// Yields the stripe a value's identity falls to, by the highest bits of a product all the bits of its hash reach, since the table in each stripe tells its values apart by the lowest of that hash, which would otherwise be alike in all of them
    /// </summary>
    static Stripe StripeOf(object value) =>
        stripes[unchecked((uint)RuntimeHelpers.GetHashCode(value) * 2654435769U) >> (32 - countBits)];

    /// <summary>
    /// Counts a value as held once more, where it can be disposed of, and yields it
    /// </summary>
    internal static object? Hold(object? value)
    {
        if (value is not (IDisposable or IAsyncDisposable))
            return value;
        var stripe = StripeOf(value);
        using (OwedInterrupts.EnterLeaf(stripe.Access))
            ++OwedInterrupts.LeafOf((stripe, value), static counting => counting.stripe.Holdings.GetOrCreateValue(counting.value)).Held;
        return value;
    }

    /// <summary>
    /// Counts a value as held once less, and as let go of until <see cref="IsHeldNoLonger"/> is asked of it, yielding whether the value is counted at all
    /// </summary>
    internal static bool LetGo(object value)
    {
        var stripe = StripeOf(value);
        using (OwedInterrupts.EnterLeaf(stripe.Access))
        {
            if (!stripe.Holdings.TryGetValue(value, out var holding))
                return false;
            if (holding.Held > 0)
                --holding.Held;
            ++holding.LetGo;
            return true;
        }
    }

    /// <summary>
    /// Determines whether a value let go of is to be disposed of, which it is where it is held nowhere and this is the last time it was let go of, and counts it no longer where it is
    /// </summary>
    internal static bool IsHeldNoLonger(object value, bool wasCounted)
    {
        var stripe = StripeOf(value);
        using (OwedInterrupts.EnterLeaf(stripe.Access))
        {
            if (!stripe.Holdings.TryGetValue(value, out var holding))
                return true;
            if (wasCounted)
                --holding.LetGo;
            if (holding.Held > 0 || holding.LetGo > 0)
                return false;
            OwedInterrupts.Leaf((stripe, value), static counted => counted.stripe.Holdings.Remove(counted.value));
            return true;
        }
    }
}
