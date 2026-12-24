namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An expression observer which hands everything to one of this library's, but whose observations of one element can let something through between two readings of what they evaluate to, and can keep the thread which changed the element waiting before it tells of the change, as a thread waiting for a query's lock does
/// </summary>
public class LettingThrough :
    DispatchProxy
{
    sealed class Observation<TArgument, TResult> :
        IObservableExpression<TArgument, TResult>
    {
        public Observation(IObservableExpression<TArgument, TResult> inner, LettingThrough owner)
        {
            this.inner = inner;
            this.owner = owner;
            inner.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Evaluation) && IsWatched && owner.KeepsWaiting)
                {
                    owner.Waiting.Set();
                    owner.Told.Wait(TimeSpan.FromSeconds(20));
                }
                PropertyChanged?.Invoke(this, e);
            };
            inner.PropertyChanging += (_, e) => PropertyChanging?.Invoke(this, e);
        }

        readonly IObservableExpression<TArgument, TResult> inner;
        readonly LettingThrough owner;

        public TArgument Argument =>
            inner.Argument;

        public IReadOnlyList<object?> Arguments =>
            inner.Arguments;

        public (Exception? Fault, TResult Result) Evaluation
        {
            get
            {
                if (IsWatched)
                    Interlocked.Exchange(ref owner.BeforeReading, null)?.Invoke();
                var evaluation = inner.Evaluation;
                if (IsWatched)
                    Interlocked.Exchange(ref owner.AfterReading, null)?.Invoke();
                return evaluation;
            }
        }

        public bool IsDisposed =>
            inner.IsDisposed;

        bool IsWatched =>
            owner.Watches?.Invoke(inner.Argument) is true;

        public IExpressionObserver Observer =>
            inner.Observer;

        public event EventHandler? Disposed
        {
            add => inner.Disposed += value;
            remove => inner.Disposed -= value;
        }

        public event EventHandler? Disposing
        {
            add => inner.Disposing += value;
            remove => inner.Disposing -= value;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event PropertyChangingEventHandler? PropertyChanging;

        public void Dispose() =>
            inner.Dispose();
    }

    ExpressionObserver? inner;
    readonly ConditionalWeakTable<object, object> observations = new();

    internal Action? AfterReading;
    internal Action? BeforeReading;
    internal bool KeepsWaiting;
    internal readonly ManualResetEventSlim Told = new();
    internal readonly ManualResetEventSlim Waiting = new();
    internal Func<object?, bool>? Watches;

    internal static (IExpressionObserver Observer, LettingThrough Control) Create(bool observesElementsDirectly)
    {
        var observer = Create<IExpressionObserver, LettingThrough>();
        var control = (LettingThrough)observer;
        control.inner = new(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly });
        return (observer, control);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        object? result;
        try
        {
            result = targetMethod!.Invoke(inner, args);
        }
        catch (TargetInvocationException ex)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
            throw;
        }
        if (result is IObservableExpression && targetMethod.IsGenericMethod && targetMethod.GetGenericArguments() is { Length: 2 } types)
            return observations.GetValue(result, observation => Activator.CreateInstance(typeof(Observation<,>).MakeGenericType(types), observation, this)!);
        return result;
    }
}
