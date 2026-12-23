namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Conditional logical operators over a type which has operators true and false from its base classes, both or one of them, held to the values and the calls of the same lambda compiled
/// </summary>
[TestClass]
public class InheritedOperatorsTrueAndFalse
{
    abstract class Verdict(List<string> calls, string name, bool? state)
    {
        internal readonly List<string> Calls = calls;
        internal readonly string Name = name;
        internal readonly bool? State = state;

        internal static string Called(Verdict verdict, string call)
        {
            verdict.Calls.Add(call);
            return call;
        }

        public static bool operator true(Verdict x) =>
            Called(x, "Verdict.true") is not null && x.State == true;

        public static bool operator false(Verdict x) =>
            Called(x, "Verdict.false") is not null && x.State == false;
    }

    abstract class Between(List<string> calls, string name, bool? state) :
        Verdict(calls, name, state)
    {
    }

    sealed class Heir(List<string> calls, string name, bool? state) :
        Verdict(calls, name, state)
    {
        public static Heir operator &(Heir x, Heir y) =>
            new(x.Calls, Called(x, $"({x.Name}&{y.Name})"), x.State & y.State);

        public static Heir operator |(Heir x, Heir y) =>
            new(x.Calls, Called(x, $"({x.Name}|{y.Name})"), x.State | y.State);
    }

    sealed class HeirOfAnHeir(List<string> calls, string name, bool? state) :
        Between(calls, name, state)
    {
        public static HeirOfAnHeir operator &(HeirOfAnHeir x, HeirOfAnHeir y) =>
            new(x.Calls, Called(x, $"({x.Name}&{y.Name})"), x.State & y.State);

        public static HeirOfAnHeir operator |(HeirOfAnHeir x, HeirOfAnHeir y) =>
            new(x.Calls, Called(x, $"({x.Name}|{y.Name})"), x.State | y.State);
    }

    sealed class HidesBoth(List<string> calls, string name, bool? state) :
        Verdict(calls, name, state)
    {
        public static bool operator true(HidesBoth x) =>
            Called(x, "HidesBoth.true") is null || x.State != false;

        public static bool operator false(HidesBoth x) =>
            Called(x, "HidesBoth.false") is null || x.State != false;

        public static HidesBoth operator &(HidesBoth x, HidesBoth y) =>
            new(x.Calls, Called(x, $"({x.Name}&{y.Name})"), x.State & y.State);

        public static HidesBoth operator |(HidesBoth x, HidesBoth y) =>
            new(x.Calls, Called(x, $"({x.Name}|{y.Name})"), x.State | y.State);
    }

    sealed class HidesTrue(List<string> calls, string name, bool? state) :
        Verdict(calls, name, state)
    {
        [SpecialName]
        public static bool op_True(HidesTrue x) =>
            Called(x, "HidesTrue.true") is null || x.State != false;

        public static HidesTrue operator &(HidesTrue x, HidesTrue y) =>
            new(x.Calls, Called(x, $"({x.Name}&{y.Name})"), x.State & y.State);

        public static HidesTrue operator |(HidesTrue x, HidesTrue y) =>
            new(x.Calls, Called(x, $"({x.Name}|{y.Name})"), x.State | y.State);
    }

    sealed class HidesFalse(List<string> calls, string name, bool? state) :
        Verdict(calls, name, state)
    {
        [SpecialName]
        public static bool op_False(HidesFalse x) =>
            Called(x, "HidesFalse.false") is null || x.State != false;

        public static HidesFalse operator &(HidesFalse x, HidesFalse y) =>
            new(x.Calls, Called(x, $"({x.Name}&{y.Name})"), x.State & y.State);

        public static HidesFalse operator |(HidesFalse x, HidesFalse y) =>
            new(x.Calls, Called(x, $"({x.Name}|{y.Name})"), x.State | y.State);
    }

    sealed class NamesAMethodAlike(List<string> calls, string name, bool? state) :
        Verdict(calls, name, state)
    {
        public static bool op_True(NamesAMethodAlike x) =>
            Called(x, "NamesAMethodAlike.true") is null || x.State != false;

        public static bool op_False(NamesAMethodAlike x) =>
            Called(x, "NamesAMethodAlike.false") is null || x.State != false;

        public static NamesAMethodAlike operator &(NamesAMethodAlike x, NamesAMethodAlike y) =>
            new(x.Calls, Called(x, $"({x.Name}&{y.Name})"), x.State & y.State);

        public static NamesAMethodAlike operator |(NamesAMethodAlike x, NamesAMethodAlike y) =>
            new(x.Calls, Called(x, $"({x.Name}|{y.Name})"), x.State | y.State);
    }

    sealed class Source<T>(List<string> calls, T left, T right) :
        INotifyPropertyChanged
    {
        internal readonly List<string> Calls = calls;
        T left = left;
        T right = right;

        public T Left
        {
            get
            {
                Calls.Add("Left");
                return left;
            }
            set
            {
                left = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Left)));
            }
        }

        public T Right
        {
            get
            {
                Calls.Add("Right");
                return right;
            }
            set
            {
                right = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Right)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly bool?[] states = [false, null, true];

    static ExpressionObserverOptions Options(string options) =>
        new() { ObservesElementsDirectly = options == "elements directly", UseObservationAcceleration = options != "unaccelerated" };

    static Expression<Func<Source<T>, T>> Lambda<T>(bool isAnd)
    {
        var source = Expression.Parameter(typeof(Source<T>));
        var left = Expression.Property(source, nameof(Source<T>.Left));
        var right = Expression.Property(source, nameof(Source<T>.Right));
        return Expression.Lambda<Func<Source<T>, T>>(isAnd ? Expression.AndAlso(left, right) : Expression.OrElse(left, right), source);
    }

    static void AssertFollows<T>(Func<List<string>, string, bool?, T> make, string options)
        where T : Verdict
    {
        foreach (var isAnd in new[] { true, false })
            AssertFollows(make, options, Lambda<T>(isAnd));
    }

    static void AssertFollows<T>(Func<List<string>, string, bool?, T> make, string options, Expression<Func<Source<T>, T>> lambda)
        where T : Verdict
    {
        var compiled = lambda.Compile();
        foreach (var left in states)
            foreach (var right in states)
            {
                var calls = new List<string>();
                var elements = new ObservableRangeCollection<Source<T>>(new[] { new Source<T>(calls, make(calls, "l", left), make(calls, "r", right)) });
                var observer = new ExpressionObserver(Options(options));
                using var expression = observer.Observe(lambda, elements[0]);
                void check(bool? leftState, bool? rightState, string leftName, string rightName, Func<T> shown)
                {
                    var plain = new List<string>();
                    var expected = compiled(new(plain, make(plain, leftName, leftState), make(plain, rightName, rightState))).Name;
                    var row = $"{typeof(T).Name}, {options}, {lambda.Body.NodeType}, {left}, {right}, {leftState}, {rightState}";
                    Assert.AreEqual(expected, shown().Name, row);
                    if (options == "unaccelerated")
                        CollectionAssert.AreEqual(plain.Where(call => call is not "Left" and not "Right").ToList(), calls.Where(call => call is not "Left" and not "Right").ToList(), row);
                }
                check(left, right, "l", "r", () => expression.Evaluation.Result!);
                foreach (var state in states.Concat(Enumerable.Reverse(states)))
                {
                    calls.Clear();
                    elements[0].Left = make(calls, $"l{state}", state);
                    check(state, right, $"l{state}", "r", () => expression.Evaluation.Result!);
                }
                calls.Clear();
                using var source = new CollectionObserver(observer).ObserveReadOnlyList(elements);
                using var selected = source.ObserveSelect(lambda);
                elements[0].Left = make(calls, "l1", true);
                calls.Clear();
                elements[0].Left = make(calls, "l2", left);
                Assert.AreEqual(expression.Evaluation.Result!.Name, selected[0].Name, $"{typeof(T).Name}, {options}, in a query");
            }
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("unaccelerated")]
    [DataRow("elements directly")]
    public void BothOnABaseClassAsTheCompilerWritesThem(string options)
    {
        AssertFollows((calls, name, state) => new Heir(calls, name, state), options, x => x.Left && x.Right);
        AssertFollows((calls, name, state) => new Heir(calls, name, state), options, x => x.Left || x.Right);
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("unaccelerated")]
    [DataRow("elements directly")]
    public void BothOnTheBaseOfABaseClass(string options) =>
        AssertFollows((calls, name, state) => new HeirOfAnHeir(calls, name, state), options);

    [TestMethod]
    [DataRow("default")]
    [DataRow("unaccelerated")]
    [DataRow("elements directly")]
    public void BothHidden(string options) =>
        AssertFollows((calls, name, state) => new HidesBoth(calls, name, state), options);

    [TestMethod]
    [DataRow("default")]
    [DataRow("unaccelerated")]
    [DataRow("elements directly")]
    public void OneHidden(string options)
    {
        AssertFollows((calls, name, state) => new HidesTrue(calls, name, state), options);
        AssertFollows((calls, name, state) => new HidesFalse(calls, name, state), options);
    }

    /// <summary>
    /// A method which has an operator's name and is none hides nothing
    /// </summary>
    [TestMethod]
    [DataRow("default")]
    [DataRow("unaccelerated")]
    [DataRow("elements directly")]
    public void AMethodNamedAlikeHidesNeither(string options) =>
        AssertFollows((calls, name, state) => new NamesAMethodAlike(calls, name, state), options);
}
