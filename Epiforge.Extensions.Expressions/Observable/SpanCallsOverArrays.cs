namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Replaces calls of <see cref="MemoryExtensions"/> over an array converted to a span, as C# 14 compiles an ordinary call such as <c>array.Contains(value)</c>, with calls which take the arrays themselves, so that no node of the expression is of a by-ref-like type, whose value neither the graph can hold nor the interpreter .NET evaluates expressions with where there is no dynamic code can pass
/// </summary>
/// <remarks>
/// Each call put in place makes the same conversions and calls the same method, or, where the library is built for no framework which has the method, does as it does, so it gives the same answer, which for an array which is <c>null</c> is that of an empty span. A call returning nothing or a by-ref-like value, one writing to a span and one given a span made of anything but an array or a string are left as they are
/// </remarks>
static class SpanCallsOverArrays
{
    /// <summary>
    /// The calls put in place, each named, constrained and given its parameters as the method of <see cref="MemoryExtensions"/> it takes the place of is, with an array for each span, which is how <see cref="FindOverArrays"/> pairs them
    /// </summary>
    static class Calls
    {
        internal static int BinarySearch<T, TComparable>(T[]? array, TComparable comparable)
            where TComparable : IComparable<T> =>
            MemoryExtensions.BinarySearch<T, TComparable>((ReadOnlySpan<T>)array, comparable);

        internal static int BinarySearch<T, TComparer>(T[]? array, T value, TComparer comparer)
            where TComparer : IComparer<T> =>
            MemoryExtensions.BinarySearch<T, TComparer>((ReadOnlySpan<T>)array, value, comparer);

        internal static int BinarySearch<T>(T[]? array, IComparable<T> comparable) =>
            MemoryExtensions.BinarySearch<T>((ReadOnlySpan<T>)array, comparable);

        internal static int CompareTo(char[]? array, char[]? other, StringComparison comparisonType) =>
            MemoryExtensions.CompareTo((ReadOnlySpan<char>)array, (ReadOnlySpan<char>)other, comparisonType);

        internal static bool Contains(char[]? array, char[]? other, StringComparison comparisonType) =>
            MemoryExtensions.Contains((ReadOnlySpan<char>)array, (ReadOnlySpan<char>)other, comparisonType);

        internal static bool Contains<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.Contains<T>((ReadOnlySpan<T>)array, value);

        internal static bool EndsWith(char[]? array, char[]? other, StringComparison comparisonType) =>
            MemoryExtensions.EndsWith((ReadOnlySpan<char>)array, (ReadOnlySpan<char>)other, comparisonType);

        internal static bool EndsWith<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.EndsWith<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static bool Equals(char[]? array, char[]? other, StringComparison comparisonType) =>
            MemoryExtensions.Equals((ReadOnlySpan<char>)array, (ReadOnlySpan<char>)other, comparisonType);

        internal static int IndexOf(char[]? array, char[]? other, StringComparison comparisonType) =>
            MemoryExtensions.IndexOf((ReadOnlySpan<char>)array, (ReadOnlySpan<char>)other, comparisonType);

        internal static int IndexOf<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOf<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int IndexOf<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOf<T>((ReadOnlySpan<T>)array, value);

        internal static int IndexOfAny<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int IndexOfAny<T>(T[]? array, T value0, T value1)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int IndexOfAny<T>(T[]? array, T value0, T value1, T value2)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1, value2);

        internal static bool IsWhiteSpace(char[]? array) =>
            MemoryExtensions.IsWhiteSpace((ReadOnlySpan<char>)array);

        internal static int LastIndexOf(char[]? array, char[]? other, StringComparison comparisonType) =>
            MemoryExtensions.LastIndexOf((ReadOnlySpan<char>)array, (ReadOnlySpan<char>)other, comparisonType);

        internal static int LastIndexOf<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOf<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int LastIndexOf<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOf<T>((ReadOnlySpan<T>)array, value);

        internal static int LastIndexOfAny<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int LastIndexOfAny<T>(T[]? array, T value0, T value1)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int LastIndexOfAny<T>(T[]? array, T value0, T value1, T value2)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1, value2);

        internal static bool Overlaps<T>(T[]? array, T[]? other) =>
            MemoryExtensions.Overlaps<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int SequenceCompareTo<T>(T[]? array, T[]? other)
            where T : IComparable<T> =>
            MemoryExtensions.SequenceCompareTo<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static bool SequenceEqual<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.SequenceEqual<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static bool SequenceEqual<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.SequenceEqual<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static bool StartsWith(char[]? array, char[]? other, StringComparison comparisonType) =>
            MemoryExtensions.StartsWith((ReadOnlySpan<char>)array, (ReadOnlySpan<char>)other, comparisonType);

        internal static bool StartsWith<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.StartsWith<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

#if IS_NET_7_0_OR_GREATER
        internal static int CommonPrefixLength<T>(T[]? array, T[]? other) =>
            MemoryExtensions.CommonPrefixLength<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int CommonPrefixLength<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.CommonPrefixLength<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int IndexOfAnyExcept<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int IndexOfAnyExcept<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value);

        internal static int IndexOfAnyExcept<T>(T[]? array, T value0, T value1)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int IndexOfAnyExcept<T>(T[]? array, T value0, T value1, T value2)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, value2);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T value0, T value1)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T value0, T value1, T value2)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, value2);
#endif

#if IS_NET_8_0_OR_GREATER
        internal static bool ContainsAny<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static bool ContainsAny<T>(T[]? array, SearchValues<T> values)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAny<T>((ReadOnlySpan<T>)array, values);

        internal static bool ContainsAny<T>(T[]? array, T value0, T value1)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAny<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static bool ContainsAny<T>(T[]? array, T value0, T value1, T value2)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAny<T>((ReadOnlySpan<T>)array, value0, value1, value2);

        internal static bool ContainsAnyExcept<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static bool ContainsAnyExcept<T>(T[]? array, SearchValues<T> values)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, values);

        internal static bool ContainsAnyExcept<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, value);

        internal static bool ContainsAnyExcept<T>(T[]? array, T value0, T value1)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static bool ContainsAnyExcept<T>(T[]? array, T value0, T value1, T value2)
            where T : IEquatable<T> =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, value2);

        internal static bool ContainsAnyExceptInRange<T>(T[]? array, T value0, T value1)
            where T : IComparable<T> =>
            MemoryExtensions.ContainsAnyExceptInRange<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static bool ContainsAnyInRange<T>(T[]? array, T value0, T value1)
            where T : IComparable<T> =>
            MemoryExtensions.ContainsAnyInRange<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int Count<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.Count<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int Count<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.Count<T>((ReadOnlySpan<T>)array, value);

        internal static int IndexOfAny<T>(T[]? array, SearchValues<T> values)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAny<T>((ReadOnlySpan<T>)array, values);

        internal static int IndexOfAnyExcept<T>(T[]? array, SearchValues<T> values)
            where T : IEquatable<T> =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, values);

        internal static int IndexOfAnyExceptInRange<T>(T[]? array, T value0, T value1)
            where T : IComparable<T> =>
            MemoryExtensions.IndexOfAnyExceptInRange<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int IndexOfAnyInRange<T>(T[]? array, T value0, T value1)
            where T : IComparable<T> =>
            MemoryExtensions.IndexOfAnyInRange<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int LastIndexOfAny<T>(T[]? array, SearchValues<T> values)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAny<T>((ReadOnlySpan<T>)array, values);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, SearchValues<T> values)
            where T : IEquatable<T> =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, values);

        internal static int LastIndexOfAnyExceptInRange<T>(T[]? array, T value0, T value1)
            where T : IComparable<T> =>
            MemoryExtensions.LastIndexOfAnyExceptInRange<T>((ReadOnlySpan<T>)array, value0, value1);

        internal static int LastIndexOfAnyInRange<T>(T[]? array, T value0, T value1)
            where T : IComparable<T> =>
            MemoryExtensions.LastIndexOfAnyInRange<T>((ReadOnlySpan<T>)array, value0, value1);
#endif

#if IS_NET_9_0_OR_GREATER
        internal static bool ContainsAny(char[]? array, SearchValues<string> values) =>
            MemoryExtensions.ContainsAny((ReadOnlySpan<char>)array, values);

        internal static bool EndsWith<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.EndsWith<T>((ReadOnlySpan<T>)array, value);

        internal static int IndexOfAny(char[]? array, SearchValues<string> values) =>
            MemoryExtensions.IndexOfAny((ReadOnlySpan<char>)array, values);

        internal static bool StartsWith<T>(T[]? array, T value)
            where T : IEquatable<T> =>
            MemoryExtensions.StartsWith<T>((ReadOnlySpan<T>)array, value);
#endif

#if IS_NET_10_0_OR_GREATER
        internal static bool Contains<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.Contains<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static bool ContainsAny<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.ContainsAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static bool ContainsAny<T>(T[]? array, T value0, T value1, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.ContainsAny<T>((ReadOnlySpan<T>)array, value0, value1, comparer);

        internal static bool ContainsAny<T>(T[]? array, T value0, T value1, T value2, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.ContainsAny<T>((ReadOnlySpan<T>)array, value0, value1, value2, comparer);

        internal static bool ContainsAnyExcept<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static bool ContainsAnyExcept<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static bool ContainsAnyExcept<T>(T[]? array, T value0, T value1, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, comparer);

        internal static bool ContainsAnyExcept<T>(T[]? array, T value0, T value1, T value2, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.ContainsAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, value2, comparer);

        internal static int Count<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.Count<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int Count<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.Count<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static int CountAny<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.CountAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int CountAny<T>(T[]? array, T[]? other)
            where T : IEquatable<T> =>
            MemoryExtensions.CountAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other);

        internal static int CountAny<T>(T[]? array, SearchValues<T> values)
            where T : IEquatable<T> =>
            MemoryExtensions.CountAny<T>((ReadOnlySpan<T>)array, values);

        internal static bool EndsWith<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.EndsWith<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static bool EndsWith<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.EndsWith<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static int IndexOf<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOf<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int IndexOf<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOf<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static int IndexOfAny<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOfAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int IndexOfAny<T>(T[]? array, T value0, T value1, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1, comparer);

        internal static int IndexOfAny<T>(T[]? array, T value0, T value1, T value2, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1, value2, comparer);

        internal static int IndexOfAnyExcept<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int IndexOfAnyExcept<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static int IndexOfAnyExcept<T>(T[]? array, T value0, T value1, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, comparer);

        internal static int IndexOfAnyExcept<T>(T[]? array, T value0, T value1, T value2, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.IndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, value2, comparer);

        internal static int LastIndexOf<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOf<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int LastIndexOf<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOf<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static int LastIndexOfAny<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOfAny<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int LastIndexOfAny<T>(T[]? array, T value0, T value1, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1, comparer);

        internal static int LastIndexOfAny<T>(T[]? array, T value0, T value1, T value2, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOfAny<T>((ReadOnlySpan<T>)array, value0, value1, value2, comparer);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value, comparer);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T value0, T value1, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, comparer);

        internal static int LastIndexOfAnyExcept<T>(T[]? array, T value0, T value1, T value2, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.LastIndexOfAnyExcept<T>((ReadOnlySpan<T>)array, value0, value1, value2, comparer);

        internal static int SequenceCompareTo<T>(T[]? array, T[]? other, IComparer<T>? comparer) =>
            MemoryExtensions.SequenceCompareTo<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static bool StartsWith<T>(T[]? array, T[]? other, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.StartsWith<T>((ReadOnlySpan<T>)array, (ReadOnlySpan<T>)other, comparer);

        internal static bool StartsWith<T>(T[]? array, T value, IEqualityComparer<T>? comparer) =>
            MemoryExtensions.StartsWith<T>((ReadOnlySpan<T>)array, value, comparer);
#endif

        /// <summary>
        /// Takes the place of a method .NET 11 added, as do those below it, giving its answer since there <see cref="Enumerable"/> calls the method itself for an array of exactly its element type and does as it does for any other, and an array which is <c>null</c> is given to it as an empty one
        /// </summary>
        internal static T? Max<T>(T[]? array) =>
            Enumerable.Max<T>(array ?? [], comparer: null);

        internal static T? Max<T>(T[]? array, IComparer<T>? comparer) =>
            Enumerable.Max<T>(array ?? [], comparer);

        internal static T? Min<T>(T[]? array) =>
            Enumerable.Min<T>(array ?? [], comparer: null);

        internal static T? Min<T>(T[]? array, IComparer<T>? comparer) =>
            Enumerable.Min<T>(array ?? [], comparer);

#if IS_NET_8_0_OR_GREATER
        /// <summary>
        /// The characters <see cref="char.IsWhiteSpace(char)"/> is <c>true</c> for, which the methods .NET 11 added search for
        /// </summary>
        static readonly SearchValues<char> whiteSpace = OwedInterrupts.Once(static () => SearchValues.Create("\t\n\v\f\r\u0020\u0085\u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000"));

        internal static bool ContainsAnyWhiteSpace(char[]? array) =>
            MemoryExtensions.ContainsAny<char>((ReadOnlySpan<char>)array, whiteSpace);

        internal static int IndexOfAnyExceptWhiteSpace(char[]? array) =>
            MemoryExtensions.IndexOfAnyExcept<char>((ReadOnlySpan<char>)array, whiteSpace);

        internal static int IndexOfAnyWhiteSpace(char[]? array) =>
            MemoryExtensions.IndexOfAny<char>((ReadOnlySpan<char>)array, whiteSpace);

        internal static int LastIndexOfAnyExceptWhiteSpace(char[]? array) =>
            MemoryExtensions.LastIndexOfAnyExcept<char>((ReadOnlySpan<char>)array, whiteSpace);

        internal static int LastIndexOfAnyWhiteSpace(char[]? array) =>
            MemoryExtensions.LastIndexOfAny<char>((ReadOnlySpan<char>)array, whiteSpace);
#else
        internal static bool ContainsAnyWhiteSpace(char[]? array) =>
            Array.Exists(array ?? [], char.IsWhiteSpace);

        internal static int IndexOfAnyExceptWhiteSpace(char[]? array) =>
            Array.FindIndex(array ?? [], static character => !char.IsWhiteSpace(character));

        internal static int IndexOfAnyWhiteSpace(char[]? array) =>
            Array.FindIndex(array ?? [], char.IsWhiteSpace);

        internal static int LastIndexOfAnyExceptWhiteSpace(char[]? array) =>
            Array.FindLastIndex(array ?? [], static character => !char.IsWhiteSpace(character));

        internal static int LastIndexOfAnyWhiteSpace(char[]? array) =>
            Array.FindLastIndex(array ?? [], char.IsWhiteSpace);
#endif
    }

    /// <summary>
    /// Replaces the calls in a lambda the graph evaluates whole rather than observing
    /// </summary>
    sealed class Replacer :
        StackGuardedExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            base.VisitMethodCall(OverArrays(node) ?? node);

        protected override Expression VisitUnary(UnaryExpression node) =>
            node.NodeType is ExpressionType.Quote ? node : base.VisitUnary(node);
    }

    /// <summary>
    /// The method put in place of each called, or <c>null</c> where the call is to be left as it is, weakly, so that types an app can unload are not kept by the methods given them
    /// </summary>
    static readonly ConditionalWeakTable<MethodInfo, MethodInfo?> closedBySpanMethod = [];

    /// <summary>
    /// Each conversion of a coalescence as it is with its calls replaced, weakly, so that what the conversion captured is let go of as the consumer lets go of the conversion
    /// </summary>
    static readonly ConditionalWeakTable<LambdaExpression, LambdaExpression> conversions = [];

    static readonly ConcurrentDictionary<MethodInfo, MethodInfo?> overArraysBySpanMethod = new();

    /// <summary>
    /// Yields the characters of a string as the array a call put in place takes, which is <c>null</c> for no string, as both make an empty span
    /// </summary>
    static char[]? Characters(string? text) =>
        text?.ToCharArray();

    static readonly MethodInfo charactersMethod = OwedInterrupts.Once(static () => typeof(SpanCallsOverArrays).GetMethod(nameof(Characters), BindingFlags.NonPublic | BindingFlags.Static)!);

    /// <summary>
    /// Yields what an argument makes its span of, as the array a call put in place takes, or <c>null</c> where it is neither the conversion of an array nor that of a string, which C# makes a call of <see cref="MemoryExtensions.AsSpan(string)"/>
    /// </summary>
    static Expression? ArrayOf(Expression argument, ref bool convertsArray)
    {
        if (argument is not MethodCallExpression { Object: null, Arguments: [var converted], Method: { DeclaringType: { } declaringType } method })
            return null;
        if (converted.Type == typeof(string))
            return declaringType == typeof(MemoryExtensions) && method.Name is nameof(MemoryExtensions.AsSpan) ? Expression.Call(charactersMethod, converted) : null;
        if (!converted.Type.IsArray || method.Name is not "op_Implicit" || !declaringType.IsGenericType || declaringType.GetGenericTypeDefinition() != typeof(ReadOnlySpan<>))
            return null;
        convertsArray = true;
        return converted;
    }

    /// <summary>
    /// Gives a method the type arguments of the one it takes the place of, yielding <c>null</c> where the app was compiled ahead of time without code for it over them, as it can be for a value type, so that the call is left as it is
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Where there is no code for the method over a value type the call it would take the place of is left as it is")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The generic methods are this type's own, kept by the reference which finds them, and none requires members of its type arguments")]
    static MethodInfo? Closed(MethodInfo overArrays, MethodInfo spanMethod)
    {
        if (!overArrays.IsGenericMethodDefinition)
            return overArrays;
        try
        {
            var closed = overArrays.MakeGenericMethod(spanMethod.GetGenericArguments());
#if IS_NET_8_0_OR_GREATER
            if (!RuntimeFeature.IsDynamicCodeSupported)
                MethodInvoker.Create(closed);
#endif
            return closed;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    static MethodInfo? FindClosed(MethodInfo spanMethod) =>
        overArraysBySpanMethod.GetOrAdd(spanMethod.IsGenericMethod ? spanMethod.GetGenericMethodDefinition() : spanMethod, FindOverArrays) is { } overArrays ? Closed(overArrays, spanMethod) : null;

    static bool Corresponds(Type ofSpans, Type ofArrays)
    {
        if (ofSpans.IsByRefLike)
            return ofArrays.IsArray && ofSpans.IsGenericType && ofSpans.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>) && Corresponds(ofSpans.GetGenericArguments()[0], ofArrays.GetElementType()!);
        if (ofSpans.IsGenericParameter)
            return ofArrays.IsGenericParameter && ofSpans.GenericParameterPosition == ofArrays.GenericParameterPosition;
        if (!ofSpans.ContainsGenericParameters)
            return ofSpans == ofArrays;
        return ofSpans.IsGenericType && ofArrays.IsGenericType && ofSpans.GetGenericTypeDefinition() == ofArrays.GetGenericTypeDefinition() && Correspond(ofSpans.GetGenericArguments(), ofArrays.GetGenericArguments());
    }

    static bool Correspond(Type[] ofSpans, Type[] ofArrays)
    {
        if (ofSpans.Length != ofArrays.Length)
            return false;
        for (var i = 0; i < ofSpans.Length; ++i)
            if (!Corresponds(ofSpans[i], ofArrays[i]))
                return false;
        return true;
    }

    static Type[] ConstraintsOf(MethodInfo method) =>
        [.. method.GetGenericArguments().SelectMany(genericArgument => genericArgument.GetGenericParameterConstraints())];

    static Type[] ParameterTypesOf(MethodInfo method) =>
        [.. method.GetParameters().Select(parameter => parameter.ParameterType)];

    /// <summary>
    /// Refers to the calls C# compiled as calls of <see cref="Enumerable"/> before it had conversions to spans, for the value types most often in arrays, so that an app compiled ahead of time has code for them, which it has only for what it can see is used
    /// </summary>
    static void KeepForAppsCompiledAheadOfTime()
    {
        KeepFor<bool>();
        KeepFor<byte>();
        KeepFor<char>();
        KeepFor<DateOnly>();
        KeepFor<DateTime>();
        KeepFor<DateTimeOffset>();
        KeepFor<decimal>();
        KeepFor<double>();
        KeepFor<float>();
        KeepFor<Guid>();
        KeepFor<int>();
        KeepFor<long>();
        KeepFor<sbyte>();
        KeepFor<short>();
        KeepFor<TimeOnly>();
        KeepFor<TimeSpan>();
        KeepFor<uint>();
        KeepFor<ulong>();
        KeepFor<ushort>();
    }

    static void KeepFor<T>()
        where T : IEquatable<T>
    {
        GC.KeepAlive((Func<T[]?, T, bool>)Calls.Contains);
#if IS_NET_10_0_OR_GREATER
        GC.KeepAlive((Func<T[]?, T, IEqualityComparer<T>?, bool>)Calls.Contains);
        GC.KeepAlive((Func<T[]?, T?>)Calls.Max);
        GC.KeepAlive((Func<T[]?, IComparer<T>?, T?>)Calls.Max);
        GC.KeepAlive((Func<T[]?, T?>)Calls.Min);
        GC.KeepAlive((Func<T[]?, IComparer<T>?, T?>)Calls.Min);
#endif
        GC.KeepAlive((Func<T[]?, T[]?, bool>)Calls.SequenceEqual);
        GC.KeepAlive((Func<T[]?, T[]?, IEqualityComparer<T>?, bool>)Calls.SequenceEqual);
    }

    static MethodInfo? FindOverArrays(MethodInfo spanMethod)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            KeepForAppsCompiledAheadOfTime();
        var parameterTypes = ParameterTypesOf(spanMethod);
        var constraints = ConstraintsOf(spanMethod);
        foreach (var call in typeof(Calls).GetMethods(BindingFlags.NonPublic | BindingFlags.Static))
            if (call.Name == spanMethod.Name && call.GetGenericArguments().Length == spanMethod.GetGenericArguments().Length && Correspond(parameterTypes, ParameterTypesOf(call)) && Correspond(constraints, ConstraintsOf(call)))
                return call;
        return null;
    }

    /// <summary>
    /// Yields the call to put in place of a call, or <c>null</c> where it is to be left as it is
    /// </summary>
    internal static MethodCallExpression? OverArrays(MethodCallExpression methodCallExpression) =>
        methodCallExpression.Method.DeclaringType == typeof(MemoryExtensions) ? OfMemoryExtensions(methodCallExpression) : null;

    /// <summary>
    /// Replaces the calls in a lambda which is evaluated whole rather than observed, such as the transform of a scalar query, yielding the same lambda where it has none
    /// </summary>
    internal static LambdaExpression In(LambdaExpression lambdaExpression) =>
        (LambdaExpression)new Replacer().Visit(lambdaExpression);

    /// <summary>
    /// Replaces the calls in the conversion of a coalescence, yielding the same lambda where it has none, and looking through each conversion once, so that every observation of the coalescence shares the conversion it is given and what is compiled of it
    /// </summary>
    internal static LambdaExpression InConversion(LambdaExpression conversion) =>
        conversions.GetValue(conversion, In);

    /// <summary>
    /// Yields the methods a consumer registered, and with each of <see cref="MemoryExtensions"/>, closed or a definition, the one put in its place, so that what is registered for a call holds for the one observed instead of it
    /// </summary>
    internal static IEnumerable<MethodInfo> WithThosePutInPlace(ICollection<MethodInfo> registered) =>
        registered.Count is 0 ? registered : registered.Concat(registered.Select(PutInPlaceOf).OfType<MethodInfo>());

    static MethodInfo? PutInPlaceOf(MethodInfo method) =>
        method.DeclaringType != typeof(MemoryExtensions) ? null : method.IsGenericMethodDefinition ? overArraysBySpanMethod.GetOrAdd(method, FindOverArrays) : closedBySpanMethod.GetValue(method, FindClosed);

    static MethodCallExpression? OfMemoryExtensions(MethodCallExpression methodCallExpression)
    {
        var arguments = new Expression[methodCallExpression.Arguments.Count];
        var convertsArray = false;
        for (var i = 0; i < arguments.Length; ++i)
        {
            var argument = methodCallExpression.Arguments[i];
            if (argument.Type.IsByRefLike)
            {
                if (ArrayOf(argument, ref convertsArray) is not { } array)
                    return null;
                argument = array;
            }
            arguments[i] = argument;
        }
        if (!convertsArray)
            return null;
        return closedBySpanMethod.GetValue(methodCallExpression.Method, FindClosed) is { } closed ? Expression.Call(closed, arguments) : null;
    }
}
