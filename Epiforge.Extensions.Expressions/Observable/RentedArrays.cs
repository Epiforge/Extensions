namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Rents arrays from the runtime's shared pools, whose locks are held only for a few statements with no wait inside, so that no interrupt ends what an array is rented for
/// </summary>
static class RentedArrays
{
    internal static T[] Rent<T>(int length) =>
        OwedInterrupts.LeafOf(length, static length => ArrayPool<T>.Shared.Rent(length));

    internal static void Return<T>(T[] array, bool clears = false) =>
        OwedInterrupts.Leaf((array, clears), static returned => ArrayPool<T>.Shared.Return(returned.array, returned.clears));
}
