namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// An observation which gathers the records of the objects which refused a handler of what it is attached to, so that a query holding it tries again what it is attached to as another occurrence of its element arrives (13.3(d))
/// </summary>
interface IGathersRefused
{
    /// <summary>
    /// Gathers the records of the objects which refused a handler of what this observation is attached to, or of any node it reads
    /// </summary>
    void GatherRefused(RefusedRecords gathered);
}
