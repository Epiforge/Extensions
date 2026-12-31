namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// One element, which is always the same: what an observed expression is given
/// </summary>
sealed class One<T>(CollectionObserver observer, T element) :
    Query<T>(observer, observer.Gate)
{
    readonly Subject<T> subject = new(element);

    internal override int Count =>
        1;

    internal override T this[int index] =>
        subject.Element;

    internal override void CopyTo(Span<Link<T>> links) =>
        links[0] = subject;

    internal override Link<T> LinkAt(int index) =>
        subject;

    protected override bool TakeDisturbance() =>
        false;

    protected override void Unhook()
    {
    }
}
