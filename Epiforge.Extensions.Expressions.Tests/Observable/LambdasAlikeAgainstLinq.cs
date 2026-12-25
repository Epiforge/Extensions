namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Lambdas made at random, in twos of one shape or nearly so, each of which has to yield what it yields compiled, to be refused where it is refused alone, and to let go of what it held, whatever was compiled before it
/// </summary>
[TestClass]
public class LambdasAlikeAgainstLinq
{
    public abstract class Announcing :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Announce([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new(name));
    }

    public sealed class Item :
        Announcing
    {
        string name = "a";
        int rank;

        public int Silent { get; set; }

        public string Name
        {
            get => name;
            set
            {
                name = value;
                Announce();
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Announce();
            }
        }
    }

    public sealed class Page :
        Announcing
    {
        int least;
        Page? next;
        string? title;

        public ObservableCollection<int> Allowed { get; } = [];

        public int Least
        {
            get => least;
            set
            {
                least = value;
                Announce();
            }
        }

        public Page? Next
        {
            get => next;
            set
            {
                next = value;
                Announce();
            }
        }

        public string? Title
        {
            get => title;
            set
            {
                title = value;
                Announce();
            }
        }

        public static int Letters(string? title, string other) =>
            title is null ? other[0] - 'a' + 1 : 5;

        public static int Twice(int number) =>
            number * 2;

        public static int Thrice(int number) =>
            number * 3;

        public static bool Tests(int number, Expression<Func<int, bool>> test) =>
            ((ConstantExpression)((BinaryExpression)test.Body).Right).Value is int limit && number > limit;
    }

    public sealed class Reader
    {
        public int Silent(Item item) =>
            item.Silent;
    }

    public struct Bounds
    {
        public object? Mark;
        public int From;

        public readonly bool Holds(int number) =>
            number >= From;
    }

    public sealed class Sized :
        IDisposable
    {
        public Sized(Bounds bounds) =>
            Size = bounds.From;

        public Sized(string text) =>
            Size = text.Sum(character => character);

        public int Size { get; }

        public void Dispose()
        {
        }
    }

    public sealed record Pair(object? First, int Second)
    {
        public int Third { get; init; }
    }

    /// <summary>
    /// Makes an expression from two streams of choices, one giving what it is like and the other what it captures, so that another given the first again is of its shape, or nearly so where one choice of it is made otherwise
    /// </summary>
    sealed class Maker(int likeness, int otherwise, Random captures, Page[] pages)
    {
        readonly Random choices = new(likeness);
        readonly List<object> held = [];
        readonly ParameterExpression item = Expression.Parameter(typeof(Item), "item");
        int made;

        internal int Made =>
            made;

        internal IReadOnlyList<object> Held =>
            held;

        int Choose(int count)
        {
            var choice = choices.Next(count);
            return made++ == otherwise ? (choice + 1) % count : choice;
        }

        T Hold<T>(T value) where T : class
        {
            held.Add(value);
            return value;
        }

        Expression? rankRead;
        Expression? nameRead;

        /// <summary>
        /// Reads what another part of the expression does, by the very node it does or by one like it
        /// </summary>
        Expression Rank() =>
            Choose(3) == 0 && rankRead is { } read ? read : rankRead = Expression.Property(item, nameof(Item.Rank));

        Expression Name() =>
            Choose(3) == 0 && nameRead is { } read ? read : nameRead = Expression.Property(item, nameof(Item.Name));

        /// <summary>
        /// Reads something made of a value and disposed of, which what is made of an equal value is made once with
        /// </summary>
        static Expression SizeOf(object value) =>
            Expression.Property(Expression.New(typeof(Sized).GetConstructor([value.GetType()])!, Expression.Constant(value)), nameof(Sized.Size));

        /// <summary>
        /// Reads what announces nothing through something only this expression holds, so that nothing in it is observed as one with what another reads
        /// </summary>
        Expression Silent() =>
            Expression.Call(Expression.Constant(Hold(new Reader())), nameof(Reader.Silent), null, item);

        internal bool IsSilent;

        ConstantExpression Few() =>
            Expression.Constant(new Bounds { From = 3 * captures.Next(3) });

        MethodCallExpression Lettered(Expression page) =>
            Expression.Call(typeof(Page), nameof(Page.Letters), null, Expression.Property(page, nameof(Page.Title)), Expression.Constant(Text()));

        IEnumerable<int> Numbers() =>
            captures.Next(2) == 0 ? Hold(pages[captures.Next(pages.Length)].Allowed) : Hold(new List<int> { 1, 2 });

        ConstantExpression PageHeld() =>
            Expression.Constant(Hold(pages[captures.Next(pages.Length)]));

        string Text()
        {
            var text = captures.Next(2) == 0 ? "a" : "b";
            return captures.Next(2) == 0 ? text : Hold(new string(text[0], 1));
        }

        Expression PageOf(int depth) =>
            Choose(depth > 0 ? 5 : 2) switch
            {
                0 or 1 => PageHeld(),
                2 => Expression.Coalesce(Expression.Property(PageOf(depth - 1), nameof(Page.Next)), PageHeld()),
                3 => Expression.Condition(Condition(depth - 1), PageOf(depth - 1), PageOf(depth - 1)),
                _ => Expression.Convert(Expression.Convert(PageOf(depth - 1), typeof(object)), typeof(Page))
            };

        Expression Number(int depth)
        {
            switch (Choose(depth > 0 ? 24 : 6))
            {
                case 0:
                    return Rank();
                case 1:
                    return Expression.Constant(Choose(4));
                case 2:
                    return Expression.Property(PageHeld(), nameof(Page.Least));
                case 3:
                    return Expression.Property(Expression.Property(PageHeld(), nameof(Page.Allowed)), nameof(ObservableCollection<int>.Count));
                case 4:
                    return Expression.Call(Expression.Constant(Hold((object)captures.Next(20)), typeof(object)), nameof(GetHashCode), null);
                case 5:
                    return Expression.Field(Expression.Constant(new Bounds { From = captures.Next(9), Mark = Hold(new object()) }), nameof(Bounds.From));
                case 6:
                    return Expression.Add(Number(depth - 1), Number(depth - 1));
                case 7:
                    return Expression.Subtract(Number(depth - 1), Number(depth - 1));
                case 8:
                    return Expression.Condition(Condition(depth - 1), Number(depth - 1), Number(depth - 1));
                case 9:
                    return Expression.TryCatch(Expression.Divide(Expression.Constant(20), Number(depth - 1)), Expression.Catch(typeof(DivideByZeroException), Number(depth - 1)));
                case 10:
                    return Expression.Property(PageOf(depth - 1), nameof(Page.Least));
                case 11:
                    return Expression.Call(typeof(Page), Choose(2) == 0 ? nameof(Page.Twice) : nameof(Page.Thrice), null, Number(depth - 1));
                case 12:
                    var page = PageHeld();
                    return Expression.Add(Expression.Property(page, nameof(Page.Least)), Expression.Property(Choose(2) == 0 ? page : PageHeld(), nameof(Page.Least)));
                case 13:
                    return Expression.Property(Expression.Coalesce(Expression.Property(PageOf(depth - 1), nameof(Page.Title)), Expression.Constant(Text())), nameof(string.Length));
                case 14:
                    var shared = Number(depth - 1);
                    return Expression.Add(shared, Expression.Multiply(shared, Number(0)));
                case 15:
                    return Expression.ArrayIndex(Expression.NewArrayInit(typeof(int), Number(depth - 1), Number(0)), Expression.Constant(Choose(2)));
                case 16:
                    var read = Rank();
                    return Expression.Add(Expression.Condition(Expression.Call(Few(), nameof(Bounds.Holds), null, read), Number(0), Number(0)), Expression.Condition(Expression.Call(Few(), nameof(Bounds.Holds), null, read), Number(0), Number(0)));
                case 17:
                    var titled = PageHeld();
                    return Expression.Add(Lettered(titled), Expression.Multiply(Expression.Constant(2), Lettered(titled)));
                case 19:
                    IsSilent = true;
                    return Expression.Condition(Expression.GreaterThan(Expression.Property(Name(), nameof(string.Length)), Expression.Constant(1)), Expression.Add(Rank(), Expression.Constant(1)), Expression.Condition(Expression.GreaterThan(Expression.Property(Name(), nameof(string.Length)), Expression.Constant(0)), Expression.Subtract(Rank(), Number(0)), Silent()));
                case 20:
                    IsSilent = true;
                    return Expression.Add(Silent(), Number(depth - 1));
                case 22:
                    return Expression.Add(Expression.Multiply(SizeOf(new Bounds { From = captures.Next(3) }), Expression.Constant(10)), SizeOf(new Bounds { From = captures.Next(3) }));
                case 23:
                    return Expression.Add(Expression.Multiply(SizeOf(Text()), Expression.Constant(10)), SizeOf(Text()));
                case 18:
                    return Expression.Call(typeof(Enumerable), nameof(Enumerable.Count), [typeof(int)], Expression.Constant(Numbers(), typeof(IEnumerable<int>)));
                default:
                    var variable = Expression.Variable(typeof(int));
                    var body = Expression.Add(variable, Expression.Multiply(variable, Number(0)));
                    var argument = Number(depth - 1);
                    return Choose(3) == 0 ? Expression.Block([variable], Expression.Assign(variable, argument), body) : Expression.Invoke(Expression.Lambda(body, variable), argument);
            }
        }

        Expression Condition(int depth) =>
            Choose(depth > 0 ? 11 : 4) switch
            {
                0 => Expression.GreaterThan(Rank(), Expression.Property(PageHeld(), nameof(Page.Least))),
                1 => Expression.Call(Expression.Constant(Hold(pages[captures.Next(pages.Length)].Allowed)), nameof(ObservableCollection<int>.Contains), null, Rank()),
                2 => Expression.Call(Expression.Constant(new Bounds { From = captures.Next(9), Mark = Hold(new object()) }), nameof(Bounds.Holds), null, Rank()),
                3 => Expression.Equal(Name(), Expression.Constant(Text())),
                4 => Expression.AndAlso(Condition(depth - 1), Condition(depth - 1)),
                5 => Expression.OrElse(Condition(depth - 1), Condition(depth - 1)),
                6 => Expression.Not(Condition(depth - 1)),
                7 => Expression.ReferenceEqual(PageOf(depth - 1), PageOf(depth - 1)),
                8 => Expression.Call(typeof(Page), nameof(Page.Tests), null, Number(depth - 1), Expression.Quote(Quoted())),
                9 => Expression.TypeIs(Yielded(depth - 1), Choose(2) == 0 ? typeof(string) : typeof(Page)),
                _ => Expression.LessThan(Number(depth - 1), Number(depth - 1))
            };

        Expression<Func<int, bool>> Quoted()
        {
            var number = Expression.Parameter(typeof(int));
            return Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(number, Expression.Constant(captures.Next(9))), number);
        }

        Expression Yielded(int depth) =>
            Choose(depth > 0 ? 7 : 3) switch
            {
                0 => Expression.Constant(Text(), typeof(object)),
                1 => Expression.Constant(Hold((object)captures.Next(3)), typeof(object)),
                2 => Expression.Convert(PageHeld(), typeof(object)),
                3 => Expression.Convert(PageOf(depth - 1), typeof(object)),
                4 => Expression.Condition(Condition(depth - 1), Yielded(depth - 1), Yielded(depth - 1)),
                5 => Expression.Convert(Expression.New(typeof(Pair).GetConstructor([typeof(object), typeof(int)])!, Yielded(depth - 1), Number(depth - 1)), typeof(object)),
                _ => Expression.Convert(Expression.MemberInit(Expression.New(typeof(Pair).GetConstructor([typeof(object), typeof(int)])!, Yielded(depth - 1), Number(0)), Expression.Bind(typeof(Pair).GetProperty(nameof(Pair.Third))!, Number(depth - 1))), typeof(object))
            };

        internal Expression<Func<Item, bool>> Filter() =>
            Expression.Lambda<Func<Item, bool>>(Condition(3), item);

        internal Expression<Func<Item, object>> Projection() =>
            Expression.Lambda<Func<Item, object>>(Yielded(3), item);

        internal Expression<Func<Item, int>> Measure() =>
            Expression.Lambda<Func<Item, int>>(Number(3), item);
    }

    /// <summary>
    /// Compares what a lambda yields as an observation of it does, what it was given to yield being the very thing
    /// </summary>
    static bool AreSame(object? expected, object? actual, IReadOnlyList<object> held) =>
        ReferenceEquals(expected, actual)
        || (expected, actual) switch
        {
            (Pair x, Pair y) => x.Second == y.Second && x.Third == y.Third && AreSame(x.First, y.First, held),
            _ => expected is not null && !held.Any(each => each is not (string or int) && ReferenceEquals(each, expected)) && expected.Equals(actual)
        };

    static string Outcome<TResult>(Func<TResult> evaluate)
    {
        try
        {
            _ = evaluate();
            return "yields";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    sealed class Both(params IDisposable[] all) :
        IDisposable
    {
        public void Dispose() =>
            Array.ForEach(all, each => each.Dispose());
    }

    sealed record Check(string Name, Func<bool> IsRight, IDisposable Observation, Func<string> Says);

    static Check? Observing<TResult>(string way, bool isSilent, Expression<Func<Item, TResult>> lambda, IReadOnlyList<object> held, ObservableCollection<Item> items, ExpressionObserver observer, IObservableCollectionQuery<Item> source, ExpressionObserver alone, List<string> failures)
    {
        IDisposable Observe(ExpressionObserver by, IObservableCollectionQuery<Item> from) =>
            way switch
            {
                "filter" => from.ObserveWhere((Expression<Func<Item, bool>>)(object)lambda),
                "projection" => from.ObserveSelect(lambda),
                _ => by.Observe(lambda, items[0])
            };
        var name = $"{way} {lambda}";
        var twinSource = new CollectionObserver(alone).ObserveReadOnlyList(items);
        IDisposable? twin = null;
        var alike = Outcome(() => twin = Observe(alone, twinSource));
        IDisposable? observation = null;
        var outcome = Outcome(() => observation = Observe(observer, source));
        if (outcome != alike)
            failures.Add($"{name}: {alike} alone but {outcome}");
        if (observation is null || twin is null)
        {
            observation?.Dispose();
            twin?.Dispose();
            twinSource.Dispose();
            return null;
        }
        var compiled = lambda.Compile();
        var first = items[0];
        bool IsAsTwin() =>
            (observation, twin) switch
            {
                (IObservableExpression<Item, TResult> own, IObservableExpression<Item, TResult> other) => own.Evaluation.Fault?.GetType() == other.Evaluation.Fault?.GetType() && AreSame(other.Evaluation.Result, own.Evaluation.Result, held),
                (IObservableCollectionQuery<Item> own, IObservableCollectionQuery<Item> other) when way == "filter" => own.OperationFault?.GetType() == other.OperationFault?.GetType() && own.SequenceEqual(other),
                (IObservableCollectionQuery<TResult> own, IObservableCollectionQuery<TResult> other) => own.OperationFault?.GetType() == other.OperationFault?.GetType() && own.Count == other.Count && own.Zip(other).All(both => AreSame(both.Second, both.First, held)),
                _ => false
            };
        return new(name, () =>
        {
            if (!IsAsTwin())
                return false;
            if (isSilent)
                return true;
            switch (observation)
            {
                case IObservableExpression<Item, TResult> single:
                    var expectedOutcome = Outcome(() => compiled(first));
                    var (fault, result) = single.Evaluation;
                    return expectedOutcome == "yields" ? fault is null && AreSame(compiled(first), result, held) : fault?.GetType().Name == expectedOutcome;
                case IObservableCollectionQuery<Item> filtered when way == "filter":
                    return items.Any(each => Outcome(() => compiled(each)) != "yields") ? filtered.OperationFault is not null : filtered.OperationFault is null && filtered.SequenceEqual(items.Where(each => (bool)(object)compiled(each)!));
                case IObservableCollectionQuery<TResult> projected:
                    if (items.Any(each => Outcome(() => compiled(each)) != "yields"))
                        return projected.OperationFault is not null;
                    return projected.OperationFault is null && projected.Count == items.Count && projected.Zip(items).All(both => AreSame(compiled(both.Second), both.First, held));
                default:
                    throw new InvalidOperationException();
            }
        }, new Both(observation, twin, twinSource), () =>
        {
            using var query = new CollectionObserver(Made(false, 0)).ObserveReadOnlyList(items);
            using var again = Observe(Made(false, 0), query);
            var asTwin = IsAsTwin();
            string Of(object? each) => each switch { IObservableExpression<Item, TResult> single => $"{single.Evaluation}", IObservableCollectionQuery<Item> filtered => string.Join(",", filtered.Select(i => items.IndexOf(i))) + " " + filtered.OperationFault?.InnerException, IObservableCollectionQuery<TResult> projected => string.Join(",", projected) + " " + projected.OperationFault?.InnerException, _ => "?" };
            return $"yields {Of(observation)}; twin {Of(twin)} {asTwin}; made anew {Of(again)}; compiled {(way == "single" ? Outcome(() => compiled(first)) == "yields" ? compiled(first)?.ToString() : Outcome(() => compiled(first)) : string.Join(",", items.Select(i => Outcome(() => compiled(i)) == "yields" ? compiled(i)?.ToString() : Outcome(() => compiled(i)))))}";
        });
    }

    static ExpressionObserver Made(bool observesElementsDirectly, int kept) =>
        new(new ExpressionObserverOptions { CompiledLambdasKept = kept, ObservesElementsDirectly = observesElementsDirectly });

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Round(int seed, ExpressionObserver observer, bool observesElementsDirectly, List<string> failures, List<WeakReference> held)
    {
        var random = new Random(seed);
        var pages = Enumerable.Range(0, 4).Select(_ => new Page { Least = random.Next(9), Title = random.Next(2) == 0 ? "a" : null }).ToArray();
        foreach (var page in pages)
        {
            page.Next = random.Next(2) == 0 ? pages[random.Next(4)] : null;
            page.Allowed.Add(random.Next(9));
        }
        held.AddRange(pages.Select(page => new WeakReference(page)));
        var items = new ObservableCollection<Item>(Enumerable.Range(0, 4).Select(_ => new Item { Rank = random.Next(9), Name = random.Next(2) == 0 ? "a" : "b", Silent = random.Next(9) }));
        using var source = new CollectionObserver(observer).ObserveReadOnlyList(items);
        var checks = new List<Check>();
        var likeness = random.Next();
        var way = random.Next(3);
        void Make()
        {
            var plain = new Maker(likeness, -1, new(1), pages);
            _ = way switch { 0 => (Expression)plain.Filter(), 1 => plain.Projection(), _ => plain.Measure() };
            var maker = new Maker(likeness, random.Next(2) == 0 ? random.Next(plain.Made) : -1, random, pages);
            LambdaExpression lambda;
            try
            {
                lambda = way switch { 0 => maker.Filter(), 1 => maker.Projection(), _ => maker.Measure() };
            }
            catch (InvalidOperationException)
            {
                return;
            }
            held.AddRange(maker.Held.Select(each => new WeakReference(each)));
            var alone = Made(observesElementsDirectly, 0);
            foreach (var check in lambda switch
            {
                Expression<Func<Item, bool>> filter => new[] { Observing("filter", maker.IsSilent, filter, maker.Held, items, observer, source, alone, failures), Observing("single", maker.IsSilent, filter, maker.Held, items, observer, source, alone, failures) },
                Expression<Func<Item, object>> projection => [Observing("projection", maker.IsSilent, projection, maker.Held, items, observer, source, alone, failures), Observing("single", maker.IsSilent, projection, maker.Held, items, observer, source, alone, failures)],
                _ => [Observing("projection", maker.IsSilent, (Expression<Func<Item, int>>)lambda, maker.Held, items, observer, source, alone, failures), Observing("single", maker.IsSilent, (Expression<Func<Item, int>>)lambda, maker.Held, items, observer, source, alone, failures)]
            })
                if (check is not null)
                    checks.Add(check);
        }
        void Look(string when)
        {
            foreach (var check in checks)
                if (failures.Count < 20 && !check.IsRight())
                    failures.Add($"round {seed}, {when}: {check.Name}: {check.Says()}");
        }
        for (var i = 0; i < 5; ++i)
            Make();
        Look("built");
        for (var step = 0; step < 12 && failures.Count == 0; ++step)
        {
            var page = pages[random.Next(4)];
            var change = random.Next(8);
            foreach (var each in items)
                each.Silent = random.Next(9);
            switch (change)
            {
                case 0:
                    page.Least = random.Next(9);
                    break;
                case 1:
                    page.Next = random.Next(2) == 0 ? pages[random.Next(4)] : null;
                    break;
                case 2:
                    page.Title = random.Next(2) == 0 ? "bb" : null;
                    break;
                case 3:
                    page.Allowed.Add(random.Next(9));
                    break;
                case 4:
                    items[random.Next(items.Count)].Rank = random.Next(9);
                    break;
                case 5:
                    items[random.Next(items.Count)].Name = random.Next(4) switch { 0 => "a", 1 => "b", 2 => "bb", _ => "" };
                    break;
                case 6 when checks.Count != 0:
                    var left = random.Next(checks.Count);
                    checks[left].Observation.Dispose();
                    checks.RemoveAt(left);
                    break;
                default:
                    Make();
                    break;
            }
            Look($"step {step}, change {change}");
        }
        foreach (var check in checks)
            check.Observation.Dispose();
    }

    /// <summary>
    /// What a lambda makes of two constants and disposes of is made of each, whether or not they are equal and whether or not they were in the lambda alike which was observed before it
    /// </summary>
    [TestMethod]
    [DataRow("text", false)]
    [DataRow("text", true)]
    [DataRow("a literal and text", false)]
    [DataRow("a literal and text", true)]
    [DataRow("structures", false)]
    [DataRow("structures", true)]
    public void WhatIsMadeOfConstantsIsMadeOfEach(string kind, bool isOfEqualFirst)
    {
        var observer = new ExpressionObserver();
        int Seen(bool isOfEqual)
        {
            object Value(int size, bool isLiteral = false) =>
                kind is "structures" ? new Bounds { From = size } : isLiteral ? string.Intern($"{(char)size}") : new string((char)size, 1);
            Expression Size(object value) =>
                Expression.Property(Expression.New(typeof(Sized).GetConstructor([value.GetType()])!, Expression.Constant(value)), nameof(Sized.Size));
            var parameter = Expression.Parameter(typeof(Item));
            using var observation = observer.Observe(Expression.Lambda<Func<Item, int>>(Expression.Add(Expression.Property(parameter, nameof(Item.Rank)), Expression.Subtract(Size(Value(98, kind is "a literal and text")), Size(Value(isOfEqual ? 98 : 97)))), parameter), new Item());
            return observation.Evaluation.Result;
        }
        var first = Seen(isOfEqualFirst);
        Assert.AreEqual((isOfEqualFirst ? 0 : 1, isOfEqualFirst ? 1 : 0), (first, Seen(!isOfEqualFirst)));
    }

    public sealed class Alike(int number) :
        IEquatable<Alike>
    {
        public int Number { get; } = number;

        public bool Equals(Alike? other) =>
            other is not null;

        public override bool Equals(object? obj) =>
            ReferenceEquals(this, obj);

        public override int GetHashCode() =>
            0;
    }

    public sealed class HoldsAlike :
        Announcing
    {
        Alike held = new(1);

        public Alike Held
        {
            get => held;
            set
            {
                held = value;
                Announce();
            }
        }
    }

    /// <summary>
    /// What a lambda yields is compared as the type it was written to yield is, whatever another which comes to the same expression was written to
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatALambdaYieldsIsComparedByItsOwnType(bool isInvoked)
    {
        static Expression<Func<HoldsAlike, object>> Held(bool isInvoked)
        {
            var parameter = Expression.Parameter(typeof(HoldsAlike));
            var alike = Expression.Parameter(typeof(Alike));
            Expression held = Expression.Property(parameter, nameof(HoldsAlike.Held));
            return Expression.Lambda<Func<HoldsAlike, object>>(isInvoked ? Expression.Invoke(Expression.Lambda<Func<Alike, object>>(alike, alike), held) : held, parameter);
        }
        (int, int) Seen(bool isOtherObservedBefore)
        {
            var observer = new ExpressionObserver();
            using var other = isOtherObservedBefore ? observer.Observe(Held(!isInvoked), new HoldsAlike()) : null;
            var holder = new HoldsAlike();
            using var observation = observer.Observe(Held(isInvoked), holder);
            var told = 0;
            observation.PropertyChanged += (sender, e) => ++told;
            holder.Held = new(2);
            return (told, ((Alike)observation.Evaluation.Result!).Number);
        }
        Assert.AreEqual(Seen(false), Seen(true));
    }

    /// <summary>
    /// A lambda in which one node is read twice and one with two alike, which are not listened to alike, are each observed as they would be alone
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ANodeReadTwiceIsNotTwoAlike(bool isOneNode, bool isOtherObservedBefore)
    {
        static (int, int) Seen(ExpressionObserver observer, bool isOneNode)
        {
            var parameter = Expression.Parameter(typeof(Item));
            Expression Rank() =>
                Expression.Property(parameter, nameof(Item.Rank));
            var rank = Rank();
            var length = Expression.Property(Expression.Property(parameter, nameof(Item.Name)), nameof(string.Length));
            var item = new Item { Name = "1234567", Rank = 3, Silent = 1 };
            using var observation = observer.Observe(Expression.Lambda<Func<Item, int>>(Expression.Condition(Expression.GreaterThan(length, Expression.Constant(5)), Expression.Add(rank, Expression.Constant(1)), Expression.Condition(Expression.GreaterThan(length, Expression.Constant(3)), Expression.Subtract(isOneNode ? rank : Rank(), Expression.Constant(1)), Expression.Property(parameter, nameof(Item.Silent)))), parameter), item);
            item.Name = "";
            item.Silent = 7;
            item.Rank = 4;
            return (observation.Evaluation.Result, item.Silent);
        }
        var alone = Seen(new(), isOneNode);
        var observer = new ExpressionObserver();
        if (isOtherObservedBefore)
            _ = Seen(observer, !isOneNode);
        Assert.AreEqual(alone, Seen(observer, isOneNode));
    }

    [TestMethod]
    [DataRow(false, 512, 1)]
    [DataRow(true, 512, 1)]
    [DataRow(false, 2, 1)]
    [DataRow(true, 2, 1)]
    [DataRow(false, 512, 4)]
    [DataRow(true, 512, 4)]
    public void EachYieldsWhatItYieldsCompiled(bool observesElementsDirectly, int kept, int threadCount)
    {
        const int from = 1650;
        const int rounds = 100;
        var observer = Made(observesElementsDirectly, kept);
        var failures = new List<string>();
        var held = new List<WeakReference>();
        var threads = Enumerable.Range(0, threadCount).Select(thread => new Thread(() =>
        {
            for (var i = 0; i < rounds; ++i)
            {
                var ownFailures = new List<string>();
                var ownHeld = new List<WeakReference>();
                Round(from + i / 2 * 2 + (threadCount == 1 ? i % 2 : 0) , observer, observesElementsDirectly, ownFailures, ownHeld);
                lock (failures)
                {
                    failures.AddRange(ownFailures);
                    if (failures.Count >= 5)
                        return;
                    if (held.Count < 20000)
                        held.AddRange(ownHeld);
                }
            }
        }, 16 << 20)).ToArray();
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            thread.Join();
        Assert.IsTrue(failures.Count == 0, string.Join('\n', failures.Take(6)));
        for (var i = 0; i < 10 && held.Exists(each => each.IsAlive && each.Target is not string); ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.AreEqual(0, held.Count(each => each.IsAlive && each.Target is not string), string.Join(", ", held.Where(each => each.IsAlive).Select(each => each.Target?.GetType().Name).Distinct()));
        GC.KeepAlive(observer);
    }
}
