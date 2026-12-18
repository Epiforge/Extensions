namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query building an observation of each occurrence holds for an occurrence whose observation could not be built because its element refused a handler: the lambda evaluated for the element, every evaluation after the first announced, hearing what the lambda reads but the element itself where the owning query asks it to, so that the query keeps a place for the occurrence and holds what its source does until an occurrence of the element arrives whose observation can be built, once which the query holds an observation of its own for this occurrence in its stead
/// </summary>
sealed class UnheardObservation<TArgument, TResult>(IExpressionObserver observer, TArgument argument, Func<TArgument, TResult> evaluate, Action<UnheardObservation<TArgument, TResult>> released) :
    IObservableExpression<TArgument, TResult>,
    IHeldForOccurrence
{
    bool evaluated;
    Action<UnheardObservation<TArgument, TResult>>? heard;
    object?[]? failedParts;
    object?[]? heardParts;
    IObservableExpression<object?>? hearing;
    UnheardLambda<TArgument, TResult>? hearingLambda;
    PropertyChangedEventHandler? hearingPropertyChangedHandler;
    bool isDisposed;
    Action<ExceptionDispatchInfo>? keep;

    public TArgument Argument =>
        argument;

    public IReadOnlyList<object?> Arguments =>
        [argument];

    public (Exception? Fault, TResult Result) Evaluation { get; private set; }

    public bool IsDisposed =>
        isDisposed;

    public IExpressionObserver Observer =>
        observer;

    public event EventHandler? Disposed;

    public event EventHandler? Disposing;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event PropertyChangingEventHandler? PropertyChanging;

    /// <summary>
    /// Lets go of this, with the owning query's lock held, telling the owning query, so that it forgets this, and of what it hears
    /// </summary>
    public void Dispose()
    {
        var heardBefore = LetGo(out var thrown);
        try
        {
            heardBefore?.Dispose();
        }
        finally
        {
            if (thrown is not null)
                ExceptionDispatchInfo.Throw(thrown);
        }
    }

    /// <summary>
    /// Lets go of this, telling the owning query, so that it forgets this, and yielding the observation of what it hears where it hears anything
    /// </summary>
    public IDisposable? LetGo(out Exception? thrown)
    {
        thrown = null;
        if (isDisposed)
            return null;
        Disposing?.Invoke(this, EventArgs.Empty);
        isDisposed = true;
        try
        {
            released(this);
        }
        catch (Exception ex)
        {
            thrown = ex;
        }
        var heardBefore = hearing;
        hearing = null;
        heardParts = null;
        if (heardBefore is not null)
            heardBefore.PropertyChanged -= hearingPropertyChangedHandler;
        Disposed?.Invoke(this, EventArgs.Empty);
        return heardBefore;
    }

    /// <summary>
    /// Evaluates the lambda for the element, with the owning query's lock held, keeping what it throws as the fault; every evaluation after the first is announced, as the owning query asks for one where another occurrence of the element is refused or where what this hears changed; where this hears, what it hears is made to follow what the element reads now before the lambda is evaluated, what that throws being given to the owning query to keep
    /// </summary>
    internal void Evaluate()
    {
        if (hearingLambda is not null)
            try
            {
                Refresh();
            }
            catch (Exception ex)
            {
                keep!(ExceptionDispatchInfo.Capture(ex));
            }
        var announcing = evaluated;
        evaluated = true;
        if (announcing)
            PropertyChanging?.Invoke(this, new PropertyChangingEventArgs(nameof(Evaluation)));
        try
        {
            Evaluation = (null, evaluate(argument));
        }
        catch (Exception ex)
        {
            Evaluation = (ex, default!);
        }
        if (announcing)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Evaluation)));
    }

    /// <summary>
    /// Has this hear, from its next evaluation on, what the lambda reads but the element itself, telling the owning query each time that changes, so that the query has this evaluated again, and giving it what following what the element reads throws, to be kept
    /// </summary>
    internal void Hear(UnheardLambda<TArgument, TResult> lambda, Action<UnheardObservation<TArgument, TResult>> heard, Action<ExceptionDispatchInfo> keep)
    {
        hearingLambda = lambda;
        this.heard = heard;
        this.keep = keep;
    }

    void HearingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IObservableExpression<,>.Evaluation) && !isDisposed && ReferenceEquals(sender, hearing))
            heard!(this);
    }

    static bool ReadAlike(object?[] before, object?[] now)
    {
        for (var i = 0; i < before.Length; ++i)
            try
            {
                if (!ReferenceEquals(before[i], now[i]) && !(before[i] is ValueType && Equals(before[i], now[i])))
                    return false;
            }
            catch (Exception)
            {
                return false;
            }
        return true;
    }

    /// <summary>
    /// Reads again what the lambda reads through the element and, where that differs from what is heard, observes the lambda filled with it before letting go of the observation filled with what was read before, so that nothing changed in between goes unheard; where observing it throws, it is not tried again until what the element reads changes again, what is heard staying as it was
    /// </summary>
    void Refresh()
    {
        var read = hearingLambda!.ReadParts(argument);
        if (hearing is not null && heardParts is { } before && ReadAlike(before, read) || failedParts is { } failed && ReadAlike(failed, read))
            return;
        IObservableExpression<object?> observation;
        try
        {
            observation = observer.ObserveWithoutOptimization(hearingLambda.Hearing(read));
        }
        catch
        {
            failedParts = read;
            throw;
        }
        failedParts = null;
        observation.PropertyChanged += hearingPropertyChangedHandler ??= HearingPropertyChanged;
        var heardBefore = hearing;
        hearing = observation;
        heardParts = read;
        if (heardBefore is not null)
        {
            heardBefore.PropertyChanged -= hearingPropertyChangedHandler;
            heardBefore.Dispose();
        }
    }
}
