namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A test method which runs on a thread of its own, for a row about an interrupt of a thread its consumer owns, since the test runner goes on to other rows on a thread of the thread pool once it has awaited one, where the library gives an interrupt back otherwise
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestMethodOnItsOwnThreadAttribute :
    TestMethodAttribute
{
    public override TestResult[] Execute(ITestMethod testMethod)
    {
        TestResult[]? results = null;
        ExceptionDispatchInfo? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                results = base.Execute(testMethod);
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.Start();
        thread.Join();
        thrown?.Throw();
        return results!;
    }
}
