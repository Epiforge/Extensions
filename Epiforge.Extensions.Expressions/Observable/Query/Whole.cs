namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A value found from another query as a whole, again after each change of it, for which nothing is kept
/// </summary>
abstract class Whole<T, TResult>(Query<T> over) :
    Scalar<T, TResult>(over, Plan<T>.Deaf)
{
    protected sealed override void Reconsider(Node node)
    {
    }

    protected sealed override void ReconsiderAll()
    {
    }

    protected sealed override void Refill(in Few<Link<T>> elements)
    {
    }

    protected sealed override void Shift(in Change<T> change) =>
        Unsettle();

    protected sealed override void Splice(in Change<T> change) =>
        Unsettle();

    protected sealed override void UnhookNodes()
    {
    }
}

/// <summary>
/// A value which a function finds
/// </summary>
sealed class Whole<T, TResult, TState>(Query<T> over, TState state, Func<Query<T>, TState, TResult> find) :
    Whole<T, TResult>(over)
{
    protected override Exception? Evaluate(out TResult value)
    {
        value = find(Over, state);
        return null;
    }
}
