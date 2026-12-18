namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// An observation which can hand what it made to a consumer which goes on holding it after the observation is let go of, so that the observation no longer disposes of it
/// </summary>
interface IRelinquishesMade
{
    /// <summary>
    /// Hands over every value the observation's held slots made which the value specified is, or which a part of it holds, the slots no longer holding them, yielding what disposes of them as the observer would, or nothing where the observation made none of them
    /// </summary>
    RelinquishedValues? Relinquish(object value);

    /// <summary>
    /// Marks as retiring every value the observation's held slots made which the value specified is, or which a part of it holds, as a consumer stops standing on it ahead of the observation being let go of, which disposes of it and so lets go of the mark
    /// </summary>
    void MarkRetiring(object value);

    /// <summary>
    /// Determines whether the observation's held slots made the value specified, or a value a part or field of it holds, so that the observer will dispose of it
    /// </summary>
    bool Made(object value);
}
