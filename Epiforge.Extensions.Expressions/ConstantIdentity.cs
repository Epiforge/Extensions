namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Tells the constants of expressions apart: two are the same only where nothing evaluating one could tell it from the other, however their own equality compares them, but for which instance of equal text or of an equal boxed value it is
/// </summary>
static class ConstantIdentity
{
    sealed class Instance(object value)
    {
        readonly object value = value;

        public override bool Equals(object? obj) =>
            obj is Instance other && ReferenceEquals(other.value, value);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(value);
    }

    sealed class Structure(object value)
    {
        readonly object value = value;

        public override bool Equals(object? obj) =>
            obj is Structure other && (ReferenceEquals(other.value, value) || Observable.MadeInstance.IsCopy(other.value, value));

        public override int GetHashCode() =>
            Observable.MadeInstance.StructureHashCode(value);
    }

    static readonly ConditionalWeakTable<Type, StrongBox<bool>> seenWhole = [];

    /// <summary>
    /// Gets an object which equals that of another constant only where the constants are the same
    /// </summary>
    internal static object? Of(ConstantExpression constant) =>
        constant.Value switch
        {
            null => null,
            double number => (typeof(double), BitConverter.DoubleToInt64Bits(number)),
            float number => (typeof(float), BitConverter.SingleToInt32Bits(number)),
            decimal number when decimal.GetBits(number) is var bits => (typeof(decimal), bits[0], bits[1], bits[2], bits[3]),
            Type type when !IsOfTheRuntime(type) => new Instance(type),
            string or Type or TimeSpan or Guid => constant.Value,
            ValueType value when value.GetType() is { } type && (type.IsPrimitive || type.IsEnum) => value,
            ValueType value when IsComparedByFields(constant.Type, value.GetType()) => new Structure(value),
            var value => new Instance(value)
        };

    /// <summary>
    /// Gets whether a constant equal to this one can be made without the object this one holds, so that keeping it as a key keeps nothing of the app's but text
    /// </summary>
    internal static bool IsIndependentOfInstances(object value) =>
        value is Type type ? IsOfTheRuntime(type) : value is string or TimeSpan or Guid or decimal or DateTime or DateTimeOffset || value.GetType() is { } valueType && (valueType.IsPrimitive || valueType.IsEnum);

    /// <summary>
    /// Gets whether a type is one of the runtime's, each of which has one object, rather than one of an app's own making, which its equality takes for the type it is made over
    /// </summary>
    static bool IsOfTheRuntime(Type type) =>
        type.GetType() == typeof(Type).GetType();

    /// <summary>
    /// Gets whether nothing could tell what a constant yields from what one equal to it does, and keeping it keeps nothing the app could have let go of: a number or the like not yielded in a box, a type, or text the runtime keeps one instance of for good
    /// </summary>
    internal static bool IsToldByNothing(ConstantExpression constant) =>
        constant.Value switch
        {
            null => true,
            string text => ReferenceEquals(string.IsInterned(text), text),
            Type type => IsOfTheRuntime(type),
            var value => constant.Type.IsValueType && IsIndependentOfInstances(value)
        };

    /// <summary>
    /// Gets whether nothing can change the box of a structure or tell it from a copy, and everything it holds can be seen
    /// </summary>
    static bool IsComparedByFields(Type constantType, Type type) =>
        (constantType.IsValueType || type.IsDefined(typeof(IsReadOnlyAttribute), false)) && seenWhole.GetValue(type, static type => new(IsSeenWhole(type))).Value;

    /// <summary>
    /// Gets whether the fields reflection shows of a structure and of those within it are all they hold, which they are not of an inline array or a fixed buffer, of which it shows the first element
    /// </summary>
    static bool IsSeenWhole(Type type) =>
        type.IsPrimitive || type.IsEnum || !Observable.StructureFields.MayBeUnseen(type) && !type.CustomAttributes.Any(static attribute => attribute.AttributeType.FullName == "System.Runtime.CompilerServices.InlineArrayAttribute") && Observable.StructureFields.Of(type).All(static field => !field.IsDefined(typeof(FixedBufferAttribute), false) && (!field.FieldType.IsValueType || IsSeenWhole(field.FieldType)));
}
