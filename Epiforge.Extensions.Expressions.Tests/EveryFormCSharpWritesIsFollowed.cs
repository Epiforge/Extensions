namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// One of each form in which C# writes an expression, with the conversions and lambdas it adds by itself, says what it says when compiled, after every change
/// </summary>
/// <remarks>
/// What isn't here is refused, since it has a lambda which isn't given to a query: <c>numbers.Count(one => one > item.Number)</c>, and the query syntax over anything but a query.
/// </remarks>
[TestClass]
public class EveryFormCSharpWritesIsFollowed
{
    static readonly int[] numbers = [3, 5, 9];
    static readonly string[] names = ["x", "abc"];

    static readonly Form[] forms =
    [
        Of("int? ?? int", item => item.Maybe ?? 1),
        Of("int? ?? int?", item => item.Maybe ?? item.Never),
        Of("int? ?? long", item => item.Maybe ?? 1L),
        Of("int? ?? double", item => item.Maybe ?? 0.5),
        Of("int? ?? decimal", item => item.Maybe ?? 0.5m, item => item.Maybe ?? 0.5m),
        Of("int? ?? member", item => item.Maybe ?? item.Fraction),
        Of("money? ?? int by its operator", item => item.Price ?? item.Number),
        Of("money? ?? conversion to long", item => (long)(item.Price ?? new Money(1))),
        Of("string ?? string", item => item.Text ?? "none"),
        Of("string ?? object", item => item.Text ?? (object)item.Number),
        Of("pace? ?? double by its operator", item => item.NoPace ?? item.Fraction, item => item.NoPace ?? item.Fraction),
        Of("nested ??", item => item.Maybe ?? item.Never ?? 0.25),
        Of("bool? ?? bool", item => item.MaybeFlag ?? false),
        Of("enum? ?? enum", item => item.MaybeColor ?? Colors.Red),
        Of("short? ?? int", item => item.NoShort ?? item.Number),
        Of("int to long", item => (long)item.Number),
        Of("int to double in arithmetic", item => item.Number * 1.5),
        Of("long to int unchecked", item => unchecked((int)(item.Long * 3))),
        Of("checked to byte", item => checked((byte)(item.Number * 100))),
        Of("char to int", item => item.Letter + 1),
        Of("char compare", item => item.Letter == 'c'),
        Of("byte sum", item => (byte)item.Number + (byte)1),
        Of("double to int", item => (int)item.Fraction),
        Of("int to decimal", item => item.Number + 1.5m),
        Of("decimal to int", item => (int)(item.Number * 1.5m)),
        Of("int to nullable", item => (int?)item.Number),
        Of("nullable to int", item => (int)item.Maybe!),
        Of("nullable widening", item => (long?)item.Maybe),
        Of("boxing", item => (object)item.Number),
        Of("unboxing", item => (int)(object)item.Number),
        Of("shift", item => item.Long >> item.Number % 3),
        Of("unsigned", item => (uint)item.Number + 1u),
        Of("conditional widening", item => item.Flag ? item.Number : item.Fraction),
        Of("conditional nullable", item => item.Flag ? item.Number : (int?)null),
        Of("enum ==", item => item.Color == Colors.Green),
        Of("enum <", item => item.Color < Colors.Green),
        Of("enum? ==", item => item.MaybeColor == Colors.Green),
        Of("enum to int", item => (int)item.Color),
        Of("int to enum", item => (Colors)item.Number),
        Of("enum | &", item => (item.Color | Colors.Green) & Colors.Green),
        Of("enum + 1", item => item.Color + 1),
        Of("enum - enum", item => item.Color - Colors.Red),
        Of("HasFlag", item => item.Color.HasFlag(Colors.Green)),
        Of("~enum", item => ~item.Color),
        Of("enum?.ToString", item => item.Color.ToString()),
        Of("lifted +", item => item.Maybe + item.Number),
        Of("lifted >", item => item.Maybe > 3),
        Of("lifted ==", item => item.Maybe == item.Number),
        Of("== null", item => item.Maybe == null),
        Of("lifted -", item => -item.Maybe),
        Of("lifted !", item => !item.MaybeFlag),
        Of("lifted ~", item => ~item.Maybe),
        Of("bool? &", item => item.MaybeFlag & item.Flag),
        Of("bool? |", item => item.MaybeFlag | item.Flag),
        .. RuntimeFeature.IsDynamicCodeSupported ? WithDynamicCode() : [],
        Of("lifted money ==", item => item.Price == item.Price),
        Of("Value", item => item.Maybe!.Value),
        Of("HasValue", item => item.Maybe.HasValue),
        Of("GetValueOrDefault", item => item.Maybe.GetValueOrDefault()),
        Of("lifted decimal", item => item.Maybe * 1.5m),
        Of("lifted shift", item => item.Maybe << 1),
        Of("implicit", item => item.Pace.Half + item.Number),
        Of("implicit to double", item => item.Pace * 2.0),
        Of("explicit to money", item => ((Money)item.Number).Of),
        Of("true/false &&", item => (item.Pace && new Pace(1)).Half),
        Of("true/false ||", item => (item.Pace || new Pace(1)).Half),
        Of("operator <", item => item.Pace < new Pace(5)),
        Of("operator !", item => !item.Pace),
        Of("bool by operator true", item => item.Pace ? 1 : 2),
        Of("operator ==", item => item.Pace == new Pace(3)),
        Of("DateTime + TimeSpan", item => item.Day + TimeSpan.FromDays(item.Number)),
        Of("DateTime - DateTime", item => item.Day - DateTime.MinValue),
        Of("decimal ops", item => (decimal)item.Number / 4m % 3m),
        Of("&& ||", item => item.Flag && item.Number > 3 || item.Text != null),
        Of("^", item => item.Flag ^ item.Number > 3),
        Of("non-short &", item => item.Flag & item.Number > 3),
        Of("!", item => !item.Flag),
        Of("% /", item => item.Number % 2 + 10 / (item.Number + 1)),
        Of("divide by zero", item => 10 / (item.Number - 3)),
        Of("checked overflow", item => checked(item.Number * 2000000000)),
        Of("string +", item => item.Text + "a" + item.Number),
        Of("string + char", item => item.Text + item.Letter),
        Of("interpolated", item => $"{item.Text}-{item.Number:000}"),
        Of("four parts", item => item.Text + "a" + item.Number + "b" + item.Fraction),
        Of("string ==", item => item.Text == "x"),
        Of("string index", item => item.Text![0]),
        Of("string length", item => item.Text!.Length),
        Of("concat params", item => string.Concat(new object?[] { item.Text, item.Number, item.Fraction, item.Letter, item.Flag })),
        Of("five interpolated", item => $"{item.Text}{item.Number}{item.Fraction}{item.Letter}{item.Flag}"),
        Of("Join", item => string.Join(",", new object?[] { item.Text, item.Number })),
        Of("anonymous", item => new { item.Number, Text = item.Text ?? "" }),
        Of("tuple Create", item => Tuple.Create(item.Number, item.Fraction)),
        Of("new valuetuple", item => new ValueTuple<int, string?>(item.Number, item.Text)),
        Of("array", item => new[] { item.Number, item.Number + 1 }),
        Of("array widening", item => new double[] { item.Number, item.Fraction }),
        Of("array of size", item => new int[item.Number].Length),
        Of("array index", item => new[] { item.Number, 5 }[1]),
        Of("2d index", item => new int[2, 2].Length + item.Number),
        Of("array length", item => new[] { item.Number }.Length),
        Of("params", item => Uses.Sum(item.Number, 2, item.Number)),
        Of("params empty", item => Uses.Sum() + item.Number),
        Of("list init", item => new List<int> { item.Number, 7 }),
        Of("dictionary init", item => new Dictionary<string, int> { { "a", item.Number } }.Count),
        Of("dictionary index", item => new Dictionary<string, int> { { "a", item.Number } }["a"]),
        Of("member init", item => new Box { V = item.Number, In = { V = 3 }, Those = { item.Number } }.ToString()),
        Of("default", item => item.Flag ? item.Maybe : default(int?)),
        Of("default struct", item => item.Number + default(Money).Of),
        Of("typeof", item => item.Number + typeof(int).Name),
        Of("nameof", item => nameof(Entry) + item.Number),
        Of("sizeof", item => item.Number + sizeof(long)),
        Of("is", item => item.Something is int),
        Of("as", item => (item.Something as string) ?? "no"),
        Of("as nullable", item => item.Something as int?),
        Of("cast to interface", item => ((IComparable)item.Number).CompareTo(3)),
        Of("cast down", item => ((Entry)(object)item).Number),
        Of("GetType", item => item.Something!.GetType().Name),
        Of("object ==", item => (object)item == null),
        Of("generic method", item => Uses.Id(item.Number)),
        Of("generic widening", item => Uses.Id<object>(item.Number)),
        Of("extension", item => item.Text.OrEmpty()),
        Of("optional argument given", item => Uses.Opt(item.Number, 2)),
        Of("static member", item => Uses.Two + item.Number),
        Of("const", item => Uses.Three * item.Number),
        Of("out of a struct", item => item.Day.Year),
        Of("struct chain", item => item.Pace.Twice.Twice.Half),
        Of("static method group invoked", item => Uses.F(item.Number)),
        Of("method group as delegate", item => Uses.Call(Uses.Double, item.Number)),
        Of("method group into LINQ", item => new[] { item.Number, 1 }.Select(Uses.Double).Sum()),
        Of("instance method group", item => Uses.Get(item.Describe)),
        Of("captured delegate", item => Uses.F.Invoke(item.Number)),
        Of("lambda as expression", item => new[] { item.Number, 1 }.AsQueryable().Count(n => n > 1)),
        Of("delegate equality", item => Uses.F == Uses.F && item.Flag),
        Of("array.Contains", item => names.Contains(item.Text), item => names.Contains(item.Text)),
        Of("int array.Contains", item => numbers.Contains(item.Number), item => numbers.Contains(item.Number)),
        Of("SequenceEqual", item => numbers.SequenceEqual(new[] { 3, 5, item.Number }), item => numbers.SequenceEqual(new[] { 3, 5, item.Number })),
        Of("IndexOf", item => Array.IndexOf(numbers, item.Number)),
        Of("span StartsWith", item => item.Text.OrEmpty().StartsWith("a", StringComparison.Ordinal)),
        Of("array Reverse", item => new[] { item.Number, 2 }.AsEnumerable().Reverse())
    ];

    public static IEnumerable<object[]> Names =>
        forms.Select(form => new object[] { form.Name });

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void AndSaysWhatItSaysCompiled(string name) =>
        forms.Single(form => form.Name == name).AssertIsFollowed();

    /// <summary>
    /// What .NET doesn't let anybody write without dynamic code: an operator of a struct's own, applied to structs which may be null
    /// </summary>
    static Form[] WithDynamicCode() =>
        [Of("lifted money +", item => item.Price + item.Price)];

    /// <param name="compiled">What C# makes of it, where the runtime can't compile the expression without dynamic code</param>
    static Form Of<TResult>(string name, Expression<Func<Entry, TResult>> lambda, Func<Entry, TResult>? compiled = null) =>
        new(name, () => AssertIsFollowed(lambda, compiled ?? lambda.Compile()));

    static void AssertIsFollowed<TResult>(Expression<Func<Entry, TResult>> lambda, Func<Entry, TResult> compiled)
    {
        var entries = new ObservableCollection<Entry> { new(), new() { Number = 3, Maybe = 4, Text = "x", Color = Colors.Green, Flag = true, Price = new(2), Pace = new(3), Fraction = 2.5, Letter = 'c' } };
        var all = new CollectionObserver().ObserveReadOnlyList(entries).ObserveSelect(lambda);
        var alone = entries.Select(entry => new ExpressionObserver().Observe(lambda, entry)).ToArray();
        for (var i = 0; i <= changes.Length; ++i)
        {
            if (i > 0)
                foreach (var entry in entries)
                    changes[i - 1](entry);
            var expected = entries.Select(entry => Said(() => compiled(entry))).ToArray();
            CollectionAssert.AreEqual(expected, alone.Select(one => one.Evaluation is { Fault: { } fault } ? Name(fault) : Said(() => one.Evaluation.Result)).ToArray(), $"alone, after change {i}");
            if (expected.Any(said => said.StartsWith('!')))
                Assert.IsNotNull(all.OperationFault, $"after change {i}");
            else
                CollectionAssert.AreEqual(expected, all.Select(result => Said(() => result)).ToArray(), $"after change {i}");
        }
    }

    static readonly Action<Entry>[] changes =
    [
        entry => entry.Number += 2,
        entry => entry.Maybe = entry.Maybe is null ? 7 : null,
        entry => entry.Text = entry.Text is null ? "abc" : null,
        entry => entry.Color = entry.Color == Colors.Red ? Colors.Green : Colors.Red,
        entry => entry.MaybeColor = Colors.Green,
        entry => entry.Flag = !entry.Flag,
        entry => entry.MaybeFlag = true,
        entry => entry.Price = entry.Price is null ? new(5) : null,
        entry => entry.Pace = new(9),
        entry => entry.Fraction *= 3,
        entry => entry.Letter = 'z',
        entry => entry.Long = 1L << 40,
        entry => entry.MaybeFlag = null,
        entry => entry.Maybe = 100
    ];

    static string Name(Exception fault) =>
        $"!{fault.GetBaseException().GetType().Name}";

    static string Said(Func<object?> read)
    {
        try
        {
            return read() switch
            {
                string text => text,
                IEnumerable several => string.Join("|", several.Cast<object>()),
                var one => $"{one}"
            };
        }
        catch (Exception ex)
        {
            return Name(ex);
        }
    }

    sealed record Form(string Name, Action AssertIsFollowed);

    [Flags]
    enum Colors
    {
        Red,
        Green,
        Blue
    }

    readonly record struct Money(int Of)
    {
        public static implicit operator Money(int of) =>
            new(of);

        public static implicit operator long(Money money) =>
            money.Of;

        public static Money operator +(Money x, Money y) =>
            new(x.Of + y.Of);
    }

#pragma warning disable CS0660, CS0661
    sealed class Pace(double half)
    {
        public double Half =>
            half;

        public Pace Twice =>
            new(half * 2);

        public static implicit operator double(Pace pace) =>
            pace.Half;

        public static bool operator true(Pace pace) =>
            pace.Half > 4;

        public static bool operator false(Pace pace) =>
            pace.Half <= 4;

        public static bool operator !(Pace pace) =>
            pace.Half < 0;

        public static Pace operator &(Pace x, Pace y) =>
            new(x.Half + y.Half);

        public static Pace operator |(Pace x, Pace y) =>
            new(x.Half - y.Half);

        public static bool operator <(Pace x, Pace y) =>
            x.Half < y.Half;

        public static bool operator >(Pace x, Pace y) =>
            x.Half > y.Half;

        public static bool operator ==(Pace x, Pace y) =>
            x.Half == y.Half;

        public static bool operator !=(Pace x, Pace y) =>
            x.Half != y.Half;
    }
#pragma warning restore CS0660, CS0661

    sealed class Lid
    {
        public int V { get; set; }
    }

    sealed class Box
    {
        public int V { get; set; }

        public Lid In { get; } = new();

        public List<int> Those { get; } = [];

        public override string ToString() =>
            $"{V} {In.V} {string.Join(",", Those)}";
    }

    static class Uses
    {
        public const int Three = 3;

        public static readonly Func<int, int> F = number => number + 1;

        public static int Two =>
            2;

        public static int Call(Func<int, int> read, int number) =>
            read(number);

        public static int Double(int number) =>
            number * 2;

        public static T Get<T>(Func<T> read) =>
            read();

        public static T Id<T>(T one) =>
            one;

        public static int Opt(int x, int y = 3) =>
            x + y;

        public static int Sum(params int[] numbers) =>
            numbers.Sum();
    }

    sealed class Entry :
        INotifyPropertyChanged
    {
        Colors color;
        bool flag;
        double fraction;
        char letter = 'a';
        long @long;
        int? maybe;
        Colors? maybeColor;
        bool? maybeFlag;
        int number;
        Pace pace = new(1);
        Money? price;
        string? text;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Colors Color
        {
            get => color;
            set => Set(ref color, value);
        }

        public DateTime Day =>
            new(2020, 1, 1);

        public bool Flag
        {
            get => flag;
            set => Set(ref flag, value);
        }

        public double Fraction
        {
            get => fraction;
            set => Set(ref fraction, value);
        }

        public char Letter
        {
            get => letter;
            set => Set(ref letter, value);
        }

        public long Long
        {
            get => @long;
            set => Set(ref @long, value);
        }

        public int? Maybe
        {
            get => maybe;
            set => Set(ref maybe, value);
        }

        public Colors? MaybeColor
        {
            get => maybeColor;
            set => Set(ref maybeColor, value);
        }

        public bool? MaybeFlag
        {
            get => maybeFlag;
            set => Set(ref maybeFlag, value);
        }

        public int? Never =>
            null;

        public Pace? NoPace =>
            null;

        public short? NoShort =>
            null;

        public int Number
        {
            get => number;
            set => Set(ref number, value);
        }

        public Pace Pace
        {
            get => pace;
            set => Set(ref pace, value);
        }

        public Money? Price
        {
            get => price;
            set => Set(ref price, value);
        }

        public object? Something =>
            number % 2 == 1 ? number : text;

        public string? Text
        {
            get => text;
            set => Set(ref text, value);
        }

        public string Describe() =>
            "described";

        void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new(name));
            if (name is nameof(Number) or nameof(Text))
                PropertyChanged?.Invoke(this, new(nameof(Something)));
        }
    }
}

static class Texts
{
    public static string OrEmpty(this string? text) =>
        text ?? "";
}
