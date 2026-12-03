namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
public class QueryCompositionFailure
{
    static CollectionObserver CreateObserverRejecting(string marker) =>
        new(new ExpressionObserver(new ExpressionObserverOptions
        {
            Optimizer = expression => expression.ToString().Contains(marker, StringComparison.Ordinal) ? throw new InvalidOperationException(marker) : expression
        }));
}
