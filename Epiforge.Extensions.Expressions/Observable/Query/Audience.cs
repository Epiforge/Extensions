namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Those who are to hear of a change, as they were when it was made
/// </summary>
readonly record struct Audience<T>(Several<IReader<T>> Readers, Several<Hold<T>> Handles);
