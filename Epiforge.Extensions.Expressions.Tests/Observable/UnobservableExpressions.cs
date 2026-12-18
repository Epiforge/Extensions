namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Expressions neither mechanism can observe, which are refused when the observation is requested
/// </summary>
[TestClass]
public class UnobservableExpressions
{
    /// <summary>
    /// A lambda passed as an argument, such as the predicate of <see cref="Enumerable.Count{TSource}(IEnumerable{TSource}, Func{TSource, bool})"/>, is refused by both mechanisms with a message naming the kind of expression refused
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALambdaPassedAsAnArgumentIsRefusedByName(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var numbers = new ObservableRangeCollection<int>([1, -1]);
        var refusal = Assert.ThrowsExactly<NotSupportedException>(() => observer.Observe(() => numbers.Count(number => number > 0)));
        StringAssert.Contains(refusal.Message, nameof(ExpressionType.Lambda), $"the refusal does not name the kind of expression refused: {refusal.Message}");
    }

    /// <summary>
    /// What a member initialization builds
    /// </summary>
    public sealed class Bag
    {
        public List<int> Items { get; } = [];
    }

    /// <summary>
    /// A member initialization adding to a list rather than assigning a member is refused by both mechanisms with <see cref="NotSupportedException"/>, as every other part neither can observe is
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMemberInitializationAddingToAListIsRefusedAsNotSupported(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var numbers = new ObservableRangeCollection<int>([1]);
        var adding = Expression.Lambda<Func<Bag>>(Expression.MemberInit(Expression.New(typeof(Bag)), Expression.ListBind(typeof(Bag).GetProperty(nameof(Bag.Items))!, Expression.ElementInit(typeof(List<int>).GetMethod(nameof(List<int>.Add))!, Expression.Property(Expression.Constant(numbers), nameof(ObservableRangeCollection<int>.Count))))));
        Assert.ThrowsExactly<NotSupportedException>(() => observer.Observe(adding).Dispose());
    }
}
