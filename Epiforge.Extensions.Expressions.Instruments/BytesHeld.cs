namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Counts the bytes a query holds beyond the list it is over, one handler included, each query with a lambda of its own
/// </summary>
static class BytesHeld
{
    static long Held()
    {
        for (var i = 0; i < 3; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return GC.GetTotalMemory(true);
    }

    static IDisposable Heard<T>(IObservableCollectionQuery<T> query)
    {
        query.CollectionChanged += (_, _) => { };
        return query;
    }

    static Expression<Func<Runner, bool>> Below(int minutes)
    {
        var runner = Expression.Parameter(typeof(Runner));
        return Expression.Lambda<Func<Runner, bool>>(Expression.LessThan(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Constant(minutes)), runner);
    }

    /// <summary>
    /// Counts the bytes held for one list: the query of the list itself and those which are made over it
    /// </summary>
    static double Measure(int elements, Func<IObservableCollectionQuery<Runner>, IDisposable[]> query)
    {
        var copies = Math.Max(20, 500 / Math.Max(1, elements));
        double Once()
        {
            var friend = new Runner("", 50);
            var lists = Enumerable.Range(0, copies).Select(_ => Enumerable.Range(0, elements).Select(i => new Runner("", i * 7919 % 90) { Friend = friend, Splits = { 10, 20, 30 } }).ToArray()).ToArray();
            var held = Held();
            var queries = Array.ConvertAll(lists, list =>
            {
                var all = Race.Observe(list);
                return (all, query(all));
            });
            held = Held() - held;
            GC.KeepAlive(queries);
            GC.KeepAlive(lists);
            return (double)held / copies;
        }
        Once();
        return new[] { Once(), Once(), Once() }.Order().ElementAt(1);
    }

    /// <summary>
    /// Makes five concats, each over the one before and an empty list
    /// </summary>
    static IObservableCollectionQuery<Runner>[] Nested(IObservableCollectionQuery<Runner> list)
    {
        var none = list.CollectionObserver.ObserveReadOnlyList(Array.Empty<Runner>());
        var nested = new List<IObservableCollectionQuery<Runner>> { list };
        for (var i = 0; i < 5; ++i)
            nested.Add(nested[^1].ObserveConcat(none));
        Heard(nested[^1]);
        return [.. nested.Skip(1), none];
    }

    static IDisposable[] Filters(IObservableCollectionQuery<Runner> list, int count) =>
        [.. Enumerable.Range(0, count).Select(i => Heard(list.ObserveWhere(Below(59 + i))))];

    /// <summary>
    /// Counts what a list still holds of queries which are gone, after elements came and went a thousand times under them
    /// </summary>
    static long LeftBehind(Func<IObservableCollectionQuery<Runner>, IDisposable> make)
    {
        var runners = new ObservableCollection<Runner>(Enumerable.Range(0, 100).Select(i => new Runner("", i)));
        var all = Race.Observe(runners);
        void Play(int times)
        {
            using var query = make(all);
            for (var i = 0; i < times; ++i)
                runners.Move(99, 0);
        }
        Play(1000);
        var held = Held();
        Play(1000);
        held = Held() - held;
        GC.KeepAlive(all);
        return held;
    }

    public static void Report()
    {
        var behind = new (string Of, Func<IObservableCollectionQuery<Runner>, IDisposable> Query)[]
        {
            ("a filter", list => list.ObserveWhere(runner => runner.Minutes < 60)),
            ("an ordering", list => list.ObserveOrderBy(runner => runner.Minutes)),
            ("a projection", list => list.ObserveSelect(runner => runner.Minutes)),
            ("the first 10", list => list.ObserveTake(10)),
            ("single changes", list => list.ObserveIndividualChanges()),
            ("the greatest", list => list.ObserveMax(runner => runner.Minutes)),
            ("a sum", list => list.ObserveSum(runner => runner.Minutes))
        };
        Console.WriteLine($"left behind by 1,000 moves under a query which is gone: {string.Join(", ", behind.Select(one => $"{one.Of} {LeftBehind(one.Query):N0}"))}");
        foreach (var elements in (int[])[0, 1, 10, 1000])
        {
            var held = new (string Of, Func<IObservableCollectionQuery<Runner>, IDisposable[]> Query)[]
            {
                ("the list alone", list => []),
                ("a filter", list => Filters(list, 1)),
                ("an ordering", list => [Heard(list.ObserveOrderBy(runner => runner.Minutes))]),
                ("an ordering over a filter", list =>
                {
                    var fast = list.ObserveWhere(runner => runner.Minutes < 60);
                    return [Heard(fast), Heard(fast.ObserveOrderBy(runner => runner.Minutes))];
                }),
                ("a filter by a friend", list => [Heard(list.ObserveWhere(runner => runner.Friend != null && runner.Friend.Minutes < 60))]),
                ("2 filters", list => Filters(list, 2)),
                ("10 filters", list => Filters(list, 10)),
                ("the list twice in a concat", list => [Heard(list.ObserveConcat(list))]),
                ("5 nested concats", list => [.. Nested(list)]),
                ("a projection", list => [Heard(list.ObserveSelect(runner => runner.Minutes))]),
                ("a cast", list => [Heard(list.ObserveCast<object>())]),
                ("what is of a type", list => [Heard(list.ObserveOfType<Runner>())]),
                ("the first 10", list => [Heard(list.ObserveTake(10))]),
                ("all but the first", list => [Heard(list.ObserveSkip(1))]),
                ("the first alone", list => [list.ObserveFirstOrDefault()]),
                ("a count by a condition", list => [list.ObserveCount(runner => runner.Minutes < 60)]),
                ("the greatest", list => [list.ObserveMax(runner => runner.Minutes)]),
                ("a sum", list => [list.ObserveSum(runner => runner.Minutes)]),
                ("each once", list => [Heard(list.ObserveDistinct())]),
                ("groupings of about 10", list => [Heard(list.ObserveGroupBy(runner => runner.Minutes * 97 / 10))]),
                ("a lookup of 10 groupings", list => [Heard(list.ObserveToLookup(runner => runner.Minutes / 9))]),
                ("a dictionary", list => [list.ObserveToDictionary(runner => runner)]),
                ("a filter by a sum of each one's 3 splits", list =>
                {
                    var observer = list.CollectionObserver;
                    return [Heard(list.ObserveWhere(runner => observer.ObserveReadOnlyList(runner.Splits).ObserveSum().Evaluation.Result > 60))];
                })
            };
            Console.WriteLine($"{elements,6} elements: {string.Join(", ", held.Select(one => $"{one.Of} {Measure(elements, one.Query):N0}"))}");
        }
        var expressions = new ExpressionObserver();
        foreach (var (of, cell) in new (string, Func<Runner, IDisposable>)[]
        {
            ("one property of its argument", runner => expressions.Observe(one => one.Minutes, runner)),
            ("a friend's property, captured", runner => expressions.Observe(() => runner.Friend!.Minutes))
        })
        {
            var cells = new IDisposable[1000];
            var those = Enumerable.Range(0, 1000).Select(i => new Runner("", i) { Friend = new("", i) }).ToArray();
            cell(those[0]).Dispose();
            var held = GC.GetTotalMemory(true);
            var made = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < cells.Length; ++i)
                cells[i] = cell(those[i]);
            made = GC.GetAllocatedBytesForCurrentThread() - made;
            Console.WriteLine($"an observed expression, {of}: {(GC.GetTotalMemory(true) - held) / 1000:N0} held, {made / 1000:N0} allocated making it");
            GC.KeepAlive(cells);
            GC.KeepAlive(those);
        }
        foreach (var elements in (int[])[1000, 10_000])
        {
            var runners = new ObservableCollection<Runner>(Enumerable.Range(0, elements).Select(i => new Runner("", i % 90)));
            var late = Enumerable.Range(0, 200).Select(_ => new Runner("", 45)).ToArray();
            var nested = Nested(Race.Observe(runners));
            foreach (var runner in late[..100])
                runners.Insert(elements / 2, runner);
            var before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var runner in late[100..])
                runners.Insert(elements / 2, runner);
            Console.WriteLine($"{elements,6} elements under 5 nested concats: {(GC.GetAllocatedBytesForCurrentThread() - before) / 100:N0} allocated for each insertion");
            var visited = 0;
            before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; ++i)
                foreach (var runner in nested[^2])
                    ++visited;
            Console.WriteLine($"{elements,6} elements under 5 nested concats: {(GC.GetAllocatedBytesForCurrentThread() - before) / 100:N0} allocated for each enumeration of {visited / 100:N0}");
            GC.KeepAlive(nested);
        }
        foreach (var (queries, areAlike) in ((int, bool)[])[(1, true), (10, true), (80, true), (10, false), (80, false)])
        {
            var lambdas = Enumerable.Range(0, queries).Select(i => Below(areAlike ? 60 : i)).ToArray();
            var list = Race.Observe(Enumerable.Range(0, 1000).Select(i => new Runner("", i % 90)).ToArray());
            var before = GC.GetAllocatedBytesForCurrentThread();
            var made = lambdas.Select(lambda => list.ObserveWhere(lambda)).ToArray();
            var building = GC.GetAllocatedBytesForCurrentThread() - before;
            foreach (var query in made)
                query.Dispose();
            Console.WriteLine($"{queries,6} filters {(areAlike ? "alike" : "each different")} over the same 1,000: {building:N0} allocated making them, {GC.GetAllocatedBytesForCurrentThread() - before - building:N0} letting them go");
        }
    }
}
