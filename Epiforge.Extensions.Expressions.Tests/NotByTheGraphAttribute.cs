namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Leaves a test out where <see cref="ExpressionObserverOptions.UseObservationAcceleration"/> is off, since what it asks for is one of the differences on purpose which Design/graph.md lists
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class NotByTheGraphAttribute :
    ConditionBaseAttribute
{
    public NotByTheGraphAttribute(string reason) :
        base(ConditionMode.Include) =>
        IgnoreMessage = reason;

    public override string GroupName =>
        nameof(NotByTheGraphAttribute);

    public override bool ShouldRun =>
        new ExpressionObserverOptions().UseObservationAcceleration;
}
