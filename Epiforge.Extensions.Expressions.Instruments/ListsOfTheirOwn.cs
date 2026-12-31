namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Threads of one observer, and of another over the same lists, each change a list of their own at once, and in their handlers, as others do outside of any, make, read and let go of equal queries over a list which nobody changes, the elements of which their own lists may have too; between rounds that one changes, and whatever stayed follows it
/// </summary>
static class ListsOfTheirOwn
{
    const int Changes = 60;
    const int Changing = 4;
    const int Quiet = 2;

    static void Expect(IEnumerable<int> shown, IEnumerable<int> right, string what)
    {
        var (those, these) = (string.Join(' ', shown), string.Join(' ', right));
        if (those != these)
            throw new InvalidOperationException($"{what}: [{those}] and not [{these}]");
    }

    internal static int Run(int seed, int rounds)
    {
        var meetings = 0L;
        var visits = 0L;
        for (var round = seed; round < seed + rounds; ++round)
            try
            {
                Play(round, ref meetings, ref visits);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"round {round} failed: {ex.GetBaseException()}");
                return 1;
            }
        Console.WriteLine($"{(meetings > 0 ? "held" : "not tried, since no two threads met")}: {rounds} rounds, {visits:N0} times equal queries were asked for, of which {meetings:N0} found another thread at it");
        return meetings > 0 ? 0 : 3;
    }

    static void Play(int round, ref long meetings, ref long visits)
    {
        var world = new World(round);
        for (var turn = 0; turn < 3; ++turn)
        {
            using var start = new Barrier(Changing + Quiet);
            var threads = Enumerable.Range(0, Changing + Quiet).Select(which => Task.Factory.StartNew(() =>
            {
                start.SignalAndWait();
                if (which < Changing)
                    world.Change(which, new(round * 100 + turn * 10 + which));
                else
                    world.Watch(new(round * 100 + turn * 10 + which));
            }, TaskCreationOptions.LongRunning)).ToArray();
            if (!Task.WaitAll(threads, TimeSpan.FromSeconds(60)))
                throw new TimeoutException("threads still wait for each other after a minute");
            world.ChangeTheThird();
        }
        world.End();
        meetings += world.Meetings;
        visits += world.Visits;
    }

    sealed class World
    {
        internal World(int seed)
        {
            random = new(seed);
            foreach (var one in new[] { observer, elsewhere })
                one.UnhandledException += (_, e) =>
                {
                    e.Handled = true;
                    if (e.Kind != ObserverFaultKind.EventAccessor)
                        faults.Enqueue(e.Exception);
                };
            for (var i = 0; i < 12; ++i)
                third.Add(Shared());
            for (var i = 0; i < Changing; ++i)
            {
                var list = new ObservableCollection<Runner>(Enumerable.Range(0, 5).Select(number => new Runner($"{number}", random.Next(10))));
                own.Add(list);
                using var all = observer.ObserveReadOnlyList(list);
                var fast = all.ObserveWhere(runner => runner.Minutes < 5);
                var those = fast.ObserveSelectMany(runner => Below(runner.Minutes));
                ownQueries.Add((fast, those));
                list.Add(new("stubborn", 9) { Refuses = true });
                groups.Add(all.ObserveGroupBy(runner => runner.Minutes));
                stay.Add([]);
                var captain = new Runner("captain", 1);
                observed.Add((captain, observer.ExpressionObserver.Observe(runner => runner.Minutes * 2, captain)));
            }
        }

        readonly ConcurrentQueue<Exception> faults = new();
        readonly List<IObservableCollectionQuery<IObservableGrouping<int, Runner>>> groups = [];
        int inside;
        internal long Meetings;
        readonly CollectionObserver observer = new();
        readonly CollectionObserver elsewhere = new();
        readonly List<(Runner Captain, IObservableExpression<Runner, int> Twice)> observed = [];
        readonly List<ObservableCollection<Runner>> own = [];
        readonly List<(IObservableCollectionQuery<Runner> Fast, IObservableCollectionQuery<Runner> Those)> ownQueries = [];
        readonly Random random;
        readonly HashSet<Runner> shared = new(ReferenceEqualityComparer.Instance);
        readonly List<List<(IObservableCollectionQuery<Runner> Query, Func<IEnumerable<int>> Right)>> stay = [];
        readonly ObservableCollection<Runner> third = [];
        internal long Visits;

        /// <summary>
        /// Asks for one of a few queries over the third list
        /// </summary>
        (IObservableCollectionQuery<Runner> Query, Func<IEnumerable<int>> Right) Ask(Random random)
        {
            using var all = observer.ObserveReadOnlyList(third);
            switch (random.Next(4))
            {
                case 0:
                    return (all.ObserveWhere(runner => runner.Minutes > 3), () => third.Where(runner => runner.Minutes > 3).Select(runner => runner.Minutes));
                case 1:
                    using (var some = all.ObserveWhere(runner => runner.Minutes > 3))
                        return (some.ObserveOrderBy(runner => runner.Minutes), () => third.Where(runner => runner.Minutes > 3).Select(runner => runner.Minutes).Order());
                case 2:
                    var least = random.Next(3);
                    return (all.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.GreaterThan(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Constant(least)), runner)), () => third.Where(one => one.Minutes > least).Select(one => one.Minutes));
                default:
                    return (Below(5), () => third.Where(runner => runner.Minutes < 5).Select(runner => runner.Minutes));
            }
        }

        static readonly ParameterExpression runner = Expression.Parameter(typeof(Runner));

        [return: DisposeWhenDiscarded]
        IObservableCollectionQuery<Runner> Below(int minutes)
        {
            using var all = observer.ObserveReadOnlyList(third);
            return all.ObserveWhere(runner => runner.Minutes < minutes);
        }

        internal void Change(int which, Random random)
        {
            var (list, (fast, those)) = (own[which], ownQueries[which]);
            using var all = observer.ObserveReadOnlyList(list);
            using var allElsewhere = elsewhere.ObserveReadOnlyList(list);
            using var slow = all.ObserveWhere(runner => runner.Minutes > 4);
            using var slowElsewhere = allElsewhere.ObserveWhere(runner => runner.Minutes > 4);
            using var both = slow.ObserveConcat(slowElsewhere);
            NotifyCollectionChangedEventHandler cross = (_, _) =>
            {
                using var one = all.ObserveWhere(runner => runner.Minutes > 4);
                using var other = allElsewhere.ObserveWhere(runner => runner.Minutes > 4);
                using var crossing = one.ObserveConcat(other);
            };
            slow.CollectionChanged += cross;
            slowElsewhere.CollectionChanged += cross;
            both.CollectionChanged += cross;
            NotifyCollectionChangedEventHandler visit = (_, _) => Visit(random, stay[which]);
            fast.CollectionChanged += visit;
            those.CollectionChanged += visit;
            for (var i = 0; i < Changes; ++i)
            {
                switch (random.Next(4))
                {
                    case 0:
                        list.Insert(random.Next(list.Count + 1), random.Next(2) == 0 ? third[random.Next(third.Count)] : new("", random.Next(10)));
                        break;
                    case 1 when list.Count > 0:
                        list.RemoveAt(random.Next(list.Count));
                        break;
                    default:
                        if (list.Count > 0 && list[random.Next(list.Count)] is var one && !one.Refuses && !shared.Contains(one))
                            one.Minutes = random.Next(10);
                        break;
                }
                observed[which].Captain.Minutes = random.Next(10);
                Expect([observed[which].Twice.Evaluation.Result], [observed[which].Captain.Minutes * 2], "observed on its own");
                Expect(fast.Select(runner => runner.Minutes), list.Where(runner => runner.Minutes < 5).Select(runner => runner.Minutes), "a list of its own");
                Expect(those.Select(runner => runner.Minutes), Flattened(list), "flattened from the third list");
            }
            fast.CollectionChanged -= visit;
            those.CollectionChanged -= visit;
        }

        /// <summary>
        /// Changes the third list while all is quiet
        /// </summary>
        internal void ChangeTheThird()
        {
            for (var i = 0; i < 5; ++i)
            {
                third[random.Next(third.Count)].Minutes = random.Next(10);
                third.Insert(random.Next(third.Count), Shared());
                third.RemoveAt(random.Next(third.Count));
                foreach (var (query, right) in stay.SelectMany(static one => one))
                    Expect(query.Select(runner => runner.Minutes), right(), "stayed over the third list");
                for (var which = 0; which < Changing; ++which)
                    Expect(ownQueries[which].Those.Select(runner => runner.Minutes), Flattened(own[which]), "flattened, as the third list changed");
            }
        }

        internal void End()
        {
            foreach (var (query, _) in stay.SelectMany(static one => one))
                query.Dispose();
            foreach (var (_, twice) in observed)
                twice.Dispose();
            foreach (var group in groups)
                group.Dispose();
            foreach (var (fast, those) in ownQueries)
            {
                those.Dispose();
                fast.Dispose();
            }
            if (faults.TryPeek(out var fault))
                throw new InvalidOperationException("reported", fault);
            if (observer.QueriesHeld + elsewhere.QueriesHeld != 0)
                throw new InvalidOperationException($"{observer.QueriesHeld + elsewhere.QueriesHeld} are still held");
            if (third.Concat(own.SelectMany(static one => one)).Concat(observed.Select(static one => one.Captain)).Any(static runner => runner.IsHeard))
                throw new InvalidOperationException("somebody is still heard");
        }

        IEnumerable<int> Flattened(IEnumerable<Runner> list) =>
            list.Where(runner => runner.Minutes < 5).SelectMany(runner => third.Where(other => other.Minutes < runner.Minutes).Select(other => other.Minutes));

        void Visit(Random random, List<(IObservableCollectionQuery<Runner> Query, Func<IEnumerable<int>> Right)> those)
        {
            Interlocked.Increment(ref Visits);
            if (Interlocked.Increment(ref inside) > 1)
                Interlocked.Increment(ref Meetings);
            var one = Ask(random);
            using (var sum = observer.ExpressionObserver.Observe((one, other) => one.Minutes + other.Minutes, third[0], third[^1]))
                Expect([sum.Evaluation.Result], [third[0].Minutes + third[^1].Minutes], "observed over the third list");
            Expect(one.Query.Select(runner => runner.Minutes), one.Right(), "over the third list");
            if (those.Count > 0)
            {
                var at = random.Next(those.Count);
                Expect(those[at].Query.Select(runner => runner.Minutes), those[at].Right(), "kept over the third list");
                if (those.Count > 2)
                {
                    those[at].Query.Dispose();
                    those.RemoveAt(at);
                }
            }
            if (random.Next(2) == 0)
                those.Add(one);
            else
                one.Query.Dispose();
            Interlocked.Decrement(ref inside);
        }

        /// <summary>
        /// Makes one which several lists may have, and which only changes while all is quiet, also once it has left the third list
        /// </summary>
        Runner Shared()
        {
            var one = new Runner("", random.Next(10));
            shared.Add(one);
            return one;
        }

        internal void Watch(Random random)
        {
            var those = new List<(IObservableCollectionQuery<Runner> Query, Func<IEnumerable<int>> Right)>();
            for (var i = 0; i < Changes * 2; ++i)
                Visit(random, those);
            foreach (var (query, _) in those)
                query.Dispose();
        }
    }
}
