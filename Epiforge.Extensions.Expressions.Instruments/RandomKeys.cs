namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Dictionaries, filters of them and filters of those, changed at random and by whoever hears of it: each finds every key it lists and no other, whenever a handler looks
/// </summary>
static class RandomKeys
{
    static readonly string[] keys = ["a", "b", "c", "d", "e", "f"];

    internal static int Run(int firstSeed, int seeds)
    {
        var looks = 0L;
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
            try
            {
                looks += Play(new(seed));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"seed {seed} failed: {ex.GetBaseException()}");
                return 1;
            }
        Console.WriteLine($"held: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks at all of them");
        return 0;
    }

    /// <summary>
    /// What a lambda may read of a dictionary which is its own argument, or its element
    /// </summary>
    static readonly Expression<Func<IReadOnlyDictionary<string, Runner>, object?>>[] reads =
    [
        all => string.Join(" ", all.Keys),
        all => all.Keys.Count(),
        all => all.Values.FirstOrDefault(),
        all => all.Values.LastOrDefault(),
        all => all.Values.Count() + all.Keys.Count(),
        all => all.Count,
        all => all.ContainsKey("a"),
        all => all.ContainsKey("b") ? all["b"].Minutes : -1,
        all => all.FirstOrDefault().Key
    ];

    static long Play(Random random)
    {
        var observer = new CollectionObserver();
        var limit = new Runner("limit", 60);
        var book = new ObservableDictionary<string, Runner>(StringComparer.OrdinalIgnoreCase);
        var list = new ObservableRangeCollection<Runner>();
        Runner New(string key) =>
            new(random.Next(2) == 0 ? key : key.ToUpperInvariant(), random.Next(100));
        foreach (var key in keys[..4])
        {
            book.Add(key, New(key));
            list.Add(New(key));
        }
        var those = new List<IObservableDictionaryQuery<string, Runner>>
        {
            observer.ObserveReadOnlyDictionary(book),
            observer.ObserveReadOnlyList(list).ObserveToDictionary(runner => runner.Name!, runner => runner, StringComparer.OrdinalIgnoreCase)
        };
        for (var i = 0; i < 6; ++i)
        {
            var below = those[random.Next(those.Count)];
            those.Add(random.Next(4) switch
            {
                0 => below.ObserveWhere((_, runner) => runner.Minutes < limit.Minutes),
                1 => below.ObserveWhere((_, runner) => runner.Minutes % 3 > 0),
                2 => observer.ObserveReadOnlyDictionary(below),
                _ => below.ObserveSelect<string, Runner>((key, _) => key, (_, runner) => runner, StringComparer.OrdinalIgnoreCase)
            });
        }
        var expressions = new ExpressionObserver();
        var asElements = observer.ObserveReadOnlyList<IReadOnlyDictionary<string, Runner>>([.. those, book]);
        var read = reads.Select(one => (Read: one.Compile(), Lambda: one, Alone: asElements.Select(of => expressions.Observe(one, of)).ToArray(), OfElements: asElements.ObserveSelect(one))).ToArray();
        var looks = 0L;
        var budget = 0;
        Exception? wrong = null;
        void Look(object? sender, EventArgs e)
        {
            ++looks;
            for (var i = 0; i < those.Count; ++i)
            {
                var listed = those[i].Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var key in keys)
                    if (those[i].ContainsKey(key) != listed.Contains(key) || those[i].TryGetValue(key, out var runner) && !those[i].Values.Contains(runner))
                        wrong ??= new InvalidOperationException($"number {i} lists {string.Join(" ", listed)} and says {those[i].ContainsKey(key)} of {key}");
            }
            if (budget > 0 && random.Next(4) == 0)
            {
                --budget;
                Edit();
            }
        }
        void Edit()
        {
            var key = keys[random.Next(keys.Length)];
            switch (random.Next(9))
            {
                case 0:
                    book[key] = New(key);
                    break;
                case 1:
                    book.Remove(key);
                    break;
                case 2:
                    book.Reset(keys.Where(_ => random.Next(2) == 0).ToDictionary(key => key, New));
                    break;
                case 3:
                    limit.Minutes = random.Next(100);
                    break;
                case 4 when book.TryGetValue(key, out var runner):
                    runner.Minutes = random.Next(100);
                    break;
                case 5 when list.Count > 0:
                    list.RemoveAt(random.Next(list.Count));
                    break;
                case 6 when list.Count > 0:
                    list[random.Next(list.Count)].Minutes = random.Next(100);
                    break;
                case 7 when list.Count > 1:
                    list.Move(random.Next(list.Count), random.Next(list.Count));
                    break;
                default:
                    list.Insert(random.Next(list.Count + 1), New(key));
                    break;
            }
        }
        foreach (var one in those)
        {
            one.CollectionChanged += Look;
            one.PropertyChanged += Look;
            one.PropertyChanging += Look;
        }
        for (var i = 0; i < 100; ++i)
        {
            budget = random.Next(5);
            Edit();
            budget = 0;
            Look(null, EventArgs.Empty);
            foreach (var (compiled, lambda, alone, ofElements) in read)
                for (var j = 0; j < asElements.Count; ++j)
                    if (compiled(asElements[j]) is var wanted && (!Equals(wanted, alone[j].Evaluation.Result) || !Equals(wanted, ofElements[j])))
                        throw new InvalidOperationException($"{lambda} of number {j} is {alone[j].Evaluation.Result} and {ofElements[j]} in place of {wanted}");
            if (wrong is not null)
                throw wrong;
        }
        return looks;
    }
}
