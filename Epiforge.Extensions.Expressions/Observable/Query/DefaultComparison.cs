namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Yields the default comparer of a type for the query about to use it, or refuses where it's known already that no two values of the type can be compared
/// </summary>
static class DefaultComparison<T>
{
    /// <summary>
    /// The default comparer of the type
    /// </summary>
    /// <exception cref="ArgumentException">The type, or the one a nullable holds, is sealed or a structure and implements neither <see cref="IComparable{T}"/> of itself nor <see cref="IComparable"/></exception>
    internal static IComparer<T> Comparer =>
        IsEverPossible()
        ?
        Comparer<T>.Default
        :
        throw new ArgumentException($"values of the type {typeof(T)} can never be compared by its default comparer, because it implements neither IComparable<T> nor IComparable; pass a comparer");

    /// <summary>
    /// Gets whether the type permits a value the default comparer could compare, which is so of every type another can derive from, and of one which decides as it's cast what it implements
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The interface sought is the one the default comparer itself seeks, so where trimming leaves it out, the default comparer cannot compare the type either")]
    [UnconditionalSuppressMessage("Trimming", "IL2090", Justification = "The interface sought is the one the default comparer itself seeks, so where trimming leaves it out, the default comparer cannot compare the type either")]
    static bool IsEverPossible()
    {
        var type = typeof(T);
        var held = Nullable.GetUnderlyingType(type);
        var compared = held ?? type;
        return !compared.IsSealed
            || typeof(IComparable).IsAssignableFrom(compared)
            || typeof(IComparable<T>).IsAssignableFrom(type)
            || typeof(IDynamicInterfaceCastable).IsAssignableFrom(compared)
            || compared.IsCOMObject
            || held is not null && held.GetInterfaces().Any(implemented => implemented.IsGenericType && implemented.GetGenericTypeDefinition() == typeof(IComparable<>) && implemented.GetGenericArguments()[0] == held);
    }
}