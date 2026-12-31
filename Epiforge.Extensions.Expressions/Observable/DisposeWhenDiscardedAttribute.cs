namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Specifies that whoever observes an expression which calls this disposes of the returned value once it is discarded
/// </summary>
/// <remarks>
/// Each value a call returns counts, also when the same object is returned twice: there is one call of <see cref="IDisposable.Dispose"/> for each. One which equals what the same expression yielded before for the same element is discarded at once. Return something new at each call. If you hand out something shared, count each call as a use and each <see cref="IDisposable.Dispose"/> as its end.
/// Code which can't be marked is named in <see cref="ExpressionObserverOptions"/>.
/// A method of a class isn't taken to have what the method of an interface it implements has, so both need it. A method which overrides another has what that has, and a mark on the override alone does nothing, since C# has an expression call the method overridden. Only an override which returns a narrower type stands for itself and needs its own. What a method returned is kept until its object or its arguments are others. The getter of a property or an indexer may have it, too, and what that returned is also kept until its object announces another.
/// </remarks>
[AttributeUsage(AttributeTargets.ReturnValue)]
public sealed class DisposeWhenDiscardedAttribute :
    Attribute
{
}
