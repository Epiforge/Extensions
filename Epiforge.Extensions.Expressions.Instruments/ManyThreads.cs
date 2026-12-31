namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Has many threads make, read and dispose of queries over the same lists, which nobody changes meanwhile, then changes them and compares
/// </summary>
static class ManyThreads
{
    /// <summary>
    /// Counts how often a thread found another at work on the same thing, without which a run says nothing
    /// </summary>
    sealed class Meetings
    {
        int inside;
        long met;

        public long Met =>
            met;

        public void During(Action act)
        {
            if (Interlocked.Increment(ref inside) > 1)
                Interlocked.Increment(ref met);
            try
            {
                act();
            }
            finally
            {
                Interlocked.Decrement(ref inside);
            }
        }
    }

    static void Expect(bool isRight, string what)
    {
        if (!isRight)
            throw new InvalidOperationException(what);
    }

    static readonly ExpressionObserver expressions = new();

    static void Visit(Race race, IObservableScalarQuery<Runner> best, IObservableLookupQuery<int, Runner> lookup, IObservableDictionaryQuery<int, Runner> lanes, IObservableCollectionQuery<Runner> all, Runner[] runners, ObservableCollection<Runner>[] others, Random random)
    {
        var limit = random.Next(30, 90);
        IObservableCollectionQuery<Runner> Make(IObservableCollectionQuery<Runner> over) =>
            random.Next(12) switch
            {
                0 => over.ObserveWhere(runner => runner.Minutes < limit),
                1 => over.ObserveOrderBy(runner => runner.Minutes),
                2 => over.ObserveConcat(race.Fast),
                3 => over.ObserveWhere(runner => runner.Friend!.Minutes < limit),
                4 => over.ObserveSelect(runner => runner.Friend!),
                5 => over.ObserveOfType<Runner>(),
                6 => over.ObserveCast<Runner>(),
                7 => over.ObserveSlice(1..^1),
                8 => over.ObserveIndividualChanges(),
                9 => over.ObserveDistinct(),
                10 => lookup[limit / 10],
                _ => over.CollectionObserver.ObserveReadOnlyList(race.Runners)
            };
        using var first = Make(all);
        using var second = Make(first);
        using var sum = second.ObserveSum(runner => runner.Minutes);
        second.CollectionChanged += (_, _) => { };
        Expect(sum.Evaluation == (null, second.ToList().Sum(runner => runner.Minutes)), "a sum differs from its elements");
        using var most = best.ObserveTransform(runner => runner.Minutes + runner.Friend!.Minutes);
        using var observed = expressions.Observe((runner, by) => runner.Friend!.Minutes * by, runners[0], limit);
        Expect(most.Evaluation == (null, runners.Max(runner => runner.Minutes) + 50) && observed.Evaluation == (null, 50 * limit), "an expression differs");
        var key = random.Next(12);
        var ofKey = lookup[key];
        Expect(ofKey == lookup[key] && ofKey.SequenceEqual(runners.Where(runner => runner.Minutes / 10 == key)), "a grouping differs");
        using var countOfKey = ofKey.ObserveCount();
        using var groups = all.ObserveGroupBy(runner => runner.Minutes % 7);
        using var firsts = groups.ObserveSelect(grouping => grouping.Key * 100 + grouping.Count);
        Expect(firsts.ToList().SequenceEqual(runners.GroupBy(runner => runner.Minutes % 7).Select(grouping => grouping.Key * 100 + grouping.Count())), "groupings differ from linq");
        using var byMinutes = all.ObserveToDictionary(runner => runner.Minutes);
        using var fastLanes = lanes.ObserveWhere((lane, runner) => runner.Minutes < limit && lane != key);
        using var ofLane = lanes.ObserveValueForOrDefault(key);
        Expect(byMinutes.Count == runners.Select(runner => runner.Minutes).Distinct().Count() && byMinutes[runners[0].Minutes] == runners[0], "a dictionary differs");
        Expect(fastLanes.Count == lanes.Count(lane => lane.Value.Minutes < limit && lane.Key != key) && ofLane.Evaluation.Result == (lanes.TryGetValue(key, out var there) ? there : null), "a dictionary's query differs");
        var other = others[random.Next(others.Length)];
        using var seldom = all.CollectionObserver.ObserveReadOnlyList(other);
        Expect(seldom.SequenceEqual(other), "a list which nobody held differs");
        using var fast = all.ObserveWhere(runner => runner.Minutes < limit);
        Expect(fast.ToList().SequenceEqual(runners.Where(runner => runner.Minutes < limit)), "a filter differs from linq");
    }

    public static int Run(int rounds, int firstSeed = 0)
    {
        var threads = Math.Max(4, Environment.ProcessorCount / 2);
        var meetings = new Meetings();
        long visits = 0;
        for (var round = firstSeed; round < firstSeed + rounds; ++round)
        {
            var random = new Random(round);
            var race = new Race([.. Enumerable.Range(0, random.Next(1, 40)).Select(_ => random.Next(30, 90))]);
            var friend = new Runner("friend", 50);
            friend.Friend = friend;
            foreach (var runner in race.Runners)
                runner.Friend = friend;
            var runners = race.Runners.ToArray();
            var others = Enumerable.Range(0, 3).Select(_ => new ObservableCollection<Runner>(runners.Take(2))).ToArray();
            var best = race.All.ObserveMaxBy(runner => runner.Minutes);
            var lookup = race.All.ObserveToLookup(runner => runner.Minutes / 10);
            var lanesOfTheApp = new ObservableDictionary<int, Runner>();
            lanesOfTheApp.AddRange(runners.Take(9).Select((runner, lane) => new KeyValuePair<int, Runner>(lane, runner)));
            var lanes = race.All.CollectionObserver.ObserveReadOnlyDictionary(lanesOfTheApp);
            var keyed = new IObservableGrouping<int, Runner>[threads];
            using var start = new Barrier(threads);
            var stays = new IObservableCollectionQuery<Runner>[threads];
            var alsoStays = new IObservableCollectionQuery<Runner>[threads];
            var work = Enumerable.Range(0, threads).Select(thread => Task.Factory.StartNew(() =>
            {
                var own = new Random(round * 1000 + thread);
                start.SignalAndWait();
                for (var i = 0; i < 20; ++i)
                {
                    meetings.During(() => Visit(race, best, lookup, lanes, race.All, runners, others, own));
                    Interlocked.Increment(ref visits);
                }
                keyed[thread] = lookup[45];
                alsoStays[thread] = race.All.CollectionObserver.ObserveReadOnlyList(others[0]);
                stays[thread] = race.All.ObserveWhere(runner => runner.Minutes < 60);
            }, TaskCreationOptions.LongRunning)).ToArray();
            if (!Task.WaitAll(work, TimeSpan.FromSeconds(60)))
            {
                Console.WriteLine($"round {round}: threads still wait for each other after a minute");
                return 1;
            }
            others[0].Add(new("late", 45));
            foreach (var query in alsoStays)
            {
                Expect(query.SequenceEqual(others[0]), $"round {round}: a list which nobody held is not followed");
                query.Dispose();
            }
            race.Runners.Add(new("late", 45));
            race.Runners.Add(new("very late", 450));
            Expect(keyed.All(grouping => grouping == keyed[0]) && keyed[0].Count == 1, $"round {round}: a grouping which was empty is not followed");
            Expect(lookup.Keys.Count() == race.Runners.Select(runner => runner.Minutes / 10).Distinct().Count(), $"round {round}: a lookup differs");
            lanesOfTheApp[2] = race.Runners[0];
            Expect(lanes[2] == race.Runners[0], $"round {round}: a dictionary is not followed");
            race.Runners[0].Minutes = race.Runners[0].Minutes < 60 ? 80 : 40;
            race.AssertIsRight($"round {round}");
            foreach (var query in stays)
            {
                Expect(query.SequenceEqual(race.Fast), $"round {round}: a query which stayed differs");
                query.Dispose();
            }
            best.Dispose();
            lookup.Dispose();
            lanes.Dispose();
            race.Ranked.Dispose();
            race.Fast.Dispose();
            Expect(!race.Runners.Append(friend).Any(runner => runner.IsHeard), $"round {round}: somebody still listens");
        }
        Console.WriteLine($"{(meetings.Met > 0 ? "held" : "not tried, since no two threads met")}: {rounds} rounds of {threads} threads, {visits:N0} visits, of which {meetings.Met:N0} found another thread at work");
        return meetings.Met > 0 ? 0 : 3;
    }
}
