namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A collection is followed through every kind of node there is, or the kind is named here with why it isn't
/// </summary>
[TestClass]
public class EveryKindOfNodeIsFollowed
{
    sealed class Pile(IEnumerable<int> items) :
        ObservableCollection<int>(items)
    {
        public Pile() :
            this([])
        {
        }

        public static Pile Both(Pile first, Pile second) =>
            [first.Sum(), second.Sum()];

        public static bool operator true(Pile pile) =>
            pile.Sum() > 0;

        public static bool operator false(Pile pile) =>
            pile.Sum() <= 0;
    }

    sealed class Shelf
    {
        public Shelf()
        {
        }

        public Shelf(IEnumerable<int> items) =>
            Items = items;

        public IEnumerable<int> Items { get; set; } = [];

        public List<object> Many { get; } = [];

        public int this[IEnumerable<int> items] =>
            One(items);

        public static int All(IEnumerable<object> those) =>
            those.Aggregate(0, (sum, one) => sum * 100 + One((IEnumerable<int>)one));

        public static int Any(object items) =>
            One((IEnumerable<int>)items);

        public static int One(IEnumerable<int> items) =>
            items.Sum();

        public static int Of(Shelf shelf) =>
            One(shelf.Items) + All(shelf.Many);

        public static int Two(Pile first, Pile second) =>
            One(first) * 100 + One(second);

        public static int Two(Pile first, int second) =>
            One(first) * 100 + second;
    }

    static readonly MethodInfo all = new Func<IEnumerable<object>, int>(Shelf.All).Method;
    static readonly MethodInfo both = new Func<Pile, Pile, Pile>(Pile.Both).Method;
    static readonly MethodInfo of = new Func<Shelf, int>(Shelf.Of).Method;
    static readonly MethodInfo one = new Func<IEnumerable<int>, int>(Shelf.One).Method;
    static readonly MethodInfo two = new Func<Pile, Pile, int>(Shelf.Two).Method;
    static readonly MethodInfo twoNumbers = new Func<Pile, int, int>(Shelf.Two).Method;

    /// <summary>
    /// Kinds which can neither take a collection nor pass one on to where nobody shows it
    /// </summary>
    static readonly Dictionary<ExpressionType, string> named = new()
    {
        [ExpressionType.ArrayIndex] = "takes an array, which announces nothing, and a number",
        [ExpressionType.ArrayLength] = "takes an array, which announces nothing",
        [ExpressionType.Constant] = "is the collection itself, shown by whoever takes it",
        [ExpressionType.Default] = "takes nothing",
        [ExpressionType.MemberAccess] = "shows the collection it reads, which every row here relies on",
        [ExpressionType.NewArrayBounds] = "takes numbers",
        [ExpressionType.Parameter] = "is the collection itself, shown by whoever takes it",
        [ExpressionType.Quote] = "goes to a query as a lambda, which that reads itself",
        [ExpressionType.Throw] = "hands an exception on, which is shown where it is caught",
        [ExpressionType.TypeEqual] = "asks for the type, which stays",
        [ExpressionType.TypeIs] = "asks for the type, which stays",
        [ExpressionType.Unbox] = "takes a value in a box"
    };

    static readonly HashSet<ExpressionType> refused =
    [
        ExpressionType.Assign, ExpressionType.Block, ExpressionType.DebugInfo, ExpressionType.Dynamic, ExpressionType.Extension, ExpressionType.Goto, ExpressionType.Label, ExpressionType.Lambda, ExpressionType.Loop, ExpressionType.RuntimeVariables, ExpressionType.Switch,
        .. Enum.GetValues<ExpressionType>().Where(kind => kind is >= ExpressionType.AddAssign and <= ExpressionType.PostDecrementAssign)
    ];

    /// <summary>
    /// Yields a number which a kind of node makes of two collections, or <c>null</c> if there is no way here to have it do so
    /// </summary>
    static Expression? Made(ExpressionType kind, Expression first, Expression second)
    {
        static Expression read(Expression given) =>
            Expression.Call(one, given);
        switch (kind)
        {
            case ExpressionType.Call:
                return read(first);
            case ExpressionType.Coalesce:
                return read(Expression.Coalesce(first, second));
            case ExpressionType.Conditional:
                return read(Expression.Condition(Expression.Constant(true), first, second));
            case ExpressionType.Convert or ExpressionType.ConvertChecked:
                return Expression.Add(read(Expression.Convert(Expression.MakeUnary(kind, first, typeof(object)), typeof(Pile))), Expression.MakeUnary(kind, second, typeof(int), one));
            case ExpressionType.Index:
                return Expression.MakeIndex(Expression.Constant(new Shelf()), typeof(Shelf).GetProperty("Item"), [first]);
            case ExpressionType.Invoke:
                return Expression.Add(Expression.Invoke(Expression.Constant(new Func<IEnumerable<int>, int>(Shelf.One)), first), Expression.Invoke(Expression.Lambda<Func<Pile, int>>(read(taken), taken), second));
            case ExpressionType.ListInit:
                return Expression.Call(all, Expression.ListInit(Expression.New(typeof(List<object>)), first, second));
            case ExpressionType.MemberInit:
                return Expression.Call(of, Expression.MemberInit(Expression.New(typeof(Shelf)), Expression.Bind(typeof(Shelf).GetProperty(nameof(Shelf.Items))!, first), Expression.ListBind(typeof(Shelf).GetProperty(nameof(Shelf.Many))!, Expression.ElementInit(typeof(List<object>).GetMethod("Add")!, second))));
            case ExpressionType.New:
                return Expression.Call(of, Expression.New(typeof(Shelf).GetConstructor([typeof(IEnumerable<int>)])!, first));
            case ExpressionType.NewArrayInit:
                return Expression.Call(all, Expression.NewArrayInit(typeof(object), first, second));
            case ExpressionType.Try:
                return read(Expression.TryCatch(first, Expression.Catch(typeof(Exception), second)));
            case ExpressionType.TypeAs:
                return read(Expression.TypeAs(Expression.TypeAs(first, typeof(object)), typeof(Pile)));
            case ExpressionType.AndAlso or ExpressionType.OrElse:
                return read(Expression.MakeBinary(kind, first, second, false, both));
            case ExpressionType.LeftShift or ExpressionType.RightShift:
                return Expression.MakeBinary(kind, first, Expression.Constant(1), false, twoNumbers);
        }
        try
        {
            return Expression.MakeBinary(kind, first, second, false, two);
        }
        catch (ArgumentException)
        {
        }
        try
        {
            return Expression.MakeUnary(kind, first, null!, one);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    static readonly ParameterExpression taken = Expression.Parameter(typeof(Pile));

    [TestMethod]
    public void OrItsKindIsNamed()
    {
        var wrong = new List<string>();
        foreach (var kind in Enum.GetValues<ExpressionType>())
        {
            var (first, second) = (new Pile([1]), new Pile([2]));
            if (named.ContainsKey(kind) || refused.Contains(kind))
                continue;
            if (Made(kind, Expression.Constant(first), Expression.Constant(second)) is not { } made)
            {
                wrong.Add($"{kind}: nobody says what becomes of it");
                continue;
            }
            var lambda = Expression.Lambda<Func<int>>(made);
            var wanted = lambda.Compile();
            using var observed = new ExpressionObserver().Observe(lambda);
            foreach (var pile in new[] { first, second })
            {
                pile.Add(5);
                if (observed.Evaluation is not (null, var result) || result != wanted())
                    wrong.Add($"{kind}: {observed.Evaluation} in place of {wanted()} after a change of the {(pile == first ? "first" : "second")}");
            }
        }
        Assert.AreEqual("", string.Join("; ", wrong));
    }

    [TestMethod]
    public void OrItsKindIsRefused()
    {
        var number = Expression.Variable(typeof(int));
        var leave = Expression.Label();
        Expression changed(ExpressionType kind) =>
            kind is >= ExpressionType.PreIncrementAssign and <= ExpressionType.PostDecrementAssign ? Expression.MakeUnary(kind, number, null!) : kind is ExpressionType.PowerAssign ? Expression.PowerAssign(Expression.Variable(typeof(double)), Expression.Constant(2.0)) : Expression.MakeBinary(kind, number, Expression.Constant(2));
        foreach (var kind in refused.Except([ExpressionType.Dynamic, ExpressionType.Extension]))
        {
            Expression node = kind switch
            {
                ExpressionType.Block => Expression.Block(Expression.Constant(1)),
                ExpressionType.DebugInfo => Expression.DebugInfo(Expression.SymbolDocument("here"), 1, 1, 1, 2),
                ExpressionType.Goto => Expression.Goto(leave),
                ExpressionType.Label => Expression.Label(leave),
                ExpressionType.Lambda => Expression.Lambda(Expression.Constant(1)),
                ExpressionType.Loop => Expression.Loop(Expression.Constant(1)),
                ExpressionType.RuntimeVariables => Expression.RuntimeVariables(number),
                ExpressionType.Switch => Expression.Switch(Expression.Constant(1), Expression.SwitchCase(Expression.Empty(), Expression.Constant(1))),
                _ => changed(kind)
            };
            Assert.AreEqual(kind, node.NodeType);
            Assert.ThrowsExactly<NotSupportedException>(() => new ExpressionObserver().Observe(Expression.Lambda<Func<int>>(Expression.TryFinally(Expression.Constant(1), node))), $"{kind}");
        }
    }

    /// <summary>
    /// The kinds an element's own collection is followed through, too: all which give it to code the lambda can't see, but not where it is given to a new object
    /// </summary>
    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void WhereTheCollectionIsOfTheElement()
    {
        var runner = new Runner("one", 1);
        runner.Splits.Add(1);
        var sum = new Func<IEnumerable<int>, int>(Shelf.One);
        var shelf = new Shelf();
        Expression<Func<Runner, int>>[] ways =
        [
            who => Shelf.One(who.Splits),
            who => sum(who.Splits),
            who => Shelf.All(new object[] { who.Splits }),
            who => Shelf.All(new List<object> { who.Splits }),
            who => shelf[who.Splits],
            who => Shelf.All(new[] { who.Splits })
        ];
        var who = Expression.Parameter(typeof(Runner));
        var asObject = Expression.Convert(Expression.Property(who, nameof(Runner.Splits)), typeof(object));
        ways = [.. ways, Expression.Lambda<Func<Runner, int>>(Expression.Call(new Func<object, int>(Shelf.Any).Method, asObject), who)];
        var seen = Array.ConvertAll(ways, way => new ExpressionObserver().Observe(way, runner));
        runner.Splits.Add(4);
        Assert.AreEqual("5 5 5 5 5 5 5", string.Join(" ", seen.Select(way => way.Evaluation.Result)));
        using var rows = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(who => new Shelf { Items = who.Splits });
        using var anew = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(who => new KeyValuePair<int, Shelf>(who.Splits.Count, new Shelf { Items = who.Splits }));
        var (row, beside) = (rows[0], anew[0].Value);
        runner.Splits.Add(5);
        Assert.AreSame(row, rows[0]);
        Assert.AreEqual(runner.Splits.Count, anew[0].Key);
        Assert.AreNotSame(beside, anew[0].Value);
    }

    [TestMethod]
    public void WhereSomebodyAddsAKindOrAWayToVisitOne()
    {
        string[] passedOn = ["VisitCatchBlock", "VisitConditional", "VisitDefault", "VisitLabelTarget", "VisitMemberAssignment", "VisitMemberBinding", "VisitMemberListBinding", "VisitMemberMemberBinding", "VisitTry", "VisitTypeBinary"];
        string[] ofRefused = ["VisitBlock", "VisitDebugInfo", "VisitDynamic", "VisitExtension", "VisitGoto", "VisitLabel", "VisitLambda", "VisitLoop", "VisitRuntimeVariables", "VisitSwitch", "VisitSwitchCase"];
        string[] given = ["VisitBinary", "VisitConstant", "VisitElementInit", "VisitIndex", "VisitInvocation", "VisitListInit", "VisitMember", "VisitMemberInit", "VisitMethodCall", "VisitNew", "VisitNewArray", "VisitParameter", "VisitUnary"];
        var ways = typeof(ExpressionVisitor).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(method => method.IsVirtual && method.Name.StartsWith("Visit", StringComparison.Ordinal)).Select(method => method.Name).Distinct();
        Assert.AreEqual("", string.Join(", ", ways.Except([.. passedOn, .. ofRefused, .. given])));
        Assert.AreEqual(85, Enum.GetValues<ExpressionType>().Length);
    }

    sealed class Offer(Pile? pile, int? price) :
        INotifyPropertyChanged
    {
        int? price = price;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Pile? Pile =>
            pile;

        public int? Price
        {
            get => price;
            set
            {
                price = value;
                PropertyChanged?.Invoke(this, new(nameof(Price)));
            }
        }
    }

    readonly record struct Total(long Of)
    {
        public static implicit operator Total(long of) =>
            new(of);

        public static implicit operator Total(Pile pile) =>
            new(pile.Sum());
    }

    /// <summary>
    /// The conversion of what is there in the place of nothing is a lambda expression of its own, which the compiler writes
    /// </summary>
    [TestMethod]
    public void AlsoWhereWhatStandsInForNothingIsOfAnotherType()
    {
        static void assertFollows<TResult>(Expression<Func<Offer, TResult>> selector, Func<Offer, TResult> compiled)
        {
            var pile = new Pile([1, 2]);
            var offers = new ObservableCollection<Offer> { new(pile, null), new(null, 3) };
            var all = new CollectionObserver().ObserveReadOnlyList(offers).ObserveSelect(selector);
            foreach (var change in new Action[] { () => { }, () => offers[0].Price = 4, () => offers[1].Price = null, () => pile.Add(5) })
            {
                change();
                Assert.IsNull(all.OperationFault, selector.ToString());
                CollectionAssert.AreEqual(offers.Select(compiled).ToArray(), all.ToArray(), selector.ToString());
            }
        }
        assertFollows(offer => offer.Price ?? 0.5m, offer => offer.Price ?? 0.5m);
        assertFollows(offer => offer.Price ?? 0.5, offer => offer.Price ?? 0.5);
        assertFollows(offer => offer.Price ?? new Total(9), offer => offer.Price ?? new Total(9));
        assertFollows(offer => offer.Pile ?? new Total(9), offer => offer.Pile ?? new Total(9));
    }

    static decimal Half(int price) =>
        price / 2m;

    static decimal Twice(int price) =>
        price * 2m;

    /// <summary>
    /// The same for a tree somebody made by hand, whose conversion may be any method, and may do more than convert
    /// </summary>
    [NotByTheGraph("The graph doesn't follow what the conversion of a ?? reads elsewhere, which C# doesn't write")]
    [TestMethod]
    public void WhateverMethodConvertsItAndNothingMore()
    {
        var offer = Expression.Parameter(typeof(Offer));
        var price = Expression.Parameter(typeof(int));
        var offers = new ObservableCollection<Offer> { new(null, 3) };
        var all = new CollectionObserver().ObserveReadOnlyList(offers);
        IObservableCollectionQuery<Offer> those(Expression conversion) =>
            all.ObserveWhere(Expression.Lambda<Func<Offer, bool>>(Expression.GreaterThan(Expression.Coalesce(Expression.Property(offer, nameof(Offer.Price)), Expression.Constant(0m), Expression.Lambda(conversion, price)), Expression.Constant(4m)), offer));
        var halves = those(Expression.Convert(price, typeof(decimal), new Func<int, decimal>(Half).Method));
        var twices = those(Expression.Convert(price, typeof(decimal), new Func<int, decimal>(Twice).Method));
        Assert.IsEmpty(halves);
        Assert.HasCount(1, twices);
        offers[0].Price = 10;
        Assert.HasCount(1, halves);
        var limit = new Runner("limit", 1);
        var asTheRunnerDoes = those(Expression.Convert(Expression.Property(Expression.Constant(limit), nameof(Runner.Minutes)), typeof(decimal)));
        Assert.IsEmpty(asTheRunnerDoes);
        limit.Minutes = 100;
        Assert.HasCount(1, asTheRunnerDoes);
    }
}
