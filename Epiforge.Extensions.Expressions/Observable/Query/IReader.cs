namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A query over another query, as that one sees it
/// </summary>
interface IReader<T>
{
    void Hear(in Change<T> change);

    /// <summary>
    /// Hears that the other query's fault changed
    /// </summary>
    void HearFault();

    /// <summary>
    /// Hears how many changes more or fewer the other query is telling of in several steps
    /// </summary>
    void HearSteps(int by);
}
