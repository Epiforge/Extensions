namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Lambdas put together by hand, in which one parameter stands for several things, or an argument names the element and doesn't read it
/// </summary>
[TestClass]
public class LambdasNameWhatTheyMean
{
    readonly ParameterExpression inner = Expression.Parameter(typeof(Runner), "inner");
    readonly ParameterExpression runner = Expression.Parameter(typeof(Runner), "runner");

    static MemberExpression Minutes(Expression of) =>
        Expression.Property(of, nameof(Runner.Minutes));

    static TResult Observed<T, TResult>(Expression<Func<T, TResult>> lambda, T argument) =>
        new ExpressionObserver().Observe(lambda, argument).Evaluation is var (fault, result) && fault is null ? result! : throw fault;

    /// <summary>
    /// Counts the runners who took longer, by a lambda which calls each of them what it is told to
    /// </summary>
    static Expression Slower(ParameterExpression called, Expression than)
    {
        var all = Race.Observe(new ObservableRangeCollection<Runner>([new("a", 5), new("b", 7), new("c", 9)]));
        Expression<Func<IObservableCollectionQuery<Runner>, Expression<Func<Runner, bool>>, int>> count = (query, condition) => query.ObserveCount(condition).Evaluation.Result;
        return new Given(count.Parameters[0], Expression.Constant(all), count.Parameters[1], Expression.Quote(Expression.Lambda<Func<Runner, bool>>(Expression.GreaterThan(Minutes(called), than), called))).Visit(count.Body);
    }

    sealed class Given(ParameterExpression one, Expression value, ParameterExpression other, Expression otherValue) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == one ? value : node == other ? otherValue : node;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhenALambdaIsTakenInTwoWays(bool isTypedFirst)
    {
        var observer = new ExpressionObserver();
        Expression<Func<object[], int>> count = those => those.Length;
        int Typed() =>
            observer.Observe(count, ["a"]).Evaluation.Result;
        int Any() =>
            observer.Observe<int>((LambdaExpression)count, (object)new object[] { "a", "b" }).Evaluation.Result;
        Assert.AreEqual((1, 2), isTypedFirst ? (Typed(), Any()) : Any() is var any ? (Typed(), any) : default);
    }

    [TestMethod]
    public void WhenALambdaInsideUsesTheirParameterAgain()
    {
        var friend = new Runner("friend", 100);
        var one = new Runner("one", 7) { Friend = friend };
        var difference = Expression.Lambda(Expression.Subtract(Minutes(runner), Minutes(inner)), runner);
        foreach (var other in new Expression[] { Expression.Property(runner, nameof(Runner.Friend)), Expression.Constant(friend) })
            Assert.AreEqual(93, Observed(Expression.Lambda<Func<Runner, int>>(Expression.Invoke(Expression.Lambda(Expression.Invoke(difference, other), inner), runner), runner), one));
        Assert.AreEqual(2, Observed(Expression.Lambda<Func<Runner, int>>(Expression.Invoke(Expression.Lambda(Slower(runner, Minutes(inner)), inner), runner), runner), new("one", 6)));
    }

    [TestMethod]
    public void WhenAnArgumentOnlyNamesTheElement()
    {
        var bib = Expression.Parameter(typeof(Wrapper<int>), "bib");
        var idle = Expression.Invoke(Expression.Lambda(Minutes(Expression.Constant(new Runner("captain", 5))), inner), runner);
        var bibs = Expression.New(typeof(Wrapper<int>).GetConstructors()[0], idle);
        var again = Expression.Lambda<Func<Runner, Wrapper<int>>>(Expression.Invoke(Expression.Lambda(Expression.New(typeof(Wrapper<int>).GetConstructors()[0], Expression.Property(bib, "Value")), bib), bibs), runner);
        var pairs = Expression.Lambda<Func<Runner, Pair>>(Expression.Invoke(Expression.Lambda(Expression.New(typeof(Pair).GetConstructors()[0], bib), bib), bibs), runner);
        var all = Race.Observe(new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2), new("c", 3)]));
        Assert.AreEqual(3, all.ObserveSelect(again).Distinct().Count());
        Assert.IsFalse(all.ObserveSelect(again).Any(one => one.IsDisposed));
        Assert.IsFalse(all.ObserveSelect(pairs).Any(one => one.IsDisposed || one.Bib.IsDisposed));
    }

    sealed class Pair(Wrapper<int> bib) :
        IDisposable
    {
        internal Wrapper<int> Bib { get; } = bib;

        internal bool IsDisposed { get; private set; }

        public void Dispose() =>
            IsDisposed = true;
    }

    sealed class Odd(int value) :
        Exception,
        INotifyPropertyChanged
    {
        int value = value;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new(nameof(Value)));
            }
        }

        public static int Throw(int value) =>
            throw new Odd(value);
    }

    static MethodInfo Throw { get; } = new Func<int, int>(Odd.Throw).Method;

    /// <summary>
    /// Without code of its own the runtime has a lambda inside see nothing in place of what was caught
    /// </summary>
    [NotByTheGraph("The graph refuses a catch which names what it caught or has a filter")]
    [TestMethod]
    public void WhenALambdaInsideCatchesOrKeepsSomethingItself()
    {
        var value = Minutes(inner);
        var odd = Expression.Parameter(typeof(Odd), "odd");
        var kept = Expression.Variable(typeof(int), "kept");
        var one = new Runner("one", 6);
        IObservableExpression<Runner, int> observed(Expression own) =>
            new ExpressionObserver().Observe(Expression.Lambda<Func<Runner, int>>(Slower(inner, Expression.Add(Expression.Subtract(own, value), Minutes(runner))), runner), one);
        Assert.IsInstanceOfType<NotSupportedException>(observed(Expression.Block([kept], Expression.Assign(kept, value), kept)).Evaluation.Fault);
        var slower = observed(Expression.TryCatch(Expression.Call(Throw, value), Expression.Catch(odd, Expression.Property(odd, nameof(Odd.Value)))));
        Assert.AreEqual(2, slower.Evaluation is var (fault, result) && fault is null ? result : throw fault);
        one.Minutes = 8;
        Assert.AreEqual(1, slower.Evaluation.Result);
    }

    [NotByTheGraph("The graph refuses a catch which names what it caught or has a filter")]
    [TestMethod]
    public void WhenALambdaInsideReadsWhatWasCaught()
    {
        if (!RuntimeFeature.IsDynamicCodeCompiled)
            return;
        var odd = Expression.Parameter(typeof(Odd), "odd");
        var one = new Runner("one", 6);
        var slower = new ExpressionObserver().Observe(Expression.Lambda<Func<Runner, int>>(Expression.TryCatch(Expression.Call(Throw, Minutes(runner)), Expression.Catch(odd, Slower(inner, Expression.Property(odd, nameof(Odd.Value))))), runner), one);
        Assert.AreEqual(2, slower.Evaluation.Result);
        one.Minutes = 8;
        Assert.AreEqual(1, slower.Evaluation.Result);
    }

    [NotByTheGraph("The graph refuses a catch which names what it caught or has a filter")]
    [TestMethod]
    public void WhenWhatWasCaughtIsNamedLikeTheElement()
    {
        var odd = Expression.Parameter(typeof(Odd), "odd");
        var value = Expression.Property(odd, nameof(Odd.Value));
        var lambda = Expression.Lambda<Func<Odd, int>>(Expression.Add(value, Expression.TryCatch(Expression.Call(Throw, Expression.Add(value, Expression.Constant(1))), Expression.Catch(odd, value))), odd);
        Assert.AreEqual(11, Observed(lambda, new(5)));
        var element = Expression.Parameter(typeof(Odd), "element");
        Assert.AreEqual(11, Observed(Expression.Lambda<Func<Odd, int>>(Expression.Invoke(lambda, element), element), new(5)));
        if (!RuntimeFeature.IsDynamicCodeCompiled)
            return;
        var one = new Odd(5);
        var slower = new ExpressionObserver().Observe(Expression.Lambda<Func<Odd, int>>(Expression.TryCatch(Expression.Call(Throw, Expression.Add(value, Expression.Constant(1))), Expression.Catch(odd, Slower(inner, value))), odd), one);
        Assert.AreEqual(2, slower.Evaluation.Result);
        one.Value = 7;
        Assert.AreEqual(1, slower.Evaluation.Result);
    }
}
