namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// When two expression trees are the same
/// </summary>
[TestClass]
public class ExpressionsAreCompared
{
    static readonly ExpressionEqualityComparer comparer = ExpressionEqualityComparer.Default;

    static bool AreEqual(Expression? x, Expression? y)
    {
        var areEqual = comparer.Equals(x, y);
        Assert.AreEqual(areEqual, comparer.Equals(y, x));
        if (areEqual)
            Assert.AreEqual(comparer.GetHashCode(x), comparer.GetHashCode(y));
        return areEqual;
    }

    /// <summary>
    /// Where clocks are put back, the same hour comes twice, and a time knows which of the two it is
    /// </summary>
    [TestMethod]
    public void ByWhichOfTwoHoursATimeIs()
    {
        var (early, late) = (new DateTime(2026, 11, 1, 5, 0, 0, DateTimeKind.Utc).ToLocalTime(), new DateTime(2026, 11, 1, 6, 0, 0, DateTimeKind.Utc).ToLocalTime());
        Assert.AreEqual(early.ToUniversalTime() == late.ToUniversalTime(), AreEqual(Expression.Constant(early), Expression.Constant(late)));
    }

    [TestMethod]
    public void ByEveryComparerInTheSameWay() =>
        Assert.IsTrue(new ExpressionEqualityComparer().Equals(Of(one => one.Minutes), Of(another => another.Minutes)));

    static Expression Of<TResult>(Expression<Func<Runner, TResult>> expression) =>
        expression;

    readonly record struct Pace(double Minutes, string Unit, object? Runner);

    readonly record struct Tempo(double Minutes, string Unit, object? Runner);

    struct Counter
    {
        public int Count;
    }

    class Knot
    {
        public Knot? Left { get; set; } = null!;

        public List<int> Numbers { get; } = [];

        public List<object> Things { get; } = [];

        public int Other { get; set; }

        public int Value { get; set; }

        public Knot Inner =>
            Left!;
    }

    sealed class Named
    {
        public Named(object name) =>
            Name = $"{name}";

        public Named(string name) =>
            Name = name;

        public string Name { get; }
    }

    sealed class More :
        List<int>
    {
        public new void Add(int number) =>
            base.Add(number);
    }

    sealed class Own :
        Expression
    {
        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            typeof(int);
    }

    sealed class Bound :
        CallSiteBinder
    {
        public override Expression Bind(object[] args, ReadOnlyCollection<ParameterExpression> parameters, LabelTarget returnLabel) =>
            throw new NotSupportedException();
    }

    static readonly (Expression, Expression) own = (new Own(), new Own());
    static readonly (CallSiteBinder, CallSiteBinder) bound = (new Bound(), new Bound());

    static int Other(int number) =>
        number;

    static int OtherOf(int x, int y) =>
        y;

    /// <summary>
    /// Pairs which differ in one thing only
    /// </summary>
    static (Expression, Expression)[] Pairs()
    {
        var (a, b, c, d) = (Expression.Parameter(typeof(int)), Expression.Parameter(typeof(int)), Expression.Parameter(typeof(int)), Expression.Parameter(typeof(int)));
        static MethodInfo Mine(string name) =>
            typeof(ExpressionsAreCompared).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;
        static PropertyInfo Of(string name) =>
            typeof(Knot).GetProperty(name)!;
        var (one, two) = (Expression.Constant(1, typeof(object)), Expression.Constant(2, typeof(object)));
        var knot = Expression.New(typeof(Knot));
        var things = typeof(List<object>).GetMethod("Add")!;
        Expression Things(params Expression[] of) =>
            Expression.ListInit(Expression.New(typeof(List<object>)), of);
        Expression Made(params MemberBinding[] bindings) =>
            Expression.MemberInit(knot, bindings);
        MemberBinding Holding(params Expression[] of) =>
            Expression.ListBind(Of(nameof(Knot.Things)), of.Select(thing => Expression.ElementInit(things, thing)));
        var list = Expression.Constant(null, typeof(List<int>));
        var name = Expression.Constant("a");
        var constructor = typeof(Named).GetConstructor([typeof(string)])!;
        return
        [
            own,
            (Expression.Add(a, b, Mine(nameof(OtherOf))), Expression.Add(a, b)),
            (Expression.Negate(a, Mine(nameof(Other))), Expression.Negate(a)),
            (Expression.Call(typeof(Math), nameof(Math.Min), null, a, b), Expression.Call(typeof(Math), nameof(Math.Max), null, a, b)),
            (Expression.Block(typeof(void), [b], a), Expression.Block(typeof(void), a, b)),
            (Expression.Block(Expression.RuntimeVariables(a), b, Expression.RuntimeVariables(c, d), a), Expression.Block(Expression.RuntimeVariables(a, b), Expression.RuntimeVariables(c), d, a)),
            (Expression.Block(typeof(void), Expression.Block(typeof(void), a), b), Expression.Block(typeof(void), Expression.Block(typeof(void), a, b))),
            (Expression.Dynamic(bound.Item1, typeof(int), a), Expression.Dynamic(bound.Item2, typeof(int), a)),
            (Expression.ListInit(Expression.New(typeof(More)), typeof(More).GetMethod("Add")!, a), Expression.ListInit(Expression.New(typeof(More)), typeof(List<int>).GetMethod("Add")!, a)),
            (Expression.MakeIndex(list, typeof(List<int>).GetProperty("Item"), [a]), Expression.MakeIndex(list, typeof(IList<int>).GetProperty("Item"), [a])),
            (Things(Things(one), two), Things(Things(one, two))),
            (Expression.NewArrayInit(typeof(object), Expression.NewArrayInit(typeof(object), one), two), Expression.NewArrayInit(typeof(object), Expression.NewArrayInit(typeof(object), one, two))),
            (Made(Expression.Bind(Of(nameof(Knot.Value)), a)), Made(Expression.Bind(Of(nameof(Knot.Other)), a))),
            (Made(Expression.Bind(Of(nameof(Knot.Left)), Made(Expression.Bind(Of(nameof(Knot.Value)), a))), Expression.Bind(Of(nameof(Knot.Value)), b)), Made(Expression.Bind(Of(nameof(Knot.Left)), Made(Expression.Bind(Of(nameof(Knot.Value)), a), Expression.Bind(Of(nameof(Knot.Value)), b))))),
            (Made(Holding(Made(Holding(one)), two)), Made(Holding(Made(Holding(one, two))))),
            (Expression.New(typeof(Named).GetConstructor([typeof(object)])!, name), Expression.New(constructor, name)),
            (Expression.New(constructor, name), Expression.New(constructor, [name], typeof(Named).GetProperty(nameof(Named.Name))!)),
            (Expression.Switch(a, a, Expression.SwitchCase(b, a), Expression.SwitchCase(d, c)), Expression.Switch(a, a, Expression.SwitchCase(d, a, b, c))),
            (Expression.TypeIs(a, typeof(int)), Expression.TypeIs(a, typeof(long)))
        ];
    }

    [TestMethod]
    public void AndByEachThingAlone()
    {
        var (once, twice) = (Pairs(), Pairs());
        for (var i = 0; i < once.Length; ++i)
        {
            Assert.IsFalse(AreEqual(once[i].Item1, once[i].Item2), $"{i}: {once[i]}");
            Assert.IsTrue(AreEqual(once[i].Item1, twice[i].Item1), $"{i}: {once[i].Item1}");
            Assert.IsTrue(AreEqual(once[i].Item2, twice[i].Item2), $"{i}: {once[i].Item2}");
        }
        Assert.IsTrue(AreEqual(Expression.Lambda(Expression.Label(Expression.Label("a"))), Expression.Lambda(Expression.Label(Expression.Label("b")))));
    }

    /// <summary>
    /// One of each kind, all different; each is made twice
    /// </summary>
    static Expression[] Each()
    {
        var number = Expression.Parameter(typeof(int));
        var other = Expression.Parameter(typeof(int));
        var knot = Expression.New(typeof(Knot));
        var (value, inner, numbers) = (typeof(Knot).GetProperty(nameof(Knot.Value))!, typeof(Knot).GetProperty(nameof(Knot.Inner))!, typeof(Knot).GetProperty(nameof(Knot.Numbers))!);
        var add = typeof(List<int>).GetMethod("Add")!;
        var compare = typeof(ExpressionsAreCompared).GetMethod(nameof(IsSame), BindingFlags.NonPublic | BindingFlags.Static)!;
        MemberAssignment Value(int of) =>
            Expression.Bind(value, Expression.Constant(of));
        ElementInit Adding(int of) =>
            Expression.ElementInit(add, Expression.Constant(of));
        Expression Labeled(Func<LabelTarget, LabelTarget, Expression> make)
        {
            var (one, two) = (Expression.Label(typeof(int)), Expression.Label(typeof(int)));
            return Expression.Block(make(one, two), Expression.Label(one, number), Expression.Label(two, number));
        }
        return
        [
            Of(runner => runner.Minutes), Of(runner => (long)runner.Minutes), Of(runner => (object)runner.Minutes), Of(runner => runner.TimesAsked), Of(runner => runner.Name),
            Of(runner => runner.Minutes + 1), Of(runner => runner.Minutes - 1), Of(runner => 1 + runner.Minutes), Of(runner => checked(runner.Minutes + 1)), Of(runner => runner.Minutes + 2),
            Of(runner => runner.Minutes > 1 ? 1 : 2), Of(runner => runner.Minutes > 1 ? 2 : 1), Of(runner => runner.Name + "a"), Of(runner => runner.Name ?? "a"), Of(runner => runner.Name == "a"),
            Of(runner => runner.ToString()), Of(runner => runner.GetHashCode()), Of(runner => runner is object), Of(runner => (object)runner is IDisposable), Of(runner => (object)runner as IDisposable),
            Of(runner => new[] { runner.Minutes }), Of(runner => new[] { runner.Minutes, runner.Minutes }), Of(runner => new int[runner.Minutes]), Of(runner => new { runner.Minutes, A = 1 }), Of(runner => new { runner.Minutes, B = 1 }),
            Of(runner => new List<int> { 1, 2 }), Of(runner => new List<int> { 1 }), Of(runner => runner.Splits.Count(split => split > 1)), Of(runner => runner.Splits.Count(split => split > runner.Minutes)), Of(runner => runner.Splits[0]),
            Expression.Lambda(number, number, other), Expression.Lambda(other, number, other), Expression.Lambda(number, number), Expression.Lambda(number, "named", [number]), Expression.Lambda(number, true, number),
            number, Expression.Parameter(typeof(int).MakeByRefType()), Expression.Default(typeof(int)), Expression.Default(typeof(long)), Expression.Constant(null, typeof(string)),
            Expression.Block(number, other), Expression.Block(number, number), Expression.Block([number], number, other), Expression.Block([other], number, other), Expression.Block(typeof(void), number, other),
            Expression.MemberInit(knot, Value(1)), Expression.MemberInit(knot, Value(1), Value(1)), Expression.MemberInit(knot, Expression.ListBind(numbers, Adding(1))), Expression.MemberInit(knot, Expression.ListBind(numbers, Adding(1), Adding(1))),
            Expression.MemberInit(knot, Expression.MemberBind(inner, Expression.MemberBind(inner, Value(1)), Value(2))), Expression.MemberInit(knot, Expression.MemberBind(inner, Expression.MemberBind(inner, Value(1), Value(2)))),
            Labeled((one, _) => Expression.Goto(one, number)), Labeled((_, two) => Expression.Goto(two, number)), Labeled((one, _) => Expression.Return(one, number)), Labeled((one, two) => Expression.Loop(number, one)),
            Expression.Switch(number, other, Expression.SwitchCase(number, number, other)), Expression.Switch(number, other, Expression.SwitchCase(number, number), Expression.SwitchCase(number, other)), Expression.Switch(number, other, compare, Expression.SwitchCase(number, number, other)),
            Expression.TryCatch(number, Expression.Catch(typeof(Exception), other)), Expression.TryCatch(number, Expression.Catch(typeof(FormatException), other)), Expression.TryFinally(number, other), Expression.TryFault(number, other), Expression.TryCatch(number, Expression.Catch(typeof(Exception), other, Expression.Constant(true))),
            Expression.TypeIs(number, typeof(int)), Expression.TypeEqual(number, typeof(int)), Expression.RuntimeVariables(number), Expression.RuntimeVariables(number, other),
            Expression.Invoke((Expression<Func<int, int>>)(taken => taken), number), Expression.Invoke((Expression<Func<int, int, int>>)((taken, _) => taken), number, number), Expression.Quote(Expression.Lambda(number, number)),
            Expression.DebugInfo(Expression.SymbolDocument("a"), 1, 1, 1, 2), Expression.DebugInfo(Expression.SymbolDocument("a"), 2, 1, 2, 2), Expression.DebugInfo(Expression.SymbolDocument("b"), 1, 1, 1, 2), Expression.ClearDebugInfo(Expression.SymbolDocument("a"))
        ];
    }

    static bool IsSame(int x, int y) =>
        x == y;

    [TestMethod]
    public void EachKindOfNodeAsAWhole()
    {
        var (once, twice) = (Each(), Each());
        for (var i = 0; i < once.Length; ++i)
            for (var j = 0; j < twice.Length; ++j)
                Assert.AreEqual(i == j, AreEqual(once[i], twice[j]), $"{i}: {once[i]}, {j}: {twice[j]}");
        Assert.IsTrue(AreEqual(null, null));
        Assert.IsFalse(AreEqual(once[0], null));
        Assert.AreEqual(0, comparer.GetHashCode(null));
    }

    [TestMethod]
    public void AndConstantsByWhatEvaluatingThemCouldTell()
    {
        var one = new Runner("a", 1);
        static object? Text() =>
            new string('a', 3);
        (bool AreEqual, Type Type, object? X, object? Y)[] pairs =
        [
            (true, typeof(string), Text(), Text()), (true, typeof(object), Text(), Text()), (false, typeof(string), "a", "A"),
            (true, typeof(Type), typeof(int), typeof(int)), (false, typeof(Type), typeof(int), typeof(long)),
            (true, typeof(int), 1, 1), (false, typeof(object), 1, 1L), (false, typeof(object), 0D, 0L), (false, typeof(object), 0F, 0), (true, typeof(object), 0D, 0D), (false, typeof(ValueType), (Half)0, (ushort)0), (false, typeof(Tuple<object>), Tuple.Create<object>(0D), Tuple.Create<object>(0L)), (false, typeof(ValueTuple<object>), ValueTuple.Create<object>(0D), ValueTuple.Create<object>(0L)), (true, typeof(DayOfWeek), DayOfWeek.Friday, DayOfWeek.Friday), (false, typeof(object), DayOfWeek.Monday, 1),
            (true, typeof(double), double.NaN, double.NaN), (false, typeof(double), 0D, -0D), (false, typeof(float), 0F, -0F), (false, typeof(decimal), 1.0m, 1.00m), (true, typeof(decimal), 1.0m, 1.0m),
            (true, typeof(Guid), new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)),
            (false, typeof(DateTimeOffset), new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 1, 13, 0, 0, TimeSpan.FromHours(1))),
            (true, typeof(DateTimeOffset), new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero)),
            (false, typeof(DateTime), new DateTime(1, DateTimeKind.Utc), new DateTime(1, DateTimeKind.Local)),
            (true, typeof(Pace), new Pace(1, "a", one), new Pace(1, (string)new string('a', 1), one)), (false, typeof(Pace), new Pace(0D, "a", one), new Pace(-0D, "a", one)), (false, typeof(Pace), new Pace(1, "a", one), new Pace(1, "a", new Runner("a", 1))),
            (true, typeof(object), new Pace(1, "a", one), new Pace(1, "a", one)), (false, typeof(object), new Pace(1, "a", one), new Tempo(1, "a", one)), (true, typeof(int?), 1, 1),
            (true, typeof(Counter), new Counter { Count = 1 }, new Counter { Count = 1 }), (false, typeof(Counter), new Counter { Count = 1 }, new Counter()), (false, typeof(object), new Counter { Count = 1 }, new Counter { Count = 1 }),
            (true, typeof(Runner), one, one), (false, typeof(Runner), one, new Runner("a", 1)), (false, typeof(int[]), new int[0], new int[1]), (false, typeof(object), new Tuple<int>(1), new Tuple<int>(1))
        ];
        foreach (var (areEqual, type, x, y) in pairs)
            Assert.AreEqual(areEqual, AreEqual(Expression.Constant(x, type), Expression.Constant(y, type)), $"{type}: {x}, {y}");
        Assert.IsFalse(AreEqual(Expression.Constant(1, typeof(object)), Expression.Constant(1, typeof(int))));
    }

    [TestMethod]
    public void AndNoneIsTooDeepToSayThatItIs()
    {
        Expression deep = Expression.Constant(1);
        for (var i = 0; i < 100_000; ++i)
            deep = Expression.Negate(deep);
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                comparer.GetHashCode(deep);
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }, 1 << 18);
        thread.Start();
        thread.Join();
        Assert.IsInstanceOfType<InsufficientExecutionStackException>(thrown);
    }
}
