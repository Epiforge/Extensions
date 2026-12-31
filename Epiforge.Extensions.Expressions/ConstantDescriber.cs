namespace Epiforge.Extensions.Expressions;

/// <summary>
/// Lists what an expression tree is made of, its constants by what evaluating them could tell
/// </summary>
sealed class ConstantDescriber :
    Describer
{
    static readonly ConditionalWeakTable<Type, object> fieldsOf = [];

    internal static object?[] Describe(Expression expression)
    {
        var describer = new ConstantDescriber();
        describer.Visit(expression);
        return [.. describer.Parts];
    }

    void Add(Type declared, object? value)
    {
        if (value is not null && value.GetType() != declared)
            Parts.Add(value.GetType());
        switch (value)
        {
            case double number:
                Parts.Add(BitConverter.DoubleToInt64Bits(number));
                break;
            case float number:
                Parts.Add(BitConverter.SingleToInt32Bits(number));
                break;
            case null or string or Guid or TimeSpan:
            case Type type when type.GetType() == typeof(Type).GetType():
                Parts.Add(value);
                break;
            case decimal number:
                Parts.Add(new Bits(decimal.GetBits(number)));
                break;
            case DateTime time:
                Parts.Add((time.Ticks, time.Kind, time.Kind is DateTimeKind.Local ? time.ToUniversalTime().Ticks : 0));
                break;
            case DateTimeOffset time:
                Parts.Add((time.Ticks, time.Offset));
                break;
            case ValueType when value.GetType() is { IsPrimitive: true } or { IsEnum: true }:
                Parts.Add(value);
                break;
            case ValueType when (declared.IsValueType || value.GetType().IsDefined(typeof(IsReadOnlyAttribute), false)) && FieldsOf(value.GetType()) is { } fields:
                foreach (var field in fields)
                    Add(field.FieldType, field.GetValue(value));
                break;
            default:
                Parts.Add(new Instance(value));
                break;
        }
    }

    /// <summary>
    /// Yields the fields of a structure, or null if there may be more in it than can be seen
    /// </summary>
    static FieldInfo[]? FieldsOf(Type type) =>
        fieldsOf.GetValue(type, Read) as FieldInfo[];

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Where fields may be missing none is looked at")]
    static object Read(Type type)
    {
        var areAllSeen = (RuntimeFeature.IsDynamicCodeSupported || typeof(ConstantDescriber).HasMetadataToken()) && !type.CustomAttributes.Any(one => one.AttributeType.FullName == "System.Runtime.CompilerServices.InlineArrayAttribute");
        var fields = type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return areAllSeen && !Array.Exists(fields, field => field.IsDefined(typeof(FixedBufferAttribute), false)) ? fields : type;
    }

    protected override Expression VisitConstant(ConstantExpression node)
    {
        Add(node.Type, node.Value);
        return node;
    }

    readonly record struct Bits(int Low, int Middle, int High, int Flags)
    {
        internal Bits(int[] bits) :
            this(bits[0], bits[1], bits[2], bits[3])
        {
        }
    }

    sealed class Instance(object value)
    {
        readonly object value = value;

        public override bool Equals(object? obj) =>
            obj is Instance other && ReferenceEquals(value, other.value);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(value);
    }
}
