namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Lambdas put together at random which make objects and queries and read other queries, with a check after every change of whose each thing is, whether it is still there, and whether what was read is what there is
/// </summary>
/// <remarks>
/// Some of what they capture changes without a word, so that elements read at different times got different things.
/// </remarks>
static class RandomBelongings
{
    static string Names(IEnumerable<IObservableGrouping<int, Runner>> groupings) =>
        string.Join(" ", groupings.Select(grouping => grouping.Key));

    internal static int Run(int firstSeed, int seeds)
    {
        var bad = 0;
        var changes = 0L;
        var looks = 0L;
        var stops = 0;
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
            if (new World(seed) is var world && world.Run() is var wrong)
            {
                changes += world.Changes;
                looks += world.Looks;
                stops += world.Stops;
                if (wrong is not null && ++bad <= 8)
                    Console.WriteLine($"seed {seed}: {wrong}");
            }
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {changes:N0} changes, {looks:N0} looks, {stops:N0} times with a screen which stopped");
        return bad == 0 ? 0 : 1;
    }

    sealed class Medal :
        IDisposable,
        INotifyPropertyChanged
    {
        internal Medal(List<Medal> made, string? kind)
        {
            Kind = kind;
            made.Add(this);
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        internal bool IsDisposed { get; private set; }

        public string? Kind { get; }

        public void Dispose() =>
            IsDisposed = true;
    }

    class Row(Runner runner, object?[] parts)
    {
        internal object?[] Parts =>
            parts;

        internal Runner Runner =>
            runner;
    }

    sealed class MadeRow(Runner runner, object?[] parts) :
        Row(runner, parts),
        IDisposable
    {
        internal bool IsDisposed { get; private set; }

        public void Dispose() =>
            IsDisposed = true;
    }

    /// <summary>
    /// Runs what was posted when the soak says so
    /// </summary>
    sealed class Screen :
        SynchronizationContext
    {
        readonly Queue<Action> posted = new();

        internal bool IsEmpty =>
            posted.Count == 0;

        public override void Post(SendOrPostCallback d, object? state) =>
            posted.Enqueue(() => d(state));

        /// <summary>
        /// Has it do nothing more, as where a window was closed
        /// </summary>
        internal bool IsStopped { get; set; }

        internal void Run(int most = int.MaxValue)
        {
            while (!IsStopped && most-- > 0 && posted.TryDequeue(out var one))
                one();
        }
    }

    sealed class World
    {
        internal World(int seed)
        {
            random = new(seed);
            for (var i = random.Next(4); i >= 0; --i)
                crew.Add(New());
            for (var i = random.Next(4); i >= 0; --i)
                elements.Add(New());
            all = observer.ObserveReadOnlyList(crew);
            byMinutes = all.ObserveToLookup(runner => runner.Minutes);
            byName = all.ObserveToDictionary(runner => runner.Name!, runner => runner.Minutes);
            captain = New();
            them = observer.ObserveReadOnlyList(elements);
            themByHalf = them.ObserveToLookup(runner => runner.Minutes / 3);
            things =
            [
                runner => new Medal(made, null),
                runner => new Medal(made, kind),
                runner => new Medal(made, runner.Name),
                runner => new Medal(made, captain.Name),
                runner => all.ObserveTake(limit),
                runner => all.ObserveTake(captain.Minutes),
                runner => all.ObserveTake(runner.Minutes),
                runner => all.ObserveTake(limit).ObserveTake(runner.Minutes),
                runner => all.ObserveTake(limit).ObserveTake(captain.Minutes),
                runner => Copied(all.ObserveTake(limit), 0),
                runner => Copied(all.ObserveTake(runner.Minutes), 1),
                runner => Copied(all.ObserveTake(runner.Minutes).ObserveSelect(one => new Medal(made, one.Name)), 0),
                runner => Copied(all.ObserveTake(limit).ObserveSelect(one => new Medal(made, one.Name)), 1)
            ];
            readings =
            [
                runner => new Medal(made, captain.Name).Kind,
                runner => new Medal(made, runner.Name).Kind,
                runner => byName.Values.Sum(),
                runner => string.Join(" ", byName.Keys),
                runner => byName.Count,
                runner => byName.ContainsKey(runner.Name!),
                runner => string.Join(" ", byName),
                runner => byMinutes.Keys.Contains(runner.Minutes),
                runner => byMinutes.Values.Count(),
                runner => Names(byMinutes),
                runner => byMinutes.ContainsKey(captain.Minutes),
                runner => all.Last().Name,
                runner => all.Count,
                runner => all.ObserveTake(captain.Minutes).ObserveCount().Evaluation.Result,
                runner => all.ObserveTake(captain.Minutes).Count
            ];
            held = observer.QueriesHeld;
        }

        readonly IObservableCollectionQuery<Runner> all;
        readonly IObservableLookupQuery<int, Runner> byMinutes;
        readonly IObservableDictionaryQuery<string, int> byName;
        readonly Runner captain;
        readonly ObservableRangeCollection<Runner> crew = [];
        readonly ObservableRangeCollection<Runner> elements = [];
        readonly int held;
        string kind = "tin";
        int limit = 2;
        readonly List<Medal> made = [];
        readonly CollectionObserver observer = new();
        readonly List<int> plain = [1];
        readonly List<(IObservableCollectionQuery<Medal> Copy, IObservableCollectionQuery<Medal> Page)> pages = [];
        readonly List<IDisposable> plains = [];
        readonly Random random;
        readonly Expression<Func<Runner, object?>>[] readings;
        readonly Dictionary<object, int> copied = new(ReferenceEqualityComparer.Instance);
        readonly Screen[] screens = [new(), new()];
        readonly List<(IObservableCollectionQuery<Row> Query, IObservableCollectionQuery<Row>? Shown, Func<IEnumerable<Runner>> Those, Func<Runner, object?>[] Wanted, int Readings)> rows = [];
        readonly IObservableCollectionQuery<Runner> them;
        readonly IObservableLookupQuery<int, Runner> themByHalf;
        readonly Expression<Func<Runner, object?>>[] things;

        internal int Changes { get; private set; }

        internal long Looks { get; private set; }

        internal int Stops { get; private set; }

        void Add(IObservableCollectionQuery<Row> query, Func<IEnumerable<Runner>> those, Func<Runner, object?>[] wanted, int readings) =>
            rows.Add((query, random.Next(2) == 0 ? query.ObserveUsingSynchronizationContextEventually(screens[random.Next(2)]) : null, those, wanted, readings));

        void Change()
        {
            ++Changes;
            var list = random.Next(2) == 0 ? crew : elements;
            switch (random.Next(12))
            {
                case 0:
                    limit = random.Next(5);
                    break;
                case 1:
                    kind = $"kind {random.Next(3)}";
                    break;
                case 2:
                    captain.Minutes = random.Next(4);
                    break;
                case 3:
                    captain.Name = $"{random.Next(3)}";
                    break;
                case 4 or 5:
                    list.Insert(random.Next(list.Count + 1), New());
                    break;
                case 6 when list.Count > 1:
                    list.RemoveAt(random.Next(list.Count));
                    break;
                case 7 or 8:
                    list.Move(random.Next(list.Count), random.Next(list.Count));
                    break;
                case 9:
                    list[random.Next(list.Count)] = New();
                    break;
                case 10:
                    list[random.Next(list.Count)].Name = $"{random.Next(6)}";
                    break;
                default:
                    list[random.Next(list.Count)].Minutes = random.Next(6);
                    break;
            }
        }

        [return: DisposeWhenDiscarded]
        IObservableCollectionQuery<T> Copied<T>(IObservableCollectionQuery<T> those, int which)
        {
            var copy = those.ObserveUsingSynchronizationContextEventually(screens[which]);
            copied.Add(copy, which);
            return copy;
        }

        string? Check()
        {
            foreach (var (_, copy, _, _, _) in rows)
                if (copy is not null && copy.Any(row => row is MadeRow { IsDisposed: true } || row.Parts.Any(part => part is Medal { IsDisposed: true })))
                    return "something is on the screen and was disposed of";
                else if (copy is not null && copy.Any(row => row.Parts.OfType<IObservableCollectionQuery<Medal>>().Any(some => some.Any(medal => medal.IsDisposed))))
                    return "something which a copy on the screen shows was disposed of";
                else if (copy is not null && copy.Any(row => row.Parts.OfType<IObservableQuery>().Any(one => one.IsDisposed && copied.ContainsKey(one))))
                    return "a copy is on the screen and was disposed of";
            var isCaughtUp = screens.All(screen => screen.IsEmpty);
            var shown = new HashSet<Medal>(ReferenceEqualityComparer.Instance);
            foreach (var (query, copy, those, wanted, _) in rows)
            {
                if (query.OperationFault is { } fault)
                    return $"a fault: {fault}";
                if (!query.Select(row => row.Runner).SequenceEqual(those()))
                    return "other elements";
                if (query.Any(row => row is MadeRow { IsDisposed: true }))
                    return "a row is shown and was disposed of";
                if (isCaughtUp && copy is not null && !copy.SequenceEqual(query))
                    return "the screen shows something else";
                foreach (var row in query)
                    for (var i = 0; i < row.Parts.Length; ++i)
                    {
                        ++Looks;
                        switch (row.Parts[i])
                        {
                            case Medal { IsDisposed: true }:
                                return $"part {i} is shown and was disposed of";
                            case Medal medal when !shown.Add(medal):
                                return $"part {i} is shown twice";
                            case IObservableCollectionQuery<Runner> { IsDisposed: true }:
                                return $"query {i} is shown and was disposed of";
                            case IObservableCollectionQuery<Runner> some when (isCaughtUp || !copied.ContainsKey(some)) && !some.SequenceEqual(crew.Take(some.Count)):
                                return $"query {i} shows something else";
                            case IObservableCollectionQuery<Medal> { IsDisposed: true }:
                                return $"copy {i} is shown and was disposed of";
                            case IObservableCollectionQuery<Medal> some when some.Any(medal => medal.IsDisposed):
                                return $"what copy {i} shows was disposed of";
                            case IObservableCollectionQuery<Medal> some when isCaughtUp && !some.Select(medal => medal.Kind).SequenceEqual(crew.Take(some.Count).Select(one => one.Name)):
                                return $"copy {i} shows something else";
                            case IObservableCollectionQuery<Medal> some:
                                shown.UnionWith(some);
                                break;
                            case Medal or IObservableCollectionQuery<Runner>:
                                break;
                            case var got when Now(wanted[i], row.Runner) is var want && !Equals(got, want):
                                return $"reading {i} is {got} in place of {want}";
                        }
                    }
            }
            var read = rows.Sum(row => row.Query.Count * row.Readings);
            var left = made.Count(medal => !medal.IsDisposed && !shown.Contains(medal));
            return isCaughtUp && left != read ? $"{left} things which aren't shown are there in place of {read}" : null;
        }

        void Make()
        {
            var runner = Expression.Parameter(typeof(Runner), "runner");
            var medalsRead = 0;
            Expression[] parts = [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ =>
            {
                var those = random.Next(2) == 0 ? things : readings;
                var which = random.Next(those.Length);
                if (those == readings && which < 2)
                    ++medalsRead;
                var one = those[which];
                return new Renamed(one.Parameters[0], runner).Visit(one.Body);
            })];
            var type = random.Next(2) == 0 ? typeof(Row) : typeof(MadeRow);
            var constructor = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)[0];
            var lambda = Expression.Lambda<Func<Runner, Row>>(Expression.New(constructor, runner, Expression.NewArrayInit(typeof(object), parts)), runner);
            var wanted = parts.Select(part => part.ToString().Contains(nameof(all.ObserveTake), StringComparison.Ordinal) ? _ => Math.Min(captain.Minutes, crew.Count) : Expression.Lambda<Func<Runner, object?>>(part, runner).Compile()).ToArray();
            var half = random.Next(4);
            if (half < 2)
                Add(themByHalf[half].ObserveSelect(lambda), () => elements.Where(runner => runner.Minutes / 3 == half), wanted, medalsRead);
            else
                Add(them.ObserveSelect(lambda), () => elements, wanted, medalsRead);
        }

        /// <summary>
        /// Evaluates what a lambda reads without the engine, and takes away what that made
        /// </summary>
        object? Now(Func<Runner, object?> read, Runner runner)
        {
            var before = made.Count;
            var value = read(runner);
            foreach (var medal in made.Skip(before))
                medal.Dispose();
            return value;
        }

        Runner New() =>
            new($"{random.Next(6)}", random.Next(6));

        /// <summary>
        /// Has a screen do some of what was posted, and closes the pages it has over copies whose element is gone, or went while it did
        /// </summary>
        void RunSome(int which)
        {
            if (screens[which].IsStopped)
                return;
            ClosePages(which);
            screens[which].Run(random.Next(3) == 0 ? int.MaxValue : random.Next(1, 4));
            ClosePages(which);
        }

        void ClosePages(int which)
        {
            var there = rows.SelectMany(row => row.Query).SelectMany(row => row.Parts).ToHashSet(ReferenceEqualityComparer.Instance);
            foreach (var one in pages.Where(page => copied[page.Copy] == which && !there.Contains(page.Copy)).ToArray())
            {
                one.Page.Dispose();
                pages.Remove(one);
            }
        }

        internal string? Run()
        {
            for (var i = 0; i < 40; ++i)
            {
                if (rows.Count < 3 && random.Next(4) == 0)
                    Make();
                else if (rows.Count > 0 && random.Next(12) == 0)
                {
                    var one = random.Next(rows.Count);
                    rows[one].Shown?.Dispose();
                    rows[one].Query.Dispose();
                    rows.RemoveAt(one);
                }
                else
                    Change();
                if (random.Next(3) > 0)
                    RunSome(random.Next(2));
                if (pages.Count < 3 && rows.SelectMany(row => row.Query).SelectMany(row => row.Parts).OfType<IObservableCollectionQuery<Medal>>().ToArray() is { Length: > 0 } copies && copies[random.Next(copies.Length)] is var taken)
                    pages.Add((taken, taken.ObserveWhere(medal => medal.Kind != null)));
                if (pages.Any(page => page.Page.Any(medal => medal.IsDisposed)))
                    return $"after {i + 1} steps a page shows something which was disposed of before its screen ran";
                if (random.Next(200) == 0)
                    screens[random.Next(2)].IsStopped = true;
                if (Check() is { } wrong)
                    return $"after {i + 1} steps {wrong}";
                plain.Add(i);
                using var anew = observer.ObserveReadOnlyList(plain);
                if (i % 7 == 0)
                    plains.Add(observer.ObserveReadOnlyList(plain));
                if (!anew.SequenceEqual(plain))
                    return "a list which announces nothing is read as it was";
            }
            foreach (var one in plains)
                one.Dispose();
            elements.Clear();
            foreach (var (_, page) in pages)
                page.Dispose();
            while (screens.Any(screen => !screen.IsStopped && !screen.IsEmpty))
                foreach (var screen in screens)
                    screen.Run();
            if (screens.Any(screen => screen.IsStopped))
                ++Stops;
            else if (made.Any(medal => !medal.IsDisposed) || observer.QueriesHeld - held - rows.Count - rows.Count(row => row.Shown is not null) is not 0)
                return "something is left without an element";
            elements.Add(New());
            if (Check() is { } wrongAfter)
                return $"after there was no element {wrongAfter}";
            foreach (var (query, copy, _, _, _) in rows)
            {
                copy?.Dispose();
                query.Dispose();
            }
            var kept = observer.QueriesHeld - held;
            var there = made.Count(medal => !medal.IsDisposed);
            foreach (var query in new IDisposable[] { byMinutes, byName, themByHalf, them, all })
                query.Dispose();
            var isHeard = captain.IsHeard || crew.Concat(elements).Any(runner => runner.IsHeard);
            return kept != 0 || isHeard ? $"in the end {kept} queries are held, somebody is {(isHeard ? "" : "not ")}heard" : there > 0 ? $"{there} things are left" : null;
        }
    }

    sealed class Renamed(ParameterExpression from, ParameterExpression to) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == from ? to : node;
    }
}
