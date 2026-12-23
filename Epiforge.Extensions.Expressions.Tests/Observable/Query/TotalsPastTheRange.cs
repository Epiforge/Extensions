namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A sum or an average whose total passes the range of its type, or takes up an infinity or a value which is no number, and comes back
/// </summary>
[TestClass]
public class TotalsPastTheRange
{
    /// <summary>
    /// A value of any of the types totaled, in units of which every total within the range is exact, so that what is right doesn't depend on the order it is added up in
    /// </summary>
    readonly record struct Units(long Count, char Kind = ' ')
    {
        public static Units Infinity { get; } = new(0, '+');
        public static Units NegativeInfinity { get; } = new(0, '-');
        public static Units NotANumber { get; } = new(0, 'n');

        public static implicit operator Units(long count) =>
            new(count);
    }

    sealed class Measure<T>(long most, long least, Func<Units, T> of, Func<T, T, T> add, Func<T, bool> isInRange, Func<T, int, T>? divide = null)
    {
        public Func<T, T, T> Add { get; } = add;
        public Func<T, int, T>? Divide { get; } = divide;
        public Func<T, bool> IsInRange { get; } = isInRange;
        public long Least { get; } = least;
        public long Most { get; } = most;
        public Func<Units, T> Of { get; } = of;
    }

    sealed class Element<T>(T value) :
        PropertyChangeNotifier
    {
        int divisor = 1;
        int gate = 1;
        T value = value;

        public int Divisor
        {
            get => divisor;
            set => SetBackedProperty(ref divisor, in value);
        }

        public int Gate
        {
            get => gate;
            set => SetBackedProperty(ref gate, in value);
        }

        public T Value
        {
            get => value;
            set => SetBackedProperty(ref this.value, in value);
        }
    }

    sealed class Slot(Units units, int key)
    {
        public int Divisor { get; set; } = 1;
        public int Gate { get; set; } = 1;
        public int Key { get; } = key;
        public Units Units { get; set; } = units;
    }

    /// <summary>
    /// A total and what it is taken over, checked after each change against the values read afresh
    /// </summary>
    abstract class Totaled :
        IDisposable
    {
        protected readonly List<Slot> slots = [];
        int nextKey;

        public abstract long Least { get; }
        public abstract long Most { get; }

        public int Count =>
            slots.Count;

        public Units this[int index] =>
            slots[index].Units;

        public abstract void Dispose();

        public abstract void AssertIsPast(string when);

        public abstract void AssertIsWithin(string when);

        /// <summary>
        /// Makes a change and checks what is shown of it, where what leaves and what comes in its place are given for a change the running total takes, and not for one after which everything is read afresh
        /// </summary>
        protected abstract void Change(string when, IReadOnlyList<Units>? left, IReadOnlyList<Units>? came, Action change);

        protected abstract void DoAdd(Slot slot);
        protected abstract void DoAddRange(IReadOnlyList<Slot> added);
        protected abstract void DoMove(int from, int to);
        protected abstract void DoRemoveAt(int index);
        protected abstract void DoRemoveRange(int index, int count);
        protected abstract void DoReplaceRange(int index, IReadOnlyList<Slot> replacements);
        protected abstract void DoReset();
        protected abstract void DoSet(int index, Slot slot);
        protected abstract void DoSetDivisor(int index, int divisor);
        protected abstract void DoSetGate(int index, int gate);
        protected abstract void DoSetThrough(int index, Units units);

        protected Slot Make(Units units) =>
            new(units, nextKey++);

        public void Add(Units units)
        {
            var slot = Make(units);
            Change($"add {units}", [], [units], () =>
            {
                slots.Add(slot);
                DoAdd(slot);
            });
        }

        public void AddRange(params Units[] added)
        {
            var arriving = added.Select(Make).ToList();
            Change($"add {string.Join(", ", added)}", [], added, () =>
            {
                slots.AddRange(arriving);
                DoAddRange(arriving);
            });
        }

        public void Move(int from, int to) =>
            Change($"move {from} to {to}", [], [], () =>
            {
                var slot = slots[from];
                slots.RemoveAt(from);
                slots.Insert(to, slot);
                DoMove(from, to);
            });

        public void RemoveAt(int index) =>
            Change($"remove at {index}", [slots[index].Units], [], () =>
            {
                DoRemoveAt(index);
                slots.RemoveAt(index);
            });

        public void RemoveRange(int index, int count) =>
            Change($"remove {count} at {index}", [.. slots.Skip(index).Take(count).Select(slot => slot.Units)], [], () =>
            {
                DoRemoveRange(index, count);
                slots.RemoveRange(index, count);
            });

        public void ReplaceRange(int index, params Units[] replacements)
        {
            var arriving = replacements.Select((units, i) => new Slot(units, slots[index + i].Key)).ToList();
            Change($"replace at {index} with {string.Join(", ", replacements)}", [.. slots.Skip(index).Take(replacements.Length).Select(slot => slot.Units)], replacements, () =>
            {
                for (var i = 0; i < arriving.Count; ++i)
                    slots[index + i] = arriving[i];
                DoReplaceRange(index, arriving);
            });
        }

        public void Reset(params Units[] replacements)
        {
            var arriving = replacements.Select(Make).ToList();
            Change($"reset to {string.Join(", ", replacements)}", null, null, () =>
            {
                slots.Clear();
                slots.AddRange(arriving);
                DoReset();
            });
        }

        public void Set(int index, Units units)
        {
            var slot = new Slot(units, slots[index].Key);
            Change($"set {index} to {units}", [slots[index].Units], [units], () =>
            {
                slots[index] = slot;
                DoSet(index, slot);
            });
        }

        public void SetDivisor(int index, int divisor) =>
            Change($"set the divisor of {index} to {divisor}", null, null, () =>
            {
                slots[index].Divisor = divisor;
                DoSetDivisor(index, divisor);
            });

        public void SetGate(int index, int gate) =>
            Change($"set the gate of {index} to {gate}", null, null, () =>
            {
                slots[index].Gate = gate;
                DoSetGate(index, gate);
            });

        public void SetThrough(int index, Units units) =>
            Change($"have {index} become {units}", [slots[index].Units], [units], () =>
            {
                slots[index].Units = units;
                DoSetThrough(index, units);
            });
    }

    sealed class Totaled<T> :
        Totaled
    {
        public Totaled(Measure<T> measure, string scalar, string source, bool observesElementsDirectly, Units[] units)
        {
            this.measure = measure;
            isAverage = scalar == "average";
            this.source = source;
            slots.AddRange(units.Select(Make));
            var expressionObserver = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly });
            var observer = new CollectionObserver(expressionObserver);
            observer.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                reports.Add($"{e.Kind}: {e.Exception.Message}");
            };
            expressionObserver.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                reports.Add($"{e.Kind}: {e.Exception.Message}");
            };
            if (source == "values")
            {
                values.Reset(slots.Select(slot => measure.Of(slot.Units)));
                var query = Keep(observer.ObserveReadOnlyList(values));
                total = isAverage ? query.ObserveAverage() : query.ObserveSum();
            }
            else if (source == "dictionary")
            {
                pairs.Reset(slots.ToDictionary(slot => slot.Key, MakeElement));
                var query = Keep(observer.ObserveReadOnlyDictionary(pairs));
                total = isAverage ? query.ObserveAverage((key, element) => Passed(element.Value, 12 / element.Divisor)) : query.ObserveSum((key, element) => Passed(element.Value, 12 / element.Divisor));
            }
            else
            {
                elements.Reset(slots.Select(MakeElement));
                var query = Keep(observer.ObserveReadOnlyList(elements));
                if (source == "filtered")
                    query = Keep(query.ObserveWhere(element => 12 / element.Gate > 4));
                total = isAverage ? query.ObserveAverage(element => Passed(element.Value, 12 / element.Divisor)) : query.ObserveSum(element => Passed(element.Value, 12 / element.Divisor));
            }
            made.Add(total);
            total.PropertyChanging += (_, e) =>
            {
                if (e.PropertyName == nameof(total.Evaluation))
                    ++changing;
            };
            total.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(total.Evaluation))
                    announced.Add(total.Evaluation);
            };
            Check("as it was built", false);
        }

        readonly List<(Exception? Fault, T Result)> announced = [];
        int changing;
        readonly ObservableRangeCollection<Element<T>> elements = [];
        readonly bool isAverage;
        readonly List<IDisposable> made = [];
        readonly Measure<T> measure;
        readonly ObservableDictionary<int, Element<T>> pairs = [];
        readonly List<string> reports = [];
        readonly string source;
        readonly IObservableScalarQuery<T> total;
        readonly ObservableRangeCollection<T> values = [];

        public override long Least =>
            measure.Least;

        public override long Most =>
            measure.Most;

        IEnumerable<Slot> Included =>
            source == "filtered" ? slots.Where(slot => slot.Gate is 1 or 2) : slots;

        static TValue Passed<TValue>(TValue value, int quotient) =>
            value;

        public override void AssertIsPast(string when) =>
            Assert.IsTrue(total.Evaluation.Fault is OverflowException || total.Evaluation.Fault is null && !measure.IsInRange(total.Evaluation.Result), $"{when}: the total was {total.Evaluation} rather than past the range");

        public override void AssertIsWithin(string when) =>
            Assert.IsTrue(total.Evaluation.Fault is null && measure.IsInRange(total.Evaluation.Result), $"{when}: the total was {total.Evaluation} rather than within the range");

        public override void Dispose()
        {
            made.Reverse();
            made.ForEach(each => each.Dispose());
            made.Clear();
        }

        TDisposable Keep<TDisposable>(TDisposable disposable)
            where TDisposable : IDisposable
        {
            made.Add(disposable);
            return disposable;
        }

        Element<T> MakeElement(Slot slot) =>
            new(measure.Of(slot.Units));

        bool Fits(System.Numerics.BigInteger count) =>
            count >= measure.Least && count <= measure.Most;

        bool IsOrdinary() =>
            total.Evaluation.Fault is null && measure.IsInRange(total.Evaluation.Result) && slots.All(slot => slot.Units.Kind == ' ');

        bool FitsThroughout(IReadOnlyList<Units> units) =>
            Enumerable.Range(1, units.Count).All(count => Fits(Sum(units.Take(count))));

        static System.Numerics.BigInteger Sum(IEnumerable<Units> units) =>
            units.Aggregate(System.Numerics.BigInteger.Zero, (sum, each) => sum + each.Count);

        System.Numerics.BigInteger Sum() =>
            Included.Aggregate(System.Numerics.BigInteger.Zero, (sum, slot) => sum + slot.Units.Count);

        protected override void Change(string when, IReadOnlyList<Units>? left, IReadOnlyList<Units>? came, Action change)
        {
            var runs = left is not null && came is not null && source != "filtered" && (source != "dictionary" || left.Count < 2 && came.Count < 2) && IsOrdinary() && came.All(units => units.Kind == ' ') && FitsThroughout(left) && Fits(Sum() - Sum(left)) && FitsThroughout(came);
            var before = total.Evaluation;
            announced.Clear();
            changing = 0;
            change();
            var after = total.Evaluation;
            Check(when, runs && Fits(Sum()));
            var isChanged = !ReferenceEquals(before.Fault, after.Fault) || !EqualityComparer<T>.Default.Equals(before.Result, after.Result);
            if (source == "dictionary")
            {
                var last = before;
                foreach (var evaluation in announced)
                {
                    Assert.IsFalse(ReferenceEquals(last.Fault, evaluation.Fault) && EqualityComparer<T>.Default.Equals(last.Result, evaluation.Result), $"{when}: {evaluation} was announced again");
                    last = evaluation;
                }
            }
            else
                Assert.AreEqual(isChanged ? 1 : 0, announced.Count, $"{when}: {string.Join(", ", announced)} were announced as {before} became {after}");
            Assert.AreEqual(announced.Count, changing, $"{when}: what was to change was not announced once for each change");
            if (isChanged)
                Assert.AreEqual(after, announced[^1], when);
        }

        /// <summary>
        /// Checks what the query shows against the values read afresh, from left to right: it is to show their total where that has one, or where the running total was right before the change and goes on being within the range, and otherwise what reading them afresh comes to
        /// </summary>
        void Check(string when, bool runs)
        {
            Assert.AreEqual(string.Empty, string.Join("; ", reports), when);
            var (fault, result) = total.Evaluation;
            if (slots.Any(slot => slot.Gate == 0) && source == "filtered" || Included.Any(slot => slot.Divisor == 0))
            {
                Assert.IsNotNull(fault, $"{when}: the fault of what is totaled was not shown");
                Assert.IsNotInstanceOfType<OverflowException>(fault, $"{when}: the total's own fault was shown in place of that of what is totaled");
                return;
            }
            var count = Included.Count();
            if (isAverage && count == 0)
            {
                Assert.IsInstanceOfType<InvalidOperationException>(fault, when);
                return;
            }
            if (source == "dictionary" && !runs && (fault is OverflowException || fault is null && !measure.IsInRange(result)) && slots.All(slot => slot.Units.Kind == ' ') && (!Fits(slots.Where(slot => slot.Units.Count > 0).Aggregate(System.Numerics.BigInteger.Zero, (sum, slot) => sum + slot.Units.Count)) || !Fits(slots.Where(slot => slot.Units.Count < 0).Aggregate(System.Numerics.BigInteger.Zero, (sum, slot) => sum + slot.Units.Count))))
                return;
            T read;
            try
            {
                read = Included.Aggregate(default(T)!, (sum, slot) => measure.Add(sum, measure.Of(slot.Units)));
            }
            catch (OverflowException)
            {
                if (!runs)
                {
                    if (fault is null && source == "dictionary")
                        AssertIsExact();
                    else
                        Assert.IsInstanceOfType<OverflowException>(fault, $"{when}: {result} was shown where the total is past the range");
                    return;
                }
                read = default!;
            }
            if (runs || measure.IsInRange(read) || source == "dictionary" && fault is null && measure.IsInRange(result))
                AssertIsExact();
            else
            {
                Assert.IsNull(fault, when);
                Assert.AreEqual(isAverage ? measure.Divide!(read, count) : read, result, when);
            }

            void AssertIsExact()
            {
                Assert.IsTrue(Fits(Sum()), $"{when}: {result} was shown where the total is past the range");
                var exact = measure.Of((long)Sum());
                Assert.IsNull(fault, $"{when}: the total was faulted though it has a value");
                Assert.AreEqual(isAverage ? measure.Divide!(exact, count) : exact, result, when);
            }
        }

        protected override void DoAdd(Slot slot)
        {
            if (source == "values")
                values.Add(measure.Of(slot.Units));
            else if (source == "dictionary")
                pairs.Add(slot.Key, MakeElement(slot));
            else
                elements.Add(MakeElement(slot));
        }

        protected override void DoAddRange(IReadOnlyList<Slot> added)
        {
            if (source == "values")
                values.AddRange(added.Select(slot => measure.Of(slot.Units)));
            else if (source == "dictionary")
                pairs.AddRange(added.Select(slot => new KeyValuePair<int, Element<T>>(slot.Key, MakeElement(slot))));
            else
                elements.AddRange(added.Select(MakeElement));
        }

        protected override void DoMove(int from, int to)
        {
            if (source == "values")
                values.Move(from, to);
            else if (source != "dictionary")
                elements.Move(from, to);
        }

        protected override void DoRemoveAt(int index)
        {
            if (source == "values")
                values.RemoveAt(index);
            else if (source == "dictionary")
                pairs.Remove(slots[index].Key);
            else
                elements.RemoveAt(index);
        }

        protected override void DoRemoveRange(int index, int count)
        {
            if (source == "values")
                values.RemoveRange(index, count);
            else if (source == "dictionary")
                pairs.RemoveRange(slots.Skip(index).Take(count).Select(slot => slot.Key).ToList());
            else
                elements.RemoveRange(index, count);
        }

        protected override void DoReplaceRange(int index, IReadOnlyList<Slot> replacements)
        {
            if (source == "values")
                values.ReplaceRange(index, replacements.Count, replacements.Select(slot => measure.Of(slot.Units)));
            else if (source == "dictionary")
                pairs.ReplaceRange(replacements.Select(slot => new KeyValuePair<int, Element<T>>(slot.Key, MakeElement(slot))));
            else
                elements.ReplaceRange(index, replacements.Count, replacements.Select(MakeElement));
        }

        protected override void DoReset()
        {
            if (source == "values")
                values.Reset(slots.Select(slot => measure.Of(slot.Units)));
            else if (source == "dictionary")
                pairs.Reset(slots.ToDictionary(slot => slot.Key, MakeElement));
            else
                elements.Reset(slots.Select(MakeElement));
        }

        protected override void DoSet(int index, Slot slot)
        {
            if (source == "values")
                values[index] = measure.Of(slot.Units);
            else if (source == "dictionary")
                pairs[slot.Key] = MakeElement(slot);
            else
                elements[index] = MakeElement(slot);
        }

        Element<T> ElementAt(int index) =>
            source == "dictionary" ? pairs[slots[index].Key] : elements[index];

        protected override void DoSetDivisor(int index, int divisor) =>
            ElementAt(index).Divisor = divisor;

        protected override void DoSetGate(int index, int gate) =>
            ElementAt(index).Gate = gate;

        protected override void DoSetThrough(int index, Units units)
        {
            if (source == "values")
                values[index] = measure.Of(units);
            else
                ElementAt(index).Value = measure.Of(units);
        }
    }

    const long doubleMost = (1L << 52) - 1;
    static readonly double doubleUnit = Math.Pow(2, 972);
    static readonly float floatUnit = (float)Math.Pow(2, 105);

    static double DoubleOf(Units units) =>
        units.Kind switch
        {
            '+' => double.PositiveInfinity,
            '-' => double.NegativeInfinity,
            'n' => double.NaN,
            _ => units.Count * doubleUnit
        };

    static float FloatOf(Units units) =>
        units.Kind == ' ' ? units.Count * floatUnit : (float)DoubleOf(units);

    static Half HalfOf(Units units) =>
        units.Kind == ' ' ? (Half)(units.Count * 64f) : (Half)DoubleOf(units);

    static Totaled Observe(string type, string scalar, string source, bool observesElementsDirectly, params Units[] units) =>
        type switch
        {
            "decimal" => new Totaled<decimal>(new((1L << 56) - 1, 1 - (1L << 56), units => units.Count * (decimal)(1L << 40), (x, y) => x + y, _ => true, (x, count) => x / count), scalar, source, observesElementsDirectly, units),
            "time span" => new Totaled<TimeSpan>(new((1L << 43) - 1, -(1L << 43), units => new(units.Count * (1L << 20)), (x, y) => x + y, _ => true), scalar, source, observesElementsDirectly, units),
            "double" => new Totaled<double>(new(doubleMost, -doubleMost, DoubleOf, (x, y) => x + y, double.IsFinite, (x, count) => x / count), scalar, source, observesElementsDirectly, units),
            "float" => new Totaled<float>(new((1L << 23) - 1, 1 - (1L << 23), FloatOf, (x, y) => x + y, float.IsFinite, (x, count) => x / count), scalar, source, observesElementsDirectly, units),
            "half" => new Totaled<Half>(new(1023, -1023, HalfOf, (x, y) => (Half)((float)x + (float)y), Half.IsFinite), scalar, source, observesElementsDirectly, units),
            "complex" => new Totaled<System.Numerics.Complex>(new(doubleMost, -doubleMost, units => new(DoubleOf(units), units.Kind == ' ' ? -DoubleOf(units) : 0), (x, y) => x + y, System.Numerics.Complex.IsFinite), scalar, source, observesElementsDirectly, units),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

    static readonly (string Type, string Scalar)[] totals =
    [
        ("decimal", "sum"),
        ("decimal", "average"),
        ("time span", "sum"),
        ("double", "sum"),
        ("double", "average"),
        ("float", "sum"),
        ("float", "average"),
#if IS_NET_7_0_OR_GREATER
        ("half", "sum"),
#endif
        ("complex", "sum")
    ];

    static IEnumerable<object[]> OverEverySource() =>
        from total in totals
        from source in new[] { "values", "elements", "dictionary" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { total.Type, total.Scalar, source, observesElementsDirectly };

    static IEnumerable<object[]> OverEverySourceOfInfinities() =>
        OverEverySource().Where(row => row[0] is "double" or "float" or "half" or "complex");

    static IEnumerable<object[]> OverElements() =>
        from total in totals
        from observesElementsDirectly in new[] { false, true }
        select new object[] { total.Type, total.Scalar, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void ATotalPastTheRangeIsRightOnceItsValuesFitAgain(string type, string scalar, string source, bool observesElementsDirectly)
    {
        using var total = Observe(type, scalar, source, observesElementsDirectly, 1, 2, 3);
        var most = total.Most;
        total.Set(0, most);
        total.Set(1, most);
        total.AssertIsPast("two of the most");
        total.Add(5);
        total.Move(3, 0);
        total.SetThrough(2, 7);
        total.AssertIsPast("one of the most and others");
        total.Set(1, 1);
        total.AssertIsWithin("back again");
        total.Add(6);
        total.RemoveAt(0);
        total.SetThrough(0, -most);
        total.SetThrough(1, -most);
        total.AssertIsPast("two of the least");
        total.RemoveAt(0);
        total.RemoveAt(0);
        total.AssertIsWithin("once both had left");
        total.AddRange(most, 4, most);
        total.AssertIsPast("several added in one change");
        total.RemoveRange(1, total.Count - 1);
        total.AssertIsWithin("several removed in one change");
        total.Reset(1, 2, 3);
        total.ReplaceRange(0, most, most);
        total.AssertIsPast("several replaced in one change");
        total.ReplaceRange(0, 4, 5);
        total.AssertIsWithin("several replaced in one change again");
        total.Reset(most, most);
        total.AssertIsPast("after a reset");
        total.Reset(8, 9);
        total.AssertIsWithin("after a reset again");
        total.Reset();
        total.Add(4);
        total.AssertIsWithin("once emptied and filled");
        total.Reset(most, most);
        total.Reset();
        total.Add(4);
        total.AssertIsWithin("once emptied and filled from past the range");
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySourceOfInfinities), DynamicDataSourceType.Method)]
    public void ATotalWhichIsNotFiniteIsRightOnceItsValuesAreFinite(string type, string scalar, string source, bool observesElementsDirectly)
    {
        foreach (var value in new[] { Units.Infinity, Units.NegativeInfinity, Units.NotANumber })
        {
            using var total = Observe(type, scalar, source, observesElementsDirectly, 1, 2, 3);
            total.Set(1, value);
            total.AssertIsPast("one set");
            total.Add(5);
            total.Move(0, 2);
            total.Set(0, 2);
            total.AssertIsWithin("one set back");
            total.SetThrough(1, value);
            total.SetThrough(2, Units.Infinity);
            total.SetThrough(1, 4);
            total.AssertIsPast("one of two become finite");
            total.RemoveAt(2);
            total.AssertIsWithin("one removed");
            total.AddRange(value, 3, value);
            total.AssertIsPast("several added in one change");
            total.RemoveRange(3, total.Count - 3);
            total.AssertIsWithin("several removed in one change");
            total.ReplaceRange(0, value, 1);
            total.AssertIsPast("several replaced in one change");
            total.ReplaceRange(0, 5, 1);
            total.AssertIsWithin("several replaced in one change again");
            total.Reset(value);
            total.AssertIsPast("after a reset");
            total.Reset(4);
            total.AssertIsWithin("after a reset again");
        }
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void ATotalBuiltPastTheRangeIsRightOnceItsValuesFit(string type, string scalar, string source, bool observesElementsDirectly)
    {
        using var total = Observe(type, scalar, source, observesElementsDirectly, 1);
        var most = total.Most;
        using var built = Observe(type, scalar, source, observesElementsDirectly, most, most, 1);
        built.AssertIsPast("as built");
        built.SetThrough(0, 2);
        built.AssertIsPast("one of the most and others");
        built.RemoveAt(1);
        built.AssertIsWithin("once the other had left");
    }

    /// <summary>
    /// The running total has no fault for values which, read afresh from left to right, pass the range on the way, and values which do not are read afresh where the running total passes it
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(OverElements), DynamicDataSourceType.Method)]
    public void ATotalIsShownWhereEitherWayOfTakingItHasOne(string type, string scalar, bool observesElementsDirectly)
    {
        using var total = Observe(type, scalar, "elements", observesElementsDirectly, 0, 0, 1);
        var most = total.Most;
        total.Set(2, -most);
        total.Set(0, most);
        total.Set(1, most);
        total.AssertIsWithin("only the running total has a value");
        total.Reset(most, most, -most);
        total.AssertIsPast("the same values read afresh");
        total.Move(2, 0);
        total.AssertIsWithin("the same values read afresh in another order");
        total.Reset(most, -5);
        total.ReplaceRange(0, most - 1, 1);
        total.Reset(-5, most);
        total.Set(0, 0);
        total.AssertIsWithin("the running total stays within the range");
        total.Reset(5, -most, most);
        total.Set(1, -4);
        total.AssertIsPast("neither has a value");
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void ATotalAgreesWithItsValuesReadAfreshThroughChangesNearTheEdges(string type, string scalar, string source, bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 6; ++seed)
        {
            var random = new Random(seed);
            using var total = Observe(type, scalar, source, observesElementsDirectly, 1, 2, 3);
            Units next() =>
                random.Next(8) switch
                {
                    0 => total.Most - random.Next(3),
                    1 => -(total.Most - random.Next(3)),
                    2 => total.Most / 2 + random.Next(3),
                    3 => -(total.Most / 2 + random.Next(3)),
                    _ => random.Next(-9, 10)
                };
            for (var step = 0; step < 150; ++step)
                switch (random.Next(12))
                {
                    case 0:
                    case 1:
                        if (total.Count < 7)
                            total.Add(next());
                        break;
                    case 2:
                    case 3:
                        if (total.Count > 0)
                            total.RemoveAt(random.Next(total.Count));
                        break;
                    case 4:
                    case 5:
                        if (total.Count > 0)
                            total.Set(random.Next(total.Count), next());
                        break;
                    case 6:
                    case 7:
                        if (total.Count > 0)
                            total.SetThrough(random.Next(total.Count), next());
                        break;
                    case 8:
                        if (total.Count > 1)
                            total.Move(random.Next(total.Count), random.Next(total.Count));
                        break;
                    case 9:
                        if (total.Count < 6)
                            total.AddRange(next(), next());
                        else
                            total.RemoveRange(1, 3);
                        break;
                    case 10:
                        if (total.Count > 1)
                            total.ReplaceRange(random.Next(total.Count - 1), next(), next());
                        break;
                    default:
                        if (random.Next(3) == 0)
                            total.Reset(next(), next(), next());
                        break;
                }
        }
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void AFaultOfAnElementIsShownWhileItStandsAndThenTheTotals(string type, string scalar, string source, bool observesElementsDirectly)
    {
        if (source == "values")
            return;
        using var total = Observe(type, scalar, source, observesElementsDirectly, 1, 2, 3);
        var most = total.Most;
        total.Set(0, most);
        total.Set(1, most);
        total.SetDivisor(2, 0);
        total.SetThrough(1, 2);
        total.SetThrough(0, 1);
        total.SetDivisor(2, 1);
        total.AssertIsWithin("the total had come back before the fault cleared");
        total.SetDivisor(2, 0);
        total.Set(0, most);
        total.Set(1, most);
        total.SetDivisor(2, 1);
        total.AssertIsPast("the total had passed the range before the fault cleared");
        total.SetDivisor(2, 0);
        total.SetDivisor(2, 1);
        total.AssertIsPast("the fault came and went with the total past the range");
        total.Set(0, 1);
        total.Set(1, 2);
        total.AssertIsWithin("the total came back after the fault had cleared");
        total.SetDivisor(1, 0);
        total.AddRange(most, most);
        total.RemoveAt(1);
        total.AssertIsPast("the faulted element left");
        total.RemoveRange(2, 2);
        total.AssertIsWithin("the most left");
    }

    [TestMethod]
    [DynamicData(nameof(OverElements), DynamicDataSourceType.Method)]
    public void AFaultOfTheSourceIsShownWhileItStandsAndThenTheTotals(string type, string scalar, bool observesElementsDirectly)
    {
        using var total = Observe(type, scalar, "filtered", observesElementsDirectly, 1, 2, 3);
        var most = total.Most;
        total.SetGate(2, 3);
        total.Set(0, most);
        total.Set(1, most);
        total.SetGate(2, 0);
        total.SetThrough(1, 2);
        total.SetThrough(0, 1);
        total.SetGate(2, 3);
        total.AssertIsWithin("the total had come back before the fault cleared");
        total.SetGate(2, 0);
        total.SetThrough(0, most);
        total.SetThrough(1, most);
        total.SetGate(2, 3);
        total.AssertIsPast("the total had passed the range before the fault cleared");
        total.SetGate(2, 0);
        total.SetGate(2, 3);
        total.AssertIsPast("the fault came and went with the total past the range");
        total.SetThrough(0, 1);
        total.SetThrough(1, 2);
        total.AssertIsWithin("the total came back after the fault had cleared");
    }

    [TestMethod]
    [DataRow("sum", false)]
    [DataRow("sum", true)]
    [DataRow("average", false)]
    [DataRow("average", true)]
    public void AFaultStandingThroughChangesIsTheOneFault(string scalar, bool observesElementsDirectly)
    {
        var values = new ObservableRangeCollection<decimal>([decimal.MaxValue, decimal.MaxValue]);
        using var query = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(values);
        using var total = scalar == "sum" ? query.ObserveSum() : query.ObserveAverage();
        var fault = total.Evaluation.Fault;
        Assert.IsInstanceOfType<OverflowException>(fault);
        values.Add(1);
        values.Move(0, 2);
        Assert.AreSame(fault, total.Evaluation.Fault);
    }

    [TestMethod]
    [DataRow("sum")]
    [DataRow("average")]
    public void ATotalPastTheRangeIsLetGoOfWithoutAWord(string scalar)
    {
        var reports = 0;
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        var values = new ObservableRangeCollection<decimal>([1, 2]);
        var query = observer.ObserveReadOnlyList(values);
        var total = scalar == "sum" ? query.ObserveSum() : query.ObserveAverage();
        values.Reset([decimal.MaxValue, decimal.MaxValue]);
        Assert.IsInstanceOfType<OverflowException>(total.Evaluation.Fault);
        total.Dispose();
        values.Add(decimal.MaxValue);
        query.Dispose();
        values.Clear();
        Assert.AreEqual(0, reports);
        Assert.AreEqual(0, observer.CachedObservableQueries);
    }

    /// <summary>
    /// The number of the elements of an average of a narrow type is past the range of the type, which the elements leaving puts right
    /// </summary>
    [TestMethod]
    public void AnAverageOfMoreElementsThanItsTypeCountsIsFaultedUntilTheyLeave()
    {
        var reports = 0;
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        var values = new ObservableRangeCollection<short>(Enumerable.Repeat((short)0, short.MaxValue));
        using var query = observer.ObserveReadOnlyList(values);
        using var average = query.ObserveAverage();
        Assert.AreEqual((null, (short)0), average.Evaluation);
        values.Add(0);
        Assert.IsInstanceOfType<OverflowException>(average.Evaluation.Fault);
        values.RemoveAt(0);
        Assert.AreEqual((null, (short)0), average.Evaluation);
        Assert.AreEqual(0, reports);
    }

    [TestMethod]
    [DataRow("sum")]
    [DataRow("average")]
    public void TotalsBuiltAndLetGoOfAsTheirValuesPassTheRangeEndRight(string scalar)
    {
        var reports = new ConcurrentQueue<string>();
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception.Message}");
        };
        var values = new ObservableRangeCollection<decimal>([1, 2, 3]);
        using var query = observer.ObserveReadOnlyList(values);
        Exception? thrown = null;
        var changing = new Thread(() =>
        {
            try
            {
                for (var i = 0; i < 500; ++i)
                {
                    values[0] = decimal.MaxValue;
                    values.Add(decimal.MaxValue);
                    values[0] = 1;
                    values.RemoveAt(3);
                }
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }) { IsBackground = true };
        changing.Start();
        var totals = new List<IObservableScalarQuery<decimal>>();
        for (var i = 0; i < 40; ++i)
        {
            var offset = i;
            var total = scalar == "sum" ? query.ObserveSum(value => value + offset - offset) : query.ObserveAverage(value => value + offset - offset);
            if (i % 2 == 0)
                total.Dispose();
            else
                totals.Add(total);
        }
        Assert.IsTrue(changing.Join(TimeSpan.FromSeconds(60)), "the changes never ended");
        Assert.IsNull(thrown);
        foreach (var total in totals)
        {
            Assert.AreEqual((null, scalar == "sum" ? 6 : 2), total.Evaluation);
            total.Dispose();
        }
        Assert.AreEqual(string.Empty, string.Join("; ", reports.Distinct()));
    }

    /// <summary>
    /// An amount of the consumer's own, whose addition refuses another currency, or waits where it is to
    /// </summary>
    readonly record struct Money(int Amount, string? Currency)
    {
        [ThreadStatic]
        static bool isToWait;

        public static bool IsToWait
        {
            get => isToWait;
            set => isToWait = value;
        }

        static string? Shared(Money left, Money right)
        {
            if (IsToWait)
            {
                IsToWait = false;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }
            return left.Currency is null || right.Currency is null || left.Currency == right.Currency ? left.Currency ?? right.Currency : throw new NotSupportedException("the currencies differ");
        }

        public static Money operator +(Money left, Money right) =>
            new(left.Amount + right.Amount, Shared(left, right));

        public static Money operator -(Money left, Money right) =>
            new(left.Amount - right.Amount, Shared(left, right));
    }

    [TestMethod]
    public void WhatTheConsumersOwnArithmeticThrowsIsTheTotalsFaultUntilItNoLongerDoes()
    {
        var reports = 0;
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        var values = new ObservableRangeCollection<Money>([new(1, "USD"), new(2, "USD")]);
        using var query = observer.ObserveReadOnlyList(values);
        using var sum = query.ObserveSum();
        values[0] = new(5, "EUR");
        Assert.IsInstanceOfType<NotSupportedException>(sum.Evaluation.Fault);
        values[1] = new(6, "EUR");
        Assert.AreEqual((null, new Money(11, "EUR")), sum.Evaluation);
        Assert.AreEqual(0, reports);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnInterruptOfTheConsumersOwnArithmeticIsNoFaultOfTheTotal(bool isReset)
    {
        var reports = 0;
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        var values = new ObservableRangeCollection<Money>([new(1, "USD"), new(2, "USD")]);
        using var query = observer.ObserveReadOnlyList(values);
        using var sum = query.ObserveSum();
        var (threw, met) = InterruptedPlays.OnAThread(() =>
        {
            Money.IsToWait = true;
            if (isReset)
                values.Reset([new(3, "USD"), new(4, "USD")]);
            else
                values[0] = new(5, "USD");
        });
        Assert.IsNull(threw);
        Assert.IsTrue(met);
        Assert.AreEqual((null, new Money(7, "USD")), sum.Evaluation);
        values.Add(new(1, "USD"));
        Assert.AreEqual((null, new Money(8, "USD")), sum.Evaluation);
        Assert.AreEqual(0, reports);
    }
}
