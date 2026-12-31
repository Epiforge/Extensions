namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Lambdas put together at random which make things of what they are given, observed for a few elements and compared with a model of what each thing shows and of when it has to be made anew
/// </summary>
/// <remarks>
/// The model keeps, for each thing which is to be disposed of, what it was given. It has to be made anew when that is no longer the same, and never else. What anything shows is a text, written down as it is made.
/// Each lambda is made three times for one observer, with other captured collections: once two variables hold the same one, once one is held under two types.
/// </remarks>
static class RandomMakings
{
    /// <summary>
    /// How many of the lambdas which went wrong are printed, the shortest first
    /// </summary>
    const int shown = 12;

    internal static int Run(int firstSeed, int seeds, string? only)
    {
        var (bad, lambdas, steps, uncounted, refused) = (0, 0, 0L, 0L, 0);
        var wrong = new List<(string Lambda, string Said)>();
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            var random = new Random(seed);
            Thing.All = [];
            Items.All = [];
            OfAll = new(40);
            string? said = null;
            var race = new Trial(random, only);
            try
            {
                race.Observe();
                lambdas += race.Ways.Count;
                said = race.Check(("at first", true));
                for (var step = 0; step < 14 && said is null; ++step, ++steps)
                {
                    var change = race.Change(step);
                    if (race.IsUncounted || race.IsBehind)
                        ++uncounted;
                    said = race.Check((change, !race.IsUncounted && !race.IsBehind));
                }
                said ??= race.End();
            }
            catch (NotSupportedException)
            {
                ++refused;
            }
            catch (Exception ex)
            {
                said = $"threw {ex.GetType().Name}";
            }
            if (said is null)
                continue;
            ++bad;
            wrong.Add((race.Lambda, $"{race.Kinds} | seed {seed}: {said}"));
        }
        foreach (var (lambda, text) in wrong.OrderBy(one => one.Lambda.Length).Take(shown))
            Console.WriteLine($"{text}\n  {lambda}");
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {lambdas:N0} lambdas, {steps:N0} steps, in {uncounted:N0} of which nothing was counted, {refused:N0} refused");
        return bad == 0 ? 0 : 1;
    }

    internal sealed class Items :
        ObservableCollection<int>
    {
        internal Items(params int[] those)
        {
            Number = All.Count;
            All.Add(this);
            foreach (var one in those)
                Add(one);
        }

        internal static List<Items> All = [];

        int handlers;
        internal int Handlers =>
            handlers;

        internal int Number { get; }
        internal int Version { get; private set; }

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                ++handlers;
                base.CollectionChanged += value;
            }
            remove
            {
                --handlers;
                base.CollectionChanged -= value;
            }
        }

        protected override void InsertItem(int index, int item)
        {
            ++Version;
            base.InsertItem(index, item);
        }
    }

    internal sealed class Person :
        INotifyPropertyChanged
    {
        int age = 1;
        string name = "a";

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Age
        {
            get => age;
            set
            {
                age = value;
                Say(nameof(Age));
            }
        }

        public Person()
        {
            var all = new CollectionObserver().ObserveReadOnlyList(Items);
            Active = all.ObserveWhere(_ => true);
            Queries.AddRange([Active, all]);
        }

        /// <summary>
        /// A query which it holds from the start, so that it hears of a change before any lambda does, and which it would announce if it was another
        /// </summary>
        public IObservableCollectionQuery<int> Active { get; }

        public Items Items { get; } = new(1);

        public string Name
        {
            get => name;
            set
            {
                name = value;
                Say(nameof(Name));
            }
        }

        internal bool IsHeard =>
            PropertyChanged is not null;

        /// <summary>
        /// What only an operator reads, so that nobody hears of another unless all is announced
        /// </summary>
        internal string Title { get; private set; } = "title";

        internal static List<IDisposable> Queries = [];

        internal void Rename(string name, string? said)
        {
            this.name = name;
            Title = $"title {name}";
            Say(said);
        }

        internal void Say(string? name) =>
            PropertyChanged?.Invoke(this, new(name));

        public static implicit operator string?(Person? one) =>
            one?.Title;
    }

    [CompilerGenerated]
    internal sealed class Captured
    {
        public Items? A;
        public Items? B;
        public object? C;
        public Items[] Row = [];
    }

    internal static Items OfAll = new(40);

    internal class Plain
    {
        readonly string text = "";

        public Plain()
        {
        }

        public Plain(object? one) =>
            text = Shown(one);

        public object? One
        {
            get;
            init
            {
                field = value;
                text = Shown(value);
            }
        }

        public override string ToString() =>
            $"P({text})";
    }

    internal struct Struct(object? one)
    {
        public object? One { get; set; } = one;

        public override readonly string ToString() =>
            $"S({Shown(One)})";
    }

    internal class Thing :
        IDisposable
    {
        readonly string text;

        public Thing(object? one, object? other)
        {
            text = $"{Shown(one)},{Shown(other)}";
            All.Add(this);
        }

        internal static List<Thing> All = [];

        internal int HandedOut = 1;

        internal int TimesDisposed;

        internal bool HasEnded =>
            TimesDisposed >= HandedOut;

        public void Dispose() =>
            ++TimesDisposed;

        public override string ToString() =>
            $"T({text}){(HasEnded ? " gone" : "")}";
    }

    internal sealed class Written(StringBuilder? text, string name) :
        Thing((text ?? new("-")).Append(name).ToString(), null);

    internal sealed class Pair(object? one, object? other)
    {
        public override string ToString() =>
            $"{Shown(one)}:{Shown(other)}";
    }

    [return: DisposeWhenDiscarded]
    internal static object Marked(object? one, object? other) =>
        new Thing(one, other);

    [return: DisposeWhenDiscarded]
    internal static object MarkedWritten(StringBuilder? text, string name) =>
        new Written(text, name);

    internal static object Told(object? one, object? other) =>
        $"M({Shown(one)},{Shown(other)})";

    [return: DisposeWhenDiscarded]
    internal static object? HandedBack(object? one)
    {
        if (one is Thing thing)
            ++thing.HandedOut;
        return one;
    }

    internal static object Failing(object? one, int number) =>
        number > 2 ? throw new InvalidOperationException("fails") : $"F({Shown(one)})";

    internal static ObservableCollection<int>? Copied(IEnumerable<int>? those) =>
        those is null ? null : new(those);

    /// <summary>
    /// Changes what it is given
    /// </summary>
    internal static object Grown(ObservableCollection<int>? those)
    {
        those?.Add(0);
        those?.Move(those.Count - 1, 0);
        return $"G({Shown(those)})";
    }

    internal static object? Same(object? one) =>
        one;

    internal static string Shown(object? one) =>
        one switch
        {
            null => "null",
            string text => text,
            Person => "person",
            DictionaryEntry { Value: var value } => $"D({Shown(value)})",
            KeyValuePair<int, object?> { Value: var value } => $"D({Shown(value)})",
            IEnumerable those => $"[{string.Join(' ', those.Cast<object?>().Select(Shown))}]",
            _ => one.ToString()!
        };

    /// <summary>
    /// What an expression should yield now
    /// </summary>
    /// <param name="Text">What it shows</param>
    /// <param name="Same">Equal to that of before if somebody who is given it is given the same</param>
    /// <param name="Inside">Equal to that of before if no collection announced a change which the lambda got to on the way there, for a method</param>
    readonly record struct Value(string Text, string Same, bool IsNull = false, string Inside = "")
    {
        internal string All =>
            $"{Same}|{Inside}";
    }

    /// <summary>
    /// What a lambda should have made for one element
    /// </summary>
    sealed class Model
    {
        /// <summary>
        /// Whether the last reading threw, after which all that was made is still there
        /// </summary>
        internal bool IsFaulted;

        internal readonly Dictionary<string, (string Same, string Text, int Number)> Things = [];
        readonly HashSet<string> met = [];

        internal int Made;

        /// <summary>
        /// How many that were at the last look
        /// </summary>
        internal int MadeBefore;

        internal object Element = null!;

        /// <summary>
        /// How many the last reading didn't get to because something threw, and which are made from something that is another by now, or may be: each of those may be gone, and any other is still there
        /// </summary>
        internal int Unreached =>
            IsFaulted ? Things.Count(one => !met.Contains(one.Key) && IsOutdated(one.Value.Same)) : 0;

        /// <summary>
        /// Whether something was made from a thing which is another by now, or may be: the text which a method makes of a thing doesn't say which it was, and what needn't be disposed of is another whenever the lambda is read
        /// </summary>
        bool IsOutdated(string same) =>
            same.Contains("P(", StringComparison.Ordinal) || same.Contains('[') || same.StartsWith("True", StringComparison.Ordinal) || same.StartsWith("False", StringComparison.Ordinal) ||
            same.Contains("F(", StringComparison.Ordinal) && same.Contains("T(", StringComparison.Ordinal) || Things.Any(other => same.Contains($"{other.Key}#", StringComparison.Ordinal) && (!same.Contains($"{other.Key}#{other.Value.Number}", StringComparison.Ordinal) || IsOutdated(other.Value.Same)));

        internal Value Thing(string place, string same, string inside, Func<string> text)
        {
            met.Add(place);
            if (!Things.TryGetValue(place, out var thing) || thing.Same != same)
                Things[place] = thing = (same, text(), ++Made);
            return new(thing.Text, $"{place}#{thing.Number}", false, inside);
        }

        internal string Read(Func<Model, Value> way)
        {
            met.Clear();
            string read;
            try
            {
                read = way(this).Text;
                IsFaulted = false;
            }
            catch (InvalidOperationException)
            {
                IsFaulted = true;
                return "fault";
            }
            return read;
        }
    }

    /// <summary>
    /// Who is given an expression
    /// </summary>
    enum Receiver
    {
        Constructor,
        Method
    }

    /// <summary>
    /// Puts one lambda and its model together
    /// </summary>
    sealed class Maker(Random random, Type of, Expression element, Captured captured, IObservableCollectionQuery<int> queried, bool isWithinQuery, string? only)
    {
        readonly Expression held = Expression.Constant(captured);
        internal readonly SortedSet<string> Kinds = new(StringComparer.Ordinal);

        /// <summary>
        /// How many queries it makes, each of which tells by itself when something changes in the list they are of
        /// </summary>
        internal int Queries;

        /// <summary>
        /// Whether one of them goes by the age of the element, so that another age is heard twice: from the element and from the query
        /// </summary>
        internal bool IsOfAge;

        /// <summary>
        /// Whether it gets to the query of an element, which announces a change right after the collection it is over
        /// </summary>
        internal bool IsOfActive;

        /// <summary>
        /// Whether it gets to something captured by its own name and by that of a conversion, so that this is heard twice
        /// </summary>
        internal bool HasTwoNames;

        int places;

        /// <summary>
        /// How many things were put in which nobody has to dispose of
        /// </summary>
        int made;

        /// <summary>
        /// Whether something is made at each reading which only a new reading could tell from the one before, so that how often things are made says nothing
        /// </summary>
        internal bool IsFresh;

        /// <summary>
        /// Whether something shows what was in a collection when it was made, though that isn't followed, so that it matters when it is made
        /// </summary>
        internal bool IsDated;

        static Expression Any(Expression one) =>
            one.Type == typeof(object) ? one : Expression.Convert(one, typeof(object));

        static MethodInfo Method(string name) =>
            typeof(RandomMakings).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

        static Expression New(Type type, params Expression[] given) =>
            Expression.New(type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single(one => one.GetParameters().Length == given.Length), given);

        void Note(string kind) =>
            Kinds.Add(kind);

        static Value Of(Items? those, bool isFollowed) =>
            those is null ? new("null", "null", true) : new(Shown(those), isFollowed ? $"c{those.Number}.{those.Version}" : $"c{those.Number}", false, $"{those.Number}.{those.Version}");

        internal (Expression Way, Func<Model, Value> Model) Any(int depth, Receiver receiver, bool isWithinThing, bool isPlain)
        {
            if (depth == 0 || random.Next(6) == 0)
                return Leaf(receiver, isWithinThing, isPlain);
            (Expression Way, Func<Model, Value> Model) next(Receiver to, bool within, bool plain) =>
                Any(depth - 1, to, within, plain);
            switch (only is "hands on" && random.Next(17) == 0 ? -1 : random.Next(21))
            {
                case 0:
                {
                    ++made;
                    var (one, model) = next(Receiver.Constructor, isWithinThing, isPlain);
                    return (Any(New(typeof(Plain), one)), read => model(read) is var value ? new($"P({value.Text})", $"P({value.Same})", false, value.Inside) : default);
                }
                case 1 or 2:
                {
                    var place = $"t{places++}";
                    var ((one, first), (other, second)) = (next(Receiver.Constructor, true, true), next(Receiver.Constructor, true, true));
                    Note("a thing");
                    return (Any(New(typeof(Thing), one, other)), read => (first(read), second(read)) is var (x, y) ? read.Thing(place, $"{x.Same},{y.Same}", $"{x.Inside},{y.Inside}", () => $"T({x.Text},{y.Text})") : default);
                }
                case 3:
                {
                    ++made;
                    var (one, model) = next(Receiver.Constructor, isWithinThing, isPlain);
                    var isInitialized = random.Next(2) == 0;
                    Note(isInitialized ? "a structure initialized" : "a structure");
                    return (Any(isInitialized ? Expression.MemberInit(Expression.New(typeof(Struct)), Expression.Bind(typeof(Struct).GetProperty(nameof(Struct.One))!, one)) : New(typeof(Struct), one)), read => model(read) is var value ? new($"S({value.Text})", $"S({value.Same})", false, value.Inside) : default);
                }
                case 4 or 5:
                {
                    var least = random.Next(3);
                    var (test, isMet) = Test(least);
                    var before = made;
                    var ((one, first), (other, second)) = (next(receiver, isWithinThing, isPlain), next(receiver, isWithinThing, isPlain));
                    Note("a condition");
                    var isAnyMade = made > before;
                    return (Expression.Condition(test, one, other), read => isMet(read) ? By(first(read), 1, isAnyMade) : By(second(read), 2, isAnyMade));
                }
                case 6:
                {
                    var before = made;
                    var (other, second) = next(receiver, isWithinThing, isPlain);
                    Note("??");
                    if (random.Next(2) == 0)
                    {
                        var isFirst = random.Next(2) == 0;
                        var converted = Expression.Parameter(typeof(Items));
                        HasTwoNames = true;
                        var isOtherMade = made > before;
                        return (Expression.Coalesce(Expression.Field(held, isFirst ? nameof(Captured.A) : nameof(Captured.B)), other, Expression.Lambda(Any(converted), converted)), read => Of(isFirst ? captured.A : captured.B, true) is { IsNull: false } value ? By(value, 1, isOtherMade) : By(second(read), 2, isOtherMade));
                    }
                    var (one, first) = next(receiver, isWithinThing, isPlain);
                    var isAnyMade = made > before;
                    return (Expression.Coalesce(one, other), read => first(read) is { IsNull: false } value ? By(value, 1, isAnyMade) : By(second(read), 2, isAnyMade));
                }
                case 7:
                {
                    ++made;
                    var ((one, first), (other, second)) = (next(receiver, isWithinThing, isPlain), next(receiver, isWithinThing, isPlain));
                    var isList = random.Next(2) == 0;
                    Note(isList ? "a list" : "an array");
                    return (Any(isList ? Expression.ListInit(Expression.New(typeof(List<object>)), one, other) : Expression.NewArrayInit(typeof(object), one, other)), read => (first(read), second(read)) is var (x, y) ? new($"[{x.Text} {y.Text}]", $"[{x.Same},{y.Same}]", false, $"{x.Inside},{y.Inside}") : default);
                }
                case 8:
                {
                    ++made;
                    var (one, model) = next(Receiver.Constructor, isWithinThing, isPlain);
                    Note("an object initialized");
                    return (Any(Expression.MemberInit(Expression.New(typeof(Plain)), Expression.Bind(typeof(Plain).GetProperty(nameof(Plain.One))!, one))), read => model(read) is var value ? new($"P({value.Text})", $"P({value.Same})", false, value.Inside) : default);
                }
                case 9 or 10:
                {
                    var place = $"m{places++}";
                    var ((one, first), (other, second)) = (next(Receiver.Method, true, true), next(Receiver.Method, true, true));
                    Note("a marked method");
                    return (Expression.Call(Method(nameof(Marked)), one, other), read => (first(read), second(read)) is var (x, y) ? read.Thing(place, $"{x.All},{y.All}", $"{x.Inside},{y.Inside}", () => $"T({x.Text},{y.Text})") : default);
                }
                case 11:
                {
                    var ((one, first), (other, second)) = (next(Receiver.Method, false, false), next(Receiver.Method, false, false));
                    Note("a method");
                    IsFresh = true;
                    return (Expression.Call(Method(nameof(Told)), one, other), read => (first(read), second(read)) is var (x, y) ? new($"M({x.Text},{y.Text})", $"M({x.Text},{y.Text})") : default);
                }
                case 12:
                {
                    var (one, first) = next(Receiver.Constructor, false, false);
                    var taken = Expression.Parameter(typeof(object));
                    IsFresh = true;
                    Note("a lambda invoked");
                    if (random.Next(2) == 0)
                        return (Expression.Invoke(Expression.Lambda(Any(New(typeof(Plain), taken)), taken), one), read => first(read) is var value ? new($"P({value.Text})", $"P({value.Same})", false, value.Inside) : default);
                    var place = $"t{places++}";
                    var (other, second) = next(Receiver.Constructor, true, true);
                    return (Expression.Invoke(Expression.Lambda(Any(New(typeof(Thing), taken, other)), taken), one), read => (first(read), second(read)) is var (x, y) ? read.Thing(place, $"{x.Same},{y.Same}", $"{x.Inside},{y.Inside}", () => $"T({x.Text},{y.Text})") : default);
                }
                case 13 when of == typeof(Person):
                    return Changing();
                case 14:
                {
                    var (one, first) = next(receiver, isWithinThing, isPlain);
                    Note("as");
                    return (Expression.TypeAs(Expression.Convert(one, typeof(object)), typeof(object)), first);
                }
                case 16:
                {
                    ++made;
                    var (one, model) = next(Receiver.Constructor, isWithinThing, isPlain);
                    Note("a structure of .NET");
                    return (Any(random.Next(2) == 0 ? New(typeof(DictionaryEntry), Expression.Constant(1, typeof(object)), one) : New(typeof(KeyValuePair<int, object?>), Expression.Constant(1), one)), read => model(read) is var value ? new($"D({value.Text})", $"D({value.Same})", false, value.Inside) : default);
                }
                case 17:
                {
                    var place = $"t{places++}";
                    var ((one, first), (other, second)) = (next(Receiver.Constructor, true, true), next(Receiver.Constructor, true, true));
                    Note("a thing handed back");
                    return (Expression.Call(Method(nameof(HandedBack)), Any(New(typeof(Thing), one, other))), read => (first(read), second(read)) is var (x, y) ? read.Thing(place, $"{x.Same},{y.Same}", $"{x.Inside},{y.Inside}", () => $"T({x.Text},{y.Text})") : default);
                }
                case 18 when !isWithinQuery:
                {
                    var (one, first) = next(Receiver.Method, false, false);
                    Note("a method which throws");
                    return (Expression.Call(Method(nameof(Failing)), one, of == typeof(Person) ? Expression.Property(element, nameof(Person.Age)) : Expression.Property(element, nameof(Items.Count))), read => first(read) is var value && (read.Element is Person { Age: var age } ? age : ((Items)read.Element).Count) > 2 ? throw new InvalidOperationException() : new($"F({value.Text})", $"F({value.Text})", false, value.Inside));
                }
                case 19:
                {
                    var isOfPerson = of == typeof(Person) && random.Next(2) == 0;
                    IsFresh = true;
                    Note("a method which changes what it is given");
                    return (Expression.Call(Method(nameof(Grown)), Expression.Call(Method(nameof(Copied)), isOfPerson ? Expression.Property(element, nameof(Person.Items)) : Expression.Field(held, nameof(Captured.A)))), read => (isOfPerson ? ((Person)read.Element).Items : captured.A) is var those && (those is null ? "G(null)" : $"G([{string.Join(' ', those.Prepend(0))}])") is var text ? new(text, text, false, Of(those, true).Inside) : default);
                }
                case 20 when receiver is Receiver.Method || isWithinThing && isPlain && !isWithinQuery:
                {
                    var isOfPerson = of == typeof(Person) && random.Next(2) == 0;
                    Note(isOfPerson ? "a query of the element" : "a static field");
                    IsDated |= receiver is Receiver.Constructor;
                    IsOfActive |= isOfPerson;
                    return (Any(isOfPerson ? Expression.Property(element, nameof(Person.Active)) : Expression.Field(null, typeof(RandomMakings), nameof(OfAll))), read => Of(isOfPerson ? ((Person)read.Element).Items : OfAll, receiver is Receiver.Method) is var value ? value with { Same = $"q{value.Same}", Inside = $"q{value.Inside}" } : default);
                }
                case 20:
                    Note("an entry of an array");
                    return (Any(random.Next(2) == 0 ? Expression.ArrayIndex(Expression.Field(held, nameof(Captured.Row)), Expression.Constant(0)) : Expression.ArrayAccess(Expression.Field(held, nameof(Captured.Row)), Expression.Constant(0))), _ => Of(captured.Row[0], true));
                case -1 when receiver is Receiver.Method:
                {
                    var isFirst = random.Next(2) == 0;
                    HasTwoNames = true;
                    Note("a captured one handed on");
                    return (Expression.Call(Method(nameof(Same)), Expression.Field(held, isFirst ? nameof(Captured.A) : nameof(Captured.B))), _ => Of(isFirst ? captured.A : captured.B, true));
                }
                default:
                    return Leaf(receiver, isWithinThing, isPlain);
            }
        }

        /// <summary>
        /// Where something may be made on one of the ways, it counts which was taken
        /// </summary>
        static Value By(Value value, int way, bool isAnyMade) =>
            isAnyMade ? value with { Same = $"{way}?{value.Same}" } : value;

        /// <summary>
        /// Something whose maker changes what is made for it
        /// </summary>
        (Expression, Func<Model, Value>) Changing()
        {
            Note("a builder changed");
            var place = $"w{places++}";
            Expression builder = Expression.New(typeof(StringBuilder));
            Func<Model, bool> isMade = _ => true;
            switch (random.Next(4))
            {
                case 0:
                    var (test, isMet) = Test(random.Next(2));
                    (builder, isMade) = (Expression.Condition(test, builder, Expression.Constant(null, typeof(StringBuilder))), isMet);
                    break;
                case 1:
                    builder = Expression.Coalesce(Expression.Constant(null, typeof(StringBuilder)), builder);
                    break;
                case 2:
                    IsFresh = true;
                    builder = Expression.Convert(Expression.Property(Expression.MemberInit(Expression.New(typeof(Plain)), Expression.Bind(typeof(Plain).GetProperty(nameof(Plain.One))!, builder)), nameof(Plain.One)), typeof(StringBuilder));
                    break;
            }
            var name = Expression.Property(element, nameof(Person.Name));
            return
            (
                random.Next(2) == 0 ? Any(New(typeof(Written), builder, name)) : Expression.Call(Method(nameof(MarkedWritten)), builder, name),
                read => (isMade(read), ((Person)read.Element).Name) is var (made, text) ? read.Thing(place, $"{made},{text}", "", () => $"T({(made ? "" : "-")}{text},null)") : default
            );
        }

        /// <param name="receiver">Who is given it</param>
        /// <param name="isWithinThing">Whether only objects lie between this and something which is kept, so that it is known when it is read again</param>
        /// <param name="isPlain">Whether nothing makes it anew in between</param>
        (Expression, Func<Model, Value>) Leaf(Receiver receiver, bool isWithinThing, bool isPlain)
        {
            var kind = random.Next(10);
            switch (kind)
            {
                case 0 or 1:
                    return (Any(Expression.Field(held, nameof(Captured.A))), _ => Of(captured.A, true));
                case 2:
                    return (Any(Expression.Field(held, nameof(Captured.B))), _ => Of(captured.B, true));
                case 3:
                    return (Expression.Field(held, nameof(Captured.C)), _ => Of(captured.C as Items, true));
                case 4 when of == typeof(Items):
                    Note("the element");
                    return (Any(element), read => Of((Items)read.Element, true));
                case 4:
                    return (Any(Expression.Property(element, nameof(Person.Name))), read => ((Person)read.Element).Name is var name ? new(name, name) : default);
                case 5 when of == typeof(Items):
                    return (Any(Expression.Property(element, nameof(Items.Count))), read => $"{((Items)read.Element).Count}" is var count ? new(count, count) : default);
                case 5:
                    return (Any(Expression.Property(element, nameof(Person.Age))), read => $"{((Person)read.Element).Age}" is var age ? new(age, age) : default);
                case 6 when of == typeof(Person) && (receiver is Receiver.Method || isWithinThing && isPlain):
                    Note("a collection of the element");
                    IsDated |= receiver is Receiver.Constructor;
                    return (Any(Expression.Property(element, nameof(Person.Items))), read => Of(((Person)read.Element).Items, receiver is Receiver.Method));
                case 7 when of == typeof(Person) && !isWithinQuery:
                {
                    Note("a conversion within ??");
                    var one = Expression.Parameter(typeof(Person));
                    return (Any(Expression.Coalesce(element, Expression.Constant("none"), Expression.Lambda(Expression.Convert(one, typeof(string)), one))), read => ((Person)read.Element).Title is var name ? new(name, name) : default);
                }
                case 8:
                {
                    Note("a query");
                    var place = ++Queries;
                    var isOfElement = of == typeof(Person) && random.Next(2) == 0;
                    IsOfAge |= isOfElement;
                    var least = random.Next(-1, 3);
                    var number = Expression.Parameter(typeof(int), "number");
                    var where = Expression.Call(Expression.Constant(queried), typeof(IObservableCollectionQuery<int>).GetMethod(nameof(IObservableCollectionQuery<int>.ObserveWhere), [typeof(Expression<Func<int, bool>>)])!, Expression.Quote(Expression.Lambda<Func<int, bool>>(Expression.GreaterThan(number, isOfElement ? Expression.Property(element, nameof(Person.Age)) : Expression.Constant(least)), number)));
                    return (Any(where), read => (isOfElement ? ((Person)read.Element).Age : least) is var above && Shown(queried.Where(one => one > above)) is var those ? new(those, $"q{place}:{those}") : default);
                }
                default:
                    return (Expression.Constant(null, typeof(object)), _ => new("null", "null", true));
            }
        }

        (Expression, Func<Model, bool>) Test(int least) =>
            of == typeof(Person)
                ? (Expression.GreaterThan(Expression.Property(element, nameof(Person.Age)), Expression.Constant(least)), read => ((Person)read.Element).Age > least)
                : (Expression.GreaterThan(Expression.Property(element, nameof(Items.Count)), Expression.Constant(least + 1)), read => ((Items)read.Element).Count > least + 1);
    }

    /// <summary>
    /// One lambda as it is observed: by a query of all, and by itself for the first element
    /// </summary>
    sealed record Way(Captured Captured, Func<Model, Value> Model, Func<int, object?> OfQuery, Func<object?> OfOne, Action End)
    {
        internal readonly Dictionary<object, Model> Models = new(ReferenceEqualityComparer.Instance);
        internal readonly Model OfFirst = new();
    }

    sealed class Trial(Random random, string? only)
    {
        readonly int depth = random.Next(1, 5);
        readonly bool hasName = random.Next(3) > 0;
        readonly bool isOfItems = random.Next(4) == 0;
        readonly bool isWithinQuery = random.Next(6) == 0;
        readonly int tree = random.Next();
        object first = null!;
        bool isFresh;
        Items numbers = null!;
        int queries;
        bool isOfAge;
        bool isOfActive;
        bool hasTwoNames;

        /// <summary>
        /// Whether a variable was another only for a while, so that a branch may have been got to in between, and what was made there stays
        /// </summary>
        bool wasAnother;
        IObservableCollectionQuery<int> queried = null!;
        int madeBefore;
        readonly ObservableCollection<Items> items = [];
        readonly ObservableCollection<Person> people = [];
        string log = "";

        internal string Kinds { get; private set; } = "";
        internal string Lambda { get; private set; } = "";
        internal List<Way> Ways { get; } = [];

        IReadOnlyList<object> Elements =>
            isOfItems ? items : people;

        internal void Observe()
        {
            if (isOfItems)
            {
                items.Add(new(1));
                items.Add(new(1, 2));
                first = items[0];
                Observe(items);
            }
            else
            {
                people.Add(new());
                people.Add(new() { Age = 0 });
                first = people[0];
                Observe(people);
            }
        }

        void Observe<T>(ObservableCollection<T> elements)
            where T : class
        {
            var observer = New(out var expressions);
            var all = observer.ObserveReadOnlyList<T>(elements);
            numbers = new(1);
            queried = observer.ObserveReadOnlyList<int>(numbers);
            var others = observer.ObserveReadOnlyList<string>(new ObservableCollection<string> { "one" });
            for (var i = 0; i < 3; ++i)
            {
                var captured = new Captured { A = new(i), B = new(10 + i), C = null, Row = [new(30 + i)] };
                if (i == 1)
                    captured.B = captured.A;
                captured.C = i == 2 ? captured.A : new Items(20 + i);
                var element = Expression.Parameter(typeof(T), "e");
                var maker = new Maker(new(tree), typeof(T), element, captured, queried, isWithinQuery, only);
                var (body, model) = maker.Any(depth, Receiver.Constructor, false, false);
                if (maker.IsDated && (maker.IsFresh || maker.HasTwoNames))
                    throw new NotSupportedException();
                if (maker.IsDated)
                    (captured.B, captured.C) = (new(10 + i), new Items(20 + i));
                var inner = model;
                if (hasName)
                {
                    var name = Expression.Convert(isOfItems ? Expression.Property(element, nameof(Items.Count)) : Expression.Property(element, nameof(Person.Name)), typeof(object));
                    body = Expression.Convert(Expression.New(typeof(Pair).GetConstructors()[0], name, body), typeof(object));
                    model = read => new($"{(read.Element is Person { Name: var called } ? called : $"{((Items)read.Element).Count}")}:{inner(read).Text}", "");
                }
                (queries, isOfActive, isOfAge, hasTwoNames) = (maker.Queries, maker.IsOfActive, maker.IsOfAge, maker.HasTwoNames);
                var kinds = maker.Kinds;
                if (isWithinQuery)
                {
                    kinds.Add("a lambda within a lambda");
                    var one = Expression.Parameter(typeof(string), "one");
                    var select = typeof(IObservableCollectionQuery<string>).GetMethods().Single(method => method.Name == nameof(IObservableCollectionQuery<string>.ObserveSelect) && method.GetParameters().Length == 1).MakeGenericMethod(typeof(object));
                    body = Expression.Convert(Expression.Call(Expression.Constant(others), select, Expression.Quote(Expression.Lambda<Func<string, object?>>(body, one))), typeof(object));
                    var whole = model;
                    model = read => new($"[{whole(read).Text}]", "");
                }
                if (isOfItems)
                    kinds.Add("elements which are collections");
                Kinds = string.Join(" + ", kinds);
                isFresh |= maker.IsFresh || isWithinQuery;
                var lambda = Expression.Lambda<Func<T, object?>>(body, element);
                Lambda = lambda.ToString().Replace($"value({typeof(Captured)})", "captured").Replace("Convert(", "(").Replace(", Object)", ")");
                var query = all.ObserveSelect(lambda);
                var alone = expressions.Observe(lambda, (T)first);
                Ways.Add(new(captured, model, index => query[index], () => alone.Evaluation is { Fault: { } fault } ? model is null || fault is InvalidOperationException { Message: "fails" } ? "fault" : throw fault : alone.Evaluation.Result, () =>
                {
                    query.Dispose();
                    alone.Dispose();
                }));
            }
        }

        static CollectionObserver New(out ExpressionObserver expressions)
        {
            expressions = new();
            return new();
        }

        internal string? Check((string Said, bool IsCounted) change)
        {
            log += $"{change.Said}; ";
            string? said = null;
            var (made, live, unreached) = (0, 0, 0);
            var isAnyDue = false;
            foreach (var way in Ways)
            {
                foreach (var gone in way.Models.Keys.Except(Elements, ReferenceEqualityComparer.Instance).ToArray())
                    way.Models.Remove(gone!);
                for (var i = 0; i <= Elements.Count; ++i)
                {
                    var element = i < Elements.Count ? Elements[i] : first;
                    if (i == Elements.Count || !way.Models.TryGetValue(element, out var model))
                        model = i == Elements.Count ? way.OfFirst : way.Models[element] = new();
                    model.Element = element;
                    var wanted = model.Read(way.Model);
                    isAnyDue |= model.Made > model.MadeBefore;
                    made += model.Made - model.MadeBefore;
                    model.MadeBefore = model.Made;
                    live += model.Things.Count;
                    unreached += model.Unreached;
                    var got = Shown(i < Elements.Count ? way.OfQuery(i) : way.OfOne());
                    if (got != wanted && (wanted != "fault" || got != "null"))
                        said ??= $"shows {got}, not {wanted}";
                }
            }
            var madeNow = Thing.All.Count - madeBefore;
            madeBefore = Thing.All.Count;
            if (Thing.All.Any(thing => thing.TimesDisposed > thing.HandedOut))
                said ??= "disposed of too often";
            if (Thing.All.Count(thing => !thing.HasEnded) is var alive && !isWithinQuery && (alive < live - unreached || alive > live && !wasAnother))
                said ??= $"{alive} live, not {live}";
            else if (alive == live)
                wasAnother = false;
            if (change.IsCounted && !isFresh && (!isAnyDue && madeNow > 0 || !isOfItems && !Ways.Any(way => ReferenceEquals(way.Captured.A, way.Captured.B) || ReferenceEquals(way.Captured.A, way.Captured.C) || ReferenceEquals(way.Captured.B, way.Captured.C)) && madeNow != made))
                said ??= $"made {madeNow}, not {made}: {string.Join(" and ", Thing.All.TakeLast(Math.Min(madeNow, 4)))}, where the elements are {string.Join(" and ", Elements.Append(first).Select(one => one is Person { Name: var name, Age: var age } ? $"{name} {age}" : Shown(one)))}";
            return said is null ? null : $"{said}, after {log}";
        }

        /// <summary>
        /// Whether how often things were made says nothing: a variable was another only for a while, or two hold one collection, or did, or two queries are of one list, or one goes by the age of the element, which is heard twice
        /// </summary>
        internal bool IsUncounted { get; private set; }

        /// <summary>
        /// Whether a collection changed while it wasn't the one which is captured, so that some elements only learn of that when they are read again for another reason
        /// </summary>
        internal bool IsBehind { get; private set; }

        internal string Change(int step)
        {
            IsUncounted = false;
            var captured = Ways[random.Next(Ways.Count)].Captured;
            var isHeardTwice = hasTwoNames || captured != Ways[0].Captured;
            var index = random.Next(Elements.Count + 1);
            var element = index < Elements.Count ? Elements[index] : first;
            switch (random.Next(15))
            {
                case 0:
                    IsUncounted = isHeardTwice;
                    captured.A?.Add(step);
                    return "A gets one";
                case 1:
                    IsUncounted = isHeardTwice;
                    captured.B?.Add(step);
                    return "B gets one";
                case 2:
                    IsUncounted = isHeardTwice;
                    (captured.C as Items)?.Add(step);
                    return "C gets one";
                case 3 or 4 when element is Items those:
                    those.Add(step);
                    return "an element gets one";
                case 3:
                    ((Person)element).Name = $"n{step}";
                    return "a name";
                case 4:
                    IsUncounted = isOfAge;
                    ((Person)element).Age = random.Next(4);
                    return $"an age, {((Person)element).Age}";
                case 5 when element is Person person:
                    IsUncounted = isOfActive;
                    person.Items.Add(step);
                    return "a collection of an element gets one";
                case 6 or 7 when hasName && !isWithinQuery:
                {
                    var before = captured.A;
                    IsUncounted = before is not null && (ReferenceEquals(before, captured.B) || ReferenceEquals(before, captured.C));
                    captured.A = random.Next(3) == 0 ? null : new(100 + step);
                    if (before is not null && Elements.Count > 0 && random.Next(2) == 0 && !Kinds.Contains("a method which throws", StringComparison.Ordinal))
                    {
                        IsUncounted = IsBehind = wasAnother = true;
                        Tell(Elements[^1], step);
                        before.Add(step);
                        captured.A = before;
                        foreach (var one in Elements.Append(first).Distinct().Reverse().ToArray())
                            Tell(one, step + 1);
                        return "A is another, one is told, and is what it was, all are told";
                    }
                    foreach (var one in Elements.Append(first).Distinct().ToArray())
                        Tell(one, step);
                    return "A is another, all are told";
                }
                case 8 when isOfItems:
                    items.Add(new(step));
                    return "another element";
                case 8:
                    people.Add(new() { Age = random.Next(3), Name = $"s{step}" });
                    return "another element";
                case 9 when Elements.Count > 0:
                    if (isOfItems)
                        items.RemoveAt(random.Next(items.Count));
                    else
                        people.RemoveAt(random.Next(people.Count));
                    return "an element leaves";
                case 10 when element is Person person:
                    person.Say(random.Next(2) == 0 ? null : "");
                    return "all is announced";
                case 11 when element is Person person:
                    person.Rename($"q{step}", random.Next(2) == 0 ? null : "");
                    return "another name, all is announced";
                case 13:
                    IsUncounted = isHeardTwice;
                    captured.Row[0].Add(step);
                    return "an entry of an array gets one";
                case 14:
                    IsUncounted = isHeardTwice;
                    OfAll.Add(step);
                    return "a static one gets one";
                case 12:
                    IsUncounted = queries > 1;
                    numbers.Add(step);
                    return "what is queried gets one";
                default:
                    return "nothing";
            }
        }

        /// <summary>
        /// Tells one element of something, and has the models of it read at once, since more may be told before the next look
        /// </summary>
        void Tell(object element, int step)
        {
            if (element is Person person)
                person.Name = $"{person.Name}'{step}";
            else
                ((Items)element).Add(step);
            foreach (var way in Ways)
            {
                if (ReferenceEquals(element, first))
                    way.OfFirst.Read(way.Model);
                if (way.Models.TryGetValue(element, out var model))
                    model.Read(way.Model);
            }
        }

        internal string? End()
        {
            foreach (var way in Ways)
                way.End();
            queried.Dispose();
            foreach (var query in Person.Queries)
                query.Dispose();
            Person.Queries.Clear();
            return
                Thing.All.Count(thing => thing.TimesDisposed != thing.HandedOut) is > 0 and var wrong ? $"{wrong} not disposed of as often as handed out at the end, after {log}" :
                Items.All.Exists(one => one.Handlers > 0) || people.Any(one => one.IsHeard) || first is Person { IsHeard: true } ? $"still heard at the end, after {log}" :
                null;
        }
    }
}
