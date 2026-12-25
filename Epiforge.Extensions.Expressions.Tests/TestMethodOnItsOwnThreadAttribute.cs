namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A test method which runs on a thread of its own, for a row which must not be run on a thread of the thread pool, on which the test runner goes on to other rows once it has awaited one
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
