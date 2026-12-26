namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Marks a method which repeats something so that threads may meet or a random case may turn up, whose passing says only that nothing was seen this time, for <see cref="SoakReport"/> to run once for each of its data rows
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
sealed class SoakAttribute :
    TestMethodAttribute
{
}
