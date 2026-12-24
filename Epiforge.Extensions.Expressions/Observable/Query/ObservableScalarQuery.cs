namespace Epiforge.Extensions.Expressions.Observable.Query;

abstract class ObservableScalarQuery<TResult>(CollectionObserver collectionObserver) :
    ObservableQuery(collectionObserver),
    IObservableScalarQuery<TResult>
{
    /// <summary>
    /// Compares evaluations by default equality, except that a result of a type which could be disposed of is the same only where it is the very instance, judged by no equality of its own, and one holding a value a held slot made again let go of is never the same as another, so that the query never goes on reporting an instance what it reports from has let go of, which may have been disposed of; a tuple a part of which could be disposed of is the same only where it is equal and its parts which could be are the very instances
    /// </summary>
    sealed class EvaluationComparer :
        IEqualityComparer<(Exception? Fault, TResult Result)>
    {
        internal static readonly EvaluationComparer Instance = new();
        static readonly bool tellsInstancesApart = OwedInterrupts.Once(static () => DirectRemake.KeepsApart<TResult>());

        public bool Equals((Exception? Fault, TResult Result) x, (Exception? Fault, TResult Result) y)
        {
            var noted = HousekeepingFaults.Noted;
            try
            {
                return AreEqual(x, y);
            }
            catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.ConsumerComparison, null, noted))
            {
                throw;
            }
        }

        static bool AreEqual((Exception? Fault, TResult Result) x, (Exception? Fault, TResult Result) y) =>
            EqualityComparer<Exception?>.Default.Equals(x.Fault, y.Fault) && (tellsInstancesApart ? DirectRemake.IsSameInstance(x.Result, y.Result) && (!typeof(TResult).IsValueType || EqualityComparer<TResult>.Default.Equals(x.Result, y.Result)) : !DirectRemake.IsRetiring(x.Result, y.Result) && EqualityComparer<TResult>.Default.Equals(x.Result, y.Result));

        public int GetHashCode((Exception? Fault, TResult Result) obj) =>
            obj.GetHashCode();
    }

    Dictionary<Expression, ObservableQuery>? cachedTransformQueries;
    (Exception? Fault, TResult Result) evaluation;
    Exception? ownFault;

    public override int CachedObservableQueries
    {
        get
        {
            if (ExistingChildrenAccess is not { } access)
                return 0;
            using (ObservedLock.Enter(access, this, LockKind.Children))
                return cachedTransformQueries?.Values.Sum(transformQuery => 1 + transformQuery.CachedObservableQueries) ?? 0;
        }
    }

    public (Exception? Fault, TResult Result) Evaluation
    {
        get => evaluation;
        protected set
        {
            if (value.Fault is AggregateException && FaultList.DescribeTheSame(evaluation.Fault, value.Fault))
                value = (evaluation.Fault, value.Result);
            if (SetBackedPropertyByComparerPastAThrow(ref evaluation, value, EvaluationComparer.Instance, ObservableExpression.EvaluationPropertyChangingEventArgs, ObservableExpression.EvaluationPropertyChangedEventArgs) && Logger is { } logger && logger.IsEnabled(LogLevel.Trace))
            {
                if (value.Fault is { } fault)
                    logger.LogTrace(EventIds.Epiforge_Extensions_Expressions_QueryFaulted, fault, "{ScalarQuery} faulted: {Fault}", this, fault);
                else
                    logger.LogTrace(EventIds.Epiforge_Extensions_Expressions_QueryEvaluated, "{ScalarQuery} evaluated: {Result}", this, value.Result);
            }
        }
    }

    internal IObservableScalarQuery<TResult> AsScoped() =>
        new ScopedObservableScalarQuery<TResult>(this);

    private protected override IObservableQuery MakeReportHandle() =>
        new ScopedObservableScalarQuery<TResult>(this, false);

    private protected override void TellWhole(ObservableQuerySubscription subscription, ref ExceptionDispatchInfo? thrown) =>
        TellOf(subscription, ObservableExpression.EvaluationPropertyChangingEventArgs, ObservableExpression.EvaluationPropertyChangedEventArgs, ref thrown);

    private protected override void RaiseWhole(ref ExceptionDispatchInfo? thrown) =>
        RaiseBothOf(ObservableExpression.EvaluationPropertyChangingEventArgs, ObservableExpression.EvaluationPropertyChangedEventArgs, ref thrown);

    public IObservableScalarQuery<TTransform> ObserveTransform<TTransform>(Expression<Func<TResult, TTransform>> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        ObservableQuery transformQuery;
        using (ObservedLock.Enter(ChildrenAccess, this, LockKind.Children))
        {
            if ((cachedTransformQueries ??= new(ExpressionEqualityComparer.Default)).TryGetValue(transform, out transformQuery!))
            {
                ++transformQuery.Observations;
                return ((ObservableScalarQuery<TTransform>)transformQuery).AsScoped();
            }
        }
        var built = new ObservableScalarTransformQuery<TResult, TTransform>(collectionObserver, this, transform);
        built.Observations = 1;
        built.Initialize();
        using (ObservedLock.EnterPastInterrupts(ChildrenAccess, this, LockKind.Children))
        {
            ref var cached = ref CollectionsMarshal.GetValueRefOrAddDefault(cachedTransformQueries ??= new(ExpressionEqualityComparer.Default), transform, out var exists);
            if (!exists)
            {
                cached = built;
                built.IsCached = true;
                return ((ObservableScalarQuery<TTransform>)built).AsScoped();
            }
            transformQuery = cached!;
            ++transformQuery.Observations;
        }
        return ObservableQuery.ReleaseLosingBuild(built, ((ObservableScalarQuery<TTransform>)transformQuery).AsScoped());
    }

    /// <summary>
    /// Gets a fault this query raises for a reason of its own, which is the one it already reports when that was raised for the same reason, so that a fault standing through a change is neither replaced nor announced
    /// </summary>
    private protected Exception OwnFault(Exception fault)
    {
        if (ownFault is { } standing && standing.GetType() == fault.GetType() && standing.Message == fault.Message && (ReferenceEquals(evaluation.Fault, standing) || evaluation.Fault is AggregateException aggregate && aggregate.InnerExceptions.Contains(standing)))
            return standing;
        return ownFault = fault;
    }

    internal bool QueryDisposed<TTransform>(ObservableScalarTransformQuery<TResult, TTransform> query)
    {
        if (!ObservedLock.TryEnterUninterrupted(ChildrenAccess, this, LockKind.Children, out var entered))
            return query.OweRelease();
        using (entered)
        {
            var remaining = --query.Observations;
            if (remaining < 0)
                throw new InvalidOperationException("an observation was released more times than it was acquired");
            if (remaining == 0)
            {
                if (query.IsCached)
                    cachedTransformQueries!.Remove(query.Transform);
                return true;
            }
        }
        return false;
    }
}
