namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableScalarTransformQuery<TResult, TTransform>(CollectionObserver collectionObserver, ObservableScalarQuery<TResult> sourceQuery, Expression<Func<TResult, TTransform>> transform) :
    ObservableScalarQuery<TTransform>(collectionObserver),
    IObservableQueryDependent
{
    static readonly ConcurrentDictionary<Expression<Func<TResult, TTransform>>, Func<TResult, TTransform>> compiledTransformCache = new(ExpressionEqualityComparer.Default);

    static Func<TResult, TTransform> CompileTransform(Expression<Func<TResult, TTransform>> transform)
    {
#if IS_NET_8_0_OR_GREATER
        if (!RuntimeFeature.IsDynamicCodeSupported && ClosureCompiler.TryCompile(transform) is { } closures)
            return value => (TTransform)closures.Invoke(value)!;
#endif
        return transform.Compile();
    }

    ObservableQuerySubscription? sourceQuerySubscription;
    Func<TResult, TTransform>? transformDelegate;

    internal readonly Expression<Func<TResult, TTransform>> Transform = transform;

    protected override bool Dispose(bool disposing)
    {
        if (disposing)
        {
            var removedFromCache = sourceQuery.QueryDisposed(this);
            if (removedFromCache)
            {
                sourceQuery.UnsubscribeDependent(sourceQuerySubscription!);
            }
            return removedFromCache;
        }
        return true;
    }

    void Evaluate()
    {
        var (sourceFault, sourceResult) = sourceQuery.Evaluation;
        if (sourceFault is not null)
            Evaluation = (sourceFault, default!);
        else
        {
            try
            {
                Evaluation = (null, transformDelegate!(sourceResult));
            }
            catch (Exception ex)
            {
                Evaluation = (ex, default!);
            }
        }
    }

    protected override void OnInitialization()
    {
        transformDelegate = ExpressionKeyStability.IsStable(Transform) ? compiledTransformCache.GetOrAdd(Transform, CompileTransform) : CompileTransform(Transform);
        using var changeHold = HoldChangesOf(sourceQuery);
        sourceQuerySubscription = sourceQuery.SubscribeDependent(this);
        Evaluate();
    }

    void IObservableQueryDependent.OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        if (e.PropertyName == nameof(Evaluation))
            Evaluate();
    }

    void IObservableQueryDependent.OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e)
    {
        using var changeHold = HoldOwnChanges();
        if (e.PropertyName == nameof(Evaluation))
            OnPropertyChanging(e);
    }
}
