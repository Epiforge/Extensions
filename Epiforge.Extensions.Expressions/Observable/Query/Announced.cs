namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A sequence which announces its changes but isn't a list, as one
/// </summary>
sealed class Announced<T>(IEnumerable<T> sequence, INotifyCollectionChanged notifier) :
    IAnnouncedBy,
    IDisposable,
    ILent,
    INotifyCollectionChanged,
    IReadOnlyList<T>
{
    public event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add => notifier.CollectionChanged += value;
        remove => notifier.CollectionChanged -= value;
    }

    public int Count =>
        sequence.Count();

    public T this[int index] =>
        sequence.ElementAt(index);

    public IDisposable? Another() =>
        (sequence as ILent)?.Another() is { } another ? new Announced<T>((IEnumerable<T>)another, (INotifyCollectionChanged)another) : null;

    /// <summary>
    /// The object whose event this hands on, by which those who hear either are known together
    /// </summary>
    object IAnnouncedBy.Announcer =>
        notifier;

    /// <summary>
    /// Gives back the handle this was made with, which only one that was lent has
    /// </summary>
    public void Dispose() =>
        (sequence as IDisposable)?.Dispose();

    public IEnumerator<T> GetEnumerator() =>
        sequence.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}

/// <summary>
/// Hands on the events of another object, which its handlers are added to
/// </summary>
interface IAnnouncedBy
{
    object Announcer { get; }
}
