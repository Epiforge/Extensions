namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Waits for a condition to hold
/// </summary>
/// <remarks>
/// The condition also reads whether the token is canceled. Without a synchronization context that has the next change let go of it, on the thread which makes that change, so that a cancel never meets one.
/// </remarks>
sealed class Condition
{
    internal Condition(IObservableExpression<bool> condition, CancellationToken cancellationToken)
    {
        this.cancellationToken = cancellationToken;
        this.condition = condition;
        condition.PropertyChanged += Look;
        if (cancellationToken.CanBeCanceled)
        {
            context = SynchronizationContext.Current;
            cancellation = cancellationToken.Register(() =>
            {
                if (outcome.TrySetCanceled(cancellationToken))
                    context?.Post(_ => condition.Dispose(), null);
            });
        }
        Look(null, null);
    }

    readonly CancellationTokenRegistration cancellation;
    readonly CancellationToken cancellationToken;
    readonly IObservableExpression<bool> condition;
    readonly SynchronizationContext? context;
    readonly TaskCompletionSource outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task Task =>
        outcome.Task;

    void End(Exception? fault)
    {
        if (cancellationToken.IsCancellationRequested)
            outcome.TrySetCanceled(cancellationToken);
        else if (fault is null)
            outcome.TrySetResult();
        else
            outcome.TrySetException(fault);
        cancellation.Unregister();
        condition.Dispose();
    }

    /// <summary>
    /// Ends this where the condition holds, throws or is no longer wanted, on the thread which made the change, once that has told of all it changes, so that whoever goes on finds it over
    /// </summary>
    void Look(object? sender, PropertyChangedEventArgs? e)
    {
        var (fault, holds) = condition.Evaluation;
        if (fault is null && !holds)
            return;
        condition.PropertyChanged -= Look;
        if (sender is null)
            End(fault);
        else
            Chain.Current.WhenEnded(() => End(fault));
    }
}
