namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// What settles the links an evaluation did not reach
/// </summary>
abstract class DirectSettler;

/// <summary>
/// What settles the links an evaluation did not reach, with the instances its constants held and the shape it was compiled as, which lives for as long as this does
/// </summary>
sealed class DirectSettler<TArgument>(Func<TArgument, object?[], object[], object?> evaluate, object[] constants, LambdaShape? shape) :
    DirectSettler
{
    internal readonly LambdaShape? Shape = shape;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Settle(TArgument argument, object?[] state) =>
        evaluate(argument, state, constants);
}
