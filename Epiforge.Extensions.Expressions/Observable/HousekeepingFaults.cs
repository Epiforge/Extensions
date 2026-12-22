namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Notes, for an exception the consumer's housekeeping code threw, whose code it was, where the library calls that code, so that what catches the exception further out reports it by its role and its subject without the exception being changed or wrapped on its way
/// </summary>
static class HousekeepingFaults
{
    sealed class Role(ObserverFaultKind kind, object? subject, int number, Role? standing)
    {
        public readonly int Depth = standing is null ? 1 : standing.Depth + 1;
        public readonly ObserverFaultKind Kind = kind;
        public readonly int Number = number;
        /// <summary>
        /// The role noted for an earlier throw of the same exception and not reported yet, as of one kept to be thrown once the rest is done
        /// </summary>
        public readonly Role? Standing = standing;
        public readonly object? Subject = subject;
    }

    /// <summary>
    /// How many roles an exception stands with at most, since one the consumer's code catches is never reported, and an exception it keeps can be thrown so any number of times
    /// </summary>
    const int maximumDepth = 16;

    static int noted;
    static readonly ConditionalWeakTable<Exception, Role> roles = new();

    /// <summary>
    /// Gets the number of the last role noted, which a call of the consumer's housekeeping code takes as it begins, for <see cref="Note"/> to tell a role noted within the call from one noted for an earlier throw of the same exception
    /// </summary>
    internal static int Noted =>
        Volatile.Read(ref noted);

    /// <summary>
    /// Notes the role of an exception as it passes a call of the consumer's housekeeping code, always yielding <see langword="false"/>, so that it serves as an exception filter which catches nothing; an exception noted since the call began, whose number then was the one specified, keeps the role nearest to the code which threw it, and one noted before has been thrown again, by this call's code
    /// </summary>
    internal static bool Note(Exception exception, ObserverFaultKind kind, object? subject, int notedBefore)
    {
        if (!roles.TryGetValue(exception, out var role) || role.Number - notedBefore <= 0)
            Set(exception, new(kind, subject, Interlocked.Increment(ref noted), role is { Depth: < maximumDepth } ? role : null));
        return false;
    }

    /// <summary>
    /// Forgets every role noted for an exception which is thrown to the consumer, whom it tells of itself, so that nothing it is thrown by afterward is reported by them
    /// </summary>
    internal static void Forget(Exception exception) =>
        OwedInterrupts.Leaf(exception, static exception => roles.Remove(exception));

    /// <summary>
    /// Forgets the role noted for an exception as it is reported by it, so that the next throw of the exception is reported by its own, and one still to be reported by the one noted before
    /// </summary>
    internal static void Reported(Exception exception, ObserverFaultKind kind, object? subject)
    {
        if (!roles.TryGetValue(exception, out var role) || role.Kind != kind || !ReferenceEquals(role.Subject, subject))
            return;
        if (role.Standing is { } standing)
            Set(exception, standing);
        else
            Forget(exception);
    }

    /// <summary>
    /// Yields the role noted for an exception, or the specified kind with no subject where none was
    /// </summary>
    internal static (ObserverFaultKind Kind, object? Subject) RoleOf(Exception exception, ObserverFaultKind otherwise) =>
        roles.TryGetValue(exception, out var role) ? (role.Kind, role.Subject) : (otherwise, null);

    static void Set(Exception exception, Role role) =>
        OwedInterrupts.Leaf((exception, role), static setting => roles.AddOrUpdate(setting.exception, setting.role));
}
