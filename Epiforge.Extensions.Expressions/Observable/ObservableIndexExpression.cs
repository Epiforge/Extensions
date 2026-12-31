namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableIndexExpression(ExpressionObserver observer, IndexExpression indexExpression) :
    ObservableExpression(observer, indexExpression),
    IObservableExpressionDependent
{
    ReadOnlyCollection<ObservableExpression>? arguments;
    ObservableExpressionSubscription?[]? argumentSubscriptions;
    /// <summary>
    /// The name by which .NET announces that an indexer changed, which is the indexer's own name followed by empty brackets and not the name alone
    /// </summary>
    string? conventionalIndexerName;
    SourceNotificationAttachment? contentsAttachment;
    SourceNotificationAttachment? propertyAttachment;
    MethodInfo? getMethod;
    FastInvoker? getMethodInvoker;
    PropertyInfo? indexer;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? @object;
    ObservableExpressionSubscription? objectSubscription;
    object? objectResult;

    internal readonly IndexExpression IndexExpression = indexExpression;

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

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
            }
            else if (arguments is { } faultedArguments && FirstFault(faultedArguments) is { } argumentFault)
            {
                Evaluation = (argumentFault, defaultResult);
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
                }
                else
                {
                    var value = getMethodInvoker is { } invoker ? Invoke(invoker, CalledOn(IndexExpression.Object!, objectResult), arguments) : null;
                    Evaluation = (null, value);
                }
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
        }
    }

    private protected override bool IsWhereValuesComeFrom =>
        true;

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
                    if (e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0 && movingCount > 0 && arguments?.Count == 1 && arguments?[0].Evaluation.Result is int index && index >= Math.Min(e.OldStartingIndex, e.NewStartingIndex) && index < Math.Max(e.OldStartingIndex, e.NewStartingIndex) + movingCount)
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
        indexer = IndexExpression.Indexer;
        if (indexer is null)
            throw new NotSupportedException($"{IndexExpression} reads an array as C# doesn't, which the graph doesn't follow");
        getMethod = indexer.GetMethod;
        getMethodInvoker = getMethod?.GetFastInvoker();
        conventionalIndexerName = indexer.Name + "[]";
        @object = observer.GetObservableExpression(IndexExpression.Object!);
        if (@object.CanChange)
            objectSubscription = @object.SubscribeDependent(this);
        var indexedExpressionArguments = IndexExpression.Arguments;
        var subscriptions = new ObservableExpressionSubscription?[indexedExpressionArguments.Count];
        argumentSubscriptions = subscriptions;
        var argumentsList = new List<ObservableExpression>(indexedExpressionArguments.Count);
        arguments = argumentsList.AsReadOnly();
        for (var i = 0; i < indexedExpressionArguments.Count; ++i)
        {
            var indexExpressionArgument = indexedExpressionArguments[i];
            var argument = observer.GetObservableExpression(indexExpressionArgument);
            argumentsList.Add(argument);
            if (argument.CanChange)
                subscriptions[i] = argument.SubscribeDependent(this);
        }
        EvaluateAsOwner();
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
