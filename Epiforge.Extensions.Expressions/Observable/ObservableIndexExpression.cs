namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableIndexExpression(ExpressionObserver observer, IndexExpression indexExpression, bool deferEvaluation) :
    ObservableExpression(observer, indexExpression, deferEvaluation),
    IObservableExpressionDependent
{
    EquatableList<ObservableExpression>? arguments;
    ObservableExpressionSubscription?[]? argumentSubscriptions;
    /// <summary>
    /// The name by which .NET announces that an indexer changed, which is the indexer's own name followed by empty brackets and not the name alone
    /// </summary>
    string? conventionalIndexerName;
    SourceNotificationAttachment? contentsAttachment;
    SourceNotificationAttachment? propertyAttachment;
    readonly bool couldHandBack = MadeInstance.CouldHandBack(indexExpression);
    MethodInfo? getMethod;
    FastInvoker? getMethodInvoker;
    PropertyInfo? indexer;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? @object;
    ObservableExpressionSubscription? objectSubscription;
    object? objectResult;

    internal readonly IndexExpression IndexExpression = indexExpression;

    protected override bool DisposeCore()
    {
        var removedFromCache = observer.ExpressionDisposed(this);
        if (removedFromCache)
            Retire();
        return removedFromCache;
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        @object?.GatherRefused(gathered);
        if (arguments is { } operands)
            foreach (var operand in operands)
                operand?.GatherRefused(gathered);
        gathered.Gather(Volatile.Read(ref propertyAttachment));
        gathered.Gather(Volatile.Read(ref contentsAttachment));
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        try
        {
            UnsubscribeFromObjectValueNotifications();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        ReleaseOperand(@object, objectSubscription, ref thrown);
        if (arguments is { } nonNullArguments)
            for (int i = 0, ii = nonNullArguments.Count; i < ii; ++i)
                ReleaseOperand(nonNullArguments[i], argumentSubscriptions?[i], ref thrown);
        RemovedFromCache();
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        try
        {
            var (objectFault, objectResult) = @object?.Evaluation ?? (null, null);
            if (objectFault is not null)
            {
                Evaluation = (objectFault, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, objectFault, "{IndexExpression} object expression faulted: {Fault}", IndexExpression, objectFault);
            }
            else if (arguments is { } faultedArguments && FirstFault(faultedArguments) is { } argumentFault)
            {
                Evaluation = (argumentFault, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, argumentFault, "{IndexExpression} argument expression faulted: {Fault}", IndexExpression, argumentFault);
            }
            else
            {
                if (!ReferenceEquals(objectResult, this.objectResult))
                {
                    UnsubscribeFromObjectValueNotifications();
                    this.objectResult = objectResult;
                    SubscribeToObjectValueNotifications();
                }
                if (getMethod is { IsStatic: false } && this.objectResult is null)
                {
                    var nullReference = new NullReferenceException();
                    Evaluation = (nullReference, defaultResult);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, nullReference, "{IndexExpression} object was null: {Fault}", IndexExpression, nullReference);
                }
                else
                {
                    var value = getMethodInvoker is { } invoker ? arguments is { } evaluatedArguments ? couldHandBack ? InvokeHandingBack(invoker, this.objectResult, evaluatedArguments) : InvokeWithEach(invoker, this.objectResult, evaluatedArguments) : invoker.Invoke(this.objectResult) : null;
                    Evaluation = (null, value);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{IndexExpression} evaluated: {Value}", IndexExpression, value);
                }
            }
        }
        catch (Exception ex)
        {
            Evaluation = (SourceIdentityException.Unwrap(ex), defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{IndexExpression} faulted: {Fault}", IndexExpression, ex);
        }
    }

    protected override bool GetShouldValueBeDisposed() =>
        getMethod is not null && observer.IsMethodReturnValueDisposed(getMethod);

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce();

    [SuppressMessage("Code Analysis", "CA1502: Avoid excessive complexity")]
    void ObjectValueCollectionChanged(object? sender, EventArgs eventArgs)
    {
        var e = (NotifyCollectionChangedEventArgs)eventArgs;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                {
                    if (e.NewStartingIndex >= 0 && (e.NewItems?.Count ?? 0) > 0 && arguments?.Count == 1 && arguments?[0].Evaluation.Result is int index && e.NewStartingIndex <= index)
                        EvaluateOnce(true);
                }
                break;
            case NotifyCollectionChangedAction.Move:
                {
                    var movingCount = Math.Max(e.OldItems?.Count ?? 0, e.NewItems?.Count ?? 0);
                    if (e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0 && movingCount > 0 && arguments?.Count == 1 && arguments?[0].Evaluation.Result is int index && (index >= e.OldStartingIndex && index < e.OldStartingIndex + movingCount || index >= e.NewStartingIndex && index < e.NewStartingIndex + movingCount))
                        EvaluateOnce(true);
                }
                break;
            case NotifyCollectionChangedAction.Remove:
                {
                    if (e.OldStartingIndex >= 0 && (e.OldItems?.Count ?? 0) > 0 && arguments?.Count == 1 && arguments?[0].Evaluation.Result is int index && e.OldStartingIndex <= index)
                        EvaluateOnce(true);
                }
                break;
            case NotifyCollectionChangedAction.Replace:
                {
                    if (arguments?.Count == 1 && arguments?[0].Evaluation.Result is int index)
                    {
                        var oldCount = e.OldItems?.Count ?? 0;
                        var newCount = e.NewItems?.Count ?? 0;
                        if (oldCount != newCount && (e.OldStartingIndex >= 0 || e.NewStartingIndex >= 0) && index >= Math.Min(Math.Max(e.OldStartingIndex, 0), Math.Max(e.NewStartingIndex, 0)) || e.OldStartingIndex >= 0 && index >= e.OldStartingIndex && index < e.OldStartingIndex + oldCount || e.NewStartingIndex >= 0 && index >= e.NewStartingIndex && index < e.NewStartingIndex + newCount)
                            EvaluateOnce(true);
                    }
                }
                break;
            case NotifyCollectionChangedAction.Reset:
                EvaluateOnce(true);
                break;
        }
    }

    void ObjectValueDictionaryChanged(object? sender, EventArgs eventArgs)
    {
        var e = (NotifyDictionaryChangedEventArgs<object?, object?>)eventArgs;
        if (e.Action == NotifyDictionaryChangedAction.Reset)
            EvaluateOnce(true);
        else if (arguments is { Count: 1 } indexArguments && indexArguments[0].Evaluation.Result is { } key)
        {
            var newItems = e.NewItems;
            for (int i = 0, ii = newItems.Count; i < ii; ++i)
                if (key.Equals(newItems[i].Key))
                {
                    EvaluateOnce(true);
                    return;
                }
            var oldItems = e.OldItems;
            for (int i = 0, ii = oldItems.Count; i < ii; ++i)
                if (key.Equals(oldItems[i].Key))
                {
                    EvaluateOnce(true);
                    return;
                }
        }
    }

    void ObjectValuePropertyChanged(object? sender, EventArgs eventArgs)
    {
        var e = (PropertyChangedEventArgs)eventArgs;
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == indexer?.Name || e.PropertyName == conventionalIndexerName)
            EvaluateOnce(true);
    }

    protected override void OnInitialization()
    {
        var argumentsList = new List<ObservableExpression>();
        try
        {
            indexer = IndexExpression.Indexer;
            getMethod = indexer!.GetMethod;
            getMethodInvoker = getMethod?.GetFastInvoker();
            conventionalIndexerName = indexer.Name + "[]";
            @object = observer.GetObservableExpression(IndexExpression.Object!, IsDeferringEvaluation);
            if (@object.CanChange)
                objectSubscription = @object.SubscribeDependent(this);
            var indexedExpressionArguments = IndexExpression.Arguments;
            var subscriptions = new ObservableExpressionSubscription?[indexedExpressionArguments.Count];
            argumentSubscriptions = subscriptions;
            for (var i = 0; i < indexedExpressionArguments.Count; ++i)
            {
                var indexExpressionArgument = indexedExpressionArguments[i];
                var argument = observer.GetObservableExpression(indexExpressionArgument, IsDeferringEvaluation);
                if (argument.CanChange)
                    subscriptions[i] = argument.SubscribeDependent(this);
                argumentsList.Add(argument);
            }
            arguments = new EquatableList<ObservableExpression>(argumentsList);
            EvaluateIfNotDeferred();
        }
        catch (Exception ex)
        {
            ExceptionDispatchInfo? thrown = ExceptionDispatchInfo.Capture(ex);
            DisposeValueIfNecessaryAndPossible();
            UnsubscribeFromObjectValueNotifications();
            ReleaseOperand(@object, objectSubscription, ref thrown);
            for (int i = 0, ii = argumentsList.Count; i < ii; ++i)
                ReleaseOperand(argumentsList[i], argumentSubscriptions?[i], ref thrown);
            thrown?.Throw();
        }
    }

    void SubscribeToObjectValueNotifications()
    {
        if (objectResult is INotifyDictionaryChanged)
            contentsAttachment = observer.SourceNotifications.Attach(objectResult, SourceNotificationKind.DictionaryChanged, ObjectValueDictionaryChanged, this);
        else if (objectResult is INotifyCollectionChanged)
            contentsAttachment = observer.SourceNotifications.Attach(objectResult, SourceNotificationKind.CollectionChanged, ObjectValueCollectionChanged, this);
        if (objectResult is INotifyPropertyChanged)
            propertyAttachment = observer.SourceNotifications.Attach(objectResult, SourceNotificationKind.PropertyChanged, ObjectValuePropertyChanged, this);
    }

    void UnsubscribeFromObjectValueNotifications()
    {
        var contents = contentsAttachment;
        contentsAttachment = null;
        var property = propertyAttachment;
        propertyAttachment = null;
        try
        {
            observer.SourceNotifications.Detach(contents);
        }
        finally
        {
            observer.SourceNotifications.Detach(property);
        }
    }
}
