namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Tells the elements of a value type which can hold what could be disposed of apart by the instances they hold which can be disposed of as well as by their equality, so that one leaving is not taken for an equal one which stays, holding another such instance, while equal ones which hold none are one element; the instances are compared first, so that one which holds another is never compared by its own equality
/// </summary>
sealed class ElementIdentity<TElement> :
    IEqualityComparer<TElement>
{
    /// <summary>
    /// The comparer by which the elements of a query are told apart: by reference where they are references, by the instances they hold which can be disposed of as well where they are of a value type which can hold what could be disposed of, and otherwise by the type's default equality alone
    /// </summary>
    internal static readonly IEqualityComparer<TElement> Comparer = OwedInterrupts.Once(static () => !typeof(TElement).IsValueType ? (IEqualityComparer<TElement>)(object)ReferenceEqualityComparer.Instance : DirectRemake.KeepsApart<TElement>() ? new ElementIdentity<TElement>() : EqualityComparer<TElement>.Default);

    /// <summary>
    /// Whether two elements which are equal can be told apart by the instances they hold, so that where a change names one no query keeps, an equal one is what it names
    /// </summary>
    internal static readonly bool TellsEqualElementsApart = Comparer is ElementIdentity<TElement>;

    ElementIdentity()
    {
    }

    public bool Equals(TElement? x, TElement? y) =>
        DirectRemake.HoldsSameDisposables(x, y) && EqualityComparer<TElement>.Default.Equals(x, y);

    public int GetHashCode([DisallowNull] TElement obj) =>
        EqualityComparer<TElement>.Default.GetHashCode(obj);
}
