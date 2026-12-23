namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Sums and averages of values some of which may be null, which are passed over as LINQ passes them over
/// </summary>
[TestClass]
public class TotalsOfNullableValues
{
    sealed class Element<T>(T? value) :
        PropertyChangeNotifier
        where T : struct
    {
        T? value = value;

        public T? Value
        {
            get => value;
            set => SetBackedProperty(ref this.value, in value);
        }
    }

    /// <summary>
    /// A total and what it is taken over, checked after each change against what LINQ makes of the same values
    /// </summary>
    abstract class Totaled :
        IDisposable
    {
        public abstract int Count { get; }

        public abstract void Add(int? value);
        public abstract void AddRange(params int?[] values);
        public abstract void Dispose();
        public abstract void Move(int from, int to);
        public abstract void RemoveAt(int index);
        public abstract void RemoveRange(int index, int count);
        public abstract void ReplaceRange(int index, params int?[] values);
        public abstract void Reset(params int?[] values);
        public abstract void Set(int index, int? value);
        public abstract void SetThrough(int index, int? value);
    }

    sealed class Totaled<T> :
        Totaled
        where T : struct
    {
        public Totaled(Func<int, T> of, Func<IEnumerable<T?>, T?> expected, bool isAverage, string source, bool observesElementsDirectly, int?[] initial)
        {
            this.expected = expected;
            this.of = of;
            this.source = source;
            var observer = ElementObservation.Observer(observesElementsDirectly);
            observer.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                reports.Add($"{e.Kind}: {e.Exception.Message}");
            };
            held.AddRange(initial.Select(Make));
            keys.AddRange(initial.Select(_ => nextKey++));
            Fill();
            if (source == "values")
            {
                var query = observer.ObserveReadOnlyList(values);
                made.Add(query);
                total = isAverage ? query.ObserveAverage() : query.ObserveSum();
            }
            else if (source == "elements")
            {
                var query = observer.ObserveReadOnlyList(elements);
                made.Add(query);
                total = isAverage ? query.ObserveAverage(element => element.Value) : query.ObserveSum(element => element.Value);
            }
            else
            {
                var query = observer.ObserveReadOnlyDictionary(pairs);
                made.Add(query);
                total = isAverage ? query.ObserveAverage((key, element) => element.Value) : query.ObserveSum((key, element) => element.Value);
            }
            made.Add(total);
            total.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(total.Evaluation))
                    ++announced;
            };
            Check("as it was built");
        }

        int announced;
        readonly ObservableRangeCollection<Element<T>> elements = [];
        readonly Func<IEnumerable<T?>, T?> expected;
        readonly List<Element<T>> held = [];
        readonly List<int> keys = [];
        readonly List<IDisposable> made = [];
        int nextKey;
        readonly Func<int, T> of;
        readonly ObservableDictionary<int, Element<T>> pairs = [];
        readonly List<string> reports = [];
        readonly string source;
        readonly IObservableScalarQuery<T?> total;
        readonly ObservableRangeCollection<T?> values = [];

        public override int Count =>
            held.Count;

        T? Of(int? value) =>
            value is { } number ? of(number) : null;

        Element<T> Make(int? value) =>
            new(Of(value));

        void Fill()
        {
            if (source == "values")
                values.Reset(held.Select(element => element.Value));
            else if (source == "elements")
                elements.Reset(held);
            else
                pairs.Reset(held.Select((element, index) => (element, key: keys[index])).ToDictionary(pair => pair.key, pair => pair.element));
        }

        void Check(string when)
        {
            Assert.AreEqual(string.Empty, string.Join("; ", reports), when);
            Assert.AreEqual((null, expected(held.Select(element => element.Value))), total.Evaluation, $"{when}, leaving {string.Join(", ", held.Select(element => element.Value?.ToString() ?? "null"))}");
        }

        void Change(string when, Action change)
        {
            var before = total.Evaluation;
            announced = 0;
            change();
            Check(when);
            if (source != "dictionary")
                Assert.AreEqual(before.Equals(total.Evaluation) ? 0 : 1, announced, when);
        }

        public override void Add(int? value) =>
            AddRange(value);

        public override void AddRange(params int?[] added) =>
            Change($"add {added.Length}", () =>
            {
                var arriving = added.Select(Make).ToList();
                held.AddRange(arriving);
                keys.AddRange(arriving.Select(_ => nextKey++));
                if (source == "values")
                {
                    if (added.Length == 1)
                        values.Add(arriving[0].Value);
                    else
                        values.AddRange(arriving.Select(element => element.Value));
                }
                else if (source == "elements")
                {
                    if (added.Length == 1)
                        elements.Add(arriving[0]);
                    else
                        elements.AddRange(arriving);
                }
                else
                    pairs.AddRange(arriving.Select((element, index) => new KeyValuePair<int, Element<T>>(keys[keys.Count - arriving.Count + index], element)));
            });

        public override void Dispose()
        {
            made.Reverse();
            made.ForEach(each => each.Dispose());
        }

        public override void Move(int from, int to) =>
            Change("move", () =>
            {
                var (element, key) = (held[from], keys[from]);
                held.RemoveAt(from);
                keys.RemoveAt(from);
                held.Insert(to, element);
                keys.Insert(to, key);
                if (source == "values")
                    values.Move(from, to);
                else if (source == "elements")
                    elements.Move(from, to);
            });

        public override void RemoveAt(int index) =>
            RemoveRange(index, 1);

        public override void RemoveRange(int index, int count) =>
            Change($"remove {count}", () =>
            {
                var leaving = keys.GetRange(index, count);
                held.RemoveRange(index, count);
                keys.RemoveRange(index, count);
                if (source == "values")
                    values.RemoveRange(index, count);
                else if (source == "elements")
                    elements.RemoveRange(index, count);
                else
                    pairs.RemoveRange(leaving);
            });

        public override void ReplaceRange(int index, params int?[] replacements) =>
            Change($"replace {replacements.Length}", () =>
            {
                var arriving = replacements.Select(Make).ToList();
                for (var i = 0; i < arriving.Count; ++i)
                    held[index + i] = arriving[i];
                if (source == "values")
                    values.ReplaceRange(index, arriving.Count, arriving.Select(element => element.Value));
                else if (source == "elements")
                    elements.ReplaceRange(index, arriving.Count, arriving);
                else
                    pairs.ReplaceRange(arriving.Select((element, i) => new KeyValuePair<int, Element<T>>(keys[index + i], element)));
            });

        public override void Reset(params int?[] replacements) =>
            Change("reset", () =>
            {
                held.Clear();
                keys.Clear();
                held.AddRange(replacements.Select(Make));
                keys.AddRange(replacements.Select(_ => nextKey++));
                Fill();
            });

        public override void Set(int index, int? value) =>
            Change($"set {index} to {value}", () =>
            {
                held[index] = Make(value);
                if (source == "values")
                    values[index] = held[index].Value;
                else if (source == "elements")
                    elements[index] = held[index];
                else
                    pairs[keys[index]] = held[index];
            });

        public override void SetThrough(int index, int? value) =>
            Change($"have {index} become {value}", () =>
            {
                held[index].Value = Of(value);
                if (source == "values")
                    values[index] = held[index].Value;
            });
    }

    static Totaled Observe(string type, bool isAverage, string source, bool observesElementsDirectly, params int?[] values) =>
        type switch
        {
            "int" => new Totaled<int>(value => value, isAverage ? read => (int?)read.Average() : read => read.Sum(), isAverage, source, observesElementsDirectly, values),
            "long" => new Totaled<long>(value => value * 3_000_000_000L, isAverage ? read => (long?)read.Average() : read => read.Sum(), isAverage, source, observesElementsDirectly, values),
            "decimal" => new Totaled<decimal>(value => value * 0.01m, isAverage ? read => read.Average() : read => read.Sum(), isAverage, source, observesElementsDirectly, values),
            "double" => new Totaled<double>(value => value * 0.25, isAverage ? read => read.Average() : read => read.Sum(), isAverage, source, observesElementsDirectly, values),
            "float" => new Totaled<float>(value => value * 0.25f, isAverage ? read => read.Average() : read => read.Sum(), isAverage, source, observesElementsDirectly, values),
            "time span" => new Totaled<TimeSpan>(value => TimeSpan.FromMinutes(value), read => read.Aggregate(TimeSpan.Zero, (sum, value) => sum + (value ?? TimeSpan.Zero)), isAverage, source, observesElementsDirectly, values),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

    static IEnumerable<object[]> OverEverySource() =>
        from total in new[] { "int", "long", "decimal", "double", "float" }.SelectMany(type => new[] { (Type: type, IsAverage: false), (Type: type, IsAverage: true) }).Append((Type: "time span", IsAverage: false))
        from source in new[] { "values", "elements", "dictionary" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { total.Type, total.IsAverage, source, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void NullsArePassedOver(string type, bool isAverage, string source, bool observesElementsDirectly)
    {
        using var total = Observe(type, isAverage, source, observesElementsDirectly, 1, null, 4);
        total.Set(1, 7);
        total.Set(1, null);
        total.SetThrough(1, -6);
        total.SetThrough(1, null);
        total.Move(0, 2);
        total.Add(null);
        total.Add(9);
        total.RemoveAt(0);
        total.AddRange(null, 3, null, 5);
        total.ReplaceRange(1, null, 8, null);
        total.ReplaceRange(1, 2, null, 3);
        total.RemoveRange(0, 3);
        total.Reset(null, 2, null, 7);
        total.Reset(null, null);
        total.Add(null);
        total.Move(0, 1);
        total.SetThrough(0, 5);
        total.SetThrough(0, null);
        total.RemoveRange(0, 3);
        total.Add(null);
        total.RemoveAt(0);
        total.Add(6);
        total.RemoveAt(0);
        total.AddRange(null, 3);
        total.Reset();
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void ATotalBuiltOverNothingButNullsIsThatOfNothing(string type, bool isAverage, string source, bool observesElementsDirectly)
    {
        using (var empty = Observe(type, isAverage, source, observesElementsDirectly))
        {
            empty.Add(null);
            empty.Add(3);
        }
        using var nulls = Observe(type, isAverage, source, observesElementsDirectly, null, null);
        nulls.Set(0, 3);
        nulls.Set(0, null);
        nulls.RemoveRange(0, 2);
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void TotalsAgreeWithLinqThroughAnyChanges(string type, bool isAverage, string source, bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 4; ++seed)
        {
            var random = new Random(seed);
            using var total = Observe(type, isAverage, source, observesElementsDirectly);
            int? next() =>
                random.Next(3) == 0 ? null : random.Next(-1000, 1000);
            for (var step = 0; step < 150; ++step)
                switch (random.Next(8))
                {
                    case 0:
                        total.Add(next());
                        break;
                    case 1:
                        if (total.Count > 0)
                            total.RemoveAt(random.Next(total.Count));
                        break;
                    case 2:
                        if (total.Count > 0)
                            total.Set(random.Next(total.Count), next());
                        break;
                    case 3:
                        if (total.Count > 0)
                            total.SetThrough(random.Next(total.Count), next());
                        break;
                    case 4:
                        if (total.Count > 1)
                            total.Move(random.Next(total.Count), random.Next(total.Count));
                        break;
                    case 5:
                        if (total.Count < 6)
                            total.AddRange(next(), next(), next());
                        else
                            total.RemoveRange(1, 4);
                        break;
                    case 6:
                        if (total.Count > 1)
                            total.ReplaceRange(random.Next(total.Count - 1), next(), next());
                        break;
                    default:
                        if (random.Next(4) == 0)
                            total.Reset(next(), next(), next());
                        break;
                }
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ADecimalPastTheRangeIsAFaultUntilItsValuesFit(bool isAverage, bool observesElementsDirectly)
    {
        var values = new ObservableRangeCollection<decimal?>([decimal.MaxValue, null, decimal.MaxValue]);
        using var query = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(values);
        using var total = isAverage ? query.ObserveAverage() : query.ObserveSum();
        Assert.IsInstanceOfType<OverflowException>(total.Evaluation.Fault);
        values.Add(null);
        Assert.IsInstanceOfType<OverflowException>(total.Evaluation.Fault);
        values[0] = null;
        Assert.AreEqual((null, (decimal?)decimal.MaxValue), total.Evaluation);
        values[0] = decimal.MaxValue;
        Assert.IsInstanceOfType<OverflowException>(total.Evaluation.Fault);
        values[0] = 4;
        values[2] = 6;
        Assert.AreEqual((null, (decimal?)(isAverage ? 5 : 10)), total.Evaluation);
        values[0] = decimal.MaxValue;
        values.Reset([null]);
        Assert.AreEqual((null, isAverage ? null : 0), total.Evaluation);
    }

    [TestMethod]
    [DataRow(double.PositiveInfinity, false, false)]
    [DataRow(double.PositiveInfinity, false, true)]
    [DataRow(double.PositiveInfinity, true, false)]
    [DataRow(double.PositiveInfinity, true, true)]
    [DataRow(double.NaN, false, false)]
    [DataRow(double.NaN, false, true)]
    [DataRow(double.NaN, true, false)]
    [DataRow(double.NaN, true, true)]
    public void ANumberWhichIsNotFiniteComesAndGoes(double value, bool isAverage, bool observesElementsDirectly)
    {
        void play<T>(Func<double, T> of, T? five, T? ten)
            where T : struct
        {
            var values = new ObservableRangeCollection<T?>([of(4), null, of(6)]);
            using var query = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(values);
            using var total = query.ObserveSum();
            values[1] = of(value);
            Assert.AreEqual((null, (T?)of(value)), total.Evaluation);
            values[1] = null;
            Assert.AreEqual((null, ten), total.Evaluation);
            if (!isAverage)
                return;
            using var average = query.ObserveAverage();
            values[1] = of(value);
            Assert.AreEqual((null, (T?)of(value)), average.Evaluation);
            values[1] = null;
            Assert.AreEqual((null, five), average.Evaluation);
        }
        play(number => number, 5, 10);
        play(number => (float)number, 5, 10);
        if (isAverage)
            return;
#if IS_NET_7_0_OR_GREATER
        play(number => (Half)number, null, (Half)10);
#endif
        play(number => new System.Numerics.Complex(number, 0), null, new System.Numerics.Complex(10, 0));
    }

    static void SumOfATypeWhichIsNotPrimitive<T>(Func<int, T> of)
        where T : struct
    {
        var values = new ObservableRangeCollection<T?>([of(1), null, of(4)]);
        using var query = CollectionObserverHelpers.Create().ObserveReadOnlyList(values);
        using var sum = query.ObserveSum();
        Assert.AreEqual((null, (T?)of(5)), sum.Evaluation);
        values[1] = of(4);
        Assert.AreEqual((null, (T?)of(9)), sum.Evaluation);
        values.RemoveAt(0);
        Assert.AreEqual((null, (T?)of(8)), sum.Evaluation);
        values.Clear();
        Assert.AreEqual((null, (T?)of(0)), sum.Evaluation);
    }

    [TestMethod]
    public void ASumOfNullableBigIntegersIsRightWithAndWithoutDynamicCode() =>
        SumOfATypeWhichIsNotPrimitive(number => new System.Numerics.BigInteger(number));

#if IS_NET_7_0_OR_GREATER
    [TestMethod]
    public void ASumOfNullableInt128sIsRightWithAndWithoutDynamicCode() =>
        SumOfATypeWhichIsNotPrimitive(number => (Int128)number);
#endif

    /// <summary>
    /// A structure of the consumer's own whose operators take values, which the language lifts to nullable ones
    /// </summary>
    readonly record struct Distance(int Value)
    {
        public static Distance operator +(Distance left, Distance right) =>
            new(left.Value + right.Value);

        public static Distance operator -(Distance left, Distance right) =>
            new(left.Value - right.Value);
    }

    [TestMethod]
    public void ASumOfANullableStructureOfTheConsumersOwnIsRightWithAndWithoutDynamicCode() =>
        SumOfATypeWhichIsNotPrimitive(number => new Distance(number));

    /// <summary>
    /// A structure of the consumer's own which declares operators only for its nullable form
    /// </summary>
    readonly record struct Allowance(int Value)
    {
        public static Allowance? operator +(Allowance? left, Allowance? right) =>
            left is { } leftValue && right is { } rightValue ? new(leftValue.Value + rightValue.Value) : null;

        public static Allowance? operator -(Allowance? left, Allowance? right) =>
            left is { } leftValue && right is { } rightValue ? new(leftValue.Value - rightValue.Value) : null;
    }

    [TestMethod]
    public void ASumOfAStructureWhoseOperatorsTakeItsNullableFormIsRightWithAndWithoutDynamicCode() =>
        SumOfATypeWhichIsNotPrimitive(number => new Allowance(number));

    /// <summary>
    /// An average of a type which isn't nullable still has none of nothing
    /// </summary>
    [TestMethod]
    public void AnEmptyAverageOfATypeWhichIsNotNullableIsFaulted()
    {
        var values = new ObservableRangeCollection<int>([1]);
        using var query = CollectionObserverHelpers.Create().ObserveReadOnlyList(values);
        using var average = query.ObserveAverage();
        values.Clear();
        Assert.IsInstanceOfType<InvalidOperationException>(average.Evaluation.Fault);
    }

    /// <summary>
    /// An amount of the consumer's own of a type which can be null, whose addition says what comes of one
    /// </summary>
    sealed record Amount(int Value)
    {
        public static Amount operator +(Amount? left, Amount? right) =>
            new((left?.Value ?? 0) + (right?.Value ?? 100));

        public static Amount operator -(Amount? left, Amount? right) =>
            new((left?.Value ?? 0) - (right?.Value ?? 0));
    }

    [TestMethod]
    public void ANullOfAClassIsLeftToItsOwnArithmetic()
    {
        var values = new ObservableRangeCollection<Amount?>([new(1), null, new(3)]);
        using var query = CollectionObserverHelpers.Create().ObserveReadOnlyList(values);
        using var sum = query.ObserveSum();
        Assert.AreEqual(new Amount(104), sum.Evaluation.Result);
        values.Add(new(5));
        Assert.AreEqual(new Amount(109), sum.Evaluation.Result);
    }
}
