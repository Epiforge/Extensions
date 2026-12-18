namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What is played against queries of every kind with an interrupt at one point of what the library does, and what is looked for after it; played as it is by the rows which have a seam of the library interrupt it, and against a copy of the library which can be interrupted at every point it could wait (see <see cref="InterruptsAtEveryWait"/>)
/// </summary>
public static class InterruptedPlays
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// What is reached where the library enters a lock of its own, which it then finds another thread holds where that is so answered, the wait for it being the next point reached
    /// </summary>
    internal const string Contended = "a lock of the library";

    /// <summary>
    /// A collection of an element's own, which counts the handlers it has
    /// </summary>
    public sealed class Parts(params int[] parts) :
        ObservableCollection<int>(parts)
    {
        internal int Listeners { get; private set; }

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                ++Listeners;
                base.CollectionChanged += value;
            }
            remove
            {
                --Listeners;
                base.CollectionChanged -= value;
            }
        }
    }

    public sealed class Item(int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;
        int rank = rank;

        internal int Listeners =>
            (propertyChanged?.GetInvocationList().Length ?? 0) + Parts.Listeners;

        public Parts Parts { get; } = new(rank, rank + 10);

        public int Rank
        {
            get => Volatile.Read(ref rank);
            set
            {
                Volatile.Write(ref rank, value);
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    propertyChanged += value;
            }
            remove
            {
                lock (this)
                    propertyChanged -= value;
            }
        }
    }

    internal static CollectionObserver Observer(bool observesElementsDirectly, List<Exception> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        };
        return observer;
    }

    /// <summary>
    /// Does something on a thread of its own, yielding what it threw and whether the thread then met an interrupt
    /// </summary>
    /// <summary>
    /// Whether <see cref="OnAThread(Action, Action{Thread}?)"/> acts on a thread of the pool rather than on a thread of its own, set in a copy of the plays which plays them as the pool's work
    /// </summary>
    public static bool ActsOnThePool;

    internal static (Exception? Threw, bool Met) OnAThread(Action act, Action<Thread>? meanwhile = null)
    {
        Exception? threw = null;
        var met = false;
        if (ActsOnThePool)
        {
            using var started = new ManualResetEventSlim();
            using var ended = new ManualResetEventSlim();
            Thread? pool = null;
            ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                pool = Thread.CurrentThread;
                started.Set();
                try
                {
                    act();
                }
                catch (Exception ex)
                {
                    threw = ex;
                }
                try
                {
                    Thread.Sleep(1);
                }
                catch (ThreadInterruptedException)
                {
                    met = true;
                }
                ended.Set();
            }, null);
            started.Wait();
            meanwhile?.Invoke(pool!);
            Assert.IsTrue(ended.Wait(patience), "the pool's work never ended");
            return (threw, met);
        }
        var thread = new Thread(() =>
        {
            try
            {
                act();
            }
            catch (Exception ex)
            {
                threw = ex;
            }
            try
            {
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException)
            {
                met = true;
            }
        }) { IsBackground = true };
        thread.Start();
        meanwhile?.Invoke(thread);
        Assert.IsTrue(thread.Join(patience), "the thread never ended");
        return (threw, met);
    }

    internal static string Shown<T>(IEnumerable<T> elements) =>
        string.Join(",", elements);

    /// <summary>
    /// What a listener which follows a query's announcements alone holds, which it reads the query for the next time it is asked where an interrupt ended its own reading of the query
    /// </summary>
    sealed class Follower<T>(Func<T> read)
    {
        T held = read();
        bool isBehind;

        internal void Follow(Action<T> change, bool isToBeRead)
        {
            try
            {
                if (isToBeRead || isBehind)
                {
                    isBehind = true;
                    held = read();
                    isBehind = false;
                }
                else
                    change(held);
            }
            catch (ThreadInterruptedException)
            {
                Thread.CurrentThread.Interrupt();
            }
        }

        internal T Held =>
            isBehind ? read() : held;
    }

    static Func<string> Following<T>(IObservableCollectionQuery<T> query)
    {
        var follower = new Follower<List<T>>(() => query.ToList());
        query.CollectionChanged += (_, e) => follower.Follow(held =>
        {
            if (e.Action is NotifyCollectionChangedAction.Move)
            {
                var moved = held.GetRange(e.OldStartingIndex, e.OldItems!.Count);
                held.RemoveRange(e.OldStartingIndex, moved.Count);
                held.InsertRange(e.NewStartingIndex, moved);
                return;
            }
            if (e.OldItems is { } oldItems)
                held.RemoveRange(e.OldStartingIndex, oldItems.Count);
            if (e.NewItems is { } newItems)
                held.InsertRange(e.NewStartingIndex, newItems.Cast<T>());
        }, e.Action is NotifyCollectionChangedAction.Reset);
        return () => Shown(follower.Held);
    }

    static Func<string> Following<T>(IObservableScalarQuery<T> query)
    {
        var follower = new Follower<T?>(() => query.Evaluation.Result);
        query.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(query.Evaluation))
                follower.Follow(_ => { }, true);
        };
        return () => $"{follower.Held}";
    }

    static Func<string> Following<TKey>(IObservableDictionaryQuery<TKey, int> query)
        where TKey : notnull
    {
        var follower = new Follower<Dictionary<TKey, int>>(() => new(query));
        ((INotifyDictionaryChanged<TKey, int>)query).DictionaryChanged += (_, e) => follower.Follow(held =>
        {
            foreach (var (key, _) in e.OldItems)
                held.Remove(key);
            foreach (var (key, value) in e.NewItems)
                held.Add(key, value);
        }, e.Action is NotifyDictionaryChangedAction.Reset);
        return () => Shown(follower.Held.Values.OrderBy(value => value));
    }

    /// <summary>
    /// Queries of every kind over a source, each with what it is to show by the language's own operators
    /// </summary>
    internal static List<(string Name, Func<string> Shows, Func<string> Expected)> Queries(CollectionObserver observer, ObservableRangeCollection<Item> source, Item limit, List<IDisposable> made, ObservableDictionary<int, int>? numbers = null)
    {
        T keep<T>(T query)
            where T : IDisposable
        {
            made.Add(query);
            return query;
        }
        var root = keep(observer.ObserveReadOnlyList(source));
        var ranks = keep(root.ObserveSelect(x => x.Rank));
        var above = keep(root.ObserveWhere(x => x.Rank > 2));
        var aboveRanks = keep(above.ObserveSelect(x => x.Rank));
        var ordered = keep(keep(root.ObserveOrderBy(x => x.Rank)).ObserveSelect(x => x.Rank));
        var grouped = keep(root.ObserveGroupBy(x => x.Rank % 2));
        var lookup = keep(root.ObserveToLookup(x => x.Rank % 2));
        var distinct = keep(ranks.ObserveDistinct());
        var dictionary = keep(root.ObserveToDictionary(x => x, x => x.Rank));
        var dictionaryWhere = keep(dictionary.ObserveWhere((x, rank) => rank > 2));
        var dictionarySelect = keep(dictionary.ObserveSelect((x, rank) => x, (x, rank) => rank * 2));
        var dictionaryValues = keep(dictionary.ObserveToCollection((x, rank) => rank));
        var concatenated = keep(aboveRanks.ObserveConcat(ranks));
        var flattened = keep(root.ObserveSelectMany(x => new[] { x.Rank, -x.Rank }));
        var ofType = keep(ranks.ObserveOfType<int>());
        var synchronized = keep(ranks.ObserveUsingSyncRoot(new object()));
        var sum = keep(ranks.ObserveSum());
        var count = keep(above.ObserveCount());
        var max = keep(ranks.ObserveMax());
        var any = keep(root.ObserveAny(x => x.Rank > 6));
        numbers ??= [];
        var parts = keep(root.ObserveSelectMany(x => x.Parts));
        var dictionaryRoot = keep(observer.ObserveReadOnlyDictionary(numbers));
        var dictionaryAbove = keep(dictionaryRoot.ObserveWhere((key, value) => value > 2));
        var concurrent = keep(dictionaryAbove.ObserveConcurrently());
        var inCallback = keep(ranks.ObserveUsingSynchronizationCallback(new object(), (_, _, act, _) => act()));
        var onContext = keep(ranks.ObserveUsingSynchronizationContext(new SynchronizationContext()));
        var dictionaryOnContext = keep(dictionary.ObserveUsingSynchronizationContext(new SynchronizationContext()));
        var (followedSelect, followedWhere, followedOrder, followedConcat, followedParts) = (Following(ranks), Following(aboveRanks), Following(ordered), Following(concatenated), Following(parts));
        var (followedLock, followedCallback, followedContext, followedSum, followedMax) = (Following(synchronized), Following(inCallback), Following(onContext), Following(sum), Following(max));
        var (followedDictionary, followedDictionaryWhere, followedDictionaryContext) = (Following(dictionary), Following(dictionaryWhere), Following(dictionaryOnContext));
        var aggregate = keep(ranks.ObserveAggregate(() => 0, (accumulated, rank) => accumulated + rank, accumulated => accumulated));
        var all = keep(root.ObserveAll(x => x.Rank < 8));
        var average = keep(root.ObserveAverage(x => (double)x.Rank));
        var appended = keep(keep(ranks.ObserveAppend(100)).ObservePrepend(200));
        var cast = keep(ranks.ObserveCast<object>());
        var first = keep(ranks.ObserveFirst(rank => rank > 2));
        var last = keep(ranks.ObserveLastOrDefault());
        var individual = keep(ranks.ObserveIndividualChanges());
        var largest = keep(root.ObserveMaxBy(x => x.Rank));
        var ranked = source[4];
        var position = keep(root.ObserveRank(ranked, (x => x.Rank, false)));
        var sliced = keep(keep(ranks.ObserveSkip(1)).ObserveTake(2));
        var dictionaryAll = keep(dictionaryRoot.ObserveAll((key, value) => value < 7));
        var dictionaryAny = keep(dictionaryRoot.ObserveAny((key, value) => value > 7));
        var dictionaryCast = keep(dictionaryRoot.ObserveCast<object>());
        var dictionaryCount = keep(dictionaryRoot.ObserveCount());
        var dictionaryFirst = keep(dictionaryRoot.ObserveFirstOrDefault(Comparer<int>.Default));
        var dictionarySum = keep(dictionaryRoot.ObserveSum((key, value) => value));
        var dictionaryValue = keep(dictionaryRoot.ObserveValueForOrDefault(3));
        var scaled = keep(root.ObserveSelect(x => x.Rank * limit.Rank));
        var limited = keep(root.ObserveWhere(x => x.Rank > limit.Rank));
        static string Sorted(IEnumerable<int> numbers) =>
            Shown(numbers.OrderBy(number => number));
        return
        [
            ("Select", () => Shown(ranks), () => Shown(source.Select(x => x.Rank))),
            ("Where", () => Shown(aboveRanks), () => Shown(source.Where(x => x.Rank > 2).Select(x => x.Rank))),
            ("OrderBy", () => Shown(ordered), () => Shown(source.Select(x => x.Rank).OrderBy(rank => rank))),
            ("GroupBy", () => Shown(grouped.OrderBy(group => group.Key).Select(group => $"{group.Key}:{Sorted(group.Select(x => x.Rank))}")), () => Shown(source.GroupBy(x => x.Rank % 2).OrderBy(group => group.Key).Select(group => $"{group.Key}:{Sorted(group.Select(x => x.Rank))}"))),
            ("Lookup", () => Sorted(lookup[0].Concat(lookup[1]).Select(x => x.Rank)), () => Sorted(source.Select(x => x.Rank))),
            ("Distinct", () => Sorted(distinct), () => Sorted(source.Select(x => x.Rank).Distinct())),
            ("ToDictionary", () => Sorted(dictionary.Values), () => Sorted(source.Select(x => x.Rank))),
            ("Where of a dictionary", () => Sorted(dictionaryWhere.Values), () => Sorted(source.Select(x => x.Rank).Where(rank => rank > 2))),
            ("Select of a dictionary", () => Sorted(dictionarySelect.Values), () => Sorted(source.Select(x => x.Rank * 2))),
            ("ToCollection", () => Sorted(dictionaryValues), () => Sorted(source.Select(x => x.Rank))),
            ("Concat", () => Shown(concatenated), () => Shown(source.Select(x => x.Rank).Where(rank => rank > 2).Concat(source.Select(x => x.Rank)))),
            ("SelectMany", () => Shown(flattened), () => Shown(source.SelectMany(x => new[] { x.Rank, -x.Rank }))),
            ("OfType", () => Shown(ofType), () => Shown(source.Select(x => x.Rank))),
            ("UsingSyncRoot", () => Shown(synchronized), () => Shown(source.Select(x => x.Rank))),
            ("Sum", () => $"{sum.Evaluation.Result}", () => $"{source.Sum(x => x.Rank)}"),
            ("Count", () => $"{count.Evaluation.Result}", () => $"{source.Count(x => x.Rank > 2)}"),
            ("Max", () => $"{max.Evaluation.Result}", () => $"{source.Max(x => x.Rank)}"),
            ("SelectMany of collections", () => Shown(parts), () => Shown(source.SelectMany(x => x.Parts))),
            ("a dictionary's Where", () => Sorted(dictionaryAbove.Values), () => Sorted(numbers.Values.Where(value => value > 2))),
            ("ToConcurrentDictionary", () => Sorted(concurrent.Values), () => Sorted(numbers.Values.Where(value => value > 2))),
            ("UsingSynchronizationCallback", () => Shown(inCallback), () => Shown(source.Select(x => x.Rank))),
            ("UsingSynchronizationContext", () => Shown(onContext), () => Shown(source.Select(x => x.Rank))),
            ("a dictionary UsingSynchronizationContext", () => Sorted(dictionaryOnContext.Values), () => Sorted(source.Select(x => x.Rank))),
            ("what Select announced", followedSelect, () => Shown(source.Select(x => x.Rank))),
            ("what Where announced", followedWhere, () => Shown(source.Select(x => x.Rank).Where(rank => rank > 2))),
            ("what OrderBy announced", followedOrder, () => Shown(source.Select(x => x.Rank).OrderBy(rank => rank))),
            ("what Concat announced", followedConcat, () => Shown(source.Select(x => x.Rank).Where(rank => rank > 2).Concat(source.Select(x => x.Rank)))),
            ("what SelectMany announced", followedParts, () => Shown(source.SelectMany(x => x.Parts))),
            ("what UsingSyncRoot announced", followedLock, () => Shown(source.Select(x => x.Rank))),
            ("what UsingSynchronizationCallback announced", followedCallback, () => Shown(source.Select(x => x.Rank))),
            ("what UsingSynchronizationContext announced", followedContext, () => Shown(source.Select(x => x.Rank))),
            ("what Sum announced", followedSum, () => $"{source.Sum(x => x.Rank)}"),
            ("what Max announced", followedMax, () => $"{source.Max(x => x.Rank)}"),
            ("what ToDictionary announced", followedDictionary, () => Sorted(source.Select(x => x.Rank))),
            ("what Where of a dictionary announced", followedDictionaryWhere, () => Sorted(source.Select(x => x.Rank).Where(rank => rank > 2))),
            ("what a dictionary UsingSynchronizationContext announced", followedDictionaryContext, () => Sorted(source.Select(x => x.Rank))),
            ("Aggregate", () => $"{aggregate.Evaluation.Result}", () => $"{source.Sum(x => x.Rank)}"),
            ("All", () => $"{all.Evaluation.Result}", () => $"{source.All(x => x.Rank < 8)}"),
            ("Average", () => $"{average.Evaluation.Result:F6}", () => $"{source.Average(x => (double)x.Rank):F6}"),
            ("Append and Prepend", () => Shown(appended), () => Shown(source.Select(x => x.Rank).Append(100).Prepend(200))),
            ("Cast", () => Shown(cast), () => Shown(source.Select(x => x.Rank))),
            ("First", () => $"{first.Evaluation.Result}", () => $"{source.Select(x => x.Rank).FirstOrDefault(rank => rank > 2)}"),
            ("Last", () => $"{last.Evaluation.Result}", () => $"{source.Select(x => x.Rank).LastOrDefault()}"),
            ("IndividualChanges", () => Shown(individual), () => Shown(source.Select(x => x.Rank))),
            ("MaxBy", () => $"{largest.Evaluation.Result?.Rank}", () => $"{source.Max(x => x.Rank)}"),
            ("Rank", () => $"{position.Evaluation.Result.Ahead}", () => $"{(source.Contains(ranked) ? source.Count(x => x.Rank < ranked.Rank) : 0)}"),
            ("Skip and Take", () => Shown(sliced), () => Shown(source.Select(x => x.Rank).Skip(1).Take(2))),
            ("All of a dictionary", () => $"{dictionaryAll.Evaluation.Result}", () => $"{numbers.Values.All(value => value < 7)}"),
            ("Any of a dictionary", () => $"{dictionaryAny.Evaluation.Result}", () => $"{numbers.Values.Any(value => value > 7)}"),
            ("Cast of a dictionary", () => Sorted(dictionaryCast.Values.Cast<int>()), () => Sorted(numbers.Values)),
            ("Count of a dictionary", () => $"{dictionaryCount.Evaluation.Result}", () => $"{numbers.Count}"),
            ("First of a dictionary", () => $"{dictionaryFirst.Evaluation.Result}", () => $"{numbers.OrderBy(pair => pair.Key).FirstOrDefault()}"),
            ("Sum of a dictionary", () => $"{dictionarySum.Evaluation.Result}", () => $"{numbers.Values.Sum()}"),
            ("ValueFor of a dictionary", () => $"{dictionaryValue.Evaluation.Result}", () => $"{(numbers.TryGetValue(3, out var value) ? value : 0)}"),
            ("Select by what every element reads", () => Shown(scaled), () => Shown(source.Select(x => x.Rank * limit.Rank))),
            ("Where by what every element reads", () => Shown(limited.Select(x => x.Rank)), () => Shown(source.Select(x => x.Rank).Where(rank => rank > limit.Rank))),
            ("Any", () => $"{any.Evaluation.Result}", () => $"{source.Any(x => x.Rank > 6)}")
        ];
    }

    /// <summary>
    /// Yields what a query kept by a synchronization callback shows and announced, which an interrupt can leave as it was before a change until its source changes again, since nothing else calls the callback
    /// </summary>
    internal static Dictionary<string, string> ShownByTheCallback(List<(string Name, Func<string> Shows, Func<string> Expected)> queries) =>
        queries.Where(query => query.Name is "UsingSynchronizationCallback" or "what UsingSynchronizationCallback announced").ToDictionary(query => query.Name, query => query.Shows());

    /// <summary>
    /// Asserts that every query shows what its source holds, or, where what some showed before a change is given, that those show either that, whole, or what their source holds
    /// </summary>
    internal static void AssertShowRight(List<(string Name, Func<string> Shows, Func<string> Expected)> queries, string when, Dictionary<string, string>? before = null)
    {
        var wrong = new List<string>();
        foreach (var (name, shows, expected) in queries)
        {
            var (should, does) = (expected(), shows());
            if (should != does && !(before is not null && before.TryGetValue(name, out var shown) && shown == does))
                wrong.Add($"{name} shows {does} for {should}");
        }
        Assert.AreEqual(0, wrong.Count, $"{when}: {string.Join("; ", wrong)}");
    }

    /// <summary>
    /// What can be played
    /// </summary>
    internal static readonly string[] Names = ["an element", "what every element reads", "an addition", "additions", "a removal", "a replacement", "a move", "a reset", "an element's collection", "a reset of an element's collection", "a dictionary", "a reset of a dictionary", "building"];

    /// <summary>
    /// Plays one of the plays with an interrupt at the point specified, counted from one among those the changing thread reaches while it is played, yielding whether there was such a point, and what was wrong after it
    /// </summary>
    public static (bool Interrupted, string? Wrong) Play(string name, bool observesElementsDirectly, int point, Action<Func<string, bool>?> setReached)
    {
        var reports = new List<Exception>();
        var observer = Observer(observesElementsDirectly, reports);
        var limit = new Item(2);
        var items = Enumerable.Range(1, 5).Select(rank => new Item(rank)).ToArray();
        var source = new ObservableRangeCollection<Item>(items);
        var made = new List<IDisposable>();
        var numbers = new ObservableDictionary<int, int> { [1] = 1, [3] = 3, [5] = 5 };
        var queries = name == "building" ? [] : Queries(observer, source, limit, made, numbers);
        var before = ShownByTheCallback(queries);
        var changesSource = name is "an addition" or "additions" or "a removal" or "a replacement" or "a move" or "a reset" or "a dictionary" or "a reset of a dictionary";
        var all = changesSource ? queries.ToDictionary(query => query.Name, query => query.Shows()) : before;
        Func<string> rootsShow = () => "";
        if (changesSource)
        {
            var root = observer.ObserveReadOnlyList(source);
            var dictionaryRoot = observer.ObserveReadOnlyDictionary(numbers);
            made.Add(root);
            made.Add(dictionaryRoot);
            rootsShow = () => $"{Shown(root.Select(item => item.Rank))}; {Shown(dictionaryRoot.OrderBy(pair => pair.Key))}";
        }
        var rootsShowed = rootsShow();
        var changing = 0;
        var reached = 0;
        var interrupted = false;
        string? where = null;
        var isContended = false;
        setReached(call =>
        {
            if (Environment.CurrentManagedThreadId != Volatile.Read(ref changing) || !isContended && ++reached != point)
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            isContended = false;
            interrupted = true;
            where = call + " in " + string.Join(" < ", new System.Diagnostics.StackTrace(2, false).GetFrames().Select(frame => frame.GetMethod()).Where(method => method is not null).Take(7).Select(method => $"{method!.DeclaringType?.Name}.{method.Name}"));
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        try
        {
            (Exception? Threw, bool Met) outcome;
            try
            {
                outcome = OnAThread(() =>
                {
                    Volatile.Write(ref changing, Environment.CurrentManagedThreadId);
                    switch (name)
                    {
                        case "an element":
                            items[0].Rank = 8;
                            break;
                        case "what every element reads":
                            limit.Rank = 3;
                            break;
                        case "an addition":
                            source.Insert(1, new Item(7));
                            break;
                        case "additions":
                            source.InsertRange(2, [new Item(7), new Item(3), new Item(1)]);
                            break;
                        case "a removal":
                            source.RemoveAt(3);
                            break;
                        case "a replacement":
                            source[2] = new Item(9);
                            break;
                        case "a move":
                            source.Move(0, 3);
                            break;
                        case "an element's collection":
                            items[1].Parts.Insert(1, 4);
                            break;
                        case "a reset of an element's collection":
                            items[1].Parts.Clear();
                            break;
                        case "a dictionary":
                            numbers.Add(7, 7);
                            break;
                        case "a reset of a dictionary":
                            numbers.Reset(new Dictionary<int, int> { [3] = 8, [9] = 9 });
                            break;
                        case "a reset":
                            source.Reset([new Item(6), items[2], items[0]]);
                            break;
                        default:
                            queries = Queries(observer, source, limit, made, numbers);
                            break;
                    }
                });
            }
            finally
            {
                setReached(null);
            }
            if (interrupted != (outcome.Met || outcome.Threw is ThreadInterruptedException) || outcome.Met && outcome.Threw is ThreadInterruptedException)
                return (interrupted, $"the interrupt was lost, or met twice, at {where}");
            if (outcome.Threw is { } threw and not ThreadInterruptedException)
                return (interrupted, $"{threw.GetType().Name} {threw.Message} {threw.InnerException?.GetType().Name} was thrown for an interrupt at {where}");
            if (queries.Count == 0)
                queries = Queries(observer, source, limit, made, numbers);
            AssertShowRight(queries, $"interrupted at {where}", rootsShow() == rootsShowed ? all : before);
            source.Insert(0, new Item(9));
            items[2].Rank = 4;
            limit.Rank = 4;
            items[2].Parts.Add(6);
            numbers[3] = 6;
            numbers.Add(11, 11);
            source.RemoveAt(source.Count - 1);
            AssertShowRight(queries, $"interrupted at {where}, and after another change");
            for (var i = made.Count - 1; i >= 0; --i)
                made[i].Dispose();
            var listened = items.Append(limit).Concat(source).Distinct().Sum(item => item.Listeners);
            if (listened != 0)
                return (interrupted, $"{listened} handlers are left once every query is disposed of, interrupted at {where}");
            return (interrupted, reports.Count == 0 ? null : $"{reports.Count} reported for an interrupt at {where}: {reports[0]}");
        }
        catch (Exception ex)
        {
            return (interrupted, $"{ex.GetType().Name} {ex.Message} (interrupted at {where})");
        }
    }

    /// <summary>
    /// What an observer makes of an element, which is to be disposed of once, by the query which holds it
    /// </summary>
    public sealed class Made(int rank) :
        IDisposable
    {
        int disposals;

        internal static readonly ConcurrentQueue<Made> All = new();

        internal int Disposals =>
            Volatile.Read(ref disposals);

        internal int Rank { get; } = rank;

        public void Dispose() =>
            Interlocked.Increment(ref disposals);

        internal static Made Of(int rank)
        {
            var made = new Made(rank);
            All.Enqueue(made);
            return made;
        }
    }

    /// <summary>
    /// The ways an element's values are come by, every one of which a disposal lets go of by its own means
    /// </summary>
    internal static readonly string[] Paths = ["direct", "accelerated", "graph"];

    /// <summary>
    /// Queries of the kinds <see cref="Queries"/> has none of, with those which hold what they made of their elements
    /// </summary>
    static void MoreQueries(CollectionObserver observer, ObservableRangeCollection<Item> source, List<IDisposable> made, ObservableDictionary<int, int> numbers)
    {
        T keep<T>(T query)
            where T : IDisposable
        {
            made.Add(query);
            return query;
        }
        var root = keep(observer.ObserveReadOnlyList(source));
        var things = keep(root.ObserveSelect(x => Made.Of(x.Rank)));
        keep(things.ObserveGroupBy(thing => thing.Rank % 2));
        keep(things.ObserveToLookup(thing => thing.Rank % 2));
        keep(root.ObserveWhere(x => Made.Of(x.Rank).Rank > 2));
        keep(root.ObserveOrderBy(x => Made.Of(x.Rank).Rank));
        keep(root.ObserveToDictionary(x => x, x => Made.Of(x.Rank)));
        var dictionary = keep(observer.ObserveReadOnlyDictionary(numbers));
        keep(dictionary.ObserveSelect((key, value) => key, (key, value) => Made.Of(value)));
        keep(dictionary.ObserveToCollection((key, value) => Made.Of(value)));
        keep(dictionary.ObserveAggregate(() => 0, (accumulated, key, value) => accumulated + value, accumulated => accumulated));
        keep(dictionary.ObserveUsingSynchronizationContextEventually(new SynchronizationContext()));
        keep(root.ObserveUsingSyncRootEventually(new object()));
        keep(root.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, act, _) => act()));
        keep(root.ObserveUsingSynchronizationContextEventually(new SynchronizationContext()));
        keep(root.ObserveElementAt(1));
        keep(root.ObserveElementAt(count => count - 2));
        keep(observer.ObserveEnumerable((IEnumerable)source));
        keep(observer.ObserveEnumerable<Item>(source));
        keep(observer.ObserveList((IList)source));
        keep(observer.ObserveList<Item>(source));
        foreach (var query in made.ToList())
            switch (query)
            {
                case INotifyCollectionChanged collection:
                    collection.CollectionChanged += (_, _) => { };
                    break;
                case INotifyPropertyChanged scalar:
                    scalar.PropertyChanged += (_, _) => { };
                    break;
            }
    }

    /// <summary>
    /// Disposes of a query of every kind with an interrupt at the point specified, counted from one among those the disposing thread reaches, yielding whether there was such a point, and what was not let go of, or was more than once, when the observer was next used
    /// </summary>
    public static (bool Interrupted, string? Wrong) PlayDisposals(string path, int point, Action<Func<string, bool>?> setReached)
    {
        var reports = new List<Exception>();
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = path == "direct", UseObservationAcceleration = path != "graph" };
        options.AddMethodReturnValueDisposal(typeof(Made).GetMethod(nameof(Made.Of), BindingFlags.NonPublic | BindingFlags.Static)!);
        var observer = new CollectionObserver(new ExpressionObserver(options));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        };
        Made.All.Clear();
        var limit = new Item(2);
        var items = Enumerable.Range(1, 5).Select(rank => new Item(rank)).ToArray();
        var source = new ObservableRangeCollection<Item>(items);
        var numbers = new ObservableDictionary<int, int> { [1] = 1, [3] = 3, [5] = 5 };
        string? left(string when)
        {
            var listened = items.Append(limit).Sum(item => item.Listeners);
            var sources = ListenersOf(source, typeof(ObservableCollection<Item>)) + ListenersOf(numbers, typeof(ObservableDictionary<int, int>));
            var kept = Made.All.Count(made => made.Disposals == 0);
            var again = Made.All.Count(made => made.Disposals > 1);
            return listened + sources + kept + again == 0 ? null : $"{listened} handlers of elements, {sources} of sources, {kept} values not disposed of and {again} more than once {when}";
        }
        var made = new List<IDisposable>();
        Queries(observer, source, limit, made, numbers);
        MoreQueries(observer, source, made, numbers);
        var disposing = 0;
        var reached = 0;
        var interrupted = false;
        string? where = null;
        var isContended = false;
        setReached(call =>
        {
            if (Environment.CurrentManagedThreadId != Volatile.Read(ref disposing) || !isContended && ++reached != point)
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            isContended = false;
            interrupted = true;
            where = call + " in " + string.Join(" < ", new System.Diagnostics.StackTrace(2, false).GetFrames().Select(frame => frame.GetMethod()).Where(method => method is not null).Take(7).Select(method => $"{method!.DeclaringType?.Name}.{method.Name}"));
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        try
        {
            (Exception? Threw, bool Met) outcome;
            try
            {
                outcome = OnAThread(() =>
                {
                    Volatile.Write(ref disposing, Environment.CurrentManagedThreadId);
                    for (var i = made.Count - 1; i >= 0; --i)
                        made[i].Dispose();
                });
            }
            finally
            {
                setReached(null);
            }
            if (outcome.Threw is { } threw)
                return (interrupted, $"a disposal threw {threw.GetType().Name} {threw.Message} for an interrupt at {where}");
            if (interrupted != outcome.Met)
                return (interrupted, $"the interrupt was lost at {where}");
            using (var other = observer.ObserveReadOnlyList<int>([1]))
                Assert.AreEqual(1, other.Count);
            if (left("once the observer was next used") is { } first)
                return (interrupted, $"{first}, interrupted at {where}");
            made.Clear();
            AssertShowRight(Queries(observer, source, limit, made, numbers), $"made again, interrupted at {where}");
            MoreQueries(observer, source, made, numbers);
            for (var i = made.Count - 1; i >= 0; --i)
                made[i].Dispose();
            if (left("once every query made again was disposed of") is { } second)
                return (interrupted, $"{second}, interrupted at {where}");
            return (interrupted, reports.Count == 0 ? null : $"{reports.Count} reported for an interrupt at {where}: {reports[0]}");
        }
        catch (Exception ex)
        {
            return (interrupted, $"{ex.GetType().Name} {ex.Message} (interrupted at {where})");
        }
    }

    /// <summary>
    /// The uses of an observer other than reading a query or an observation, each of which does what the engine owes; disposing of a query or an observation is none, as it lets go of what is owed for that rather than doing it
    /// </summary>
    internal static readonly string[] Uses = ["an observation made", "a handler added", "a handler removed"];

    /// <summary>
    /// A query and a projection of it, which makes a value for each element, disposed of by a thread interrupted at the point specified, then the observer used once, in the way specified, by another thread, after which nothing the disposal was to let go of is held
    /// </summary>
    public static (bool Interrupted, string? Wrong) PlayDisposalBeforeAUse(string path, string use, int point, Action<Func<string, bool>?> setReached)
    {
        var reports = new List<Exception>();
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = path == "direct", UseObservationAcceleration = path != "graph" };
        options.AddMethodReturnValueDisposal(typeof(Made).GetMethod(nameof(Made.Of), BindingFlags.NonPublic | BindingFlags.Static)!);
        var observer = new CollectionObserver(new ExpressionObserver(options));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        };
        Made.All.Clear();
        var items = Enumerable.Range(1, 5).Select(rank => new Item(rank)).ToArray();
        var source = new ObservableRangeCollection<Item>(items);
        var otherItem = new Item(50);
        var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<Item>([otherItem]));
        var otherSelect = other.ObserveSelect(x => x.Rank + 1);
        var spare = other.ObserveSelect(x => x.Rank + 2);
        var observation = observer.ExpressionObserver.Observe(x => x.Rank, otherItem);
        NotifyCollectionChangedEventHandler handler = (_, _) => { };
        otherSelect.CollectionChanged += handler;
        var root = observer.ObserveReadOnlyList(source);
        var made = new List<IDisposable> { root, root.ObserveSelect(x => Made.Of(x.Rank)) };
        var disposing = 0;
        var reached = 0;
        var interrupted = false;
        string? where = null;
        var isContended = false;
        setReached(call =>
        {
            if (Environment.CurrentManagedThreadId != Volatile.Read(ref disposing) || !isContended && ++reached != point)
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            isContended = false;
            interrupted = true;
            where = call + " in " + string.Join(" < ", new System.Diagnostics.StackTrace(2, false).GetFrames().Select(frame => frame.GetMethod()).Where(method => method is not null).Take(7).Select(method => $"{method!.DeclaringType?.Name}.{method.Name}"));
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        try
        {
            (Exception? Threw, bool Met) outcome;
            try
            {
                outcome = OnAThread(() =>
                {
                    Volatile.Write(ref disposing, Environment.CurrentManagedThreadId);
                    for (var i = made.Count - 1; i >= 0; --i)
                        made[i].Dispose();
                });
            }
            finally
            {
                setReached(null);
            }
            if (outcome.Threw is { } threw)
                return (interrupted, $"a disposal threw {threw.GetType().Name} {threw.Message} for an interrupt at {where}");
            var used = OnAThread(() =>
            {
                switch (use)
                {
                    case "an observation made":
                        observer.ExpressionObserver.Observe(x => x.Rank * 3, otherItem).Dispose();
                        break;
                    case "a query disposed of":
                        spare.Dispose();
                        break;
                    case "an observation disposed of":
                        observation.Dispose();
                        break;
                    case "a handler added":
                        spare.CollectionChanged += handler;
                        break;
                    case "a handler removed":
                        otherSelect.CollectionChanged -= handler;
                        break;
                }
            });
            if (used.Threw is { } useThrew)
                return (interrupted, $"{use} threw {useThrew.GetType().Name} {useThrew.Message} after an interrupt at {where}");
            var listened = items.Sum(item => item.Listeners);
            var sources = ListenersOf(source, typeof(ObservableCollection<Item>));
            var kept = Made.All.Count(value => value.Disposals == 0);
            if (listened + sources + kept != 0)
                return (interrupted, $"{listened} handlers of elements, {sources} of sources and {kept} values not disposed of after {use}, interrupted at {where}");
            return (interrupted, reports.Count == 0 ? null : $"{reports.Count} reported for an interrupt at {where}: {reports[0]}");
        }
        catch (Exception ex)
        {
            return (interrupted, $"{ex.GetType().Name} {ex.Message} (interrupted at {where})");
        }
    }

    /// <summary>
    /// A context which runs what is posted or sent to it in turn on one thread, a thread of its own or a thread of the pool it holds for as long as it lives, and counts what it meets as its own: the interrupts its thread sees as it waits for the next callback, and what a callback lets escape
    /// </summary>
    internal sealed class ThreadOwnedContext :
        SynchronizationContext,
        IDisposable
    {
        public ThreadOwnedContext(bool onThePool = false)
        {
            if (onThePool)
            {
                using var started = new ManualResetEventSlim();
                Task.Run(() =>
                {
                    Thread = Thread.CurrentThread;
                    started.Set();
                    Run();
                });
                started.Wait();
                return;
            }
            Thread = new Thread(Run) { IsBackground = true };
            Thread.Start();
        }

        readonly BlockingCollection<(SendOrPostCallback Callback, object? State, ManualResetEventSlim? Done)> queue = [];
        int interruptsSeen;
        int escaped;

        public Thread Thread { get; private set; } = null!;

        public int InterruptsSeen =>
            Volatile.Read(ref interruptsSeen);

        public int Escaped =>
            Volatile.Read(ref escaped);

        public override SynchronizationContext CreateCopy() =>
            this;

        public void Dispose() =>
            queue.CompleteAdding();

        public override void Post(SendOrPostCallback d, object? state) =>
            queue.Add((d, state, null));

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (Thread.CurrentThread == Thread)
            {
                d(state);
                return;
            }
            using var done = new ManualResetEventSlim();
            queue.Add((d, state, done));
            done.Wait();
        }

        /// <summary>
        /// Waits until the queue is empty and the thread waits for more, so that whatever it was handed has been run
        /// </summary>
        public void Settle()
        {
            using var ran = new ManualResetEventSlim();
            Post(_ => ran.Set(), null);
            ran.Wait(5000);
            Post(_ => { }, null);
            Thread.Sleep(20);
        }

        void Run()
        {
            SetSynchronizationContext(this);
            while (true)
            {
                (SendOrPostCallback Callback, object? State, ManualResetEventSlim? Done) next;
                try
                {
                    if (!queue.TryTake(out next, Timeout.Infinite))
                        return;
                }
                catch (ThreadInterruptedException)
                {
                    Interlocked.Increment(ref interruptsSeen);
                    continue;
                }
                try
                {
                    next.Callback(next.State);
                }
                catch (Exception)
                {
                    Interlocked.Increment(ref escaped);
                }
                finally
                {
                    next.Done?.Set();
                }
            }
        }
    }

    /// <summary>
    /// A context which runs what is posted to it as the base one does, on threads of the pool in no order, and which can be waited for until it has run all of it
    /// </summary>
    sealed class PooledContext :
        SynchronizationContext
    {
        int posted;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref posted);
            base.Post(_ =>
            {
                try
                {
                    d(state);
                }
                finally
                {
                    Interlocked.Decrement(ref posted);
                }
            }, null);
        }

        public bool Settle() =>
            SpinWait.SpinUntil(() => Volatile.Read(ref posted) == 0, 5000);
    }

    /// <summary>
    /// The ways in which a query hands work of the library's own to threads it does not own: each kind of query kept eventually consistent and each kept by sending, for collections and dictionaries, with each kind of context that runs what it is handed on another thread, the base context, which posts to the thread pool, the library's own async context, which runs everything on the pool, and a context with a thread of its own; the base context runs what is sent to it on the sending thread, handing nothing off; and a context which pumps on a thread of the pool it holds for good, which the library cannot tell from the pool, a limit these pin
    /// </summary>
    internal static readonly string[] HandOffs =
    [
        "a collection, a sync root, eventually",
        "a collection, a synchronization callback, eventually",
        .. new[] { "a collection", "a dictionary" }.SelectMany(shape => new[]
        {
            $"{shape}, the base context, eventually",
            $"{shape}, an async context, eventually",
            $"{shape}, a context with a thread of its own, eventually",
            $"{shape}, an async context, sent",
            $"{shape}, a context with a thread of its own, sent"
        }),
        "a collection, a context pumped on a thread of the pool it holds, eventually",
        "a collection, a context pumped on a thread of the pool it holds, sent"
    ];

    /// <summary>
    /// A query which hands work of the library's own to a thread it does not own, in the way specified, whose thread is interrupted at the point specified as it does that work; after which no interrupt is left set on a thread of the pool, which reports the interrupt once instead, a context's own thread sees the interrupt once at its next wait, with nothing reported, a context pumped on a thread of the pool it holds is taken for the pool, its thread seeing nothing and the interrupt reported once, nothing escapes what was handed to the context, no interrupt reaches the thread which changed the source, and the query is a copy of its source, read, where the context has no thread of its own and so reads are not serialized with its deliveries, once its deliveries are done; nothing it handed to a context is left to run when it ends, since the interrupt of the next such play could then be met in it
    /// </summary>
    public static (bool Interrupted, string? Wrong) PlayHandedOffWork(string handOff, int point, Action<Func<string, bool>?> setReached)
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception)>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add((e.Kind, e.Exception));
        };
        var isDictionary = handOff.StartsWith("a dictionary", StringComparison.Ordinal);
        var isPumpedOnThePool = handOff.Contains("pumped on a thread of the pool", StringComparison.Ordinal);
        var ownedContext = handOff.Contains("a thread of its own", StringComparison.Ordinal) || isPumpedOnThePool ? new ThreadOwnedContext(isPumpedOnThePool) : null;
        using var asyncContext = handOff.Contains("an async context", StringComparison.Ordinal) ? new AsyncSynchronizationContext() : null;
        var pooledContext = handOff.Contains("the base context", StringComparison.Ordinal) ? new PooledContext() : null;
        var context = ownedContext ?? asyncContext ?? (SynchronizationContext?)pooledContext;
        void settle()
        {
            Assert.IsTrue(pooledContext?.Settle() ?? true, "what was handed to the context was never done");
            asyncContext?.Send(static _ => { }, null);
        }
        var isSent = handOff.EndsWith("sent", StringComparison.Ordinal);
        var access = new object();
        var list = new ObservableRangeCollection<int>([1, 2, 3]);
        var dictionary = new ObservableDictionary<int, int> { [1] = 1, [2] = 2, [3] = 3 };
        IDisposable root;
        IDisposable query;
        Func<bool> isRight;
        Func<int> countOf;
        if (isDictionary)
        {
            var dictionaryRoot = observer.ObserveReadOnlyDictionary(dictionary);
            var dictionaryQuery = isSent ? dictionaryRoot.ObserveUsingSynchronizationContext(context!) : dictionaryRoot.ObserveUsingSynchronizationContextEventually(context!);
            (root, query) = (dictionaryRoot, dictionaryQuery);
            countOf = () => dictionaryQuery.Count;
            isRight = () => dictionaryQuery.OrderBy(entry => entry.Key).SequenceEqual(dictionary.OrderBy(entry => entry.Key));
        }
        else
        {
            var listRoot = observer.ObserveReadOnlyList(list);
            var listQuery = handOff switch
            {
                _ when handOff.Contains("a sync root", StringComparison.Ordinal) => listRoot.ObserveUsingSyncRootEventually(access),
                _ when handOff.Contains("a synchronization callback", StringComparison.Ordinal) => listRoot.ObserveUsingSynchronizationCallbackEventually(access, (_, _, accessMethod, _) =>
                {
                    lock (access)
                        accessMethod();
                }),
                _ => isSent ? listRoot.ObserveUsingSynchronizationContext(context!) : listRoot.ObserveUsingSynchronizationContextEventually(context!)
            };
            (root, query) = (listRoot, listQuery);
            countOf = () => listQuery.Count;
            isRight = () =>
            {
                lock (access)
                    return listQuery.SequenceEqual(list);
            };
        }
        var isUnserialized = ownedContext is null && context is not null && !isSent;
        var changer = Thread.CurrentThread;
        var reached = 0;
        var interrupted = false;
        var isContended = false;
        Thread? handed = null;
        string? where = null;
        setReached(call =>
        {
            var thread = Thread.CurrentThread;
            if (thread == changer || (ownedContext is null ? !thread.IsThreadPoolThread : thread != ownedContext.Thread) || handed is not null && handed != thread || !isContended && ++reached != point)
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            isContended = false;
            interrupted = true;
            handed = thread;
            where = call + " in " + string.Join(" < ", new System.Diagnostics.StackTrace(2, false).GetFrames().Select(frame => frame.GetMethod()).Where(method => method is not null).Take(7).Select(method => $"{method!.DeclaringType?.Name}.{method.Name}"));
            thread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        try
        {
            string? changerInterrupted = null;
            try
            {
                if (isDictionary)
                {
                    dictionary.Add(4, 4);
                    dictionary.Add(5, 5);
                }
                else
                {
                    list.Add(4);
                    list.Add(5);
                }
                Thread.Sleep(30);
                ownedContext?.Settle();
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                changerInterrupted = "the interrupt reached the thread which changed the source, ";
            }
            setReached(null);
            if (!interrupted)
            {
                query.Dispose();
                root.Dispose();
                ownedContext?.Dispose();
                return (false, changerInterrupted);
            }
            var leftSet = 0;
            if (ownedContext is null)
            {
                var pool = handed!;
                for (var tries = 0; tries < 400 && Volatile.Read(ref leftSet) == 0; ++tries)
                {
                    using var ran = new ManualResetEventSlim();
                    for (var i = 0; i < 8; ++i)
                        ThreadPool.UnsafeQueueUserWorkItem(_ =>
                        {
                            if (Thread.CurrentThread != pool)
                                return;
                            try
                            {
                                Thread.Sleep(0);
                                Thread.Sleep(1);
                            }
                            catch (ThreadInterruptedException)
                            {
                                Interlocked.Increment(ref leftSet);
                            }
                            ran.Set();
                        }, null);
                    ran.Wait(20);
                }
            }
            var right = false;
            for (var i = 0; i < 100 && !right; ++i)
            {
                if (isUnserialized)
                {
                    _ = countOf();
                    settle();
                }
                right = isRight();
                if (!right)
                    Thread.Sleep(10);
            }
            ownedContext?.Settle();
            var isOwnersThread = ownedContext is not null && !isPumpedOnThePool;
            SpinWait.SpinUntil(() =>
            {
                lock (reports)
                    return reports.Count >= (isOwnersThread ? 0 : 1);
            }, 2000);
            var (seen, escaped) = (ownedContext?.InterruptsSeen ?? 0, ownedContext?.Escaped ?? 0);
            query.Dispose();
            root.Dispose();
            ownedContext?.Dispose();
            var wrong = (changerInterrupted ?? "") + (leftSet != 0 ? "a thread of the pool was left interrupted, " : "") + (seen != (isOwnersThread ? 1 : 0) ? $"the context's thread saw the interrupt {seen} times, " : "") + (escaped != 0 ? $"{escaped} escaped what was handed to the context, " : "") + (right ? "" : "the query is behind its source, ");
            lock (reports)
                if (reports.Count != (isOwnersThread ? 0 : 1) || reports.Any(report => report.Kind != ObserverFaultKind.Interrupt))
                    wrong += $"{reports.Count} reported{(reports.Count == 0 ? "" : $" ({reports[0].Kind}: {reports[0].Exception.Message})")}, ";
            return (true, wrong.Length == 0 ? null : $"{wrong}interrupted at {where}");
        }
        finally
        {
            setReached(null);
            settle();
        }
    }

    /// <summary>
    /// The ways a root query's source is changed and something else is read as interrupts of the changing threads are had at random: no other thread; another thread reading an unrelated query of the same observer; another thread reading a query kept eventually consistent under a lock, holding the lock; or two threads changing the source under one lock of theirs, the one interrupted then reading an unrelated query outside that lock as the other changes the source; the source being a list, or a dictionary announcing its changes in each of the ways a root query hears one
    /// </summary>
    internal static readonly string[] Readings = ["nothing else", "an unrelated query read", "a synchronized query read under its lock", "two writers sharing a lock", "an unrelated query read, the source a dictionary", "an unrelated query read, the source a dictionary announcing boxed changes", "an unrelated query read, the source a dictionary announcing changes as a collection does"];

    /// <summary>
    /// A dictionary which announces its changes in one way only, as a base of those which announce them in each of the ways which are not the generic one
    /// </summary>
    class AnnouncingOneWay(ObservableDictionary<int, int> dictionary) :
        IReadOnlyDictionary<int, int>
    {
        protected ObservableDictionary<int, int> Dictionary { get; } = dictionary;

        public int this[int key] =>
            Dictionary[key];

        public int Count =>
            Dictionary.Count;

        public IEnumerable<int> Keys =>
            Dictionary.Keys;

        public IEnumerable<int> Values =>
            Dictionary.Values;

        public bool ContainsKey(int key) =>
            Dictionary.ContainsKey(key);

        public IEnumerator<KeyValuePair<int, int>> GetEnumerator() =>
            Dictionary.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public bool TryGetValue(int key, out int value) =>
            Dictionary.TryGetValue(key, out value);
    }

    sealed class AnnouncingBoxed(ObservableDictionary<int, int> dictionary) :
        AnnouncingOneWay(dictionary),
        INotifyDictionaryChanged
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? DictionaryChanged
        {
            add => ((INotifyDictionaryChanged)Dictionary).DictionaryChanged += value;
            remove => ((INotifyDictionaryChanged)Dictionary).DictionaryChanged -= value;
        }
    }

    sealed class AnnouncingAsACollection(ObservableDictionary<int, int> dictionary) :
        AnnouncingOneWay(dictionary),
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => ((INotifyCollectionChanged)Dictionary).CollectionChanged += value;
            remove => ((INotifyCollectionChanged)Dictionary).CollectionChanged -= value;
        }
    }

    /// <summary>
    /// The source of a root query changed sixty times by a thread interrupted at random, at the rate per thousand points specified, with what else is done as specified, after which, once the source has changed once more with no interrupt, the root query is a copy of it, yielding how many interrupts were had and what was wrong
    /// </summary>
    public static (int Interrupts, string? Wrong) PlayRootChangedAsAnotherReads(string reading, int seed, int perMille, Action<Func<string, bool>?> setReached)
    {
        var reports = new List<Exception>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions()));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        };
        var source = new ObservableRangeCollection<int>([1, 2, 3]);
        var root = observer.ObserveReadOnlyList(source);
        var dictionary = new ObservableDictionary<int, int>(Enumerable.Range(0, 300).ToDictionary(key => key));
        var isDictionary = reading.Contains("the source a dictionary", StringComparison.Ordinal);
        using var dictionaryRoot = isDictionary ? observer.ObserveReadOnlyDictionary(reading.EndsWith("boxed changes", StringComparison.Ordinal) ? new AnnouncingBoxed(dictionary) : reading.EndsWith("a collection does", StringComparison.Ordinal) ? new AnnouncingAsACollection(dictionary) : (IReadOnlyDictionary<int, int>)dictionary) : null;
        var access = new object();
        using var synchronized = reading == "a synchronized query read under its lock" ? root.ObserveUsingSyncRootEventually(access) : null;
        var other = observer.ObserveReadOnlyList<int>([1, 2]);
        var changer = 0;
        var interrupts = 0;
        var isContended = false;
        var armed = true;
        var done = false;
        var random = new Random(seed);
        setReached(call =>
        {
            if (Environment.CurrentManagedThreadId != Volatile.Read(ref changer) || !isContended && (!armed || random.Next(1000) >= perMille))
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            isContended = false;
            ++interrupts;
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        void changeDictionary(Random choices, int i)
        {
            switch (choices.Next(4))
            {
                case 0:
                    dictionary.Reset(Enumerable.Range(i, 300).ToDictionary(key => key));
                    break;
                case 1 when dictionary.Count > 1:
                    dictionary.Remove(dictionary.Keys.First());
                    break;
                case 2 when dictionary.Count > 0:
                    dictionary[dictionary.Keys.First()] = 100 + i;
                    break;
                default:
                    dictionary[1000 + i] = i;
                    break;
            }
        }
        void change(Random choices, int i)
        {
            if (isDictionary)
            {
                changeDictionary(choices, i);
                return;
            }
            switch (choices.Next(6))
            {
                case 0:
                    source.Reset(Enumerable.Range(i, 4));
                    break;
                case 1 when source.Count > 1:
                    source.RemoveAt(choices.Next(source.Count));
                    break;
                case 2 when source.Count > 1:
                    source.Move(0, source.Count - 1);
                    break;
                case 3 when source.Count > 1:
                    source[choices.Next(source.Count)] = 100 + i;
                    break;
                default:
                    source.Insert(choices.Next(source.Count + 1), i);
                    break;
            }
        }
        Thread? reader = reading switch
        {
            _ when reading.StartsWith("an unrelated query read", StringComparison.Ordinal) => new(() =>
            {
                while (!Volatile.Read(ref done))
                    _ = other.Count;
            }),
            "a synchronized query read under its lock" => new(() =>
            {
                while (!Volatile.Read(ref done))
                    lock (access)
                        _ = synchronized!.ToList();
            }),
            "two writers sharing a lock" => new(() =>
            {
                var choices = new Random(seed + 1);
                for (var i = 0; !Volatile.Read(ref done); ++i)
                    lock (access)
                        change(choices, 1000 + i);
            }),
            _ => null
        };
        if (reader is not null)
        {
            reader.IsBackground = true;
            reader.Start();
        }
        OnAThread(() =>
        {
            Volatile.Write(ref changer, Environment.CurrentManagedThreadId);
            var choices = new Random(seed);
            for (var i = 0; i < 60; ++i)
            {
                try
                {
                    if (reading == "two writers sharing a lock")
                        lock (access)
                            change(choices, i);
                    else
                        change(choices, i);
                }
                catch (ThreadInterruptedException)
                {
                }
                if (reading == "two writers sharing a lock")
                    try
                    {
                        _ = other.Count;
                    }
                    catch (ThreadInterruptedException)
                    {
                    }
            }
            armed = false;
        });
        Volatile.Write(ref done, true);
        reader?.Join(5000);
        setReached(null);
        OnAThread(() =>
        {
            lock (access)
            {
                source.Add(999);
                dictionary[9999] = 9999;
            }
        });
        string shown;
        string right;
        lock (access)
            (shown, right) = dictionaryRoot is null ? (string.Join(",", root), string.Join(",", source)) : (string.Join(",", dictionaryRoot.OrderBy(entry => entry.Key)), string.Join(",", dictionary.OrderBy(entry => entry.Key)));
        lock (reports)
            return (interrupts, shown != right ? $"the root holds {shown} where its source holds {right}, with {reports.Count} reported" : reports.Count == 0 ? null : $"{reports.Count} reported: {reports[0]}");
    }

    /// <summary>
    /// Counts the handlers a source's events have
    /// </summary>
    static int ListenersOf(object source, Type declaring) =>
        declaring.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic).Select(field => field.GetValue(source)).OfType<MulticastDelegate>().Sum(handlers => handlers.GetInvocationList().Length);

    /// <summary>
    /// Counts how often an interrupt is met on a thread of the pool by work queued to it, which only that thread is let do, as the next waits the pool's own work makes on it would meet one left set there
    /// </summary>
    static int InterruptsLeftOnThePool(Thread pool)
    {
        var found = 0;
        for (var tries = 0; tries < 400 && Volatile.Read(ref found) == 0; ++tries)
        {
            using var ran = new ManualResetEventSlim();
            for (var i = 0; i < 8; ++i)
                ThreadPool.UnsafeQueueUserWorkItem(_ =>
                {
                    if (Thread.CurrentThread != pool)
                        return;
                    try
                    {
                        Thread.Sleep(0);
                        Thread.Sleep(1);
                    }
                    catch (ThreadInterruptedException)
                    {
                        Interlocked.Increment(ref found);
                    }
                    ran.Set();
                }, null);
            ran.Wait(20);
        }
        return found;
    }

    /// <summary>
    /// The ways a consumer's synchronization callback runs what a query hands it on a thread of the pool: sending, by hopping to the pool and waiting there for it, and eventually, by having the pool run it later
    /// </summary>
    internal static readonly string[] ConsumersCallbacks = ["sent, hop and wait", "eventually, later on the pool"];

    /// <summary>
    /// A query kept by a consumer's synchronization callback, which runs what the query hands it on a thread of the pool, in the way specified, whose thread is interrupted at the point specified as it does that work; after which nothing escapes into the consumer's work, no interrupt is left set on the pool's thread, the interrupt is reported once, as one met on the pool, no interrupt reaches the thread which changed the source, and the query is a copy of its source, once that has changed again where the callback sends, since nothing else makes a delivery which was cut short
    /// </summary>
    public static (bool Interrupted, string? Wrong) PlayConsumersCallback(string kind, int point, Action<Func<string, bool>?> setReached)
    {
        var reports = new List<(ObserverFaultKind Kind, Exception Exception)>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add((e.Kind, e.Exception));
        };
        var list = new ObservableRangeCollection<int>([1, 2, 3]);
        var root = observer.ObserveReadOnlyList(list);
        var access = new object();
        var escaped = 0;
        CollectionSynchronizationCallback hop = (_, _, accessMethod, _) =>
        {
            using var done = new ManualResetEventSlim();
            Exception? thrown = null;
            ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                try
                {
                    lock (access)
                        accessMethod();
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref escaped);
                    thrown = ex;
                }
                finally
                {
                    done.Set();
                }
            }, null);
            done.Wait();
        };
        CollectionSynchronizationCallback later = (_, _, accessMethod, _) => ThreadPool.UnsafeQueueUserWorkItem(_ =>
        {
            try
            {
                lock (access)
                    accessMethod();
            }
            catch (Exception)
            {
                Interlocked.Increment(ref escaped);
            }
        }, null);
        var query = kind == ConsumersCallbacks[0] ? root.ObserveUsingSynchronizationCallback(access, hop) : root.ObserveUsingSynchronizationCallbackEventually(access, later);
        var changer = Thread.CurrentThread;
        var (reached, interrupted, isContended) = (0, false, false);
        Thread? handed = null;
        string? where = null;
        setReached(call =>
        {
            var thread = Thread.CurrentThread;
            if (thread == changer || !thread.IsThreadPoolThread || handed is not null && handed != thread || !isContended && ++reached != point)
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            isContended = false;
            interrupted = true;
            handed = thread;
            where = call + " in " + string.Join(" < ", new System.Diagnostics.StackTrace(2, false).GetFrames().Select(frame => frame.GetMethod()).Where(method => method is not null).Take(7).Select(method => $"{method!.DeclaringType?.Name}.{method.Name}"));
            thread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        try
        {
            string? changerInterrupted = null;
            try
            {
                list.Add(4);
                list.Add(5);
                Thread.Sleep(50);
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                changerInterrupted = "the changer was interrupted, ";
            }
            setReached(null);
            if (!interrupted)
            {
                query.Dispose();
                root.Dispose();
                return (false, changerInterrupted);
            }
            var leftSet = InterruptsLeftOnThePool(handed!);
            if (kind == ConsumersCallbacks[0])
                list.Add(6);
            var right = false;
            for (var i = 0; i < 100 && !right; ++i)
            {
                right = query.SequenceEqual(list);
                if (!right)
                    Thread.Sleep(10);
            }
            SpinWait.SpinUntil(() =>
            {
                lock (reports)
                    return reports.Count >= 1;
            }, 2000);
            query.Dispose();
            root.Dispose();
            var wrong = (changerInterrupted ?? "") + (leftSet != 0 ? "a thread of the pool was left interrupted, " : "") + (escaped != 0 ? $"{escaped} escaped into the consumer's work, " : "") + (right ? "" : "the query is behind its source, ");
            lock (reports)
                if (reports.Count != 1 || reports[0].Kind != ObserverFaultKind.Interrupt)
                    wrong += $"{reports.Count} reported{(reports.Count == 0 ? "" : $" ({reports[0].Kind}: {reports[0].Exception.Message})")}, ";
            return (true, wrong.Length == 0 ? null : $"{wrong}interrupted at {where}");
        }
        finally
        {
            setReached(null);
        }
    }

    /// <summary>
    /// A context with a thread of its own which pumps inside a call into the library, as a handler of a query does with it, running there what is sent to it, and gives a sender back what what it sent threw, as Control.Invoke and Dispatcher.Invoke do
    /// </summary>
    internal sealed class PumpingInsideContext :
        SynchronizationContext,
        IDisposable
    {
        public PumpingInsideContext()
        {
            Thread = new Thread(Run) { IsBackground = true };
            Thread.Start();
        }

        sealed class Item
        {
            public required SendOrPostCallback Callback;
            public object? State;
            public ManualResetEventSlim? Done;
            public Exception? Thrown;
        }

        readonly BlockingCollection<Item> queue = [];
        int interruptsSeen;
        int escaped;
        volatile bool isPumping;

        public Thread Thread { get; }

        public bool IsPumping =>
            isPumping;

        public int InterruptsSeen =>
            Volatile.Read(ref interruptsSeen);

        public int Escaped =>
            Volatile.Read(ref escaped);

        public override SynchronizationContext CreateCopy() =>
            this;

        public void Dispose() =>
            queue.CompleteAdding();

        public override void Post(SendOrPostCallback d, object? state) =>
            queue.Add(new Item { Callback = d, State = state });

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (Thread.CurrentThread == Thread)
            {
                d(state);
                return;
            }
            using var done = new ManualResetEventSlim();
            var item = new Item { Callback = d, State = state, Done = done };
            queue.Add(item);
            done.Wait();
            if (item.Thrown is { } thrown)
                ExceptionDispatchInfo.Throw(thrown);
        }

        void RunOne(Item item)
        {
            try
            {
                item.Callback(item.State);
            }
            catch (Exception ex)
            {
                if (item.Done is null)
                    Interlocked.Increment(ref escaped);
                else
                    item.Thrown = ex;
            }
            finally
            {
                item.Done?.Set();
            }
        }

        public void PumpUntil(Func<bool> stop, int milliseconds)
        {
            isPumping = true;
            try
            {
                var until = Environment.TickCount64 + milliseconds;
                while (!stop() && Environment.TickCount64 < until)
                    if (queue.TryTake(out var item, 10))
                        RunOne(item);
            }
            finally
            {
                isPumping = false;
            }
        }

        public void Settle()
        {
            using var ran = new ManualResetEventSlim();
            Post(_ => ran.Set(), null);
            ran.Wait(5000);
            Thread.Sleep(20);
        }

        void Run()
        {
            SetSynchronizationContext(this);
            while (true)
            {
                Item? item;
                try
                {
                    if (!queue.TryTake(out item, Timeout.Infinite))
                        return;
                }
                catch (ThreadInterruptedException)
                {
                    Interlocked.Increment(ref interruptsSeen);
                    continue;
                }
                catch (InvalidOperationException)
                {
                    return;
                }
                RunOne(item);
            }
        }
    }

    /// <summary>
    /// A query kept by sending to a context which, inside a call into the library, pumps and runs the send there, its thread interrupted at the point specified as it does the send's work; after which the context's thread sees the interrupt once, at its next wait, the change throws nothing, no interrupt reaches the thread which changed the source, nothing is reported, and the query is a copy of its source
    /// </summary>
    public static (bool Interrupted, string? Wrong) PlayContextPumpingInsideACall(string kind, int point, Action<Func<string, bool>?> setReached)
    {
        var reports = new List<Exception>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        };
        using var context = new PumpingInsideContext();
        var list = new ObservableRangeCollection<int>([1, 2, 3]);
        var root = observer.ObserveReadOnlyList(list);
        var query = root.ObserveUsingSynchronizationContext(context);
        var other = new ObservableRangeCollection<int>([1]);
        var otherRoot = observer.ObserveReadOnlyList(other);
        var otherQuery = otherRoot.ObserveSelect(x => x);
        var applied = false;
        var pumpedInside = false;
        otherQuery.CollectionChanged += (_, _) =>
        {
            if (Thread.CurrentThread != context.Thread)
                return;
            pumpedInside = true;
            context.PumpUntil(() => Volatile.Read(ref applied), 3000);
        };
        context.Settle();
        var (reached, interrupted, isContended) = (0, false, false);
        string? where = null;
        setReached(call =>
        {
            var thread = Thread.CurrentThread;
            if (thread != context.Thread || !context.IsPumping || !isContended && ++reached != point)
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            isContended = false;
            interrupted = true;
            where = call + " in " + string.Join(" < ", new System.Diagnostics.StackTrace(2, false).GetFrames().Select(frame => frame.GetMethod()).Where(method => method is not null).Take(7).Select(method => $"{method!.DeclaringType?.Name}.{method.Name}"));
            thread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        try
        {
            context.Post(_ => other.Add(9), null);
            Thread.Sleep(50);
            string? changerInterrupted = null;
            string? threw = null;
            try
            {
                list.Add(4);
            }
            catch (Exception ex)
            {
                threw = ex.GetType().Name;
            }
            Volatile.Write(ref applied, true);
            try
            {
                Thread.Sleep(30);
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                changerInterrupted = "the changer was interrupted, ";
            }
            setReached(null);
            context.Settle();
            if (!interrupted)
            {
                query.Dispose();
                otherQuery.Dispose();
                otherRoot.Dispose();
                root.Dispose();
                return (false, pumpedInside ? changerInterrupted : "the context never pumped inside a call, so this play proves nothing");
            }
            var right = false;
            for (var i = 0; i < 50 && !right; ++i)
            {
                right = query.SequenceEqual(list);
                if (!right)
                    Thread.Sleep(10);
            }
            var seen = context.InterruptsSeen;
            query.Dispose();
            otherQuery.Dispose();
            otherRoot.Dispose();
            root.Dispose();
            var wrong = (changerInterrupted ?? "") + (threw is null ? "" : $"the change threw {threw}, ") + (seen != 1 ? $"the context's thread saw the interrupt {seen} times, " : "") + (context.Escaped != 0 ? $"{context.Escaped} escaped what was posted, " : "") + (right ? "" : "the query is behind its source, ");
            lock (reports)
                if (reports.Count != 0)
                    wrong += $"{reports.Count} reported ({reports[0].GetType().Name}: {reports[0].Message}), ";
            return (true, wrong.Length == 0 ? null : $"{wrong}interrupted at {where}");
        }
        finally
        {
            setReached(null);
        }
    }

    /// <summary>
    /// A query kept eventually through the base context, whose drain on the pool an interrupt cuts short at every attempt until it is given up, its observer's handler of reports quiet or, as the specified kind says, meeting an interrupt on the pool's thread as it is told of what the pool met; after which the drain was given up at its 64th cut, as its report says, which is told of once, as a defect of the library, nothing is thrown on the thread pool, and no interrupt is left set on the pool's thread
    /// </summary>
    public static (bool Interrupted, string? Wrong) PlayGivenUpThenReported(string kind, int point, Action<Func<string, bool>?> setReached)
    {
        var unhandledSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReportSeams")!.GetField("Unhandled", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var unhandled = 0;
        unhandledSeam.SetValue(null, (Action<Exception>)(_ => Interlocked.Increment(ref unhandled)));
        var reports = new List<(ObserverFaultKind Kind, Exception Exception)>();
        var changer = Thread.CurrentThread;
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add((e.Kind, e.Exception));
            if (kind == "the handler meets an interrupt" && Thread.CurrentThread != changer)
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(1);
            }
        };
        var list = new ObservableRangeCollection<int>([1, 2, 3]);
        var root = observer.ObserveReadOnlyList(list);
        var query = root.ObserveUsingSynchronizationContextEventually(new SynchronizationContext());
        var (cuts, isContended) = (0, false);
        Thread? pool = null;
        setReached(call =>
        {
            var thread = Thread.CurrentThread;
            if (thread == changer || !thread.IsThreadPoolThread || pool is not null && pool != thread || cuts >= 80)
                return false;
            if (call == Contended)
            {
                isContended = true;
                return true;
            }
            if (!isContended)
                return false;
            isContended = false;
            ++cuts;
            pool = thread;
            thread.Interrupt();
            Thread.Sleep(Timeout.Infinite);
            return false;
        });
        try
        {
            list.Add(4);
            SpinWait.SpinUntil(() =>
            {
                lock (reports)
                    return reports.Any(report => report.Kind == ObserverFaultKind.LibraryDefect);
            }, 5000);
            Thread.Sleep(200);
            setReached(null);
            var leftSet = pool is null ? 0 : InterruptsLeftOnThePool(pool);
            query.Dispose();
            root.Dispose();
            var wrong = (cuts != 64 ? $"cut {cuts} times, " : "") + (leftSet != 0 ? "a thread of the pool was left interrupted, " : "") + (Volatile.Read(ref unhandled) != 0 ? $"{unhandled} thrown on the thread pool, " : "");
            lock (reports)
            {
                var givenUp = reports.Where(report => report.Kind == ObserverFaultKind.LibraryDefect).ToList();
                if (givenUp.Count != 1 || !givenUp[0].Exception.Message.Contains("64 times", StringComparison.Ordinal))
                    wrong += $"given up {givenUp.Count} times ({string.Join(" | ", givenUp.Select(report => report.Exception.Message))}), ";
            }
            return (true, wrong.Length == 0 ? null : wrong);
        }
        finally
        {
            setReached(null);
            unhandledSeam.SetValue(null, (Action<Exception>)(_ => { }));
        }
    }
}
