namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class WideConditionsNeedLittleStack
{
    static Expression AnyOf(ReadOnlySpan<Expression> all) =>
        all.Length == 1 ? all[0] : Expression.OrElse(AnyOf(all[..(all.Length / 2)]), AnyOf(all[(all.Length / 2)..]));

    /// <summary>
    /// Asks a method for something to be disposed of twice for each name, and casts what is in it
    /// </summary>
    static Expression<Func<Runner, bool>> IsOneOf(IEnumerable<string> names)
    {
        var (runner, text, value) = (Expression.Parameter(typeof(Runner)), Expression.Parameter(typeof(string)), Expression.Parameter(typeof(string)));
        var areEqual = Expression.Lambda(Expression.Equal(text, value), text, value);
        var (source, trait) = (Expression.Constant(new Source(), typeof(object)), Expression.Constant(new object()));
        Expression Of(string what, Type type) =>
            Expression.Convert(Expression.Property(Expression.Call(Expression.Convert(source, typeof(Source)), nameof(Source.ValueOf), null, runner, trait, Expression.Constant(null, typeof(object)), Expression.Constant(what)), nameof(Value.Is)), type);
        var isNone = Expression.Equal(Expression.Convert(Of("count", typeof(int)), typeof(long)), Expression.Constant(0L));
        return Expression.Lambda<Func<Runner, bool>>(AnyOf([.. names.Select(name => Expression.Invoke(areEqual, Expression.Condition(isNone, Expression.Constant(""), Of("name", typeof(string))), Expression.Constant(name)))]), runner);
    }

    static T OnASmallStack<T>(Func<T> make)
    {
        var made = default(T)!;
        var thread = new Thread(() => made = make(), 256 * 1024);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(1)));
        return made;
    }

    [TestMethod]
    public void HoweverManyNamesTheyCompare()
    {
        var runners = new ObservableCollection<Runner> { new("name 2399", 1), new("nobody", 2) };
        using var all = new CollectionObserver().ObserveReadOnlyList(runners);
        var condition = IsOneOf(Enumerable.Range(0, 2400).Select(number => $"name {number}"));
        using var those = OnASmallStack(() => all.ObserveWhere(condition));
        Assert.IsNull(those.OperationFault);
        Assert.AreSame(runners[0], those.Single());
    }

    /// <summary>
    /// Compares the minutes with more numbers than one method is made of
    /// </summary>
    static Expression IsAnyOf(Expression minutes, Func<Expression, Expression>? change = null) =>
        AnyOf([.. Enumerable.Range(0, 1000).Select(number => Expression.Equal(minutes, Expression.Constant(number * 2))).Select(one => change is null ? one : change(one))]);

    static void AssertSelectsEven(Func<ParameterExpression, Expression> of)
    {
        var runner = Expression.Parameter(typeof(Runner));
        using var all = new CollectionObserver().ObserveReadOnlyList<Runner>([new("odd", 7), new("even", 1998), new("beyond", 2000)]);
        using var those = all.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(of(runner), runner));
        Assert.IsNull(those.OperationFault);
        Assert.AreEqual("even", those.Single().Name);
    }

    [TestMethod]
    public void AndMayReadWhatWasEvaluatedBeforeThem()
    {
        var minutes = Expression.Parameter(typeof(int));
        void AssertSelectsEvenBy(Func<Expression, Expression>? change) =>
            AssertSelectsEven(runner => Expression.Invoke(Expression.Lambda(IsAnyOf(minutes, change), minutes), Expression.Add(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Constant(0))));
        AssertSelectsEvenBy(null);
        AssertSelectsEvenBy(one => Expression.TryCatch(one, Expression.Catch(typeof(InvalidOperationException), Expression.Constant(false))));
        AssertSelectsEvenBy(one => Expression.Call(typeof(WideConditionsNeedLittleStack), nameof(Yields), null, Expression.Quote(Expression.Lambda<Func<bool>>(one))));
    }

    [TestMethod]
    public void AndMayBeWithinALambdaInside()
    {
        var number = Expression.Parameter(typeof(int));
        AssertSelectsEven(runner => Expression.Call(typeof(WideConditionsNeedLittleStack), nameof(Matches), null, Expression.Quote(Expression.Lambda<Func<int, bool>>(IsAnyOf(number, one => Expression.AndAlso(one, Expression.Equal(number, Expression.Property(runner, nameof(Runner.Minutes))))), number)), Expression.Property(runner, nameof(Runner.Minutes))));
    }

    static bool Matches(Expression<Func<int, bool>> condition, int number) =>
        condition.Compile()(number);

    static bool Yields(Expression<Func<bool>> condition) =>
        condition.Compile(true)();

    [NotByTheGraph("The graph refuses a catch which names what it caught or has a filter")]
    [TestMethod]
    public void AndMayReadWhatWasCaught()
    {
        var caught = Expression.Parameter(typeof(InvalidOperationException));
        AssertSelectsEven(runner => Expression.TryCatch(Expression.Throw(Expression.New(typeof(InvalidOperationException)), typeof(bool)), Expression.Catch(caught, Expression.AndAlso(Expression.NotEqual(caught, Expression.Constant(null)), IsAnyOf(Expression.Property(runner, nameof(Runner.Minutes)), one => Expression.AndAlso(Expression.NotEqual(caught, Expression.Constant(null)), one))))));
    }

    /// <summary>
    /// What a lambda inside captured is still its own once the next one is made
    /// </summary>
    [TestMethod]
    public void AndEachLambdaInsideKeepsWhatItCaptured()
    {
        var runner = Expression.Parameter(typeof(Runner));
        var limit = Expression.Parameter(typeof(int));
        var split = Expression.Parameter(typeof(int));
        Expression Above(int more) =>
            Expression.Invoke(Expression.Lambda(Expression.Call(typeof(WideConditionsNeedLittleStack), nameof(Kept), null, Expression.Quote(Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(split, limit), split))), limit), Expression.Add(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Constant(more)));
        using var pairs = new CollectionObserver().ObserveReadOnlyList<Runner>([new("one", 5)]).ObserveSelect(Expression.Lambda<Func<Runner, Expression<Func<int, bool>>[]>>(Expression.NewArrayInit(typeof(Expression<Func<int, bool>>), Above(0), Above(10)), runner));
        Assert.AreEqual((true, false), (pairs[0][0].Compile()(6), pairs[0][1].Compile()(6)));
    }

    static Expression<Func<int, bool>> Kept(Expression<Func<int, bool>> lambda) =>
        lambda;

    sealed class Source
    {
        [return: DisposeWhenDiscarded]
        public Value ValueOf(Runner runner, object trait, object? condition, string what)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return new(what == "count" ? 1 : runner.Name);
        }
    }

    sealed class Value(object? value) :
        IDisposable
    {
        public object? Is =>
            value;

        public void Dispose()
        {
        }
    }
}
