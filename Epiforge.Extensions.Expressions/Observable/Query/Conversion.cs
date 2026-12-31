namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Reads an element as another type, which nothing it announces can change
/// </summary>
static class Conversion<T, TResult>
{
    internal static readonly Reading<T, TResult> Cast = new(Plan<T>.Deaf, static (element, _, _) => element is TResult result ? result : (TResult)(object)element!);
    internal static readonly Reading<T, bool> Is = new(Plan<T>.Deaf, static (element, _, _) => element is TResult);
}
