namespace Epiforge.Extensions.Expressions.Observable;

abstract class ObservableExpression :
    PlainSyncDisposable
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

    static readonly ConcurrentDictionary<Type, object?> sharedDefaults = new();

    /// <summary>
    /// Yields the default value of a type, which for a value type is a box shared by every node of that type, since a default is never mutated and is only ever compared by value; a null entry means the type is not one for which a box may be shared, in which case a fresh one is made, and a type whose default is itself null costs nothing to make again
    /// </summary>
    static object? DefaultResult(Type type) =>
        type.IsValueType && sharedDefaults.GetOrAdd(type, SharedDefaultsValueFactory) is { } shared ? shared : type.FastDefault();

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

    /// <summary>
    /// Yields what a member of an operand's value is called on, which is a copy of a structure, as in C#, unless that stands in a field or an array
    /// </summary>
    private protected static object? CalledOn(Expression operand, object? value) =>
        operand.Type.IsValueType && !IsVariable(operand) ? RuntimeHelpers.GetObjectValue(value) : value;

    /// <summary>
    /// Yields what is listened to for changes inside a value: the value or, of a delegate, what it is called on
    /// </summary>
    private protected static object? WhatChangesInside(object? value) =>
        value is Delegate { Target: { } target } ? target : value;

    static bool IsVariable(Expression expression) =>
        expression switch
        {
            BinaryExpression { NodeType: ExpressionType.ArrayIndex } => true,
            MemberExpression { Member: FieldInfo { IsInitOnly: false } } field => field.Expression is not { Type.IsValueType: true } holder || IsVariable(holder),
            _ => false
        };

    static object? SharedDefaultsValueFactory(Type type) =>
        !ExpressionObserverOptions.IsDisposable(type) ? type.FastDefault() : null;

    protected ObservableExpression(ExpressionObserver observer, Expression expression)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(expression);
        this.observer = observer;
        Expression = expression;
        defaultResult = DefaultResult(expression.Type);
        evaluation = defaultResult;
    }

    readonly object contentsAccess = new();
    SourceNotificationAttachment? contentsAttachment;
    int contentsReaders;
    object? contentsSource;
    protected readonly object? defaultResult;
    /// <summary>
    /// The thread evaluating or building this node, shifted clear of five flags: that an evaluation was asked for while it did, that it is building rather than evaluating, that the node's last observation has been released, that the thread evaluating is to tear the node down when it lets go, and that the thread evaluating asked for one more evaluation itself
    /// </summary>
    int evaluating;
    /// <summary>
    /// Serializes changes to the dependents
    /// </summary>
#if IS_NET_9_0_OR_GREATER
    readonly Lock dependentsAccess = new();
#else
    readonly object dependentsAccess = new();
#endif
    ObservableExpressionSubscription? firstDependent;
    ObservableExpressionSubscription? lastDependent;
    /// <summary>
    /// What the node evaluated to, held as one reference so that a thread reading it while another writes it reads one evaluation or the other and never a fault from one with a result from the other: the result itself, or the fault wrapped; where observations are shared between threads and the node keeps a list of dependents, a new evaluation is written by an exchange, a full fence, so that the write is visible before the list is read to tell the dependents of it, as a dependent subscribing on another thread reads the node only behind a full fence after subscribing, and one of the two then sees the other
    /// </summary>
    object? evaluation;
    protected readonly ExpressionObserver observer;
    SourceNotificationAttachment? wholeAttachment;

    /// <summary>
    /// What taking a value threw, by telling a dependent, disposing of the value replaced or disposing of a value set aside, for each node this thread is evaluating or building, kept for it to throw once the evaluation has ended; made only once something throws, so that a node costs nothing for it
    /// </summary>
    [ThreadStatic]
    static List<(ObservableExpression Node, ExceptionDispatchInfo Thrown)>? thrownTaking;

    /// <summary>
    /// Is set once the observer has cached this node, which it does only once the node is built, so that a node built while another thread cached one for the same expression, and released for it, leaves that one in the cache
    /// </summary>
    internal bool IsCached;
    /// <summary>
    /// Whether what the node changed to last equals what it held before by its type's own word, so that whatever was made from that may stay
    /// </summary>
    internal bool IsMerelyEqual;
    /// <summary>
    /// What the node says changed inside its value, for the dependent being told, since telling one may have the node say something else in between
    /// </summary>
    internal Inside LastInside;
    bool? isOrigin;
    bool? mayEnd;
    internal int Observations;
    /// <summary>
    /// The nodes this one hears, each as often as it does
    /// </summary>
    readonly List<ObservableExpression> operands = [];
    public ObservableExpression? Hearer =>
        this;

    /// <summary>
    /// What the node reads and which refused to be heard as it asked, which only the registry touches, holding its lock
    /// </summary>
    internal List<SourceNotificationOwner>? Refused;
    /// <summary>
    /// What the node holds, if keys which were made with it hold it as well
    /// </summary>
    Shared? passed;

    internal ExpressionObserver Observer =>
        observer;

    internal virtual bool CanChange =>
        true;

    internal Expression Expression { get; }

    public (Exception? Fault, object? Result) Evaluation
    {
        get => CurrentEvaluation;
        protected set
        {
            var (currentFault, currentResult) = CurrentEvaluation;
            var isChanged = !AlikeFaults.Are(currentFault, value.Fault) || IsFirstMade(currentResult, value.Result);
            if (!isChanged)
                try
                {
                    isChanged = !Alike.Are(currentResult, value.Result) && !(value.Result is (IDisposable or IAsyncDisposable) && GetShouldValueBeDisposed() && currentResult?.GetType() == value.Result.GetType() && FastEqualityComparer.Get(value.Result.GetType()).Equals(currentResult, value.Result));
                }
                catch
                {
                    SetAside(value.Result);
                    throw;
                }
            if (isChanged)
            {
                IsMerelyEqual = currentFault is null && value.Fault is null && Equal(currentResult, value.Result);
                var newEvaluation = value.Fault is { } fault ? new FaultedEvaluation(fault) : value.Result;
                Interlocked.Exchange(ref evaluation, newEvaluation);
                HearContents(0);
                Took(currentResult);
            }
            else
                SetAside(value.Result);
        }
    }

    /// <summary>
    /// Whether two values are equal by their type's own word or, where a query may dispose of what they hold, by what they are made of; a comparison which throws tells them apart
    /// </summary>
    bool Equal(object? x, object? y)
    {
        try
        {
            return (mayEnd ??= EndingFinder.IsIn(Expression, observer.Options)) ? Alike.Stays(x, y) : x is not null && y is not null && x.GetType() == y.GetType() && FastEqualityComparer.Get(x.GetType()).Equals(x, y);
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            return false;
        }
    }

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
    /// Determines whether a value which can be disposed of takes the place of the default of its type, which nothing made, so that the node holds it however the two compare
    /// </summary>
    bool IsFirstMade(object? current, object? made) =>
        made is ValueType and (IDisposable or IAsyncDisposable) && ReferenceEquals(current, defaultResult) && !ReferenceEquals(made, defaultResult);

    /// <summary>
    /// Determines whether a value can be disposed of and ought to be, asking the cheaper question first, since most values cannot be disposed of and asking whether one ought to be takes lookups; the default of its type, which the node holds while it has made nothing, never is
    /// </summary>
    bool IsToBeDisposedWhereMade([NotNullWhen(true)] object? value) =>
        value is IDisposable or IAsyncDisposable && !ReferenceEquals(value, defaultResult) && IsToBeDisposed(value);

    /// <summary>
    /// Disposes of a value this node no longer holds where it can be disposed of and ought to be
    /// </summary>
    void DisposeIfNecessaryAndPossible(object? value)
    {
        if (IsToBeDisposedWhereMade(value))
            observer.Discard(value);
    }

    protected void DisposeValueIfNecessaryAndPossible()
    {
        if (CurrentEvaluation.Result is var value && IsToBeDisposedWhereMade(value))
            LetGo(value);
    }

    /// <summary>
    /// Disposes of what the node held, unless a key still holds it, which then does that
    /// </summary>
    void LetGo(object? value)
    {
        var held = passed;
        passed = null;
        if (held is null || --held.Holders == 0)
            observer.Discard(value);
    }

    /// <summary>
    /// Has a key hold what the node made as well, since the node may be gone before it
    /// </summary>
    internal void Pass(List<Shared> to)
    {
        if (CurrentEvaluation.Result is not { } value || !IsToBeDisposedWhereMade(value))
            return;
        passed ??= new(value, null);
        ++passed.Holders;
        to.Add(passed);
    }

    protected virtual void Evaluate()
    {
    }

    /// <summary>
    /// Evaluates unless this observation is already evaluating or being built, declining when that is on this thread and leaving it to evaluate once more when that is on another
    /// </summary>
    /// <remarks>
    /// An evaluation in progress on this thread has not yet finished reading what it depends on, so it will read what the announcement was telling it, which is what makes declining safe rather than a dropped notification; a source announcing during the evaluation which reads it is the exception, and asks to be read again instead. An evaluation in progress on another thread may already have read what changed, so a request from elsewhere is never declined: the thread evaluating evaluates again once it has finished, and before it lets go, so the last evaluation always begins after the last change it was told of. An evaluation another request has already asked for may be about to begin, having been asked for before this change was made, so where observations are shared between threads a request from another thread which finds one asked for looks again behind a full fence, as the thread evaluating takes the request up behind one of its own before it reads anything; either the request is seen taken up and is made again, or the evaluation it leaves standing reads what this change wrote. A node being built is treated the same way, so that nothing evaluates a node another thread has not finished building
    /// </remarks>
    private protected void EvaluateOnce() =>
        EvaluateOnce(false);

    private protected void EvaluateOnce(bool rerunOnReentry)
    {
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
    /// Replaces the evaluation state with the specified value if it is the specified comparand
    /// </summary>
    bool ExchangeState(int value, int comparand) =>
        Interlocked.CompareExchange(ref evaluating, value, comparand) == comparand;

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
            ReportHousekeeping(kept.SourceException);
        try
        {
            Abandon();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            ReportHousekeeping(ex);
        }
    }

    /// <summary>
    /// Evaluates for the node itself rather than for something announcing to it, which while the node is being built on this thread means evaluating now
    /// </summary>
    protected void EvaluateAsOwner()
    {
        if ((Volatile.Read(ref evaluating) & ~(evaluationRequested | askedByOwner)) == (Environment.CurrentManagedThreadId << ownerShift | initializing))
            Evaluate();
        else
            EvaluateOnce();
    }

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
        try
        {
            TearDown();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
    }

    /// <summary>
    /// Holds the node as faulted because what it reads announced a change every time it was read, so that its evaluation never settled
    /// </summary>
    void HoldAsNeverSettled()
    {
        var described = this;
        var fault = new InvalidOperationException($"Something {described} reads announced a change to a member it read during every evaluation, so its evaluation never settled");
        Evaluation = (fault, defaultResult);
    }

    /// <summary>
    /// Tells the dependents the node took a new value and disposes of the value it replaced, going past what either throws; where this thread is evaluating or building the node, the first exception is kept for it to throw once the evaluation has ended, so that the node never takes it for its own fault and the new value stays, and otherwise it is thrown at once; the value replaced is disposed of once no query can hold it, and where it is to be, is retiring from before the dependents are told until then, so that whoever compares it with the one taken takes that one, however the two compare
    /// </summary>
    void Took(object? replaced)
    {
        ExceptionDispatchInfo? thrown = null;
        var isLetGoOf = IsToBeDisposedWhereMade(replaced);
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
            if (isLetGoOf)
                LetGo(replaced);
        }
        catch (Exception ex)
        {
            ReportHousekeeping(ex);
        }
        if (thrown is not null)
            ThrowOrKeep(thrown);
    }

    /// <summary>
    /// Disposes of a value made which this node never comes to hold, since it equals the one the node holds, or since the consumer's code threw as it was initialized or compared, where the node disposes of its values, also if a method handed out the very one the node holds, since each call is answered by a disposal; what that throws is thrown or kept as <see cref="Took"/> throws or keeps it
    /// </summary>
    private protected void SetAside(object? made)
    {
        if (made is not (IDisposable or IAsyncDisposable))
            return;
        try
        {
            DisposeIfNecessaryAndPossible(made);
        }
        catch (Exception ex)
        {
            ReportHousekeeping(ex);
        }
    }

    /// <summary>
    /// Reports what the consumer's housekeeping code threw for this node
    /// </summary>
    internal void ReportHousekeeping(Exception exception) =>
        observer.Report(exception, ObserverFaultKind.ValueDisposal, Expression);

    /// <summary>
    /// Keeps an exception in the place specified where none is kept there, and otherwise reports it as <see cref="ReportHousekeeping(Exception)"/> does, so that past the first one kept to be thrown, none is lost where anything takes reports, nor without a trace in the observer's log where nothing does
    /// </summary>
    private protected void Keep(ref ExceptionDispatchInfo? thrown, Exception exception)
    {
        if (thrown is null)
            thrown = ExceptionDispatchInfo.Capture(exception);
        else
            ReportHousekeeping(exception);
    }

    /// <summary>
    /// Keeps a captured exception as <see cref="Keep(ref ExceptionDispatchInfo?, Exception)"/> keeps one
    /// </summary>
    void Keep(ref ExceptionDispatchInfo? thrown, ExceptionDispatchInfo captured)
    {
        if (thrown is null)
            thrown = captured;
        else
            ReportHousekeeping(captured.SourceException);
    }

    /// <summary>
    /// Throws what taking a value, or setting one aside, threw, unless this thread is evaluating or building the node, in which case the first is kept for it to throw once the evaluation has ended and a later one for the node is reported, so that the node never takes it for its own fault
    /// </summary>
    private protected void ThrowOrKeep(ExceptionDispatchInfo thrown)
    {
        if (!IsEvaluatingOnThisThread)
            thrown.Throw();
        var kept = thrownTaking ??= [];
        for (var i = 0; i < kept.Count; ++i)
            if (ReferenceEquals(kept[i].Node, this))
            {
                ReportHousekeeping(thrown.SourceException);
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
    /// Tears the node down now that its last observation has been released, unless it is being evaluated, in which case whichever thread does that tears it down when it lets go, so that nothing the evaluation attaches to or makes outlives the node and nothing is disposed of twice
    /// </summary>
    /// <remarks>
    /// Waiting for the other thread instead would be simpler, and would deadlock wherever that thread's evaluation, or something it notifies, waits on the thread releasing, as a handler marshalling to a user interface thread which is disposing of an observation does
    /// </remarks>
    private protected void Retire()
    {
        while (true)
        {
            var state = Volatile.Read(ref evaluating);
            if (state == 0)
            {
                if (!ExchangeState(state | retired, state))
                    continue;
                TearDown();
                return;
            }
            if (ExchangeState(state | retired | tearDownPending, state))
                return;
        }
    }

    /// <summary>
    /// Retires this node where its last observation was released, and yields whether it was
    /// </summary>
    private protected bool RetiredWhere(bool isLastReleased)
    {
        if (isLastReleased)
            Retire();
        return isLastReleased;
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
        Relinquish(owner, thrown);
    }

    /// <summary>
    /// Tells every dependent the evaluation changed, going past what telling one throws, throwing the first exception once every one has been told and reporting each later one
    /// </summary>
    void NotifyDependentsChanged()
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
    /// Evaluates, and says that the contents of its value changed where that is a view of what changed, such as the keys of a dictionary
    /// </summary>
    /// <param name="isView">Whether the value is such a view if it is the same as before</param>
    /// <param name="inside">What changed inside the value then</param>
    private protected void EvaluateForContents(bool isView, Inside inside)
    {
        var before = CurrentEvaluation.Result;
        EvaluateOnce();
        if (isView && ReferenceEquals(before, CurrentEvaluation.Result))
            NotifyDependentsOfValueContentsChanged(inside);
    }

    /// <summary>
    /// Passes on that the contents of an operand's value changed where this node yields that very value, and otherwise evaluates
    /// </summary>
    private protected void PassOnContentsOf(ObservableExpression operand)
    {
        if (CurrentEvaluation.Result is { } result && ReferenceEquals(result, operand.CurrentEvaluation.Result))
            NotifyDependentsOfValueContentsChanged(operand.LastInside);
        else
            EvaluateOnce();
    }

    /// <summary>
    /// Tells every dependent the contents of the value changed, going past what telling one throws, throwing the first exception once every one has been told and reporting each later one
    /// </summary>
    /// <param name="inside">What changed inside the value</param>
    private protected void NotifyDependentsOfValueContentsChanged(Inside inside)
    {
        IsMerelyEqual = false;
        var current = Volatile.Read(ref firstDependent);
        ExceptionDispatchInfo? thrown = null;
        while (current is not null)
        {
            var following = current.Next;
            if (!current.IsRemoved)
                try
                {
                    LastInside = inside;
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

    /// <summary>
    /// Subscribes a dependent to be told of the node's changes; where observations are shared between threads, the subscription is made visible behind a full fence before the dependent goes on to read the node, so that a change of the node's evaluation made on another thread meanwhile is either told to it or found by its read, since that thread writes the evaluation behind a full fence before it reads the dependents
    /// </summary>
    internal ObservableExpressionSubscription SubscribeDependent(IObservableExpressionDependent dependent, bool readsContents = true)
    {
        ArgumentNullException.ThrowIfNull(dependent);
        var subscription = new ObservableExpressionSubscription(dependent, readsContents);
        lock (dependentsAccess)
            LinkDependent(subscription);
        if (dependent.Hearer is { } above)
            lock (above.operands)
                above.operands.Add(this);
        Interlocked.MemoryBarrier();
        if (readsContents)
            HearContents(1);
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

    /// <summary>
    /// Releases one observation of this node, one release at a time, since the disposal a release ends in ignores a call made while another is under way, and a release ignored is an observation never released
    /// </summary>
    internal void Release()
    {
        lock (dependentsAccess)
            Dispose();
    }

    /// <summary>
    /// Releases the one observation of a node whose building threw, tearing down what it built, while what building threw is on its way out, which nothing thrown here may take the place of: it is reported
    /// </summary>
    internal void ReleaseUnbuilt()
    {
        try
        {
            Release();
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            ReportHousekeeping(ex);
        }
    }

    internal void UnsubscribeDependent(ObservableExpressionSubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        lock (dependentsAccess)
            UnlinkDependent(subscription);
        if (subscription.Dependent.Hearer is { } above)
            lock (above.operands)
                above.operands.Remove(this);
        if (subscription.ReadsContents)
            HearContents(-1);
    }

    /// <summary>
    /// Yields this node and all beneath it which it hears, each once
    /// </summary>
    internal HashSet<ObservableExpression> WithOperands()
    {
        var nodes = new HashSet<ObservableExpression> { this };
        var toVisit = new Stack<ObservableExpression>(nodes);
        while (toVisit.TryPop(out var node))
            lock (node.operands)
                foreach (var operand in node.operands)
                    if (nodes.Add(operand))
                        toVisit.Push(operand);
        return nodes;
    }

    /// <summary>
    /// Whether the node is where a value comes from, rather than one which passes on what an operand yields or makes something of it
    /// </summary>
    private protected virtual bool IsWhereValuesComeFrom =>
        false;

    /// <summary>
    /// Hears what changes inside the value the node holds for as long as a dependent may read it: what is in a collection, or all of an object at once
    /// </summary>
    /// <param name="more">How many more dependents may read it</param>
    private protected void HearContents(int more)
    {
        if (!IsWhereValuesComeFrom)
            return;
        SourceNotificationOwner? askedForContents = null, askedForWhole = null;
        lock (contentsAccess)
        {
            contentsReaders += more;
            var source = contentsReaders > 0 ? WhatChangesInside(CurrentEvaluation.Result) : null;
            if (ReferenceEquals(source, contentsSource))
                return;
            contentsSource = source;
            observer.SourceNotifications.Detach(contentsAttachment);
            observer.SourceNotifications.Detach(wholeAttachment);
            contentsAttachment = source switch
            {
                INotifyCollectionChanged => observer.SourceNotifications.Attach(source, SourceNotificationKind.CollectionChanged, ContentsChanged, this, out askedForContents),
                INotifyDictionaryChanged => observer.SourceNotifications.Attach(source, SourceNotificationKind.DictionaryChanged, ContentsChanged, this, out askedForContents),
                _ => null
            };
            wholeAttachment = source is INotifyPropertyChanged ? observer.SourceNotifications.Attach(source, SourceNotificationKind.PropertyChanged, WholeChanged, this, out askedForWhole) : null;
        }
        if (more < 0)
            return;
        askedForContents?.CatchUp();
        askedForWhole?.CatchUp();
    }

    void ContentsChanged(object? sender, EventArgs e) =>
        NotifyDependentsOfValueContentsChanged(IsOrigin ? Inside.Origin : Inside.Contents);

    void WholeChanged(object? sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(((PropertyChangedEventArgs)e).PropertyName))
            NotifyDependentsOfValueContentsChanged(Inside.Anything);
    }

    /// <summary>
    /// Whether the value is something of which nobody can announce that it is another: what was captured, the element, a query the lambda makes, and an entry of an array or a part of a structure which is such a thing
    /// </summary>
    bool IsOrigin =>
        isOrigin ??= YieldsOrigin(Expression);

    bool YieldsOrigin(Expression node) =>
        Origins.Of(node) is var whole && (Origins.IsCaptured(whole) || Origins.IsQuery(whole) && observer.Options.IsDisposedOf(whole) || whole is NewArrayExpression { Expressions: var entries } && entries.Any(YieldsOrigin));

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
