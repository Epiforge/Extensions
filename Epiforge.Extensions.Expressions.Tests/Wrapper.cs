namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// An object which a lambda makes from a value and which has to be disposed of
/// </summary>
sealed class Wrapper<T>(T value) :
    IDisposable
{
    public bool IsDisposed { get; private set; }

    public T Value { get; } = value;

    public void Dispose() =>
        IsDisposed = true;
}
