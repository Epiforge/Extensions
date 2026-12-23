namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A construction with an initializer is one construction, whose value is decided by the constructor's arguments and by what is assigned alike, so that however either can change, every way of observing it yields what the lambda does, shows nothing disposed of, and disposes once of everything it made
/// </summary>
[TestClass]
public class ConstructionsWithInitializers
{
    public sealed class Item(string name, int rank) :
        INotifyPropertyChanged
    {
        string name = name;
        int rank = rank;

        public string Name
        {
            get => name;
            set
            {
                name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class Plain(Item? of, int number)
    {
        public Plain() :
            this(null, 0)
        {
        }

        public string? Field;

        readonly int number = number < 0 ? throw new RefusedOnPurposeException() : number;

        public Plain? Inner { get; set; }

        public string? Label { get; set; }

        public Plain Part { get; } = null!;

        public List<int> Tags { get; } = [];

        internal virtual string Describe() =>
            $"{(of is null ? "nothing" : "item")} {number} {Label} {Field} {Inner?.Describe()}";
    }

    public class Made :
        Plain,
        IDisposable
    {
        [ThreadStatic]
        internal static List<Made>? All;

        public Made()
        {
            All?.Add(this);
        }

        public Made(Item? of, int number) :
            base(of, number) =>
            All?.Add(this);

        public Made(IEnumerable<int> of) :
            this(null, of.Sum())
        {
        }

        internal int Disposals;

        public void Dispose() =>
            ++Disposals;

        internal override string Describe() =>
            Disposals == 0 ? base.Describe() : "disposed of";
    }

    public static string Describe(object? value) =>
        value switch
        {
            null => "null",
            Plain plain => plain.Describe(),
            ITuple tuple => string.Join(", ", Enumerable.Range(0, tuple.Length).Select(i => Describe(tuple[i]))),
            _ => value.ToString()!
        };

    static Expression<Func<Item, object?>> Lambda(string shape, Item clock) =>
        shape switch
        {
            "no initializer" => x => new Made(x, 1),
            "all fixed" => x => new Made(null, 1) { Label = "a" },
            "arguments of the element, fixed initializer" => x => new Made(x, 1) { Label = "a" },
            "fixed arguments, changing initializer" => x => new Made(x, 1) { Label = x.Name },
            "changing arguments, fixed initializer" => x => new Made(x, x.Rank) { Label = "a" },
            "all changing" => x => new Made(x, x.Rank) { Label = x.Name },
            "no arguments" => x => new Made { Label = x.Name },
            "a field" => x => new Made(x, 1) { Field = x.Name },
            "arguments of something else, changing initializer" => x => new Made(null, clock.Rank) { Label = x.Name },
            "changing arguments, initializer of something else" => x => new Made(x, x.Rank) { Label = clock.Name },
            "fixed arguments, initializer of something else" => x => new Made(x, 1) { Label = clock.Name },
            "all of something else" => x => new Made(null, clock.Rank) { Label = clock.Name },
            "beside the same without it" => x => Tuple.Create(new Made(x, 1), new Made(x, 1) { Label = x.Name }),
            "beside another with it" => x => Tuple.Create(new Made(x, 1) { Label = "a" }, new Made(x, 1) { Label = x.Name }, new Made(x, 1) { Label = "a" }),
            "a fixed one within a changing one" => x => new Made(x, 1) { Label = x.Name, Inner = new Made(x, 2) { Label = "b" } },
            "a changing one within a fixed one" => x => new Made(x, 1) { Label = "a", Inner = new Made(x, 2) { Label = x.Name } },
            "a fixed one within a fixed one" => x => new Made(x, 1) { Label = "a", Inner = new Made(x, 2) { Label = "b" } },
            "a branch, changing" => x => x.Rank > 2 ? new Made(x, 1) { Label = x.Name } : null,
            "a branch, fixed" => x => x.Rank > 2 ? new Made(x, 1) { Label = "a" } : null,
            "read, changing" => x => new Made(x, 1) { Label = x.Name }.Label + x.Rank,
            "read, fixed" => x => new Made(x, 1) { Label = "a" }.Label + x.Rank,
            "plain, fixed arguments, changing initializer" => x => new Plain(x, 1) { Label = x.Name },
            "plain, arguments of something else, changing initializer" => x => new Plain(null, clock.Rank) { Label = x.Name },
            "plain, all of something else" => x => new Plain(null, clock.Rank) { Label = clock.Name },
            "plain, beside the same without it" => x => Tuple.Create(new Plain(null, clock.Rank), new Plain(null, clock.Rank) { Label = x.Name }),
            "plain, a made one within it" => x => new Plain(x, 1) { Label = x.Name, Inner = new Made(x, 2) { Label = "b" } },
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

    static readonly string[] shapes =
    [
        "no initializer",
        "all fixed",
        "arguments of the element, fixed initializer",
        "fixed arguments, changing initializer",
        "changing arguments, fixed initializer",
        "all changing",
        "no arguments",
        "a field",
        "arguments of something else, changing initializer",
        "changing arguments, initializer of something else",
        "fixed arguments, initializer of something else",
        "all of something else",
        "beside the same without it",
        "beside another with it",
        "a fixed one within a changing one",
        "a changing one within a fixed one",
        "a fixed one within a fixed one",
        "a branch, changing",
        "a branch, fixed",
        "read, changing",
        "read, fixed",
        "plain, fixed arguments, changing initializer",
        "plain, arguments of something else, changing initializer",
        "plain, all of something else",
        "plain, beside the same without it",
        "plain, a made one within it"
    ];

    static IEnumerable<object[]> Observations =>
        from shape in shapes
        from accelerated in new[] { true, false }
        from disposing in new[] { true, false }
        select new object[] { shape, accelerated, disposing };

    static IEnumerable<object[]> Queries =>
        from shape in shapes
        from kind in new[] { "select", "where", "order by" }
        from accelerated in new[] { true, false }
        from direct in new[] { true, false }
        from disposing in new[] { true, false }
        select new object[] { shape, kind, accelerated, direct, disposing };

    static ExpressionObserver Observer(bool accelerated, bool direct, bool disposing) =>
        new(new ExpressionObserverOptions { UseObservationAcceleration = accelerated, ObservesElementsDirectly = direct, DisposeConstructedObjects = disposing });

    static string Expected(Func<Item, object?> compiled, Item item)
    {
        var made = Made.All;
        Made.All = null;
        try
        {
            return Describe(compiled(item));
        }
        finally
        {
            Made.All = made;
        }
    }

    static void AssertDisposedOf(bool disposing) =>
        Assert.IsTrue(Made.All!.TrueForAll(made => made.Disposals == (disposing ? 1 : 0)), $"of {Made.All.Count} made, the times each was disposed of were {string.Join(", ", Made.All.Select(made => made.Disposals))}");

    [TestMethod]
    [DynamicData(nameof(Observations))]
    public void AnObservationYieldsWhatItsLambdaDoes(string shape, bool accelerated, bool disposing)
    {
        Made.All = [];
        var clock = new Item("noon", 12);
        var item = new Item("bo", 3);
        var lambda = Lambda(shape, clock);
        var compiled = lambda.Compile();
        using (var expression = Observer(accelerated, false, disposing).Observe(lambda, item))
        {
            void check(string when)
            {
                Assert.IsNull(expression.Evaluation.Fault, $"{when}: {expression.Evaluation.Fault}");
                Assert.AreEqual(Expected(compiled, item), Describe(expression.Evaluation.Result), when);
            }
            check("as built");
            item.Name = "al";
            check("once the name changed");
            item.Rank = 1;
            check("once the rank changed");
            clock.Rank = 13;
            check("once something else's rank changed");
            item.Rank = 4;
            check("once the rank changed again");
            clock.Name = "one";
            check("once something else's name changed");
        }
        AssertDisposedOf(disposing);
        Made.All = null;
    }

    [TestMethod]
    [DynamicData(nameof(Queries))]
    public void AQueryHoldsWhatItsLambdaYields(string shape, string kind, bool accelerated, bool direct, bool disposing)
    {
        Made.All = [];
        var clock = new Item("noon", 12);
        var items = new ObservableRangeCollection<Item>([new Item("bo", 3), new Item("al", 1), new Item("cy", 5)]);
        var lambda = Lambda(shape, clock);
        var compiled = lambda.Compile();
        var described = Expression.Lambda<Func<Item, IComparable>>(Expression.Call(typeof(ConstructionsWithInitializers), nameof(Describe), null, lambda.Body), lambda.Parameters);
        var matching = Expression.Lambda<Func<Item, bool>>(Expression.Call(described.Body, typeof(string).GetMethod(nameof(string.EndsWith), [typeof(string)])!, Expression.Constant("o  ")), lambda.Parameters);
        using (var source = new CollectionObserver(Observer(accelerated, direct, disposing)).ObserveReadOnlyList(items))
        using (var held = kind is "select" ? source.ObserveSelect(lambda) : null)
        using (var kept = kind is "where" ? source.ObserveWhere(matching) : kind is "order by" ? source.ObserveOrderBy(described) : null)
        {
            void check(string when)
            {
                if (held is not null)
                    CollectionAssert.AreEqual(items.Select(item => Expected(compiled, item)).ToList(), held.Select(Describe).ToList(), when);
                else if (kind is "where")
                    CollectionAssert.AreEqual(items.Where(item => Expected(compiled, item).EndsWith("o  ")).ToList(), kept!.ToList(), when);
                else
                    CollectionAssert.AreEqual(items.Select(item => Expected(compiled, item)).OrderBy(described => described).ToList(), kept!.Select(item => Expected(compiled, item)).ToList(), when);
                Assert.IsNull((held?.OperationFault) ?? kept?.OperationFault, when);
            }
            check("as built");
            items[0].Name = "di";
            check("once a name changed");
            items[1].Rank = 4;
            items[2].Rank = 2;
            check("once ranks changed");
            clock.Rank = 13;
            check("once something else's rank changed");
            items.Add(new Item("bo", 3));
            check("once an item was added");
            clock.Name = "one";
            check("once something else's name changed");
            items.RemoveAt(1);
            check("once an item was removed");
            items[0] = new Item("bo", 6);
            check("once an item was replaced");
            items.Add(items[1]);
            items[1].Name = "bo";
            check("once an item held twice changed");
        }
        AssertDisposedOf(disposing);
        Made.All = null;
    }

    public static string Fail() =>
        throw new ThrownOnPurposeException();

    public sealed class ThrownOnPurposeException :
        Exception;

    /// <summary>
    /// Where what is assigned throws, the observation holds what it threw, and nothing made for it is left undisposed
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void NothingIsLeftUndisposedWhereWhatIsAssignedThrows(bool accelerated, bool direct)
    {
        Made.All = [];
        var item = new Item("bo", 3);
        Expression<Func<Item, object?>> lambda = x => new Made(x, 1) { Label = Fail(), Inner = new Made(x, 2) };
        var observer = Observer(accelerated, direct, true);
        using (var expression = observer.Observe(lambda, item))
            Assert.IsInstanceOfType<ThrownOnPurposeException>(expression.Evaluation.Fault);
        using (var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<Item>([item])))
        using (var query = source.ObserveSelect(lambda))
            Assert.IsNotNull(query.OperationFault);
        AssertDisposedOf(true);
        Made.All = null;
    }

    public sealed class RefusedOnPurposeException :
        Exception;

    /// <summary>
    /// Where the constructor and what is assigned both throw, the observation holds what the constructor threw, as the lambda throws it
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void WhatTheConstructorThrowsIsHeldBeforeWhatIsAssignedThrows(bool accelerated, bool disposing)
    {
        Expression<Func<Item, object?>> lambda = x => new Made(x, -1) { Label = Fail() };
        var item = new Item("bo", 3);
        Assert.ThrowsExactly<RefusedOnPurposeException>(() => lambda.Compile()(item));
        using var expression = Observer(accelerated, false, disposing).Observe(lambda, item);
        Assert.IsInstanceOfType<RefusedOnPurposeException>(expression.Evaluation.Fault);
    }

    static IEnumerable<object[]> Ways =>
        from initialized in new[] { true, false }
        from accelerated in new[] { true, false }
        from direct in new[] { true, false }
        from disposing in new[] { true, false }
        select new object[] { initialized, accelerated, direct, disposing };

    /// <summary>
    /// What nothing can change is constructed once and held as what it is assigned to is constructed again, whether or not it is to be disposed of
    /// </summary>
    /// <remarks>
    /// The graph constructs one object more for a construction with an initializer, which it never shows, its node for the construction alone holding one of its own
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void WhatCannotChangeIsConstructedOnce(bool initialized, bool accelerated, bool direct, bool disposing)
    {
        Made.All = [];
        var constructed = initialized && !accelerated ? 2 : 1;
        Expression<Func<Item, object?>> lambda = initialized ? x => new Plain { Inner = new Made(x, 1) { Label = "a" }, Label = x.Name } : x => new Plain { Inner = new Made(x, 1), Label = x.Name };
        var item = new Item("bo", 3);
        var observer = Observer(accelerated, direct, disposing);
        using (var expression = observer.Observe(lambda, item))
        {
            var first = ((Plain)expression.Evaluation.Result!).Inner;
            foreach (var name in new[] { "al", "cy", "di" })
            {
                item.Name = name;
                Assert.AreEqual(name, ((Plain)expression.Evaluation.Result!).Label);
                Assert.AreSame(first, ((Plain)expression.Evaluation.Result!).Inner);
            }
        }
        Assert.AreEqual(constructed, Made.All.Count);
        AssertDisposedOf(disposing);
        Made.All = [];
        using (var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<Item>([item, new Item("ed", 4)])))
        using (var query = source.ObserveSelect(lambda))
        {
            var first = ((Plain)query[0]!).Inner;
            foreach (var name in new[] { "al", "cy", "bo" })
            {
                item.Name = name;
                Assert.AreEqual(name, ((Plain)query[0]!).Label);
                Assert.AreSame(first, ((Plain)query[0]!).Inner);
            }
        }
        Assert.AreEqual(2 * constructed, Made.All.Count);
        AssertDisposedOf(disposing);
        Made.All = null;
    }

    public static string LabelOf(IReadOnlyCollection<int> numbers) =>
        numbers.Count % 2 == 0 ? $"{numbers.Count}" : throw new ThrownOnPurposeException();

    /// <summary>
    /// What is constructed of a collection is constructed again as its contents change, and none of it is left undisposed where what is assigned throws for some contents and not for others
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void WhatIsConstructedOfACollectionFollowsItsContents(bool throwing, bool accelerated, bool direct, bool disposing)
    {
        Made.All = [];
        Expression<Func<ObservableRangeCollection<int>, object?>> lambda = throwing ? c => new Made(c) { Label = LabelOf(c) } : c => new Plain { Inner = new Made(c), Label = "a" };
        var compiled = lambda.Compile();
        var numbers = new ObservableRangeCollection<int>([1, 2]);
        void check(object? result, Exception? fault)
        {
            if (throwing && numbers.Count % 2 != 0)
                Assert.IsNotNull(fault);
            else
            {
                Assert.IsNull(fault);
                var made = Made.All;
                Made.All = null;
                Assert.AreEqual(Describe(compiled(numbers)), Describe(result));
                Made.All = made;
            }
        }
        var observer = Observer(accelerated, direct, disposing);
        using (var expression = observer.Observe(lambda, numbers))
        using (var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<ObservableRangeCollection<int>>([numbers])))
        using (var query = source.ObserveSelect(lambda))
        {
            void checkBoth()
            {
                check(expression.Evaluation.Result, expression.Evaluation.Fault);
                check(query.OperationFault is null ? query[0] : null, query.OperationFault);
            }
            checkBoth();
            foreach (var number in new[] { 3, 4, 5, 6 })
            {
                numbers.Add(number);
                checkBoth();
                numbers[0] = number;
                checkBoth();
            }
        }
        AssertDisposedOf(disposing);
        Made.All = null;
    }

    static IEnumerable<object[]> Refused =>
        from shape in new[] { "an initializer of a part", "a collection initializer", "a collection" }
        from accelerated in new[] { true, false }
        from direct in new[] { true, false }
        select new object[] { shape, accelerated, direct };

    /// <summary>
    /// What neither way of observing supports is refused alike by both, as it is observed
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Refused))]
    public void AnInitializerWhichAssignsNoMemberIsRefusedAlike(string shape, bool accelerated, bool direct)
    {
        Expression<Func<Item, object?>> lambda = shape switch
        {
            "an initializer of a part" => x => new Made(x, 1) { Part = { Label = x.Name } },
            "a collection initializer" => x => new Made(x, 1) { Tags = { 1, x.Rank } },
            _ => x => new List<int> { 1, x.Rank }
        };
        var observer = Observer(accelerated, direct, true);
        var item = new Item("bo", 3);
        Assert.ThrowsExactly<NotSupportedException>(() => observer.Observe(lambda, item));
        using var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<Item>([item]));
        Assert.ThrowsExactly<NotSupportedException>(() => source.ObserveSelect(lambda));
    }
}
