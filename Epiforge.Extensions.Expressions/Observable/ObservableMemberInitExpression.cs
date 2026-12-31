namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableMemberInitExpression(ExpressionObserver observer, Expression initExpression) :
    ObservableExpression(observer, initExpression),
    IObservableExpressionDependent
{
    (ObservableExpression Expression, ObservableExpressionSubscription? Subscription)[]? memberAssignments;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableNewExpression? newObservableExpression;
    ObservableExpressionSubscription? newObservableExpressionSubscription;

    /// <summary>
    /// The operands which the initializers are given, in the order in which <see cref="Initialize(object, IEnumerable{MemberBinding}, ref int)"/> takes them
    /// </summary>
    internal static IEnumerable<Expression> GivenTo(Expression initExpression) =>
        initExpression is ListInitExpression list ? list.Initializers.SelectMany(one => one.Arguments) : ((MemberInitExpression)initExpression).Bindings.SelectMany(GivenTo);

    static IEnumerable<Expression> GivenTo(MemberBinding binding) =>
        binding switch
        {
            MemberAssignment assignment => [assignment.Expression],
            MemberMemberBinding inside => inside.Bindings.SelectMany(GivenTo),
            MemberListBinding list => list.Initializers.SelectMany(one => one.Arguments),
            _ => throw new NotSupportedException($"{binding} is not supported")
        };

    static object? ValueOf(MemberInfo member, object target) =>
        member is FieldInfo field ? field.GetValue(target) : ((PropertyInfo)member).GetValue(target, BindingFlags.DoNotWrapExceptions, null, null, null);

    void Initialize(object target, IEnumerable<MemberBinding> bindings, ref int next)
    {
        foreach (var binding in bindings)
            switch (binding)
            {
                case MemberAssignment { Member: FieldInfo field }:
                    field.SetValue(target, memberAssignments![next++].Expression.Evaluation.Result);
                    break;
                case MemberAssignment { Member: PropertyInfo property }:
                    property.SetValue(target, memberAssignments![next++].Expression.Evaluation.Result, BindingFlags.DoNotWrapExceptions, null, null, null);
                    break;
                default:
                    var inside = ValueOf(binding.Member, target);
                    if (binding is MemberMemberBinding { Bindings: { Count: > 0 } insideBindings })
                        Initialize(inside ?? throw new NullReferenceException(), insideBindings, ref next);
                    else if (binding is MemberListBinding { Initializers: { Count: > 0 } initializers })
                        Initialize(inside ?? throw new NullReferenceException(), initializers, ref next);
                    if (binding.Member is FieldInfo { FieldType.IsValueType: true } structure)
                        structure.SetValue(target, inside);
                    break;
            }
    }

    void Initialize(object target, IEnumerable<ElementInit> initializers, ref int next)
    {
        foreach (var initializer in initializers)
        {
            var arguments = new object?[initializer.Arguments.Count];
            for (var i = 0; i < arguments.Length; ++i)
                arguments[i] = memberAssignments![next++].Expression.Evaluation.Result;
            initializer.AddMethod.Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);
        }
    }

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        ReleaseOperand(newObservableExpression, newObservableExpressionSubscription, ref thrown);
        if (memberAssignments is { } disposingMemberAssignments)
            for (int i = 0, ii = disposingMemberAssignments.Length; i < ii; ++i)
                ReleaseOperand(disposingMemberAssignments[i].Expression, disposingMemberAssignments[i].Subscription, ref thrown);
        thrown?.Throw();
    }

    protected override void Evaluate()
    {
        try
        {
            var newObservableExpressionFault = newObservableExpression?.Evaluation.Fault;
            if (newObservableExpressionFault is not null)
            {
                Evaluation = (newObservableExpressionFault, defaultResult);
            }
            else if (FirstMemberAssignmentFault() is { } memberAssignmentObservableExpressionFault)
            {
                Evaluation = (memberAssignmentObservableExpressionFault, defaultResult);
            }
            else
            {
                var value = newObservableExpression?.Construct();
                if (value is not null)
                    try
                    {
                        var next = 0;
                        if (Expression is ListInitExpression list)
                            Initialize(value, list.Initializers, ref next);
                        else
                            Initialize(value, ((MemberInitExpression)Expression).Bindings, ref next);
                    }
                    catch
                    {
                        SetAside(value);
                        throw;
                    }
                Evaluation = (null, value);
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
        }
    }

    protected override bool GetShouldValueBeDisposed() =>
        newObservableExpression?.ShouldConstructedValueBeDisposed ?? false;

    /// <summary>
    /// Yields the fault of the first member assignment which has one, written as a loop here rather than through the shared helper because these are triples rather than observations alone
    /// </summary>
    Exception? FirstMemberAssignmentFault()
    {
        if (memberAssignments is not { } faultingMemberAssignments)
            return null;
        for (int i = 0, ii = faultingMemberAssignments.Length; i < ii; ++i)
            if (faultingMemberAssignments[i].Expression.Evaluation.Fault is { } fault)
                return fault;
        return null;
    }

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency)
    {
        if (!dependency.IsMerelyEqual)
            EvaluateOnce();
    }

    protected override void OnInitialization()
    {
        newObservableExpression = (ObservableNewExpression)observer.GetObservableExpression(Expression is ListInitExpression list ? list.NewExpression : ((MemberInitExpression)Expression).NewExpression);
        if (newObservableExpression.CanChange)
            newObservableExpressionSubscription = newObservableExpression.SubscribeDependent(this);
        var given = GivenTo(Expression).ToArray();
        var memberAssignments = new (ObservableExpression Expression, ObservableExpressionSubscription? Subscription)[given.Length];
        this.memberAssignments = memberAssignments;
        for (int i = 0, ii = given.Length; i < ii; ++i)
        {
            var memberAssignmentObservableExpression = observer.GetObservableExpression(given[i]);
            memberAssignments[i] = (memberAssignmentObservableExpression, null);
            if (memberAssignmentObservableExpression.CanChange)
                memberAssignments[i].Subscription = memberAssignmentObservableExpression.SubscribeDependent(this);
        }
        EvaluateAsOwner();
    }
}
