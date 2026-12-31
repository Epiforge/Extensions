namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableExpressionSubscription
{
    internal ObservableExpressionSubscription(IObservableExpressionDependent dependent, bool readsContents) =>
        (Dependent, ReadsContents) = (dependent, readsContents);

    internal readonly IObservableExpressionDependent Dependent;
    internal volatile bool IsRemoved;
    internal volatile ObservableExpressionSubscription? Next;
    internal ObservableExpressionSubscription? Previous;
    /// <summary>
    /// Whether the dependent may read what is in a collection the node yields, rather than only hand it on to a query, which hears that itself
    /// </summary>
    internal readonly bool ReadsContents;
}
