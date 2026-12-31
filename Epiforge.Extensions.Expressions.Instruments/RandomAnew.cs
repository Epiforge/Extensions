namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Queries which are given no lambda, asked for again after every change of a list while older ones are held, and compared down to the digits with those of an observer which knows nothing yet, every other seed by the graph
/// </summary>
/// <remarks>
/// Whoever asks anew must see what a new query shows, whoever else has an equal one. The elements are such that many are equal and yet don't say the same.
/// </remarks>
static class RandomAnew
{
    readonly record struct Tagged(int Id, string Tag) :
        IComparable<Tagged>
    {
        public int CompareTo(Tagged other) =>
            Id.CompareTo(other.Id);

        public bool Equals(Tagged other) =>
            Id == other.Id;

        public override int GetHashCode() =>
            Id;
    }

    sealed record Named(int Id, string Name) :
        IComparable<Named>
    {
        public int CompareTo(Named? other) =>
            Id.CompareTo(other?.Id ?? 0);

        public bool Equals(Named? other) =>
            Id == other?.Id;

        public override int GetHashCode() =>
            Id;
    }

    /// <summary>
    /// One in the morning, as it comes twice where clocks are put back in the night to the first of November 2026
    /// </summary>
    static DateTime Early =>
        new DateTime(2026, 11, 1, 5, 0, 0, DateTimeKind.Utc).ToLocalTime();

    static DateTime Late =>
        new DateTime(2026, 11, 1, 6, 0, 0, DateTimeKind.Utc).ToLocalTime();

    static readonly DateTime noon = new(2026, 12, 30, 12, 0, 0);

    internal static int Run(int firstSeed, int seeds)
    {
        var (bad, looks) = (0, 0L);
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            Totals<int>(seed, 1, 2, -1, int.MaxValue);
            Totals<int?>(seed, 1, null, -1, int.MaxValue);
            Totals<long>(seed, 1, long.MaxValue, -3);
            Totals(seed, 0.1, 1e16, 0.0, -0.0, double.NaN);
            Totals(seed, 0.1F, 1e9F, -0.0F, 0F);
            Totals(seed, 1M, 1.0M, 1.00M, 1e27M, 0.1M);
            Totals<decimal?>(seed, 1M, 1.0M, null);
            Totals(seed, TimeSpan.MaxValue, TimeSpan.FromTicks(1), TimeSpan.FromTicks(-1));
            Ordered(seed, true, noon, DateTime.SpecifyKind(noon, DateTimeKind.Utc), noon.AddDays(1));
            Ordered(seed, true, new DateTimeOffset(noon, TimeSpan.Zero), new DateTimeOffset(noon.AddHours(5), TimeSpan.FromHours(5)), DateTimeOffset.UnixEpoch);
            Ordered<DateTimeOffset?>(seed, true, new DateTimeOffset(noon, TimeSpan.Zero), new DateTimeOffset(noon.AddHours(5), TimeSpan.FromHours(5)), null);
            Ordered(seed, true, DayOfWeek.Friday, DayOfWeek.Monday);
            Ordered(seed, true, "a", "A", "b", null);
            Ordered(seed, true, ("a", 1M), ("a", 1.0M), ("b", 1M));
            Ordered(seed, true, (1, 0.0), (1, -0.0), (2, 1.0));
            Ordered(seed, false, new Tagged(1, "a"), new(1, "b"), new(2, "a"));
            Ordered(seed, true, new Named(1, "a"), new(1, "b"), new(2, "a"));
            Ordered<object>(seed, true, 1M, 1.00M, 2M);
            Ordered<IComparable>(seed, true, 1M, 1.00M, 2M);
            Ordered<IComparable<Tagged>>(seed, true, new Tagged(1, "a"), new Tagged(1, "b"), new Tagged(2, "a"));
            Ordered(seed, true, new { Id = 1, Price = 1M }, new { Id = 1, Price = 1.00M });
            Ordered(seed, true, new KeyValuePair<int, decimal>(1, 1M), new(1, 1.00M), new(2, 1M));
            Ordered(seed, true, Early, Late, Early.AddDays(1));
            Values(seed, 1M, 1.00M, 2M);
            Values(seed, new Tagged(1, "a"), new(1, "b"), new(2, "a"));
            Values<object>(seed, 1M, 1.00M, "a");
        }
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks");
        return bad == 0 ? 0 : 1;

        void Totals<T>(int seed, params T[] values) =>
            Follow(seed, true, values, ("sum", static all => all.ObserveSum()), ("average", static all => all.ObserveAverage()));

        void Ordered<T>(int seed, bool isMoved, params T[] values) =>
            Follow(seed, isMoved, values);

        void Follow<T>(int seed, bool isMoved, T[] values, params (string Name, Func<IObservableCollectionQuery<T>, IDisposable> Of)[] more)
        {
            var random = new Random(seed);
            var isAccelerated = seed % 2 == 1;
            var observer = Observer(isAccelerated);
            var list = new ObservableRangeCollection<T>();
            var silent = new List<T>();
            var held = new List<IDisposable[]>();
            var between = new List<IDisposable>();
            (string Name, Func<IObservableCollectionQuery<T>, IDisposable> Of)[] operators =
            [
                ("list", static all => all.ObserveSkip(0)),
                ("any", static all => all.ObserveAny()),
                ("append", all => all.ObserveAppend(values[0])),
                ("prepend", all => all.ObservePrepend(values[1])),
                ("cast", static all => all.ObserveCast<object>()),
                ("concat", static all => all.ObserveConcat(all)),
                ("count", static all => all.ObserveCount()),
                ("distinct", static all => all.ObserveDistinct()),
                ("second", static all => all.ObserveElementAtOrDefault(1)),
                ("first", static all => all.ObserveFirst()),
                ("last", static all => all.ObserveLastOrDefault()),
                ("greatest", static all => all.ObserveMax()),
                ("least", static all => all.ObserveMin()),
                ("the one", static all => all.ObserveSingle()),
                ("third", static all => all.ObserveElementAt(2)),
                ("of a type", static all => all.ObserveOfType<object>()),
                ("single", static all => all.ObserveSingleOrDefault()),
                ("slice", static all => all.ObserveSlice(1..3)),
                ("first of distinct", all => Between(all.ObserveDistinct()).ObserveFirstOrDefault()),
                ("greatest of a slice", all => Between(all.ObserveTake(3)).ObserveMax()),
                ("first of a cast", all => Between(all.ObserveCast<object>()).ObserveFirstOrDefault()),
                .. more
            ];
            for (var step = 0; step < 24; ++step)
            {
                Change(random, list, values, isMoved);
                if (silent.Count == 0 || random.Next(2) == 0)
                    silent.Add(values[random.Next(values.Length)]);
                else
                    silent[random.Next(silent.Count)] = values[random.Next(values.Length)];
                foreach (var isSilent in new[] { false, true })
                    foreach (var (name, of) in operators)
                    {
                        if (name is "greatest" or "least" or "greatest of a slice" && values is not IComparable[] && !typeof(IComparable).IsAssignableFrom(typeof(T)) && !typeof(IComparable<T>).IsAssignableFrom(typeof(T)) && Nullable.GetUnderlyingType(typeof(T)) is null)
                            continue;
                        ++looks;
                        IReadOnlyList<T> source = isSilent ? silent : list;
                        between.Clear();
                        var asked = of(Between(observer.ObserveReadOnlyList(source)));
                        held.Add([asked, .. between]);
                        var (seen, wanted) = (Said(asked), Said(of(Observer(isAccelerated).ObserveReadOnlyList(source.ToList()))));
                        if (seen != wanted && ++bad <= 12)
                            Console.WriteLine($"seed {seed}{(isAccelerated ? "" : " by the graph")}: {name} of {(isSilent ? "a silent list" : "a list")} of {typeof(T)} shows {seen}, not {wanted}");
                    }
                while (held.Count > 60)
                {
                    var at = random.Next(held.Count);
                    Array.ForEach(held[at], static one => one.Dispose());
                    held.RemoveAt(at);
                }
            }
            held.ForEach(static all => Array.ForEach(all, static one => one.Dispose()));

            IObservableCollectionQuery<TBetween> Between<TBetween>(IObservableCollectionQuery<TBetween> query)
            {
                between.Add(query);
                return query;
            }
        }

        void Values<T>(int seed, params T[] values)
        {
            var random = new Random(seed);
            var isAccelerated = seed % 2 == 1;
            var observer = Observer(isAccelerated);
            var dictionary = new ObservableDictionary<string, T>();
            var held = new List<IDisposable>();
            for (var step = 0; step < 60; ++step)
            {
                var key = random.Next(2) == 0 ? "a" : "b";
                if (random.Next(5) == 0)
                    dictionary.Remove(key);
                else
                    dictionary[key] = values[random.Next(values.Length)];
                ++looks;
                var all = observer.ObserveReadOnlyDictionary(dictionary);
                var asked = all.ObserveValueForOrDefault("a");
                held.AddRange([asked, all]);
                var (seen, wanted) = (Said(asked), Said(Observer(isAccelerated).ObserveReadOnlyDictionary(dictionary).ObserveValueForOrDefault("a")));
                if (seen != wanted && ++bad <= 12)
                    Console.WriteLine($"seed {seed}{(isAccelerated ? "" : " by the graph")}: the value for a key of {typeof(T)} shows {seen}, not {wanted}");
                while (held.Count > 8)
                {
                    held[0].Dispose();
                    held.RemoveAt(0);
                }
            }
            held.ForEach(static one => one.Dispose());
        }
    }

    static void Change<T>(Random random, ObservableRangeCollection<T> list, T[] values, bool isMoved)
    {
        var value = values[random.Next(values.Length)];
        switch (random.Next(list.Count == 0 ? 1 : 5))
        {
            case 0 or 1:
                list.Insert(random.Next(list.Count + 1), value);
                break;
            case 2:
                list[random.Next(list.Count)] = value;
                break;
            case 3 when isMoved:
                list.Move(random.Next(list.Count), random.Next(list.Count));
                break;
            default:
                list.RemoveAt(random.Next(list.Count));
                break;
        }
    }

    static CollectionObserver Observer(bool isAccelerated)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated }));
        observer.UnhandledException += static (_, e) => e.Handled = true;
        return observer;
    }

    static string Said(IDisposable query)
    {
        if (query is System.Collections.IEnumerable all)
            return string.Join(", ", all.Cast<object?>().Select(Said));
        var evaluation = query.GetType().GetProperty("Evaluation")!.GetValue(query)!;
        var fault = evaluation.GetType().GetField("Item1")?.GetValue(evaluation);
        return fault is null ? Said(evaluation.GetType().GetField("Item2")!.GetValue(evaluation)) : fault.GetType().Name;
    }

    static string Said(object? value) =>
        value switch
        {
            null => "nothing",
            DateTime time => $"{time:O} {time.ToUniversalTime():t}",
            DateTimeOffset time => $"{time:O}",
            double number => $"{number:R}",
            KeyValuePair<int, decimal> pair => $"{pair.Key}: {Said(pair.Value)}",
            Tagged one => $"{one.Id}{one.Tag}",
            Named one => $"{one.Id}{one.Name}",
            System.Runtime.CompilerServices.ITuple tuple => string.Join("/", Enumerable.Range(0, tuple.Length).Select(i => Said(tuple[i]))),
            _ => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}", value)
        };
}
