namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Drives fixed-seed random sequences of changes, some made from inside announcements, some meeting a handler which throws or which lets go of a query, through queries whose results, keys and values are made instances, and checks four invariants against a ledger of every instance made: nothing touches an instance once it is disposed of, no announcement carries a disposed instance, every instance is disposed of exactly once, and so, since an instance disposed of before its removal is announced is carried by that announcement, none is disposed of before
/// </summary>
[TestClass]
public class DisposalInvariants
{
    /// <summary>
    /// Records every instance made, every use made of one once disposed of, every second disposal, and every announcement or published state holding a disposed instance
    /// </summary>
    public sealed class Ledger
    {
        public List<string> Breaches { get; } = [];

        /// <summary>
        /// The number of breaches of each kind at each place in the library, the kind with its instances left out
        /// </summary>
        public Dictionary<string, int> Sites { get; } = [];

        /// <summary>
        /// The library's frames when each kind of breach was first seen at its place
        /// </summary>
        public Dictionary<string, string> SiteStacks { get; } = [];

        public List<Token> Made { get; } = [];

        public int Refused { get; set; }

        public void Breach(string what, string? stack = null)
        {
            var site = $"{System.Text.RegularExpressions.Regex.Replace(what, @"s\d+#\d+:\d+", "x")} @ {LibraryFrames().Split(Environment.NewLine)[0].Trim()}";
            Sites[site] = Sites.TryGetValue(site, out var count) ? count + 1 : 1;
            SiteStacks.TryAdd(site, stack ?? LibraryFrames());
            if (Breaches.Count < 4)
                Breaches.Add($"{what}{Environment.NewLine}{LibraryFrames()}");
            else
                Breaches.Add(what);
        }

        static string LibraryFrames() =>
            string.Join(Environment.NewLine, Environment.StackTrace.Split(Environment.NewLine).Where(frame => frame.Contains("Epiforge.Extensions.Expressions.Observable", StringComparison.Ordinal)).Take(14));
    }

    public sealed class Sack(Ledger ledger, string label, params int[] values) :
        ObservableCollection<int>(values)
    {
        public string Label { get; } = label;

        public Ledger Ledger { get; } = ledger;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A made instance standing for its sack's sum, equal to any other of the same sum; any comparison, hash or read of it once disposed of is a breach, as is a second disposal
    /// </summary>
    public sealed class Token :
        IComparable<Token>,
        IComparable,
        IDisposable,
        IEquatable<Token>
    {
        public Token(Sack sack)
        {
            Sack = sack;
            madeAt = Environment.StackTrace;
            total = sack.Sum();
            Id = sack.Ledger.Made.Count;
            sack.Ledger.Made.Add(this);
        }

        readonly int total;

        public int Disposals { get; private set; }

        public int Id { get; }

        public bool IsDisposed =>
            Disposals > 0;

        public int Peek =>
            total;

        public Sack Sack { get; }

        public int Total
        {
            get
            {
                Touch("read");
                return total;
            }
        }

        public int CompareTo(Token? other)
        {
            Touch("compared");
            other?.Touch("compared");
            return other is null ? 1 : total.CompareTo(other.total);
        }

        public int CompareTo(object? obj) =>
            CompareTo(obj as Token);

        /// <summary>
        /// The first frame of the library which disposed of the token
        /// </summary>
        public string? DisposedBy { get; private set; }

        readonly string madeAt;

        /// <summary>
        /// The query whose observation made the token, as far as the stack it was made on names one
        /// </summary>
        string MadeBy =>
            madeAt.Contains("LookupQuery", StringComparison.Ordinal) ? "lookup" : madeAt.Contains("GroupByQuery", StringComparison.Ordinal) ? "grouping" : madeAt.Contains("ToDictionaryQuery", StringComparison.Ordinal) ? "dictionary" : madeAt.Contains("SelectQuery", StringComparison.Ordinal) ? "select" : "a propagation";

        public void Dispose()
        {
            DisposedBy ??= string.Join(" < ", Environment.StackTrace.Split(Environment.NewLine).Where(frame => frame.Contains("Epiforge.Extensions.Expressions.Observable", StringComparison.Ordinal)).Take(5).Select(frame => frame.Trim()));
            if (++Disposals > 1)
                Sack.Ledger.Breach($"{this} disposed of {Disposals} times");
        }

        public bool Equals(Token? other)
        {
            Touch("compared");
            other?.Touch("compared");
            return other is not null && total == other.total;
        }

        public override bool Equals(object? obj) =>
            Equals(obj as Token);

        public override int GetHashCode()
        {
            Touch("hashed");
            return total;
        }

        void Touch(string how)
        {
            if (IsDisposed)
                Sack.Ledger.Breach($"{this} {how} once disposed of [made by {MadeBy}] by {DisposedBy}");
        }

        public override string ToString() =>
            $"{Sack.Label}#{Id}:{total}";
    }

    sealed class ByTokenTotal :
        IComparer<(Token Token, int Tag)>
    {
        public int Compare((Token Token, int Tag) x, (Token Token, int Tag) y) =>
            x.Token.CompareTo(y.Token);
    }

    sealed class PlannedException() :
        Exception("planned");

    /// <summary>
    /// The queries under test over one source, each rebuilt where a step lets go of it
    /// </summary>
    sealed class Rig :
        IDisposable
    {
        public Rig(ExpressionObserverOptions options, ObservableRangeCollection<Sack> sacks, Ledger ledger)
        {
            this.ledger = ledger;
            var observer = new ExpressionObserver(options);
            source = new CollectionObserver(observer).ObserveReadOnlyList(sacks);
            select = source.ObserveSelect(sack => new Token(sack));
            tupleSelect = source.ObserveSelect(sack => ValueTuple.Create(new Token(sack), 0));
            factories =
            [
                ("dictionary", () => source.ObserveToDictionary(sack => new Token(sack), sack => new Token(sack))),
                ("grouping", () => source.ObserveGroupBy(sack => new Token(sack))),
                ("lookup", () => source.ObserveToLookup(sack => new Token(sack))),
                ("distinct", () => select.ObserveDistinct()),
                ("least", () => select.ObserveMin()),
                ("greatest", () => select.ObserveMax()),
                ("first", () => select.ObserveFirstOrDefault()),
                ("aggregate", () => select.ObserveAggregate(() => 0, (sum, token) => sum + token.Total, sum => sum)),
                ("tuple distinct", () => tupleSelect.ObserveDistinct()),
                ("tuple least", () => tupleSelect.ObserveMin(new ByTokenTotal())),
                ("tuple dictionary", () => source.ObserveToDictionary(sack => ValueTuple.Create(new Token(sack), 0), sack => sack.Label)),
                ("tuple grouping", () => source.ObserveGroupBy(sack => ValueTuple.Create(new Token(sack), 0)))
            ];
            Queries = new IDisposable?[factories.Length];
            Watch("select", select);
            Watch("tuple select", tupleSelect);
            for (var i = 0; i < factories.Length; ++i)
                Build(i);
        }

        readonly (string Name, Func<IDisposable> Factory)[] factories;
        readonly Ledger ledger;
        readonly IObservableCollectionQuery<Sack> source;
        readonly IObservableCollectionQuery<Token> select;
        readonly IObservableCollectionQuery<(Token, int)> tupleSelect;

        public IDisposable?[] Queries { get; }

        public event Action<string>? Announced;

        public void Build(int index)
        {
            var query = factories[index].Factory();
            Queries[index] = query;
            Watch(factories[index].Name, query);
        }

        public void Dispose()
        {
            foreach (var query in Queries)
                query?.Dispose();
            tupleSelect.Dispose();
            select.Dispose();
            source.Dispose();
        }

        public string Name(int index) =>
            factories[index].Name;

        void Watch(string name, object query)
        {
            if (query is INotifyCollectionChanged collection)
                collection.CollectionChanged += (_, e) =>
                {
                    if (e.NewItems is { } newItems)
                        foreach (var item in newItems)
                            Scan(item, $"{name} announced new");
                    if (e.OldItems is { } oldItems)
                        foreach (var item in oldItems)
                            Scan(item, $"{name} announced old");
                    Announced?.Invoke(name);
                };
            if (query is INotifyPropertyChanged notifying && query.GetType().GetProperty("Evaluation") is { } evaluation)
                notifying.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName != "Evaluation")
                        return;
                    Scan(evaluation.GetValue(query), $"{name} announced its evaluation");
                    Announced?.Invoke(name);
                };
        }

        public void ScanState()
        {
            for (var i = 0; i < Queries.Length; ++i)
                if (Queries[i] is { } query)
                    ScanQuery(Name(i), query);
            ScanQuery("select", select);
            ScanQuery("tuple select", tupleSelect);
        }

        void ScanQuery(string name, object query)
        {
            if (query.GetType().GetProperty("Evaluation") is { } evaluation)
                Scan(evaluation.GetValue(query), $"{name} holds");
            else
                foreach (var item in (IEnumerable)query)
                    Scan(item, $"{name} holds");
        }

        public void Scan(object? item, string where)
        {
            switch (item)
            {
                case null or Sack or string or int:
                    return;
                case Token token:
                    if (token.IsDisposed)
                        ledger.Breach($"{where} {token}, disposed of");
                    return;
                case ITuple tuple:
                    for (var i = 0; i < tuple.Length; ++i)
                        Scan(tuple[i], where);
                    return;
            }
            var type = item.GetType();
            if (type.GetProperty("Key") is { } key)
                Scan(key.GetValue(item), $"{where} key");
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
                Scan(type.GetProperty("Value")!.GetValue(item), $"{where} value");
        }
    }

    static ExpressionObserverOptions Options(string path)
    {
        var options = new ExpressionObserverOptions
        {
            ObservesElementsDirectly = path != "ordinary",
            UseObservationAcceleration = path != "graph"
        };
        options.AddConstructedTypeDisposal(typeof(Token), typeof(Sack));
        return options;
    }

    /// <summary>
    /// Runs one seed's sequence on a path and yields what the ledger found
    /// </summary>
    static (Ledger Ledger, int Made, int Refused) Run(string path, int seed, int steps)
    {
        var random = new Random(seed);
        var ledger = new Ledger();
        using var reports = UnhandledReports.Expect(_ => true);
        var labels = 0;
        Sack NewSack() =>
            new(ledger, $"s{labels++}", [.. Enumerable.Range(0, random.Next(1, 3)).Select(_ => random.Next(0, 3))]);
        var sacks = new ObservableRangeCollection<Sack>(Enumerable.Range(0, 5).Select(_ => NewSack()));
        var rig = new Rig(Options(path), sacks, ledger);
        Action? onNextAnnouncement = null;
        rig.Announced += _ =>
        {
            var action = onNextAnnouncement;
            onNextAnnouncement = null;
            action?.Invoke();
        };
        void Step()
        {
            var count = sacks.Count;
            switch (random.Next(10))
            {
                case 0:
                    sacks.Add(NewSack());
                    break;
                case 1:
                    sacks.Insert(random.Next(count + 1), NewSack());
                    break;
                case 2 when count > 0:
                    sacks.RemoveAt(random.Next(count));
                    break;
                case 3 when count > 0:
                    var start = random.Next(count);
                    sacks.RemoveRange(start, random.Next(1, count - start + 1));
                    break;
                case 4 when count > 0:
                    if (random.Next(2) == 0)
                        sacks.RemoveRange(0, count);
                    else
                        sacks.Clear();
                    break;
                case 5 when count > 0:
                    sacks[random.Next(count)] = random.Next(2) == 0 ? NewSack() : sacks[random.Next(count)];
                    break;
                case 6 when count > 1:
                    sacks.Move(random.Next(count), random.Next(count));
                    break;
                case 7:
                    sacks.Reset([.. sacks.Where(_ => random.Next(3) > 0), .. Enumerable.Range(0, random.Next(3)).Select(_ => NewSack())]);
                    break;
                default:
                    if (count == 0)
                        sacks.Add(NewSack());
                    else
                    {
                        var sack = sacks[random.Next(count)];
                        if (sack.Count > 0 && random.Next(2) == 0)
                            sack.RemoveAt(random.Next(sack.Count));
                        else
                            sack.Add(random.Next(0, 3));
                    }
                    break;
            }
        }
        try
        {
            for (var step = 0; step < steps; ++step)
            {
                var roll = random.Next(100);
                int? letGo = null;
                if (roll < 15)
                    onNextAnnouncement = () =>
                    {
                        try
                        {
                            Step();
                        }
                        catch (InvalidOperationException)
                        {
                            ++ledger.Refused;
                        }
                    };
                else if (roll < 19)
                    onNextAnnouncement = () => throw new PlannedException();
                else if (roll < 23)
                {
                    var index = random.Next(rig.Queries.Length);
                    letGo = index;
                    onNextAnnouncement = () =>
                    {
                        rig.Queries[index]?.Dispose();
                        rig.Queries[index] = null;
                    };
                }
                try
                {
                    Step();
                }
                catch (Exception ex) when (ex is PlannedException || ex is AggregateException aggregate && aggregate.InnerExceptions.All(inner => inner is PlannedException))
                {
                }
                catch (InvalidOperationException)
                {
                    ++ledger.Refused;
                }
                onNextAnnouncement = null;
                if (letGo is { } rebuilt && rig.Queries[rebuilt] is null)
                    rig.Build(rebuilt);
                rig.ScanState();
            }
        }
        catch (Exception ex)
        {
            ledger.Breach($"step threw {ex.GetType().Name}: {ex.Message}");
        }
        rig.Dispose();
        foreach (var token in ledger.Made)
            if (token.Disposals == 0)
                ledger.Breach($"{token} never disposed of");
        foreach (var report in reports.Reports)
            if (report.Exception is not PlannedException && !(report.Exception is AggregateException aggregate && aggregate.InnerExceptions.All(inner => inner is PlannedException)))
                ledger.Breach($"the library reported {report.Kind}: {report.Exception.GetType().Name}: {report.Exception.Message} at {report.Exception.StackTrace?.Split(Environment.NewLine).FirstOrDefault(frame => frame.Contains("Epiforge.Extensions.Expressions.Observable", StringComparison.Ordinal))?.Trim()}", report.Exception.StackTrace);
        return (ledger, ledger.Made.Count, ledger.Refused);
    }

    const int steps = 150;

    /// <summary>
    /// The seeds, fixed in advance
    /// </summary>
    static IEnumerable<int> Seeds(int count) =>
        Enumerable.Range(1, count);

    /// <summary>
    /// The direct path holds every invariant for every seed
    /// </summary>
    [TestMethod]
    public void TheDirectPathHoldsTheDisposalInvariants()
    {
        var failed = new List<string>();
        var sites = new Dictionary<string, int>();
        var stacks = new Dictionary<string, string>();
        foreach (var seed in Seeds(32))
        {
            var (ledger, made, _) = Run("direct", seed, steps);
            if (ledger.Breaches.Count > 0)
                failed.Add($"seed {seed} ({made} made, {ledger.Breaches.Count} breaches): {ledger.Breaches[0]}");
            foreach (var (site, count) in ledger.Sites)
            {
                sites[site] = sites.TryGetValue(site, out var total) ? total + count : count;
                stacks.TryAdd(site, ledger.SiteStacks[site]);
            }
        }
        Assert.AreEqual(0, failed.Count, $"{failed.Count} of 32 seeds breached; by kind and place:{Environment.NewLine}{string.Join(Environment.NewLine, sites.OrderByDescending(site => site.Value).Select(site => $"{site.Value} {site.Key}"))}{Environment.NewLine}{Environment.NewLine}{string.Join(Environment.NewLine + Environment.NewLine, sites.OrderByDescending(site => site.Value).Select(site => $"== {site.Key}{Environment.NewLine}{stacks[site.Key]}"))}");
    }

    /// <summary>
    /// Reports what the ordinary path and the graph breach, which are known in 8.x and not held to the invariants
    /// </summary>
    [TestMethod]
    [DataRow("ordinary")]
    [DataRow("graph")]
    public void ThePathsKnownInEightAreReported(string path)
    {
        foreach (var seed in Seeds(8))
        {
            var (ledger, made, refused) = Run(path, seed, steps);
            Console.WriteLine($"{path} seed {seed}: {made} made, {refused} refused, {ledger.Breaches.Count} breaches{(ledger.Breaches.Count > 0 ? $"; first: {ledger.Breaches[0].Split(Environment.NewLine)[0]}" : "")}");
        }
    }
}
