namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a lambda looks into as a collection, of what it gets to on the way to somebody. Whether it announces its contents is asked of the value.
/// </summary>
enum Following
{
    /// <summary>
    /// Nothing, since only a property is read of it, or whoever is given it follows it
    /// </summary>
    Nothing,

    /// <summary>
    /// What nobody can announce to be another, for a constructor
    /// </summary>
    Origins,

    /// <summary>
    /// All of it, for code which nobody can look into, such as a method, a delegate or an operator
    /// </summary>
    Everything
}
