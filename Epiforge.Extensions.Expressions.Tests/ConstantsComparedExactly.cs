namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ConstantsComparedExactly
{
    record Limit
    {
        public int Least { get; set; }

        public Expression<Func<int, bool>> Above() =>
            x => x > Least;

        public Expression<Func<int, IComparable>> Distance() =>
            x => x - Least;
    }

    class AnnouncingLimit :
        INotifyPropertyChanged
    {
        int least;

        public int Least
        {
            get => least;
            set
            {
                least = value;
                PropertyChanged?.Invoke(this, new(nameof(Least)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public Expression<Func<int, bool>> Above() =>
            x => x > Least;

        public override bool Equals(object? obj) =>
            obj is AnnouncingLimit other && other.Least == Least;

        public override int GetHashCode() =>
            Least;
    }

    readonly struct Approximate(int number, int hidden) :
        IEquatable<Approximate>
    {
        public int Hidden { get; } = hidden;

        public int Number { get; } = number;

        public bool Equals(Approximate other) =>
            other.Number == Number;

        public override bool Equals(object? obj) =>
            obj is Approximate other && Equals(other);

        public override int GetHashCode() =>
            Number;
    }

    struct Measured
    {
        public double Amount;
    }

#if IS_NET_8_0_OR_GREATER
    [InlineArray(2)]
    struct Pair
    {
        int first;
    }

    struct HoldsAPair
    {
        public Pair Pair;
    }

    [TestMethod]
    public void WhatAnInlineArrayHoldsPastItsFirstElementTellsItApart()
    {
        var x = new HoldsAPair();
        var y = new HoldsAPair();
        y.Pair[1] = 1;
        Assert.IsFalse(Expressions.ExpressionEqualityComparer.Default.Equals(Expression.Constant(x), Expression.Constant(y)));
    }
#endif

    sealed class NamedType(Type type, string name) :
        TypeDelegator(type)
    {
        public override string Name =>
            name;
    }

    interface ICounter
    {
        int Next();
    }

    struct Counter :
        ICounter
    {
        int count;

        public int Next() =>
            ++count;
    }

    static IEnumerable<object[]> Different =>
    [
        ["zeros of a double", 0.0, -0.0],
        ["zeros of a float", 0.0f, -0.0f],
        ["bits of a NaN", double.NaN, BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(double.NaN) ^ 1)],
        ["scales of a decimal", 1.0m, 1.00m],
        ["kinds of a time", new DateTime(1, DateTimeKind.Utc), new DateTime(1, DateTimeKind.Local)],
        ["offsets of a time", new DateTimeOffset(2026, 1, 1, 5, 0, 0, TimeSpan.FromHours(5)), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)],
        ["what a structure's own equality leaves out", new Approximate(1, 2), new Approximate(1, 3)],
        ["zeros inside a structure", new Measured { Amount = 0.0 }, new Measured { Amount = -0.0 }],
        ["records", new Limit { Least = 1 }, new Limit { Least = 1 }],
        ["versions", new Version(1, 2), new Version(1, 2)],
        ["types of the app's own making", new NamedType(typeof(int), "a"), new NamedType(typeof(int), "b")]
    ];

    static IEnumerable<object[]> Same =>
    [
        ["strings", "abc", new string(['a', 'b', 'c'])],
        ["integers", 5, 5],
        ["doubles", 1.5, 1.5],
        ["decimals", 1.50m, 1.50m],
        ["times", new DateTime(1, DateTimeKind.Utc), new DateTime(1, DateTimeKind.Utc)],
        ["enumerations", DayOfWeek.Friday, DayOfWeek.Friday],
        ["structures", new Approximate(1, 2), new Approximate(1, 2)],
        ["types", typeof(int), typeof(int)]
    ];

    [TestMethod]
    [DynamicData(nameof(Different))]
    public void ConstantsWhichCanBeToldApartDiffer(string _, object x, object y)
    {
        Assert.IsFalse(Expressions.ExpressionEqualityComparer.Default.Equals(Expression.Constant(x), Expression.Constant(y)));
        Assert.IsFalse(Expressions.ExpressionEqualityComparer.Default.Equals(Expression.Constant(x, typeof(object)), Expression.Constant(y, typeof(object))));
    }

    [TestMethod]
    [DynamicData(nameof(Same))]
    public void ConstantsWhichCannotBeToldApartAreEqual(string _, object x, object y)
    {
        Assert.IsTrue(Expressions.ExpressionEqualityComparer.Default.Equals(Expression.Constant(x), Expression.Constant(y)));
        Assert.AreEqual(Expressions.ExpressionEqualityComparer.Default.GetHashCode(Expression.Constant(x)), Expressions.ExpressionEqualityComparer.Default.GetHashCode(Expression.Constant(y)));
    }

    [TestMethod]
    public void StructuresWhichCanChangeInTheirBoxesDiffer()
    {
        ICounter x = new Counter();
        ICounter y = new Counter();
        Assert.IsFalse(Expressions.ExpressionEqualityComparer.Default.Equals(Expression.Constant(x, typeof(ICounter)), Expression.Constant(y, typeof(ICounter))));
    }

    [TestMethod]
    public void TheHashCodeOfAnObjectDoesNotChangeWithIt()
    {
        var limit = new Limit { Least = 1 };
        var before = Expressions.ExpressionEqualityComparer.Default.GetHashCode(Expression.Constant(limit));
        limit.Least = 2;
        Assert.AreEqual(before, Expressions.ExpressionEqualityComparer.Default.GetHashCode(Expression.Constant(limit)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EqualObjectsHaveQueriesOfTheirOwn(bool observesElementsDirectly)
    {
        var first = new AnnouncingLimit { Least = 3 };
        var second = new AnnouncingLimit { Least = 3 };
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        var numbers = observer.ObserveReadOnlyList(new ObservableCollection<int>([1, 5, 9]));
        using var overFirst = numbers.ObserveWhere(first.Above());
        using var overSecond = numbers.ObserveWhere(second.Above());
        second.Least = 7;
        Assert.IsTrue(overFirst.SequenceEqual([5, 9]));
        Assert.IsTrue(overSecond.SequenceEqual([9]));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TypesOfTheAppsOwnMakingHaveQueriesOfTheirOwn(bool observesElementsDirectly)
    {
        static Expression<Func<int, string>> NameOf(string name) =>
            Expression.Lambda<Func<int, string>>(Expression.Property(Expression.Constant(new NamedType(typeof(int), name), typeof(Type)), nameof(Type.Name)), Expression.Parameter(typeof(int)));
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        var numbers = observer.ObserveReadOnlyList(new ObservableCollection<int>([1]));
        using var first = numbers.ObserveSelect(NameOf("a"));
        using var second = numbers.ObserveSelect(NameOf("b"));
        Assert.AreEqual("a,b", $"{first[0]},{second[0]}");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObjectWithValueEqualityIsLetGoOfWithItsQuery(bool observesElementsDirectly)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        var numbers = observer.ObserveReadOnlyList(new ObservableCollection<int>([1, 5, 9]));
        var captured = OrderOnce(numbers);
        for (var i = 0; i < 10 && captured.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(captured.IsAlive);
        GC.KeepAlive(observer);
        GC.KeepAlive(numbers);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference OrderOnce(IObservableCollectionQuery<int> numbers)
    {
        var limit = new Limit { Least = 3 };
        using (var ordered = numbers.ObserveOrderBy(limit.Distance()))
            Assert.IsTrue(ordered.SequenceEqual([1, 5, 9]));
        return new(limit);
    }
}
