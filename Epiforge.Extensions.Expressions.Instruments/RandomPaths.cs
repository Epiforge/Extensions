namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Random networks of queries over one list, whose lists of lists are exchanged meanwhile: each value over them ends at what the list gives after every change, whatever paths that comes by, and so does what it tells
/// </summary>
static class RandomPaths
{
    internal static int Run(int firstSeed, int networks)
    {
        var told = 0;
        for (var seed = firstSeed; seed < firstSeed + networks; ++seed)
            try
            {
                told += new Network(seed).Play();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"seed {seed} failed: {ex.GetType().Name} {ex.Message}");
                return 1;
            }
        Console.WriteLine($"held: seeds {firstSeed} to {firstSeed + networks - 1}, {told:N0} values told, the last one right after every change");
        return 0;
    }

    sealed class Network
    {
        internal Network(int seed)
        {
            random = new(seed);
            runners = new(Enumerable.Range(0, 3).Select(_ => Another()));
            all = observer.ObserveReadOnlyList(runners);
            lists.Add((all, () => 1));
            for (var i = 0; i < 12; ++i)
                lists.Add(AnotherList());
            for (var i = 0; i < 12; ++i)
                values.Add(AnotherValue());
        }

        readonly IObservableCollectionQuery<Runner> all;
        readonly ExpressionObserver expressions = new();
        readonly List<(IObservableCollectionQuery<Runner> List, Func<int> Times)> lists = [];
        int made;
        readonly CollectionObserver observer = new();
        readonly Random random;
        readonly ObservableRangeCollection<Runner> runners;
        readonly List<(Team Team, int Below, bool MayBeBare)> seats = [];
        readonly Dictionary<Team, Func<int>> times = [];
        readonly List<(string Kind, Func<int> Now, Func<int> Times, List<int> Told)> values = [];

        Runner Another() =>
            new($"{++made}", random.Next(1, 100));

        (IObservableCollectionQuery<Runner>, Func<int>) AnotherList()
        {
            var (one, times) = lists[random.Next(lists.Count)];
            var (other, otherTimes) = lists[random.Next(lists.Count)];
            switch (random.Next(6))
            {
                case 0:
                    return (one.ObserveWhere(runner => runner.Minutes > 0), times);
                case 1:
                    return (one.ObserveOrderBy(runner => runner.Minutes), times);
                case 2 when lists.Count < 6:
                    return (one.ObserveConcat(other), () => times() + otherTimes());
                case 3:
                    var read = AnotherSeat(lists.Count);
                    return (one.ObserveWhere(runner => read.Runners == null || ((IObservableCollectionQuery<Runner>)read.Runners).Count >= 0), times);
                default:
                    var teams = Enumerable.Range(0, random.Next(1, 4)).Select(_ => AnotherSeat(lists.Count, true)).ToArray();
                    return (observer.ObserveReadOnlyList(teams).ObserveSelectMany(team => team.Runners!), () => teams.Sum(team => this.times[team]()));
            }
        }

        /// <summary>
        /// Makes a team which has one of the lists made so far, which is exchanged for others of them later
        /// </summary>
        Team AnotherSeat(int below, bool mayBeBare = false)
        {
            var team = new Team();
            seats.Add((team, below, mayBeBare));
            Seat(team, below, mayBeBare);
            return team;
        }

        (string, Func<int>, Func<int>, List<int>) AnotherValue()
        {
            var (one, times) = lists[random.Next(lists.Count)];
            var (other, otherTimes) = lists[random.Next(lists.Count)];
            var told = new List<int>();
            switch (random.Next(6))
            {
                case 0:
                    var count = one.ObserveCount();
                    count.PropertyChanged += (_, _) => told.Add(count.Evaluation.Result);
                    return ("count", () => count.Evaluation.Result, times, told);
                case 1:
                    var joined = one.ObserveConcat(other).ObserveCount();
                    joined.PropertyChanged += (_, _) => told.Add(joined.Evaluation.Result);
                    return ("count of two", () => joined.Evaluation.Result, () => times() + otherTimes(), told);
                case 2:
                    var both = expressions.Observe(() => one.Count + other.Count);
                    both.PropertyChanged += (_, _) => told.Add(both.Evaluation.Result);
                    return ("expression", () => both.Evaluation.Result, () => times() + otherTimes(), told);
                case 3:
                    var seat = AnotherSeat(lists.Count);
                    var captured = expressions.Observe(() => (seat.Runners == null ? 0 : ((IObservableCollectionQuery<Runner>)seat.Runners).Count) + one.Count);
                    captured.PropertyChanged += (_, _) => told.Add(captured.Evaluation.Result);
                    return ("expression over what is exchanged", () => captured.Evaluation.Result, () => this.times[seat]() + times(), told);
                case 4:
                    var teams = Enumerable.Range(0, 2).Select(_ => AnotherSeat(lists.Count)).ToArray();
                    var sum = observer.ObserveReadOnlyList(teams).ObserveSum(team => team.Runners == null ? 0 : ((IObservableCollectionQuery<Runner>)team.Runners).Count);
                    var summed = expressions.Observe(() => sum.Evaluation.Result + one.Count);
                    summed.PropertyChanged += (_, _) => told.Add(summed.Evaluation.Result);
                    return ("expression over a sum of counts", () => summed.Evaluation.Result, () => teams.Sum(team => this.times[team]()) + times(), told);
                default:
                    var counted = other.ObserveCount();
                    var mixed = expressions.Observe(() => counted.Evaluation.Result + one.Count);
                    mixed.PropertyChanged += (_, _) => told.Add(mixed.Evaluation.Result);
                    return ("expression over a value", () => mixed.Evaluation.Result, () => times() + otherTimes(), told);
            }
        }

        void Edit()
        {
            switch (random.Next(4))
            {
                case 0:
                    runners.Add(Another());
                    break;
                case 1:
                    runners.InsertRange(random.Next(runners.Count + 1), Enumerable.Range(0, random.Next(1, 4)).Select(_ => Another()).ToList());
                    break;
                case 2 when runners.Count > 1:
                    runners.RemoveAt(random.Next(runners.Count));
                    break;
                default:
                    runners.Reset(Enumerable.Range(0, runners.Count + random.Next(1, 3)).Select(_ => Another()).ToList());
                    break;
            }
        }

        internal int Play()
        {
            var sum = 0;
            for (var round = 0; round < 60; ++round)
            {
                if (seats.Count > 0 && random.Next(3) == 0)
                {
                    var (team, below, mayBeBare) = seats[random.Next(seats.Count)];
                    Seat(team, below, mayBeBare);
                    foreach (var (kind, now, times, _) in values)
                        Assert.AreEqual(times() * runners.Count, now(), $"{kind} after an exchange in round {round}");
                }
                foreach (var value in values)
                    value.Told.Clear();
                Edit();
                foreach (var (kind, now, times, told) in values)
                {
                    var expected = times() * runners.Count;
                    Assert.AreEqual(expected, now(), $"{kind} after an edit in round {round}");
                    Assert.AreEqual(times() > 0, told.Count > 0, $"whether {kind} told in round {round}");
                    if (told.Count > 0)
                        Assert.AreEqual(expected, told[^1], $"what {kind} told last in round {round}");
                    sum += told.Count;
                }
            }
            return sum;
        }

        /// <summary>
        /// Gives a team one of the lists made before it, the bare list, or none
        /// </summary>
        void Seat(Team team, int below, bool mayBeBare)
        {
            var which = random.Next(-2, below);
            if (which == -1 && !mayBeBare)
                which = 0;
            times[team] = which switch
            {
                -2 => () => 0,
                -1 => () => 1,
                _ => lists[which].Times
            };
            team.Runners = which switch
            {
                -2 => null,
                -1 => runners,
                _ => lists[which].List
            };
        }
    }
}
