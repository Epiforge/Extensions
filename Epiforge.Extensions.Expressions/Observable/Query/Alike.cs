namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Tells whether nothing can tell one value from another, and whether a value which is shown stays although there is another
/// </summary>
static class Alike
{
    static readonly ConcurrentDictionary<Type, Func<object, object, bool>> boxed = [];
    static readonly ConcurrentDictionary<Type, Func<object, object, bool>> known = [];
    static readonly ConcurrentDictionary<Type, Func<object, object, bool>> pairs = [];

    /// <summary>
    /// Whether two are the same object, the same text, or values without references which are alike down to their bits
    /// </summary>
    internal static bool Are(object? x, object? y) =>
        ReferenceEquals(x, y)
        || x is string text && string.Equals(text, y as string, StringComparison.Ordinal)
        || x is ValueType && y is ValueType && x.GetType() == y.GetType() && boxed.GetOrAdd(x.GetType(), static type => For<Func<object, object, bool>>(nameof(AreBoxed), type) ?? (static (_, _) => false))(x, y);

    /// <summary>
    /// The same as <see cref="Are" />, without making objects of values
    /// </summary>
    internal static bool AreTheVerySame<T>(T one, T other) =>
        typeof(T).IsValueType ? AreToTheBit(one, other) : Are(one, other);

    /// <summary>
    /// Whether two values of .NET's which never change say the same, whatever is in those bytes of them which belong to nothing
    /// </summary>
    internal static bool SayTheSame(object? x, object? y)
    {
        if (x is DateTimeOffset time && y is DateTimeOffset other)
            return time.EqualsExact(other);
        if (x is ITuple tuple && y is ITuple another)
        {
            for (var i = 0; i < tuple.Length; ++i)
                if (!SayTheSame(tuple[i], another[i]))
                    return false;
            return true;
        }
        return x?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>) && y is not null
            ? pairs.GetOrAdd(type, static type => For<Func<object, object, bool>>(nameof(AsPairs), type.GetGenericArguments()) ?? Equals)(x, y)
            : Are(x, y);
    }

    static bool AsPairs<TKey, TValue>(object x, object y) =>
        (KeyValuePair<TKey, TValue>)x is var one && (KeyValuePair<TKey, TValue>)y is var other && SayTheSame(one.Key, other.Key) && SayTheSame(one.Value, other.Value);

    /// <summary>
    /// Whether a value which is shown stays although there is one from somewhere else, so that the one shown may be disposed of
    /// </summary>
    /// <remarks>
    /// That goes by the type alone. If it can hold nothing which could be disposed of, its own equality decides. Any other stays only for the same object. A structure or an anonymous object is nothing but its fields, so it stays if it is equal and this is true for each of them which can hold something. One which is to be disposed of itself never stays, and neither does an inline array of such, since only the first of what it holds can be seen. Where the type says only that it is an object, that of the value counts.
    /// </remarks>
    internal static bool Stays<T>(T shown, T value) =>
        Kind<T>.HoldsNothing ? EqualityComparer<T>.Default.Equals(shown, value) : !typeof(T).IsValueType && ReferenceEquals(shown, value) || Fields<T>.Stay?.Invoke(shown, value) is true;

    internal static bool Stay(object? x, object? y) =>
        ReferenceEquals(x, y)
        || x is not null && y is not null && x.GetType() is var type && type == y.GetType() && type != typeof(object)
        && known.GetOrAdd(type, static type => For<Func<Func<object, object, bool>>>(nameof(Unboxed), type)?.Invoke() ?? (HoldsNothing(type) ? Equals : static (_, _) => false))(x, y);

    static Func<object, object, bool> Unboxed<T>() =>
        static (x, y) => Stays((T)x, (T)y);

    /// <summary>
    /// Asks each field whether it stays, or null if a type isn't just its fields or they can't be known
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Called only where dynamic code is supported")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The equality of a comparer is always there")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The method asks nothing of its type")]
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Fields are read only with dynamic code, and one which was trimmed is used by nothing")]
    [UnconditionalSuppressMessage("Trimming", "IL2090", Justification = "Every type has the equality of objects, and one of its own is kept with it")]
    static Func<T, T, bool>? ByFields<T>()
    {
        var type = typeof(T);
        if (IsDisposable(type) || HoldsSeveralUnderOneField(type))
            return null;
        if (type.IsAssignableFrom(typeof(ValueType)) || type.IsInterface || Nullable.GetUnderlyingType(type) is not null)
            return static (x, y) => Stay(x, y);
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>) && For<Func<Func<T, T, bool>>>(nameof(Pairs), type.GetGenericArguments()) is { } pairs)
            return pairs();
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return type.IsValueType && typeof(ITuple).IsAssignableFrom(type) ? static (x, y) => x is ITuple one && y is ITuple other && Enumerable.Range(0, one.Length).All(i => Stay(one[i], other[i])) : null;
        if (IsAnonymous(type) || type.IsValueType && !type.IsByRefLike)
        {
            var (x, y) = (Expression.Parameter(type), Expression.Parameter(type));
            var hasItsOwn = typeof(IEquatable<T>).IsAssignableFrom(type) || type.GetMethod(nameof(Equals), [typeof(object)])!.DeclaringType != typeof(ValueType);
            Expression stays = hasItsOwn ? Expression.Call(Expression.Constant(EqualityComparer<T>.Default), nameof(Equals), null, x, y) : Expression.Constant(true);
            foreach (var field in FieldsOf(type))
                if (!hasItsOwn || !HoldsNothing(field.FieldType))
                    stays = Expression.AndAlso(stays, !typeof(object).IsAssignableFrom(field.FieldType) ? Expression.Constant(false) : Expression.Call(new Func<object?, object?, bool>(Stays).Method.GetGenericMethodDefinition().MakeGenericMethod(field.FieldType), Expression.Field(x, field), Expression.Field(y, field)));
            return Expression.Lambda<Func<T, T, bool>>(stays, x, y).Compile();
        }
        return null;
    }

    static bool HoldsSeveralUnderOneField(Type type) =>
#if NET8_0_OR_GREATER
        type.IsDefined(typeof(InlineArrayAttribute), false);
#else
        false;
#endif

    static Func<KeyValuePair<TKey, TValue>, KeyValuePair<TKey, TValue>, bool> Pairs<TKey, TValue>() =>
        static (x, y) => Stays(x.Key, y.Key) && Stays(x.Value, y.Value);

    /// <summary>
    /// Has pairs of these types compared by what they are made of, also where nothing can be made for a type which is known only later
    /// </summary>
    internal static void Know<TKey, TValue>() =>
        Fields<KeyValuePair<TKey, TValue>>.Stay ??= Pairs<TKey, TValue>();

    /// <summary>
    /// Whether a value which is shown stays although the same place yields one again
    /// </summary>
    /// <param name="shown">The value which is shown</param>
    /// <param name="value">The new one</param>
    /// <param name="mayEnd">Whether it is made for that place, or comes from a query, so that the one shown may be disposed of</param>
    internal static bool Stays<T>(T shown, T value, bool mayEnd) =>
        mayEnd ? Stays(shown, value) : EqualityComparer<T>.Default.Equals(shown, value);

    static bool AreBoxed<T>(object x, object y) =>
        AreToTheBit((T)x, (T)y);

    /// <summary>
    /// Whether two values which hold no objects can't be told apart by anything, or two texts are the same
    /// </summary>
    internal static bool AreToTheBit<T>(T one, T other) =>
        typeof(T) == typeof(string) ? string.Equals((string?)(object?)one, (string?)(object?)other, StringComparison.Ordinal) : HoldsNoReferences<T>() && BitsOf(ref one).SequenceEqual(BitsOf(ref other));

    static ReadOnlySpan<byte> BitsOf<T>(ref T value) =>
        MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<T, byte>(ref value), Unsafe.SizeOf<T>());

    /// <summary>
    /// Whether nothing which a query makes or is made of can be part of a value: a number, a text, or a structure which holds nothing else
    /// </summary>
    internal static bool CarriesNothing(Type type) =>
        type == typeof(string) || type == typeof(Exception) || type.IsPrimitive || type.IsEnum || type.IsValueType && HoldsOnly(type, CarriesNothing);

    /// <summary>
    /// One of the methods here for a type which is known only now, or null if there can't be one without dynamic code
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Where there can't be one, values count as unlike")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The methods ask nothing of their type")]
    static TDelegate? For<TDelegate>(string name, params Type[] types)
        where TDelegate : Delegate
    {
        try
        {
            return typeof(Alike).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(types).CreateDelegate<TDelegate>();
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "A field which was trimmed leaves a gap, and what has one is taken apart only with dynamic code")]
    static FieldInfo[] FieldsOf(Type type) =>
        type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    /// <summary>
    /// Whether a structure is nothing which could be disposed of, and holds only what a test is met by
    /// </summary>
    /// <remarks>
    /// Without dynamic code a field may be missing from what is known of its type. So there it is true only of a structure which holds no references.
    /// </remarks>
    internal static bool HoldsOnly(Type type, Predicate<Type> test) =>
        !type.IsByRefLike && !IsDisposable(type)
        && Array.TrueForAll(FieldsOf(type), field => test(field.FieldType))
        && (RuntimeFeature.IsDynamicCodeSupported || For<Func<bool>>(nameof(HoldsNoReferences), type)?.Invoke() is true);

    /// <summary>
    /// Whether no value of a type can hold what could be disposed of: a number, a text, or a structure or an anonymous type of nothing else
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Only whether it is there is asked, and what isn't counts as one which can")]
    static bool HoldsNothing(Type type) =>
        type == typeof(string) || type.IsPrimitive || type.IsEnum || type.IsValueType && HoldsOnly(type, HoldsNothing) || RuntimeFeature.IsDynamicCodeSupported && IsAnonymous(type) && Array.TrueForAll(FieldsOf(type), field => HoldsNothing(field.FieldType));

    static bool IsAnonymous(Type type) =>
        type.IsSealed && type.Name.Contains("AnonymousType", StringComparison.Ordinal) && type.IsDefined(typeof(CompilerGeneratedAttribute), false);

    static bool IsDisposable(Type type) =>
        typeof(IDisposable).IsAssignableFrom(type) || typeof(IAsyncDisposable).IsAssignableFrom(type);

    static bool HoldsNoReferences<T>() =>
        !RuntimeHelpers.IsReferenceOrContainsReferences<T>();

    static class Kind<T>
    {
        internal static readonly bool HoldsNothing = Alike.HoldsNothing(typeof(T));
    }

    static class Fields<T>
    {
        internal static Func<T, T, bool>? Stay = ByFields<T>();
    }
}
