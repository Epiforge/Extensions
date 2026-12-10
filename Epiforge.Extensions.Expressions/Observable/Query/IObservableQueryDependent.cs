namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Receives the notifications of a query as a query derived from it, before any handler subscribed to that query's events and without a delegate for each of them
/// </summary>
interface IObservableQueryDependent
{
    void OnDependencyCollectionChanged(ObservableQuerySubscription subscription, NotifyCollectionChangedEventArgs e)
    {
    }

    /// <summary>
    /// Receives a change a dictionary query describes as a change of a dictionary, whose arguments are of the key and value types of that query
    /// </summary>
    void OnDependencyDictionaryChanged(ObservableQuerySubscription subscription, object e)
    {
    }

    /// <summary>
    /// Receives a change a dictionary query describes as a change of a dictionary of any key and value types, which only a reference to that query through which a consumer listens is told of
    /// </summary>
    void OnDependencyDictionaryChangedBoxed(ObservableQuerySubscription subscription, NotifyDictionaryChangedEventArgs<object?, object?> e)
    {
    }

    /// <summary>
    /// Receives word that a key of an element of an ordering changed, which the ordering gives when the order it holds may be as it was
    /// </summary>
    void OnDependencyKeysChanged(ObservableQuerySubscription subscription)
    {
    }

    void OnDependencyPropertyChanged(ObservableQuerySubscription subscription, PropertyChangedEventArgs e)
    {
    }

    void OnDependencyPropertyChanging(ObservableQuerySubscription subscription, PropertyChangingEventArgs e)
    {
    }
}
