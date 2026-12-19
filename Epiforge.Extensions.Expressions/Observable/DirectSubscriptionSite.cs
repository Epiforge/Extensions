namespace Epiforge.Extensions.Expressions.Observable;

readonly struct DirectSubscriptionSite
{
    internal const int Argument = -1;
    internal const int Constant = -2;

    internal DirectSubscriptionSite(DirectSubscription subscription, int valueIndex, object? constant, bool forcesNotification, int link, SharedSubexpression.OwnEqualReads? ownEqualReads = null, int read = -1)
    {
        this.constant = constant;
        this.ownEqualReads = ownEqualReads;
        this.read = read;
        this.subscription = subscription;
        this.valueIndex = valueIndex;
        ForcesNotification = forcesNotification;
        Link = link;
    }

    readonly object? constant;
    /// <summary>
    /// The slots holding reads equal to the lambda's own reads, made by the subexpressions it shares, and which of the lambda's own reads the site is attached to the contents of
    /// </summary>
    readonly SharedSubexpression.OwnEqualReads? ownEqualReads;
    readonly int read;
    readonly DirectSubscription subscription;
    readonly int valueIndex;

    internal readonly bool ForcesNotification;

    internal readonly int Link;

    /// <summary>
    /// The bits of the held slots a change of the contents the site is attached to makes again, by their places among the evaluator's <see cref="DirectEvaluator.RemakeSlots"/>, or none
    /// </summary>
    internal long RemakeBits { get; init; }

    /// <summary>
    /// Whether the site is attached to contents, of a collection or a dictionary
    /// </summary>
    internal bool IsOfContents =>
        subscription.Kind is DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged or DirectSubscriptionKind.DictionaryOrCollectionChanged;

    /// <summary>
    /// The expression whose value the site is attached to
    /// </summary>
    internal Expression? Source =>
        subscription.Source;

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
        Link < 0 && subscription.Kind is DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged or DirectSubscriptionKind.DictionaryOrCollectionChanged && IsArgumentItself(subscription.Source);

    static bool IsArgumentItself(Expression? expression) =>
        expression is ParameterExpression parameterExpression ? !InvocationReducer.IsLetVariable(parameterExpression) : expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } unaryExpression && IsArgumentItself(unaryExpression.Operand);

    /// <summary>
    /// Gets whether the site is one a query listening to its elements themselves serves without an observation of the element: a named member of the argument, or the argument taken as a dictionary or a collection, neither forcing a notification
    /// </summary>
    internal bool IsOfArgumentAlone =>
        (IsMemberOfArgument || IsArgumentAsCollection) && !ForcesNotification;

    /// <summary>
    /// Gets whether the site is the contents of a value nothing announces, which a query listening to its elements themselves serves by its base where the read lies outside every operand not always evaluated, the base being the reader of what that value announces
    /// </summary>
    internal bool IsContentsOfPin =>
        Link < 0 && valueIndex >= 0 && subscription.Kind is DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged or DirectSubscriptionKind.DictionaryOrCollectionChanged;

    /// <summary>
    /// Gets whether the site is the contents of a constant of the lambda, the same object for every unit, which a query listening to its elements themselves serves by the listener for every unit, wherever in the lambda the read lies
    /// </summary>
    internal bool IsContentsOfConstant =>
        Link < 0 && valueIndex == Constant && subscription.Kind is DirectSubscriptionKind.CollectionChanged or DirectSubscriptionKind.DictionaryChanged or DirectSubscriptionKind.DictionaryOrCollectionChanged;

    /// <summary>
    /// Gets whether an evaluation entering the operand the site lies in has its unit observed by an observation of its own
    /// </summary>
    internal bool SendsAUnitApart =>
        DeferredGroup > 0 && Link < 0 && !IsOfArgumentAlone && !IsContentsOfPin && !IsContentsOfConstant;

    internal string? PropertyName =>
        subscription.PropertyName;

    /// <summary>
    /// Gets where in the state the value nothing announces which the site is attached to the contents of lies, or <see cref="Argument"/> or <see cref="Constant"/> where the site is attached to neither such a value nor a link
    /// </summary>
    internal int ValueIndex =>
        valueIndex;

    internal DirectSubscriptionKind ResolveKind(object? value) =>
        subscription.ResolveKind(value);

    internal object? ResolveSource(object? argument, object?[] state, int linkOffset) =>
        Link >= 0 ? state[linkOffset + Link] : valueIndex switch
        {
            Argument => argument,
            Constant => constant,
            _ => Pinned(argument, state)
        };

    /// <summary>
    /// Reads the value nothing announces which the site is attached to the contents of, reading it into its slot first where no evaluation has reached it yet, so that it is pinned at its first read wherever that is made, taking instead the value an equal read a shared subexpression pinned holds; a read which throws keeps its fault in the slot, for the evaluation to throw again, and leaves nothing to attach to
    /// </summary>
    object? Pinned(object? argument, object?[] state)
    {
        var value = state[valueIndex];
        if (ReferenceEquals(value, DirectObservableExpression.Unresolved) && ownEqualReads is { } equalReads && equalReads.Take(state, read, valueIndex))
            value = state[valueIndex];
        else if (ReferenceEquals(value, DirectObservableExpression.Unresolved))
        {
            try
            {
                value = DirectObservableExpression.Resolve((Expression)constant!, argument);
            }
            catch (Exception ex)
            {
                value = new DirectSlotFault(ex);
            }
            state[valueIndex] = value;
        }
        return value is DirectSlotFault ? null : value;
    }

    public override string ToString() =>
        Link >= 0 ? $"{subscription.Kind} of link {Link}" : valueIndex switch
        {
            Argument => $"{subscription.Kind} of the argument",
            Constant => $"{subscription.Kind} of {constant}",
            _ => $"{subscription.Kind} of frozen value {valueIndex}"
        };
}
