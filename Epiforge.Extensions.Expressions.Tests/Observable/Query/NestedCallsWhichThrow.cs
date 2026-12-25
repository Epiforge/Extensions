namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Has every call an observation or a query makes into the consumer's code throw, one after another, as one is built, as each of the sources it reads changes, and as it is let go of: what a getter or a comparison throws never reaches the change, is shown as a fault until what it was thrown for is right, and leaves no handler anywhere, while an event accessor which throws is reported as one, the source it belongs to named, and keeps no other source from being let go of
/// </summary>
[TestClass]
[DoNotParallelize]
public class NestedCallsWhichThrow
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
        from mode in new[] { "directly", "accelerated", "on the graph" }
        where lambda == valueTyped || call is not ("equals" or "hash")
        where mode != "directly" || kind == "single" || call is not ("add" or "added")
        select new object[] { kind, call, lambda, mode };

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

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void ACallWhichThrowsCostsNoLaterChangeAndNoHandler(string kind, string call, string lambdaName, string mode)
    {
        var breaches = new List<string>();
        var threwAny = false;
        var isAccessor = call is "add" or "added" or "remove";
        foreach (var (firstName, first) in changes.Where(change => !isAccessor || change.Name == (call == "remove" ? "let go of" : "built")))
            for (var nth = 1; ; ++nth)
            {
                var world = new World();
                var lambda = Lambda(lambdaName, world.G, world.Crate);
                var yields = lambda.Compile(true);
                var reports = new List<string>();
                var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = mode == "directly", UseObservationAcceleration = mode != "on the graph" });
                void hear(object? sender, ObserverUnhandledExceptionEventArgs e)
                {
                    e.Handled = true;
                    reports.Add($"{e.Kind} of {e.Subject}: {e.Exception.Message}");
                }
                observer.UnhandledException += hear;
                var collections = new CollectionObserver(observer);
                collections.UnhandledException += hear;
                var elements = new ObservableRangeCollection<Node>([world.X]);
                using var root = collections.ObserveReadOnlyList(elements);
                IObservableExpression<Node, int>? single = null;
                IDisposable? made = null;
                void build() =>
                    made = kind switch
                    {
                        "single" => single = observer.Observe(lambda, world.X),
                        "Select" => root.ObserveSelect(lambda),
                        "Where" => root.ObserveWhere(Expression.Lambda<Func<Node, bool>>(Expression.Equal(Expression.Modulo(lambda.Body, Expression.Constant(2)), Expression.Constant(0)), lambda.Parameters)),
                        _ => root.ObserveOrderBy(Expression.Lambda<Func<Node, IComparable>>(Expression.Convert(lambda.Body, typeof(IComparable)), lambda.Parameters))
                    };
                string ordered(IEnumerable<Node> nodes) =>
                    $"{string.Join(",", nodes.Select(yields))} of {string.Join(",", nodes.Select(node => node.ToString()).OrderBy(label => label, StringComparer.Ordinal))}";
                string holds() =>
                    kind == "OrderBy" ? ordered(((IEnumerable)made!).Cast<Node>()) : single is null ? string.Join(",", ((IEnumerable)made!).Cast<object>()) : single.Evaluation is var (thrown, result) && thrown is null ? $"{result}" : thrown!.GetType().Name;
                string expected() =>
                    kind switch
                    {
                        "single" => $"{yields(world.X)}",
                        "Select" => string.Join(",", elements.Select(yields)),
                        "Where" => string.Join(",", elements.Where(element => yields(element) % 2 == 0)),
                        _ => ordered(elements.OrderBy(yields))
                    };
                Exception? fault() =>
                    made switch
                    {
                        IObservableCollectionQuery<int> projected => projected.OperationFault,
                        IObservableCollectionQuery<Node> nodes => nodes.OperationFault,
                        _ => single!.Evaluation.Fault
                    };
                var builds = firstName == "built";
                var letsGo = firstName == "let go of";
                if (!builds)
                    build();
                world.Arm(call, nth);
                Exception? threw = null;
                try
                {
                    if (builds)
                        build();
                    else if (letsGo)
                        made!.Dispose();
                    else
                        first(world);
                }
                catch (Exception ex)
                {
                    threw = ex;
                }
                var hasThrown = world.Disarm();
                if (!hasThrown)
                {
                    made?.Dispose();
                    break;
                }
                threwAny = true;
                var at = $"{call} {nth} as {firstName} on {world.Threw}";
                if (threw is not null && !(isAccessor && builds && world.Threw is Crate))
                    breaches.Add($"{at}: threw {threw}");
                if (made is not null && !letsGo)
                {
                    foreach (var (_, change) in changes.Skip(1))
                        change(world);
                    if (single is null)
                        elements.Add(new("late", 17) { Next = new("late next", 18) { Next = new("late third", 19) }, Pinned = new("late pinned", 20), Price = new(new(21)) });
                    if (!isAccessor && holds() != expected() && fault() is null)
                        breaches.Add($"{at}: held {holds()}, not {expected()}, showing no fault");
                    made.Dispose();
                }
                var refused = isAccessor && call != "add" ? $"{world.Threw}" : string.Empty;
                if (world.StillHeard() is { } heard && heard != refused && (threw is null || heard.Length > 0))
                    breaches.Add($"{at}: still heard {heard}, not {refused}");
                var expectedReport = isAccessor && threw is null ? $"{ObserverFaultKind.EventAccessor} of {world.Threw}: the consumer's {call} threw" : string.Empty;
                if (string.Join("; ", reports) != expectedReport)
                    breaches.Add($"{at}: reported {string.Join("; ", reports)}");
            }
        Assert.IsTrue(threwAny, "nothing threw, so the row tries nothing");
        Assert.AreEqual(0, breaches.Count, string.Join(Environment.NewLine, breaches));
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
        int left;

        /// <summary>
        /// What the call which threw was made on
        /// </summary>
        public object? Threw { get; private set; }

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

        public void Called(string call, object source)
        {
            if (armed != call || --left != 0)
                return;
            armed = null;
            Threw = source;
            throw new InvalidOperationException($"the consumer's {call} threw");
        }

        /// <summary>
        /// Has nothing more throw, yielding whether the call it was armed for threw
        /// </summary>
        public bool Disarm()
        {
            armed = null;
            return Threw is not null;
        }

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
                World?.Called("get", this);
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
                World?.Called("add", this);
                handlers += value;
                World?.Called("added", this);
            }
            remove
            {
                World?.Called("remove", this);
                handlers -= value;
            }
        }

        public IEnumerator<int> GetEnumerator() =>
            Enumerable.Range(0, count).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public override string ToString() =>
            "crate";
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
                World?.Called("get", this);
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
            World?.Called("add", this);
            handlers += handler;
            World?.Called("added", this);
        }

        internal void Remove(PropertyChangedEventHandler? handler)
        {
            World?.Called("remove", this);
            handlers -= handler;
        }

        public override string ToString() =>
            "tag";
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
            tag?.World?.Called("equals", tag);
            return ReferenceEquals(tag, other.tag);
        }

        public override int GetHashCode()
        {
            tag?.World?.Called("hash", tag);
            return RuntimeHelpers.GetHashCode(tag);
        }

        public override string ToString() =>
            "tag";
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
                World?.Called("add", this);
                handlers += value;
                World?.Called("added", this);
            }
            remove
            {
                World?.Called("remove", this);
                handlers -= value;
            }
        }

        T Got<T>(T got)
        {
            World?.Called("get", this);
            return got;
        }

        void Raise(string propertyName) =>
            handlers?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        public override string ToString() =>
            label;
    }
}
