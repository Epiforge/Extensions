namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A copy of a query which hears of changes later than others do, whatever its elements are
/// </summary>
interface ICopy
{
    /// <summary>
    /// When the lambda which made this no longer needed it, by the order in which that happened to copies, or 0
    /// </summary>
    int Left { get; set; }

    /// <summary>
    /// Which copy of its observer this is, by the order they were made in
    /// </summary>
    int Number { get; }

    /// <summary>
    /// Has something kept until this shows what the query it copies holds now, unless nobody uses this any more
    /// </summary>
    bool Keep(Kept kept);

    /// <summary>
    /// Has this hear no more of the query it copies, on the thread which changes that, though somebody may use this still
    /// </summary>
    void Part();
}
