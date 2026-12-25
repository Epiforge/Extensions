namespace Epiforge.Extensions.Expressions;

/// <summary>
/// The constants of an expression which hold instances, each in the place its first occurrence gives it, so that expressions alike but for them have equal diagrams
/// </summary>
sealed class CapturedConstants
{
    /// <summary>
    /// The most constants looked through for one met again, an expression with more being one of its own
    /// </summary>
    const int most = 64;

    readonly List<ConstantExpression> constants = [];

    /// <summary>
    /// Gets whether every constant which has no place would be the same in any expression alike
    /// </summary>
    internal bool AreAllPlaced =>
        !isAnyWithoutPlace;

    internal int Count =>
        constants.Count;

    bool isAnyWithoutPlace;

    /// <summary>
    /// Gets the constant in a place
    /// </summary>
    internal ConstantExpression this[int place] =>
        constants[place];

    /// <summary>
    /// Records where a constant's instance is, unless the constant holds none; one which has a place keeps it, though its text became text the runtime keeps meanwhile
    /// </summary>
    internal bool Record(ConstantExpression constant, List<object?> diagram)
    {
        var place = PlaceOf(constant);
        if (place < 0)
        {
            if (ConstantIdentity.IsToldByNothing(constant))
                return false;
            if (constants.Count == most)
            {
                isAnyWithoutPlace = true;
                return false;
            }
            place = constants.Count;
            constants.Add(constant);
        }
        diagram.Add(new Place(place));
        return true;
    }

    /// <summary>
    /// Gets the place of a constant, or a negative number if it has none
    /// </summary>
    internal int PlaceOf(ConstantExpression constant)
    {
        for (int i = 0, ii = constants.Count; i < ii; ++i)
            if (ReferenceEquals(constants[i].Value, constant.Value) && constants[i].Type == constant.Type)
                return i;
        return -1;
    }

    sealed record Place(int Index);
}
