namespace Epiforge.Extensions.Expressions.Observable.Query;

sealed class ObservableQuerySubscription
{
    internal ObservableQuerySubscription(IObservableQueryDependent dependent, int sequence, bool isHandle)
    {
        Dependent = dependent;
        IsHandle = isHandle;
        Sequence = sequence;
    }

    internal readonly IObservableQueryDependent Dependent;
    /// <summary>
    /// Whether the dependent is a reference to the query through which a consumer listens to it, which is told of a change once every query derived from the query has been
    /// </summary>
    internal readonly bool IsHandle;
    internal volatile bool IsRemoved;
    internal volatile ObservableQuerySubscription? Next;
    /// <summary>
    /// Whether the dependent is told of the query's changes in order to follow them, which a query derived from it always is, and a reference through which a consumer listens is only while a handler of those changes is subscribed to it; a query describes its changes only while something is
    /// </summary>
    internal bool ObservesChanges;
    internal ObservableQuerySubscription? Previous;
    internal readonly int Sequence;
}
