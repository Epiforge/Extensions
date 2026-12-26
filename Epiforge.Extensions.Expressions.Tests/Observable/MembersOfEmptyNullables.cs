namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A member of a nullable which holds no value gives what it gives in compiled code, by every way an expression is observed, and is followed as the nullable is filled and emptied, while a member of a null reference still faults
/// </summary>
/// <remarks>
/// A boxed nullable which holds no value is null, as a null reference is, and only the type of the expression reading the member tells the two apart. A lambda of one argument, of none and of two are observed by different ways, as is each under the options which turn one of them off, so that every row takes them all
/// </remarks>
[TestClass]
public class MembersOfEmptyNullables
{
    /// <summary>
    /// A structure whose text, equality and hash code are its own and which announces changes, so that what reads through it is never observed without the graph
    /// </summary>
    public readonly struct Money(int amount) :
        INotifyPropertyChanged
    {
        public int Amount { get; } = amount;

        public override bool Equals([NotNullWhen(true)] object? obj) =>
            obj is Money other && other.Amount == Amount;

        public override int GetHashCode() =>
            Amount + 1000;

        public override string ToString() =>
            $"{Amount} coins";

        event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
        {
            add { }
            remove { }
        }
    }

    public sealed class Order :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;

        public BigIntegerHolder? Big { get; private set; }

        public Money? Cash { get; private set; }

        public DayOfWeek? Day { get; private set; }

        public decimal? Discount { get; private set; }

        public TimeSpan? Duration { get; private set; }

        public Guid? Id { get; private set; }

        public KeyValuePair<string, int?> Keyed { get; private set; }

        public List<int?> Listed { get; private set; } = [null];

        public Order? Next { get; private set; }

        public int? Number { get; private set; }

        public int?[] Numbers { get; private set; } = [null];

        public (int, int?) Paired { get; private set; }

        public (int, int)? Pair { get; private set; }

        public DateTime? Shipped { get; private set; }

        public int Subscribers =>
            propertyChanged?.GetInvocationList().Length ?? 0;

        public string? Text { get; private set; }

        public DateTime Then { get; } = new(2020, 1, 1);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => propertyChanged += value;
            remove => propertyChanged -= value;
        }

        public Order Fill(bool isFull, int number = 3)
        {
            Big = isFull ? new BigIntegerHolder(number) : null;
            Cash = isFull ? new Money(number) : null;
            Day = isFull ? DayOfWeek.Monday : null;
            Discount = isFull ? number + 0.50m : null;
            Duration = isFull ? TimeSpan.FromSeconds(number) : null;
            Id = isFull ? new Guid(number, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0) : null;
            Keyed = new("key", isFull ? number : null);
            Listed = [isFull ? number : null];
            Next = isFull ? null : new Order { Text = "next" };
            Number = isFull ? number : null;
            Numbers = [isFull ? number : null];
            Paired = (1, isFull ? number : null);
            Pair = isFull ? (number, 1) : null;
            Shipped = isFull ? new DateTime(2020, 1, 1).AddDays(number) : null;
            Text = isFull ? "text" : null;
            foreach (var name in new[] { nameof(Big), nameof(Cash), nameof(Day), nameof(Discount), nameof(Duration), nameof(Id), nameof(Keyed), nameof(Listed), nameof(Next), nameof(Number), nameof(Numbers), nameof(Paired), nameof(Pair), nameof(Shipped), nameof(Text) })
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            return this;
        }

        public Order SetNumber(int? number)
        {
            Number = number;
            propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number)));
            return this;
        }
    }

    /// <summary>
    /// A structure of more than one word which the runtime knows nothing of
    /// </summary>
    public readonly record struct BigIntegerHolder(System.Numerics.BigInteger Value);

    sealed class Replacement(ParameterExpression parameter, Expression replacement) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            ReferenceEquals(node, parameter) ? replacement : node;
    }

    static readonly (string Name, Func<ExpressionObserverOptions> Create)[] ways =
    [
        ("default options", () => new()),
#pragma warning disable CS0618 // Type or member is obsolete
        ("direct subscription off", () => new() { UseDirectSubscription = false }),
#pragma warning restore CS0618 // Type or member is obsolete
        ("acceleration off", () => new() { UseObservationAcceleration = false }),
        ("elements observed directly", () => new() { ObservesElementsDirectly = true })
    ];

    static readonly Dictionary<string, Action> members = new(
    [
        Row(o => o.Number.HasValue, o => o.Number.HasValue, "Boolean False"),
        Row(o => !o.Number.HasValue, o => !o.Number.HasValue, "Boolean True"),
        Row(o => o.Shipped.HasValue, o => o.Shipped.HasValue, "Boolean False"),
        Row(o => o.Day.HasValue, o => o.Day.HasValue, "Boolean False"),
        Row(o => o.Discount.HasValue, o => o.Discount.HasValue, "Boolean False"),
        Row(o => o.Cash.HasValue, o => o.Cash.HasValue, "Boolean False"),
        Row(o => o.Big.HasValue, o => o.Big.HasValue, "Boolean False"),
        Row(o => o.Id.HasValue, o => o.Id.HasValue, "Boolean False"),
        Row(o => o.Duration.HasValue, o => o.Duration.HasValue, "Boolean False"),
        Row(o => o.Numbers[0].HasValue, o => o.Numbers[0].HasValue, "Boolean False"),
        Row(o => o.Listed[0].HasValue, o => o.Listed[0].HasValue, "Boolean False"),
        Row(o => o.Paired.Item2.HasValue, o => o.Paired.Item2.HasValue, "Boolean False"),
        Row(o => o.Pair.HasValue, o => o.Pair.HasValue, "Boolean False"),
        Row(o => o.Keyed.Value.HasValue, o => o.Keyed.Value.HasValue, "Boolean False"),
        Row(o => o.Next!.Number.HasValue, o => o.Next!.Number.HasValue, "Boolean False"),
        Row(o => (o.Shipped - o.Then).HasValue, o => (o.Shipped - o.Then).HasValue, "Boolean False"),
        Row(o => o.Number!.Value, o => o.Number!.Value, "threw InvalidOperationException"),
        Row(o => o.Shipped!.Value.Year, o => o.Shipped!.Value.Year, "threw InvalidOperationException"),
        Row(o => o.Cash!.Value.Amount, o => o.Cash!.Value.Amount, "threw InvalidOperationException"),
        Row(o => o.Duration!.Value.Seconds, o => o.Duration!.Value.Seconds, "threw InvalidOperationException"),
        Row(o => o.Pair!.Value.Item1, o => o.Pair!.Value.Item1, "threw InvalidOperationException"),
        Row(o => o.Number.HasValue && o.Number.Value > 3, o => o.Number.HasValue && o.Number.Value > 3, "Boolean False"),
        Row(o => o.Number.HasValue ? o.Number.Value : -1, o => o.Number.HasValue ? o.Number.Value : -1, "Int32 -1"),
        Row(o => o.Number.GetValueOrDefault(), o => o.Number.GetValueOrDefault(), "Int32 0"),
        Row(o => o.Number.GetValueOrDefault(5), o => o.Number.GetValueOrDefault(5), "Int32 5"),
        Row(o => o.Day.GetValueOrDefault(DayOfWeek.Friday), o => o.Day.GetValueOrDefault(DayOfWeek.Friday), "DayOfWeek Friday"),
        Row(o => o.Shipped.GetValueOrDefault().Year, o => o.Shipped.GetValueOrDefault().Year, "Int32 1"),
        Row(o => o.Cash.GetValueOrDefault().Amount, o => o.Cash.GetValueOrDefault().Amount, "Int32 0"),
        Row(o => o.Cash.GetValueOrDefault(new Money(9)), o => o.Cash.GetValueOrDefault(new Money(9)), "Money 9 coins"),
        Row(o => o.Number.ToString(), o => o.Number.ToString(), "String "),
        Row(o => o.Day.ToString(), o => o.Day.ToString(), "String "),
        Row(o => o.Number.GetHashCode(), o => o.Number.GetHashCode(), "Int32 0"),
        Row(o => o.Number.Equals(null), o => o.Number.Equals(null), "Boolean True"),
        Row(o => o.Number.Equals(3), o => o.Number.Equals(3), "Boolean False"),
        Row(o => o.Number.Equals(o.Listed[0]), o => o.Number.Equals(o.Listed[0]), "Boolean True"),
        Row(o => o.Cash.ToString(), o => o.Cash.ToString(), "String "),
        Row(o => o.Cash.GetHashCode(), o => o.Cash.GetHashCode(), "Int32 0"),
        Row(o => o.Cash.Equals(null), o => o.Cash.Equals(null), "Boolean True"),
        Row(o => o.Cash.Equals(new Money(3)), o => o.Cash.Equals(new Money(3)), "Boolean False"),
        Row(o => o.Cash.Equals("other"), o => o.Cash.Equals("other"), "Boolean False")
    ]);

    /// <summary>
    /// What is read of a null reference, among which is a nullable holding no value boxed as an object
    /// </summary>
    static readonly Dictionary<string, Action> references = new(
    [
        Row(o => o.Text!.Length, o => o.Text!.Length, "threw NullReferenceException"),
        Row(o => o.Text!.ToString(), o => o.Text!.ToString(), "threw NullReferenceException"),
        Row(o => o.Text!.Equals(null), o => o.Text!.Equals(null), "threw NullReferenceException"),
        Row(o => o.Text!.GetHashCode(), o => o.Text!.GetHashCode(), "threw NullReferenceException"),
        Row(o => o.Next!.Next!.Number.HasValue, o => o.Next!.Next!.Number.HasValue, "threw NullReferenceException"),
        Row(o => ((object)o.Number!).ToString(), o => ((object)o.Number!).ToString(), "threw NullReferenceException"),
        Row(o => ((object)o.Number!).Equals(null), o => ((object)o.Number!).Equals(null), "threw NullReferenceException")
    ]);

    public static IEnumerable<object[]> MembersNames =>
        members.Keys.Select(name => new object[] { name });

    public static IEnumerable<object[]> ReferencesNames =>
        references.Keys.Select(name => new object[] { name });

    static KeyValuePair<string, Action> Row<TResult>(Func<Order, TResult> compiled, Expression<Func<Order, TResult>> lambda, string dueEmpty, [CallerArgumentExpression(nameof(lambda))] string name = "") =>
        new(name, () => Agrees(compiled, lambda, dueEmpty));

    static string Shown((Exception? Fault, object? Result) evaluation) =>
        evaluation.Fault is { } fault ? $"threw {fault.GetType().Name}" : $"{evaluation.Result?.GetType().Name ?? "null"} {evaluation.Result}";

    static string Due<TResult>(Func<Order, TResult> compiled, Order order)
    {
        try
        {
            return Shown((null, compiled(order)));
        }
        catch (Exception ex)
        {
            return Shown((ex, null));
        }
    }

    /// <summary>
    /// Asserts that a lambda observed by every way gives what it gives in compiled code as its source starts empty or full and is filled and emptied, and lets go of the source
    /// </summary>
    static void Agrees<TResult>(Func<Order, TResult> compiled, Expression<Func<Order, TResult>> lambda, string dueEmpty)
    {
        Assert.AreEqual(dueEmpty, Due(compiled, new Order().Fill(false)));
        var ofTwo = Expression.Lambda<Func<Order, int, TResult>>(lambda.Body, lambda.Parameters[0], Expression.Parameter(typeof(int)));
        foreach (var (name, create) in ways)
            foreach (var startsFull in new[] { false, true })
            {
                var observer = new ExpressionObserver(create());

                void follow(string shape, Func<Order, (IDisposable Observation, Func<(Exception?, object?)> Evaluation)> observe)
                {
                    var order = new Order().Fill(startsFull);
                    var (observation, evaluation) = observe(order);
                    using (observation)
                    {
                        Assert.AreEqual(Due(compiled, order), Shown(evaluation()), $"{lambda} {shape}, {name}, at first");
                        foreach (var (isFull, number) in new[] { (!startsFull, 3), (startsFull, 4), (!startsFull, 5), (true, 6), (true, 7), (false, 0) })
                        {
                            order.Fill(isFull, number);
                            Assert.AreEqual(Due(compiled, order), Shown(evaluation()), $"{lambda} {shape}, {name}, starting {(startsFull ? "full" : "empty")}, once {(isFull ? $"filled with {number}" : "emptied")}");
                        }
                    }
                    Assert.AreEqual(0, order.Subscribers, $"{lambda} {shape}, {name}: handlers left");
                }

                follow("of one argument", order =>
                {
                    var observation = observer.Observe(lambda, order);
                    return (observation, () => (observation.Evaluation.Fault, observation.Evaluation.Result));
                });
                follow("of two arguments", order =>
                {
                    var observation = observer.Observe(ofTwo, order, 1);
                    return (observation, () => (observation.Evaluation.Fault, observation.Evaluation.Result));
                });
                follow("of no argument", order =>
                {
                    var observation = observer.Observe(Expression.Lambda<Func<TResult>>(new Replacement(lambda.Parameters[0], Expression.Constant(order)).Visit(lambda.Body)));
                    return (observation, () => (observation.Evaluation.Fault, observation.Evaluation.Result));
                });
            }
    }

    [TestMethod]
    [DynamicData(nameof(MembersNames))]
    public void AMemberOfANullable(string member) =>
        members[member]();

    [TestMethod]
    [DynamicData(nameof(ReferencesNames))]
    public void AMemberOfANullReferenceStillFaults(string member) =>
        references[member]();

    /// <summary>
    /// The methods a nullable has are named by the type which declared them or by the nullable's own, which an expression made by hand can call where a compiler's calls the first
    /// </summary>
    [TestMethod]
    public void WhatEveryObjectHasAsTheNullableDeclaresIt()
    {
        foreach (var declaring in new[] { typeof(int?), typeof(ValueType), typeof(object) })
        {
            var order = Expression.Parameter(typeof(Order));
            var number = Expression.Property(order, nameof(Order.Number));
            Agrees(o => o.Number.ToString(), Expression.Lambda<Func<Order, string?>>(Expression.Call(number, declaring.GetMethod(nameof(ToString), Type.EmptyTypes)!), order), "String ");
            Agrees(o => o.Number.GetHashCode(), Expression.Lambda<Func<Order, int>>(Expression.Call(number, declaring.GetMethod(nameof(GetHashCode), Type.EmptyTypes)!), order), "Int32 0");
            Agrees(o => o.Number.Equals(null), Expression.Lambda<Func<Order, bool>>(Expression.Call(number, declaring.GetMethod(nameof(Equals), [typeof(object)])!, Expression.Constant(null)), order), "Boolean True");
        }
    }

    /// <summary>
    /// The type of a nullable holding no value cannot be asked for, as in compiled code
    /// </summary>
    [TestMethod]
    public void AskingItsTypeStillFaults()
    {
        using var observation = new ExpressionObserver(new() { UseObservationAcceleration = false }).Observe(o => o.Number!.GetType(), new Order());
        Assert.IsInstanceOfType<NullReferenceException>(observation.Evaluation.Fault);
    }

    /// <summary>
    /// A nullable which is itself the argument, or which the lambda captured, and which holds no value
    /// </summary>
    [TestMethod]
    public void TheNullableIsTheArgumentOrCaptured()
    {
        foreach (var (name, create) in ways)
        {
            var observer = new ExpressionObserver(create());
            int? empty = null;
            using var argument = observer.Observe(n => n.HasValue, empty);
            Assert.AreEqual((null, false), argument.Evaluation, $"the argument, {name}");
            using var argumentOrDefault = observer.Observe(n => n.GetValueOrDefault(5) + n.GetHashCode() + n.ToString()!.Length, empty);
            Assert.AreEqual((null, 5), argumentOrDefault.Evaluation, $"the argument or a default, {name}");
            using var arguments = observer.Observe((n, m) => n.HasValue || m.HasValue, empty, empty);
            Assert.AreEqual((null, false), arguments.Evaluation, $"two arguments, {name}");
            using var captured = observer.Observe(() => empty.HasValue);
            Assert.AreEqual((null, false), captured.Evaluation, $"captured, {name}");
            using var capturedText = observer.Observe(() => empty.ToString());
            Assert.AreEqual((null, string.Empty), capturedText.Evaluation, $"captured text, {name}");
        }
    }

    /// <summary>
    /// A nullable read for what an invoked lambda is given: the exception C# throws is the one a handler in the expression catches
    /// </summary>
    [TestMethod]
    public void AHandlerCatchesWhatReadingTheValueThrows()
    {
        var order = Expression.Parameter(typeof(Order));
        var given = Expression.Parameter(typeof(int));
        var invoked = Expression.Invoke(Expression.Lambda<Func<int, int>>(Expression.Add(given, given), given), Expression.Property(Expression.Property(order, nameof(Order.Number)), nameof(Nullable<int>.Value)));
        Agrees(o => o.Number is { } number ? number + number : 2, Expression.Lambda<Func<Order, int>>(Expression.TryCatch(invoked, Expression.Catch(typeof(NullReferenceException), Expression.Constant(3)), Expression.Catch(typeof(InvalidOperationException), Expression.Constant(2))), order), "Int32 2");
    }

    /// <summary>
    /// The queries read what is due as nullables are filled and emptied, elements come and go, and the lambda is one direct subscription takes or one it refuses
    /// </summary>
    [TestMethod]
    public void QueriesFollowWhatTheirElementsHold()
    {
        foreach (var (name, create) in ways)
        {
            var orders = new ObservableRangeCollection<Order>([new Order().Fill(false), new Order().Fill(true, 3), new Order().Fill(false)]);
            var numbers = new ObservableRangeCollection<int?>([null, 3, null]);
            var keyed = new ObservableDictionary<string, int?>(new Dictionary<string, int?> { ["a"] = null, ["b"] = 3 });
            var observer = new CollectionObserver(new ExpressionObserver(create()));
            using (var source = observer.ObserveReadOnlyList(orders))
            using (var numbersSource = observer.ObserveReadOnlyList(numbers))
            using (var keyedSource = observer.ObserveReadOnlyDictionary(keyed))
            using (var flags = source.ObserveSelect(o => o.Number.HasValue))
            using (var texts = source.ObserveSelect(o => o.Number.ToString() + o.Cash.ToString() + o.Number.GetHashCode()))
            using (var amounts = source.ObserveSelect(o => o.Cash.GetValueOrDefault().Amount))
            using (var listed = source.ObserveSelect(o => o.Listed[0].HasValue ? 1 : 0))
            using (var unshipped = source.ObserveWhere(o => !o.Shipped.HasValue))
            using (var unpaid = source.ObserveWhere(o => !o.Cash.HasValue && !o.Listed[0].HasValue))
            using (var total = source.ObserveSum(o => o.Cash.GetValueOrDefault().Amount + o.Number.GetValueOrDefault(5)))
            using (var ordered = source.ObserveOrderBy(o => o.Number.GetValueOrDefault(5)))
            using (var elements = numbersSource.ObserveSelect(n => n.HasValue ? n.Value : n.GetValueOrDefault(-1)))
            using (var filled = numbersSource.ObserveWhere(n => n.HasValue))
            using (var keyedFilled = keyedSource.ObserveWhere((key, value) => value.HasValue))
            {
                void agree(string step)
                {
                    void same<T>(IEnumerable<T> due, IEnumerable<T> shown, string query) =>
                        Assert.AreEqual(string.Join("|", due), string.Join("|", shown), $"{query}, {name}, {step}");

                    same(orders.Select(o => o.Number.HasValue), flags, nameof(flags));
                    same(orders.Select(o => o.Number.ToString() + o.Cash.ToString() + o.Number.GetHashCode()), texts, nameof(texts));
                    same(orders.Select(o => o.Cash.GetValueOrDefault().Amount), amounts, nameof(amounts));
                    same(orders.Select(o => o.Listed[0].HasValue ? 1 : 0), listed, nameof(listed));
                    same(orders.Where(o => !o.Shipped.HasValue).Select(orders.IndexOf), unshipped.Select(orders.IndexOf), nameof(unshipped));
                    same(orders.Where(o => !o.Cash.HasValue && !o.Listed[0].HasValue).Select(orders.IndexOf), unpaid.Select(orders.IndexOf), nameof(unpaid));
                    Assert.AreEqual((null, orders.Sum(o => o.Cash.GetValueOrDefault().Amount + o.Number.GetValueOrDefault(5))), total.Evaluation, $"{nameof(total)}, {name}, {step}");
                    same(orders.Select(o => o.Number.GetValueOrDefault(5)).OrderBy(value => value), ordered.Select(o => o.Number.GetValueOrDefault(5)), nameof(ordered));
                    same(numbers.Select(n => n ?? -1), elements, nameof(elements));
                    same(numbers.Where(n => n.HasValue), filled, nameof(filled));
                    same(keyed.Where(kv => kv.Value.HasValue).Select(kv => kv.Key).OrderBy(value => value), keyedFilled.Select(kv => kv.Key).OrderBy(value => value), nameof(keyedFilled));
                    Assert.IsNull(flags.OperationFault ?? texts.OperationFault ?? amounts.OperationFault ?? listed.OperationFault ?? unshipped.OperationFault ?? unpaid.OperationFault ?? ordered.OperationFault ?? elements.OperationFault ?? filled.OperationFault ?? keyedFilled.OperationFault, $"a fault, {name}, {step}");
                }

                agree("at first");
                orders[0].Fill(true, 9);
                numbers[0] = 9;
                keyed["a"] = 9;
                agree("the first filled");
                orders[1].Fill(false);
                numbers[1] = null;
                keyed["b"] = null;
                agree("the second emptied");
                orders.Add(new Order().Fill(false));
                numbers.Add(null);
                keyed.Add("c", null);
                agree("an empty one added");
                orders[0].Fill(false);
                orders[3].Fill(true, 1);
                agree("one emptied and another filled");
                orders.RemoveAt(1);
                agree("one removed");
            }
            foreach (var order in orders)
                Assert.AreEqual(0, order.Subscribers, $"handlers left, {name}");
        }
    }
}
