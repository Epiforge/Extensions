namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Expression trees which call other methods than those they were made of
/// </summary>
[TestClass]
public class MethodsAreSubstituted
{
    readonly record struct Meters(int Count)
    {
        public static Meters operator +(Meters x, Meters y) =>
            new(x.Count + y.Count);

        public static Meters operator -(Meters x) =>
            new(-x.Count);

        public static Meters Subtract(Meters x, Meters y) =>
            new(x.Count - y.Count);

        public static Meters Same(Meters x) =>
            x;
    }

    interface ITeller
    {
        string Tell(int number);
    }

    class Teller :
        ITeller
    {
        public string Tell(int number) =>
            $"tells {number}";

        public string Shout(int number) =>
            $"shouts {number}";

        public string Repeat<T>(T value) =>
            $"again {value}";

        public string Once<T>(T value) =>
            $"once {value}";
    }

    sealed class LoudTeller :
        Teller
    {
        public string Hush(int number) =>
            $"whispers {number}";
    }

    readonly struct Whisperer :
        ITeller
    {
        public string Tell(int number) =>
            $"whispers {number}";

        public string Hush(int number) =>
            "";
    }

    sealed class Twice :
        List<int>
    {
        public new void Add(int number) =>
            base.Add(number * 2);
    }

    static MethodInfo Method(Type type, string name) =>
        type.GetMethod(name)!;

    static bool AreFar(int x, int y) =>
        x != y;

    static bool AreNear(int x, int y) =>
        x == y;

    static TResult Evaluate<TResult>(Expression<Func<TResult>> expression, params (MethodInfo, MethodInfo)[] substitutions) =>
        ((Expression<Func<TResult>>)expression.SubstituteMethods(substitutions)).Compile()();

    [TestMethod]
    public void WhereverTheyAreCalled()
    {
        var (add, subtract, negate, same) = (Method(typeof(Meters), "op_Addition"), Method(typeof(Meters), nameof(Meters.Subtract)), Method(typeof(Meters), "op_UnaryNegation"), Method(typeof(Meters), nameof(Meters.Same)));
        var (min, max) = (typeof(Math).GetMethod(nameof(Math.Min), [typeof(int), typeof(int)])!, typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!);
        var one = new Meters(1);
        Assert.AreEqual(7, Evaluate(() => Math.Min(Math.Min(3, 7), 5), (min, max)));
        Assert.AreEqual(1, Evaluate(() => one + (one + one), (add, subtract)).Count);
        Assert.AreEqual(1, Evaluate(() => -one, (negate, same)).Count);
        Assert.AreEqual("1, 2", string.Join(", ", Evaluate(() => new Twice { 1, 2 }, (Method(typeof(Twice), "Add"), Method(typeof(List<int>), "Add")))));
        Assert.AreEqual(4, Evaluate(() => new[] { 1, 2 }.Select(number => Math.Min(number, 2)).Sum(), (min, max)));
        var (far, near) = (typeof(MethodsAreSubstituted).GetMethod(nameof(AreFar), BindingFlags.NonPublic | BindingFlags.Static)!, typeof(MethodsAreSubstituted).GetMethod(nameof(AreNear), BindingFlags.NonPublic | BindingFlags.Static)!);
        var choice = Expression.Lambda<Func<int>>(Expression.Switch(Expression.Constant(1), Expression.Constant(0), near, Expression.SwitchCase(Expression.Constant(5), Expression.Constant(1))));
        Assert.AreEqual((5, 0), (choice.Compile()(), Evaluate(choice, (near, far))));
        Expression<Func<int>> inner = () => Math.Min(1, 2);
        var held = Expression.Lambda<Func<Expression<Func<int>>>>(Expression.Constant(inner));
        Assert.AreEqual(2, Evaluate(held, (min, max)).Compile()());
    }

    [TestMethod]
    public void OnATargetWhichIsConvertedIfItMustBe()
    {
        var teller = new Teller();
        ITeller known = teller;
        var (tell, shout, any) = (Method(typeof(Teller), nameof(Teller.Tell)), Method(typeof(Teller), nameof(Teller.Shout)), Method(typeof(ITeller), nameof(ITeller.Tell)));
        Assert.AreEqual("shouts 1", Evaluate(() => known.Tell(1), (any, shout)));
        Assert.AreEqual("shouts 1", Evaluate(() => teller.Tell(1), (tell, shout)));
        var whisperer = new Whisperer();
        Assert.AreEqual("whispers 1", Evaluate(() => whisperer.Hush(1), (Method(typeof(Whisperer), nameof(Whisperer.Hush)), any)));
        var call = (MethodCallExpression)((LambdaExpression)((Expression<Func<string>>)(() => teller.Tell(1))).SubstituteMethods((tell, any))).Body;
        Assert.AreEqual((any, typeof(Teller)), (call.Method, call.Object!.Type));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void HoweverTheMethodWasReached(bool isInherited)
    {
        var loud = new LoudTeller();
        Teller teller = loud;
        var tell = isInherited ? Method(typeof(LoudTeller), nameof(Teller.Tell)) : Method(typeof(Teller), nameof(Teller.Tell));
        var shout = Method(typeof(LoudTeller), nameof(Teller.Shout));
        Assert.AreEqual("shouts 1", Evaluate(() => teller.Tell(1), (tell, shout)));
        Assert.AreEqual("shouts 1", Evaluate(() => loud.Tell(1), (tell, shout)));
        static MethodInfo repeat(Type type, string name, Type of) =>
            Method(type, name).MakeGenericMethod(of);
        var type = isInherited ? typeof(LoudTeller) : typeof(Teller);
        Assert.AreEqual("once 1", Evaluate(() => teller.Repeat(1), (repeat(type, nameof(Teller.Repeat), typeof(int)), repeat(type, nameof(Teller.Once), typeof(int)))));
        Assert.AreEqual("again a", Evaluate(() => teller.Repeat("a"), (repeat(type, nameof(Teller.Repeat), typeof(int)), repeat(type, nameof(Teller.Once), typeof(int)))));
        Assert.AreEqual("tells 1", Evaluate(() => teller.Tell(1), (shout, Method(typeof(LoudTeller), nameof(LoudTeller.Hush)))));
    }

    [TestMethod]
    public void ButOnlyThose()
    {
        var (min, max) = (typeof(Math).GetMethod(nameof(Math.Min), [typeof(int), typeof(int)])!, typeof(Math).GetMethod(nameof(Math.Max), [typeof(int), typeof(int)])!);
        Expression<Func<int, int>> expression = number => Math.Abs(number) + Math.Min(1, 2);
        Assert.AreSame(expression, expression.SubstituteMethods());
        Assert.AreSame(expression, expression.SubstituteMethods((max, min)));
        var left = ((BinaryExpression)expression.Body).Left;
        Assert.AreSame(left, ((BinaryExpression)((LambdaExpression)expression.SubstituteMethods((min, max))).Body).Left);
        var bigMultiply = typeof(Math).GetMethod(nameof(Math.BigMul), [typeof(int), typeof(int)])!;
        foreach (var other in new[] { bigMultiply, typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])!, typeof(Math).GetMethod(nameof(Math.Min), [typeof(long), typeof(long)])! })
            foreach (var pair in new[] { (min, other), (max, other) })
                Assert.AreEqual("substitutions", Assert.ThrowsExactly<ArgumentException>(() => expression.SubstituteMethods(pair)).ParamName);
        Assert.ThrowsExactly<ArgumentNullException>(() => ((Expression)null!).SubstituteMethods());
    }
}
