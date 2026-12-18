namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A disposable structure a lambda makes from a bag's contents is boxed anew each time it is handed on, and still is never published once what it holds has been disposed of, and is disposed of once
/// </summary>
[TestClass]
public class RemadeStructures
{
    public sealed class Bag(params int[] values) :
        ObservableCollection<int>(values)
    {
        public int Disposed { get; set; }

        public int Made { get; set; }
    }

    public sealed class State
    {
        public State(Bag bag)
        {
            Bag = bag;
            Total = bag.Sum();
            ++bag.Made;
        }

        public Bag Bag { get; }

        public bool IsDisposed { get; private set; }

        public int Total { get; }

        public void Dispose()
        {
            if (IsDisposed)
                throw new InvalidOperationException("a structure's state was disposed of twice");
            IsDisposed = true;
            ++Bag.Disposed;
        }
    }

    /// <summary>
    /// A disposable structure equal as its own type only to one holding the same state, and as an object to any made from the same bag
    /// </summary>
    public readonly struct Odd(Bag bag) :
        IDisposable,
        IEquatable<Odd>
    {
        readonly State state = new(bag);

        public bool IsDisposed =>
            state.IsDisposed;

        public int Total =>
            state.Total;

        public void Dispose() =>
            state.Dispose();

        public bool Equals(Odd other) =>
            ReferenceEquals(state, other.state);

        public override bool Equals(object? obj) =>
            obj is Odd other && ReferenceEquals(state.Bag, other.state.Bag);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(state.Bag);
    }

    /// <summary>
    /// Finds every structure made from the same bag equal
    /// </summary>
    sealed class AlwaysEqual :
        IEqualityComparer<Odd>
    {
        public bool Equals(Odd x, Odd y) =>
            true;

        public int GetHashCode(Odd obj) =>
            0;
    }

    static object Box(Odd value) =>
        value;

    static IObservableCollectionQuery<Bag> Source(Bag bag, bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddConstructedTypeDisposal(typeof(Odd), typeof(Bag));
        return new CollectionObserver(new ExpressionObserver(options)).ObserveReadOnlyList(new ObservableRangeCollection<Bag>([bag]));
    }

    static void AssertNeverPublishedOnceDisposedOf<TQuery>(bool observesElementsDirectly, Func<IObservableCollectionQuery<Bag>, TQuery> observe, Func<TQuery, IEnumerable<Odd>> published)
        where TQuery : IDisposable
    {
        var bag = new Bag(1, 2);
        using (var source = Source(bag, observesElementsDirectly))
        using (var query = observe(source))
        {
            Assert.IsTrue(published(query).Any());
            for (var i = 0; i < 3; ++i)
            {
                bag.Add(i);
                Assert.IsTrue(bag.Made > i + 1, "the value was not made again as its bag's contents changed");
                foreach (var odd in published(query))
                    Assert.IsFalse(odd.IsDisposed, $"a disposed structure is published after change {i}");
            }
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a structure made was not disposed of once the query was");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABoxedDisposableStructureWithDisagreeingEqualitiesIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly) =>
        AssertNeverPublishedOnceDisposedOf(observesElementsDirectly, source => source.ObserveSelect(x => Box(new Odd(x))), query => query.Cast<Odd>());

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADisposableStructureCastToAnObjectIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly) =>
        AssertNeverPublishedOnceDisposedOf(observesElementsDirectly, source => source.ObserveSelect(x => (object)new Odd(x)), query => query.Cast<Odd>());

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADisposableStructurePublishedAsItselfIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly) =>
        AssertNeverPublishedOnceDisposedOf(observesElementsDirectly, source => source.ObserveSelect(x => new Odd(x)), query => query);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADisposableStructureInATupleIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly) =>
        AssertNeverPublishedOnceDisposedOf(observesElementsDirectly, source => source.ObserveSelect(x => new Tuple<object, int>(Box(new Odd(x)), 1)), query => query.Select(pair => (Odd)pair.Item1));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADisposableStructureKeyingAGroupByAComparerIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly) =>
        AssertNeverPublishedOnceDisposedOf(observesElementsDirectly, source => source.ObserveGroupBy(x => new Odd(x), new AlwaysEqual()), query => query.Select(group => group.Key));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADisposableStructureKeyingADictionaryByAComparerIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly) =>
        AssertNeverPublishedOnceDisposedOf(observesElementsDirectly, source => source.ObserveToDictionary(x => new Odd(x), x => 1, new AlwaysEqual()), query => query.Keys);

    /// <summary>
    /// What was made and what was disposed of, each by the number it was made with
    /// </summary>
    public sealed class Ledger
    {
        public List<int> Disposed { get; } = [];

        public List<int> Made { get; } = [];
    }

    public sealed class Numbered(Ledger ledger, int number) :
        INotifyPropertyChanged
    {
        int number = number;

        public Ledger Ledger { get; } = ledger;

        public int Number
        {
            get => number;
            set
            {
                number = value;
                PropertyChanged?.Invoke(this, new(nameof(Number)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A disposable structure holding the tens of the number it is made with and equal to any other of one sign, so that one made again can be equal to the one it was made again for though it holds another number, or hold the very same
    /// </summary>
    public readonly struct Signed :
        IDisposable,
        IEquatable<Signed>
    {
        public Signed(Ledger ledger, int number)
        {
            this.ledger = ledger;
            this.number = number / 10;
            ledger.Made.Add(this.number);
        }

        readonly Ledger? ledger;
        readonly int number;

        public void Dispose() =>
            (ledger ?? throw new InvalidOperationException("a structure nothing made was disposed of")).Disposed.Add(number);

        public bool Equals(Signed other) =>
            Math.Sign(number) == Math.Sign(other.number);

        public override bool Equals(object? obj) =>
            obj is Signed other && Equals(other);

        public override int GetHashCode() =>
            Math.Sign(number);
    }

    /// <summary>
    /// A disposable object which is equal to others as a <see cref="Signed"/> is
    /// </summary>
    public sealed class SignedObject(Ledger ledger, int number) :
        IDisposable,
        IEquatable<SignedObject>
    {
        readonly Signed held = new(ledger, number);

        public void Dispose() =>
            held.Dispose();

        public bool Equals(SignedObject? other) =>
            other is not null && held.Equals(other.held);

        public override bool Equals(object? obj) =>
            Equals(obj as SignedObject);

        public override int GetHashCode() =>
            held.GetHashCode();
    }

    static IEnumerable<object[]> EqualRows =>
        from mode in new[] { "direct", "accelerated", "graph" } from shape in new[] { "an object", "a structure", "a structure cast to an object", "a structure alone", "a structure in a tuple", "a structure read", "a structure grouped by", "a structure keyed by" } from numbers in new[] { "10,20,30", "10,11,12", "10,20,10", "0,1,2", "0,10,0", "-10,10,20,-20" } select new object[] { mode, shape, numbers };

    /// <summary>
    /// Every structure made is disposed of once it is let go of, as every object is, and one made again and found equal at once, whether or not it holds the very same as the one kept; the structure every observation starts with, which nothing made, never is
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(EqualRows))]
    public void AsManyStructuresAreDisposedOfAsWereMade(string mode, string shape, string numbers)
    {
        var ledger = new Ledger();
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Signed), typeof(Ledger), typeof(int));
        options.AddConstructedTypeDisposal(typeof(SignedObject), typeof(Ledger), typeof(int));
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            ledger.Disposed.Add(int.MinValue);
        };
        var each = numbers.Split(',').Select(int.Parse).ToArray();
        var numbered = new Numbered(ledger, each[0]);
        var root = new CollectionObserver(expressionObserver).ObserveReadOnlyList(new ObservableRangeCollection<Numbered>([numbered]));
        IDisposable query = shape switch
        {
            "an object" => root.ObserveSelect(x => new SignedObject(x.Ledger, x.Number)),
            "a structure" => root.ObserveSelect(x => new Signed(x.Ledger, x.Number)),
            "a structure cast to an object" => root.ObserveSelect(x => (object)new Signed(x.Ledger, x.Number)),
            "a structure alone" => expressionObserver.Observe(x => new Signed(x.Ledger, x.Number), numbered),
            "a structure in a tuple" => root.ObserveSelect(x => new Tuple<object, int>(new Signed(x.Ledger, x.Number), 1)),
            "a structure read" => root.ObserveSelect(x => new Signed(x.Ledger, x.Number).GetHashCode()),
            "a structure grouped by" => root.ObserveGroupBy(x => new Signed(x.Ledger, x.Number)),
            _ => root.ObserveToDictionary(x => new Signed(x.Ledger, x.Number), x => 1)
        };
        for (var i = 1; i < each.Length; ++i)
        {
            numbered.Number = each[i];
            Assert.IsTrue(ledger.Disposed.Count < ledger.Made.Count, $"nothing made is held after change {i}");
        }
        query.Dispose();
        root.Dispose();
        Assert.IsTrue(ledger.Made.Count >= each.Length, "nothing was made again");
        Assert.AreEqual(string.Join(",", ledger.Made.OrderBy(number => number)), string.Join(",", ledger.Disposed.OrderBy(number => number)));
    }

    static (Type Holder, FieldInfo Pointer) HolderOf(Func<Type, bool> isPointer) =>
        typeof(object).Assembly.GetTypes().Where(type => type is { IsValueType: true, IsByRefLike: false, ContainsGenericParameters: false }).SelectMany(type => type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(member => (type, member))).First(held => isPointer(held.member.FieldType));

    /// <summary>
    /// Yields a structure of the runtime's own which holds a pointer and, where the runtime tells the types of pointers to functions apart, one which holds one of those
    /// </summary>
    static IEnumerable<(Type Holder, FieldInfo Pointer)> Holders()
    {
        yield return HolderOf(type => type.IsPointer);
        if (typeof(Type).GetProperty("IsFunctionPointer") is { } isFunctionPointer)
            yield return HolderOf(type => (bool)isFunctionPointer.GetValue(type)!);
    }

    /// <summary>
    /// Structures which differ only in a pointer they hold, as those holding what a library of another language made do, are told apart, and those which hold the same one are not
    /// </summary>
    [TestMethod]
    public void StructuresHoldingDifferentPointersAreToldApart()
    {
        foreach (var (holder, pointer) in Holders())
        {
            object holding(int at)
            {
                var value = RuntimeHelpers.GetUninitializedObject(holder);
                pointer.SetValue(value, new IntPtr(at));
                return value;
            }
            var (holdSame, hashCode) = ((Func<object, object, bool>, Func<object, int>))typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.MadeInstance")!.GetMethod("Of", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [holder])!;
            Assert.IsTrue(holdSame(holding(8), holding(8)), holder.Name);
            Assert.IsFalse(holdSame(holding(8), holding(16)), holder.Name);
            Assert.AreEqual(hashCode(holding(8)), hashCode(holding(8)), holder.Name);
        }
    }

    /// <summary>
    /// Keeps a structure and hands it out each time it is asked for one
    /// </summary>
    public sealed class Keeper(Ledger ledger)
    {
        static readonly ConditionalWeakTable<Ledger, Keeper> keepers = new();

        readonly Signed kept = new(ledger, 10);

        public static Signed Ask(Ledger ledger, int number) =>
            keepers.GetValue(ledger, static ledger => new(ledger)).kept;
    }

    /// <summary>
    /// A structure a method keeps and hands out again as it is asked for another number is not disposed of while it is shown, since nothing tells it from the one shown
    /// </summary>
    [TestMethod]
    [DataRow("direct")]
    [DataRow("accelerated")]
    [DataRow("graph")]
    public void AStructureHandedOutAgainIsNotDisposedOfWhileItIsShown(string mode)
    {
        var ledger = new Ledger();
        var numbered = new Numbered(ledger, 1);
        using var root = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" })).ObserveReadOnlyList(new ObservableRangeCollection<Numbered>([numbered]));
        using var query = root.ObserveSelect(x => Keeper.Ask(x.Ledger, x.Number));
        numbered.Number = 2;
        numbered.Number = 3;
        Assert.AreEqual(0, ledger.Disposed.Count);
        query.Dispose();
        Assert.AreEqual(1, ledger.Disposed.Count);
    }
}
