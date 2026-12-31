namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// What changed inside a value which is still the same
/// </summary>
enum Inside
{
    /// <summary>
    /// Whatever it announced as a whole, or something around it
    /// </summary>
    Anything,

    /// <summary>
    /// What is in it, of which its owner can announce that it is another
    /// </summary>
    Contents,

    /// <summary>
    /// What is in it, where nobody can announce that it is another, so that it counts as another
    /// </summary>
    Origin
}
