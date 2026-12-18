namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// How far into the changes of a query it reads a query which keeps no elements of its own has gone
/// </summary>
struct OperandPosition
{
    /// <summary>
    /// How many elements the operand held as of what the reading query has announced
    /// </summary>
    internal int Count;
    /// <summary>
    /// The number of the last change of the operand the reading query has announced
    /// </summary>
    internal long Heard;
    /// <summary>
    /// The number of the last change of the operand anything read through the reading query may have shown
    /// </summary>
    internal long Shown;

    /// <summary>
    /// Gets whether the reading query has shown a change of the operand it has yet to announce
    /// </summary>
    internal bool HasShownMore =>
        Volatile.Read(ref Shown) > Volatile.Read(ref Heard);
}
