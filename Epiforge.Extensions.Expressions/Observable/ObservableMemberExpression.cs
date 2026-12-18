namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableMemberExpression(ExpressionObserver observer, MemberExpression memberExpression, bool deferEvaluation) :
    ObservableExpression(observer, memberExpression, deferEvaluation),
    IObservableExpressionDependent
{
    SourceNotificationAttachment? contentsAttachment;
    readonly bool couldHandBack = MadeInstance.CouldHandBack(memberExpression);
    bool doNotListenForPropertyChanges;
    FieldInfo? field;
    MethodInfo? getMethod;
    FastInvoker? getMethodInvoker;
    bool isFieldOfCompilerGeneratedType;
    MemberInfo? member;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? observableExpression;
    object? observableExpressionResult;
    ObservableExpressionSubscription? observableExpressionSubscription;
    SourceNotificationAttachment? propertyAttachment;

    internal readonly MemberExpression MemberExpression = memberExpression;

    protected override bool DisposeCore()
    {
        var removedFromCache = observer.ExpressionDisposed(this);
        if (removedFromCache)
            Retire();
        return removedFromCache;
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        observableExpression?.GatherRefused(gathered);
        gathered.Gather(Volatile.Read(ref propertyAttachment));
        gathered.Gather(Volatile.Read(ref contentsAttachment));
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        try
        {
            if (getMethod is not null)
                UnsubscribeFromExpressionValueNotifications();
            else if (field is not null)
                UnsubscribeFromValueNotifications();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        ReleaseOperand(observableExpression, observableExpressionSubscription, ref thrown);
        RemovedFromCache();
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        try
        {
            var (observableExpressionFault, observableExpressionResult) = observableExpression?.Evaluation ?? (null, null);
            if (observableExpressionFault is not null)
            {
                Evaluation = (observableExpressionFault, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, observableExpressionFault, "{MemberExpression} faulted: {Fault}", MemberExpression, observableExpressionFault);
            }
            else if (getMethod is not null)
            {
                if (observableExpressionResult != this.observableExpressionResult)
                {
                    UnsubscribeFromExpressionValueNotifications();
                    this.observableExpressionResult = observableExpressionResult;
                    SubscribeToExpressionValueNotifications();
                }
                if (!getMethod.IsStatic && observableExpressionResult is null)
                {
                    var nullReference = new NullReferenceException();
                    Evaluation = (nullReference, defaultResult);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, nullReference, "{MemberExpression} object was null: {Fault}", MemberExpression, nullReference);
                }
                else
                {
                    var value = getMethodInvoker!.Invoke(observableExpressionResult);
                    if (couldHandBack)
                        value = MadeInstance.HandedBack(value, observableExpressionResult);
                    Evaluation = (null, value);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{MemberExpression} evaluated: {Value}", MemberExpression, value);
                }
            }
            else if (field is { IsStatic: false } && observableExpressionResult is null)
            {
                var nullReference = new NullReferenceException();
                Evaluation = (nullReference, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, nullReference, "{MemberExpression} object was null: {Fault}", MemberExpression, nullReference);
            }
            else if (field is not null)
            {
                var previousValue = Evaluation.Result;
                var value = field.GetValue(observableExpressionResult);
                if (!ReferenceEquals(previousValue, value))
                {
                    UnsubscribeFromValueNotifications();
                    Evaluation = (null, value);
                    observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{MemberExpression} evaluated: {Value}", MemberExpression, value);
                    SubscribeToValueNotifications();
                }
            }
        }
        catch (Exception ex)
        {
            Evaluation = (SourceIdentityException.Unwrap(ex), defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{MemberExpression} faulted: {Fault}", MemberExpression, ex);
        }
    }

    protected override bool GetShouldValueBeDisposed() =>
        getMethod is not null && observer.IsMethodReturnValueDisposed(getMethod);

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce();

    void ObservableExpressionValuePropertyChanged(object? sender, EventArgs eventArgs)
    {
        var e = (PropertyChangedEventArgs)eventArgs;
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == member?.Name)
            EvaluateOnce(true);
    }

    /// <summary>
    /// Reads the member as the operand it is in is first evaluated: a fixed member read in a branch not yet taken is read, and what it reads through attached to, when the branch is first reached, which is when direct subscription reads it too
    /// </summary>
    protected override void OnInitialization()
    {
        try
        {
            if (MemberExpression.Expression is { } memberExpressionExpression)
            {
                observableExpression = observer.GetObservableExpression(memberExpressionExpression, IsDeferringEvaluation);
                if (observableExpression.CanChange)
                    observableExpressionSubscription = observableExpression.SubscribeDependent(this);
            }
            member = MemberExpression.Member;
            switch (member)
            {
                case FieldInfo field:
                    this.field = field;
                    isFieldOfCompilerGeneratedType = MemberExpression.Expression?.Type.Name.StartsWith('<') ?? false;
                    break;
                case PropertyInfo property:
                    doNotListenForPropertyChanges = observer.IsIgnoredPropertyChangeNotification(property);
                    getMethod = property.GetMethod;
                    getMethodInvoker = getMethod?.GetFastInvoker();
                    isFieldOfCompilerGeneratedType = false;
                    break;
            }
            EvaluateIfNotDeferred();
        }
        catch (Exception ex)
        {
            ExceptionDispatchInfo? thrown = ExceptionDispatchInfo.Capture(ex);
            DisposeValueIfNecessaryAndPossible();
            if (getMethod is not null)
                UnsubscribeFromExpressionValueNotifications();
            else if (field is not null)
                UnsubscribeFromValueNotifications();
            ReleaseOperand(observableExpression, observableExpressionSubscription, ref thrown);
            thrown?.Throw();
        }
    }

    void SubscribeToExpressionValueNotifications()
    {
        if (doNotListenForPropertyChanges)
            return;
        if (observableExpressionResult is INotifyPropertyChanged)
            propertyAttachment = observer.SourceNotifications.Attach(observableExpressionResult, SourceNotificationKind.PropertyChanged, ObservableExpressionValuePropertyChanged, this);
    }

    void SubscribeToValueNotifications()
    {
        if (isFieldOfCompilerGeneratedType && Evaluation.Result is { } value)
        {
            if (observer.MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged && value is INotifyDictionaryChanged)
                contentsAttachment = observer.SourceNotifications.Attach(value, SourceNotificationKind.DictionaryChanged, ValueChanged, this);
            else if (observer.MemberExpressionsListenToGeneratedTypesFieldValuesForCollectionChanged && value is INotifyCollectionChanged)
                contentsAttachment = observer.SourceNotifications.Attach(value, SourceNotificationKind.CollectionChanged, ValueChanged, this);
        }
    }

    void UnsubscribeFromExpressionValueNotifications()
    {
        observer.SourceNotifications.Detach(propertyAttachment);
        propertyAttachment = null;
    }

    void UnsubscribeFromValueNotifications()
    {
        observer.SourceNotifications.Detach(contentsAttachment);
        contentsAttachment = null;
    }

    void ValueChanged(object? sender, EventArgs e) =>
        NotifyDependentsOfValueContentsChanged();
}
