namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A key which is a value, compared without boxing it
/// </summary>
readonly struct ValueKey<T>(T value) :
    IComparable<ValueKey<T>>
    where T : struct, IComparable<T>
{
    readonly T value = value;

    public int CompareTo(ValueKey<T> other) =>
        value.CompareTo(other.value);
}

/// <summary>
/// A key of any type
/// </summary>
readonly struct AnyKey(IComparable? value) :
    IComparable<AnyKey>
{
    readonly IComparable? value = value;

    public int CompareTo(AnyKey other) =>
        value is null ? other.value is null ? 0 : -1 : other.value is null ? 1 : value.CompareTo(other.value);
}

/// <summary>
/// Several keys, each of which decides where those before it are equal
/// </summary>
readonly struct SeveralKeys(IComparable?[] values, bool[] areDescending) :
    IComparable<SeveralKeys>
{
    readonly bool[] areDescending = areDescending;
    readonly IComparable?[] values = values;

    public int CompareTo(SeveralKeys other)
    {
        for (var i = 0; i < values.Length; ++i)
        {
            var byKey = new AnyKey(values[i]).CompareTo(new(other.values[i]));
            if (byKey != 0)
                return areDescending[i] == byKey > 0 ? -1 : 1;
        }
        return 0;
    }
}
