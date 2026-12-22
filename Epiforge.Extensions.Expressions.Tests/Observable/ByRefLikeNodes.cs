namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Expressions holding a node of a by-ref-like type, such as a span, which the shortcut observes and the graph refuses before building anything, since no node of the graph can hold such a value
/// </summary>
[TestClass]
public class ByRefLikeNodes
{
    /// <summary>
    /// A ref struct of the test's own, which an element hands out through a property
    /// </summary>
    public ref struct Window
    {
        public int Value;
    }

    /// <summary>
    /// What is observed: bytes to read through a span, and a window over its rank
    /// </summary>
    public sealed class Holder :
        PropertyChangeNotifier
    {
        byte[] bytes = [7, 0, 0, 0];
        int rank = 3;

        public byte[] Bytes
        {
            get => bytes;
            set => SetBackedProperty(ref bytes, in value);
        }

        public int Rank
        {
            get => rank;
            set
            {
                if (SetBackedProperty(ref rank, in value))
                    OnPropertyChanged(nameof(Window));
            }
        }

        public Window Window =>
            new() { Value = rank };
    }

    static readonly ParameterExpression holder = Expression.Parameter(typeof(Holder), "holder");

    static Expression ReadOnlySpanOfBytes() =>
        Expression.Call(typeof(ReadOnlySpan<byte>).GetMethod("op_Implicit", [typeof(byte[])])!, Expression.Property(holder, nameof(Holder.Bytes)));

    /// <summary>
    /// The expressions, each of which reads a by-ref-like value on its way to an <see cref="int"/>
    /// </summary>
    static Expression<Func<Holder, int>> Shape(string shape) =>
        Expression.Lambda<Func<Holder, int>>(shape switch
        {
            "a span argument" => Expression.Call(typeof(BitConverter).GetMethod(nameof(BitConverter.ToInt32), [typeof(ReadOnlySpan<byte>)])!, ReadOnlySpanOfBytes()),
            "a span member access" => Expression.Property(ReadOnlySpanOfBytes(), nameof(ReadOnlySpan<byte>.Length)),
            "a span constructed" => Expression.Property(Expression.New(typeof(Span<byte>).GetConstructor([typeof(byte[])])!, Expression.Property(holder, nameof(Holder.Bytes))), nameof(Span<byte>.Length)),
            "a ref struct of its own" => Expression.Field(Expression.Property(holder, nameof(Holder.Window)), nameof(Window.Value)),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        }, holder);

    /// <summary>
    /// What each expression gives for a holder as it is made and once its bytes and rank change
    /// </summary>
    static (int Made, int Changed) Expected(string shape) =>
        shape switch
        {
            "a span argument" => (7, 9),
            "a span member access" or "a span constructed" => (4, 5),
            _ => (3, 8)
        };

    static void Change(Holder subject)
    {
        subject.Bytes = [9, 0, 0, 0, 0];
        subject.Rank = 8;
    }

    /// <summary>
    /// The graph refuses an expression with a node of a by-ref-like type as it is observed, with <see cref="NotSupportedException"/> naming the node's type and saying that the shortcut can observe it, as it refuses every other part it cannot observe, rather than throwing what a node's default throws as it is built, which unwinds through every level of the expression above it
    /// </summary>
    [TestMethod]
    [DataRow("a span argument")]
    [DataRow("a span member access")]
    [DataRow("a span constructed")]
    [DataRow("a ref struct of its own")]
    public void TheGraphRefusesAByRefLikeNodeAsItIsObserved(string shape)
    {
        var observer = ExpressionObserverHelpers.Create(false);
        var refusal = Assert.ThrowsExactly<NotSupportedException>(() => observer.Observe(Shape(shape), new Holder()).Dispose());
        StringAssert.Contains(refusal.Message, "by-ref-like", $"the refusal does not say why: {refusal.Message}");
        StringAssert.Contains(refusal.Message, (shape == "a ref struct of its own" ? typeof(Window) : shape == "a span constructed" ? typeof(Span<byte>) : typeof(ReadOnlySpan<byte>)).ToString(), $"the refusal does not name the type: {refusal.Message}");
        StringAssert.Contains(refusal.Message, "shortcut", $"the refusal does not say what can observe it: {refusal.Message}");
    }

    /// <summary>
    /// Every way of asking the graph to observe such an expression refuses it, optimized or not, whatever the count of its arguments
    /// </summary>
    [TestMethod]
    [DataRow("one argument")]
    [DataRow("one argument, without optimization")]
    [DataRow("a lambda of arguments")]
    [DataRow("a lambda of arguments, without optimization")]
    [DataRow("no argument")]
    [DataRow("no argument, without optimization")]
    [DataRow("two arguments")]
    [DataRow("two arguments, without optimization")]
    public void EveryWayOfObservingOnTheGraphRefusesAByRefLikeNode(string entry)
    {
        var observer = ExpressionObserverHelpers.Create(false);
        var subject = new Holder();
        var lambda = Shape("a span member access");
        var unread = Expression.Parameter(typeof(int), "unread");
        var ofTwo = Expression.Lambda<Func<Holder, int, int>>(lambda.Body, holder, unread);
        var ofNone = Expression.Lambda<Func<int>>(new ParameterSubstitution(holder, Expression.Constant(subject)).Visit(lambda.Body));
        var refusal = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            IDisposable observation = entry switch
            {
                "one argument" => observer.Observe(lambda, subject),
                "one argument, without optimization" => observer.ObserveWithoutOptimization(lambda, subject),
                "a lambda of arguments" => observer.Observe<int>((LambdaExpression)lambda, subject),
                "a lambda of arguments, without optimization" => observer.ObserveWithoutOptimization<int>((LambdaExpression)lambda, subject),
                "no argument" => observer.Observe(ofNone),
                "no argument, without optimization" => observer.ObserveWithoutOptimization(ofNone),
                "two arguments" => observer.Observe(ofTwo, subject, 0),
                "two arguments, without optimization" => observer.ObserveWithoutOptimization(ofTwo, subject, 0),
                _ => throw new ArgumentOutOfRangeException(nameof(entry))
            };
            observation.Dispose();
        });
        StringAssert.Contains(refusal.Message, "by-ref-like", $"the refusal does not say why: {refusal.Message}");
    }

    sealed class ParameterSubstitution(ParameterExpression parameter, Expression substitute) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == parameter ? substitute : base.VisitParameter(node);
    }

    /// <summary>
    /// A filter whose elements the graph observes refuses such a predicate as it is built over an element, as observing it for that element does
    /// </summary>
    [TestMethod]
    [DataRow("a span argument")]
    [DataRow("a span member access")]
    [DataRow("a span constructed")]
    [DataRow("a ref struct of its own")]
    public void AFilterOnTheGraphRefusesAByRefLikeNodeAsItIsBuilt(string shape)
    {
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(false));
        var lambda = Shape(shape);
        var predicate = Expression.Lambda<Func<Holder, bool>>(Expression.GreaterThan(lambda.Body, Expression.Constant(0)), lambda.Parameters);
        using var source = observer.ObserveReadOnlyList(new ObservableRangeCollection<Holder>([new Holder()]));
        Assert.ThrowsExactly<NotSupportedException>(() => source.ObserveWhere(predicate).Dispose());
    }

    /// <summary>
    /// The shortcut observes such an expression, giving its value and following a change of what it reads, except where there is no dynamic code, since the interpreter which .NET evaluates expressions with there can call nothing which takes or makes such a value, and the observation has what it threw as its fault
    /// </summary>
    [TestMethod]
    [DataRow("a span argument")]
    [DataRow("a span member access")]
    [DataRow("a span constructed")]
    [DataRow("a ref struct of its own")]
    public void TheShortcutObservesAByRefLikeNode(string shape)
    {
        var observer = ExpressionObserverHelpers.Create(true);
        var subject = new Holder();
        var (made, changed) = Expected(shape);
        using var observation = observer.Observe(Shape(shape), subject);
        if (!RuntimeFeature.IsDynamicCodeSupported)
        {
            Assert.IsTrue(observation.Evaluation.Fault is NotSupportedException or TargetException, $"{observation.Evaluation.Fault}");
            return;
        }
        Assert.IsNull(observation.Evaluation.Fault);
        Assert.AreEqual(made, observation.Evaluation.Result);
        Change(subject);
        Assert.IsNull(observation.Evaluation.Fault);
        Assert.AreEqual(changed, observation.Evaluation.Result);
    }
}
