namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Conditional logical operators over types which define operators true and false, held to what C# says of them: each evaluation reads the left operand once, and the right operand once or, where the left operand decides alone, not at all
/// </summary>
[TestClass]
public class ConditionalLogicalOperators
{
    /// <summary>
    /// Everything the operators of one row were asked and made, and how often each thing they made was disposed of
    /// </summary>
    sealed class Ledger
    {
        internal readonly List<string> Combined = [];
        internal readonly Dictionary<int, int> Disposals = [];
        internal readonly List<int> Made = [];
        internal int Copies;
        internal string? Throws;
        int last;

        internal int Next(bool made)
        {
            ++last;
            if (made)
                Made.Add(last);
            return last;
        }

        internal void Dispose(int number) =>
            Disposals[number] = Disposals.TryGetValue(number, out var disposals) ? disposals + 1 : 1;

        internal string Combine(string left, string sign, string right)
        {
            var combined = $"({left}{sign}{right})";
            Combined.Add(combined);
            if (Throws is { } message)
                throw new InvalidOperationException(message);
            return combined;
        }
    }

    interface IVerdict
    {
        string Name { get; }
        int Number { get; }

        bool? State { get; }
    }

    static bool? And(bool? left, bool? right) =>
        left & right;

    static bool? Or(bool? left, bool? right) =>
        left | right;

    class Open(Ledger ledger, string name, bool? state, bool made = false) :
        IVerdict
    {
        internal readonly Ledger Ledger = ledger;
        public bool? State { get; } = state;

        public string Name { get; } = name;

        public int Number { get; } = ledger.Next(made);

        public static bool operator true(Open x) => x.State == true;

        public static bool operator false(Open x) => x.State == false;

        public static bool operator !(Open x) => x.State == false;

        public static Open operator &(Open x, Open y) => new(x.Ledger, x.Ledger.Combine(x.Name, "&", y.Name), And(x.State, y.State), true);

        public static Open operator |(Open x, Open y) => new(x.Ledger, x.Ledger.Combine(x.Name, "|", y.Name), Or(x.State, y.State), true);
    }

    sealed class Derived(Ledger ledger, string name, bool? state) :
        Open(ledger, name, state)
    {
    }

    sealed class Sealed(Ledger ledger, string name, bool? state, bool made = false) :
        IVerdict
    {
        internal readonly Ledger Ledger = ledger;
        public bool? State { get; } = state;

        public string Name { get; } = name;

        public int Number { get; } = ledger.Next(made);

        public static bool operator true(Sealed x) => x.State == true;

        public static bool operator false(Sealed x) => x.State == false;

        public static bool operator !(Sealed x) => x.State == false;

        public static Sealed operator &(Sealed x, Sealed y) => new(x.Ledger, x.Ledger.Combine(x.Name, "&", y.Name), And(x.State, y.State), true);

        public static Sealed operator |(Sealed x, Sealed y) => new(x.Ledger, x.Ledger.Combine(x.Name, "|", y.Name), Or(x.State, y.State), true);
    }

    sealed class Disposable(Ledger ledger, string name, bool? state, bool made = false) :
        IDisposable,
        IVerdict
    {
        internal readonly Ledger Ledger = ledger;
        public bool? State { get; } = state;

        internal Disposable(Disposable copied) :
            this(copied.Ledger, $"new({copied.Name})", copied.State, true) =>
            ++copied.Ledger.Copies;

        public string Name { get; } = name;

        public int Number { get; } = ledger.Next(made);

        public void Dispose() => Ledger.Dispose(Number);

        internal static Disposable Copy(Disposable copied)
        {
            ++copied.Ledger.Copies;
            return new(copied.Ledger, $"copy({copied.Name})", copied.State, true);
        }

        public static bool operator true(Disposable x) => x.State == true;

        public static bool operator false(Disposable x) => x.State == false;

        public static bool operator !(Disposable x) => x.State == false;

        public static Disposable operator &(Disposable x, Disposable y) => new(x.Ledger, x.Ledger.Combine(x.Name, "&", y.Name), And(x.State, y.State), true);

        public static Disposable operator |(Disposable x, Disposable y) => new(x.Ledger, x.Ledger.Combine(x.Name, "|", y.Name), Or(x.State, y.State), true);
    }

    readonly struct Structure(Ledger ledger, string name, bool? state) :
        IVerdict
    {
        internal readonly Ledger Ledger = ledger;
        public bool? State { get; } = state;

        public string Name { get; } = name;

        public int Number => 0;

        public static bool operator true(Structure x) => x.State == true;

        public static bool operator false(Structure x) => x.State == false;

        public static bool operator !(Structure x) => x.State == false;

        public static Structure operator &(Structure x, Structure y) => new(x.Ledger, x.Ledger.Combine(x.Name, "&", y.Name), And(x.State, y.State));

        public static Structure operator |(Structure x, Structure y) => new(x.Ledger, x.Ledger.Combine(x.Name, "|", y.Name), Or(x.State, y.State));
    }

    readonly struct DisposableStructure(Ledger ledger, string name, bool? state, bool made = false) :
        IDisposable,
        IVerdict
    {
        internal readonly Ledger Ledger = ledger;
        public bool? State { get; } = state;

        public string Name { get; } = name;

        public int Number { get; } = ledger.Next(made);

        public void Dispose() => Ledger.Dispose(Number);

        public static bool operator true(DisposableStructure x) => x.State == true;

        public static bool operator false(DisposableStructure x) => x.State == false;

        public static bool operator !(DisposableStructure x) => x.State == false;

        public static DisposableStructure operator &(DisposableStructure x, DisposableStructure y) => new(x.Ledger, x.Ledger.Combine(x.Name, "&", y.Name), And(x.State, y.State), true);

        public static DisposableStructure operator |(DisposableStructure x, DisposableStructure y) => new(x.Ledger, x.Ledger.Combine(x.Name, "|", y.Name), Or(x.State, y.State), true);
    }

    sealed class Source<T> :
        INotifyPropertyChanged
    {
        T? left;
        T? right;
        T? third;

        internal Exception? LeftFault;
        internal int LeftReads;
        internal Exception? RightFault;
        internal int RightReads;

        public T Left
        {
            get
            {
                ++LeftReads;
                return LeftFault is { } fault ? throw fault : left!;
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
                ++RightReads;
                return RightFault is { } fault ? throw fault : right!;
            }
            set
            {
                right = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Right)));
            }
        }

        public T Third
        {
            get => third!;
            set
            {
                third = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Third)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        internal void Forget() =>
            LeftReads = RightReads = 0;
    }

    static readonly bool?[] states = [false, null, true];

    static BinaryExpression Logical(bool isAnd, Expression left, Expression right) =>
        isAnd ? Expression.AndAlso(left, right) : Expression.OrElse(left, right);

    static MemberExpression Left(Expression source) =>
        Expression.Property(source, nameof(Source<int>.Left));

    static MemberExpression Right(Expression source) =>
        Expression.Property(source, nameof(Source<int>.Right));

    static MemberExpression Third(Expression source) =>
        Expression.Property(source, nameof(Source<int>.Third));

    static ExpressionObserver Observer(string options) =>
        new(new ExpressionObserverOptions { UseDirectSubscription = options != "graph", UseObservationAcceleration = options != "unaccelerated" });

    static IObservableExpression<TResult> Observe<T, TResult>(ExpressionObserver observer, int arguments, Source<T> source, Func<Expression, Expression, Expression> body)
    {
        var constant = Expression.Constant(source);
        var first = Expression.Parameter(typeof(Source<T>));
        var second = Expression.Parameter(typeof(Source<T>));
        return arguments switch
        {
            0 => observer.Observe(Expression.Lambda<Func<TResult>>(body(constant, constant))),
            1 => observer.Observe(Expression.Lambda<Func<Source<T>, TResult>>(body(first, first), first), source),
            _ => observer.Observe(Expression.Lambda<Func<Source<T>, Source<T>, TResult>>(body(first, second), first, second), source, source)
        };
    }

    static string Show(object? value) =>
        value is IVerdict verdict ? verdict.Name : $"{value}";

    static string Show(Exception? fault, object? result) =>
        fault is null ? Show(result) : fault.GetType().Name;

    static string Compiled<T, TResult>(Source<T> source, Func<Expression, Expression, Expression> body)
    {
        var constant = Expression.Constant(source);
        var compiled = Expression.Lambda<Func<TResult>>(body(constant, constant)).Compile();
        try
        {
            return Show(compiled());
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
        finally
        {
            source.Forget();
        }
    }

    static void AssertDisposedOnce(Ledger ledger, string row)
    {
        CollectionAssert.AreEquivalent(ledger.Made, ledger.Disposals.Keys.ToList(), $"{row}: something was left or something not made was disposed of");
        Assert.IsTrue(ledger.Disposals.Values.All(disposals => disposals == 1), $"{row}: something was disposed of twice");
    }

    static void AssertFollows<T>(Func<Ledger, string, bool?, T> make, string options, int arguments, bool disposes)
    {
        foreach (var isAnd in new[] { true, false })
            foreach (var initialLeft in states)
                foreach (var initialRight in states)
                {
                    var ledger = new Ledger();
                    var spare = new Ledger();
                    var names = 0;
                    var source = new Source<T> { Left = make(ledger, "l", initialLeft), Right = make(ledger, "r", initialRight) };
                    var twin = new Source<T> { Left = make(spare, "l", initialLeft), Right = make(spare, "r", initialRight) };
                    Expression body(Expression x, Expression y) => Logical(isAnd, Left(x), Right(y));
                    var observer = Observer(options);
                    var row = $"{typeof(T).Name}, {options}, {arguments}, {(isAnd ? "and" : "or")}, {initialLeft}, {initialRight}";
                    using (var expression = Observe<T, T>(observer, arguments, source, body))
                    {
                        var isDirect = observer.CachedObservableExpressions == 0;
                        var isReached = initialLeft != !isAnd;
                        Assert.AreEqual(isReached, source.RightReads > 0, $"{row}: reads of the right operand as built");
                        var events = 0;
                        var told = "";
                        expression.PropertyChanged += (sender, e) =>
                        {
                            ++events;
                            told = Show(expression.Evaluation.Fault, expression.Evaluation.Result);
                            Assert.IsFalse(expression.Evaluation.Result is IVerdict verdict && ledger.Disposals.ContainsKey(verdict.Number), $"{row}: what was told of was disposed of");
                        };
                        var leftState = initialLeft;
                        void step(bool isLeft, bool? state)
                        {
                            var before = Show(expression.Evaluation.Fault, expression.Evaluation.Result);
                            var name = $"{(isLeft ? "l" : "r")}{++names}";
                            events = 0;
                            source.Forget();
                            if (isLeft)
                            {
                                leftState = state;
                                source.Left = make(ledger, name, state);
                                twin.Left = make(spare, name, state);
                            }
                            else
                            {
                                source.Right = make(ledger, name, state);
                                twin.Right = make(spare, name, state);
                            }
                            var (leftReads, rightReads) = (source.LeftReads, source.RightReads);
                            var stepped = $"{row}, {name} {state}";
                            var expected = Compiled<T, T>(twin, body);
                            Assert.AreEqual(expected, Show(expression.Evaluation.Fault, expression.Evaluation.Result), stepped);
                            Assert.AreEqual(before == expected ? 0 : 1, events, $"{stepped}: events");
                            if (events == 1)
                                Assert.AreEqual(expected, told, $"{stepped}: told");
                            var decides = leftState == !isAnd;
                            Assert.AreEqual(isLeft || isDirect ? 1 : 0, leftReads, $"{stepped}: reads of the left operand");
                            Assert.AreEqual(isDirect ? decides ? 0 : 1 : isLeft ? decides || isReached ? 0 : 1 : isReached ? 1 : 0, rightReads, $"{stepped}: reads of the right operand");
                            isReached |= !decides;
                        }
                        foreach (var state in states)
                        {
                            step(true, state);
                            step(false, state);
                        }
                        for (var i = states.Length; i-- > 0;)
                        {
                            step(true, states[i]);
                            step(true, states[i]);
                        }
                    }
                    Assert.AreEqual(0, observer.CachedObservableExpressions, row);
                    if (disposes)
                        AssertDisposedOnce(ledger, row);
                    else
                        Assert.AreEqual(0, ledger.Disposals.Count, row);
                }
    }

    static void AssertFollows(string type, string options, int arguments)
    {
        switch (type)
        {
            case nameof(Open):
                AssertFollows((ledger, name, state) => new Open(ledger, name, state), options, arguments, false);
                break;
            case nameof(Sealed):
                AssertFollows((ledger, name, state) => new Sealed(ledger, name, state), options, arguments, false);
                break;
            case nameof(Disposable):
                AssertFollows((ledger, name, state) => new Disposable(ledger, name, state), options, arguments, true);
                break;
            case nameof(Structure):
                AssertFollows((ledger, name, state) => new Structure(ledger, name, state), options, arguments, false);
                break;
            case nameof(DisposableStructure):
                AssertFollows((ledger, name, state) => new DisposableStructure(ledger, name, state), options, arguments, true);
                break;
            default:
                AssertFollows((_, _, state) => state is { } value ? new System.Data.SqlTypes.SqlBoolean(value) : System.Data.SqlTypes.SqlBoolean.Null, options, arguments, false);
                break;
        }
    }

    public static IEnumerable<object[]> Rows =>
        from type in new[] { nameof(Open), nameof(Sealed), nameof(Disposable), nameof(Structure), nameof(DisposableStructure), "SqlBoolean" }
        from options in new[] { "default", "graph", "unaccelerated" }
        from arguments in new[] { 0, 1, 2 }
        select new object[] { type, options, arguments };

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void TheResultTheReadsTheEventsAndTheDisposalsAreThoseOfTheLanguage(string type, string options, int arguments) =>
        AssertFollows(type, options, arguments);

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("unaccelerated")]
    public void AFaultOfAnOperandOrAnOperatorIsTheFaultAndIsRecoveredFrom(string options)
    {
        foreach (var isAnd in new[] { true, false })
        {
            var ledger = new Ledger();
            var source = new Source<Disposable> { Left = new(ledger, "l", isAnd), Right = new(ledger, "r", null) };
            Expression body(Expression x, Expression y) => Logical(isAnd, Left(x), Right(y));
            using (var expression = Observe<Disposable, Disposable>(Observer(options), 1, source, body))
            {
                void check(string step)
                {
                    var shown = Show(expression.Evaluation.Fault, expression.Evaluation.Result);
                    var made = ledger.Made.Count;
                    Assert.AreEqual(Compiled<Disposable, Disposable>(source, body), shown, step);
                    ledger.Made.RemoveRange(made, ledger.Made.Count - made);
                }
                check("as built");
                source.LeftFault = new ArgumentException();
                source.Left = new(ledger, "l1", isAnd);
                check("the left faults");
                source.LeftFault = null;
                source.Left = new(ledger, "l2", isAnd);
                check("the left recovers");
                source.RightFault = new FormatException();
                source.Right = new(ledger, "r1", null);
                check("the right faults");
                source.Left = new(ledger, "l3", !isAnd);
                check("the left decides past a fault of the right");
                source.Left = new(ledger, "l4", isAnd);
                check("the left no longer decides");
                source.RightFault = null;
                source.Right = new(ledger, "r2", true);
                check("the right recovers");
                source.Left = null!;
                check("the left is null");
                source.Left = new(ledger, "l5", isAnd);
                source.Right = null!;
                check("the right is null");
                source.Left = new(ledger, "l6", !isAnd);
                check("the left decides past a null");
                source.Left = new(ledger, "l7", isAnd);
                ledger.Throws = "the operator throws";
                source.Right = new(ledger, "r3", true);
                check("the operator throws");
                ledger.Throws = null;
                source.Right = new(ledger, "r4", true);
                check("the operator recovers");
            }
            AssertDisposedOnce(ledger, options);
        }
    }

    static void AssertNested<TResult>(string options, Func<Expression, Expression> body, string row)
    {
        var ledger = new Ledger();
        var spare = new Ledger();
        var source = new Source<Disposable> { Left = new(ledger, "l", false), Right = new(ledger, "r", false), Third = new(ledger, "t", false) };
        var twin = new Source<Disposable> { Left = new(spare, "l", false), Right = new(spare, "r", false), Third = new(spare, "t", false) };
        using (var expression = Observe<Disposable, TResult>(Observer(options), 1, source, (x, _) => body(x)))
        {
            var random = new Random(9);
            var events = 0;
            expression.PropertyChanged += (sender, e) => ++events;
            for (var i = 0; i < 200; ++i)
            {
                var before = Show(expression.Evaluation.Fault, expression.Evaluation.Result);
                events = 0;
                var state = states[random.Next(3)];
                switch (random.Next(3))
                {
                    case 0:
                        source.Left = new(ledger, $"l{i}", state);
                        twin.Left = new(spare, $"l{i}", state);
                        break;
                    case 1:
                        source.Right = new(ledger, $"r{i}", state);
                        twin.Right = new(spare, $"r{i}", state);
                        break;
                    default:
                        source.Third = new(ledger, $"t{i}", state);
                        twin.Third = new(spare, $"t{i}", state);
                        break;
                }
                var expected = Compiled<Disposable, TResult>(twin, (x, _) => body(x));
                Assert.AreEqual(expected, Show(expression.Evaluation.Fault, expression.Evaluation.Result), $"{row}, {options}, step {i}");
                Assert.AreEqual(before == expected ? 0 : 1, events, $"{row}, {options}, step {i}: events");
            }
        }
        AssertDisposedOnce(ledger, $"{row}, {options}");
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("unaccelerated")]
    public void NestedOnesFollowWhatIsCompiled(string options)
    {
        foreach (var inner in new[] { true, false })
            foreach (var outer in new[] { true, false })
            {
                var row = $"{inner}, {outer}";
                AssertNested<Disposable>(options, x => Logical(outer, Logical(inner, Left(x), Right(x)), Third(x)), $"{row}, in the left");
                AssertNested<Disposable>(options, x => Logical(outer, Left(x), Logical(inner, Right(x), Third(x))), $"{row}, in the right");
                AssertNested<bool>(options, x => Expression.Not(Logical(inner, Left(x), Right(x))), $"{row}, negated");
                AssertNested<Disposable>(options, x => Expression.Condition(outer ? Expression.IsTrue(Logical(inner, Left(x), Right(x))) : Expression.IsFalse(Logical(inner, Left(x), Right(x))), Third(x), Right(x)), $"{row}, as a test");
                AssertNested<Disposable>(options, x => Logical(outer, Expression.Condition(Expression.IsTrue(Third(x)), Logical(inner, Left(x), Right(x)), Right(x)), Third(x)), $"{row}, in a branch");
            }
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("unaccelerated")]
    public void OnesTheCompilerWritesFollow(string options)
    {
        var ledger = new Ledger();
        var source = new Source<Open> { Left = new Derived(ledger, "l", true), Right = new Derived(ledger, "r", null), Third = new(ledger, "t", true) };
        using var expression = Observer(options).Observe(x => (x.Left && x.Right || x.Third) ? x.Left : x.Right, source);
        Assert.AreEqual("l", expression.Evaluation.Result!.Name);
        source.Third = new(ledger, "t1", false);
        Assert.AreEqual("r", expression.Evaluation.Result!.Name);
        source.Right = new(ledger, "r1", true);
        Assert.AreEqual("l", expression.Evaluation.Result!.Name);
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("unaccelerated")]
    public void AnOperandOfADerivedTypeFollows(string options)
    {
        var ledger = new Ledger();
        var operation = typeof(Open).GetMethod("op_BitwiseAnd");
        var source = new Source<Derived> { Left = new(ledger, "l", false), Right = new(ledger, "r", true) };
        using var expression = Observe<Derived, Open>(Observer(options), 1, source, (x, y) => Expression.AndAlso(Left(x), Right(y), operation));
        Assert.AreSame(source.Left, expression.Evaluation.Result);
        source.Left = new(ledger, "l1", true);
        Assert.AreEqual("(l1&r)", expression.Evaluation.Result!.Name);
    }

    [TestMethod]
    [DataRow("default", 0)]
    [DataRow("default", 1)]
    [DataRow("default", 2)]
    [DataRow("graph", 1)]
    [DataRow("unaccelerated", 1)]
    public void LiftedOnesFollowWhatIsCompiled(string options, int arguments)
    {
        foreach (var isAnd in new[] { true, false })
        {
            var ledger = new Ledger();
            var spare = new Ledger();
            var source = new Source<DisposableStructure?>();
            var twin = new Source<DisposableStructure?>();
            Expression body(Expression x, Expression y) => Logical(isAnd, Left(x), Right(y));
            Assert.IsTrue(body(Expression.Constant(source), Expression.Constant(source)) is BinaryExpression { IsLifted: true, Method: not null });
            using (var expression = Observe<DisposableStructure?, DisposableStructure?>(Observer(options), arguments, source, body))
            {
                Assert.AreEqual(0, source.RightReads);
                var random = new Random(7);
                for (var i = 0; i < 200; ++i)
                {
                    var isLeft = random.Next(2) == 0;
                    var pick = random.Next(4);
                    var name = $"{(isLeft ? "l" : "r")}{i}";
                    var value = pick == 3 ? default(DisposableStructure?) : new(ledger, name, states[pick]);
                    var twinValue = pick == 3 ? default(DisposableStructure?) : new(spare, name, states[pick]);
                    if (isLeft)
                    {
                        source.Left = value;
                        twin.Left = twinValue;
                    }
                    else
                    {
                        source.Right = value;
                        twin.Right = twinValue;
                    }
                    Assert.AreEqual(Compiled<DisposableStructure?, DisposableStructure?>(twin, body), Show(expression.Evaluation.Fault, expression.Evaluation.Result), $"{isAnd}, {name}");
                }
            }
            AssertDisposedOnce(ledger, options);
        }
    }

    [TestMethod]
    [DataRow("default", false)]
    [DataRow("default", true)]
    [DataRow("graph", false)]
    [DataRow("graph", true)]
    [DataRow("unaccelerated", false)]
    [DataRow("unaccelerated", true)]
    public void AnOperandMadeOfAnotherIsMadeOnceForAChange(string options, bool isConstructed)
    {
        var ledger = new Ledger();
        var source = new Source<Disposable> { Left = new(ledger, "l", true), Right = new(ledger, "r", true), Third = new(ledger, "t", true) };
        Expression body(Expression x, Expression y)
        {
            var inner = Logical(true, Left(x), Right(y));
            return Logical(true, isConstructed ? Expression.New(typeof(Disposable).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(Disposable)], null)!, inner) : Expression.Call(typeof(Disposable), nameof(Disposable.Copy), null, inner), Third(x));
        }
        using (var expression = Observe<Disposable, Disposable>(Observer(options), 1, source, body))
        {
            Assert.AreEqual(1, ledger.Copies, "as built");
            foreach (var state in new bool?[] { true, false, true, null, false, null })
            {
                ledger.Copies = 0;
                source.Left = new(ledger, $"l {state}", state);
                Assert.AreEqual(1, ledger.Copies, $"the left operand became {state}");
            }
        }
        AssertDisposedOnce(ledger, options);
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("unaccelerated")]
    public void ARightOperandMadeOfTheLeftIsMadeOnceAsItIsFirstReached(string options)
    {
        var ledger = new Ledger();
        var source = new Source<Disposable> { Left = new(ledger, "l", false), Right = new(ledger, "r", true) };
        using (var expression = Observer(options).Observe(x => x.Left && Disposable.Copy(x.Left), source))
        {
            Assert.AreEqual(0, ledger.Copies, "as built");
            source.Left = new(ledger, "l1", true);
            Assert.AreEqual("(l1&copy(l1))", expression.Evaluation.Result!.Name);
            Assert.AreEqual(1, ledger.Copies, "as the right operand was first reached");
        }
        AssertDisposedOnce(ledger, options);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void QueriesFollow(bool observesElementsDirectly)
    {
        AssertQueriesFollow((ledger, name, state) => new Open(ledger, name, state), x => x.Left && x.Right, x => (x.Left || x.Right) ? true : false, observesElementsDirectly, false);
        AssertQueriesFollow((ledger, name, state) => new Sealed(ledger, name, state), x => x.Left && x.Right, x => (x.Left || x.Right) ? true : false, observesElementsDirectly, false);
        AssertQueriesFollow((ledger, name, state) => new Disposable(ledger, name, state), x => x.Left && x.Right, x => (x.Left || x.Right) ? true : false, observesElementsDirectly, true);
        AssertQueriesFollow((ledger, name, state) => new Structure(ledger, name, state), x => x.Left && x.Right, x => (x.Left || x.Right) ? true : false, observesElementsDirectly, false);
    }

    static void AssertQueriesFollow<T>(Func<Ledger, string, bool?, T> make, Expression<Func<Source<T>, T>> selector, Expression<Func<Source<T>, bool>> predicate, bool observesElementsDirectly, bool disposes)
        where T : IVerdict
    {
        var ledger = new Ledger();
        var elements = new ObservableRangeCollection<Source<T>>(from left in states from right in states select new Source<T> { Left = make(ledger, $"l{left}", left), Right = make(ledger, $"r{right}", right) });
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        var observer = new CollectionObserver(new ExpressionObserver(options));
        using (var source = observer.ObserveReadOnlyList(elements))
        using (var selected = source.ObserveSelect(selector))
        using (var filtered = source.ObserveWhere(predicate))
        {
            var random = new Random(5);
            for (var i = 0; i < 100; ++i)
            {
                CollectionAssert.AreEqual(elements.Select(element => element.Left!.State == false ? element.Left.Name : $"({element.Left.Name}&{element.Right!.Name})").ToList(), selected.Select(value => Show(value)).ToList(), $"{typeof(T).Name}, selected, step {i}");
                CollectionAssert.AreEqual(elements.Where(element => (element.Left!.State | element.Right!.State) == true).ToList(), filtered.ToList(), $"{typeof(T).Name}, filtered, step {i}");
                var changed = elements[random.Next(elements.Count)];
                if (random.Next(2) == 0)
                    changed.Left = make(ledger, $"l{i}", states[random.Next(3)]);
                else
                    changed.Right = make(ledger, $"r{i}", states[random.Next(3)]);
            }
        }
        if (disposes)
            AssertDisposedOnce(ledger, "queries");
    }
}
