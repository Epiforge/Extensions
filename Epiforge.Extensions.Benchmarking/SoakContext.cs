namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// What a soak is given for its <see cref="TestContext"/>, which writes what it is told to the console
/// </summary>
sealed class SoakContext(string name) :
    TestContext
{
    public override IDictionary Properties { get; } = new Dictionary<string, object?>();

    public override string TestName =>
        name;

    public override void AddResultFile(string fileName)
    {
    }

    public override void DisplayMessage(MessageLevel messageLevel, string message) =>
        Console.WriteLine(message);

    public override void Write(string? message) =>
        Console.Write(message);

    public override void Write(string format, params object?[] args) =>
        Console.Write(format, args);

    public override void WriteLine(string? message) =>
        Console.WriteLine(message);

    public override void WriteLine(string format, params object?[] args) =>
        Console.WriteLine(format, args);
}
