namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// The calls observing a conditional logical operator makes of the consumer's code, held to those plain C# makes in an evaluation of the same lambda, and what becomes of an operand an operator hands back
/// </summary>
[TestClass]
public class CallsOfConditionalLogicalOperators
{
    public enum Handing
    {
        Nothing,
        TheLeft,
        TheRight
    }

    sealed class Calls
    {
        internal readonly List<string> Made = [];
        internal readonly Dictionary<string, int> Disposals = [];
        internal readonly List<string> Names = [];
        internal Handing Handing;

        internal void Dispose(string name) =>
            Disposals[name] = Disposals.TryGetValue(name, out var disposals) ? disposals + 1 : 1;

        internal string Making(string name)
        {
            Names.Add(name);
            return name;
        }
    }

    class Verdict(Calls calls, string name, bool? state)
    {
        internal readonly Calls Calls = calls;
        internal readonly string Name = name;
        internal readonly bool? State = state;

        public Verdict(Verdict copied) :
            this(copied.Calls, copied.Calls.Making($"new({copied.Name})"), copied.State) =>
            Calls.Made.Add(Name);

        public Verdict Same
        {
            get
            {
                Calls.Made.Add($"same({Name})");
                return this;
            }
        }

        public static Verdict Copy(Verdict copied)
        {
            copied.Calls.Made.Add($"copy({copied.Name})");
            return new Disposed(copied.Calls, copied.Calls.Making($"copy({copied.Name})"), copied.State);
        }

        public static Verdict Join(Verdict x, Verdict y)
        {
            x.Calls.Made.Add($"join({x.Name},{y.Name})");
            return new Disposed(x.Calls, x.Calls.Making($"join({x.Name},{y.Name})"), x.State | y.State);
        }

        public static bool operator true(Verdict x)
        {
            x.Calls.Made.Add($"true({x.Name})");
            return x.State == true;
        }

        public static bool operator false(Verdict x)
        {
            x.Calls.Made.Add($"false({x.Name})");
            return x.State == false;
        }

        static Verdict Combine(Verdict x, Verdict y, string sign, bool? state)
        {
            var name = $"({x.Name}{sign}{y.Name})";
            x.Calls.Made.Add(name);
            return x.Calls.Handing switch
            {
                Handing.TheLeft => x,
                Handing.TheRight => y,
                _ => new Disposed(x.Calls, x.Calls.Making(name), state)
            };
        }

        public static Verdict operator &(Verdict x, Verdict y) =>
            Combine(x, y, "&", x.State & y.State);

        public static Verdict operator |(Verdict x, Verdict y) =>
            Combine(x, y, "|", x.State | y.State);
    }

    sealed class Disposed(Calls calls, string name, bool? state) :
        Verdict(calls, name, state),
        IDisposable
    {
        public void Dispose() =>
            Calls.Dispose(Name);
    }

    readonly struct Structure(Calls calls, string name, bool? state) :
        IDisposable
    {
        internal readonly Calls Calls = calls;
        internal readonly string Name = name;
        internal readonly bool? State = state;

        public void Dispose() =>
            Calls.Dispose(Name);

        public static bool operator true(Structure x) => x.State == true;

        public static bool operator false(Structure x) => x.State == false;

        public static Structure operator &(Structure x, Structure y) =>
            x.Calls.Handing switch
            {
                Handing.TheLeft => x,
                Handing.TheRight => y,
                _ => new(x.Calls, x.Calls.Making($"({x.Name}&{y.Name})"), x.State & y.State)
            };

        public static Structure operator |(Structure x, Structure y) => throw new NotSupportedException();

        public static Structure Copy(Structure copied) =>
            new(copied.Calls, copied.Calls.Making($"copy({copied.Name})"), copied.State);
    }

    sealed class Operands<T>(Calls calls) :
        INotifyPropertyChanged
    {
        readonly T?[] values = new T?[4];

        public T A => Read(0, nameof(A));

        public T B => Read(1, nameof(B));

        public T C => Read(2, nameof(C));

        public T D => Read(3, nameof(D));

        T Read(int index, string name)
        {
            calls.Made.Add(name);
            return values[index]!;
        }

        internal void Set(int index, T value)
        {
            values[index] = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("ABCD"[index].ToString()));
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly bool?[] states = [false, null, true];

    static readonly Dictionary<string, Expression<Func<Operands<Verdict>, Verdict>>> shapes = new()
    {
        ["and"] = x => x.A && x.B,
        ["or"] = x => x.A || x.B,
        ["and, and, and"] = x => x.A && x.B && x.C && x.D,
        ["or, or, or"] = x => x.A || x.B || x.C || x.D,
        ["and, or"] = x => x.A && x.B || x.C && x.D,
        ["or in parentheses"] = x => (x.A || x.B) && (x.C || x.D),
        ["and in the right"] = x => x.A && (x.B && (x.C && x.D)),
        ["a method over the left"] = x => Verdict.Copy(x.A && x.B) && x.C,
        ["a method over the right"] = x => x.A || Verdict.Copy(x.B && x.C),
        ["a method over all"] = x => Verdict.Copy(x.A && x.B || x.C),
        ["a method over two"] = x => Verdict.Join(x.A && x.B, x.C || x.D),
        ["a constructor"] = x => new Verdict(x.A || x.B) && x.C,
        ["a getter"] = x => (x.A && x.B).Same || x.C,
        ["a test"] = x => (x.A && x.B) ? x.C : x.D,
        ["combined besides"] = x => (x.A && x.B) & (x.C || x.D)
    };

    public static IEnumerable<object[]> Shapes =>
        from shape in shapes.Keys
        from useDirectSubscription in new[] { false, true }
        select new object[] { shape, useDirectSubscription };

    static string CallsOf(IEnumerable<string> calls) =>
        string.Join(" ", calls);

    static bool IsGetter(string call) =>
        call.Length == 1;

    static bool IsWithin(IReadOnlyList<string> calls, IReadOnlyList<string> whole)
    {
        var next = 0;
        for (var i = 0; i < whole.Count && next < calls.Count; ++i)
            if (whole[i] == calls[next])
                ++next;
        return next == calls.Count;
    }

    static void ForEachVerdicts(Action<bool?[]> act)
    {
        for (var i = 0; i < 81; ++i)
            act([states[i % 3], states[i / 3 % 3], states[i / 9 % 3], states[i / 27]]);
    }

    static Operands<Verdict> OperandsOf(Calls calls, bool?[] verdicts)
    {
        var operands = new Operands<Verdict>(calls);
        for (var i = 0; i < verdicts.Length; ++i)
            operands.Set(i, new(calls, "abcd"[i].ToString(), verdicts[i]));
        return operands;
    }

    [TestMethod]
    [DynamicData(nameof(Shapes))]
    public void AFreshObservationMakesTheCallsOfTheLanguageInItsOrder(string shape, bool useDirectSubscription)
    {
        var lambda = shapes[shape];
        var compiled = lambda.Compile();
        ForEachVerdicts(verdicts =>
        {
            var plain = new Calls();
            var expected = compiled(OperandsOf(plain, verdicts)).Name;
            var calls = new Calls();
            var operands = OperandsOf(calls, verdicts);
            using (var expression = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription }).Observe(lambda, operands))
            {
                Assert.AreEqual(expected, expression.Evaluation.Result!.Name, shape);
                Assert.AreEqual(CallsOf(plain.Made), CallsOf(calls.Made), $"{shape}, {string.Join(",", verdicts)}");
            }
            CollectionAssert.AreEquivalent(calls.Names.Where(name => !name.StartsWith("new", StringComparison.Ordinal)).ToList(), calls.Disposals.Keys.ToList(), shape);
            Assert.IsTrue(calls.Disposals.Values.All(disposals => disposals == 1), shape);
        });
    }

    /// <summary>
    /// A change of the leftmost operand makes no call an evaluation in the language does not, none of them twice, and those it makes in the same order, every one which depends on that operand among them
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Shapes))]
    public void AChangeOfTheLeftmostOperandMakesNoCallTwiceNorOutOfOrder(string shape, bool useDirectSubscription)
    {
        var lambda = shapes[shape];
        var compiled = lambda.Compile();
        ForEachVerdicts(verdicts =>
        {
            var calls = new Calls();
            var operands = OperandsOf(calls, verdicts);
            using var expression = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription }).Observe(lambda, operands);
            var step = 0;
            foreach (var state in new bool?[] { false, true, null, false, null, true, true, false })
            {
                verdicts[0] = state;
                ++step;
                var plain = new Calls();
                var twin = OperandsOf(plain, verdicts);
                twin.Set(0, new(plain, $"a{step}", state));
                var expected = compiled(twin).Name;
                calls.Made.Clear();
                operands.Set(0, new(calls, $"a{step}", state));
                Assert.AreEqual(expected, expression.Evaluation.Result!.Name, shape);
                var row = $"{shape}, {string.Join(",", verdicts)}, step {step}: made {CallsOf(calls.Made)}, the language {CallsOf(plain.Made)}";
                Assert.IsTrue(IsWithin(calls.Made, plain.Made), row);
                foreach (var call in plain.Made.Where(call => !IsGetter(call) && call.Contains($"a{step}", StringComparison.Ordinal)))
                    Assert.IsTrue(calls.Made.Contains(call), row);
            }
        });
    }

    static void AssertOperandsAreLeftAlone<T>(Func<Calls, string, bool?, T> make, Func<T?, string> nameOf, Expression<Func<Operands<T>, T>> lambda, Handing handing)
    {
        var calls = new Calls { Handing = handing };
        var operands = new Operands<T>(calls);
        operands.Set(0, make(calls, "a", true));
        operands.Set(1, make(calls, "b", true));
        var random = new Random(3);
        using (var expression = new ExpressionObserver().Observe(lambda, operands))
        {
            expression.PropertyChanged += (sender, e) => Assert.IsFalse(calls.Disposals.ContainsKey(nameOf(expression.Evaluation.Result)), "what was told of was disposed of");
            for (var i = 0; i < 300; ++i)
            {
                calls.Handing = handing == Handing.Nothing ? (Handing)random.Next(3) : handing;
                operands.Set(random.Next(2), make(calls, $"{i}", states[random.Next(3)]));
                Assert.IsNull(expression.Evaluation.Fault);
                Assert.IsFalse(calls.Disposals.ContainsKey(nameOf(expression.Evaluation.Result)), $"{lambda}, {handing}: what is held was disposed of");
            }
        }
        CollectionAssert.AreEquivalent(calls.Names, calls.Disposals.Keys.ToList(), $"{lambda}, {handing}: an operand was disposed of, or something made was not");
        Assert.IsTrue(calls.Disposals.Values.All(disposals => disposals == 1), $"{lambda}, {handing}: something was disposed of twice");
    }

    [TestMethod]
    [DataRow(Handing.Nothing)]
    [DataRow(Handing.TheLeft)]
    [DataRow(Handing.TheRight)]
    public void AnOperandHandedBackIsNotDisposedOf(Handing handing)
    {
        AssertOperandsAreLeftAlone<Verdict>((calls, name, state) => new Disposed(calls, name, state), value => value!.Name, x => x.A && x.B, handing);
        AssertOperandsAreLeftAlone<Verdict>((calls, name, state) => new Disposed(calls, name, state), value => value!.Name, x => x.A || x.B, handing);
        AssertOperandsAreLeftAlone((calls, name, state) => new Structure(calls, name, state), value => value.Name, x => x.A && x.B, handing);
    }

    [TestMethod]
    [DataRow(Handing.Nothing)]
    [DataRow(Handing.TheLeft)]
    [DataRow(Handing.TheRight)]
    public void AMadeOperandHandedBackIsDisposedOfOnceByWhatMadeIt(Handing handing)
    {
        AssertOperandsAreLeftAlone<Verdict>((calls, name, state) => new Disposed(calls, name, state), value => value!.Name, x => Verdict.Copy(x.A) && Verdict.Copy(x.B), handing);
        AssertOperandsAreLeftAlone<Verdict>((calls, name, state) => new Disposed(calls, name, state), value => value!.Name, x => Verdict.Copy(x.A) || x.B, handing);
        AssertOperandsAreLeftAlone((calls, name, state) => new Structure(calls, name, state), value => value.Name, x => Structure.Copy(x.A) && Structure.Copy(x.B), handing);
    }

    [TestMethod]
    public void LettingGoOfTheObservationInItsOwnHandlerDisposesOfWhatWasMadeOnce()
    {
        var calls = new Calls();
        var operands = OperandsOf(calls, [true, true, true, true]);
        var expression = new ExpressionObserver().Observe(shapes["and, and, and"], operands);
        expression.PropertyChanged += (sender, e) => expression.Dispose();
        operands.Set(0, new Disposed(calls, "a1", true));
        operands.Set(0, new Disposed(calls, "a2", true));
        CollectionAssert.AreEquivalent(calls.Names, calls.Disposals.Keys.ToList());
        Assert.IsTrue(calls.Disposals.Values.All(disposals => disposals == 1));
    }

    [TestMethod]
    public void WhatWasMadeAndIsGivenBackAsTheLeftOperandIsDisposedOfOnceItIsReplaced()
    {
        var calls = new Calls();
        var operands = OperandsOf(calls, [true, false, true, true]);
        using (var expression = new ExpressionObserver().Observe(shapes["and"], operands))
        {
            var made = expression.Evaluation.Result!;
            operands.Set(0, made);
            Assert.AreSame(made, expression.Evaluation.Result);
            Assert.AreEqual(0, calls.Disposals.Count);
            operands.Set(0, new(calls, "a1", false));
            Assert.AreEqual(1, calls.Disposals[made.Name]);
        }
        Assert.AreEqual(1, calls.Disposals.Count);
    }
}
