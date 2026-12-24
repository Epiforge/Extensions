#if !IS_NET_9_0_OR_GREATER
namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Compares values as <see cref="RuntimeHelpers.Equals(object, object)"/> does of .NET 9 and later, where this name stands for the runtime's own type; before that, the runtime takes in bytes past the end of a boxed structure, which nothing keeps alike in the boxes of equal ones
/// </summary>
static class BoxedValues
{
    static readonly ConcurrentDictionary<Type, int?> sizes = new();

    /// <summary>
    /// Determines whether two values are the very same instance, or structures of one type each byte of which is the same, so that no code of theirs runs; they are read again where garbage was collected meanwhile, which may move what both refer to between the reading of the one and of the other
    /// </summary>
    internal static new bool Equals(object? x, object? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (x is not ValueType || y is not ValueType || x.GetType() != y.GetType())
            return false;
        if (SizeOf(x.GetType()) is not { } size)
            return RuntimeHelpers.Equals(x, y);
        while (true)
        {
            var collections = GC.CollectionCount(0);
            var same = BytesOf(x, size).SequenceEqual(BytesOf(y, size));
            if (GC.CollectionCount(0) == collections)
                return same;
        }
    }

    static ReadOnlySpan<byte> BytesOf(object box, int size) =>
        MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<StrongBox<byte>>(box).Value, size);

    static int? SizeOf(Type type) =>
        sizes.TryGetValue(type, out var size) ? size : OwedInterrupts.LeafOf(type, static type => sizes.GetOrAdd(type, Measure));

    /// <summary>
    /// Yields how far apart the elements of an array of a structure are, which is how many bytes it holds, or <c>null</c> where there can be no such array: of a structure too large for one, or in a program compiled ahead of time with no code for one
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Where there is no code for the array the runtime's own comparison is used")]
    static int? Measure(Type type)
    {
        Array none;
        try
        {
            none = Array.CreateInstance(type, 0);
        }
        catch (Exception ex) when (ex is NotSupportedException or TypeLoadException)
        {
            return null;
        }
        while (true)
        {
            var collections = GC.CollectionCount(0);
            var size = (nint)Marshal.UnsafeAddrOfPinnedArrayElement(none, 1) - (nint)Marshal.UnsafeAddrOfPinnedArrayElement(none, 0);
            if (GC.CollectionCount(0) == collections)
                return (int)size;
        }
    }
}
#endif