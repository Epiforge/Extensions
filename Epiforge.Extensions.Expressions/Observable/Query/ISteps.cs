namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Something which may tell of one change in several steps, between which it holds what it never should have
/// </summary>
interface ISteps
{
    /// <summary>
    /// Occurs when only the order of what is in this changed, where no event it has for everybody says so
    /// </summary>
    event EventHandler? Reordered;

    bool AreBeingTaken { get; }

    CollectionObserver Observer { get; }

    void WhenTaken(Action act);
}
