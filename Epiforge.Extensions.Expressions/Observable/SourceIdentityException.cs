namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Carries what a source of a value type threw as the registry took its hash code or asked its equality to find its record, so that the observation attaching faults with it, rather than report it as a refusal
/// </summary>
[SuppressMessage("Design", "CA1064: Exceptions should be public", Justification = "it carries what a source threw from the registry to the observation, which takes it out again, and never reaches a consumer as a fault")]
sealed class SourceIdentityException(Exception thrown) :
    Exception(thrown.Message, thrown)
{
    /// <summary>
    /// Yields what a source threw where the specified exception carries it, and otherwise the exception itself, for a node of the graph which faults with whatever its evaluation threw
    /// </summary>
    internal static Exception Unwrap(Exception exception) =>
        exception is SourceIdentityException { InnerException: { } thrown } ? thrown : exception;
}
