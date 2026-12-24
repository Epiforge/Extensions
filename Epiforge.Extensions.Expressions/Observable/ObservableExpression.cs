namespace Epiforge.Extensions.Expressions.Observable;

abstract class ObservableExpression :
    PlainSyncDisposable,
    IHousekeepingReporter,
    ILockOwner
{
    sealed class FaultedEvaluation(Exception fault)
    {
        internal readonly Exception Fault = fault;
    }

    /// <summary>
    /// Set where the thread evaluating asked for another evaluation from within its own, as a source it reads announces while it is read; an evaluation asked for by another thread is <see cref="evaluationRequested"/>
    /// </summary>
    const int askedByOwner = 16;
    const int evaluationRequested = 1;
    const int flags = askedByOwner | evaluationRequested | initializing | retired | tearDownPending;
    const int initializing = 2;
    const int ownerShift = 5;
    const int retired = 4;
    const int tearDownPending = 8;
    /// <summary>
    /// How many evaluations in a row, each asked for again from within itself on the thread evaluating, are made before the node is held as faulted instead: a source which announces on each of its first seven reads settles within them, which leaves room for a source announcing on its first few reads as it makes itself ready, while one which announces on every read is held as faulted after eight
    /// </summary>
    internal const int UnsettledEvaluationLimit = 8;

    internal static readonly PropertyChangedEventArgs EvaluationPropertyChangedEventArgs = new(nameof(Evaluation));
    internal static readonly PropertyChangingEventArgs EvaluationPropertyChangingEventArgs = new(nameof(Evaluation));

    static readonly ConcurrentDictionary<Type, object?> sharedDefaults = new();

    /// <summary>
    /// What each node left for the thread evaluating it to tear down was being released for, which that thread reports what tearing down throws to, since it tears down in the course of another change
    /// </summary>
    static readonly ConditionalWeakTable<ObservableExpression, IHousekeepingReporter> retiredFor = [];

    /// <summary>
    /// Yields the default value of a type, which for a value type is a box shared by every node of that type, since a default is never mutated and is only ever compared by value; a null entry means the type is not one for which a box may be shared, in which case a fresh one is made, and a type whose default is itself null costs nothing to make again
    /// </summary>
    static object? DefaultResult(Type type) =>
        type.IsValueType && OwedInterrupts.LeafOf(type, static type => sharedDefaults.GetOrAdd(type, SharedDefaultsValueFactory)) is { } shared ? shared : type.FastDefault();

    /// <summary>
    /// Yields the results of the specified expressions as an array, generic over the list rather than taking the interface so that a list which is a value type is not boxed to be read
    /// </summary>
    internal static object?[] EvaluationResults<TExpressions>(TExpressions expressions)
        where TExpressions : IReadOnlyList<ObservableExpression>
    {
        var count = expressions.Count;
        if (count == 0)
            return [];
        var results = new object?[count];
        for (var i = 0; i < count; ++i)
            results[i] = expressions[i].Evaluation.Result;
        return results;
    }

    /// <summary>
    /// Invokes through the specified invoker with the specified operands' values, without building an argument array where the arity is small enough that the invoker takes the values directly
    /// </summary>
    internal static object? Invoke(FastInvoker invoker, object? instance, IReadOnlyList<ObservableExpression>? expressions) =>
        expressions is null ? invoker.Invoke(instance) : InvokeWithEach(invoker, instance, expressions);

    /// <summary>
    /// Invokes through the specified invoker with the specified operands' values, without building an argument array where the arity is small enough that the invoker takes the values directly, generic over the list rather than taking the interface so that a list which is a value type is not boxed to be read
    /// </summary>
    internal static object? InvokeWithEach<TExpressions>(FastInvoker invoker, object? instance, TExpressions expressions)
        where TExpressions : IReadOnlyList<ObservableExpression> =>
        expressions.Count switch
        {
            0 => invoker.Invoke(instance),
            1 => invoker.Invoke(instance, expressions[0].Evaluation.Result),
            2 => invoker.Invoke(instance, expressions[0].Evaluation.Result, expressions[1].Evaluation.Result),
            3 => invoker.Invoke(instance, expressions[0].Evaluation.Result, expressions[1].Evaluation.Result, expressions[2].Evaluation.Result),
            4 => invoker.Invoke(instance, expressions[0].Evaluation.Result, expressions[1].Evaluation.Result, expressions[2].Evaluation.Result, expressions[3].Evaluation.Result),
            _ => invoker.Invoke(instance, EvaluationResults(expressions))
        };

    /// <summary>
    /// Invokes through the specified invoker with the specified operands' values, yielding the instance among them, or the very structure boxed as the operand holds it, which the invocation handed back, if any
    /// </summary>
    private protected static object? InvokeHandingBack(FastInvoker invoker, object? instance, IReadOnlyList<ObservableExpression> expressions)
    {
        var operands = EvaluationResults(expressions);
        return MadeInstance.HandedBack(invoker.Invoke(instance, [.. operands]), instance, operands);
    }

    /// <summary>
    /// Yields the fault of the first of the specified expressions which has one, reading no further, which is what makes this equivalent to the lazy sequence it replaces
    /// </summary>
    internal static Exception? FirstFault<TExpressions>(TExpressions expressions)
        where TExpressions : IReadOnlyList<ObservableExpression>
    {
        for (int i = 0, ii = expressions.Count; i < ii; ++i)
            if (expressions[i].Evaluation.Fault is { } fault)
                return fault;
        return null;
    }

    /// <summary>
    /// Determines whether an expression yields a nullable, which is null once boxed where it holds no value, though it is no null reference and its members can be read and called
    /// </summary>
    private protected static bool IsNullable(Expression expression) =>
        Nullable.GetUnderlyingType(expression.Type) is not null;

    static object? SharedDefaultsValueFactory(Type type) =>
        ExpressionObserverOptions.CannotBeDisposed(type) ? type.FastDefault() : null;

    static Expression Validated(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return expression;
    }

    protected ObservableExpression(ExpressionObserver observer, Expression expression, bool deferEvaluation) :
        this(observer, Validated(expression).Type, deferEvaluation)
    {
        this.expression = expression;
    }

    private protected ObservableExpression(ExpressionObserver observer, Type type, bool deferEvaluation) :
        this(observer, type, deferEvaluation, false)
    {
    }

    private protected ObservableExpression(ExpressionObserver observer, Type type, bool deferEvaluation, bool hasSoleDependent)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (!hasSoleDependent)
            dependentsAccess = new();
        this.observer = observer;
        defaultResult = DefaultResult(type);
        resultEqualityComparer = FastEqualityComparer.Get(type);
        deferringEvaluation = deferEvaluation ? 1 : 0;
        evaluation = defaultResult;
    }

    protected readonly object? defaultResult;
    int deferringEvaluation;
    /// <summary>
    /// The thread evaluating or building this node, shifted clear of four flags: that an evaluation was asked for while it did, that it is building rather than evaluating, that the node's last observation has been released, and that the thread evaluating is to tear the node down when it lets go
    /// </summary>
    int evaluating;
    Expression? expression;
    /// <summary>
    /// Serializes changes to the dependents, and is absent for a node which only ever has one dependent, since that dependent's subscription and unsubscription cannot meet another
    /// </summary>
#if IS_NET_9_0_OR_GREATER
    readonly Lock? dependentsAccess;
#else
    readonly object? dependentsAccess;
#endif
    ObservableExpressionSubscription? firstDependent;
    ObservableExpressionSubscription? lastDependent;
    /// <summary>
    /// What the node evaluated to, held as one reference so that a thread reading it while another writes it reads one evaluation or the other and never a fault from one with a result from the other: the result itself, or the fault wrapped; where observations are shared between threads and the node keeps a list of dependents, a new evaluation is written by an exchange, a full fence, so that the write is visible before the list is read to tell the dependents of it, as a dependent subscribing on another thread reads the node only behind a full fence after subscribing, and one of the two then sees the other; a node with one dependent only never reads a list, and announces through that dependent's own compare-exchange instead
    /// </summary>
    object? evaluation;
    protected readonly ExpressionObserver observer;

    ILogger? ILockOwner.DeadlockLogger =>
        observer.TraceLogger;

    bool ILockOwner.WaitsPastInterrupts =>
        true;
    readonly FastEqualityComparer resultEqualityComparer;
    /// <summary>
    /// What taking a value threw, by telling a dependent, disposing of the value replaced or disposing of a value set aside, for each node this thread is evaluating or building, kept for it to throw once the evaluation has ended; made only once something throws, so that a node costs nothing for it
    /// </summary>
    [ThreadStatic]
    static List<(ObservableExpression Node, ExceptionDispatchInfo Thrown)>? thrownTaking;

    /// <summary>
    /// Is set once the observer has cached this node, which it does only once the node is built, so that a node built while another thread cached one for the same expression, and released for it, leaves that one in the cache
    /// </summary>
    internal bool IsCached;
    internal int Observations;

    internal virtual bool CanChange =>
        true;

    internal DirectEngine Engine =>
        observer.Engine;

    internal Expression Expression =>
        expression ??= Materialize();

    private protected virtual Expression Materialize() =>
        throw new NotSupportedException("this observation was constructed without an expression and cannot produce one");

    public (Exception? Fault, object? Result) Evaluation
    {
        get
        {
            EvaluateIfDeferred();
            return CurrentEvaluation;
        }
        protected set
        {
            var (currentFault, currentResult) = CurrentEvaluation;
            var isInterrupted = OwedInterrupts.IsInterrupt(value.Fault) && !ReferenceEquals(currentFault, value.Fault);
            var isChanged = !ReferenceEquals(currentFault, value.Fault) || IsFirstMade(currentResult, value.Result) || DirectRemake.IsRetiring(currentResult, value.Result);
            if (!isChanged)
                try
                {
                    isChanged = !resultEqualityComparer.Equals(currentResult, value.Result);
                }
                catch
                {
                    SetAside(currentResult, value.Result);
                    throw;
                }
            if (isChanged)
            {
                var newEvaluation = value.Fault is { } fault ? new FaultedEvaluation(fault) : value.Result;
                HoldIfDisposed(value.Result);
                if (dependentsAccess is not null && observer.IsThreadSafe)
                    Interlocked.Exchange(ref evaluation, newEvaluation);
                else
                    Volatile.Write(ref evaluation, newEvaluation);
                if (isInterrupted)
                    observer.Owed.Owe(this, EvaluateIfInterrupted);
                Took(currentResult);
            }
            else
                SetAside(currentResult, value.Result);
        }
    }

    protected bool IsDeferringEvaluation =>
        Volatile.Read(ref deferringEvaluation) != 0;

    /// <summary>
    /// Gets whether the node has been let go of by everything which read it
    /// </summary>
    private protected bool IsRetired =>
        (Volatile.Read(ref evaluating) & retired) != 0;

    /// <summary>
    /// Gets whether this thread is evaluating or building this node, in which case what it is doing will read whatever is announcing to it
    /// </summary>
    private protected bool IsEvaluatingOnThisThread =>
        (Volatile.Read(ref evaluating) & ~flags) == Environment.CurrentManagedThreadId << ownerShift;

    /// <summary>
    /// Determines whether a structure yielded again holds the very same as the one the node holds and may be that one, which a method keeps and hands out again, rather than another, as a constructed one always is; disposing of it would dispose of what the node holds
    /// </summary>
    bool IsPerhapsHandedOutAgain(object? current, object made) =>
        made is ValueType && MadeInstance.IsSame(current, made) && IsToBeDisposed(made) && Expression is not (NewExpression or MemberInitExpression);

    /// <summary>
    /// Determines whether a value which can be disposed of takes the place of the default of its type, which nothing made, so that the node holds it however the two compare
    /// </summary>
    bool IsFirstMade(object? current, object? made) =>
        made is ValueType and (IDisposable or IAsyncDisposable) && ReferenceEquals(current, defaultResult) && !ReferenceEquals(made, defaultResult);

    /// <summary>
    /// Disposes of a value this node no longer holds where it can be disposed of and ought to be, asking the cheaper question first, since most values cannot be disposed of and asking whether one ought to be takes lookups; the default of its type, which the node holds while it has made nothing, never is
    /// </summary>
    void DisposeIfNecessaryAndPossible(object? value)
    {
        if (value is not (IDisposable or IAsyncDisposable) || ReferenceEquals(value, defaultResult) || !IsToBeDisposed(value))
            return;
        observer.Engine.Values.LetGoOf(value, LastingReporter);
    }

    /// <summary>
    /// Counts a value this node took as held, where it is to dispose of it
    /// </summary>
    void HoldIfDisposed(object? value)
    {
        if (value is IDisposable or IAsyncDisposable && IsToBeDisposed(value))
            HeldValues.Hold(value);
    }

    protected void DisposeValueIfNecessaryAndPossible() =>
        DisposeIfNecessaryAndPossible(CurrentEvaluation.Result);

    protected virtual void Evaluate()
    {
    }

    /// <summary>
    /// Evaluates again where the last evaluation was ended by an interrupt of the thread making it, unless the calling thread is owed an interrupt itself, so that what was interrupted is made again by the next thread to read it which was not, and stays owed where this observation is evaluating and declines
    /// </summary>
    internal void EvaluateIfInterrupted()
    {
        if (CurrentEvaluation.Fault is not ThreadInterruptedException || OwedInterrupts.IsOwed)
            return;
        if (IsEvaluatingOnThisThread)
            observer.Owed.Owe(this, EvaluateIfInterrupted);
        else
            EvaluateOnce();
    }

    internal void EvaluateIfDeferred()
    {
        if (Volatile.Read(ref deferringEvaluation) != 0 && Interlocked.Exchange(ref deferringEvaluation, 0) != 0)
            EvaluateAsOwner();
    }

    protected void EvaluateIfNotDeferred()
    {
        if (Volatile.Read(ref deferringEvaluation) == 0)
            EvaluateAsOwner();
    }

    /// <summary>
    /// Evaluates unless this observation is already evaluating or being built, declining when that is on this thread and leaving it to evaluate once more when that is on another
    /// </summary>
    /// <remarks>
    /// Reading a deferred observation's evaluation both resolves it and announces that its value changed, and the thing which read it is often a dependent part way through its own evaluation, on the line which reads it. Left alone, that announcement re-enters the dependent's evaluation, which completes against the now resolved dependency, after which the outer evaluation carries on and does the same work a second time. Both produce the same value, which is why nothing has reported it, and for a node producing something the observer disposes of it makes and discards one more of them than the expression requires.
    /// An evaluation in progress on this thread has not yet finished reading what it depends on, so it will read what the announcement was telling it, which is what makes declining safe rather than a dropped notification; a source announcing during the evaluation which reads it is the exception, and asks to be read again instead. An evaluation in progress on another thread may already have read what changed, so a request from elsewhere is never declined: the thread evaluating evaluates again once it has finished, and before it lets go, so the last evaluation always begins after the last change it was told of. An evaluation another request has already asked for may be about to begin, having been asked for before this change was made, so where observations are shared between threads a request from another thread which finds one asked for looks again behind a full fence, as the thread evaluating takes the request up behind one of its own before it reads anything; either the request is seen taken up and is made again, or the evaluation it leaves standing reads what this change wrote. A node being built is treated the same way, so that nothing evaluates a node another thread has not finished building
    /// </remarks>
    private protected void EvaluateOnce() =>
        EvaluateOnce(false);

    private protected void EvaluateOnce(bool rerunOnReentry)
    {
        observer.Engine.Values.Touch();
        var owner = Environment.CurrentManagedThreadId << ownerShift;
        while (true)
        {
            var state = Volatile.Read(ref evaluating);
            if (state == 0)
            {
                if (ExchangeState(owner, 0))
                    break;
                continue;
            }
            if ((state & retired) != 0 || (state & ~flags) == owner && !rerunOnReentry)
                return;
            if ((state & ~flags) == owner)
            {
                if ((state & askedByOwner) != 0 || ExchangeState(state | askedByOwner, state))
                    return;
                continue;
            }
            if ((state & evaluationRequested) != 0)
            {
                if ((state & ~flags) == owner || !observer.IsThreadSafe)
                    return;
                Interlocked.MemoryBarrier();
                if ((Volatile.Read(ref evaluating) & evaluationRequested) != 0)
                    return;
                continue;
            }
            if (ExchangeState(state | evaluationRequested, state))
                return;
        }
        EvaluateAndRelinquish(owner);
    }

    /// <summary>
    /// Does what a derived observation has to do which must not be done beside an evaluation, which is nothing unless it says otherwise
    /// </summary>
    private protected virtual void BetweenEvaluations()
    {
    }

    /// <summary>
    /// Has <see cref="BetweenEvaluations"/> done where no evaluation is under way, holding evaluations off meanwhile as an evaluation does and evaluating before letting go if one was asked for meanwhile, whatever it throws; yields <c>false</c>, having done nothing, where an evaluation is under way or the observation is retired
    /// </summary>
    private protected bool TryDoBetweenEvaluations()
    {
        var owner = Environment.CurrentManagedThreadId << ownerShift;
        if (!ExchangeState(owner, 0))
            return false;
        ExceptionDispatchInfo? thrown = null;
        try
        {
            BetweenEvaluations();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        Relinquish(owner, thrown);
        return true;
    }

    /// <summary>
    /// Replaces the evaluation state with the specified value if it is the specified comparand, interlocked unless the observer's observations are confined to one thread at a time
    /// </summary>
    bool ExchangeState(int value, int comparand)
    {
        if (observer.IsThreadSafe)
            return Interlocked.CompareExchange(ref evaluating, value, comparand) == comparand;
        if (evaluating != comparand)
            return false;
        evaluating = value;
        return true;
    }

    /// <summary>
    /// Disposes of what the evaluation just made let go of to be disposed of, on the thread which made it, once what the evaluation announces has been announced, which is nothing unless the observation makes values again
    /// </summary>
    private protected virtual void DisposeWaiting()
    {
    }

    void EvaluateAndRelinquish(int owner)
    {
        ExceptionDispatchInfo? thrown = null;
        EvaluateKeeping(ref thrown);
        Relinquish(owner, thrown);
    }

    /// <summary>
    /// Lets go of building because building threw, keeping the node retired if it was and tearing it down if that was left to this thread; an evaluation asked for meanwhile is dropped, as there is no node built to evaluate
    /// </summary>
    void Abandon()
    {
        var state = Volatile.Read(ref evaluating);
        while (!ExchangeState(state & (retired | tearDownPending), state))
            state = Volatile.Read(ref evaluating);
        if ((state & tearDownPending) != 0)
        {
            Volatile.Write(ref evaluating, retired);
            TearDown();
        }
    }

    /// <summary>
    /// Lets go of building as <see cref="Abandon"/> does where what building threw is on its way out, which nothing thrown here may take the place of: what taking a value threw meanwhile, and what letting go throws, is reported
    /// </summary>
    void AbandonKeepingWhatThrew()
    {
        ExceptionDispatchInfo? kept = null;
        TakeKept(ref kept);
        if (kept is not null)
            ReportOrLog(kept.SourceException);
        try
        {
            Abandon();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            ReportOrLog(ex);
        }
    }

    /// <summary>
    /// Evaluates for the node itself rather than for something announcing to it, which while the node is being built on this thread means evaluating now
    /// </summary>
    void EvaluateAsOwner()
    {
        if ((Volatile.Read(ref evaluating) & ~(evaluationRequested | askedByOwner)) == (Environment.CurrentManagedThreadId << ownerShift | initializing))
        {
            Evaluate();
            DisposeWaiting();
        }
        else
            EvaluateOnce();
    }

    void Relinquish(int owner) =>
        Relinquish(owner, null);

    /// <summary>
    /// Lets go of evaluating, first evaluating again for as long as something asked for an evaluation while this thread held it; where each of <see cref="UnsettledEvaluationLimit"/> evaluations in a row was asked for again from within itself and by nothing else, the node is held as faulted instead of being evaluated again, since what it reads announces a change every time it is read
    /// </summary>
    /// <remarks>
    /// What an evaluation, holding the node as faulted or tearing it down throws keeps no evaluation asked for from being made and nothing from being let go of; the first exception, including one thrown before letting go began, is thrown once the node is let go of, and each later one is reported; tearing down left to this thread by a release on another is reported to what that release was for
    /// </remarks>
    void Relinquish(int owner, ExceptionDispatchInfo? thrown)
    {
        var roundsAskedByItself = 0;
        while (true)
        {
            var state = Volatile.Read(ref evaluating);
            if ((state & retired) != 0)
            {
                if (!ExchangeState(retired, state))
                    continue;
                if ((state & tearDownPending) != 0)
                    TearDownLeftToThisThread(ref thrown);
                thrown?.Throw();
                return;
            }
            if ((state & (evaluationRequested | askedByOwner)) == 0)
            {
                if (!ExchangeState(0, state))
                    continue;
                thrown?.Throw();
                return;
            }
            if (!ExchangeState(owner, state))
                continue;
            if ((state & evaluationRequested) != 0)
                roundsAskedByItself = 0;
            else if (++roundsAskedByItself >= UnsettledEvaluationLimit)
            {
                HoldAsNeverSettledKeeping(ref thrown);
                continue;
            }
            EvaluateKeeping(ref thrown);
        }
    }

    /// <summary>
    /// Tears the node down for the thread which released it while this thread evaluated it, reporting what tearing down throws to what that release was for, and otherwise keeping it in the place specified
    /// </summary>
    void TearDownLeftToThisThread(ref ExceptionDispatchInfo? thrown)
    {
        if (!retiredFor.TryGetValue(this, out var releasing))
        {
            try
            {
                TearDown();
            }
            catch (Exception ex)
            {
                Keep(ref thrown, ex);
            }
            return;
        }
        OwedInterrupts.Leaf(this, static node => retiredFor.Remove(node));
        using (BuildingFor.Releasing(releasing))
            try
            {
                TearDown();
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                var (kind, subject) = HousekeepingFaults.RoleOf(ex, ObserverFaultKind.LibraryDefect);
                releasing.ReportHousekeeping(ex, kind, subject);
            }
    }

    /// <summary>
    /// Holds the node as faulted because what it reads announced a change every time it was read, so that its evaluation never settled, and warns the observer's logger
    /// </summary>
    void HoldAsNeverSettled()
    {
        string described;
        try
        {
            described = Expression.ToString();
        }
        catch (NotSupportedException)
        {
            described = GetType().Name;
        }
        var fault = new InvalidOperationException($"Something {described} reads announced a change to a member it read during every evaluation, so its evaluation never settled");
        Evaluation = (fault, defaultResult);
        observer.TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_EvaluationNeverSettled, fault, "{Expression} is held as faulted because something it reads announced a change to a member it read during each of {Evaluations} evaluations in a row on the thread evaluating it, so its evaluation never settled", described, UnsettledEvaluationLimit);
    }

    /// <summary>
    /// Takes a result without comparing it with the one held, for an observation which has already decided by a rule of its own that the result changed
    /// </summary>
    private protected void ReplaceResult(object? result)
    {
        var currentResult = CurrentEvaluation.Result;
        Volatile.Write(ref evaluation, result);
        Took(currentResult);
    }

    /// <summary>
    /// Tells the dependents the node took a new value and disposes of the value it replaced, going past what either throws; where this thread is evaluating or building the node, the first exception is kept for it to throw once the evaluation has ended, so that the node never takes it for its own fault and the new value stays, and otherwise it is thrown at once; the value replaced is disposed of once no query can hold it
    /// </summary>
    void Took(object? replaced)
    {
        ExceptionDispatchInfo? thrown = null;
        try
        {
            NotifyDependentsChanged();
        }
        catch (Exception ex)
        {
            thrown = ExceptionDispatchInfo.Capture(ex);
        }
        try
        {
            DisposeIfNecessaryAndPossible(replaced);
        }
        catch (Exception ex) when (ex is not ThreadAbortException && ReportsHousekeeping(ex))
        {
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        if (thrown is not null)
            ThrowOrKeep(thrown);
    }

    /// <summary>
    /// Disposes of a value made which this node never comes to hold, since it equals the one the node holds, or since the consumer's code threw as it was initialized or compared, where the node disposes of its values and the value is not the very one it holds; what that throws is thrown or kept as <see cref="Took"/> throws or keeps it
    /// </summary>
    private protected void SetAside(object? current, object? made)
    {
        if (made is not (IDisposable or IAsyncDisposable) || ReferenceEquals(current, made) || IsPerhapsHandedOutAgain(current, made))
            return;
        HoldIfDisposed(made);
        try
        {
            DisposeIfNecessaryAndPossible(made);
        }
        catch (Exception ex) when (ex is not ThreadAbortException && ReportsHousekeeping(ex))
        {
        }
        catch (Exception ex)
        {
            ThrowOrKeep(ExceptionDispatchInfo.Capture(ex));
        }
    }

    /// <summary>
    /// Reports what the consumer's housekeeping code threw for this node, by the role noted for it, through the first of its dependents which takes reports, and yields whether one took it, an exception none takes being thrown or kept as before
    /// </summary>
    internal bool ReportsHousekeeping(Exception exception)
    {
        var (kind, subject) = HousekeepingFaults.RoleOf(exception, ObserverFaultKind.LibraryDefect);
        return ReportsHousekeeping(exception, kind, subject);
    }

    /// <summary>
    /// Reports an exception as <see cref="ReportsHousekeeping(Exception)"/> does, and writes it to the observer's logger where nothing takes the report, or where only the consumer's observation being built could, which may never come to be
    /// </summary>
    void ReportOrLog(Exception exception)
    {
        if (!ReportsHousekeeping(exception) || BuildingFor.Current is ConsumerBuildReports)
            observer.TraceLogger?.LogWarning(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, exception, "{Expression} threw while something else it or its building threw was on its way out", this);
    }

    /// <summary>
    /// Keeps an exception in the place specified where none is kept there, and otherwise reports it as <see cref="ReportsHousekeeping(Exception)"/> does, so that past the first one kept to be thrown, none is lost where anything takes reports (R2-4), nor without a trace in the observer's log where nothing does
    /// </summary>
    private protected void Keep(ref ExceptionDispatchInfo? thrown, Exception exception)
    {
        if (thrown is null)
            thrown = ExceptionDispatchInfo.Capture(exception);
        else
            ReportOrLog(exception);
    }

    /// <summary>
    /// Keeps a captured exception as <see cref="Keep(ref ExceptionDispatchInfo?, Exception)"/> keeps one
    /// </summary>
    void Keep(ref ExceptionDispatchInfo? thrown, ExceptionDispatchInfo captured)
    {
        if (thrown is null)
            thrown = captured;
        else
            ReportOrLog(captured.SourceException);
    }

    /// <summary>
    /// Throws what taking a value, or setting one aside, threw, unless this thread is evaluating or building the node, in which case the first is kept for it to throw once the evaluation has ended and a later one for the node is reported, so that the node never takes it for its own fault
    /// </summary>
    void ThrowOrKeep(ExceptionDispatchInfo thrown)
    {
        if (!IsEvaluatingOnThisThread)
            thrown.Throw();
        var kept = thrownTaking ??= [];
        for (var i = 0; i < kept.Count; ++i)
            if (ReferenceEquals(kept[i].Node, this))
            {
                ReportsHousekeeping(thrown.SourceException);
                return;
            }
        kept.Add((this, thrown));
    }

    /// <summary>
    /// Evaluates, keeping what the evaluation throws and what taking its value throws in the place specified, the first of them where none is there already and reporting each later one, rather than throwing either
    /// </summary>
    void EvaluateKeeping(ref ExceptionDispatchInfo? thrown)
    {
        ExceptionDispatchInfo? evaluationThrew = null;
        try
        {
            Evaluate();
        }
        catch (Exception ex)
        {
            evaluationThrew = ExceptionDispatchInfo.Capture(ex);
        }
        DisposeWaiting();
        TakeKept(ref thrown);
        if (evaluationThrew is not null)
            Keep(ref thrown, evaluationThrew);
    }

    /// <summary>
    /// Holds the node as faulted as <see cref="HoldAsNeverSettled"/> does, keeping what that throws in the place specified rather than throwing it
    /// </summary>
    void HoldAsNeverSettledKeeping(ref ExceptionDispatchInfo? thrown)
    {
        ExceptionDispatchInfo? holdingThrew = null;
        try
        {
            HoldAsNeverSettled();
        }
        catch (Exception ex)
        {
            holdingThrew = ExceptionDispatchInfo.Capture(ex);
        }
        TakeKept(ref thrown);
        if (holdingThrew is not null)
            Keep(ref thrown, holdingThrew);
    }

    /// <summary>
    /// Moves what taking a value threw for this node into the place specified, where none is there already, and forgets it
    /// </summary>
    void TakeKept(ref ExceptionDispatchInfo? thrown)
    {
        if (thrownTaking is not { Count: > 0 } kept)
            return;
        for (var i = 0; i < kept.Count; ++i)
            if (ReferenceEquals(kept[i].Node, this))
            {
                var taken = kept[i].Thrown;
                kept.RemoveAt(i);
                Keep(ref thrown, taken);
                return;
            }
    }

    /// <summary>
    /// Tears the node down now that its last observation has been released, unless another thread is evaluating it, in which case that thread tears it down when it lets go, so that nothing the evaluation attaches to or makes outlives the node and nothing is disposed of twice
    /// </summary>
    /// <remarks>
    /// Waiting for the other thread instead would be simpler, and would deadlock wherever that thread's evaluation, or something it notifies, waits on the thread releasing, as a handler marshalling to a user interface thread which is disposing of an observation does
    /// </remarks>
    private protected void Retire()
    {
        var owner = Environment.CurrentManagedThreadId << ownerShift;
        while (true)
        {
            var state = Volatile.Read(ref evaluating);
            if (state == 0 || (state & ~flags) == owner)
            {
                if (!ExchangeState(state | retired, state))
                    continue;
                TearDown();
                return;
            }
            if (BuildingFor.Current is { } releasing)
                OwedInterrupts.Leaf((this, releasing), static retiring => retiredFor.AddOrUpdate(retiring.Item1, retiring.releasing));
            if (ExchangeState(state | retired | tearDownPending, state))
                return;
        }
    }

    /// <summary>
    /// Releases what the node attached to, observes and made, once and on whichever thread <see cref="Retire"/> leaves it to
    /// </summary>
    private protected abstract void TearDown();

    protected virtual bool GetShouldValueBeDisposed() =>
        false;

    /// <summary>
    /// Determines whether this node is to dispose of the very value specified, which can be disposed of and which it holds, held or sets aside: every value it yields or none, unless it passes some on which something else made
    /// </summary>
    private protected virtual bool IsToBeDisposed(object value) =>
        GetShouldValueBeDisposed();

    /// <summary>
    /// Builds the node while holding its evaluation, so that an announcement reaching it before it is built asks for an evaluation once it is rather than evaluating what is not yet there
    /// </summary>
    internal void Initialize()
    {
        using var reports = new ObserverReports(observer.Engine.Values);
        var owner = Environment.CurrentManagedThreadId << ownerShift;
        Volatile.Write(ref evaluating, owner | initializing);
        var isBuilt = false;
        try
        {
            OnInitialization();
            isBuilt = true;
        }
        finally
        {
            if (!isBuilt)
                AbandonKeepingWhatThrew();
        }
        ExceptionDispatchInfo? thrown = null;
        TakeKept(ref thrown);
        observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionInitialized, "Initialized observation of {Expression}", Expression);
        Relinquish(owner, thrown);
    }

    /// <summary>
    /// Gets what <see cref="ReportsHousekeeping(Exception, ObserverFaultKind, object?)"/> would report through now, other than what keeps the reports of a build under way
    /// </summary>
    public virtual IHousekeepingReporter? HousekeepingReporter
    {
        get
        {
            for (var current = Volatile.Read(ref firstDependent); current is not null; current = current.Next)
                if (!current.IsRemoved && current.Dependent.HousekeepingReporter is { } reporter)
                    return reporter;
            return BuildingFor.Owner;
        }
    }

    /// <summary>
    /// Gets what work this node leaves to be done later reports its faults through: what the node's housekeeping is reported through now, which may have let go of the node by then, or, where there is none yet, the node itself
    /// </summary>
    internal IHousekeepingReporter LastingReporter =>
        HousekeepingReporter ?? this;

    IHousekeepingReporter IHousekeepingReporter.Lasting =>
        LastingReporter;

    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject)
    {
        if (!ReportsHousekeeping(exception, kind, subject))
            ObserverReports.Unclaimed(exception);
    }

    /// <summary>
    /// Reports an exception of housekeeping through the first of this node's dependents, in the order they subscribed, which takes reports, or, where none does, to what the thread is building observations for, and yields whether either took it
    /// </summary>
    public virtual bool ReportsHousekeeping(Exception exception, ObserverFaultKind kind, object? subject)
    {
        for (var current = Volatile.Read(ref firstDependent); current is not null; current = current.Next)
            if (!current.IsRemoved && current.Dependent.ReportsHousekeeping(exception, kind, subject))
                return true;
        if (BuildingFor.Current is not { } building)
            return false;
        building.ReportHousekeeping(exception, kind, subject);
        return true;
    }

    /// <summary>
    /// Tells every dependent the evaluation changed, going past what telling one throws, throwing the first exception once every one has been told and reporting each later one
    /// </summary>
    private protected virtual void NotifyDependentsChanged()
    {
        var current = Volatile.Read(ref firstDependent);
        ExceptionDispatchInfo? thrown = null;
        while (current is not null)
        {
            var following = current.Next;
            if (!current.IsRemoved)
                try
                {
                    current.Dependent.OnDependencyEvaluationChanged(this);
                }
                catch (Exception ex)
                {
                    Keep(ref thrown, ex);
                }
            current = following;
        }
        thrown?.Throw();
    }

    /// <summary>
    /// Tells every dependent the contents of the value changed, going past what telling one throws, throwing the first exception once every one has been told and reporting each later one
    /// </summary>
    private protected virtual void NotifyDependentsOfValueContentsChanged()
    {
        var current = Volatile.Read(ref firstDependent);
        ExceptionDispatchInfo? thrown = null;
        while (current is not null)
        {
            var following = current.Next;
            if (!current.IsRemoved)
                try
                {
                    current.Dependent.OnDependencyValueContentsChanged(this);
                }
                catch (Exception ex)
                {
                    Keep(ref thrown, ex);
                }
            current = following;
        }
        thrown?.Throw();
    }

    internal (Exception? Fault, object? Result) CurrentEvaluation =>
        Decode(Volatile.Read(ref evaluation));

    internal object? CurrentState =>
        Volatile.Read(ref evaluation);

    internal (Exception? Fault, object? Result) Decode(object? state) =>
        state is FaultedEvaluation faulted ? (faulted.Fault, defaultResult) : (null, state);

    protected abstract void OnInitialization();

    /// <summary>
    /// Lets go of an operand and then of this node's subscription to it as the node is torn down, so that what the operand's teardown meets still has this node to report through, and a notification reaching this node meanwhile finds it retired, going past what either throws, the first exception being kept to be thrown once every step of tearing down has run and each later one reported
    /// </summary>
    private protected void ReleaseOperand(ObservableExpression? operand, ObservableExpressionSubscription? subscription, ref ExceptionDispatchInfo? thrown)
    {
        if (operand is null)
            return;
        try
        {
            operand.Release();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        ObservationSeams.ReleasingOperand?.Invoke(operand);
        if (subscription is not null)
            try
            {
                operand.UnsubscribeDependent(subscription);
            }
            catch (Exception ex)
            {
                Keep(ref thrown, ex);
            }
    }

    /// <summary>
    /// Disposes of the value this node holds as it is torn down, where it ought to be, going past what that throws, the first exception being kept to be thrown once every step of tearing down has run and each later one reported
    /// </summary>
    private protected void DisposeValueIfNecessaryAndPossible(ref ExceptionDispatchInfo? thrown)
    {
        try
        {
            DisposeValueIfNecessaryAndPossible();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected void RemovedFromCache() =>
        observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionDisposed, "Disposed observation of {Expression}", Expression);

    /// <summary>
    /// Subscribes a dependent to be told of the node's changes; where observations are shared between threads, the subscription is made visible behind a full fence before the dependent goes on to read the node, so that a change of the node's evaluation made on another thread meanwhile is either told to it or found by its read, since that thread writes the evaluation behind a full fence before it reads the dependents; the fence is needed even where the link is made under a lock whose release fences already, for the link made with no lock where the node has one dependent only
    /// </summary>
    internal ObservableExpressionSubscription SubscribeDependent(IObservableExpressionDependent dependent)
    {
        ArgumentNullException.ThrowIfNull(dependent);
        var subscription = new ObservableExpressionSubscription(dependent);
        if (dependentsAccess is { } access)
            using (ObservedLock.Enter(access, this, LockKind.Access))
                LinkDependent(subscription);
        else
            LinkDependent(subscription);
        if (observer.IsThreadSafe)
            Interlocked.MemoryBarrier();
        return subscription;
    }

    void LinkDependent(ObservableExpressionSubscription subscription)
    {
        subscription.Previous = lastDependent;
        if (lastDependent is null)
            Volatile.Write(ref firstDependent, subscription);
        else
            lastDependent.Next = subscription;
        lastDependent = subscription;
    }

    public override string ToString() =>
        Expression.ToString();

    protected bool TryGetUndeferredResult(out object? result)
    {
        if (Volatile.Read(ref deferringEvaluation) != 0)
        {
            result = null;
            return false;
        }
        result = CurrentEvaluation.Result;
        return true;
    }

    /// <summary>
    /// Gathers the records of the objects which refused a handler of this node or of a node it reads, so that an observation tries again what it is itself attached to rather than the registries being searched for an object (13.3(d)); a node which attaches to nothing and reads no other node gathers nothing
    /// </summary>
    internal virtual void GatherRefused(RefusedRecords gathered)
    {
    }

    /// <summary>
    /// Releases one observation of this node, one release at a time, since the disposal a release ends in ignores a call made while another is under way, and a release ignored is an observation never released
    /// </summary>
    internal virtual void Release()
    {
        if (!observer.IsThreadSafe || dependentsAccess is not { } access)
        {
            Dispose();
            return;
        }
        using (ObservedLock.Enter(access, this, LockKind.Access))
            Dispose();
    }

    /// <summary>
    /// Releases the one observation of a node whose building threw, tearing down what it built, while what building threw is on its way out, which nothing thrown here may take the place of: it is reported, and written to the observer's logger where nothing would tell of it
    /// </summary>
    internal void ReleaseUnbuilt()
    {
        try
        {
            Release();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            ReportOrLog(ex);
        }
    }

    internal void UnsubscribeDependent(ObservableExpressionSubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        if (dependentsAccess is { } access)
            using (ObservedLock.Enter(access, this, LockKind.Access))
                UnlinkDependent(subscription);
        else
            UnlinkDependent(subscription);
    }

    void UnlinkDependent(ObservableExpressionSubscription subscription)
    {
        if (subscription.IsRemoved)
            return;
        subscription.IsRemoved = true;
        if (subscription.Previous is null)
            Volatile.Write(ref firstDependent, subscription.Next);
        else
            subscription.Previous.Next = subscription.Next;
        if (subscription.Next is null)
            lastDependent = subscription.Previous;
        else
            subscription.Next.Previous = subscription.Previous;
        subscription.Previous = null;
    }
}

abstract class ScopedObservableExpression :
    IEvaluationAnnouncer,
    IGathersRefused,
    IHandlerFaultReporter,
    IHousekeepingReporter,
    IObservableExpressionDependent
{
    protected ScopedObservableExpression(ExpressionObserver observer, Expression? expression, ObservableExpression observableExpression, IReadOnlyList<object?>? arguments)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(observableExpression);
        this.arguments = arguments;
        this.observer = observer;
        this.expression = expression;
        this.observableExpression = observableExpression;
        reporter = BuildingFor.Owner;
        if (this.observableExpression.CanChange)
            subscription = this.observableExpression.SubscribeDependent(this);
        EvaluationAnnouncement.TakeFirstEvaluation(observer, observableExpression, ref evaluationState);
    }

    private protected readonly ObservableExpression observableExpression;
    readonly ExpressionObserver observer;
    IReadOnlyList<object?>? arguments;
    EventHandler[]? disposedHandlers;
    EventHandler[]? disposingHandlers;
    int disposed;
    Expression? expression;
    object? evaluationState = EvaluationAnnouncement.Unread;
    bool notificationForced;
    bool notificationPending;
    /// <summary>
    /// The handlers of <see cref="PropertyChanged"/>: nothing, one handler held as itself, or an array of two or more
    /// </summary>
    object? propertyChanged;
    /// <summary>
    /// The handlers of <see cref="PropertyChanging"/>, kept as those of <see cref="PropertyChanged"/> are
    /// </summary>
    object? propertyChanging;
    readonly ObservableExpressionSubscription? subscription;
    /// <summary>
    /// What the observation was built for where a query, or the listener of one, built it, which it reports its housekeeping to, and otherwise nothing, the observation then reporting on its expression observer naming itself
    /// </summary>
    readonly IHousekeepingReporter? reporter;

    private protected (Exception? Fault, object? Result) evaluation
    {
        get
        {
            using var call = OwedInterrupts.MayThrow(this, "a read");
            observer.Owed.TryAgainToRead();
            ObserverReports.Reads(observer.Engine.Values);
            return call.Done(observableExpression.Decode(Volatile.Read(ref evaluationState)));
        }
    }

    internal Expression Expression =>
        expression ??= observableExpression.Expression;

    /// <summary>
    /// Gets the arguments the expression is observed with, made when something asks for it where the observation was given its arguments singly, since one is made per element of a query and nothing within the library reads it
    /// </summary>
    public IReadOnlyList<object?> Arguments
    {
        get
        {
            if (arguments is { } made)
                return made;
            Interlocked.CompareExchange(ref arguments, MakeArguments(), null);
            return arguments!;
        }
    }

    public bool IsDisposed =>
        disposed != 0;

    public IExpressionObserver Observer =>
        observer;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(this, "adding a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.AddToLoneOrSeveral(ref propertyChanged, value);
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(this, "removing a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.RemoveFromLoneOrSeveral(ref propertyChanged, value);
            call.Done();
        }
    }

    public event PropertyChangingEventHandler? PropertyChanging
    {
        add
        {
            using var call = OwedInterrupts.ThrowFree(this, "adding a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.AddToLoneOrSeveral(ref propertyChanging, value);
        }
        remove
        {
            using var call = OwedInterrupts.MayThrow(this, "removing a handler");
            observer.Owed.TryAgainToRead();
            EventHandlers.RemoveFromLoneOrSeveral(ref propertyChanging, value);
            call.Done();
        }
    }

    public event EventHandler? Disposed
    {
        add => EventHandlers.Add(ref disposedHandlers, value);
        remove => EventHandlers.Remove(ref disposedHandlers, value);
    }

    public event EventHandler? Disposing
    {
        add => EventHandlers.Add(ref disposingHandlers, value);
        remove => EventHandlers.Remove(ref disposingHandlers, value);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;
        using var call = OwedInterrupts.ThrowFree(this, "a disposal");
        var e = EventArgs.Empty;
        EventHandlers.Raise(Volatile.Read(ref disposingHandlers), this, e, this);
        try
        {
            using (BuildingFor.Releasing(this))
                observableExpression.Release();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            var (kind, subject) = HousekeepingFaults.RoleOf(ex, ObserverFaultKind.LibraryDefect);
            ReportsHousekeeping(ex, kind, subject);
        }
        ObservationSeams.Releasing?.Invoke(this);
        if (subscription is { } dependency)
            observableExpression.UnsubscribeDependent(dependency);
        EventHandlers.Raise(Volatile.Read(ref disposedHandlers), this, e, this);
        call.Done();
    }

    void IEvaluationAnnouncer.ClearPendingNotification() =>
        Volatile.Write(ref notificationPending, false);

    void IGathersRefused.GatherRefused(RefusedRecords gathered) =>
        observableExpression.GatherRefused(gathered);

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (IsDisposed)
            return;
        if (EvaluationAnnouncement.Enlisted(this, observer.IsThreadSafe, ref notificationPending))
            return;
        RaiseIfEvaluationChanged();
    }

    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency)
    {
        if (IsDisposed)
            return;
        notificationForced = true;
        if (EvaluationAnnouncement.Enlisted(this, observer.IsThreadSafe, ref notificationPending))
            return;
        RaiseIfEvaluationChanged();
    }

    /// <summary>
    /// Gets this observation as what it is to its consumers, which each observation of a type of result is
    /// </summary>
    private protected abstract IObservableExpression Observation { get; }

    public IHousekeepingReporter HousekeepingReporter =>
        reporter ?? this;

    public bool ReportsHousekeeping(Exception exception, ObserverFaultKind kind, object? subject)
    {
        if (reporter is { } building)
            building.ReportHousekeeping(exception, kind, subject);
        else
            observer.Report(exception, kind, subject, Observation);
        return true;
    }

    void IHousekeepingReporter.ReportHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        ReportsHousekeeping(exception, kind, subject);

    void IEvaluationAnnouncer.RaiseEvaluationChanged() =>
        EventHandlers.RaiseLoneOrSeveral(Volatile.Read(ref propertyChanged), this, ObservableExpression.EvaluationPropertyChangedEventArgs, this);

    void IEvaluationAnnouncer.RaiseEvaluationChanging() =>
        EventHandlers.RaiseLoneOrSeveral(Volatile.Read(ref propertyChanging), this, ObservableExpression.EvaluationPropertyChangingEventArgs, this);

    void IHandlerFaultReporter.ReportHandlerFault(Exception exception, Delegate handler)
    {
        if (handler.Target is Query.ObservableQuery query && exception is not ThreadInterruptedException)
            query.ReportTakingFault(exception);
        else
            observer.Report(exception, ObserverFaultKind.ConsumerHandler, handler.Target, Observation);
    }

    void RaiseIfEvaluationChanged() =>
        EvaluationAnnouncement.RaiseIfEvaluationChanged(this, observer, observableExpression, ref evaluationState, ref notificationForced);

    private protected virtual IReadOnlyList<object?> MakeArguments() =>
        [];

    private protected abstract bool ResultEquals(object? x, object? y);

    bool IEvaluationAnnouncer.ResultEquals(object? x, object? y) =>
        ResultEquals(x, y);

    void IEvaluationAnnouncer.RaisePendingNotification()
    {
        if (!IsDisposed)
            RaiseIfEvaluationChanged();
    }

    public override string ToString() =>
        Expression.ToString();
}

class ScopedObservableExpression<TResult>(ExpressionObserver observer, Expression? expression, ObservableExpression observableExpression, IReadOnlyList<object?>? arguments) :
    ScopedObservableExpression(observer, expression, observableExpression, arguments),
    IObservableExpression<TResult>
{
    public (Exception? Fault, TResult Result) Evaluation
    {
        get
        {
            var (fault, result) = evaluation;
            return (fault, (TResult)result!);
        }
    }

    private protected override IObservableExpression Observation =>
        this;

    private protected override bool ResultEquals(object? x, object? y) =>
        AnnouncedResults<TResult>.AreEqual(x, y);
}

class ScopedObservableExpression<TArgument, TResult>(ExpressionObserver observer, Expression? expression, ObservableExpression observableExpression, TArgument argument) :
    ScopedObservableExpression<TResult>(observer, expression, observableExpression, null),
    IObservableExpression<TArgument, TResult>
{
    public TArgument Argument { get; } = argument;

    private protected override IReadOnlyList<object?> MakeArguments() =>
        [Argument];
}

class ScopedObservableExpression<TArgument1, TArgument2, TResult>(ExpressionObserver observer, Expression expression, ObservableExpression observableExpression, TArgument1 argument1, TArgument2 argument2) :
    ScopedObservableExpression<TResult>(observer, expression, observableExpression, null),
    IObservableExpression<TArgument1, TArgument2, TResult>
{
    public TArgument1 Argument1 { get; } = argument1;

    public TArgument2 Argument2 { get; } = argument2;

    private protected override IReadOnlyList<object?> MakeArguments() =>
        [Argument1, Argument2];
}

class ScopedObservableExpression<TArgument1, TArgument2, TArgument3, TResult>(ExpressionObserver observer, Expression expression, ObservableExpression observableExpression, TArgument1 argument1, TArgument2 argument2, TArgument3 argument3) :
    ScopedObservableExpression<TResult>(observer, expression, observableExpression, null),
    IObservableExpression<TArgument1, TArgument2, TArgument3, TResult>
{
    public TArgument1 Argument1 { get; } = argument1;

    public TArgument2 Argument2 { get; } = argument2;

    public TArgument3 Argument3 { get; } = argument3;

    private protected override IReadOnlyList<object?> MakeArguments() =>
        [Argument1, Argument2, Argument3];
}
