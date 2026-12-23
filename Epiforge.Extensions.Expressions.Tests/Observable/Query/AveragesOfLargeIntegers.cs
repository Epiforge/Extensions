namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Averages of integral types, whose values may add up to more than their type holds where their average, which rounds toward zero, never does
/// </summary>
[TestClass]
public class AveragesOfLargeIntegers
{
    sealed class Element<T>(T value) :
        PropertyChangeNotifier
    {
        T value = value;

        public T Value
        {
            get => value;
            set => SetBackedProperty(ref this.value, in value);
        }
    }

    /// <summary>
    /// An average and what it is taken over, checked after each change against the same values averaged without bound
    /// </summary>
    abstract class Averaged :
        IDisposable
    {
        public abstract int Count { get; }

        public abstract void Add(params System.Numerics.BigInteger?[] added);
        public abstract void Dispose();
        public abstract void Move(int from, int to);
        public abstract void Remove(int index, int count = 1);
        public abstract void Replace(int index, params System.Numerics.BigInteger?[] replacements);
        public abstract void Reset(params System.Numerics.BigInteger?[] replacements);
        public abstract void SetThrough(int index, System.Numerics.BigInteger? value);
    }

    sealed class Averaged<T> :
        Averaged
    {
        public Averaged(Func<System.Numerics.BigInteger, T> of, string source, bool observesElementsDirectly, System.Numerics.BigInteger?[] initial)
        {
            this.of = of;
            this.source = source;
            var observer = ElementObservation.Observer(observesElementsDirectly);
            observer.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                reports.Add($"{e.Kind}: {e.Exception.Message}");
            };
            held.AddRange(initial.Select(value => (nextKey++, value)));
            Fill();
            if (source == "values")
            {
                var query = observer.ObserveReadOnlyList(values);
                made.Add(query);
                average = query.ObserveAverage();
            }
            else if (source == "elements")
            {
                var query = observer.ObserveReadOnlyList(elements);
                made.Add(query);
                average = query.ObserveAverage(element => element.Value);
            }
            else
            {
                var query = observer.ObserveReadOnlyDictionary(pairs);
                made.Add(query);
                average = query.ObserveAverage((key, element) => element.Value);
            }
            made.Add(average);
            Check("as it was built");
        }

        readonly IObservableScalarQuery<T> average;
        readonly ObservableRangeCollection<Element<T>> elements = [];
        readonly List<(int Key, System.Numerics.BigInteger? Value)> held = [];
        readonly List<IDisposable> made = [];
        int nextKey;
        readonly Func<System.Numerics.BigInteger, T> of;
        readonly ObservableDictionary<int, Element<T>> pairs = [];
        readonly List<string> reports = [];
        readonly string source;
        readonly ObservableRangeCollection<T> values = [];

        public override int Count =>
            held.Count;

        T Of(System.Numerics.BigInteger? value) =>
            value is { } number ? of(number) : default!;

        void Check(string when)
        {
            when = $"{when}, leaving {string.Join(", ", held.Select(pair => pair.Value?.ToString() ?? "null"))}";
            Assert.AreEqual(string.Empty, string.Join("; ", reports), when);
            var (fault, result) = average.Evaluation;
            var numbers = held.Where(pair => pair.Value is not null).Select(pair => pair.Value!.Value).ToList();
            if (numbers.Count == 0 && default(T) is not null)
            {
                Assert.IsInstanceOfType<InvalidOperationException>(fault, when);
                return;
            }
            Assert.IsNull(fault, when);
            Assert.AreEqual(Of(numbers.Count == 0 ? null : System.Numerics.BigInteger.Divide(numbers.Aggregate(System.Numerics.BigInteger.Add), numbers.Count)), result, when);
        }

        void Fill()
        {
            if (source == "values")
                values.Reset(held.Select(pair => Of(pair.Value)));
            else if (source == "elements")
                elements.Reset(held.Select(pair => new Element<T>(Of(pair.Value))));
            else
                pairs.Reset(held.ToDictionary(pair => pair.Key, pair => new Element<T>(Of(pair.Value))));
        }

        public override void Add(params System.Numerics.BigInteger?[] added)
        {
            var arriving = added.Select(value => (Key: nextKey++, value)).ToList();
            held.AddRange(arriving);
            if (source == "values")
                values.AddRange(added.Select(Of));
            else if (source == "elements")
                elements.AddRange(added.Select(value => new Element<T>(Of(value))));
            else
                pairs.AddRange(arriving.Select(pair => new KeyValuePair<int, Element<T>>(pair.Key, new(Of(pair.value)))));
            Check($"add {added.Length}");
        }

        public override void Dispose()
        {
            made.Reverse();
            made.ForEach(each => each.Dispose());
        }

        public override void Move(int from, int to)
        {
            var moved = held[from];
            held.RemoveAt(from);
            held.Insert(to, moved);
            if (source == "values")
                values.Move(from, to);
            else if (source == "elements")
                elements.Move(from, to);
            Check("move");
        }

        public override void Remove(int index, int count = 1)
        {
            var leaving = held.Skip(index).Take(count).Select(pair => pair.Key).ToList();
            held.RemoveRange(index, count);
            if (source == "values")
                values.RemoveRange(index, count);
            else if (source == "elements")
                elements.RemoveRange(index, count);
            else
                pairs.RemoveRange(leaving);
            Check($"remove {count}");
        }

        public override void Replace(int index, params System.Numerics.BigInteger?[] replacements)
        {
            for (var i = 0; i < replacements.Length; ++i)
                held[index + i] = (held[index + i].Key, replacements[i]);
            if (source == "values")
                values.ReplaceRange(index, replacements.Length, replacements.Select(Of));
            else if (source == "elements")
                elements.ReplaceRange(index, replacements.Length, replacements.Select(value => new Element<T>(Of(value))));
            else
                pairs.ReplaceRange(replacements.Select((value, i) => new KeyValuePair<int, Element<T>>(held[index + i].Key, new(Of(value)))));
            Check($"replace {replacements.Length}");
        }

        public override void Reset(params System.Numerics.BigInteger?[] replacements)
        {
            held.Clear();
            held.AddRange(replacements.Select(value => (nextKey++, value)));
            Fill();
            Check("reset");
        }

        public override void SetThrough(int index, System.Numerics.BigInteger? value)
        {
            held[index] = (held[index].Key, value);
            if (source == "values")
                values[index] = Of(value);
            else if (source == "elements")
                elements[index].Value = Of(value);
            else
                pairs[held[index].Key].Value = Of(value);
            Check($"have {index} become {value}");
        }
    }

    static Averaged Observe(string type, string source, bool observesElementsDirectly, params System.Numerics.BigInteger?[] values) =>
        type switch
        {
            "short" => new Averaged<short>(value => (short)value, source, observesElementsDirectly, values),
            "ushort" => new Averaged<ushort>(value => (ushort)value, source, observesElementsDirectly, values),
            "int" => new Averaged<int>(value => (int)value, source, observesElementsDirectly, values),
            "uint" => new Averaged<uint>(value => (uint)value, source, observesElementsDirectly, values),
            "long" => new Averaged<long>(value => (long)value, source, observesElementsDirectly, values),
            "ulong" => new Averaged<ulong>(value => (ulong)value, source, observesElementsDirectly, values),
            "short?" => new Averaged<short?>(value => (short)value, source, observesElementsDirectly, values),
            "ushort?" => new Averaged<ushort?>(value => (ushort)value, source, observesElementsDirectly, values),
            "int?" => new Averaged<int?>(value => (int)value, source, observesElementsDirectly, values),
            "uint?" => new Averaged<uint?>(value => (uint)value, source, observesElementsDirectly, values),
            "long?" => new Averaged<long?>(value => (long)value, source, observesElementsDirectly, values),
            "ulong?" => new Averaged<ulong?>(value => (ulong)value, source, observesElementsDirectly, values),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

    static (System.Numerics.BigInteger Least, System.Numerics.BigInteger Most) RangeOf(string type) =>
        type.TrimEnd('?') switch
        {
            "short" => (short.MinValue, short.MaxValue),
            "ushort" => (ushort.MinValue, ushort.MaxValue),
            "int" => (int.MinValue, int.MaxValue),
            "uint" => (uint.MinValue, uint.MaxValue),
            "long" => (long.MinValue, long.MaxValue),
            _ => (ulong.MinValue, ulong.MaxValue)
        };

    static IEnumerable<object[]> OverEverySource() =>
        from type in new[] { "short", "ushort", "int", "uint", "long", "ulong" }
        from nullable in new[] { "", "?" }
        from source in new[] { "values", "elements", "dictionary" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { type + nullable, source, observesElementsDirectly };

    [TestMethod]
    [DataRow(14, false)]
    [DataRow(14, true)]
    [DataRow(15, false)]
    [DataRow(15, true)]
    [DataRow(29, false)]
    [DataRow(29, true)]
    public void TheAverageOfDatesIsAmongThem(int days, bool observesElementsDirectly)
    {
        using var average = Observe("long", "values", observesElementsDirectly);
        for (var day = 0; day < days; ++day)
            average.Add(new DateTime(2026, 1, 1).AddDays(day).Ticks);
        using var built = Observe("long", "elements", observesElementsDirectly, [.. Enumerable.Range(0, days).Select(day => (System.Numerics.BigInteger?)new DateTime(2026, 1, 1).AddDays(day).Ticks)]);
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void TheSmallestAndLargestAreAveragedAsAnyOther(string type, string source, bool observesElementsDirectly)
    {
        var (least, most) = RangeOf(type);
        using var average = Observe(type, source, observesElementsDirectly, most, most, most);
        average.Add(most);
        average.Add(least, least, 1);
        average.SetThrough(0, least);
        average.SetThrough(0, most);
        average.Move(0, 3);
        average.Replace(1, 5);
        average.Replace(1, most, least, most);
        average.Remove(0);
        average.Remove(1, 3);
        average.Reset(least, least, least);
        average.Add(least);
        average.SetThrough(1, 1);
        average.Remove(0, 4);
        average.Add(most, most - 1);
        average.Reset(most, least);
        average.Reset(1, 2);
        if (type.EndsWith('?'))
        {
            average.Reset(null, most, most, null);
            average.SetThrough(1, null);
            average.SetThrough(0, most);
            average.Replace(0, null, null, null);
            average.Add(least);
        }
    }

    [TestMethod]
    [DynamicData(nameof(OverEverySource), DynamicDataSourceType.Method)]
    public void AveragesAgreeWithOnesTakenWithoutBoundThroughAnyChanges(string type, string source, bool observesElementsDirectly)
    {
        var (least, most) = RangeOf(type);
        for (var seed = 0; seed < 4; ++seed)
        {
            var random = new Random(seed);
            using var average = Observe(type, source, observesElementsDirectly);
            System.Numerics.BigInteger? next() =>
                random.Next(type.EndsWith('?') ? 6 : 5) switch
                {
                    0 => most - random.Next(5),
                    1 => least + random.Next(5),
                    2 => most / 2 + random.Next(5),
                    3 => random.Next(100),
                    4 => least + (most - least) * random.Next(1000) / 1000,
                    _ => null
                };
            for (var step = 0; step < 150; ++step)
                switch (random.Next(8))
                {
                    case 0:
                        average.Add(next());
                        break;
                    case 1:
                        if (average.Count > 0)
                            average.Remove(random.Next(average.Count));
                        break;
                    case 2:
                        if (average.Count > 0)
                            average.Replace(random.Next(average.Count), next());
                        break;
                    case 3:
                        if (average.Count > 0)
                            average.SetThrough(random.Next(average.Count), next());
                        break;
                    case 4:
                        if (average.Count > 1)
                            average.Move(random.Next(average.Count), random.Next(average.Count));
                        break;
                    case 5:
                        if (average.Count < 12)
                            average.Add(next(), next(), next());
                        else
                            average.Remove(1, 5);
                        break;
                    case 6:
                        if (average.Count > 1)
                            average.Replace(random.Next(average.Count - 1), next(), next());
                        break;
                    default:
                        if (random.Next(4) == 0)
                            average.Reset(next(), next(), next());
                        break;
                }
        }
    }

    /// <summary>
    /// More elements than the type of the average counts
    /// </summary>
    [TestMethod]
    public void ANarrowAverageOfManyElementsHasNoFault()
    {
        var values = new ObservableRangeCollection<short>(Enumerable.Repeat(short.MaxValue, 40_000));
        using var query = CollectionObserverHelpers.Create().ObserveReadOnlyList(values);
        using var average = query.ObserveAverage();
        Assert.AreEqual((null, short.MaxValue), average.Evaluation);
        values.Add(short.MaxValue);
        Assert.AreEqual((null, short.MaxValue), average.Evaluation);
    }
}
