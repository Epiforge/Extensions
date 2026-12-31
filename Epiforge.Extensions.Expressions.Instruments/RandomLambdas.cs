namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Lambdas put together at random, observed for a few elements, or for so many that an engine may spare some of them, both with acceleration and by the graph, and compared with what the compiler makes of them, also after every change
/// </summary>
/// <remarks>
/// They reuse parameters inside one another, evaluate arguments which only name the element, catch what they throw and compare it in a lambda of their own, make things of things they make, and initialize what is nested in others. They use one node in several places, and hand queries on through every kind of node which can take one.
/// </remarks>
static class RandomLambdas
{
    internal static int Run(int firstSeed, int seeds)
    {
        var lambdas = 0;
        var looks = 0L;
        var bad = 0;
        var kinds = new SortedDictionary<string, int>();
        var leftOut = 0;
        foreach (var (seed, isAccelerated) in Enumerable.Range(firstSeed, seeds).SelectMany(seed => new[] { (seed, true), (seed, false) }))
        {
            var random = new Random(seed);
            var options = new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated };
            var (observer, expressions) = (new CollectionObserver(options), new ExpressionObserver(options));
            var captain = New(random);
            var crew = new ObservableRangeCollection<Runner>(Enumerable.Range(0, 4).Select(_ => New(random)));
            var elements = new ObservableRangeCollection<Runner>(Enumerable.Range(0, seed % 4 == 0 ? 20 : 3).Select(_ => New(random)));
            var (all, them) = (observer.ObserveReadOnlyList(crew), observer.ObserveReadOnlyList(elements));
            var compared = new List<(Func<string> Seen, Func<string> Wanted, Expression Lambda, string Kinds)>();
            for (var i = 0; i < 24; ++i)
            {
                var maker = new Maker(random, captain, all);
                var size = random.Next(2, 14);
                ++lambdas;
                switch (random.Next(3))
                {
                    case 0:
                    {
                        var lambda = Expression.Lambda<Func<Runner, int>>(maker.Number(size), maker.Element);
                        var compiled = Compiled(lambda);
                        var one = elements[0];
                        var isAny = random.Next(2) == 0;
                        var observed = isAny ? expressions.Observe<int>((LambdaExpression)lambda, one) : expressions.Observe(lambda, one);
                        compared.Add((() => Said(observed.Evaluation), () => Said(() => compiled(one)), lambda, maker.Kinds));
                        break;
                    }
                    case 1:
                    {
                        var lambda = Expression.Lambda<Func<Runner, Kept>>(maker.Thing(size), maker.Element);
                        var compiled = Compiled(lambda);
                        var query = them.ObserveSelect(lambda);
                        compared.Add((() => query.OperationFault is { } fault ? "threw" : string.Join(", ", query.Select(kept => kept.Worth)), () => Several(elements, one => compiled(one).Worth), lambda, maker.Kinds));
                        break;
                    }
                    default:
                    {
                        var given = Expression.Parameter(typeof(object[]), "given");
                        var body = Expression.Invoke(Expression.Lambda(maker.Number(size), maker.Element), Expression.Convert(Expression.ArrayIndex(given, Expression.Constant(0)), typeof(Runner)));
                        var lambda = Expression.Lambda<Func<object[], int>>(body, given);
                        var compiled = Compiled(lambda);
                        maker.Note("object[]");
                        foreach (var isAny in random.Next(2) == 0 ? new[] { true, false } : [false, true])
                        {
                            var values = new object[] { elements[isAny ? 0 : 1] };
                            var observed = isAny ? expressions.Observe<int>((LambdaExpression)lambda, (object)values) : expressions.Observe(lambda, values);
                            compared.Add((() => Said(observed.Evaluation), () => Said(() => compiled(values)), lambda, maker.Kinds));
                        }
                        break;
                    }
                }
            }
            if (!isAccelerated)
                leftOut += compared.RemoveAll(one => Refusals.AreIn(one.Lambda));
            for (var change = 0; change < 12; ++change)
            {
                foreach (var (seen, wanted, lambda, of) in compared)
                {
                    ++looks;
                    if (seen() is var got && wanted() is var want && got == want)
                        continue;
                    ++bad;
                    kinds[of] = kinds.TryGetValue(of, out var before) ? before + 1 : 1;
                    if (bad <= 6)
                        Console.WriteLine($"seed {seed}{(isAccelerated ? "" : " by the graph")}, change {change}: {got} in place of {want}, {of}: {lambda}");
                }
                compared.RemoveAll(one => one.Seen() != one.Wanted());
                Change(random, random.Next(3) == 0 ? captain : random.Next(3) == 0 ? crew[random.Next(4)] : elements[random.Next(elements.Count)]);
            }
        }
        foreach (var (of, times) in kinds.OrderByDescending(one => one.Value).Take(12))
            Console.WriteLine($"  {times} times {of}");
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {lambdas:N0} lambdas, half of them by the graph, which {leftOut:N0} were left out of since it refuses them, {looks:N0} looks");
        return bad == 0 ? 0 : 1;
    }

    static void Change(Random random, Runner runner)
    {
        if (random.Next(3) == 0)
            runner.Friend = New(random);
        else if (random.Next(2) == 0 && runner.Friend is { } friend)
            friend.Minutes = random.Next(6);
        else
            runner.Minutes = random.Next(6);
    }

    static TDelegate Compiled<TDelegate>(Expression<TDelegate> lambda) =>
        ((Expression<TDelegate>)new Apart().Visit(lambda)).Compile();

    static Runner New(Random random) =>
        new("one", random.Next(6)) { Friend = new("friend", random.Next(6)) { Friend = new("theirs", random.Next(6)) } };

    static string Said((Exception? Fault, int Result) evaluation) =>
        evaluation.Fault is null ? $"{evaluation.Result}" : evaluation.Fault.GetType().Name;

    static string Said(Func<int> evaluate)
    {
        try
        {
            return $"{evaluate()}";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    static string Several(IEnumerable<Runner> elements, Func<Runner, int> evaluate)
    {
        try
        {
            return string.Join(", ", elements.Select(evaluate));
        }
        catch
        {
            return "threw";
        }
    }

    /// <summary>
    /// Finds a catch which the graph refuses, since it names what it caught or has a filter
    /// </summary>
    sealed class Refusals :
        ExpressionVisitor
    {
        bool isFound;

        internal static bool AreIn(Expression expression)
        {
            var refusals = new Refusals();
            refusals.Visit(expression);
            return refusals.isFound;
        }

        protected override CatchBlock VisitCatchBlock(CatchBlock node)
        {
            isFound |= node.Variable is not null || node.Filter is not null;
            return base.VisitCatchBlock(node);
        }
    }

    /// <summary>
    /// Puts one lambda together, out of what is in scope where it is
    /// </summary>
    sealed class Maker
    {
        internal Maker(Random random, Runner captain, IObservableCollectionQuery<Runner> all)
        {
            this.all = all;
            this.captain = captain;
            this.random = random;
            scope = [Element];
            names = [Element, Expression.Parameter(typeof(Runner), "a"), Expression.Parameter(typeof(Runner), "b")];
        }

        readonly IObservableCollectionQuery<Runner> all;
        readonly Runner captain;
        readonly List<Expression> earlier = [];
        readonly SortedSet<string> kinds = [];
        readonly ParameterExpression[] names;
        readonly ParameterExpression[] numbers = [Expression.Parameter(typeof(int), "m"), Expression.Parameter(typeof(int), "n")];
        readonly Random random;
        List<ParameterExpression> scope;

        internal ParameterExpression Element { get; } = Expression.Parameter(typeof(Runner), "r");

        internal string Kinds =>
            string.Join(" + ", kinds);

        Expression Counting(Func<ParameterExpression, Expression> least)
        {
            var one = names[random.Next(names.Length)];
            Note(scope.Contains(one) ? "a lambda inside, its parameter used again" : "a lambda inside");
            var condition = Expression.Lambda<Func<Runner, bool>>(Expression.GreaterThanOrEqual(Expression.Property(one, nameof(Runner.Minutes)), least(one)), one);
            var made = Expression.Call(Expression.Constant(all), typeof(IObservableCollectionQuery<Runner>).GetMethods().Single(method => method.Name == nameof(IObservableCollectionQuery<Runner>.ObserveCount) && method.GetParameters().Length == 1), Expression.Quote(condition));
            var evaluation = Expression.Property(made, made.Type.GetInterfaces().Prepend(made.Type).Select(type => type.GetProperty("Evaluation")).First(property => property is not null)!);
            return Expression.Field(evaluation, "Item2");
        }

        /// <summary>
        /// What was put together before, the very same node, if all it names is in scope here
        /// </summary>
        Expression? Again(Type type)
        {
            var those = random.Next(5) == 0 ? earlier.Where(one => one.Type == type && Names.Of(one).IsSubsetOf(scope)).ToArray() : [];
            if (those.Length == 0)
                return null;
            Note("a node used again");
            return those[random.Next(those.Length)];
        }

        Expression Noticed(Expression made)
        {
            earlier.Add(made);
            return made;
        }

        /// <summary>
        /// The minutes of all as a query, which something the lambda can't be looked into for reads as a whole
        /// </summary>
        Expression HandedOn(int size)
        {
            var isOfElement = random.Next(2) == 0;
            Expression minutes()
            {
                var one = names[random.Next(names.Length)];
                var select = typeof(IObservableCollectionQuery<Runner>).GetMethod(nameof(IObservableCollectionQuery<Runner>.ObserveSelect))!.MakeGenericMethod(typeof(int));
                return Expression.Call(Expression.Constant(all), select, Expression.Quote(Expression.Lambda<Func<Runner, int>>(Expression.Add(Expression.Property(one, nameof(Runner.Minutes)), isOfElement ? Plain(one) : Expression.Constant(random.Next(3))), one)));
            }
            var (query, other) = (minutes(), random.Next(2) == 0 ? minutes() : null);
            other ??= query;
            var (those, others) = (Expression.Convert(query, typeof(IEnumerable<int>)), Expression.Convert(other, typeof(IEnumerable<int>)));
            Expression read(Expression given) =>
                Expression.Call(new Func<IEnumerable<int>, int>(Reads.One).Method, given);
            Expression all1(Expression given) =>
                Expression.Call(new Func<IEnumerable<object>, int>(Reads.All).Method, given);
            var kind = random.Next(isOfElement ? 13 : 14);
            Note($"a query handed on by way {kind}");
            return kind switch
            {
                0 => read(query),
                1 => Expression.Invoke(Expression.Constant(new Func<IEnumerable<int>, int>(Reads.One)), query),
                2 => all1(Expression.NewArrayInit(typeof(IEnumerable<int>), query, other)),
                3 => all1(Expression.NewArrayInit(typeof(object), Expression.Convert(query, typeof(object)))),
                4 => all1(Expression.ListInit(Expression.New(typeof(List<object>)), query, other)),
                5 => Expression.Property(Expression.New(typeof(Reads).GetConstructor([typeof(IEnumerable<int>)])!, query), nameof(Reads.Worth)),
                6 => Expression.Add(those, others, new Func<IEnumerable<int>, IEnumerable<int>, int>(Reads.Two).Method),
                7 => Expression.Negate(those, new Func<IEnumerable<int>, int>(Reads.One).Method),
                8 => Expression.Property(Expression.Constant(new Reads()), typeof(Reads).GetProperty("Item")!, those),
                9 => read(Expression.Condition(Expression.LessThan(Number(size / 2), Number(size / 2)), those, others)),
                10 => read(Expression.Coalesce(those, others)),
                11 => read(Expression.TryCatch(those, Expression.Catch(typeof(Exception), others))),
                12 => read(Expression.TypeAs(Expression.Convert(query, typeof(object)), typeof(IEnumerable<int>))),
                _ => Expression.Property(Expression.MemberInit(Expression.New(typeof(Reads)), Expression.Bind(typeof(Reads).GetProperty(nameof(Reads.Items))!, those)), nameof(Reads.Worth))
            };
        }

        /// <summary>
        /// Something in scope which a lambda inside may name, but which isn't what that calls its own
        /// </summary>
        Expression Plain(ParameterExpression? but)
        {
            var those = scope.Where(one => one != but && one.Type != typeof(Odd)).ToArray();
            return those.Length == 0 ? Expression.Constant(2) : those[random.Next(those.Length)] is var one && one.Type == typeof(int) ? one : Expression.Property(one, nameof(Runner.Minutes));
        }

        Expression Invoked(int size, Func<int, Expression> make)
        {
            var many = random.Next(1, 3);
            var (taken, given) = (new List<ParameterExpression>(), new List<Expression>());
            for (var i = 0; i < many; ++i)
            {
                var isNumber = random.Next(2) == 0;
                var free = (isNumber ? numbers : names).Except(taken).ToArray();
                if (free.Length == 0)
                    break;
                var one = free[random.Next(free.Length)];
                if (scope.Contains(one))
                    Note("a parameter used again");
                taken.Add(one);
                given.Add(isNumber ? Number(size / 2) : Someone(size / 2));
            }
            var before = scope;
            scope = [.. before.Except(taken), .. taken];
            var body = make(size / 2 + 1);
            scope = before;
            return Expression.Invoke(Expression.Lambda(body, taken), given);
        }

        internal void Note(string kind) =>
            kinds.Add(kind);

        internal Expression Number(int size) =>
            Again(typeof(int)) ?? Noticed(NewNumber(size));

        Expression NewNumber(int size)
        {
            if (size <= 1)
                return random.Next(3) == 0 ? Expression.Constant(random.Next(6)) : random.Next(2) == 0 ? Plain(null) : Expression.Property(Someone(1), nameof(Runner.Minutes));
            switch (random.Next(12))
            {
                case 0 or 1:
                    return Expression.Add(Number(size / 2), Number(size / 2));
                case 2:
                    return Expression.Condition(Expression.LessThan(Number(size / 3), Number(size / 3)), Number(size / 3), Number(size / 3));
                case 3 or 4 or 5:
                    return Invoked(size, Number);
                case 6:
                {
                    Note("a member initialized within others");
                    MemberBinding Bound(string name) =>
                        Expression.Bind(typeof(Nest).GetProperty(name)!, Number(size / 4));
                    MemberBinding Within(params MemberBinding[] those) =>
                        Expression.MemberBind(typeof(Nest).GetProperty(nameof(Nest.Next))!, those);
                    var (first, second) = (Bound(nameof(Nest.One)), Bound(nameof(Nest.Two)));
                    var all = random.Next(2) == 0 ? Within(Within(first), second) : Within(Within(first, second));
                    return Expression.Property(Expression.MemberInit(Expression.New(typeof(Nest)), all), nameof(Nest.Worth));
                }
                case 7:
                {
                    var caught = Expression.Parameter(typeof(Odd), "odd");
                    var thrown = Expression.Call(new Func<int, int>(Odd.Throw).Method, Number(size / 2));
                    if (random.Next(2) == 0)
                    {
                        Note("a caught one read");
                        return Expression.TryCatch(thrown, Expression.Catch(caught, Expression.Property(caught, nameof(Odd.Value))));
                    }
                    Note("a caught one in a lambda");
                    return Expression.TryCatch(thrown, Expression.Catch(caught, Counting(_ => Expression.Property(caught, nameof(Odd.Value)))));
                }
                case 8:
                    return Counting(Plain);
                case 9 or 10:
                    return HandedOn(size);
                default:
                {
                    Note("something made for a moment");
                    var noted = Expression.Parameter(typeof(Noted), "noted");
                    return Expression.Invoke(Expression.Lambda(Expression.Property(noted, nameof(Noted.Value)), noted), Expression.New(typeof(Noted).GetConstructors()[0], Number(size / 2)));
                }
            }
        }

        Expression Someone(int size) =>
            Again(typeof(Runner)) ?? Noticed(NewSomeone(size));

        Expression NewSomeone(int size) =>
            random.Next(size > 1 ? 5 : 3) switch
            {
                0 => Expression.Constant(captain),
                3 => Expression.Property(Someone(size - 1), nameof(Runner.Friend)),
                4 => Invoked(size, Someone),
                _ => scope.Where(one => one.Type == typeof(Runner)).ToArray() is { Length: > 0 } those ? those[random.Next(those.Length)] : Expression.Constant(captain)
            };

        /// <summary>
        /// Something which is made for each element, of another such thing
        /// </summary>
        internal Expression Thing(int size)
        {
            Note("something made of something made");
            if (random.Next(3) == 0)
                return Invoked(size, Thing);
            var noted = Expression.Parameter(typeof(Noted), "noted");
            return Expression.Invoke(Expression.Lambda(Expression.New(typeof(Kept).GetConstructors()[0], noted, random.Next(2) == 0 ? Expression.Call(new Func<object>(Kept.Anew).Method) : Expression.Constant(captain, typeof(object))), noted), Expression.New(typeof(Noted).GetConstructors()[0], Number(size)));
        }
    }

    /// <summary>
    /// Has nothing declared twice
    /// </summary>
    sealed class Apart :
        ExpressionVisitor
    {
        readonly Stack<(ParameterExpression One, ParameterExpression Other)> declared = new();

        ParameterExpression Declare(ParameterExpression one)
        {
            var other = Expression.Parameter(one.Type, one.Name);
            declared.Push((one, other));
            return other;
        }

        protected override CatchBlock VisitCatchBlock(CatchBlock node)
        {
            if (node.Variable is null)
                return base.VisitCatchBlock(node);
            var visited = node.Update(Declare(node.Variable), Visit(node.Filter), Visit(node.Body));
            declared.Pop();
            return visited;
        }

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            var parameters = node.Parameters.Select(Declare).ToArray();
            var visited = node.Update(Visit(node.Body), parameters);
            foreach (var _ in parameters)
                declared.Pop();
            return visited;
        }

        protected override Expression VisitParameter(ParameterExpression node) =>
            declared.First(one => one.One == node).Other;
    }

    /// <summary>
    /// Finds what an expression names but doesn't declare
    /// </summary>
    sealed class Names :
        ExpressionVisitor
    {
        readonly Stack<ParameterExpression> declared = new();
        readonly HashSet<ParameterExpression> found = [];

        internal static HashSet<ParameterExpression> Of(Expression expression)
        {
            var names = new Names();
            names.Visit(expression);
            return names.found;
        }

        protected override CatchBlock VisitCatchBlock(CatchBlock node)
        {
            if (node.Variable is null)
                return base.VisitCatchBlock(node);
            declared.Push(node.Variable);
            Visit(node.Body);
            declared.Pop();
            return node;
        }

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            foreach (var one in node.Parameters)
                declared.Push(one);
            Visit(node.Body);
            foreach (var _ in node.Parameters)
                declared.Pop();
            return node;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (!declared.Contains(node))
                found.Add(node);
            return node;
        }
    }

    sealed class Nest
    {
        Nest? next;

        public Nest Next =>
            next ??= new();

        public int One { get; set; }

        public int Two { get; set; }

        public int Worth =>
            One + 10 * Two + 100 * (next?.Worth ?? 0);
    }

    sealed class Odd(int value) :
        Exception
    {
        public int Value { get; } = value;

        public static int Throw(int value) =>
            throw new Odd(value);
    }

    /// <summary>
    /// Reads a collection where no lambda shows it
    /// </summary>
    sealed class Reads
    {
        public Reads()
        {
        }

        public Reads(IEnumerable<int> items) =>
            Items = items;

        public IEnumerable<int> Items { get; set; } = [];

        public int this[IEnumerable<int> items] =>
            One(items);

        public int Worth =>
            One(Items);

        public static int All(IEnumerable<object> those) =>
            those.Aggregate(0, (worth, one) => worth * 3 + One((IEnumerable<int>)one));

        public static int One(IEnumerable<int> items) =>
            items.Aggregate(1, (worth, one) => unchecked(worth * 7 + one));

        public static int Two(IEnumerable<int> first, IEnumerable<int> second) =>
            One(first) * 3 + One(second);
    }

    sealed class Noted(int value) :
        INotifyPropertyChanged,
        IDisposable
    {
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        internal bool IsDisposed { get; private set; }

        public int Value { get; } = value;

        public void Dispose() =>
            IsDisposed = true;
    }

    sealed class Kept(Noted noted, object other) :
        IDisposable
    {
        bool isDisposed;

        internal int Worth =>
            other is null ? -997 : isDisposed ? -999 : noted.IsDisposed ? -998 : noted.Value;

        /// <summary>
        /// Another object each time, so whatever is made from it is made anew whenever its element is read
        /// </summary>
        internal static object Anew() =>
            new();

        public void Dispose() =>
            isDisposed = true;
    }
}
