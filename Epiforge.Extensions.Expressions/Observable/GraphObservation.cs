namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Holds the uppermost node of the graph which observes a lambda for one element, and announces that it changed as a collection does, which is how a query hears whatever its lambda gets to; once the query hears it no more, the node is let go of
/// </summary>
sealed class GraphObservation<T> :
    IEvaluationAnnouncer,
    INotifyCollectionChanged,
    IObservableExpressionDependent
{
    static readonly NotifyCollectionChangedEventArgs changed = new(NotifyCollectionChangedAction.Reset);
    static readonly Step[] steps = [new([], true, false, -1, -1, false, [])];

    /// <summary>
    /// Has the graph observe a lambda, which the reader has found to be one which can be observed
    /// </summary>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The delegate's type is made of a type the caller has compiled for and one which is a reference or in the caller's expression")]
    internal static Reading<T, TResult> Read<TResult>(ExpressionObserver observer, LambdaReader<T> reader, ParameterExpression parameter, Expression body, out object?[] captured)
    {
        captured = reader.Captured;
        var lambdaExpression = Expression.Lambda(body, parameter);
        return new
        (
            new([], steps, [])
            {
                Listens = false,
                MayEnd = reader.Plan.MayEnd,
                Shape = reader.Shape
            },
            (element, own, _) => own is null ? (TResult)(object?)element! : ((GraphObservation<T>)own.See(0, own.Made(0) ?? Observe(own.Owner, observer, lambdaExpression, element))!).Yield<TResult>()
        );
    }

    /// <summary>
    /// Observes a lambda for an element, and asks again those objects it reads which refused to be heard before
    /// </summary>
    static GraphObservation<T> Observe(IOwner<T> owner, ExpressionObserver observer, LambdaExpression lambdaExpression, object? element)
    {
        var refusals = observer.SourceNotifications.Refusals;
        var observation = new GraphObservation<T>(owner, observer.GetObservableExpression(lambdaExpression, element));
        observer.SourceNotifications.AskAgain(observation.observableExpression, refusals);
        return observation;
    }

    GraphObservation(IOwner<T> owner, ObservableExpression observableExpression)
    {
        this.owner = owner;
        this.observableExpression = observableExpression;
        if (observableExpression.CanChange)
            subscription = observableExpression.SubscribeDependent(this, false);
    }

    bool isPending;
    NotifyCollectionChangedEventHandler? handler;
    readonly ObservableExpression observableExpression;
    readonly IOwner<T> owner;
    ISteps? source;
    readonly ObservableExpressionSubscription? subscription;

    object IEvaluationAnnouncer.Owner =>
        owner;

    event NotifyCollectionChangedEventHandler? INotifyCollectionChanged.CollectionChanged
    {
        add => handler += value;
        remove
        {
            handler -= value;
            if (subscription is not null)
                observableExpression.UnsubscribeDependent(subscription);
            observableExpression.Release();
        }
    }

    ObservableExpression? IObservableExpressionDependent.Hearer =>
        null;

    /// <summary>
    /// Has a key hold all that was made for the lambda as well
    /// </summary>
    internal void Pass(List<Shared> passed)
    {
        foreach (var node in observableExpression.WithOperands())
            node.Pass(passed);
    }

    TResult Yield<TResult>()
    {
        var (fault, result) = observableExpression.Evaluation;
        if (fault is not null)
            ExceptionDispatchInfo.Throw(fault);
        return (TResult)result!;
    }

    public void OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (isPending)
            return;
        source = PropagationScope.Source as ISteps;
        if (!PropagationScope.IsPropagating)
        {
            RaisePendingNotification(false);
            return;
        }
        isPending = true;
        PropagationScope.Enlist(this);
    }

    public void ClearPendingNotification() =>
        isPending = false;

    /// <summary>
    /// Has the query read the lambda again, but not between the steps of one change of another
    /// </summary>
    /// <param name="isForAll">Whether what changed reached several elements at once, which are then read together</param>
    public void RaisePendingNotification(bool isForAll)
    {
        if (!isForAll)
        {
            handler?.Invoke((object?)source ?? this, changed);
            return;
        }
        using var change = owner.Gate.Enter(source is null);
        if (source is { AreBeingTaken: true })
        {
            owner.Await(source);
            source.WhenTaken(() =>
            {
                using var later = owner.Gate.Enter(false);
                owner.HearAll();
            });
        }
        else
            owner.HearAll();
    }
}
