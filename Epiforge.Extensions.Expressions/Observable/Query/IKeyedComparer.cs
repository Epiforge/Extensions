namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Compares values paired with keys by their keys, passing over those whose keys are null
/// </summary>
interface IKeyedComparer<T> :
    IComparer<T>
{
    /// <summary>
    /// Yields whether the key a value is paired with is null
    /// </summary>
    bool IsWithoutKey(T value);
}
