namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a lambda yields for one value, which may itself be that of a query
/// </summary>
sealed class Observed<T, TResult>(Query<T> over, Reading<T, TResult> lambda) :
    Scalar<T, TResult>(over, lambda.Plan)
{
    /// <summary>
    /// Hears the value, unless that is but the default which stands beside a fault
    /// </summary>
    Node? node;

    TResult now = default!;

    protected override Exception? Evaluate(out TResult value)
    {
        value = now;
        return null;
    }

    /// <summary>
    /// Yields what was thrown as it is, since there is no doubt for which element
    /// </summary>
    protected override Exception FaultFor(Node node, Exception exception) =>
        exception;

    protected override void Reconsider(Node node)
    {
        TryEvaluateAlone(lambda.Evaluate, node, out now);
        Unsettle();
    }

    protected override void ReconsiderAll()
    {
        if (node is not null)
            Reconsider(node);
    }

    protected override void Refill(in Few<Link<T>> elements)
    {
        var leaving = node;
        node = null;
        now = default!;
        Unsettle();
        if (Over.Fault is null)
            Reconsider(node = new(this, elements[0]));
        leaving?.Leave(this);
    }

    protected override void Splice(in Change<T> change) =>
        throw new NotSupportedException();

    protected override void UnhookNodes() =>
        node?.Leave(this);
}
