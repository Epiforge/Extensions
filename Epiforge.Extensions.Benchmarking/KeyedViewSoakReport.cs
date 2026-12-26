namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Changes a collection on one thread while three others change the keys and values of its elements, many rounds at a time, and then checks a grouping, a lookup, an ordering by two keys, a dictionary, a rank and chains of queries over it against what LINQ makes of the collection as it was left, on the ordinary path and on the direct path alike, among rounds of the direct path's own scenarios (<see cref="DirectPathSoak"/>), until a number of rounds or a stop time
/// </summary>
/// <remarks>
/// The grouping, the lookup, the ordering and the dictionary observe each element's key themselves and hear the collection's changes before its own handlers do, so a change to the collection and a change to a key meet under their locks rather than under one query's beneath them. Nothing here can force the interleaving which would lose one of them, so it runs enough of them for a loss to be seen, and a zero is an absence of evidence rather than a proof.
/// A key is twelve divided by three less than the rank, so a rank of three makes it throw, and a view must leave that element out and report the fault while the rank stays there. The ordering's second key is the name, descending, and the dictionary maps each key to the name of the element earliest in the collection which claims it. The chains filter the collection to even ranks and then group it or project each name, and filter the dictionary to names other than a and then turn it into a collection of each key with its name, so that a query's own changes, not only the collection's, meet key changes under the locks of the query above it. Every view is disposed of at the end of its round, after which the observer must hold nothing cached. Progress is written every ten seconds, and a minute without a round finishing is called out, since a stuck round would be a finding rather than a slow one
/// </remarks>
static class KeyedViewSoakReport
{
    const int changesPerThread = 3000;
    const int collectionSize = 32;
    const int poolSize = 64;

    static readonly string[] names = ["a", "b", "c", "d"];
    static readonly Expression<Func<BenchmarkPerson, bool>> evenRank = person => person.Rank % 2 == 0;
    static readonly Expression<Func<int, string, string>> keyedName = (key, name) => $"{key}{name}";
    static readonly Expression<Func<int, string, bool>> keptName = (key, name) => name != "a";
    static readonly Expression<Func<BenchmarkPerson, int>> key = person => 12 / (person.Rank - 3);
    static readonly Expression<Func<BenchmarkPerson, IComparable>> comparableKey = person => 12 / (person.Rank - 3);
    static readonly Expression<Func<BenchmarkPerson, IComparable>> comparableName = person => person.Name;
    static readonly Expression<Func<BenchmarkPerson, string>> name = person => person.Name;

    static bool Evaluates(BenchmarkPerson person) =>
        person.Rank != 3;

    static IEnumerable<(string View, string Detail)> CheckChains(IReadOnlyList<BenchmarkPerson> source, IObservableCollectionQuery<IObservableGrouping<int, BenchmarkPerson>> evenGrouping, IObservableCollectionQuery<string> evenNames, IObservableDictionaryQuery<int, string> keptDictionary, IObservableCollectionQuery<string> keptKeyedNames)
    {
        var even = source.Where(person => person.Rank % 2 == 0).ToList();
        var expectedGroups = Groups(even.GroupBy(KeyOf).Select(group => (group.Key, (IEnumerable<BenchmarkPerson>)group)));
        var actualGroups = Groups(evenGrouping.Select(group => (group.Key, (IEnumerable<BenchmarkPerson>)group)));
        if (actualGroups != expectedGroups)
            yield return ("grouping of a filter", $"held {actualGroups} where the collection groups as {expectedGroups}");
        if (evenGrouping.OperationFault is not null)
            yield return ("grouping of a filter", "reported a fault");
        var expectedNames = string.Join(",", even.Select(person => person.Name));
        var actualNames = string.Join(",", evenNames);
        if (actualNames != expectedNames)
            yield return ("projection of a filter", $"held {actualNames} where the collection projects {expectedNames}");
        var anyFault = source.Any(person => !Evaluates(person));
        var expectedDictionary = new Dictionary<int, string>();
        var duplicated = false;
        foreach (var person in source.Where(Evaluates))
            if (!expectedDictionary.TryAdd(KeyOf(person), person.Name))
                duplicated = true;
        var expectedKept = expectedDictionary.Where(entry => entry.Value != "a").ToList();
        var expectedMapping = string.Join(" ", expectedKept.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}={entry.Value}"));
        var actualMapping = string.Join(" ", keptDictionary.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}={entry.Value}"));
        if (actualMapping != expectedMapping)
            yield return ("filter of a dictionary", $"mapped {actualMapping} where the collection maps {expectedMapping}");
        if (keptDictionary.OperationFault is not null != (anyFault || duplicated))
            yield return ("filter of a dictionary", anyFault || duplicated ? "reported no fault" : "reported a fault");
        var expectedKeyedNames = string.Join(",", expectedKept.Select(entry => $"{entry.Key}{entry.Value}").OrderBy(value => value, StringComparer.Ordinal));
        var actualKeyedNames = string.Join(",", keptKeyedNames.OrderBy(value => value, StringComparer.Ordinal));
        if (actualKeyedNames != expectedKeyedNames)
            yield return ("collection of a filtered dictionary", $"held {actualKeyedNames} where the collection makes {expectedKeyedNames}");
        if (keptKeyedNames.OperationFault is not null != (anyFault || duplicated))
            yield return ("collection of a filtered dictionary", anyFault || duplicated ? "reported no fault" : "reported a fault");
    }

    static int KeyOf(BenchmarkPerson person) =>
        12 / (person.Rank - 3);

    static IEnumerable<(string View, string Detail)> Check(IReadOnlyList<BenchmarkPerson> source, IObservableCollectionQuery<IObservableGrouping<int, BenchmarkPerson>> grouping, IObservableLookupQuery<int, BenchmarkPerson> lookup, IObservableCollectionQuery<BenchmarkPerson> ordering, IObservableDictionaryQuery<int, string> dictionary, IObservableScalarQuery<(int Ahead, int Tied)> rank, BenchmarkPerson ranked)
    {
        var anyFault = source.Any(person => !Evaluates(person));
        var evaluated = source.Where(Evaluates).ToList();
        var expectedGroups = Groups(evaluated.GroupBy(KeyOf).Select(group => (group.Key, (IEnumerable<BenchmarkPerson>)group)));
        var actualGroups = Groups(grouping.Select(group => (group.Key, (IEnumerable<BenchmarkPerson>)group)));
        if (actualGroups != expectedGroups)
            yield return ("grouping", $"held {actualGroups} where the collection groups as {expectedGroups}");
        if (grouping.Any(group => group.Count == 0))
            yield return ("grouping", "held an empty group");
        if (grouping.OperationFault is not null != anyFault)
            yield return ("grouping", anyFault ? "reported no fault" : "reported a fault");
        var actualLookup = Groups(((IEnumerable<IObservableGrouping<int, BenchmarkPerson>>)lookup).Select(group => (group.Key, (IEnumerable<BenchmarkPerson>)group)));
        if (actualLookup != expectedGroups)
            yield return ("lookup", $"held {actualLookup} where the collection groups as {expectedGroups}");
        if (lookup.OperationFault is not null != anyFault)
            yield return ("lookup", anyFault ? "reported no fault" : "reported a fault");
        var expectedOrder = string.Join(" ", evaluated.OrderBy(KeyOf).ThenByDescending(person => person.Name, StringComparer.Ordinal).Select(person => $"{KeyOf(person)}{person.Name}"));
        var actualOrder = string.Join(" ", ordering.Select(person => Evaluates(person) ? $"{KeyOf(person)}{person.Name}" : "?"));
        if (actualOrder != expectedOrder)
            yield return ("ordering", $"held {actualOrder} where the collection orders as {expectedOrder}");
        else if (Identities(ordering) != Identities(evaluated))
            yield return ("ordering", "held different elements with the same keys");
        if (ordering.OperationFault is not null != anyFault)
            yield return ("ordering", anyFault ? "reported no fault" : "reported a fault");
        var expectedDictionary = new Dictionary<int, string>();
        var duplicated = false;
        foreach (var person in evaluated)
            if (!expectedDictionary.TryAdd(KeyOf(person), person.Name))
                duplicated = true;
        var expectedMapping = string.Join(" ", expectedDictionary.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}={entry.Value}"));
        var actualMapping = string.Join(" ", dictionary.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}={entry.Value}"));
        if (actualMapping != expectedMapping)
            yield return ("dictionary", $"mapped {actualMapping} where the collection maps {expectedMapping}");
        if (dictionary.OperationFault is not null != (anyFault || duplicated))
            yield return ("dictionary", anyFault || duplicated ? "reported no fault" : "reported a fault");
        var (rankFault, (ahead, tied)) = rank.Evaluation;
        if (anyFault || !evaluated.Contains(ranked))
        {
            if (rankFault is null)
                yield return ("rank", "reported no fault");
        }
        else
        {
            var rankedKey = KeyOf(ranked);
            var expectedAhead = evaluated.Count(person => KeyOf(person) < rankedKey || KeyOf(person) == rankedKey && string.CompareOrdinal(person.Name, ranked.Name) > 0);
            var expectedTied = evaluated.Count(person => KeyOf(person) == rankedKey && person.Name == ranked.Name);
            if (rankFault is not null || (ahead, tied) != (expectedAhead, expectedTied))
                yield return ("rank", $"read {(rankFault is null ? $"{ahead} ahead and {tied} tied" : rankFault.GetType().Name)} where the collection ranks {expectedAhead} ahead and {expectedTied} tied");
        }
    }

    /// <summary>
    /// Changes the collection on one thread while three others change ranks and names, all starting together, and returns once every thread has finished
    /// </summary>
    static void Churn(Random random, ObservableRangeCollection<BenchmarkPerson> source, List<BenchmarkPerson> pool, ConcurrentDictionary<string, int> faults)
    {
        var seeds = Enumerable.Range(0, 4).Select(_ => random.Next()).ToArray();
        using var start = new Barrier(4);
        var threads = new List<Thread>
        {
            new(() =>
            {
                var changes = new Random(seeds[0]);
                start.SignalAndWait();
                try
                {
                    for (var i = 0; i < changesPerThread; ++i)
                        switch (changes.Next(4))
                        {
                            case 0:
                                source.Insert(changes.Next(source.Count + 1), pool[changes.Next(poolSize)]);
                                break;
                            case 1 when source.Count > 0:
                                source.RemoveAt(changes.Next(source.Count));
                                break;
                            case 2 when source.Count > 1:
                                source.Move(changes.Next(source.Count), changes.Next(source.Count));
                                break;
                            case 3 when source.Count > 0:
                                source[changes.Next(source.Count)] = pool[changes.Next(poolSize)];
                                break;
                        }
                }
                catch (Exception ex)
                {
                    faults.AddOrUpdate(ex.GetType().Name, 1, (_, count) => count + 1);
                }
            })
        };
        for (var thread = 1; thread < 4; ++thread)
        {
            var seed = seeds[thread];
            threads.Add(new(() =>
            {
                var changes = new Random(seed);
                start.SignalAndWait();
                try
                {
                    for (var i = 0; i < changesPerThread; ++i)
                    {
                        var person = pool[changes.Next(poolSize)];
                        if (changes.Next(3) == 0)
                            person.Name = names[changes.Next(names.Length)];
                        else
                            person.Rank = changes.Next(7);
                    }
                }
                catch (Exception ex)
                {
                    faults.AddOrUpdate(ex.GetType().Name, 1, (_, count) => count + 1);
                }
            }));
        }
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            thread.Join();
    }

    static string Groups(IEnumerable<(int Key, IEnumerable<BenchmarkPerson> Elements)> groups) =>
        string.Join(" ", groups.Where(group => group.Elements.Any()).OrderBy(group => group.Key).Select(group => $"{group.Key}:{Identities(group.Elements)}"));

    static string Identities(IEnumerable<BenchmarkPerson> elements) =>
        string.Join(",", elements.Select(RuntimeHelpers.GetHashCode).OrderBy(value => value));

    /// <summary>
    /// Plays one round of the keyed views on one path, yielding each way a view then disagreed with what LINQ makes of the collection, what was thrown out of a change, and whether the observer held anything cached once every view was disposed of
    /// </summary>
    static (List<string> Mismatches, List<string> Faults, bool Leaked) KeyedRound(int round, bool direct)
    {
        var mismatches = new List<string>();
        var faults = new ConcurrentDictionary<string, int>();
        var random = new Random(round);
        var pool = new List<BenchmarkPerson>(poolSize);
        for (var i = 0; i < poolSize; ++i)
            pool.Add(new BenchmarkPerson(names[random.Next(names.Length)], random.Next(7)));
        var source = new ObservableRangeCollection<BenchmarkPerson>(Enumerable.Range(0, collectionSize).Select(_ => pool[random.Next(poolSize)]));
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = direct }));
        var views = new List<IDisposable>();
        try
        {
            var sourceQuery = observer.ObserveReadOnlyList(source);
            views.Add(sourceQuery);
            var grouping = sourceQuery.ObserveGroupBy(key);
            views.Add(grouping);
            var lookup = sourceQuery.ObserveToLookup(key);
            views.Add(lookup);
            var ordering = sourceQuery.ObserveOrderBy((comparableKey, false), (comparableName, true));
            views.Add(ordering);
            var dictionary = sourceQuery.ObserveToDictionary(key, name);
            views.Add(dictionary);
            var rank = sourceQuery.ObserveRank(pool[0], (comparableKey, false), (comparableName, true));
            views.Add(rank);
            var evenPeople = sourceQuery.ObserveWhere(evenRank);
            views.Add(evenPeople);
            var evenGrouping = evenPeople.ObserveGroupBy(key);
            views.Add(evenGrouping);
            var evenNames = evenPeople.ObserveSelect(name);
            views.Add(evenNames);
            var keptDictionary = dictionary.ObserveWhere(keptName);
            views.Add(keptDictionary);
            var keptKeyedNames = keptDictionary.ObserveToCollection(keyedName);
            views.Add(keptKeyedNames);
            Churn(random, source, pool, faults);
            foreach (var (view, detail) in Check(source, grouping, lookup, ordering, dictionary, rank, pool[0]).Concat(CheckChains(source, evenGrouping, evenNames, keptDictionary, keptKeyedNames)))
                mismatches.Add($"the {view} {detail}");
        }
        catch (Exception ex)
        {
            faults.AddOrUpdate($"{ex.GetType().Name} building or reading a view", 1, (_, count) => count + 1);
        }
        for (var i = views.Count - 1; i >= 0; --i)
            views[i].Dispose();
        return (mismatches, [.. faults.Keys], observer.CachedObservableQueries != 0 || observer.ExpressionObserver.CachedObservableExpressions != 0);
    }

    static DirectPathSoak.Outcome Keyed(int round)
    {
        var ordinary = KeyedRound(round, false);
        var direct = KeyedRound(round, true);
        var mismatch = ordinary.Mismatches.Count == 0 && direct.Mismatches.Count > 0 ? $"seed {round}, keyed views: on the direct path {direct.Mismatches[0]} (threads interleave differently from one play to the next, so the seed sets the changes and not their order)" : null;
        return new("keyed views", mismatch, ordinary.Mismatches.Count > 0, false, [.. ordinary.Faults, .. direct.Faults], ordinary.Leaked || direct.Leaked, false);
    }

    /// <summary>
    /// Plays the scenario a round number names: one round in four the keyed views, one in four the direct path's scenarios on several threads, and two in four on one thread
    /// </summary>
    static DirectPathSoak.Outcome PlayRound(int round) =>
        (round & 3) switch
        {
            0 => Keyed(round),
            1 => DirectPathSoak.Threads(round),
            _ => DirectPathSoak.OneThread(round)
        };

    sealed class Tally
    {
        public int Rounds;
        public int Mismatches;
        public int OrdinaryInconsistent;
        public int DirectNotTaken;
        public int Leaked;
        public int Stalled;
        public readonly ConcurrentDictionary<string, int> Faults = new();
    }

    static IEnumerable<int> Rounds(int rounds, DateTime? stop)
    {
        for (var round = 0; rounds == 0 || round < rounds; ++round)
        {
            if (stop is { } until && DateTime.Now >= until)
                yield break;
            yield return round;
        }
    }

    /// <summary>
    /// Plays rounds until the number given or the stop time, whichever comes first, on both paths, and writes a report of what each scenario found and every mismatch with its seed and replay
    /// </summary>
    internal static async Task RunAsync(int rounds, DateTime? stop)
    {
        var tallies = new ConcurrentDictionary<string, Tally>();
        var records = new ConcurrentQueue<string>();
        var stopwatch = Stopwatch.StartNew();
        var finished = 0;
        var lastFinished = 0;
        var stalledSince = TimeSpan.Zero;
        void Report()
        {
            var done = Volatile.Read(ref finished);
            var elapsed = stopwatch.Elapsed;
            if (done != lastFinished)
            {
                lastFinished = done;
                stalledSince = elapsed;
                Console.WriteLine($"{done:N0} rounds, {elapsed.TotalMinutes:N1} min; mismatches {tallies.Values.Sum(tally => tally.Mismatches):N0}, rounds the ordinary path got wrong {tallies.Values.Sum(tally => tally.OrdinaryInconsistent):N0}, direct path not taken {tallies.Values.Sum(tally => tally.DirectNotTaken):N0}, faults {tallies.Values.Sum(tally => tally.Faults.Values.Sum()):N0}, leaked {tallies.Values.Sum(tally => tally.Leaked):N0}, stalled {tallies.Values.Sum(tally => tally.Stalled):N0}");
            }
            else if (elapsed - stalledSince >= TimeSpan.FromSeconds(60))
                Console.WriteLine($"no round has finished for {(elapsed - stalledSince).TotalSeconds:N0} s at {done:N0}; a round may be stuck, which would itself be a finding, so take a dump of this process before ending it");
        }
        using (var progress = new Timer(_ => Report(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10)))
            await Parallel.ForEachAsync(Rounds(rounds, stop), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4) }, (round, _) =>
            {
                var outcome = PlayRound(round);
                var tally = tallies.GetOrAdd(outcome.Scenario, _ => new());
                Interlocked.Increment(ref tally.Rounds);
                if (outcome.Mismatch is { } mismatch)
                {
                    Interlocked.Increment(ref tally.Mismatches);
                    records.Enqueue(mismatch);
                }
                if (outcome.OrdinaryInconsistent)
                    Interlocked.Increment(ref tally.OrdinaryInconsistent);
                if (outcome.DirectNotTaken)
                    Interlocked.Increment(ref tally.DirectNotTaken);
                if (outcome.Leaked)
                    Interlocked.Increment(ref tally.Leaked);
                if (outcome.Stalled)
                    Interlocked.Increment(ref tally.Stalled);
                foreach (var fault in outcome.Faults)
                    tally.Faults.AddOrUpdate(fault, 1, (_, count) => count + 1);
                Interlocked.Increment(ref finished);
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);
        static string Counts(IReadOnlyDictionary<string, int> counts) =>
            counts.Count == 0 ? "none" : string.Join(", ", counts.OrderBy(count => count.Key).Select(count => $"{count.Key} {count.Value:N0}"));
        var report = new StringBuilder();
        report.AppendLine("# Differential soak report");
        report.AppendLine();
        report.AppendLine($"Taken {DateTime.Now:yyyy-MM-dd HH:mm}, {Environment.ProcessorCount} logical processors, {Math.Max(1, Environment.ProcessorCount / 4)} rounds at a time, {stopwatch.Elapsed.TotalMinutes:N1} minutes{(stop is { } until ? $", to stop at {until:yyyy-MM-dd HH:mm}" : string.Empty)}. Every round is played on the ordinary path and on the direct path from the same seed.");
        report.AppendLine();
        report.AppendLine("- **Keyed views:** one thread changes a collection of 32 elements drawn from 64 while three change ranks and names, 3,000 changes each; a grouping, a lookup, an ordering, a dictionary, a rank and chains of queries are checked against LINQ once every thread has finished.");
        report.AppendLine("- **One thread:** a filter or projection by a captured shared value (Shared, Faulting where a rank equal to the shared value throws, Projected, Beyond which reads each element's team, Mixed which reads it for ranks over four) takes 60 operations: the shared value changed and flipped, ranks, teams, the source, a getter or a handler armed to change a rank or the shared value as the next operation is taken. Both paths must announce alike, and each must hold what LINQ makes of the source after every operation.");
        report.AppendLine("- **Threads:** the same lambdas while four threads change the shared value (changing and flipping it), ranks, the source and teams, in 300 bursts of one to three changes each which start together, a handler changing ranks as elements leave; each path must hold what LINQ makes of the source after every burst.");
        report.AppendLine();
        report.AppendLine("`Mismatches` counts rounds in which the direct path differed while the ordinary path held what LINQ makes of the source throughout; only those count. `Ordinary wrong` counts rounds in which the ordinary path itself did not, which are set aside. `Not taken` counts rounds in which the query fell back from the direct path, which would test nothing. `Leaked` counts rounds after which an observer held anything cached once disposed of, and `Stalled` rounds in which a thread did not finish within two minutes.");
        report.AppendLine();
        report.AppendLine("| Scenario | Rounds | Mismatches | Ordinary wrong | Not taken | Faults | Leaked | Stalled |");
        report.AppendLine("|--- |---: |---: |---: |---: |--- |---: |---: |");
        foreach (var (scenario, tally) in tallies.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            report.AppendLine($"| {scenario} | {tally.Rounds:N0} | {tally.Mismatches:N0} | {tally.OrdinaryInconsistent:N0} | {tally.DirectNotTaken:N0} | {Counts(tally.Faults)} | {tally.Leaked:N0} | {tally.Stalled:N0} |");
        var mismatches = records.ToArray();
        if (mismatches.Length > 0)
        {
            report.AppendLine();
            report.AppendLine("## Mismatches");
            report.AppendLine();
            foreach (var record in mismatches.Take(50))
                report.AppendLine($"- {record}");
            if (mismatches.Length > 50)
                report.AppendLine($"- and {mismatches.Length - 50:N0} more, in `soak-mismatches.md`");
        }
        var text = report.ToString();
        Console.Write(text);
        var path = Path.Combine(AppContext.BaseDirectory, "soak-report.md");
        File.WriteAllText(path, text);
        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "soak-mismatches.md"), mismatches);
        Console.WriteLine();
        Console.WriteLine($"written to {path}");
    }
}
