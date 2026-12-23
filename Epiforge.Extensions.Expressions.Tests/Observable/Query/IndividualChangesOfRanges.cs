namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query of individual changes over a source which moves, replaces, adds, removes and resets ranges: every announcement is a reset or names one element, its indexes are right for the contents as announced so far, the contents a handler reads are those announced so far, and at rest the query holds what its source does
/// </summary>
[TestClass]
public class IndividualChangesOfRanges
{
    /// <summary>
    /// A list which announces a replacement of a range by more or fewer elements as one change
    /// </summary>
    sealed class WholeReplacements(IEnumerable<TestPerson> people) :
        ObservableRangeCollection<TestPerson>(people)
    {
        public void ReplaceWhole(int index, int count, List<TestPerson> replacements)
        {
            CheckReentrancy();
            var replaced = GetRange(index, count).ToList();
            for (var i = 0; i < count; ++i)
                Items.RemoveAt(index);
            for (var i = 0; i < replacements.Count; ++i)
                Items.Insert(index + i, replacements[i]);
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, replacements, replaced, index));
        }
    }

    /// <summary>
    /// Listens to a query, noting each announcement and the first way in which one broke the invariant
    /// </summary>
    sealed class Listener
    {
        public Listener(IObservableCollectionQuery<TestPerson> query, bool readsInHandlers)
        {
            this.query = query;
            mirror = new(query, Label);
            query.CollectionChanged += (sender, e) =>
            {
                Heard.Add(Describe(e));
                if (readsInHandlers && e.Action is not NotifyCollectionChangedAction.Reset && ((e.OldItems?.Count ?? 1) != 1 || (e.NewItems?.Count ?? 1) != 1))
                    Broken ??= $"{Describe(e)} names more than one element";
                mirror.Apply(e, query);
                Broken ??= mirror.Divergence;
                if (readsInHandlers)
                    Compare(mirror.Items, $"inside the handler of {Describe(e)}");
            };
        }

        readonly AnnouncementMirror<TestPerson> mirror;
        readonly IObservableCollectionQuery<TestPerson> query;

        public string? Broken { get; private set; }

        public List<string> Heard { get; } = [];

        public string? AtRest(IEnumerable<TestPerson> expected)
        {
            var held = expected.ToList();
            Compare(held, "at rest");
            if (!mirror.Items.SequenceEqual(held))
                Broken ??= $"what was announced adds up to {mirror.Held}, not {Show(held)}";
            return Broken;
        }

        void Compare(List<TestPerson> expected, string when)
        {
            var enumerated = query.ToList();
            var indexed = Enumerable.Range(0, query.Count).Select(index => query[index]).ToList();
            if (!enumerated.SequenceEqual(expected) || !indexed.SequenceEqual(expected))
                Broken ??= $"{when} the query holds {Show(enumerated)}, by index {Show(indexed)}, not {Show(expected)}";
        }
    }

    static string Describe(NotifyCollectionChangedEventArgs e) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => $"add {Show(e.NewItems!.Cast<TestPerson>())} at {e.NewStartingIndex}",
            NotifyCollectionChangedAction.Remove => $"remove {Show(e.OldItems!.Cast<TestPerson>())} at {e.OldStartingIndex}",
            NotifyCollectionChangedAction.Replace => $"replace {Show(e.OldItems!.Cast<TestPerson>())} with {Show(e.NewItems!.Cast<TestPerson>())} at {e.OldStartingIndex}",
            NotifyCollectionChangedAction.Move => $"move {Show(e.OldItems!.Cast<TestPerson>())} from {e.OldStartingIndex} to {e.NewStartingIndex}",
            _ => "reset"
        };

    static string Label(TestPerson person) =>
        person.Name!;

    static List<TestPerson> People(string names, Dictionary<char, TestPerson> known) =>
        [.. names.Select(name => known.TryGetValue(name, out var person) ? person : known[name] = new TestPerson(name.ToString()))];

    static string Show(IEnumerable<TestPerson> people) =>
        string.Concat(people.Select(Label));

    static void Report(List<string> broken, int plays) =>
        Assert.AreEqual(0, broken.Count, $"{broken.Count} of {plays}: {string.Join("; ", broken.Take(12))}");

    /// <summary>
    /// Every move of every range of a list, forward and back, overlapping where it goes or not, with each element held once, some held twice, and one held throughout
    /// </summary>
    [TestMethod]
    [DataRow("abcdef")]
    [DataRow("abacab")]
    [DataRow("aabbcc")]
    [DataRow("aaaaaa")]
    public void EveryMoveOfARangeIsFollowed(string names)
    {
        var broken = new List<string>();
        var plays = 0;
        for (var length = 1; length <= names.Length; ++length)
            for (var count = 1; count <= length; ++count)
                for (var from = 0; from <= length - count; ++from)
                    for (var to = 0; to <= length - count; ++to)
                    {
                        var source = new ObservableRangeCollection<TestPerson>(People(names[..length], []));
                        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
                        using var query = sourceQuery.ObserveIndividualChanges();
                        var listener = new Listener(query, true);
                        source.MoveRange(from, to, count);
                        ++plays;
                        if (listener.AtRest(source) is { } fault)
                            broken.Add($"{names[..length]}, {count} from {from} to {to}: {fault}");
                    }
        Report(broken, plays);
    }

    /// <summary>
    /// Every replacement of a range by more, fewer or as many elements, those replaced and replacing overlapping or not, announced in steps or as one change
    /// </summary>
    [TestMethod]
    [DataRow("abcde", "vwxyz", false)]
    [DataRow("abcde", "vwxyz", true)]
    [DataRow("abaab", "babaa", false)]
    [DataRow("abaab", "babaa", true)]
    public void EveryReplacementOfARangeIsFollowed(string names, string replacements, bool whole)
    {
        var broken = new List<string>();
        var plays = 0;
        for (var length = 0; length <= names.Length; ++length)
            for (var count = 0; count <= length; ++count)
                for (var index = 0; index <= length - count; ++index)
                    for (var replacing = 0; replacing <= replacements.Length; ++replacing)
                    {
                        var known = new Dictionary<char, TestPerson>();
                        var source = new WholeReplacements(People(names[..length], known));
                        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
                        using var query = sourceQuery.ObserveIndividualChanges();
                        var listener = new Listener(query, true);
                        if (whole)
                            source.ReplaceWhole(index, count, People(replacements[..replacing], known));
                        else
                            source.ReplaceRange(index, count, People(replacements[..replacing], known));
                        ++plays;
                        if (listener.AtRest(source) is { } fault)
                            broken.Add($"{names[..length]}, {count} at {index} by {replacing}: {fault}");
                    }
        Report(broken, plays);
    }

    /// <summary>
    /// The single changes announced for each kind of change of a range, and their order
    /// </summary>
    [TestMethod]
    [DataRow("move forward", "move a from 0 to 4; move b from 0 to 4")]
    [DataRow("move forward, overlapping", "move b from 1 to 4; move c from 1 to 4; move d from 1 to 4")]
    [DataRow("move one forward", "move b from 1 to 3")]
    [DataRow("move back", "move d from 3 to 0; move e from 4 to 1")]
    [DataRow("move back, overlapping", "move c from 2 to 1; move d from 3 to 2; move e from 4 to 3")]
    [DataRow("replace by as many", "replace b with x at 1; replace c with y at 2")]
    [DataRow("replace by more", "replace b with x at 1; add y at 2; add z at 3")]
    [DataRow("replace by fewer", "replace b with x at 1; remove c at 2; remove d at 2")]
    [DataRow("replace by none", "remove b at 1; remove c at 1")]
    [DataRow("replace none", "add x at 1; add y at 2")]
    [DataRow("add", "add x at 5; add y at 6")]
    [DataRow("remove", "remove a at 0; remove b at 0")]
    [DataRow("reset", "reset")]
    public void TheSingleChangesOfARangeComeInOrder(string change, string expected)
    {
        var known = new Dictionary<char, TestPerson>();
        var source = new WholeReplacements(People("abcde", known));
        using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveIndividualChanges();
        var listener = new Listener(query, true);
        switch (change)
        {
            case "move forward":
                source.MoveRange(0, 3, 2);
                break;
            case "move forward, overlapping":
                source.MoveRange(1, 2, 3);
                break;
            case "move one forward":
                source.MoveRange(1, 3, 1);
                break;
            case "move back":
                source.MoveRange(3, 0, 2);
                break;
            case "move back, overlapping":
                source.MoveRange(2, 1, 3);
                break;
            case "replace by as many":
                source.ReplaceWhole(1, 2, People("xy", known));
                break;
            case "replace by more":
                source.ReplaceWhole(1, 1, People("xyz", known));
                break;
            case "replace by fewer":
                source.ReplaceWhole(1, 3, People("x", known));
                break;
            case "replace by none":
                source.ReplaceWhole(1, 2, []);
                break;
            case "replace none":
                source.ReplaceWhole(1, 0, People("xy", known));
                break;
            case "add":
                source.AddRange(People("xy", known));
                break;
            case "remove":
                source.RemoveRange(0, 2);
                break;
            default:
                source.Reset(People("edc", known));
                break;
        }
        Assert.AreEqual(expected, string.Join("; ", listener.Heard));
        Assert.IsNull(listener.AtRest(source));
    }

    static string Mutate(Random random, WholeReplacements source, TestPerson[] pool, bool replacesInSteps = true)
    {
        List<TestPerson> some(int most) =>
            [.. Enumerable.Range(0, random.Next(most + 1)).Select(_ => random.Next(3) == 0 ? new TestPerson(((char)('m' + random.Next(8))).ToString()) : pool[random.Next(pool.Length)])];
        var held = source.Count;
        var count = random.Next(held + 1);
        var index = random.Next(held - count + 1);
        switch (held > 12 ? 5 : random.Next(9))
        {
            case 0:
            case 1:
            case 2:
                var to = random.Next(held - count + 1);
                source.MoveRange(index, to, count);
                return $"move {count} from {index} to {to}";
            case 3 when replacesInSteps:
                var replacing = some(4);
                source.ReplaceRange(index, count, replacing);
                return $"replace {count} at {index} by {replacing.Count}";
            case 3:
            case 4:
                var replacingWhole = some(4);
                source.ReplaceWhole(index, count, replacingWhole);
                return $"replace {count} at {index} by {replacingWhole.Count} as one change";
            case 5:
                source.RemoveRange(index, count);
                return $"remove {count} at {index}";
            case 6:
                var reset = some(7);
                source.Reset(reset);
                return $"reset to {reset.Count}";
            case 7 when held > 0:
                var person = source[random.Next(held)];
                person.Name = ((char)('a' + random.Next(20))).ToString();
                return "rename one";
            default:
                var inserted = some(4);
                source.InsertRange(index, inserted);
                return $"insert {inserted.Count} at {index}";
        }
    }

    static TestPerson[] Pool() =>
        [.. "abcde".Select(name => new TestPerson(name.ToString()))];

    /// <summary>
    /// Plays of random changes, over a list and over the queries which announce ranges of their own
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow("a list")]
    [DataRow("a filter")]
    [DataRow("an ordering")]
    [DataRow("a slice")]
    [DataRow("a concatenation")]
    [DataRow("a concatenation with itself")]
    [DataRow("a flattening")]
    [DataRow("individual changes")]
    public void RandomChangesOfRangesAreFollowed(string over)
    {
        var broken = new List<string>();
        for (var seed = 0; seed < 60; ++seed)
        {
            var random = new Random(seed);
            var pool = Pool();
            var source = new WholeReplacements(pool.Concat(pool.Take(2)));
            var teams = new ObservableRangeCollection<TestTeam>([new TestTeam(new(pool.Take(2))), new TestTeam(source), new TestTeam(new(pool.Skip(3)))]);
            var observer = CollectionObserverHelpers.Create();
            using var list = observer.ObserveReadOnlyList(source);
            using var teamsQuery = observer.ObserveReadOnlyList(teams);
            using var query = over switch
            {
                "a list" => list.ObserveIndividualChanges(),
                "a filter" => list.ObserveWhere(person => person.Name != "b").ObserveIndividualChanges(),
                "an ordering" => list.ObserveOrderBy(person => person.Name!).ObserveIndividualChanges(),
                "a slice" => list.ObserveSlice(1..5).ObserveIndividualChanges(),
                "a concatenation" => list.ObserveWhere(person => person.Name != "b").ObserveConcat(list).ObserveIndividualChanges(),
                "a concatenation with itself" => list.ObserveConcat(list).ObserveIndividualChanges(),
                "a flattening" => teamsQuery.ObserveSelectMany(team => team.People!).ObserveIndividualChanges(),
                _ => list.ObserveIndividualChanges().ObserveIndividualChanges()
            };
            IEnumerable<TestPerson> expected() =>
                over switch
                {
                    "a filter" => source.Where(person => person.Name != "b"),
                    "a slice" => source.Skip(1).Take(4),
                    "a concatenation" => source.Where(person => person.Name != "b").Concat(source),
                    "a concatenation with itself" => source.Concat(source),
                    "a flattening" => teams.SelectMany(team => team.People!),
                    _ => source
                };
            var listener = new Listener(query, true);
            for (var step = 0; step < 100; ++step)
            {
                var before = Show(source);
                var operation = Mutate(random, source, pool);
                listener.Heard.Clear();
                var held = over is "an ordering" ? query.ToList() : [.. expected()];
                var fault = listener.AtRest(held);
                if (over is "an ordering" && Show(held) != string.Concat(source.Select(Label).OrderBy(name => name, Comparer<string>.Default)))
                    fault ??= $"the ordering holds {Show(held)}";
                if (fault is not null)
                {
                    broken.Add($"seed {seed}, step {step}, {operation} in {before}: {fault}");
                    break;
                }
            }
        }
        Report(broken, 60);
    }

    /// <summary>
    /// Plays of random changes to which a handler of the single changes answers with more, heard by a listener added before it or after it; every replacement is one change, since the list cannot be changed between the steps of its own
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void RandomChangesOfRangesMadeInsideHandlersAreFollowed(bool listensFirst)
    {
        var broken = new List<string>();
        for (var seed = 0; seed < 60; ++seed)
        {
            var random = new Random(seed);
            var pool = Pool();
            var source = new WholeReplacements(pool.Concat(pool.Take(2)));
            using var list = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
            using var query = list.ObserveIndividualChanges();
            var operations = new List<string>();
            var answers = 0;
            var early = listensFirst ? new Listener(query, true) : null;
            query.CollectionChanged += (sender, e) =>
            {
                if (answers > 0 && random.Next(3) == 0)
                {
                    --answers;
                    operations.Add($"inside a handler, {Mutate(random, source, pool, false)}");
                }
            };
            var listener = early ?? new Listener(query, true);
            for (var step = 0; step < 100; ++step)
            {
                var before = Show(source);
                operations.Clear();
                answers = 2;
                operations.Add(Mutate(random, source, pool, false));
                if (listener.AtRest(source) is { } fault)
                {
                    broken.Add($"seed {seed}, step {step}, {string.Join(", ", operations)} in {before}: {fault}");
                    break;
                }
            }
        }
        Report(broken, 60);
    }

    /// <summary>
    /// The queries built over individual changes, which hear each single change, hold and announce what the same query of the source would
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    public void QueriesOverIndividualChangesFollowRandomChangesOfRanges()
    {
        var broken = new Dictionary<string, string>();
        for (var seed = 0; seed < 60; ++seed)
        {
            var random = new Random(seed);
            var pool = Pool();
            var source = new WholeReplacements(pool.Concat(pool.Take(2)));
            var observer = CollectionObserverHelpers.Create();
            using var list = observer.ObserveReadOnlyList(source);
            using var query = list.ObserveIndividualChanges();
            using var where = query.ObserveWhere(person => person.Name != "b");
            using var slice = query.ObserveSlice(1..5);
            using var fromEnd = query.ObserveSlice(^4..^1);
            using var concat = query.ObserveConcat(query);
            using var synchronized = query.ObserveUsingSyncRoot(new object());
            using var again = query.ObserveIndividualChanges();
            using var select = query.ObserveSelect(person => person.Name + "!");
            using var ordered = query.ObserveOrderBy(person => person.Name!);
            using var distinct = query.ObserveDistinct();
            using var groups = query.ObserveGroupBy(person => person.Name!);
            using var lookup = query.ObserveToLookup(person => person.Name!);
            using var sum = query.ObserveSum(person => (int)person.Name![0]);
            using var count = query.ObserveCount();
            using var second = query.ObserveElementAtOrDefault(1);
            using var last = query.ObserveLastOrDefault();
            using var firstMatch = query.ObserveFirstOrDefault(person => person.Name == "c");
            var listeners = new (string Name, Listener Listener, Func<IEnumerable<TestPerson>> Expected)[]
            {
                ("where", new(where, false), () => source.Where(person => person.Name != "b")),
                ("slice", new(slice, false), () => source.Skip(1).Take(4)),
                ("slice from the end", new(fromEnd, false), () => source.Skip(Math.Max(0, source.Count - 4)).Take(Math.Max(0, source.Count - 1) - Math.Max(0, source.Count - 4))),
                ("concat", new(concat, false), () => source.Concat(source)),
                ("synchronized", new(synchronized, false), () => source),
                ("individual changes", new(again, true), () => source),
                ("order by", new(ordered, false), () => ordered.ToList()),
                ("distinct", new(distinct, false), () => distinct.ToList())
            };
            static string sorted(IEnumerable<string> texts) =>
                string.Join(",", texts.OrderBy(text => text, StringComparer.Ordinal));
            for (var step = 0; step < 100; ++step)
            {
                var before = Show(source);
                var operation = Mutate(random, source, pool);
                void note(string name, string? fault)
                {
                    if (fault is not null)
                        broken.TryAdd(name, $"{name}, seed {seed}, step {step}, {operation} in {before}: {fault}");
                }
                void same(string name, object? expected, object? actual)
                {
                    if (!Equals(expected, actual))
                        note(name, $"{actual}, not {expected}");
                }
                foreach (var (name, listener, expected) in listeners)
                    note(name, listener.AtRest(expected()));
                same("select", string.Join(",", source.Select(person => person.Name + "!")), string.Join(",", select));
                same("order by", string.Concat(source.Select(Label).OrderBy(name => name, Comparer<string>.Default)), Show(ordered));
                same("distinct", sorted(source.Distinct().Select(Label)), sorted(distinct.Select(Label)));
                same("group by", sorted(source.GroupBy(Label).Select(group => $"{group.Key}{group.Count()}")), sorted(groups.Select(group => $"{group.Key}{group.Count()}")));
                same("to lookup", sorted(source.GroupBy(Label).Select(group => $"{group.Key}{group.Count()}")), sorted(lookup.Values.Where(group => group.Any()).Select(group => $"{group.Key}{group.Count()}")));
                same("sum", source.Sum(person => person.Name![0]), sum.Evaluation.Result);
                same("count", source.Count, count.Evaluation.Result);
                same("element at", source.ElementAtOrDefault(1), second.Evaluation.Result);
                same("last", source.LastOrDefault(), last.Evaluation.Result);
                same("first match", source.FirstOrDefault(person => person.Name == "c"), firstMatch.Evaluation.Result);
            }
        }
        Report([.. broken.Values], 17);
    }
}
