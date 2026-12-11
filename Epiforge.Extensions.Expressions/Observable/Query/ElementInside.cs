namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a thread is evaluating for with a state of its own, which is that thread's alone to read and write
/// </summary>
sealed class ElementInside
{
    [ThreadStatic]
    static ElementInside? ofThread;

    internal bool Asked;
    internal object?[] State = [];
    internal object? Unit;

    internal static ElementInside OfThread =>
        ofThread ??= new();
}
