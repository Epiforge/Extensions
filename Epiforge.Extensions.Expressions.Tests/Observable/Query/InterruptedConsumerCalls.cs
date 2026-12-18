namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Interrupts a thread in every call an observation makes into the consumer's code for a change, one after another, each getter and each accessor of an event, as one is built, changes or is let go of
/// </summary>
[TestClass]
public class InterruptedConsumerCalls
{
    static readonly (string Name, Action<World> Make)[] changes =
    [
        ("built", _ => { }),
        ("x.Value", world => world.X.Value = 300001),
        ("x.Flag", world => world.X.Flag = true),
        ("x.Next", world => world.X.Next = world.Second),
        ("first.Value", world => world.First.Value = 31),
        ("first.Flag", world => world.First.Flag = true),
        ("first.Next", world => world.First.Next = world.Second),
        ("second.Value", world => world.Second.Value = 207),
        ("third.Value", world => world.Third.Value = 8),
        ("g.Value", world => world.G.Value = 4000000),
        ("g.Flag", world => world.G.Flag = true),
        ("g.Next", world => world.G.Next = world.HeldSecond),
        ("held.Value", world => world.Held.Value = 7700),
        ("heldSecond.Value", world => world.HeldSecond.Value = 90090),
        ("pinned.Value", world => world.Pinned.Value = 5050),
        ("crate.Count", world => world.Crate.Count = 6),
        ("x.Price", world => world.X.Price = new(world.SecondTag)),
        ("tag.Amount", world => world.Tag.Amount = 14),
        ("secondTag.Amount", world => world.SecondTag.Amount = 26),
        ("let go of", _ => { })
    ];

    static readonly string[] lambdaNames =
    [
        "x.Value",
        "x.Next.Value",
        "x.Next.Next.Value",
        "x.Flag ? x.Next.Value : x.Value",
        "x.Flag && x.Next.Value > 20",
        "g.Value + x.Value",
        "g.Next.Value + x.Value",
        "x.Value + x.Value * 2 + x.Next.Value",
        "g.Next.Value * 3 + x.Next.Value",
        "(x.Next ?? g).Value",
        "x.Pinned.Value + x.Value",
        "x.Next.Flag || g.Flag",
        "g.Flag ? g.Next.Value : x.Pinned.Value",
        valueTyped,
        "x.Price.Amount + a constant crate.Count",
        "x.Price.Amount + x.Value",
        "crate.Count + x.Value",
        "x.Flag && crate.Count > 5"
    ];

    const string valueTyped = "x.Price.Amount";

    static IEnumerable<object[]> Rows =>
        from kind in new[] { "single", "Select", "Where", "OrderBy" }
        from call in new[] { "get", "add", "added", "remove", "equals", "hash" }
        from lambda in lambdaNames
        where lambda == valueTyped || call is not ("equals" or "hash")
        select new object[] { kind, call, lambda };

    static Expression<Func<Node, int>> Lambda(string name, Node g, Crate crate) =>
        name switch
        {
            "x.Value" => x => x.Value,
            "x.Next.Value" => x => x.Next!.Value,
            "x.Next.Next.Value" => x => x.Next!.Next!.Value,
            "x.Flag ? x.Next.Value : x.Value" => x => x.Flag ? x.Next!.Value : x.Value,
            "x.Flag && x.Next.Value > 20" => x => x.Flag && x.Next!.Value > 20 ? 1 : 0,
            "g.Value + x.Value" => x => g.Value + x.Value,
            "g.Next.Value + x.Value" => x => g.Next!.Value + x.Value,
            "x.Value + x.Value * 2 + x.Next.Value" => x => x.Value + x.Value * 2 + x.Next!.Value,
            "g.Next.Value * 3 + x.Next.Value" => x => g.Next!.Value * 3 + x.Next!.Value,
            "(x.Next ?? g).Value" => x => (x.Next ?? g).Value,
            "x.Pinned.Value + x.Value" => x => x.Pinned!.Value + x.Value,
            "x.Next.Flag || g.Flag" => x => x.Next!.Flag || g.Flag ? 1 : x.Value,
            "g.Flag ? g.Next.Value : x.Pinned.Value" => x => g.Flag ? g.Next!.Value : x.Pinned!.Value,
            valueTyped => x => x.Price.Amount,
            "x.Price.Amount + a constant crate.Count" => OverConstant(x => x.Price.Amount, crate),
            "x.Price.Amount + x.Value" => x => x.Price.Amount + x.Value,
            "crate.Count + x.Value" => x => crate.Count + x.Value,
            "x.Flag && crate.Count > 5" => x => x.Flag && crate.Count > 5 ? 1 : x.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };

    static Expression<Func<Node, int>> OverConstant(Expression<Func<Node, int>> lambda, Crate crate) =>
        lambda.Update(Expression.Add(lambda.Body, Expression.Property(Expression.Constant(crate), nameof(Crate.Count))), lambda.Parameters);

    static int Met(Action call, int waits)
    {
        var met = 0;
        call();
        for (var i = 0; i < waits; ++i)
            try
            {
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException)
            {
                ++met;
            }
        return met;
    }

    /// <summary>
    /// The call the interrupt ended is met by its thread once; once the observation is next used it holds what its lambda yields, whatever changes then, and once it is let go of and its observer next used, nothing holds a handler of its
    /// </summary>
    /// <remarks>
    /// Elements whose keys tie stand in the order their keys came to, interrupted or not, so that an ordering is compared by its keys in order and by which elements it holds
    /// </remarks>
    [TestMethodOnItsOwnThread]
    [DynamicData(nameof(Rows))]
    public void AnInterruptedCallCostsNoChangeNoHandlerAndNoInterrupt(string kind, string call, string lambdaName)
    {
        var breaches = new List<string>();
        foreach (var (firstName, first) in changes)
            for (var nth = 1; ; ++nth)
            {
                var interrupted = false;
                foreach (var (secondName, second) in changes.Skip(1))
                {
                    var world = new World();
                    var lambda = Lambda(lambdaName, world.G, world.Crate);
                    var yields = lambda.Compile(true);
                    var reports = 0;
                    var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true });
                    observer.UnhandledException += (_, e) =>
                    {
                        e.Handled = true;
                        ++reports;
                    };
                    var elements = new ObservableRangeCollection<Node>([world.X]);
                    using var root = new CollectionObserver(observer).ObserveReadOnlyList(elements);
                    IObservableExpression<Node, int>? single = null;
                    IDisposable? made = null;
                    void Build() =>
                        made = kind switch
                        {
                            "single" => single = observer.Observe(lambda, world.X),
                            "Select" => root.ObserveSelect(lambda),
                            "Where" => root.ObserveWhere(Expression.Lambda<Func<Node, bool>>(Expression.Equal(Expression.Modulo(lambda.Body, Expression.Constant(2)), Expression.Constant(0)), lambda.Parameters)),
                            _ => root.ObserveOrderBy(Expression.Lambda<Func<Node, IComparable>>(Expression.Convert(lambda.Body, typeof(IComparable)), lambda.Parameters))
                        };
                    string Holds() =>
                        kind == "OrderBy" ? Ordered(((IEnumerable)made!).Cast<Node>()) : single is null ? string.Join(",", ((IEnumerable)made!).Cast<object>()) : single.Evaluation is var (fault, result) && fault is null ? $"{result}" : fault!.GetType().Name;
                    string Ordered(IEnumerable<Node> ordered) =>
                        $"{string.Join(",", ordered.Select(yields))} of {string.Join(",", ordered.Select(element => element.ToString()).OrderBy(label => label, StringComparer.Ordinal))}";
                    string Yields() =>
                        kind switch
                        {
                            "single" => $"{yields(world.X)}",
                            "Select" => string.Join(",", elements.Select(yields)),
                            "Where" => string.Join(",", elements.Where(element => yields(element) % 2 == 0)),
                            _ => Ordered(elements.OrderBy(yields))
                        };
                    var builds = firstName == "built";
                    var letsGo = firstName == "let go of";
                    if (!builds)
                        Build();
                    world.Arm(call, nth);
                    int met;
                    try
                    {
                        met = Met(builds ? Build : letsGo ? made!.Dispose : () => first(world), ReferenceEquals(second, changes[1].Make) ? 2 : 1);
                    }
                    catch (Exception ex)
                    {
                        breaches.Add($"{call} {nth} as {firstName}: threw {ex.GetType().Name}");
                        interrupted = true;
                        break;
                    }
                    if (!world.Disarm())
                    {
                        made!.Dispose();
                        break;
                    }
                    interrupted = true;
                    var at = $"{call} {nth} as {firstName}";
                    if (met != 1)
                        breaches.Add($"{at}: met {met} times");
                    if (reports != 0)
                        breaches.Add($"{at}: reported");
                    if (world.CalledAgain != 0)
                        breaches.Add($"{at}: called again by the thread interrupted in it");
                    if (secondName == "let go of")
                        made!.Dispose();
                    else if (!letsGo)
                    {
                        second(world);
                        if (single is null)
                            elements.Add(new("late", 17) { Next = new("late next", 18) { Next = new("late third", 19) }, Pinned = new("late pinned", 20), Price = new(new(21)) });
                        if (Holds() != Yields())
                            breaches.Add($"{at}, then {secondName}: held {Holds()}, not {Yields()}");
                        made!.Dispose();
                    }
                    using (observer.Observe<Node, int>(node => node.Value, new Node("unrelated", 0)))
                    {
                    }
                    if (world.MadeAgainUnderALock != 0)
                        breaches.Add($"{at}, then {secondName}: made again under a lock of the library");
                    if (world.StillHeard() is { Length: > 0 } heard)
                        breaches.Add($"{at}, then {secondName}: still heard {heard}");
                    if (letsGo)
                        break;
                }
                if (!interrupted)
                    break;
            }
        Assert.AreEqual(0, breaches.Count, string.Join(Environment.NewLine, breaches.Take(12)));
    }

    /// <summary>
    /// A handler whose adding or removal an interrupt ended, and an interrupt ends again as it is done later, is added or removed all the same by the use after that
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("x.Next.Value")]
    [DataRow("x.Price.Amount")]
    [DataRow("x.Price.Amount + a constant crate.Count")]
    public void AHandlerInterruptedAgainAsItIsTriedAgainIsStillOwed(string lambdaName)
    {
        foreach (var call in new[] { "add", "added", "remove" })
            for (var nth = 1; ; ++nth)
            {
                var world = new World();
                var lambda = Lambda(lambdaName, world.G, world.Crate);
                var yields = lambda.Compile(true);
                var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true });
                IObservableExpression<Node, int>? observation = null;
                void Build() =>
                    observation = observer.Observe(lambda, world.X);
                void Use() =>
                    observer.Observe<Node, int>(node => node.Value, new Node("unrelated", 0)).Dispose();
                if (call == "remove")
                    Build();
                world.Arm(call, nth);
                var met = Met(call == "remove" ? () => observation!.Dispose() : Build, 2);
                if (!world.Disarm())
                {
                    observation!.Dispose();
                    Assert.IsTrue(nth > 1, $"no {call} was interrupted");
                    break;
                }
                Assert.AreEqual(1, met, $"{call} {nth}");
                world.Arm(call, 1);
                Assert.AreEqual(1, Met(Use, 2), $"{call} {nth}, tried again");
                Assert.IsTrue(world.Disarm(), $"{call} {nth} was not tried again");
                Use();
                if (call != "remove")
                {
                    foreach (var (name, change) in changes.Skip(1))
                    {
                        change(world);
                        Assert.AreEqual((null, yields(world.X)), observation!.Evaluation, $"{call} {nth}, then {name}");
                    }
                    observation!.Dispose();
                }
                Assert.AreEqual("", world.StillHeard(), $"{call} {nth}");
            }
    }

    /// <summary>
    /// An observation let go of while its handler is owed leaves no handler once it has been let go of, with no later use of its observer, and does not have the handler added again
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("single", "x.Value")]
    [DataRow("single", "x.Price.Amount")]
    [DataRow("Select", "x.Value")]
    [DataRow("Where", "x.Value")]
    [DataRow("OrderBy", "x.Value")]
    public void AnObservationLetGoOfWhileItsHandlerIsOwedLeavesNoHandlerAtOnce(string kind, string lambdaName)
    {
        foreach (var call in new[] { "add", "added" })
        {
            var world = new World();
            var lambda = Lambda(lambdaName, world.G, world.Crate);
            var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true });
            using var root = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<Node>([world.X]));
            IDisposable? made = null;
            world.Arm(call, 1);
            Assert.AreEqual(1, Met(() => made = kind switch
            {
                "single" => observer.Observe(lambda, world.X),
                "Select" => root.ObserveSelect(node => node.Value),
                "Where" => root.ObserveWhere(node => node.Value > 0),
                _ => (IDisposable)root.ObserveOrderBy(node => node.Value)
            }, 2));
            Assert.IsTrue(world.Disarm());
            var addedAgain = false;
            world.Within("add", () => addedAgain = true);
            made!.Dispose();
            Assert.AreEqual("", world.StillHeard(), call);
            Assert.IsFalse(addedAgain, $"{call}: the handler was added again for an observation let go of");
        }
    }

    /// <summary>
    /// What was to hear a source whose handler an interrupt kept from being added, let go of within the accessor as the handler is added again, leaves no handler, and where an element is put back there as well, it is heard once
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("single", "x.Value")]
    [DataRow("single", "x.Price.Amount")]
    [DataRow("Select", "x.Value")]
    [DataRow("Where", "x.Value")]
    [DataRow("OrderBy", "x.Value")]
    public void WhatIsLetGoOfAsItsHandlerIsAddedAgainLeavesNoHandler(string kind, string lambdaName)
    {
        foreach (var within in new[] { "add", "added" })
            foreach (var putsBack in kind == "single" ? new[] { false } : [false, true])
            {
                var world = new World();
                var lambda = Lambda(lambdaName, world.G, world.Crate);
                var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true });
                var elements = new ObservableRangeCollection<Node>([world.X]);
                using var root = new CollectionObserver(observer).ObserveReadOnlyList(elements);
                IDisposable? made = null;
                world.Arm("add", 1);
                Assert.AreEqual(1, Met(() => made = kind switch
                {
                    "single" => observer.Observe(lambda, world.X),
                    "Select" => root.ObserveSelect(node => node.Value),
                    "Where" => root.ObserveWhere(node => node.Value > 0),
                    _ => (IDisposable)root.ObserveOrderBy(node => node.Value)
                }, 2));
                Assert.IsTrue(world.Disarm());
                world.Within(within, () =>
                {
                    if (kind == "single")
                        made!.Dispose();
                    else
                        elements.Remove(world.X);
                    if (putsBack)
                        elements.Add(world.X);
                });
                observer.Observe<Node, int>(node => node.Value, new Node("unrelated", 0)).Dispose();
                observer.Observe<Node, int>(node => node.Value, new Node("unrelated", 0)).Dispose();
                Assert.IsTrue(world.HasDoneWithin, "the handler was not added again");
                Assert.AreEqual(putsBack ? 1 : 0, world.X.Handlers + world.Tag.Handlers, $"let go of within {within}, put back: {putsBack}");
                if (putsBack)
                {
                    world.X.Value = 77;
                    CollectionAssert.AreEqual(new[] { 77 }, ((IEnumerable)made!).Cast<object>().Select(held => held is Node node ? node.Value : (int)held).ToList());
                }
                made!.Dispose();
                Assert.AreEqual("", world.StillHeard());
            }
    }

    /// <summary>
    /// An element whose arrival was interrupted in adding a handler, taken out and put back by a handler of the query before the thread leaves the call, is heard once where it is kept and not at all where it is not
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("Select", "add", false)]
    [DataRow("Select", "add", true)]
    [DataRow("Select", "added", false)]
    [DataRow("Select", "added", true)]
    [DataRow("Where", "add", false)]
    [DataRow("Where", "add", true)]
    [DataRow("Where", "added", false)]
    [DataRow("Where", "added", true)]
    [DataRow("OrderBy", "add", false)]
    [DataRow("OrderBy", "add", true)]
    [DataRow("OrderBy", "added", false)]
    [DataRow("OrderBy", "added", true)]
    public void AnElementTakenOutWhileItsHandlerIsOwedIsHeardOnlyWhereItIsPutBack(string kind, string call, bool putsBack)
    {
        var world = new World();
        var elements = new ObservableRangeCollection<Node>([world.First]);
        using var root = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(elements);
        var query = kind switch
        {
            "Select" => (IDisposable)root.ObserveSelect(node => node.Value),
            "Where" => root.ObserveWhere(node => node.Value > 0),
            _ => root.ObserveOrderBy(node => node.Value)
        };
        var announced = false;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
        {
            if (announced)
                return;
            announced = true;
            elements.Remove(world.X);
            if (putsBack)
                elements.Add(world.X);
        };
        world.Arm(call, 1);
        Assert.AreEqual(1, Met(() => elements.Add(world.X), 2));
        if (!putsBack)
            Assert.AreEqual(0, world.CalledAgain, "the thread interrupted in the accessor called it again");
        Assert.IsTrue(world.Disarm() && announced);
        elements.Add(world.Second);
        Assert.AreEqual(putsBack ? 1 : 0, world.X.Handlers);
        world.X.Value = 77;
        CollectionAssert.AreEquivalent(elements.Select(node => node.Value).ToList(), ((IEnumerable)query).Cast<object>().Select(held => held is Node node ? node.Value : (int)held).ToList());
        query.Dispose();
        Assert.AreEqual("", world.StillHeard());
    }

    /// <summary>
    /// An element whose leaving was interrupted in removing a handler, put back by a handler of the query before the thread leaves the call, is heard once
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("Select")]
    [DataRow("Where")]
    [DataRow("OrderBy")]
    public void AnElementPutBackWhileItsHandlersRemovalIsOwedIsHeardOnce(string kind)
    {
        var world = new World();
        var elements = new ObservableRangeCollection<Node>([world.First, world.X]);
        using var root = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(elements);
        var query = kind switch
        {
            "Select" => (IDisposable)root.ObserveSelect(node => node.Value),
            "Where" => root.ObserveWhere(node => node.Value > 0),
            _ => root.ObserveOrderBy(node => node.Value)
        };
        var announced = false;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) =>
        {
            if (announced)
                return;
            announced = true;
            elements.Add(world.X);
        };
        world.Arm("remove", 1);
        Assert.AreEqual(1, Met(() => elements.Remove(world.X), 2));
        Assert.IsTrue(world.Disarm() && announced);
        elements.Add(world.Second);
        Assert.AreEqual(1, world.X.Handlers);
        query.Dispose();
        Assert.AreEqual("", world.StillHeard());
    }

    /// <summary>
    /// An evaluation which faults reads what it did not reach, to go on listening to it, and an interrupt in that read is met as one in any other is, whichever read of the evaluation it ends
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("single")]
    [DataRow("Select")]
    public void AnInterruptPastAFaultIsMet(string kind)
    {
        for (var nth = 1; ; ++nth)
        {
            var world = new World();
            world.X.Pinned = null;
            var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true });
            using var root = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<Node>([world.X]));
            IDisposable? made = null;
            world.Arm("get", nth);
            var met = Met(() => made = kind == "single" ? observer.Observe<Node, int>(x => x.Pinned!.Value + x.Next!.Value, world.X) : root.ObserveSelect(x => x.Pinned!.Value + x.Next!.Value), 2);
            var interrupted = world.Disarm();
            made!.Dispose();
            if (!interrupted)
            {
                Assert.IsTrue(nth > 1, "no read was interrupted");
                return;
            }
            Assert.AreEqual(1, met, $"interrupted in read {nth}");
        }
    }

    public sealed class World
    {
        public World()
        {
            all = [X, G, First, Second, Third, Held, HeldSecond, Pinned];
            First.Next = Third;
            Second.Next = new("fourth", 40);
            Held.Next = Third;
            X.Next = First;
            X.Pinned = Pinned;
            X.Price = new(Tag);
            Crate.World = this;
            Tag.World = this;
            SecondTag.World = this;
            G.Next = Held;
            foreach (var node in all)
                node.World = this;
        }

        readonly Node[] all;
        string? armed;
        object? interrupted;
        int left;
        bool wasInterrupted;
        string? during;
        Action? duringCall;

        /// <summary>
        /// How many more times the getter the interrupt ended was read before <see cref="Disarm"/>
        /// </summary>
        public int CalledAgain { get; private set; }

        public Crate Crate { get; } = new(5);
        public Node First { get; } = new("first", 10);
        public Node G { get; } = new("g", 2000000);
        public Node Held { get; } = new("held", 7000);
        public Node HeldSecond { get; } = new("held second", 90000);
        public Node Pinned { get; } = new("pinned", 5000);
        public Node Second { get; } = new("second", 200);
        public Node Third { get; } = new("third", 3);
        public Tag SecondTag { get; } = new(25);
        public Tag Tag { get; } = new(13);
        public Node X { get; } = new("x", 100000);

        public void Arm(string call, int nth)
        {
            left = nth;
            armed = call;
        }

        public void Called(string call, object? source = null, string? member = null)
        {
            if (interrupted is not null && interrupted.Equals((source, member)))
                ++CalledAgain;
            if (wasInterrupted && armed is null && during == call && duringCall is { } action)
            {
                duringCall = null;
                action();
            }
            if (wasInterrupted && LibraryLocks.AreHeld && Environment.StackTrace is var trace && trace.Contains("OwedWork.", StringComparison.Ordinal) && (call == "get" || !trace.Contains(".Evaluate", StringComparison.Ordinal)))
                ++MadeAgainUnderALock;
            if (armed != call || --left != 0)
                return;
            armed = null;
            wasInterrupted = true;
            if (source is not null)
                interrupted = (source, member);
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(1000);
        }

        /// <summary>
        /// Does something, once, within the next call of a kind after the one interrupted
        /// </summary>
        public void Within(string call, Action action)
        {
            during = call;
            duringCall = action;
        }

        public bool HasDoneWithin =>
            during is not null && duringCall is null;

        /// <summary>
        /// Interrupts nothing more, yielding whether it interrupted the call it was armed for
        /// </summary>
        public bool Disarm()
        {
            armed = null;
            interrupted = null;
            return left <= 0;
        }

        /// <summary>
        /// Gets how many reads and how many calls of accessors outside any evaluation were made again under a lock of the library; an evaluation listens to what it reads, and identifies it, under the registry's lock whether it is made again or not
        /// </summary>
        public int MadeAgainUnderALock { get; private set; }

        public string StillHeard() =>
            string.Join(",", all.Where(node => node.Handlers > 0).Select(node => node.ToString()).Concat(Enumerable.Repeat("crate", Crate.Handlers)).Concat(Enumerable.Repeat("tag", Tag.Handlers + SecondTag.Handlers)));
    }

    public sealed class Crate(int count) :
        IEnumerable<int>,
        INotifyCollectionChanged
    {
        int count = count;
        NotifyCollectionChangedEventHandler? handlers;

        public int Count
        {
            get
            {
                World?.Called("get");
                return count;
            }
            set
            {
                count = value;
                handlers?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            }
        }

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        internal World? World { get; set; }

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                World?.Called("add", this, "add");
                handlers += value;
                World?.Called("added");
            }
            remove
            {
                World?.Called("remove", this, "remove");
                handlers -= value;
            }
        }

        public IEnumerator<int> GetEnumerator() =>
            Enumerable.Range(0, count).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// What every copy of a price shares: its amount, and the handlers of its changes
    /// </summary>
    public sealed class Tag(int amount)
    {
        int amount = amount;
        PropertyChangedEventHandler? handlers;

        public int Amount
        {
            get
            {
                World?.Called("get");
                return amount;
            }
            set
            {
                amount = value;
                handlers?.Invoke(new Price(this), new PropertyChangedEventArgs(nameof(Price.Amount)));
            }
        }

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        internal World? World { get; set; }

        internal void Add(PropertyChangedEventHandler? handler)
        {
            World?.Called("add", this, "add");
            handlers += handler;
            World?.Called("added");
        }

        internal void Remove(PropertyChangedEventHandler? handler)
        {
            World?.Called("remove", this, "remove");
            handlers -= handler;
        }
    }

    /// <summary>
    /// A source of a value type, each read of which is another object equal to the last
    /// </summary>
    public readonly struct Price(Tag tag) :
        IEquatable<Price>,
        INotifyPropertyChanged
    {
        readonly Tag? tag = tag;

        public int Amount =>
            tag!.Amount;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => tag!.Add(value);
            remove => tag!.Remove(value);
        }

        public override bool Equals(object? obj) =>
            obj is Price other && Equals(other);

        public bool Equals(Price other)
        {
            tag?.World?.Called("equals");
            return ReferenceEquals(tag, other.tag);
        }

        public override int GetHashCode()
        {
            tag?.World?.Called("hash");
            return RuntimeHelpers.GetHashCode(tag);
        }
    }

    public sealed class Node(string label, int value) :
        INotifyPropertyChanged
    {
        bool flag;
        PropertyChangedEventHandler? handlers;
        Node? next;
        Node? pinned;
        Price price;
        int value = value;

        public bool Flag
        {
            get => Got(flag);
            set
            {
                flag = value;
                Raise(nameof(Flag));
            }
        }

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public Node? Next
        {
            get => Got(next);
            set
            {
                next = value;
                Raise(nameof(Next));
            }
        }

        public Node? Pinned
        {
            get => Got(pinned);
            set => pinned = value;
        }

        public Price Price
        {
            get => Got(price);
            set
            {
                price = value;
                Raise(nameof(Price));
            }
        }

        public int Value
        {
            get => Got(value);
            set
            {
                this.value = value;
                Raise(nameof(Value));
            }
        }

        internal World? World { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                World?.Called("add", this, "add");
                handlers += value;
                World?.Called("added");
            }
            remove
            {
                World?.Called("remove", this, "remove");
                handlers -= value;
            }
        }

        T Got<T>(T got, [CallerMemberName] string? member = null)
        {
            World?.Called("get", this, member);
            return got;
        }

        void Raise(string propertyName) =>
            handlers?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        public override string ToString() =>
            label;
    }
}
