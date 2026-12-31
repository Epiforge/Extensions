namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Edits races at random, some edits inside others, and compares the queries with LINQ after each
/// </summary>
/// <remarks>
/// Nothing is edited inside the replacement of a range, which the list takes in two steps, the second at an index it settled before the first.
/// </remarks>
static class RandomEdits
{
    public static int Run(int firstSeed, int races)
    {
        long edits = 0, nested = 0;
        for (var seed = firstSeed; seed < firstSeed + races; ++seed)
            try
            {
                Play(new(seed), ref edits, ref nested);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"seed {seed} failed after {edits:N0} edits: {ex.GetType().Name} {ex.Message}\n{ex.StackTrace}");
                return 1;
            }
        Console.WriteLine($"held: seeds {firstSeed} to {firstSeed + races - 1}, {edits:N0} edits and {nested:N0} more inside them");
        return edits > 0 && nested > 0 ? 0 : 3;
    }

    static void Play(Random random, ref long edits, ref long nested)
    {
        var size = random.Next(4) switch { 0 => 3, 1 => 12, 2 => 300, _ => 1200 };
        var race = new Race([.. Enumerable.Range(0, random.Next(size)).Select(_ => random.Next(30, 90))]);
        var inside = 0L;
        var budget = 0;
        void Disturb()
        {
            if (budget == 0 || random.Next(4) > 0)
                return;
            --budget;
            ++inside;
            Edit(random, race.Runners, size, ref budget);
        }
        var others = new Others(race, random, Disturb);
        race.Fast.CollectionChanged += (_, _) => Disturb();
        race.Ranked.CollectionChanged += (_, _) => Disturb();
        race.Fast.PropertyChanged += (_, _) => Disturb();
        for (var i = 0; i < 200; ++i)
        {
            var isNesting = random.Next(3) == 0;
            budget = isNesting ? 3 : 0;
            Runner? asked = null;
            if (isNesting && race.Runners.Count > 0 && random.Next(2) == 0)
            {
                asked = race.Runners[random.Next(race.Runners.Count)];
                asked.Asked = Disturb;
            }
            Edit(random, race.Runners, size, ref budget);
            if (asked is not null)
                asked.Asked = null;
            if (random.Next(3) == 0)
            {
                budget = isNesting ? 3 : 0;
                others.Change();
            }
            if (size < 300 || i % 20 == 0)
            {
                race.AssertIsRight($"edit {i}");
                others.AssertAreRight($"edit {i}");
            }
            ++edits;
        }
        budget = 0;
        race.AssertIsRight("the last edit");
        others.Dispose();
        nested += inside;
    }

    /// <summary>
    /// Further queries over the same runners, which come and go, reach to other runners, and throw for some
    /// </summary>
    sealed class Others :
        IDisposable
    {
        public Others(Race race, Random random, Action disturb)
        {
            this.disturb = disturb;
            this.race = race;
            this.random = random;
            none = race.All.CollectionObserver.ObserveReadOnlyList(Array.Empty<Runner>());
            slowest = race.All.ObserveWhere(runner => runner.Minutes > 70);
            friends = [.. Enumerable.Range(0, 4).Select(i => new Runner(i == 0 ? null : new string('x', i), random.Next(30, 90)))];
            teams = [.. Enumerable.Range(0, random.Next(6)).Select(_ => new Team(RandomList()))];
            for (var i = 0; i < kinds.Length; ++i)
                Make(i);
            sum = made[6].Query.ObserveSum(runner => runner.Minutes);
            best = race.Ranked.ObserveFirstOrDefault();
            fold = made[10].Query.ObserveAggregate(() => 7, (hash, runner) => hash * 31 + (runner.Name?.Length ?? 0), hash => hash);
            greatest = made[10].Query.ObserveMax(runner => runner.Minutes * friends[3].Minutes % 97);
            least = race.All.ObserveMinBy(runner => runner.Minutes);
            mean = race.Fast.ObserveAverage(runner => (int?)(runner.Minutes % 7 == 0 ? null : runner.Minutes));
            areAll = race.All.ObserveAll(runner => runner.Minutes < 88);
            last = race.All.ObserveLastOrDefault(runner => runner.Minutes > 70);
            counts = [.. new[] { 5, 9, 11, 18, 19, 20, 21, 23, 24, 26, 27, 28, 29, 30, 31, 32, 33, 34 }.Select(kind => (kind, made[kind].Query.ObserveSum(runner => runner.Minutes), made[kind].Query.ObserveFirstOrDefault()))];
            average = race.All.ObserveAverage(runner => (double)runner.Minutes);
            under = race.All.ObserveWhere(runner => runner.Minutes < average.Evaluation.Result);
            underAverage = under.ObserveSum(runner => runner.Minutes);
            (fast, slow) = (race.All.ObserveWhere(runner => runner.Minutes < 60), race.All.ObserveWhere(runner => runner.Minutes >= 60));
            both = observer.Observe(() => fast.Count + slow.Count);
            twice = race.All.ObserveConcat(race.All).ObserveCount();
            swapped = new(null);
            Swap();
            overSwapped = observer.Observe(() => ((IObservableCollectionQuery<Runner>)swapped.Runners!).Count * 1000 + slowest.Count);
            sumOverSwapped = race.All.CollectionObserver.ObserveReadOnlyList(new[] { swapped }).ObserveSum(team => ((IObservableCollectionQuery<Runner>)team.Runners!).Count * 1000 + slowest.Count);
            lanes = [];
            allLanes = race.All.CollectionObserver.ObserveReadOnlyDictionary(lanes);
            fastLanes = allLanes.ObserveWhere((lane, runner) => runner.Minutes < 60 && lane != 3);
            fifth = fastLanes.ObserveValueForOrDefault(5);
            lanesTold = [];
            fastLanesTold = [];
            Follow(allLanes, lanesTold);
            Follow(fastLanes, fastLanesTold);
            friendOfBest = best.ObserveTransform(runner => runner.Friend!.Minutes);
            chosen = new ExpressionObserver().Observe((captain, other) => captain.Friend != null && captain.Friend.Minutes < 60 ? captain.Friend.Name!.Length : other.Minutes, friends[2], friends[3]);
            chosenTold = chosen.Evaluation.Result;
            chosen.PropertyChanged += (_, _) => chosenTold = chosen.Evaluation.Result;
            chosen.PropertyChanged += (_, _) => disturb();
        }

        readonly IObservableDictionaryQuery<int, Runner> allLanes;
        readonly Action disturb;
        readonly IObservableExpression<int> overSwapped;
        readonly IObservableScalarQuery<int> sumOverSwapped;
        readonly Team swapped;
        int taken;
        readonly IObservableDictionaryQuery<int, Runner> fastLanes;
        readonly Dictionary<int, Runner> fastLanesTold;
        readonly IObservableScalarQuery<Runner> fifth;
        readonly ObservableDictionary<int, Runner> lanes;
        readonly Dictionary<int, Runner> lanesTold;
        readonly IObservableCollectionQuery<Runner> slowest;
        readonly Runner[] friends;
        readonly List<IDisposable> inner = [];
        readonly IObservableCollectionQuery<Runner> none;
        readonly (Func<Others, IObservableCollectionQuery<Runner>> Make, Func<Others, IEnumerable<Runner>> Expect)[] kinds =
        [
            (others => others.race.All.ObserveWhere(runner => runner.Minutes >= 60), others => others.race.Runners.Where(runner => runner.Minutes >= 60)),
            (others => others.race.All.ObserveWhere(runner => runner.Friend != null && runner.Friend.Minutes < 60), others => others.race.Runners.Where(runner => runner.Friend != null && runner.Friend.Minutes < 60)),
            (others => others.Within(others.friends[3]), others => others.race.Runners.Where(runner => runner.Minutes < others.friends[3].Minutes)),
            (others => others.race.All.ObserveWhere(runner => runner.Friend!.Name!.Length > 1), others => others.race.Runners.Where(runner => runner.Friend?.Name is { Length: > 1 })),
            (others => others.race.All.ObserveOrderBy(runner => runner.Friend!.Name!.Length), others => others.race.Runners.Where(runner => runner.Friend?.Name is not null).OrderBy(runner => runner.Friend!.Name!.Length)),
            (others => others.Pinning(others.friends[2]), others => others.race.Runners.OrderByDescending(runner => runner == others.friends[2].Friend).ThenBy(runner => runner.Minutes / 20)),
            (others => others.race.Fast.ObserveConcat(others.slowest), others => others.race.Runners.Where(runner => runner.Minutes < 60).Concat(others.race.Runners.Where(runner => runner.Minutes > 70))),
            (others => others.race.Fast.ObserveConcat(others.race.Fast), others => others.race.Runners.Where(runner => runner.Minutes < 60).Concat(others.race.Runners.Where(runner => runner.Minutes < 60))),
            (others => others.BelowTheMean(others.race.All.CollectionObserver, others.friends), others => others.race.Runners.Where(runner => runner.Minutes * others.friends.Length < others.friends.Sum(friend => friend.Minutes))),
            (others => others.Shuffled(others.friends[1]), others => others.race.Runners.OrderBy(runner => runner.Minutes * others.friends[1].Minutes % 97)),
            (others => others.Nested(), others => others.race.Runners.Concat(others.race.Runners.Where(runner => runner.Minutes < 60)).Concat(others.race.Runners.Where(runner => runner.Minutes > 70)).Concat(others.race.Runners).Concat(others.race.Runners.Where(runner => runner.Minutes < 60)).Concat(others.race.Runners.Where(runner => runner.Minutes > 70))),
            (others => others.Nested().ObserveOrderBy(runner => runner.Minutes / 20), others => others.kinds[10].Expect(others).OrderBy(runner => runner.Minutes / 20)),
            (others => others.race.Ranked.ObserveOrderBy(runner => runner.Minutes % 3, true), others => others.race.Runners.Where(runner => runner.Minutes < 60).OrderBy(runner => runner.Minutes).OrderByDescending(runner => runner.Minutes % 3)),
            (others => others.Nested().ObserveWhere(runner => runner.Minutes < others.friends[3].Minutes), others => others.kinds[10].Expect(others).Where(runner => runner.Minutes < others.friends[3].Minutes)),
            (others => others.Friends(others.race.All), others => others.race.Runners.Select(runner => runner.Friend ?? others.friends[1].Friend ?? runner)),
            (others => others.Friends(others.race.All).ObserveWhere(friend => friend.Minutes < 60), others => others.kinds[14].Expect(others).Where(friend => friend.Minutes < 60)),
            (others => others.Friends(others.Nested()).ObserveOrderBy(friend => friend.Minutes / 20), others => others.kinds[10].Expect(others).Select(runner => runner.Friend ?? others.friends[1].Friend ?? runner).OrderBy(friend => friend.Minutes / 20)),
            (others => others.Retyped(others.race.Ranked), others => others.race.Runners.Where(runner => runner.Minutes < 60).OrderBy(runner => runner.Minutes)),
            (others => others.race.All.ObserveTake(5), others => others.race.Runners.Take(5)),
            (others => others.race.Ranked.ObserveSkip(-4), others => others.kinds[17].Expect(others).TakeLast(4)),
            (others => others.Held(others.Nested().ObserveSlice(2..^3)).ObserveOrderBy(runner => runner.Minutes / 20), others => others.kinds[10].Expect(others).Skip(2).SkipLast(3).OrderBy(runner => runner.Minutes / 20)),
            (others => others.Held(others.race.All.ObserveIndividualChanges()).ObserveTake(-2), others => others.race.Runners.SkipLast(2)),
            (others => others.Held(others.race.Fast.ObservePrepend(others.friends[0])).ObserveAppend(others.friends[1]), others => others.race.Runners.Where(runner => runner.Minutes < 60).Prepend(others.friends[0]).Append(others.friends[1])),
            (others => others.Teams(), others => others.teams.SelectMany(team => team.Runners ?? [])),
            (others => others.Held(others.Teams()).ObserveOrderBy(runner => runner.Minutes / 20), others => others.kinds[23].Expect(others).OrderBy(runner => runner.Minutes / 20)),
            (others => others.Held(others.Held(others.Teams()).ObserveConcat(others.race.Fast)).ObserveWhere(runner => runner.Minutes < others.friends[3].Minutes), others => others.kinds[23].Expect(others).Concat(others.race.Runners.Where(runner => runner.Minutes < 60)).Where(runner => runner.Minutes < others.friends[3].Minutes)),
            (others => others.WithFriends(others.friends[1]), others => others.race.Runners.SelectMany(runner => runner.Minutes < others.friends[1].Minutes ? new[] { runner, runner.Friend ?? runner } : [])),
            (others => others.FastOfTeams(others.friends[2]), others => others.teams.SelectMany(team => (team.Runners ?? []).Where(runner => runner.Minutes < others.friends[2].Minutes).OrderBy(runner => runner.Minutes / 10))),
            (others => others.Held(others.race.All.ObserveGroupBy(runner => runner.Minutes / 10)).ObserveSelectMany(grouping => grouping), others => others.race.Runners.GroupBy(runner => runner.Minutes / 10).SelectMany(grouping => grouping)),
            (others => others.Held(others.race.All.ObserveToLookup(runner => runner.Minutes / 20))[3].ObserveOrderBy(runner => runner.Minutes % 7), others => others.race.Runners.Where(runner => runner.Minutes / 20 == 3).OrderBy(runner => runner.Minutes % 7)),
            (others => others.Held(others.Friends(others.race.All)).ObserveDistinct(), others => others.kinds[14].Expect(others).Distinct()),
            (others => others.Held(others.Nested()).ObserveDistinct(), others => others.race.Runners.Distinct()),
            (others => others.Crowded(others.friends[1]), others => others.race.Runners.GroupBy(runner => runner.Minutes % (others.friends[1].Minutes / 10)).Where(grouping => grouping.Count() > 1).SelectMany(grouping => grouping)),
            (others => others.Held(others.Held(others.Nested()).ObserveGroupBy(runner => runner.Friend)).ObserveSelect(grouping => grouping[0]), others => others.kinds[10].Expect(others).GroupBy(runner => runner.Friend).Select(grouping => grouping.First())),
            (others => others.Held(others.race.Ranked.ObserveToLookup(runner => runner.Minutes / 10)).ObserveSelectMany(grouping => grouping), others => others.kinds[17].Expect(others)),
            (others => others.ByKey(others.friends[1]).ObserveToCollection(), others => others.race.Runners.GroupBy(runner => runner.Minutes % others.friends[1].Minutes).Select(grouping => grouping.First())),
            (others => others.Held(others.ByKey(others.friends[1]).ObserveWhere((_, runner) => runner.Minutes < 60)).ObserveToCollection(), others => others.kinds[35].Expect(others).Where(runner => runner.Minutes < 60)),
            (others => others.Held(others.ByKey(others.friends[2]).ObserveSelect((key, _) => key / 7, (_, runner) => runner)).ObserveToCollection((_, runner) => runner), others => others.race.Runners.GroupBy(runner => runner.Minutes % others.friends[2].Minutes).GroupBy(grouping => grouping.Key / 7).Select(grouping => grouping.First().First()))
        ];
        readonly (IObservableCollectionQuery<Runner> Query, Follower<Runner> Follower)[] made = new (IObservableCollectionQuery<Runner>, Follower<Runner>)[38];
        readonly IObservableScalarQuery<Runner> best;
        readonly IObservableExpression<Runner, Runner, int> chosen;
        int chosenTold;
        readonly (int Kind, IObservableScalarQuery<int> Sum, IObservableScalarQuery<Runner> First)[] counts;
        readonly IObservableScalarQuery<double> average;
        readonly IObservableExpression<int> both;
        readonly IObservableScalarQuery<int> friendOfBest;
        readonly IObservableCollectionQuery<Runner> fast;
        readonly ExpressionObserver observer = new();
        readonly IObservableCollectionQuery<Runner> slow;
        readonly IObservableScalarQuery<int> twice;
        readonly ObservableRangeCollection<Team> teams;
        readonly IObservableCollectionQuery<Runner> under;
        readonly IObservableScalarQuery<int> underAverage;
        readonly IObservableScalarQuery<Runner> last;
        readonly IObservableScalarQuery<bool> areAll;
        readonly IObservableScalarQuery<int> fold;
        readonly IObservableScalarQuery<int> greatest;
        readonly IObservableScalarQuery<Runner> least;
        readonly IObservableScalarQuery<int?> mean;
        readonly IObservableScalarQuery<int> sum;
        readonly Race race;
        readonly Random random;

        public void AssertAreRight(string after)
        {
            for (var i = 0; i < kinds.Length; ++i)
            {
                var expected = kinds[i].Expect(this).ToList();
                var actual = made[i].Query.ToList();
                CollectionAssert.AreEqual(expected, actual, $"kind {i}, {after}");
                CollectionAssert.AreEqual(actual, made[i].Follower.Copy, $"who followed kind {i}, {after}");
            }
            Assert.AreEqual(kinds[6].Expect(this).Sum(runner => runner.Minutes), sum.Evaluation.Result, $"sum, {after}");
            Assert.AreSame(kinds[17].Expect(this).FirstOrDefault(), best.Evaluation.Result, $"best, {after}");
            var minutes = race.All.Select(runner => runner.Minutes).ToArray();
            Assert.AreEqual(minutes.Length, both.Evaluation.Result, $"both, {after}");
            var over = Math.Min(taken, minutes.Length) * 1000 + race.Runners.Count(runner => runner.Minutes > 70);
            Assert.AreEqual((over, over), (overSwapped.Evaluation.Result, sumOverSwapped.Evaluation.Result), $"over what is swapped, {after}");
            var fastOnes = lanes.Where(pair => pair.Value.Minutes < 60 && pair.Key != 3).ToList();
            CollectionAssert.AreEquivalent(lanes.ToList(), allLanes.ToList(), $"lanes, {after}");
            CollectionAssert.AreEquivalent(lanes.ToList(), lanesTold.ToList(), $"lanes as told, {after}");
            CollectionAssert.AreEquivalent(fastOnes, fastLanes.ToList(), $"fast lanes, {after}");
            CollectionAssert.AreEquivalent(fastOnes, fastLanesTold.ToList(), $"fast lanes as told, {after}");
            Assert.AreSame(fastOnes.FirstOrDefault(pair => pair.Key == 5).Value, fifth.Evaluation.Result, $"the fifth lane, {after}");
            Assert.AreEqual(minutes.Length * 2, twice.Evaluation.Result, $"twice, {after}");
            Assert.AreEqual(minutes.Length == 0 ? 0 : minutes.Where(one => one < minutes.Average()).Sum(), underAverage.Evaluation.Result, $"under the average, {after}");
            foreach (var (kind, total, first) in counts)
            {
                Assert.AreEqual(kinds[kind].Expect(this).Sum(runner => runner.Minutes), total.Evaluation.Result, $"sum of kind {kind}, {after}");
                Assert.AreSame(kinds[kind].Expect(this).FirstOrDefault(), first.Evaluation.Result, $"first of kind {kind}, {after}");
            }
            Assert.AreEqual(kinds[17].Expect(this).FirstOrDefault()?.Friend?.Minutes ?? 0, friendOfBest.Evaluation.Result, $"friend of the best, {after}");
            var isChosen = friends[2].Friend is { Minutes: < 60 };
            Assert.AreEqual(isChosen ? friends[2].Friend!.Name?.Length ?? 0 : friends[3].Minutes, chosen.Evaluation.Result, $"chosen, {after}");
            Assert.AreEqual(isChosen && friends[2].Friend!.Name is null, chosen.Evaluation.Fault is not null, $"chosen's fault, {after}");
            Assert.AreEqual(chosen.Evaluation.Result, chosenTold, $"chosen as told, {after}");
            Assert.AreSame(race.Runners.LastOrDefault(runner => runner.Minutes > 70), last.Evaluation.Result, $"last, {after}");
            var nested = kinds[10].Expect(this).ToList();
            Assert.AreEqual(nested.Aggregate(7, (hash, runner) => hash * 31 + (runner.Name?.Length ?? 0)), fold.Evaluation.Result, $"fold, {after}");
            Assert.AreEqual(nested.Select(runner => runner.Minutes * friends[3].Minutes % 97).DefaultIfEmpty().Max(), greatest.Evaluation.Result, $"greatest, {after}");
            Assert.AreEqual(race.Runners.Select(runner => (int?)runner.Minutes).Min(), least.Evaluation.Result?.Minutes, $"least, {after}");
            Assert.AreEqual((int?)race.Runners.Where(runner => runner.Minutes < 60).Average(runner => (int?)(runner.Minutes % 7 == 0 ? null : runner.Minutes)), mean.Evaluation.Result, $"mean, {after}");
            Assert.AreEqual(race.Runners.All(runner => runner.Minutes < 88), areAll.Evaluation.Result, $"all, {after}");
            var faults = race.Runners.Count(runner => runner.Friend?.Name is null);
            Assert.AreEqual(faults, made[4].Query.OperationFault switch { null => 0, AggregateException several => several.InnerExceptions.Count, _ => 1 }, $"faults, {after}");
        }

        ObservableRangeCollection<Runner> RandomList() =>
            [.. Enumerable.Range(0, random.Next(5)).Select(_ => RandomRunner())];

        Runner RandomRunner() =>
            random.Next(3) == 0 || race.Runners.Count == 0 ? friends[random.Next(friends.Length)] : race.Runners[random.Next(race.Runners.Count)];

        void ChangeTeams()
        {
            if (teams.Count == 0 || random.Next(8) == 0)
            {
                teams.Insert(random.Next(teams.Count + 1), new(RandomList()));
                return;
            }
            var team = teams[random.Next(teams.Count)];
            switch (random.Next(10))
            {
                case 0: teams.Move(random.Next(teams.Count), random.Next(teams.Count)); return;
                case 1: teams.Remove(team); return;
                case 2: team.Runners = teams[random.Next(teams.Count)].Runners; return;
                case 3: team.Runners = random.Next(3) switch { 0 => null, 1 => RandomList().ToArray(), _ => RandomList() }; return;
                case 4: teams.Reset(Enumerable.Range(0, random.Next(6)).Select(_ => new Team(RandomList()))); return;
            }
            if (team.Runners is not ObservableRangeCollection<Runner> list)
                return;
            var at = random.Next(list.Count + 1);
            switch (random.Next(5))
            {
                case 0: list.InsertRange(at, RandomList()); break;
                case 1: list.Reset(RandomList()); break;
                case 2 when at < list.Count: list.RemoveRange(at, random.Next(list.Count - at + 1)); break;
                case 3 when at < list.Count: list.Move(at, random.Next(list.Count)); break;
                case 4 when at < list.Count: list[at] = RandomRunner(); break;
                default: list.Insert(at, RandomRunner()); break;
            }
        }

        IObservableDictionaryQuery<int, Runner> ByKey(Runner by) =>
            Held(race.All.ObserveToDictionary(runner => runner.Minutes % by.Minutes));

        /// <summary>
        /// Puts another query in the place of one, which is disposed of before or after
        /// </summary>
        void Swap()
        {
            var before = (IDisposable?)swapped.Runners;
            var isFirst = random.Next(2) == 0;
            if (isFirst)
                before?.Dispose();
            taken = random.Next(1, 9);
            var next = race.All.ObserveTake(taken);
            next.CollectionChanged += (_, _) =>
            {
                if (swapped.Runners == next && random.Next(3) == 0)
                    Swap();
            };
            swapped.Runners = next;
            if (!isFirst)
                before?.Dispose();
        }

        void ChangeLanes()
        {
            var lane = random.Next(12);
            switch (random.Next(8))
            {
                case 0: lanes.Remove(lane); break;
                case 1: lanes.RemoveRange(lanes.Keys.Where(_ => random.Next(2) == 0).ToList()); break;
                case 2 when random.Next(4) == 0: lanes.Reset(Enumerable.Range(lane, 3).ToDictionary(one => one, _ => RandomRunner())); break;
                case 3 when random.Next(4) == 0: lanes.Clear(); break;
                case 4: lanes.AddRange(Enumerable.Range(0, 12).Where(one => !lanes.ContainsKey(one) && random.Next(3) == 0).Select(one => new KeyValuePair<int, Runner>(one, RandomRunner())).ToList()); break;
                default: lanes[lane] = RandomRunner(); break;
            }
        }

        /// <summary>
        /// Keeps a copy of a dictionary from its announcements alone, which may name no key it has or hasn't by mistake
        /// </summary>
        void Follow(IObservableDictionaryQuery<int, Runner> query, Dictionary<int, Runner> copy)
        {
            ((INotifyDictionaryChanged<int, Runner>)query).DictionaryChanged += (_, e) =>
            {
                if (e.Action == NotifyDictionaryChangedAction.Reset)
                {
                    copy.Clear();
                    foreach (var (lane, runner) in query)
                        copy.Add(lane, runner);
                }
                foreach (var (lane, runner) in e.OldItems)
                    Assert.IsTrue(copy.Remove(lane, out var before) && before == runner, "what left was there");
                foreach (var (lane, runner) in e.NewItems)
                    copy.Add(lane, runner);
                for (var lane = 0; lane < 16; ++lane)
                    Assert.AreEqual((copy.TryGetValue(lane, out var there), there), (query.TryGetValue(lane, out var found), found), "what is found is as told");
                disturb();
            };
        }

        IObservableCollectionQuery<Runner> Teams() =>
            race.All.CollectionObserver.ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!);

        IObservableCollectionQuery<Runner> WithFriends(Runner limit) =>
            race.All.ObserveSelectMany(runner => runner.Minutes < limit.Minutes ? new[] { runner, runner.Friend ?? runner } : null!);

        IObservableCollectionQuery<Runner> Crowded(Runner by) =>
            Held(Held(race.All.ObserveGroupBy(runner => runner.Minutes % (by.Minutes / 10))).ObserveWhere(grouping => grouping.Count > 1)).ObserveSelectMany(grouping => grouping);

        IObservableCollectionQuery<Runner> FastOfTeams(Runner limit)
        {
            var observer = race.All.CollectionObserver;
            return observer.ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners == null ? null! : observer.ObserveReadOnlyList((IReadOnlyList<Runner>)team.Runners).ObserveWhere(runner => runner.Minutes < limit.Minutes).ObserveOrderBy(runner => runner.Minutes / 10));
        }

        public void Change()
        {
            if (random.Next(3) == 0)
            {
                ChangeLanes();
                return;
            }
            if (random.Next(3) == 0)
            {
                ChangeTeams();
                return;
            }
            switch (random.Next(6))
            {
                case 0:
                    var kind = random.Next(kinds.Length);
                    made[kind].Query.Dispose();
                    Make(kind);
                    break;
                case 1 when race.Runners.Count > 0:
                    friends[2].Friend = race.Runners[random.Next(race.Runners.Count)];
                    break;
                case 5:
                    friends[1].Friend = random.Next(3) is var lent && lent < 2 ? friends[lent * 3] : null;
                    break;
                case 2:
                    friends[random.Next(friends.Length)].Minutes = random.Next(30, 90);
                    break;
                case 3:
                    friends[random.Next(friends.Length)].Name = random.Next(4) is var length && length > 0 ? new string('y', length) : null;
                    break;
                default:
                    if (race.Runners.Count > 0)
                        race.Runners[random.Next(race.Runners.Count)].Friend = random.Next(5) is var friend && friend < friends.Length ? friends[friend] : null;
                    break;
            }
        }

        public void Dispose()
        {
            foreach (var (query, _) in made)
                query.Dispose();
            foreach (var one in new IDisposable[] { overSwapped, sumOverSwapped, (IDisposable)swapped.Runners!, fifth, fastLanes, allLanes, areAll, chosen, friendOfBest, fold, greatest, least, mean, both, fast, slow, twice, underAverage, under, average })
                one.Dispose();
            foreach (var (_, total, first) in counts)
            {
                total.Dispose();
                first.Dispose();
            }
            sum.Dispose();
            best.Dispose();
            last.Dispose();
            slowest.Dispose();
            foreach (var one in inner)
                one.Dispose();
            race.Ranked.Dispose();
            race.Fast.Dispose();
            Assert.IsFalse(race.Runners.Concat(friends).Any(runner => runner.IsHeard), "nobody listens any more");
        }

        void Make(int kind)
        {
            var query = kinds[kind].Make(this);
            var follower = new Follower<Runner>(query);
            made[kind] = (query, follower);
            void AssertIsAsTold()
            {
                CollectionAssert.AreEqual(follower.Copy, query.ToList(), $"as told, kind {kind}");
                Assert.AreEqual(follower.Copy.Count, query.Count, $"count as told, kind {kind}");
                for (var i = 0; i < 3 && query.Count > 0; ++i)
                {
                    var at = random.Next(query.Count);
                    Assert.AreSame(follower.Copy[at], query[at], $"at {at} as told, kind {kind}");
                }
            }
            query.CollectionChanged += (_, _) => AssertIsAsTold();
            query.PropertyChanging += (_, _) => AssertIsAsTold();
            query.CollectionChanged += (_, _) => disturb();
        }

        IObservableCollectionQuery<Runner> BelowTheMean(ICollectionObserver observer, Runner[] those) =>
            race.All.ObserveWhere(runner => runner.Minutes * those.Length < observer.ObserveReadOnlyList(those).ObserveSum(friend => friend.Minutes).Evaluation.Result);

        TQuery Held<TQuery>(TQuery query)
            where TQuery : IDisposable
        {
            inner.Add(query);
            return query;
        }

        IObservableCollectionQuery<Runner> Friends(IObservableCollectionQuery<Runner> runners) =>
            Friends(runners, friends[1]);

        IObservableCollectionQuery<Runner> Friends(IObservableCollectionQuery<Runner> runners, Runner lender) =>
            Held(runners.ObserveSelect(runner => runner.Friend ?? lender.Friend ?? runner));

        IObservableCollectionQuery<Runner> Retyped(IObservableCollectionQuery<Runner> runners)
        {
            var things = runners.ObserveCast<object>();
            inner.Add(things);
            return things.ObserveOfType<Runner>();
        }

        IObservableCollectionQuery<Runner> Nested()
        {
            var nested = race.All;
            foreach (var next in new[] { race.Fast, slowest, race.All, race.Fast, slowest, none })
                inner.Add(nested = nested.ObserveConcat(next));
            return nested;
        }

        IObservableCollectionQuery<Runner> Pinning(Runner captain) =>
            race.All.ObserveOrderBy((runner => runner == captain.Friend, true), (runner => runner.Minutes / 20, false));

        IObservableCollectionQuery<Runner> Shuffled(Runner factor) =>
            race.All.ObserveOrderBy(runner => runner.Minutes * factor.Minutes % 97);

        IObservableCollectionQuery<Runner> Within(Runner limit) =>
            race.All.ObserveWhere(runner => runner.Minutes < limit.Minutes);
    }

    static void Edit(Random random, ObservableRangeCollection<Runner> runners, int size, ref int budget)
    {
        Runner Late() => new("late", random.Next(30, 90));
        Runner[] Several() => [.. Enumerable.Range(0, random.Next(1, 6)).Select(_ => Late())];
        if (runners.Count == 0)
        {
            runners.AddRange(Several());
            return;
        }
        var at = random.Next(runners.Count);
        var few = random.Next(1, Math.Min(6, runners.Count - at + 1));
        switch (random.Next(runners.Count > size ? 4 : 0, 14))
        {
            case 0: runners.Insert(at, Late()); break;
            case 1: runners.Add(Late()); break;
            case 2: runners.InsertRange(at, Several()); break;
            case 3:
                var allowed = budget;
                budget = 0;
                runners.ReplaceRange(at, few, Several());
                budget = allowed;
                break;
            case 4: runners.RemoveAt(at); break;
            case 5: runners.RemoveRange(at, few); break;
            case 6: runners[at] = Late(); break;
            case 7: runners.Move(at, random.Next(runners.Count)); break;
            case 8: runners.MoveRange(at, random.Next(runners.Count - few + 1), few); break;
            case 9 when random.Next(10) == 0: runners.Reset(Several()); break;
            default: runners[at].Minutes = random.Next(30, 90); break;
        }
    }
}
