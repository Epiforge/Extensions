namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableMemberExpression(ExpressionObserver observer, MemberExpression memberExpression) :
    ObservableExpression(observer, memberExpression),
    IObservableExpressionDependent
{
    FieldInfo? field;
    MethodInfo? getMethod;
    FastInvoker? getMethodInvoker;
    MemberInfo? member;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableExpression? observableExpression;
    object? observableExpressionResult;
    ObservableExpressionSubscription? observableExpressionSubscription;
    SourceNotificationAttachment? propertyAttachment;

    internal readonly MemberExpression MemberExpression = memberExpression;

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        try
        {
            UnsubscribeFromExpressionValueNotifications();
        }
        catch (Exception ex)
        {
            Keep(ref thrown, ex);
        }
        ReleaseOperand(observableExpression, observableExpressionSubscription, ref thrown);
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
            }
            else if (getMethod is not null)
            {
                if (observableExpressionResult != this.observableExpressionResult)
                {
                    UnsubscribeFromExpressionValueNotifications();
                    this.observableExpressionResult = observableExpressionResult;
                    SubscribeToExpressionValueNotifications();
                }
                if (!getMethod.IsStatic && observableExpressionResult is null && !IsNullable(MemberExpression.Expression!))
                {
                    var nullReference = new NullReferenceException();
                    Evaluation = (nullReference, defaultResult);
                }
                else
                {
                    Evaluation = (null, getMethodInvoker!.Invoke(observableExpression is null ? null : CalledOn(MemberExpression.Expression!, observableExpressionResult)));
                }
            }
            else if (field is { IsStatic: false } && observableExpressionResult is null)
            {
                var nullReference = new NullReferenceException();
                Evaluation = (nullReference, defaultResult);
            }
            else if (field is not null)
            {
                Evaluation = (null, field.GetValue(observableExpressionResult));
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

    void IObservableExpressionDependent.OnDependencyValueContentsChanged(ObservableExpression dependency)
    {
        if (!GetShouldValueBeDisposed())
            EvaluateForContents(CurrentEvaluation.Result is IEnumerable and not string, Origins.IsOfContents(MemberExpression) ? dependency.LastInside : Inside.Anything);
    }

    void ObservableExpressionValuePropertyChanged(object? sender, EventArgs eventArgs)
    {
        var e = (PropertyChangedEventArgs)eventArgs;
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == member?.Name)
            EvaluateOnce(true);
    }

    /// <summary>
    /// Reads the member as the operand it is in is first evaluated: a fixed member read in a branch not yet taken is read, and what it reads through attached to, when the branch is first reached
    /// </summary>
    protected override void OnInitialization()
    {
        if (MemberExpression.Expression is { } memberExpressionExpression)
        {
            observableExpression = observer.GetObservableExpression(memberExpressionExpression);
            if (observableExpression.CanChange)
                observableExpressionSubscription = observableExpression.SubscribeDependent(this);
        }
        member = MemberExpression.Member;
        switch (member)
        {
            case FieldInfo field:
                this.field = field;
                break;
            case PropertyInfo property:
                getMethod = property.GetMethod;
                getMethodInvoker = getMethod?.GetFastInvoker();
                break;
        }
        EvaluateAsOwner();
    }

    void SubscribeToExpressionValueNotifications()
    {
        if (observableExpressionResult is INotifyPropertyChanged)
            propertyAttachment = observer.SourceNotifications.Attach(observableExpressionResult, SourceNotificationKind.PropertyChanged, ObservableExpressionValuePropertyChanged, this);
    }

    void UnsubscribeFromExpressionValueNotifications()
    {
        observer.SourceNotifications.Detach(propertyAttachment);
        propertyAttachment = null;
    }
}
