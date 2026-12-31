namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a consumer holds of a query which yields one value
/// </summary>
class ScalarHandle<TResult> :
    Hold<TResult>,
    IObservableScalarQuery<TResult>
{
    protected ScalarHandle(Query<TResult> query) :
        base(query)
    {
    }

    static readonly PropertyChangedEventArgs evaluationChanged = new(nameof(Evaluation));
    static readonly PropertyChangingEventArgs evaluationChanging = new(nameof(Evaluation));

    public (Exception? Fault, TResult Result) Evaluation =>
        (Query.Fault, Query[0]);

    internal static ScalarHandle<TResult> For(Query<TResult> query) =>
        query.Hand(new ScalarHandle<TResult>(query));

    public IObservableScalarQuery<TTransform> ObserveTransform<TTransform>(Expression<Func<TResult, TTransform>> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        if (IsDisposed)
            throw new ObjectDisposedException(nameof(IObservableScalarQuery<TResult>));
        transform = Query.Observer.Plans.Optimized(transform);
        var transformed = new Observed<TResult, TTransform>(Query, Query.Observer.Plans.Read<TResult, TTransform>(transform.Parameters[0], transform.Body));
        transformed.Start();
        return ScalarHandle<TTransform>.For(transformed);
    }

    internal override void Tell(in Change<TResult> change, bool isCountChanged) =>
        Raise(evaluationChanged);

    internal override void TellChanging() =>
        Raise(evaluationChanging);
}
