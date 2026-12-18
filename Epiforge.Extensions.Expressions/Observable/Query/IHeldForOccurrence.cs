namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query holds for an occurrence of an element in place of an observation of its own, letting go of which changes what the query keeps of the observations it holds
/// </summary>
/// <remarks>
/// Everything a query keeps of the observations it holds is changed only with the query's lock held, while an observation is disposed of with the lock released, once the change letting go of it has been announced. So letting go of this comes in two steps: what the query keeps is changed, and what is left to be disposed of is yielded. During a change both come once it has been announced, the lock being entered again for the first, so that an occurrence of an element leaving and another arriving in one change share what the query holds of it
/// </remarks>
interface IHeldForOccurrence :
    IDisposable
{
    /// <summary>
    /// Lets go of this, with the owning query's lock held and waiting for nothing, yielding the observation which nothing of the query holds any longer, if there is one, to be disposed of at any time after, whatever is thrown meanwhile, as an element's own hash may, being handed to the caller rather than thrown
    /// </summary>
    IDisposable? LetGo(out Exception? thrown);
}
