namespace Epiforge.Extensions.Expressions.Observable;

readonly struct DirectSubscriptionSite
{
    internal const int Argument = -1;
    internal const int Constant = -2;

    internal DirectSubscriptionSite(DirectSubscription subscription, int valueIndex, object? constant, bool forcesNotification, int link)
    {
        this.constant = constant;
        this.subscription = subscription;
        this.valueIndex = valueIndex;
        ForcesNotification = forcesNotification;
        Link = link;
    }

    readonly object? constant;
    readonly DirectSubscription subscription;
    readonly int valueIndex;

    internal readonly bool ForcesNotification;

    internal readonly int Link;

    internal int DeferredGroup =>
        subscription.DeferredGroup;

    /// <summary>
    /// Gets whether the site is a named member of the argument itself, announced by the argument's own property changes
    /// </summary>
    internal bool IsMemberOfArgument =>
        Link < 0 && subscription.Kind is DirectSubscriptionKind.MemberPropertyChanged && IsArgumentItself(subscription.Source);

    /// <summary>
    /// Gets whether the site is the argument itself taken as a dictionary or a collection, which only an argument that is one announces
    /// </summary>
    internal bool IsArgumentAsCollection =>
        Link < 0 && subscription.Kind is DirectSubscriptionKind.DictionaryOrCollectionChanged && IsArgumentItself(subscription.Source);

    static bool IsArgumentItself(Expression? expression) =>
        expression is ParameterExpression parameterExpression ? !InvocationReducer.IsLetVariable(parameterExpression) : expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } unaryExpression && IsArgumentItself(unaryExpression.Operand);

    /// <summary>
    /// Gets whether the site is one a query listening to its elements themselves serves without an observation of the element: a named member of the argument, or the argument taken as a dictionary or a collection, neither forcing a notification
    /// </summary>
    internal bool IsOfArgumentAlone =>
        (IsMemberOfArgument || IsArgumentAsCollection) && !ForcesNotification;

    internal string? PropertyName =>
        subscription.PropertyName;

    internal DirectSubscriptionKind ResolveKind(object? value) =>
        subscription.ResolveKind(value);

    internal object? ResolveSource(object? argument, object?[] state, int linkOffset) =>
        Link >= 0 ? state[linkOffset + Link] : valueIndex switch
        {
            Argument => argument,
            Constant => constant,
            _ => state[valueIndex]
        };

    public override string ToString() =>
        Link >= 0 ? $"{subscription.Kind} of link {Link}" : valueIndex switch
        {
            Argument => $"{subscription.Kind} of the argument",
            Constant => $"{subscription.Kind} of {constant}",
            _ => $"{subscription.Kind} of frozen value {valueIndex}"
        };
}
