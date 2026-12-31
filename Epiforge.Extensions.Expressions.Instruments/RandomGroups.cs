namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Queries over one grouping made in the handlers of another, while elements are changed at random and by whoever hears of it: each ends like LINQ, and so does a copy kept from its announcements alone
/// </summary>
static class RandomGroups
{
    const int Keys = 4;

    internal static int Run(int firstSeed, int seeds)
    {
        long inside = 0, looks = 0;
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
            try
            {
                Play(new(seed), ref inside, ref looks);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"seed {seed} failed: {ex.GetBaseException()}");
                return 1;
            }
        Console.WriteLine($"held: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks at {inside:N0} queries which handlers made");
        return inside > 0 ? 0 : 3;
    }

    static void Play(Random random, ref long inside, ref long looks)
    {
        var observer = new CollectionObserver();
        Exception? wrong = null;
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            wrong ??= e.Exception;
        };
        var number = 0;
        Runner New() =>
            new($"{++number}", random.Next(Keys * 10));
        var runners = new ObservableRangeCollection<Runner>(Enumerable.Range(0, random.Next(12)).Select(_ => New()));
        var all = observer.ObserveReadOnlyList(runners);
        var lookup = all.ObserveToLookup(runner => runner.Minutes / 10);
        MadeKey.All.Clear();
        var asked = Enumerable.Range(0, Keys).Select(key => new MadeKey(key, true)).ToArray();
        var groupings = all.ObserveGroupBy(runner => new MadeKey(runner.Minutes / 10, false));
        var byMadeKey = all.ObserveToLookup(runner => new MadeKey(runner.Minutes / 10, true));
        void LookAtKeys()
        {
            foreach (var grouping in groupings.Concat(byMadeKey.Where<IObservableGrouping<MadeKey, Runner>>(grouping => grouping.Count > 0)))
                if (grouping.Key.IsDisposed || grouping.Any(runner => runner.Minutes / 10 != grouping.Key.Number))
                    throw new InvalidOperationException($"a grouping has the key {grouping.Key.Number}{(grouping.Key.IsDisposed ? ", which is disposed of" : "")}");
            foreach (var key in asked)
                if (!byMadeKey[key].SequenceEqual(runners.Where(runner => runner.Minutes / 10 == key.Number)))
                    throw new InvalidOperationException($"asked by the key {key.Number}, the lookup has others");
        }
        var made = new List<Made>();
        var budget = 0;
        var isEnding = false;
        var makes = 0L;
        void Hear()
        {
            if (!isEnding && made.Count < 40 && random.Next(3) == 0)
            {
                ++makes;
                Make();
            }
            if (made.Count > 0 && random.Next(12) == 0)
            {
                var one = made[random.Next(made.Count)];
                made.Remove(one);
                one.End();
            }
            if (budget > 0 && random.Next(4) == 0)
            {
                --budget;
                Edit();
            }
        }
        void Make()
        {
            var (x, y) = (random.Next(Keys), random.Next(Keys));
            var (first, second) = (lookup[x], lookup[y]);
            IEnumerable<Runner> Of(int key) =>
                runners.Where(runner => runner.Minutes / 10 == key);
            (IObservableCollectionQuery<Runner>, Func<IEnumerable<Runner>>) which = random.Next(9) switch
            {
                0 => (first, () => Of(x)),
                1 => (first.ObserveWhere(runner => runner.Minutes % 2 == 0), () => Of(x).Where(runner => runner.Minutes % 2 == 0)),
                2 => (first.ObserveOrderBy(runner => runner.Minutes % 3), () => Of(x).OrderBy(runner => runner.Minutes % 3)),
                3 => (first.ObserveConcat(second), () => Of(x).Concat(Of(y))),
                4 => (Ordered(first.ObserveConcat(second)), () => Of(x).Concat(Of(y)).OrderBy(runner => runner.Minutes % 2)),
                5 => (first.ObserveSelect(runner => runner), () => Of(x)),
                7 => (first.ObserveTake(3), () => Of(x).Take(3)),
                6 => (random.Next(2) == 0 ? observer.ObserveReadOnlyList(first) : Back(observer.ObserveReadOnlyList<object>(first)), () => Of(x)),
                _ => (groupings.ObserveSelectMany(grouping => grouping), () => runners.GroupBy(runner => runner.Minutes / 10).SelectMany(grouping => grouping))
            };
            var (query, expected) = which;
            var one = new Made(query, expected);
            made.Add(one);
            query.CollectionChanged += (_, _) => Hear();
        }
        static IObservableCollectionQuery<Runner> Back(IObservableCollectionQuery<object> query)
        {
            using (query)
                return query.ObserveCast<Runner>();
        }
        static IObservableCollectionQuery<Runner> Ordered(IObservableCollectionQuery<Runner> query)
        {
            using (query)
                return query.ObserveOrderBy(runner => runner.Minutes % 2);
        }
        void Edit()
        {
            var at = random.Next(runners.Count + 1);
            var count = random.Next(Math.Min(4, runners.Count - at + 1));
            switch (random.Next(8))
            {
                case 0:
                    runners.InsertRange(at, [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => New())]);
                    break;
                case 1 when count > 0:
                    runners.RemoveRange(at, count);
                    break;
                case 2 when count > 0:
                    runners.MoveRange(at, random.Next(runners.Count - count + 1), count);
                    break;
                case 3 when count > 0:
                    runners[at] = New();
                    break;
                case 4 when random.Next(4) == 0:
                    runners.Reset([.. Enumerable.Range(0, random.Next(10)).Select(_ => New())]);
                    break;
                default:
                    if (count > 0)
                        runners[at].Minutes = random.Next(Keys * 10);
                    else
                        runners.Insert(at, New());
                    break;
            }
        }
        for (var key = 0; key < Keys; ++key)
            lookup[key].CollectionChanged += (_, _) => Hear();
        for (var i = 0; i < 60; ++i)
        {
            budget = random.Next(4);
            Edit();
            budget = 0;
            LookAtKeys();
            foreach (var one in made)
            {
                ++looks;
                one.Look();
            }
            if (wrong is not null)
                throw wrong;
        }
        isEnding = true;
        lookup.Dispose();
        byMadeKey.Dispose();
        groupings.Dispose();
        all.Dispose();
        while (made.Count > 0)
        {
            Edit();
            foreach (var one in made)
                one.Look();
            if (made.Count == 0)
                break;
            var last = made[random.Next(made.Count)];
            made.Remove(last);
            last.End();
        }
        if (wrong is not null)
            throw wrong;
        if (observer.QueriesHeld > 0)
            throw new InvalidOperationException($"in the end {observer.QueriesHeld} queries are held");
        if (MadeKey.All.Except(asked, ReferenceEqualityComparer.Instance).Cast<MadeKey>().Any(key => !key.IsDisposed))
            throw new InvalidOperationException("in the end a key isn't disposed of");
        inside += makes;
    }

    /// <summary>
    /// A key which is disposed of once and can't be compared any more then, but for a lookup, which keeps the last key of a grouping without elements
    /// </summary>
    sealed class MadeKey :
        IDisposable
    {
        readonly bool isOfLookup;

        public MadeKey(int number, bool isOfLookup)
        {
            (Number, this.isOfLookup) = (number, isOfLookup);
            All.Add(this);
        }

        internal static readonly List<MadeKey> All = [];

        internal bool IsDisposed { get; private set; }
        internal int Number { get; }

        public void Dispose() =>
            IsDisposed = !IsDisposed ? true : throw new InvalidOperationException("a key is disposed of twice");

        public override bool Equals(object? obj) =>
            obj is MadeKey key && Living.Number == key.Living.Number;

        public override int GetHashCode() =>
            Living.Number;

        MadeKey Living =>
            IsDisposed && !isOfLookup ? throw new ObjectDisposedException(nameof(MadeKey)) : this;
    }

    /// <summary>
    /// A query with what LINQ yields for it and three things kept from its announcements alone
    /// </summary>
    sealed class Made
    {
        public Made(IObservableCollectionQuery<Runner> query, Func<IEnumerable<Runner>> expected)
        {
            (Query, this.expected) = (query, expected);
            copy = [.. query];
            count = query.ObserveCount();
            sum = query.ObserveSum(runner => runner.Minutes);
            if (count.Evaluation.Result != query.Count || sum.Evaluation.Result != query.Sum(runner => runner.Minutes))
                throw new InvalidOperationException($"{count.Evaluation.Result} which make {sum.Evaluation.Result} begin over {string.Join(", ", query)}");
            query.CollectionChanged += (_, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Reset)
                {
                    copy = [.. query];
                    return;
                }
                if (e.OldItems is { } old)
                    copy.RemoveRange(e.OldStartingIndex, old.Count);
                if (e.NewItems is { } @new)
                    copy.InsertRange(e.NewStartingIndex, @new.Cast<Runner>());
            };
        }

        List<Runner> copy;
        readonly IObservableScalarQuery<int> count;
        readonly Func<IEnumerable<Runner>> expected;
        readonly IObservableScalarQuery<int> sum;

        public IObservableCollectionQuery<Runner> Query { get; }

        public void End()
        {
            count.Dispose();
            sum.Dispose();
            Query.Dispose();
        }

        public void Look()
        {
            var those = expected().ToList();
            if (!those.SequenceEqual(Query) || !those.SequenceEqual(copy) || count.Evaluation.Result != those.Count || sum.Evaluation.Result != those.Sum(runner => runner.Minutes))
                throw new InvalidOperationException($"expected {string.Join(", ", those)}; the query has {string.Join(", ", Query)}; the copy {string.Join(", ", copy)}; {count.Evaluation.Result} which make {sum.Evaluation.Result}");
        }
    }
}
