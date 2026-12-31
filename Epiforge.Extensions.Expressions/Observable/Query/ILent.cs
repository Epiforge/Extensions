namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What the engine hands out and may be given back as if it were a list or a dictionary of the app's
/// </summary>
interface ILent
{
    /// <summary>
    /// Yields another handle of the same query, so that what is made over it doesn't end with this one, or null if there is nothing to hold any more
    /// </summary>
    IDisposable? Another();
}
