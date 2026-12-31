namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A query which makes one value of the elements of another query, and tells of it once a change is over
/// </summary>
abstract class Scalar<T, TResult>(Query<T> over, Plan<T> plan) :
    Derived<T, TResult>(over, plan)
{
    static readonly bool isSaidByEquality = OfNet.Is(typeof(TResult));

    bool hasResult;
    TResult result = default!;

    /// <summary>
    /// Whether the value found last is known to be from the same element as the one before, which never yields another
    /// </summary>
    protected virtual bool IsFromTheSame =>
        false;

    internal sealed override int Count =>
        1;

    protected sealed override bool IsValue =>
        true;

    internal sealed override TResult this[int index] =>
        result;

    /// <summary>
    /// Finds the value, or yields or throws why there is none
    /// </summary>
    protected abstract Exception? Evaluate(out TResult value);

    internal sealed override Link<TResult> LinkAt(int index) =>
        new Subject<TResult>(result);

    internal sealed override void CopyTo(Span<Link<TResult>> links) =>
        links[0] = LinkAt(0);

    protected sealed override void TellOutcome()
    {
        var fault = FaultNow;
        var newResult = default(TResult)!;
        try
        {
            fault ??= Evaluate(out newResult);
            if (AlikeFaults.Are(Fault, fault) && (IsFromTheSame || !hasResult || Alike.Stays(result, newResult)))
            {
                if (!hasResult)
                    (hasResult, result) = (true, newResult);
                else if (!isSaidByEquality && !Alike.AreTheVerySame(result, newResult))
                    Observer.Twins.Forget(this);
                return;
            }
        }
        catch (Exception ex)
        {
            fault = ex;
            newResult = default!;
        }
        TellChanging();
        (hasResult, result) = (true, newResult);
        Take(fault);
        Tell(Change<TResult>.Reset(default), false);
    }
}
