namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Queries put together at random over things to be disposed of which equal each other, with a check after every change of whether all which are shown are still there, are what they should be, and were told if they are others
/// </summary>
static class RandomEquals
{
    internal static int Run(int firstSeed, int seeds)
    {
        var bad = 0;
        var looks = 0L;
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            var world = new World(new(seed));
            var wrong = world.Run();
            looks += world.Looks;
            if (wrong is not null && ++bad <= 8)
                Console.WriteLine($"seed {seed}: {wrong}");
        }
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks");
        return bad == 0 ? 0 : 1;
    }

    sealed class Tag :
        IComparable<Tag>,
        IDisposable
    {
        internal Tag(List<Tag> made, int number)
        {
            Number = number;
            made.Add(this);
        }

        public int Number { get; }

        internal int TimesDisposed { get; private set; }

        public int CompareTo(Tag? other) =>
            Number.CompareTo(other?.Number);

        public void Dispose() =>
            ++TimesDisposed;

        public override bool Equals(object? obj) =>
            obj is Tag { Number: var number } && number == Number;

        public override int GetHashCode() =>
            Number;
    }

    sealed class Frame(Tag? tag, int width) :
        IDisposable
    {
        internal Tag? Tag =>
            tag;

        internal int TimesDisposed { get; private set; }

        internal int Width =>
            width;

        public void Dispose() =>
            ++TimesDisposed;
    }

    /// <summary>
    /// A query, with what it shows by now and what a plain computation yields
    /// </summary>
    sealed class Watched(string name, IDisposable query, Func<IEnumerable<Tag?>> shown, Func<IEnumerable<int>> wanted)
    {
        internal Tag?[] Before = [.. shown()];
        internal bool IsTold;

        internal string Name =>
            name;

        internal IDisposable Query =>
            query;

        internal Tag?[] Shown =>
            [.. shown()];

        internal IEnumerable<int> Wanted =>
            wanted();
    }

    sealed class World
    {
        internal World(Random random)
        {
            this.random = random;
            for (var i = random.Next(1, 5); i > 0; --i)
                runners.Add(New());
            all = observer.ObserveReadOnlyList(runners);
            alone = observer.ObserveReadOnlyList<int>([0]);
            tags = random.Next(3) switch
            {
                0 => all.ObserveSelect(one => new Tag(made, one.Minutes / 2)),
                1 => all.ObserveSelect(one => one.Minutes % 2 == 0 ? Marked(one.Minutes / 2) : MarkedToo(one.Minutes / 2)),
                _ => all.ObserveSelect(one => one.Name == "a" ? new Tag(made, one.Minutes / 2) : Marked(one.Minutes / 2))
            };
            first = tags.ObserveFirstOrDefault();
            Watch("all", tags, Numbers);
            Watch("the first", first, FirstOne);
            for (var i = 0; i < 6; ++i)
                Add(random.Next(14));
        }

        readonly IObservableCollectionQuery<Runner> all;
        readonly IObservableCollectionQuery<int> alone;
        readonly IObservableScalarQuery<Tag?> first;
        readonly List<Tag> made = [];
        readonly CollectionObserver observer = new();
        readonly Random random;
        readonly ObservableRangeCollection<Runner> runners = [];
        readonly IObservableCollectionQuery<Tag> tags;
        readonly List<IDisposable> under = [];
        readonly List<Watched> watched = [];

        internal long Looks { get; private set; }

        void Add(int which)
        {
            switch (which)
            {
                case 0:
                    Watch("the last", tags.ObserveLastOrDefault(), () => Numbers().TakeLast(1));
                    break;
                case 1:
                    Watch("the greatest", all.ObserveMax(one => new Tag(made, one.Minutes / 2)), () => Numbers().OrderDescending().Take(1));
                    break;
                case 2:
                    var some = Under(tags.ObserveWhere(tag => tag.Number > 0));
                    Watch("some", some, () => Numbers().Where(number => number > 0));
                    Watch("the first of some", some.ObserveFirstOrDefault(), () => Numbers().Where(number => number > 0).Take(1));
                    break;
                case 3:
                    Watch("sorted", tags.ObserveOrderBy(tag => tag.Number), () => Numbers().Order());
                    break;
                case 4:
                    Watch("the first, read in a lambda", alone.ObserveSelect(_ => tags.ObserveFirstOrDefault().Evaluation.Result), FirstOne);
                    break;
                case 5:
                    Watch("the first, captured by a lambda", alone.ObserveSelect(_ => first.Evaluation.Result), FirstOne);
                    break;
                case 6:
                    Watch("frames", all.ObserveSelect(one => new Frame(one.Name == "a" ? Marked(one.Minutes / 2) : MarkedToo(one.Minutes / 2), one.Minutes / 3)), Numbers, frame => frame.Tag);
                    break;
                case 7:
                    Watch("frames of the first", alone.ObserveSelect(_ => new Frame(tags.ObserveFirstOrDefault().Evaluation.Result, 0)), FirstOne, frame => frame.Tag);
                    break;
                case 8:
                    Watch("arrays", all.ObserveSelectMany(one => one.Name == "a" ? new[] { Marked(one.Minutes / 2) } : new[] { MarkedToo(one.Minutes / 2), MarkedToo(1) }), () => runners.SelectMany(one => one.Name == "a" ? new[] { one.Minutes / 2 } : [one.Minutes / 2, 1]));
                    break;
                case 9:
                    Watch("queries", all.ObserveSelectMany(one => one.Name == "a" ? tags.ObserveTake(1) : tags.ObserveWhere(tag => tag.Number == one.Minutes / 2)), () => runners.SelectMany(one => one.Name == "a" ? Numbers().Take(1) : Numbers().Where(number => number == one.Minutes / 2)));
                    break;
                case 10:
                    var pairs = Under(all.ObserveSelect(one => new KeyValuePair<int, Tag>(one.Minutes / 3, new Tag(made, one.Minutes / 2))));
                    Watch("pairs", pairs, Numbers, pair => pair.Value);
                    Watch("the first pair", pairs.ObserveFirstOrDefault(), FirstOne, pair => pair.Value);
                    break;
                case 11:
                    var held = Under(all.ObserveSelect(one => new { one.Name, Held = new Tag(made, one.Minutes / 2) }));
                    Watch("what holds one", held, Numbers, one => one.Held);
                    Watch("the first which holds one", held.ObserveFirstOrDefault(), FirstOne, one => one?.Held);
                    break;
                case 12:
                    Watch("different ones", tags.ObserveDistinct(), () => Numbers().Distinct());
                    break;
                default:
                    var both = Under(Under(Under(all.ObserveWhere(one => one.Name == "a")).ObserveSelect(one => new Tag(made, one.Minutes / 2))).ObserveConcat(tags));
                    Watch("the first of both", both.ObserveFirstOrDefault(), () => runners.Where(one => one.Name == "a").Select(one => one.Minutes / 2).Concat(Numbers()).Take(1));
                    break;
            }
        }

        IEnumerable<int> FirstOne() =>
            Numbers().Take(1);

        [return: DisposeWhenDiscarded]
        Tag Marked(int number) =>
            new(made, number);

        [return: DisposeWhenDiscarded]
        Tag MarkedToo(int number) =>
            new(made, number);

        Runner New() =>
            new(random.Next(2) == 0 ? "a" : "b", random.Next(6));

        IEnumerable<int> Numbers() =>
            runners.Select(one => one.Minutes / 2);

        string Change()
        {
            switch (random.Next(7))
            {
                case 0:
                    runners.Insert(random.Next(runners.Count + 1), New());
                    return "one joins";
                case 1 when runners.Count > 0:
                    runners.RemoveAt(random.Next(runners.Count));
                    return "one leaves";
                case 2 when runners.Count > 0:
                    runners[random.Next(runners.Count)] = New();
                    return "one for another";
                case 3 when runners.Count > 1:
                    runners.Move(random.Next(runners.Count), random.Next(runners.Count));
                    return "one moves";
                case 4 when runners.Count > 0:
                    var renamed = runners[random.Next(runners.Count)];
                    renamed.Name = renamed.Name == "a" ? "b" : "a";
                    return "a name";
                case 5 when random.Next(8) == 0:
                    runners.Clear();
                    return "all leave";
                default:
                    if (runners.Count > 0)
                        runners[random.Next(runners.Count)].Minutes = random.Next(6);
                    return "minutes";
            }
        }

        string? Check()
        {
            foreach (var one in watched)
            {
                var shown = one.Shown;
                Looks += shown.Length;
                if (shown.Any(tag => tag is { TimesDisposed: > 0 }))
                    return $"{one.Name}: something is shown and was disposed of";
                if (!shown.Where(tag => tag is not null).Select(tag => tag!.Number).SequenceEqual(one.Wanted))
                    return $"{one.Name}: {string.Join(' ', shown.Select(tag => tag?.Number))} in place of {string.Join(' ', one.Wanted)}";
                if (!one.IsTold && !shown.SequenceEqual(one.Before, ReferenceEqualityComparer.Instance))
                    return $"{one.Name}: another one wasn't told";
                (one.Before, one.IsTold) = (shown, false);
            }
            return made.Any(tag => tag.TimesDisposed > 1) ? "something was disposed of twice" : null;
        }

        internal string? Run()
        {
            for (var i = 0; i < 25; ++i)
                if (Change() is var change && Check() is { } wrong)
                    return $"after {i + 1} steps, {change}: {wrong}";
            foreach (var one in watched)
                one.Query.Dispose();
            for (var i = under.Count - 1; i >= 0; --i)
                under[i].Dispose();
            alone.Dispose();
            all.Dispose();
            return made.Count(tag => tag.TimesDisposed != 1) is > 0 and var left ? $"in the end {left} weren't disposed of once" : observer.QueriesHeld > 0 ? $"in the end {observer.QueriesHeld} queries are held" : null;
        }

        IObservableCollectionQuery<T> Under<T>(IObservableCollectionQuery<T> query)
        {
            under.Add(query);
            return query;
        }

        void Watch(string name, IObservableCollectionQuery<Tag?> query, Func<IEnumerable<int>> wanted) =>
            Watch(name, query, wanted, static tag => tag);

        void Watch(string name, IObservableScalarQuery<Tag?> query, Func<IEnumerable<int>> wanted) =>
            Watch(name, query, wanted, static tag => tag);

        void Watch<T>(string name, IObservableCollectionQuery<T> query, Func<IEnumerable<int>> wanted, Func<T, Tag?> tag)
        {
            var one = new Watched(name, query, () => query.Select(tag), wanted);
            query.CollectionChanged += (_, _) => one.IsTold = true;
            watched.Add(one);
        }

        void Watch<T>(string name, IObservableScalarQuery<T> query, Func<IEnumerable<int>> wanted, Func<T, Tag?> tag)
        {
            var one = new Watched(name, query, () => [query.Evaluation.Result is { } result ? tag(result) : null], wanted);
            query.PropertyChanged += (_, _) => one.IsTold = true;
            watched.Add(one);
        }
    }
}
