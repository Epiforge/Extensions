namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Notes, for an exception the consumer's housekeeping code threw, whose code it was, where the library calls that code, so that what catches the exception further out reports it by its role and its subject without the exception being changed or wrapped on its way
/// </summary>
static class HousekeepingFaults
{
    sealed class Role(ObserverFaultKind kind, object? subject)
    {
        public readonly ObserverFaultKind Kind = kind;
        public readonly object? Subject = subject;
    }

    static readonly ConditionalWeakTable<Exception, Role> roles = new();

    /// <summary>
    /// Notes the role of an exception as it passes a call of the consumer's housekeeping code, always yielding <see langword="false"/>, so that it serves as an exception filter which catches nothing; an exception already noted keeps the role nearest to the code which threw it
    /// </summary>
    internal static bool Note(Exception exception, ObserverFaultKind kind, object? subject)
    {
        if (!roles.TryGetValue(exception, out _))
            OwedInterrupts.Leaf((exception, new Role(kind, subject)), static noting => roles.AddOrUpdate(noting.exception, noting.Item2));
        return false;
    }

    /// <summary>
    /// Yields the role noted for an exception, or the specified kind with no subject where none was
    /// </summary>
    internal static (ObserverFaultKind Kind, object? Subject) RoleOf(Exception exception, ObserverFaultKind otherwise) =>
        roles.TryGetValue(exception, out var role) ? (role.Kind, role.Subject) : (otherwise, null);
}
