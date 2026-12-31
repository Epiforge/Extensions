namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A synchronization context whose thread is the test: what is posted runs when the test says so
/// </summary>
sealed class Later :
    SynchronizationContext
{
    readonly Queue<Action> posted = new();

    public bool IsClosed { get; set; }

    public int Posts { get; private set; }

    public override void Post(SendOrPostCallback d, object? state)
    {
        if (IsClosed)
            throw new InvalidOperationException("closed");
        ++Posts;
        posted.Enqueue(() => d(state));
    }

    public void Run(int most = int.MaxValue)
    {
        while (most-- > 0 && posted.TryDequeue(out var one))
            one();
    }
}
