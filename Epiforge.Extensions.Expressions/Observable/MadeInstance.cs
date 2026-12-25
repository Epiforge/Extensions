namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Tells the values the library disposes of apart as instances, a structure having no identity but what it holds, since each time one is boxed another box is made of it
/// </summary>
static class MadeInstance
{
    static readonly ConditionalWeakTable<Type, StrongBox<(Func<object, object, bool> HoldSame, Func<object, int> HashCode)>> structures = [];
    static readonly MethodInfo doubleBitsMethod = typeof(BitConverter).GetMethod(nameof(BitConverter.DoubleToInt64Bits), [typeof(double)])!;
    static readonly MethodInfo floatBitsMethod = typeof(BitConverter).GetMethod(nameof(BitConverter.SingleToInt32Bits), [typeof(float)])!;

    /// <summary>
    /// Determines whether two values are the very same instance, or copies of one structure which could be disposed of: structures of one type each field of which holds the very reference, or the same value, the other's does, whatever their own equality says, unless the runtime may leave fields of theirs unseen, where that equality has to find them equal too
    /// </summary>
    internal static bool IsSame(object? x, object? y) =>
        ReferenceEquals(x, y) || x is not null && y is not null && IsStructure(x) && x.GetType() == y.GetType() && Of(x.GetType()).HoldSame(x, y);

    /// <summary>
    /// Determines whether two structures are of one type and each field of one holds the very reference, or the same value, the other's does, whatever their own equality says
    /// </summary>
    internal static bool IsCopy(object x, object y) =>
        x.GetType() == y.GetType() && Of(x.GetType()).HoldSame(x, y);

    /// <summary>
    /// Determines whether what an expression calls could hand back a structure which could be disposed of and which it was given: whether what it yields and any of its operands could each be one
    /// </summary>
    internal static bool CouldHandBack(Expression expression) =>
        CouldBeStructure(expression.Type) && expression switch
        {
            BinaryExpression binary => CouldBeStructure(binary.Left.Type) || CouldBeStructure(binary.Right.Type),
            IndexExpression index => index.Object is { } target && CouldBeStructure(target.Type) || index.Arguments.Any(argument => CouldBeStructure(argument.Type)),
            MemberExpression { Member: PropertyInfo, Expression: { } target } => CouldBeStructure(target.Type),
            MethodCallExpression call => call.Object is { } target && CouldBeStructure(target.Type) || call.Arguments.Any(argument => CouldBeStructure(argument.Type)),
            UnaryExpression unary => CouldBeStructure(unary.Operand.Type),
            _ => false
        };

    /// <summary>
    /// Determines whether a value of a type could be a structure which could be disposed of
    /// </summary>
    internal static bool CouldBeStructure(Type type) =>
        (Nullable.GetUnderlyingType(type) ?? type) is { IsValueType: true } structure ? ExpressionObserverOptions.IsDisposable(structure) : type == typeof(object) || type == typeof(ValueType) || type.IsInterface;

    /// <summary>
    /// Yields what a call made, or the operand it was given where what it made is that very structure boxed anew, so that a structure handed back is held as the one instance it is, as an object handed back is, while one the call made apart is held as another though nothing tells the two apart
    /// </summary>
    internal static object? HandedBack(object? made, object? operand) =>
        IsSame(made, operand) ? operand : made;

    /// <summary>
    /// Yields what a call made, or the one of the operands it was given which what it made is, as <see cref="HandedBack(object, object)"/> does
    /// </summary>
    internal static object? HandedBack(object? made, object? target, object?[] operands)
    {
        if (made is null || !IsStructure(made))
            return made;
        if (IsSame(made, target))
            return target;
        for (var i = 0; i < operands.Length; ++i)
            if (IsSame(made, operands[i]))
                return operands[i];
        return made;
    }

    /// <summary>
    /// Determines whether a value is a structure which could be disposed of
    /// </summary>
    internal static bool IsStructure(object value) =>
        value is ValueType and (IDisposable or IAsyncDisposable);

    /// <summary>
    /// Yields a hash code alike for values <see cref="IsSame"/> holds the same
    /// </summary>
    internal static int HashCodeOf(object value) =>
        IsStructure(value) ? Of(value.GetType()).HashCode(value) : RuntimeHelpers.GetHashCode(value);

    /// <summary>
    /// Gets a hash code agreeing with <see cref="IsCopy"/>
    /// </summary>
    internal static int StructureHashCode(object value) =>
        Of(value.GetType()).HashCode(value);

    static (Func<object, object, bool> HoldSame, Func<object, int> HashCode) Of(Type type) =>
        structures.GetValue(type, static type => new(Make(type))).Value;

    static (Func<object, object, bool> HoldSame, Func<object, int> HashCode) Make(Type type)
    {
        var x = Expression.Parameter(typeof(object));
        var y = Expression.Parameter(typeof(object));
        return (Expression.Lambda<Func<object, object, bool>>(HoldSame(Expression.Convert(x, type), Expression.Convert(y, type)), x, y).Compile(), Expression.Lambda<Func<object, int>>(HashCodeOf(Expression.Convert(x, type)), x).Compile());
    }

    /// <summary>
    /// Yields the method by which a primitive type compares a value of it with another, each named where trimming sees it and so keeps it
    /// </summary>
    static MethodInfo EqualsOf(Type primitive) =>
        Type.GetTypeCode(primitive) switch
        {
            TypeCode.Boolean => typeof(bool).GetMethod(nameof(Equals), [typeof(bool)])!,
            TypeCode.Byte => typeof(byte).GetMethod(nameof(Equals), [typeof(byte)])!,
            TypeCode.Char => typeof(char).GetMethod(nameof(Equals), [typeof(char)])!,
            TypeCode.Int16 => typeof(short).GetMethod(nameof(Equals), [typeof(short)])!,
            TypeCode.Int32 => typeof(int).GetMethod(nameof(Equals), [typeof(int)])!,
            TypeCode.Int64 => typeof(long).GetMethod(nameof(Equals), [typeof(long)])!,
            TypeCode.SByte => typeof(sbyte).GetMethod(nameof(Equals), [typeof(sbyte)])!,
            TypeCode.UInt16 => typeof(ushort).GetMethod(nameof(Equals), [typeof(ushort)])!,
            TypeCode.UInt32 => typeof(uint).GetMethod(nameof(Equals), [typeof(uint)])!,
            TypeCode.UInt64 => typeof(ulong).GetMethod(nameof(Equals), [typeof(ulong)])!,
            _ when primitive == typeof(nint) => typeof(nint).GetMethod(nameof(Equals), [typeof(nint)])!,
            _ => typeof(nuint).GetMethod(nameof(Equals), [typeof(nuint)])!
        };

    static Expression HoldSame(Expression x, Expression y)
    {
        var type = x.Type;
        if (!type.IsValueType)
            return Expression.ReferenceEqual(x, y);
        if (type.IsEnum)
            return HoldSame(Expression.Convert(x, type.GetEnumUnderlyingType()), Expression.Convert(y, type.GetEnumUnderlyingType()));
        if (type == typeof(double))
            return Expression.Equal(Expression.Call(doubleBitsMethod, x), Expression.Call(doubleBitsMethod, y));
        if (type == typeof(float))
            return Expression.Equal(Expression.Call(floatBitsMethod, x), Expression.Call(floatBitsMethod, y));
        if (type.IsPrimitive)
            return Expression.Call(x, EqualsOf(type), y);
        if (Nullable.GetUnderlyingType(type) is not null)
            return Expression.AndAlso(Expression.Equal(HasValueOf(x), HasValueOf(y)), HoldSame(ValueOf(x), ValueOf(y)));
        Expression same = Expression.Constant(true);
        foreach (var field in FieldsOf(type))
            same = Expression.AndAlso(same, IsPointer(field.FieldType) ? Expression.Call(typeof(object).GetMethod(nameof(Equals), [typeof(object), typeof(object)])!, PointerIn(x, field), PointerIn(y, field)) : HoldSame(Expression.Field(x, field), Expression.Field(y, field)));
        return StructureFields.MayBeUnseen(type) ? Expression.AndAlso(same, Expression.Call(typeof(MadeInstance).GetMethod(nameof(AreEqual), BindingFlags.NonPublic | BindingFlags.Static)!, Expression.Convert(x, typeof(object)), Expression.Convert(y, typeof(object)))) : same;
    }

    /// <summary>
    /// Determines whether two structures some of whose fields may be unseen are equal by their own equality, taking them for two where it throws
    /// </summary>
    static bool AreEqual(object x, object y)
    {
        try
        {
            return x.Equals(y);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            return false;
        }
    }

    static Expression HashCodeOf(Expression value)
    {
        var type = value.Type;
        if (!type.IsValueType)
            return Expression.Call(typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.GetHashCode), [typeof(object)])!, Expression.Convert(value, typeof(object)));
        if (type.IsEnum)
            return HashCodeOf(Expression.Convert(value, type.GetEnumUnderlyingType()));
        if (type.IsPrimitive)
            return Expression.Call(value, typeof(object).GetMethod(nameof(GetHashCode), Type.EmptyTypes)!);
        if (Nullable.GetUnderlyingType(type) is not null)
            return HashCodeOf(ValueOf(value));
        Expression hashCode = Expression.Constant(17);
        foreach (var field in FieldsOf(type))
            hashCode = Expression.Add(Expression.Multiply(hashCode, Expression.Constant(31)), IsPointer(field.FieldType) ? Expression.Call(PointerIn(value, field), typeof(object).GetMethod(nameof(GetHashCode), Type.EmptyTypes)!) : HashCodeOf(Expression.Field(value, field)));
        return hashCode;
    }

    /// <summary>
    /// Reads whether a nullable value has one
    /// </summary>
    internal static MemberExpression HasValueOf(Expression nullable) =>
        Expression.Property(nullable, (PropertyInfo)nullable.Type.GetMemberWithSameMetadataDefinitionAs(typeof(Nullable<>).GetProperty(nameof(Nullable<int>.HasValue))!));

    /// <summary>
    /// Reads the value of a nullable one, or the default of its type where it has none
    /// </summary>
    internal static MethodCallExpression ValueOf(Expression nullable) =>
        Expression.Call(nullable, (MethodInfo)nullable.Type.GetMemberWithSameMetadataDefinitionAs(typeof(Nullable<>).GetMethod(nameof(Nullable<int>.GetValueOrDefault), Type.EmptyTypes)!));

    static IEnumerable<FieldInfo> FieldsOf(Type type) =>
        StructureFields.Of(type).Where(field => !field.FieldType.IsByRef && !field.FieldType.IsByRefLike);

    /// <summary>
    /// Determines whether a type is that of a pointer, which an expression can neither compare nor hash, to a function or to anything else
    /// </summary>
    static bool IsPointer(Type type) =>
#if IS_NET_8_0_OR_GREATER
        type.IsPointer || type.IsFunctionPointer;
#else
        type.IsPointer;
#endif

    /// <summary>
    /// Reads a pointer a structure holds as an object which is equal to another made of the same pointer
    /// </summary>
    static MethodCallExpression PointerIn(Expression instance, FieldInfo field) =>
        Expression.Call(Expression.Constant(field), typeof(FieldInfo).GetMethod(nameof(FieldInfo.GetValue), [typeof(object)])!, Expression.Convert(instance, typeof(object)));
}

/// <summary>
/// Values told apart as <see cref="MadeInstance.IsSame"/> tells them, each kept as the instance which was added, which nothing but a lock held by its user guards
/// </summary>
sealed class MadeInstances
{
    readonly HashSet<object> instances = new(ReferenceEqualityComparer.Instance);
    /// <summary>
    /// The structures among the instances, by the hash code each had as it was added
    /// </summary>
    readonly Dictionary<int, List<object>> structures = [];

    /// <summary>
    /// Adds an instance, yielding whether that very one was not there
    /// </summary>
    internal bool Add(object value, int hashCode)
    {
        if (!instances.Add(value))
            return false;
        if (MadeInstance.IsStructure(value))
        {
            if (!structures.TryGetValue(hashCode, out var alike))
                structures.Add(hashCode, alike = []);
            alike.Add(value);
        }
        return true;
    }

    /// <summary>
    /// Yields the instance kept which is the same as the value specified, or nothing where none is
    /// </summary>
    internal object? Find(object value, int hashCode)
    {
        if (instances.Contains(value))
            return value;
        if (structures.TryGetValue(hashCode, out var alike))
            for (var i = 0; i < alike.Count; ++i)
                if (MadeInstance.IsSame(alike[i], value))
                    return alike[i];
        return null;
    }

    /// <summary>
    /// Yields the instances kept among which is any that is the same as the value specified, for telling them apart outside the lock held by the user of this
    /// </summary>
    internal object[] Alike(object value, int hashCode) =>
        instances.Contains(value) ? [value] : structures.TryGetValue(hashCode, out var alike) ? [.. alike] : [];

    /// <summary>
    /// Removes the very instance specified, wherever it was filed, since a structure can be changed through a reference to its box, yielding whether it was there
    /// </summary>
    internal bool Remove(object value, int hashCode)
    {
        if (!instances.Remove(value))
            return false;
        if (MadeInstance.IsStructure(value) && !RemoveStructure(value, hashCode))
            foreach (var filed in structures.Keys.ToArray())
                if (RemoveStructure(value, filed))
                    break;
        return true;
    }

    bool RemoveStructure(object value, int hashCode)
    {
        if (!structures.TryGetValue(hashCode, out var alike))
            return false;
        for (var i = 0; i < alike.Count; ++i)
            if (ReferenceEquals(alike[i], value))
            {
                alike.RemoveAt(i);
                if (alike.Count == 0)
                    structures.Remove(hashCode);
                return true;
            }
        return false;
    }
}
