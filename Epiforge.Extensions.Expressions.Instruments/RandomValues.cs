namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Random chains of operators over values with an equality of their own, some of which are disposed of or hold what is, judged after every change by two sentences
/// </summary>
/// <remarks>
/// Nothing shown has been disposed of. If the type of the values can hold nothing which could be, a change is told exactly when their own equality says that there is another. With any other type whoever isn't told shows the same object, or one of which nothing is ever disposed of, and what is told is another object. A pair or an anonymous object which holds the same as the one before isn't told.
/// </remarks>
static class RandomValues
{
    internal static int Run(int firstSeed, int seeds)
    {
        var bad = 0;
        var (looks, tellings) = (0L, 0L);
        var wrong = new Dictionary<string, (int Times, int Seed, string Said)>();
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            var world = new World(new(seed));
            (string Kind, string Said)? found;
            try
            {
                found = world.Run();
            }
            catch (Exception ex)
            {
                found = ("threw", $"{ex.GetType().Name}: {ex.Message}");
            }
            looks += world.Looks;
            tellings += world.Tellings;
            if (found is not { } it)
                continue;
            ++bad;
            var key = $"{it.Kind}, {world.Kind}";
            wrong[key] = wrong.TryGetValue(key, out var known) ? (known.Times + 1, known.Said.Length <= it.Said.Length ? known.Seed : seed, known.Said.Length <= it.Said.Length ? known.Said : it.Said) : (1, seed, it.Said);
        }
        foreach (var (kind, (times, seed, said)) in wrong.OrderByDescending(one => one.Value.Times).Take(24))
            Console.WriteLine($"{times} x {kind} | seed {seed}: {said}");
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks, {tellings:N0} tellings");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>
    /// Something to be disposed of which equals any other with its number
    /// </summary>
    class Tag :
        IDisposable
    {
        public Tag(int number)
        {
            Number = number;
            (All ??= []).Add(this);
        }

        [ThreadStatic]
        internal static List<Tag>? All;

        /// <summary>
        /// Those which a structure stands for, by its place
        /// </summary>
        [ThreadStatic]
        internal static List<Tag>? Sealed;

        public int Number { get; }

        internal int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;

        public override bool Equals(object? obj) =>
            obj is Tag { Number: var number } && number == Number;

        public override int GetHashCode() =>
            Number;
    }

    /// <summary>
    /// Something which could be disposed of but never is, since the method which returns it says nothing of that
    /// </summary>
    sealed class Loan(int number) :
        IDisposable
    {
        public int Number =>
            number;

        public void Dispose() =>
            throw new InvalidOperationException("a loan was disposed of");

        public override bool Equals(object? obj) =>
            obj is Loan { Number: var other } && other == number;

        public override int GetHashCode() =>
            number;
    }

    abstract class Base(Tag held)
    {
        internal Tag Inherited =>
            held;

        public override bool Equals(object? obj) =>
            obj is Base { Inherited: var other } && other.Equals(held);

        public override int GetHashCode() =>
            held.Number;
    }

    /// <summary>
    /// Holds something in a private field of its base class
    /// </summary>
    sealed class Heir(int number, Tag held) :
        Base(held)
    {
        readonly int number = number;

        public override string ToString() =>
            $"{number}";
    }

    /// <summary>
    /// A structure of numbers alone which is to be disposed of itself, and stands for the thing it made
    /// </summary>
    readonly struct Seal :
        IDisposable
    {
        public Seal(int number)
        {
            this.number = number;
            (Tag.Sealed ??= []).Add(new(number));
            place = Tag.Sealed.Count;
        }

        readonly int number;
        readonly int place;

        public Tag? Held =>
            place == 0 ? null : Tag.Sealed![place - 1];

        public void Dispose() =>
            Held?.Dispose();

        public override bool Equals(object? obj) =>
            obj is Seal other && other.number == number;

        public override int GetHashCode() =>
            number;
    }

    readonly struct Loud(Tag held)
    {
        internal Tag? Held =>
            held;

        public override bool Equals(object? obj) =>
            obj is Loud { Held: var other } && (held is { Number: 1 } ? throw new InvalidOperationException("loud") : Equals(other, held));

        public override int GetHashCode() =>
            0;
    }

    sealed record Card(int Number, int Count);

    sealed record Boss(int Number, Runner Head);

    sealed record Holder(int Number, Tag Held);

    /// <summary>
    /// Has a list which is a query by times, though its type doesn't say so
    /// </summary>
    sealed class Shelf<T> :
        INotifyPropertyChanged
    {
        IReadOnlyList<T> those = [];

        public event PropertyChangedEventHandler? PropertyChanged;

        public IEnumerable<T> Any =>
            those;

        public IReadOnlyList<T> Those
        {
            get => those;
            set
            {
                those = value;
                PropertyChanged?.Invoke(this, new(null));
            }
        }
    }

    sealed class Screen :
        SynchronizationContext
    {
        readonly Queue<Action> posted = new();

        public override void Post(SendOrPostCallback d, object? state) =>
            posted.Enqueue(() => d(state));

        internal void Run()
        {
            while (posted.TryDequeue(out var one))
                one();
        }
    }

    sealed class Watched(string name, Func<object?[]> shown, bool isValue, Func<object?[]>? wanted)
    {
        internal object?[] Before = shown();
        internal bool IsTold;
        internal bool IsToldOfEqual;
        internal bool IsToldOfTheSame;

        internal bool IsValue =>
            isValue;

        internal string Name =>
            name;

        internal object?[] Shown() =>
            shown();

        internal object?[]? Wanted =>
            wanted?.Invoke();
    }

    sealed class World
    {
        internal World(Random random)
        {
            this.random = random;
            which = random.Next(31);
            Tag.All = [];
            Tag.Sealed = [];
            var options = new ExpressionObserverOptions { DisposeConstructedObjects = which is not (18 or 19) };
            options.AddExpressionValueDisposal(() => Named(0));
            options.AddExpressionValueDisposal(() => NamedToo<int>(0), true);
            if (which == 19)
                options.AddExpressionValueDisposal(() => new Tag(0));
            observer = new(options);
            for (var i = random.Next(1, 5); i > 0; --i)
                runners.Add(New());
            all = Keep(observer.ObserveReadOnlyList(runners));
            alone = Keep(observer.ObserveReadOnlyList<int>([0]));
            bosses = Keep(observer.ObserveReadOnlyList(new ObservableCollection<Runner> { new("boss", 1) }));
            none = Keep(observer.ObserveReadOnlyList<Tag>([]));
            made = Keep(all.ObserveSelect(one => Marked(one.Minutes / 2)));
            others = Keep(observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2 }));
        }

        readonly IObservableCollectionQuery<Runner> all;
        readonly IObservableCollectionQuery<int> alone;
        readonly IObservableCollectionQuery<Runner> bosses;
        bool ends;
        bool isExact;
        bool isOfElements;
        readonly IObservableCollectionQuery<Tag> made;
        readonly IObservableCollectionQuery<Tag> none;
        readonly CollectionObserver observer;
        readonly IObservableCollectionQuery<int> others;
        readonly CollectionObserver otherObserver = new();
        readonly Random random;
        readonly ObservableRangeCollection<Runner> runners = [];
        readonly Screen screen = new();
        readonly List<Action> shelves = [];
        readonly List<IDisposable> under = [];
        readonly List<Watched> watched = [];
        readonly int which;

        internal string Kind { get; private set; } = "";

        internal long Looks { get; private set; }

        internal long Tellings { get; private set; }

        static readonly object[] bare = [new(), new(), new()];

        static object?[] All<T>(IEnumerable<T> those) =>
            [.. those.Select(one => (object?)one)];

        string Change()
        {
            isOfElements = true;
            switch (random.Next(10))
            {
                case 0:
                    runners.Insert(random.Next(runners.Count + 1), New());
                    return "one joins";
                case 1:
                    runners.Insert(0, New());
                    return "one joins in front";
                case 2 when runners.Count > 0:
                    runners.RemoveAt(0);
                    return "the first leaves";
                case 3 when runners.Count > 0:
                    runners[random.Next(runners.Count)] = New();
                    return "one for another";
                case 4 when runners.Count > 1:
                    runners.Move(random.Next(runners.Count), random.Next(runners.Count));
                    return "one moves";
                case 5 when shelves.Count > 0:
                    shelves[random.Next(shelves.Count)]();
                    return "another list on a shelf";
                case 6 when random.Next(3) == 0:
                    runners.Reset([.. Enumerable.Range(0, random.Next(4)).Select(_ => New())]);
                    return "all are others";
                case 7 when runners.Count > 0:
                    isOfElements = false;
                    var renamed = runners[random.Next(runners.Count)];
                    renamed.Name = renamed.Name == "a" ? "b" : "a";
                    return "a name";
                default:
                    isOfElements = false;
                    if (runners.Count > 0)
                        runners[random.Next(runners.Count)].Minutes = random.Next(6);
                    return "minutes";
            }
        }

        (string, string)? Check(string change)
        {
            foreach (var one in watched)
            {
                var shown = one.Shown();
                Looks += shown.Length;
                if (one.IsTold)
                    ++Tellings;
                if (Array.Exists(shown, IsGone))
                    return ("shows what was disposed of", $"{one.Name}, after {change}");
                if (which == 29)
                    continue;
                if (one.Wanted is { } wanted && !shown.SequenceEqual(wanted))
                    return ("shows something else than what is below", $"{one.Name}, after {change}: {string.Join(' ', shown)} in place of {string.Join(' ', wanted)}");
                var isEqual = shown.SequenceEqual(one.Before);
                if (ends && !one.IsTold && !shown.SequenceEqual(one.Before, SameThings.Default))
                    return ("wasn't told of another object", $"{one.Name}, after {change}");
                if (!ends && !one.IsTold && !isEqual)
                    return ("wasn't told", $"{one.Name}, after {change}");
                if (isExact && (one.IsValue ? one.IsToldOfEqual : one.IsTold && isEqual && !isOfElements))
                    return ("was told of an equal one", $"{one.Name}, after {change}: {string.Join(' ', shown)}");
                if (which is 2 or 4 or 17 && one.IsTold && isEqual && !isOfElements && shown.SequenceEqual(one.Before, SameThings.Default))
                    return ("was told of one which holds the same", $"{one.Name}, after {change}: {string.Join(' ', shown)}");
                if (one.IsValue && one.IsToldOfTheSame && !isExact && shown is [{ } last] && !last.GetType().IsValueType)
                    return ("was told of the same object", $"{one.Name}, after {change}");
                (one.Before, one.IsTold, one.IsToldOfEqual, one.IsToldOfTheSame) = (shown, false, false, false);
            }
            return Tag.All!.Exists(tag => tag.TimesDisposed > 1) ? ("disposed of twice", change) : null;
        }

        static bool IsGone(object? value) =>
            HeldBy(value) is { TimesDisposed: > 0 };

        /// <summary>
        /// What there is to be disposed of in a value
        /// </summary>
        internal static Tag? HeldBy(object? value) =>
            value switch
            {
                Tag tag => tag,
                null or string or int or Loan or Card or Boss => null,
                Base heir => heir.Inherited,
                Loud loud => loud.Held,
                Seal seal => seal.Held,
                Holder holder => holder.Held,
                KeyValuePair<int, Tag> pair => pair.Value,
                _ when value.GetType().GetProperty("Seal")?.GetValue(value) is Seal seal => seal.Held,
                _ => value.GetType().GetProperty("Held")?.GetValue(value) as Tag
            };

        T Keep<T>(T one)
            where T : IDisposable
        {
            under.Add(one);
            return one;
        }

        [return: DisposeWhenDiscarded]
        static Tag Marked(int number) =>
            new(number);

        [return: DisposeWhenDiscarded]
        static Tag MarkedToo(int number) =>
            new(number);

        static Tag Named(int number) =>
            new(number);

        static Tag NamedToo<T>(int number) =>
            new(number);

        static object Bare(int number) =>
            bare[number];

        static Loan Lent(int number) =>
            new(number);

        static string Text(int number) =>
            $"{number}";

        Runner New() =>
            new(random.Next(2) == 0 ? "a" : "b", random.Next(6));

        internal (string, string)? Run()
        {
            switch (which)
            {
                case 0: Start("made", true, one => new Tag(one.Minutes / 2)); break;
                case 1: Start("made in two places", true, one => one.Name == "a" ? Marked(one.Minutes / 2) : MarkedToo(one.Minutes / 2)); break;
                case 2: Start("an anonymous one with a child", true, one => new { Number = one.Minutes / 2, Held = new Tag(one.Minutes / 2) }); break;
                case 3: Start("a record with a child", true, one => new Holder(one.Minutes / 2, one.Name == "a" ? Marked(one.Minutes / 2) : MarkedToo(one.Minutes / 2))); break;
                case 4: Start("a pair with a child", true, one => new KeyValuePair<int, Tag>(one.Minutes / 2, new Tag(one.Minutes / 2))); break;
                case 5: Start("a record", false, one => new Card(one.Minutes / 2, 1)); break;
                case 6: Start("a record with the number of a query", false, one => new Card(one.Minutes / 2, all.Count / 100)); break;
                case 7: Start("an anonymous one with a condition on a query", false, one => new { Number = one.Minutes / 2, Many = all.Count > 90 }); break;
                case 8: Start("a record with the number of something made", false, one => new Card(one.Minutes / 2, new Tag(one.Minutes / 2).Number)); break;
                case 9: Start("a text", false, one => Text(one.Minutes / 2)); break;
                case 10: Start("a loan", false, one => Lent(one.Minutes / 2)); break;
                case 11: Start("a loan from two places", false, one => one.Name == "a" ? Lent(one.Minutes / 2) : Lent(one.Minutes / 2 + 0)); break;
                case 12: Start("an anonymous one with a loan and a sum", false, one => new { Loan = Lent(one.Minutes / 2), Sum = others.ObserveSum().Evaluation.Result }); break;
                case 13: Start("an anonymous one with the first of a query", false, one => new { Number = one.Minutes / 2, First = others.First(), Head = bosses.ObserveFirst().Evaluation.Result }); break;
                case 14: Start("a record with an element of a query", false, one => new Boss(one.Minutes / 2, bosses[0])); break;
                case 15: Start("made by a method the options name", true, one => Named(one.Minutes / 2)); break;
                case 16: Start("made by one of two methods the options name", true, one => one.Name == "a" ? Named(one.Minutes / 2) : NamedToo<int>(one.Minutes / 2)); break;
                case 17: Start("an anonymous one with a child of a method the options name", true, one => new { Number = one.Minutes / 2, Held = NamedToo<int>(one.Minutes / 2) }); break;
                case 18: Start("made, where the options say that isn't disposed of", false, one => new Loan(one.Minutes / 2)); break;
                case 19: Start("made, where the options name only that", true, one => new Tag(one.Minutes / 2)); break;
                case 20: Start("one which holds it in its base class", true, one => new Heir(1, new Tag(one.Minutes / 2))); break;
                case 21: Start("made for a list which one of our queries is over", true, all.ObserveSelectMany(one => observer.ObserveReadOnlyList<Tag>(new[] { new Tag(one.Minutes / 2) })), one => new Tag(one.Minutes / 2)); break;
                case 22: Start("made for one of our queries, or for another", true, all.ObserveSelectMany(one => one.Name == "a" ? none.ObserveAppend(new Tag(one.Minutes / 2)) : none.ObserveAppend(Marked(one.Minutes / 2))), one => new Tag(one.Minutes / 2)); break;
                case 23: Start("given on to one of our queries", true, made.ObserveSelectMany(one => observer.ObserveReadOnlyList<Tag>(new[] { one })), one => new Tag(one.Minutes / 2)); break;
                case 24: Start("a structure of numbers", true, one => new Seal(one.Minutes / 2)); break;
                case 25: Start("a structure of numbers from two places", true, one => one.Name == "a" ? new Seal(one.Minutes / 2) : new Seal(one.Minutes / 2 + 0)); break;
                case 26: Start("an anonymous one with a structure of numbers", true, one => new { Number = one.Minutes / 2, Seal = new Seal(one.Minutes / 2) }); break;
                case 27: Start("a structure of numbers or nothing", true, one => one.Minutes > 3 ? null : (Seal?)new Seal(one.Minutes / 2)); break;
                case 28: Start("a bare object", false, one => Bare(one.Minutes / 2)); break;
                case 29: Start("one whose equality throws at times", true, one => new Loud(new Tag(one.Minutes / 2))); break;
                default: Start("a pair", false, one => new KeyValuePair<int, string>(one.Minutes / 2, Text(one.Minutes / 2))); break;
            }
            for (var i = 0; i < 25; ++i)
            {
                var change = Change();
                screen.Run();
                if (Check(change) is { } wrong)
                    return (wrong.Item1, $"{wrong.Item2}, at step {i + 1}");
            }
            for (var i = under.Count - 1; i >= 0; --i)
                under[i].Dispose();
            screen.Run();
            return Tag.All!.Count(tag => tag.TimesDisposed != 1) is > 0 and var left ? ("not disposed of once in the end", $"{left}") : observer.QueriesHeld + otherObserver.QueriesHeld is > 0 and var held ? ("queries held in the end", $"{held}") : null;
        }

        /// <summary>
        /// Makes values from the elements, and a chain of operators over them, some of which are watched
        /// </summary>
        void Start<T>(string kind, bool ends, Expression<Func<Runner, T>> make) =>
            Start(kind, ends, all.ObserveSelect(make), make.Compile());

        void Start<T>(string kind, bool ends, IObservableCollectionQuery<T> made, Func<Runner, T> own)
        {
            (Kind, this.ends) = (kind, ends);
            isExact = which is 7 or 9 or 30;
            Keep(made);
            Watch("select", made);
            var chain = new List<(string Name, IObservableCollectionQuery<T> Query)> { ("select", made) };
            for (var i = random.Next(1, 7); i > 0; --i)
            {
                var (name, over) = chain[random.Next(Math.Max(0, chain.Count - 2), chain.Count)];
                var which = random.Next(13);
                var (added, query) = which switch
                {
                    0 => ("where", Keep(over.ObserveWhere(one => one != null))),
                    1 => ("take", Keep(over.ObserveTake(2))),
                    2 => ("skip", Keep(over.ObserveSkip(1))),
                    3 => ("concat", Keep(over.ObserveConcat(chain[random.Next(chain.Count)].Query))),
                    4 => ("copy", Keep(over.ObserveUsingSynchronizationContextEventually(screen))),
                    5 => ("one by one", Keep(over.ObserveIndividualChanges())),
                    6 => ("again", Keep(otherObserver.ObserveReadOnlyList<T>(over))),
                    7 => ("shelf", Shelved(over, false, own)),
                    8 => ("shelf of any", Shelved(over, true, own)),
                    9 => ("shelf of shelves", Shelved(Shelved(over, false, own), true, own)),
                    10 => ("groups", Keep(Keep(over.ObserveGroupBy(one => 1)).ObserveSelectMany(group => group))),
                    11 => ("select many", Keep(alone.ObserveSelectMany(_ => over))),
                    _ => ("same", Keep(over.ObserveSelect(one => one)))
                };
                chain.Add(($"{name}, {added}", query));
                Watch(chain[^1].Name, query);
            }
            for (var i = random.Next(1, 5); i > 0; --i)
            {
                var (name, over) = chain[random.Next(chain.Count)];
                switch (random.Next(6))
                {
                    case 0:
                        Watch($"{name}, first", Keep(over.ObserveFirstOrDefault()), () => All(over.Take(1)));
                        break;
                    case 1:
                        Watch($"{name}, last", Keep(over.ObserveLastOrDefault()), () => All(over.TakeLast(1)));
                        break;
                    case 2:
                        Watch($"{name}, second", Keep(over.ObserveElementAtOrDefault(1)), () => All(over.Skip(1).Take(1)));
                        break;
                    case 3:
                        Watch($"{name}, first, transformed", Keep(Keep(over.ObserveFirstOrDefault()).ObserveTransform(one => one)), () => All(over.Take(1)));
                        break;
                    case 4:
                        var first = Keep(over.ObserveFirstOrDefault());
                        Watch($"{name}, first, in a lambda", Keep(alone.ObserveSelect(_ => first.Evaluation.Result)));
                        break;
                    default:
                        Watch($"{name}, first, made in a lambda", Keep(alone.ObserveSelect(_ => over.ObserveFirstOrDefault().Evaluation.Result)));
                        break;
                }
            }
        }

        /// <summary>
        /// Joins the lists of two shelves, on which a query lies, or a plain list, or nothing, as time goes by
        /// </summary>
        IObservableCollectionQuery<T> Shelved<T>(IObservableCollectionQuery<T> over, bool isAny, Func<Runner, T> own)
        {
            var two = new[] { new Shelf<T>(), new Shelf<T>() };
            if (random.Next(2) == 0)
                two[0].Those = over;
            foreach (var shelf in two)
                shelves.Add(() => shelf.Those = random.Next(5) switch
                {
                    0 => [],
                    1 or 2 when !ReferenceEquals(shelf.Those, over) => over,
                    _ => Owned(own)
                });
            var all = Keep(observer.ObserveReadOnlyList<Shelf<T>>(two));
            return Keep(isAny ? all.ObserveSelectMany(shelf => shelf.Any) : all.ObserveSelectMany(shelf => shelf.Those));
        }

        /// <summary>
        /// A plain list of the app's own objects, which nobody may dispose of
        /// </summary>
        /// <remarks>Where a lambda makes queries there is none, since nobody would dispose of those</remarks>
        T[] Owned<T>(Func<Runner, T> own)
        {
            if (which is 12 or 13)
                return [];
            var known = Tag.All!.Count;
            var those = Enumerable.Range(0, random.Next(1, 3)).Select(_ => own(New())).ToArray();
            Tag.All!.RemoveRange(known, Tag.All!.Count - known);
            return those;
        }

        void Watch<T>(string name, IObservableCollectionQuery<T> query)
        {
            var one = new Watched(name, () => All(query), false, null);
            query.CollectionChanged += (_, _) => one.IsTold = true;
            watched.Add(one);
        }

        void Watch<T>(string name, IObservableScalarQuery<T> query, Func<object?[]> wanted)
        {
            static object?[] padded(object?[] those) =>
                those is [] ? [default(T)] : those;
            var one = new Watched(name, () => [query.Evaluation.Result], true, () => padded(wanted()));
            object? last = query.Evaluation.Result;
            query.PropertyChanged += (_, _) =>
            {
                one.IsTold = true;
                one.IsToldOfEqual |= which != 29 && Equals(last, query.Evaluation.Result);
                one.IsToldOfTheSame |= ReferenceEquals(last, query.Evaluation.Result);
                last = query.Evaluation.Result;
            };
            watched.Add(one);
        }
    }

    /// <summary>
    /// Whether two values hold the same object to be disposed of
    /// </summary>
    sealed class SameThings :
        IEqualityComparer<object?>
    {
        internal static readonly SameThings Default = new();

        bool IEqualityComparer<object?>.Equals(object? x, object? y) =>
            ReferenceEquals(World.HeldBy(x), World.HeldBy(y));

        int IEqualityComparer<object?>.GetHashCode(object? obj) =>
            0;
    }
}
