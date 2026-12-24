namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A structure is found again by the bytes it holds and by no other, whatever follows them in a box of it, which nothing keeps alike in the boxes of equal ones
/// </summary>
[TestClass]
public class StructuresFoundByWhatTheyHold
{
    /// <summary>
    /// A key which can be neither ordered nor hashed where its number is 100 or more or is the one armed
    /// </summary>
    public readonly struct Key(int number) :
        IComparable<Key>,
        IEquatable<Key>
    {
        [ThreadStatic]
        internal static int Armed;
        [ThreadStatic]
        internal static int Asked;
        [ThreadStatic]
        internal static Action? Throwing;

        public int Number { get; } = number;

        void Ask()
        {
            ++Asked;
            if (Number < 100 && Number != Armed)
                return;
            Throwing?.Invoke();
            throw new InvalidOperationException($"{Number} is unfit");
        }

        public int CompareTo(Key other)
        {
            Ask();
            other.Ask();
            return Number.CompareTo(other.Number);
        }

        public bool Equals(Key other) =>
            other.Number == Number;

        public override bool Equals(object? obj) =>
            obj is Key other && Equals(other);

        public override int GetHashCode()
        {
            Ask();
            return Number;
        }
    }

    public readonly struct Small(byte value)
    {
        readonly byte value = value;

        public override bool Equals(object? obj) =>
            throw new InvalidOperationException("the structure's own equality ran");

        public override int GetHashCode() =>
            throw new InvalidOperationException("the structure's own hashing ran");

        public override string ToString() =>
            $"{value}";
    }

    public readonly struct Padded(byte first, int second)
    {
        public readonly byte First = first;
        public readonly int Second = second;
    }

    public readonly struct Holding(object? held, int number)
    {
        public readonly object? Held = held;
        public readonly int Number = number;
    }

    public readonly struct Perhaps(int? number)
    {
        public readonly int? Number = number;
    }

    public struct Empty
    {
    }

    static ref byte ByteOf(object box, int offset) =>
        ref Unsafe.Add(ref Unsafe.As<StrongBox<byte>>(box).Value, offset);

    static void Stray(EvaluationFaultException fault) =>
        ByteOf(typeof(EvaluationFaultException).GetProperty("Occurrence", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fault)!, Unsafe.SizeOf<Key>()) ^= 1;

    static IReadOnlyList<EvaluationFaultException> FaultsIn(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => [.. aggregate.InnerExceptions.SelectMany(FaultsIn)],
            _ => [(EvaluationFaultException)fault]
        };

    /// <summary>
    /// Determines whether a projection which made one value of an element is found to have made the other
    /// </summary>
    static bool IsFound(object? made, object? held)
    {
        var positions = new PrefixWeightedSequence<string>();
        positions.Insert(0, "the element", 1);
        return typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ProjectedPositions", true)!.GetMethod("Behind", BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(typeof(string)).Invoke(null, [positions, held, null, (Func<string, object?>)(_ => made)]) is not null;
    }

    [TestMethod]
    [DataRow("distinct", false)]
    [DataRow("distinct", true)]
    [DataRow("max", false)]
    [DataRow("max", true)]
    [DataRow("min", false)]
    [DataRow("min", true)]
    public void AFaultIsLetGoOfAsItsElementLeavesWithoutTheOthersBeingAskedAgain(string kind, bool observesElementsDirectly)
    {
        var reports = new List<string>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Exception.Message);
            e.Handled = true;
        };
        var source = new ObservableRangeCollection<Tuple<Key>>(new[] { 1, 100, 2, 101, 3 }.Select(number => Tuple.Create(new Key(number))));
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var keys = sourceQuery.ObserveSelect(element => element.Item1);
        var changes = new List<NotifyCollectionChangedAction>();
        IDisposable query;
        Func<Exception?> fault;
        if (kind == "distinct")
        {
            var distinct = keys.ObserveDistinct();
            distinct.CollectionChanged += (_, e) => changes.Add(e.Action);
            (query, fault) = (distinct, () => distinct.OperationFault);
        }
        else
        {
            var extreme = kind == "max" ? keys.ObserveMax() : keys.ObserveMin();
            (query, fault) = (extreme, () => extreme.Evaluation.Fault);
        }
        using (query)
        {
            var standing = FaultsIn(fault());
            CollectionAssert.AreEqual(new[] { source[1], source[3] }, standing.Select(each => each.Element).ToArray());
            foreach (var each in standing)
                Stray(each);
            var staying = source[3];
            Key.Asked = 0;
            source.RemoveAt(1);
            Assert.AreEqual(0, Key.Asked, "keys asked again");
            Assert.AreSame(staying, FaultsIn(fault()).Single().Element);
            Assert.AreEqual(0, changes.Count, string.Join(", ", changes));
            Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
        }
    }

    /// <summary>
    /// What an element throws as it is sought among those there were is the fault it already has, where it is there still
    /// </summary>
    [TestMethod]
    public void AnElementWhichStaysAndIsFaultedIsNotReportedAsWell()
    {
        var reports = new List<string>();
        var observer = new CollectionObserver(new ExpressionObserver());
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Exception.Message);
            e.Handled = true;
        };
        var source = new ObservableRangeCollection<Key>([new(1), new(2), new(3)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var distinct = sourceQuery.ObserveDistinct();
        var built = distinct.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(distinct) ?? distinct;
        var faults = built.GetType().GetField("faults", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var strayed = 0;
        Key.Armed = 2;
        Key.Throwing = () =>
        {
            if (faults.GetValue(built) is List<EvaluationFaultException> { Count: 1 } standing)
            {
                ++strayed;
                Stray(standing[0]);
            }
        };
        try
        {
            source.Reset([new(1), new(2), new(3)]);
        }
        finally
        {
            Key.Armed = 0;
            Key.Throwing = null;
        }
        Assert.AreEqual(1, strayed);
        Assert.AreEqual(new Key(2), FaultsIn(distinct.OperationFault).Single().Element);
        Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
    }

    /// <summary>
    /// The bytes compared are those .NET 9 compares, which are all a structure holds, any between its fields included, and none past its end; those of a reference are left alone, since the runtime would take what they were made to say for an object
    /// </summary>
    [TestMethod]
    [DataRow("small")]
    [DataRow("whole")]
    [DataRow("enumeration")]
    [DataRow("padded between its fields")]
    [DataRow("holding a reference")]
    [DataRow("holding none")]
    [DataRow("holding a nullable")]
    [DataRow("holding an empty nullable")]
    [DataRow("nullable")]
    [DataRow("empty")]
    public void AStructureIsFoundByEachOfItsBytesAndNoneBeyond(string kind)
    {
        var held = new object();
        (Func<object> make, int size) = kind switch
        {
            "small" => ((Func<object>)(() => new Small(5)), Unsafe.SizeOf<Small>()),
            "whole" => (() => 5, sizeof(int)),
            "enumeration" => (() => DayOfWeek.Friday, sizeof(DayOfWeek)),
            "padded between its fields" => (() => new Padded(5, 6), Unsafe.SizeOf<Padded>()),
            "holding a reference" => (() => new Holding(held, 5), Unsafe.SizeOf<Holding>()),
            "holding none" => (() => new Holding(null, 5), Unsafe.SizeOf<Holding>()),
            "holding a nullable" => (() => new Perhaps(5), Unsafe.SizeOf<Perhaps>()),
            "holding an empty nullable" => (() => new Perhaps(null), Unsafe.SizeOf<Perhaps>()),
            "nullable" => (() => (int?)5, sizeof(int)),
            _ => (() => new Empty(), Unsafe.SizeOf<Empty>())
        };
        for (var offset = kind is "holding a reference" or "holding none" ? Unsafe.SizeOf<nint>() : 0; offset < size + 4; ++offset)
        {
            var (made, sought) = (make(), make());
            ByteOf(made, offset) ^= 1;
            bool isFound, isFoundByTheRuntime;
            try
            {
                isFound = IsFound(made, sought);
                isFoundByTheRuntime = RuntimeHelpers.Equals(made, sought);
            }
            finally
            {
                ByteOf(made, offset) ^= 1;
            }
            Assert.AreEqual(offset >= size, isFound, $"byte {offset} of {size}");
            if (Environment.Version.Major >= 9)
                Assert.AreEqual(isFoundByTheRuntime, isFound, $"byte {offset} of {size}");
        }
    }

    [TestMethod]
    public void WhatIsNoStructureOfOneTypeIsFoundOnlyByItsInstance()
    {
        var text = "text";
        var other = new string(text.ToCharArray());
        (object? Made, object? Held, bool IsFound)[] cases =
        [
            (null, null, true),
            (null, 0, false),
            (0, null, false),
            ((int?)null, 0, false),
            (text, text, true),
            (text, other, false),
            (5, DayOfWeek.Friday, false),
            (5, 5U, false),
            (0.0, -0.0, false),
            (double.NaN, double.NaN, true),
            (new Holding(text, 5), new Holding(text, 5), true),
            (new Holding(text, 5), new Holding(other, 5), false),
            (new Holding(text, 5), new Holding(null, 5), false)
        ];
        foreach (var (made, held, isFound) in cases)
        {
            Assert.AreEqual(isFound, IsFound(made, held), $"{made} for {held}");
            Assert.AreEqual(isFound, IsFound(held, made), $"{held} for {made}");
        }
    }
}