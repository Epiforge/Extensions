namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableMemberInitExpression(ExpressionObserver observer, MemberInitExpression memberInitExpression, bool deferEvaluation) :
    ObservableExpression(observer, memberInitExpression, deferEvaluation),
    IObservableExpressionDependent
{
    (ObservableExpression Expression, MemberInfo Member, ObservableExpressionSubscription? Subscription)[]? memberAssignments;
    [SuppressMessage("Usage", "CA2213: Disposable fields should be disposed")]
    ObservableNewExpression? newObservableExpression;
    ObservableExpressionSubscription? newObservableExpressionSubscription;

    internal readonly MemberInitExpression MemberInitExpression = memberInitExpression;

    protected override bool DisposeCore()
    {
        var removedFromCache = observer.ExpressionDisposed(this);
        if (removedFromCache)
            Retire();
        return removedFromCache;
    }

    internal override void GatherRefused(RefusedRecords gathered)
    {
        newObservableExpression?.GatherRefused(gathered);
        if (memberAssignments is { } assignments)
            foreach (var assignment in assignments)
                assignment.Expression?.GatherRefused(gathered);
    }

    private protected override void TearDown()
    {
        ExceptionDispatchInfo? thrown = null;
        DisposeValueIfNecessaryAndPossible(ref thrown);
        ReleaseOperand(newObservableExpression, newObservableExpressionSubscription, ref thrown);
        if (memberAssignments is { } disposingMemberAssignments)
            for (int i = 0, ii = disposingMemberAssignments.Length; i < ii; ++i)
                ReleaseOperand(disposingMemberAssignments[i].Expression, disposingMemberAssignments[i].Subscription, ref thrown);
        RemovedFromCache();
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
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, newObservableExpressionFault, "{MemberInitExpression} new faulted: {Fault}", MemberInitExpression, newObservableExpressionFault);
            }
            else if (FirstMemberAssignmentFault() is { } memberAssignmentObservableExpressionFault)
            {
                Evaluation = (memberAssignmentObservableExpressionFault, defaultResult);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, memberAssignmentObservableExpressionFault, "{MemberInitExpression} member assignment faulted: {Fault}", MemberInitExpression, memberAssignmentObservableExpressionFault);
            }
            else
            {
                var value = newObservableExpression?.Construct();
                if (memberAssignments is { } evaluatingMemberAssignments)
                    try
                    {
                        for (int i = 0, ii = evaluatingMemberAssignments.Length; i < ii; ++i)
                        {
                            var memberAssignment = evaluatingMemberAssignments[i];
                            if (memberAssignment.Member is FieldInfo field)
                                field.SetValue(value, memberAssignment.Expression.Evaluation.Result);
                            else if (memberAssignment.Member is PropertyInfo property)
                                property.FastSetValue(value, memberAssignment.Expression.Evaluation.Result);
                            else
                                throw new NotSupportedException("Cannot handle member that is not a field or property");
                        }
                    }
                    catch
                    {
                        SetAside(null, value);
                        throw;
                    }
                Evaluation = (null, value);
                observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionEvaluated, "{MemberInitExpression} evaluated: {Value}", MemberInitExpression, value);
            }
        }
        catch (Exception ex)
        {
            Evaluation = (ex, defaultResult);
            observer.TraceLogger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Expressions_ExpressionFaulted, ex, "{MemberInitExpression} faulted: {Fault}", MemberInitExpression, ex);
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

    void IObservableExpressionDependent.OnDependencyEvaluationChanged(ObservableExpression dependency) =>
        EvaluateOnce();

    /// <summary>
    /// Throws where the observer refuses a member initialization by what it is rather than by what it holds, which it does for one of a value type, whose members would be assigned on a copy, and for one binding anything but an assignment of a member
    /// </summary>
    internal static void ThrowIfUnobservable(MemberInitExpression memberInitExpression)
    {
        if (memberInitExpression.NewExpression.Type.IsValueType)
            throw new NotSupportedException("Member initialization expressions of value types are not supported");
        foreach (var binding in memberInitExpression.Bindings)
            if (binding is not MemberAssignment)
                throw new NotSupportedException("Only member assignment bindings are supported in member init expressions");
    }

    protected override void OnInitialization()
    {
        ThrowIfUnobservable(MemberInitExpression);
        var memberAssignments = new List<(ObservableExpression Expression, MemberInfo Member, ObservableExpressionSubscription? Subscription)>();
        try
        {
            newObservableExpression = (ObservableNewExpression)observer.GetObservableExpression(MemberInitExpression.NewExpression, IsDeferringEvaluation);
            if (newObservableExpression.CanChange)
                newObservableExpressionSubscription = newObservableExpression.SubscribeDependent(this);
            var bindings = MemberInitExpression.Bindings;
            for (int i = 0, ii = bindings.Count; i < ii; ++i)
            {
                var memberAssignmentBinding = (MemberAssignment)bindings[i];
                var memberAssignmentObservableExpression = observer.GetObservableExpression(memberAssignmentBinding.Expression, IsDeferringEvaluation);
                memberAssignments.Add((memberAssignmentObservableExpression, memberAssignmentBinding.Member, memberAssignmentObservableExpression.CanChange ? memberAssignmentObservableExpression.SubscribeDependent(this) : null));
            }
            this.memberAssignments = memberAssignments.ToArray();
            EvaluateIfNotDeferred();
        }
        catch (Exception ex)
        {
            ExceptionDispatchInfo? thrown = ExceptionDispatchInfo.Capture(ex);
            ReleaseOperand(newObservableExpression, newObservableExpressionSubscription, ref thrown);
            for (int i = 0, ii = memberAssignments.Count; i < ii; ++i)
                ReleaseOperand(memberAssignments[i].Expression, memberAssignments[i].Subscription, ref thrown);
            thrown?.Throw();
        }
    }
}
