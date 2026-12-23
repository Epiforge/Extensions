namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Changes elements of a dictionary whose comparer throws as the queries built over it look up the element's own key, and looks up keys the comparer refuses
/// </summary>
[TestClass]
public class ElementsWhoseKeysCannotBeCompared
{
    public sealed class Item(int score) :
        INotifyPropertyChanged
    {
        int score = score;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Score
        {
            get => Volatile.Read(ref score);
            set
            {
                Volatile.Write(ref score, value);
                PropertyChanged?.Invoke(this, new(nameof(Score)));
            }
        }
    }

    sealed class Touchy :
        IComparer<string>
    {
        int thrown;
        int untilItThrowsOnce = -1;

        public bool IsThrowing { get; set; }

        public string? Refused { get; set; }

        public int Thrown =>
            Volatile.Read(ref thrown);

        public int UntilItThrowsOnce
        {
            set => Volatile.Write(ref untilItThrowsOnce, value);
        }

        public int Compare(string? x, string? y)
        {
            if (IsThrowing || Refused is { } refused && (x == refused || y == refused) || Volatile.Read(ref untilItThrowsOnce) >= 0 && Interlocked.Decrement(ref untilItThrowsOnce) == -1)
            {
                Interlocked.Increment(ref thrown);
                throw new NotSupportedException("these cannot be compared");
            }
            return StringComparer.Ordinal.Compare(x, y);
        }
    }

    sealed class Source(IComparer<string> comparer) :
        IReadOnlyDictionary<string, Item>,
        Epiforge.Extensions.Collections.Generic.ISortKeys<string>,
        INotifyDictionaryChanged<string, Item>
    {
        readonly SortedDictionary<string, Item> pairs = new(StringComparer.Ordinal);

        public event EventHandler<NotifyDictionaryChangedEventArgs<string, Item>>? DictionaryChanged;

        public Item this[string key] =>
            pairs[key];

        public IComparer<string> Comparer =>
            comparer;

        public int Count =>
            pairs.Count;

        public IEnumerable<string> Keys =>
            pairs.Keys;

        public IEnumerable<Item> Values =>
            pairs.Values;

        public void Add(string key, Item value)
        {
            pairs.Add(key, value);
            DictionaryChanged?.Invoke(this, new(NotifyDictionaryChangedAction.Add, [new(key, value)]));
        }

        public bool ContainsKey(string key) =>
            pairs.ContainsKey(key);

        public IEnumerator<KeyValuePair<string, Item>> GetEnumerator() =>
            pairs.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public void Remove(string key)
        {
            var value = pairs[key];
            pairs.Remove(key);
            DictionaryChanged?.Invoke(this, new(NotifyDictionaryChangedAction.Remove, [new(key, value)]));
        }

        public bool TryGetValue(string key, [MaybeNullWhen(false)] out Item value) =>
            pairs.TryGetValue(key, out value);
    }

    sealed class ImmediateSynchronizationContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    /// <summary>
    /// A context which does everything on a thread of its own as the sender waits
    /// </summary>
    sealed class OtherThreadSynchronizationContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            Send(d, state);

        public override void Send(SendOrPostCallback d, object? state)
        {
            ExceptionDispatchInfo? thrown = null;
            var thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                try
                {
                    d(state);
                }
                catch (Exception ex)
                {
                    thrown = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.Start();
            thread.Join();
            thrown?.Throw();
        }
    }

    static readonly Dictionary<string, Func<IObservableDictionaryQuery<string, Item>, IDisposable>> views = new()
    {
        ["all"] = query => query.ObserveAll((_, item) => item.Score > 0),
        ["any"] = query => query.ObserveAny((_, item) => item.Score > 8),
        ["average"] = query => query.ObserveAverage((_, item) => (double)item.Score),
        ["cast of where"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveCast<Item>(),
        ["concurrently of where"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveConcurrently(),
        ["count"] = query => query.ObserveCount((_, item) => item.Score > 0),
        ["first"] = query => query.ObserveFirstOrDefault((_, item) => item.Score > 0),
        ["last"] = query => query.ObserveLastOrDefault((_, item) => item.Score > 0),
        ["max"] = query => query.ObserveMax((_, item) => item.Score),
        ["min"] = query => query.ObserveMin((_, item) => item.Score),
        ["select of values"] = query => query.ObserveSelect((key, _) => key, (_, item) => item.Score),
        ["select of keys"] = query => query.ObserveSelect((key, item) => key + (item.Score > 0 ? "+" : "-"), (_, item) => item),
        ["select of keys which clash"] = query => query.ObserveSelect((_, item) => item.Score, (key, _) => key),
        ["single"] = query => query.ObserveSingleOrDefault((_, item) => item.Score > 8),
        ["sum"] = query => query.ObserveSum((_, item) => item.Score),
        ["synchronization context of where"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext()),
        ["synchronization context of where eventually"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext()),
        ["synchronization context of another thread of where"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveUsingSynchronizationContext(new OtherThreadSynchronizationContext()),
        ["to collection"] = query => query.ObserveToCollection((_, item) => item.Score),
        ["value for of where"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveValueForOrDefault("b"),
        ["value for of a synchronization context of another thread of where"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveUsingSynchronizationContext(new OtherThreadSynchronizationContext()).ObserveValueForOrDefault("b"),
        ["where"] = query => query.ObserveWhere((_, item) => item.Score > 0),
        ["where of where"] = query => query.ObserveWhere((_, item) => item.Score > 0).ObserveWhere((_, item) => item.Score > 1)
    };

    static readonly Dictionary<string, Func<IObservableDictionaryQuery<string, Item>, IObservableDictionaryQuery<string, Item>>> dictionaries = new()
    {
        ["query"] = query => query,
        ["cast"] = query => query.ObserveCast<Item>(),
        ["concurrently"] = query => query.ObserveConcurrently(),
        ["synchronization context"] = query => query.ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext()),
        ["synchronization context eventually"] = query => query.ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext()),
        ["synchronization context of another thread"] = query => query.ObserveUsingSynchronizationContext(new OtherThreadSynchronizationContext()),
        ["synchronization context of another thread eventually"] = query => query.ObserveUsingSynchronizationContextEventually(new OtherThreadSynchronizationContext()),
        ["where"] = query => query.ObserveWhere((_, item) => item.Score > -100),
        ["where of where"] = query => query.ObserveWhere((_, item) => item.Score > -100).ObserveWhere((_, item) => item.Score > -99)
    };

    static readonly Dictionary<string, Action<IObservableDictionaryQuery<string, Item>, string>> lookUps = new()
    {
        ["contains"] = (query, key) => query.ContainsKey(key),
        ["contains pair"] = (query, key) => ((ICollection<KeyValuePair<string, Item>>)query).Contains(new(key, new(1))),
        ["get range"] = (query, key) => query.GetRange([key]),
        ["index"] = (query, key) => _ = query[key],
        ["index as a dictionary"] = (query, key) => _ = ((IDictionary<string, Item>)query)[key],
        ["try get value"] = (query, key) => query.TryGetValue(key, out _),
        ["value for"] = (query, key) => query.ObserveValueFor(key).Dispose(),
        ["value for or default"] = (query, key) => query.ObserveValueForOrDefault(key).Dispose()
    };

    public static IEnumerable<object[]> Views =>
        from view in views.Keys
        from observesElementsDirectly in new[] { false, true }
        select new object[] { view, observesElementsDirectly };

    public static IEnumerable<object[]> LookUps =>
        from dictionary in dictionaries.Keys
        from lookUp in lookUps.Keys
        select new object[] { dictionary, lookUp };

    static (CollectionObserver Observer, ConcurrentQueue<Exception> Reports) Observer(bool observesElementsDirectly)
    {
        var reports = new ConcurrentQueue<Exception>();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly });
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Enqueue(e.Exception);
            e.Handled = true;
        };
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            reports.Enqueue(e.Exception);
            e.Handled = true;
        };
        return (observer, reports);
    }

    static Source CreateSource(Touchy comparer)
    {
        var source = new Source(comparer);
        source.Add("a", new(1));
        source.Add("b", new(2));
        source.Add("c", new(-3));
        source.Add("d", new(4));
        return source;
    }

    static string Text(object? value) =>
        value switch
        {
            null => "nothing",
            KeyValuePair<string, Item> { Value: null } => "no pair",
            KeyValuePair<string, Item> pair => $"{pair.Key}={pair.Value.Score}",
            Item item => $"item {item.Score}",
            _ => $"{value}"
        };

    /// <summary>
    /// Yields what a view shows, and its fault
    /// </summary>
    static (Exception? Fault, string Shown) Show(IDisposable view)
    {
        if (view is not IEnumerable enumerable)
        {
            var evaluation = (ITuple)view.GetType().GetProperty("Evaluation")!.GetValue(view)!;
            return evaluation[0] is Exception fault ? (fault, fault.GetType().Name) : (null, Text(evaluation[1]));
        }
        return ((Exception?)view.GetType().GetProperty("OperationFault")!.GetValue(view), string.Join(", ", enumerable.Cast<object?>().Select(Text).OrderBy(text => text, StringComparer.Ordinal)));
    }

    static (Exception? Fault, string Shown) ShowAnew(Source source, string view, bool observesElementsDirectly)
    {
        using var query = Observer(observesElementsDirectly).Observer.ObserveReadOnlyDictionary(source);
        using var anew = views[view](query);
        return Show(anew);
    }

    [TestMethod]
    [DynamicData(nameof(Views))]
    public void AnElementsChangeWhichCannotBeFollowedIsShownAsAFaultUntilTheNextChange(string view, bool observesElementsDirectly)
    {
        var faults = 0;
        foreach (var (key, score) in new[] { ("a", -1), ("b", 0), ("b", 9), ("c", 5), ("d", 0), ("a", 5) })
            for (var comparisons = -1; comparisons < 100; ++comparisons)
            {
                var comparer = new Touchy();
                var source = CreateSource(comparer);
                var (observer, reports) = Observer(observesElementsDirectly);
                using var query = observer.ObserveReadOnlyDictionary(source);
                using var observed = views[view](query);
                comparer.IsThrowing = comparisons < 0;
                comparer.UntilItThrowsOnce = comparisons;
                source[key].Score = score;
                comparer.IsThrowing = false;
                comparer.UntilItThrowsOnce = -1;
                var at = $"{key} of {score} after {comparisons} comparisons";
                if (comparer.Thrown == 0 && comparisons >= 0)
                    break;
                var expected = ShowAnew(source, view, observesElementsDirectly);
                var actual = Show(observed);
                if (comparer.Thrown > 0)
                {
                    Assert.IsTrue(reports.Any(report => report is NotSupportedException), at);
                    if (query.OperationFault is not null)
                    {
                        Assert.IsInstanceOfType<NotSupportedException>(query.OperationFault, at);
                        Assert.IsNotNull(actual.Fault, at);
                        ++faults;
                    }
                    else if (actual.Fault is null)
                        Assert.AreEqual(expected.Shown, actual.Shown, at);
                }
                else
                    Assert.AreEqual(expected.Shown, actual.Shown, at);
                source.Add("e", new(3));
                Assert.IsNull(query.OperationFault, at);
                expected = ShowAnew(source, view, observesElementsDirectly);
                actual = Show(observed);
                Assert.AreEqual(expected.Shown, actual.Shown, at);
                Assert.AreEqual(expected.Fault is null, actual.Fault is null, at);
                source["b"].Score = 7;
                source["e"].Score = -7;
                Assert.AreEqual(ShowAnew(source, view, observesElementsDirectly).Shown, Show(observed).Shown, at);
            }
        Assert.IsTrue(faults > 0);
    }

    [TestMethod]
    [DynamicData(nameof(Views))]
    public void AViewWhichCannotBeMadeLeavesTheQueryAndItsOtherViewsWithoutAFault(string view, bool observesElementsDirectly)
    {
        var refusals = 0;
        for (var comparisons = 0; comparisons < 200; ++comparisons)
        {
            var comparer = new Touchy();
            var source = CreateSource(comparer);
            var (observer, reports) = Observer(observesElementsDirectly);
            using var query = observer.ObserveReadOnlyDictionary(source);
            using var other = query.ObserveToCollection((key, item) => key + item.Score);
            comparer.UntilItThrowsOnce = comparisons;
            try
            {
                views[view](query).Dispose();
            }
            catch (NotSupportedException)
            {
                ++refusals;
            }
            comparer.UntilItThrowsOnce = -1;
            if (comparer.Thrown == 0)
                break;
            Assert.IsNull(query.OperationFault, $"{comparisons}");
            Assert.IsNull(other.OperationFault, $"{comparisons}");
            Assert.AreEqual("a1, b2, c-3, d4", Show(other).Shown);
        }
        Assert.IsTrue(refusals > 0);
    }

    [TestMethod]
    [DataRow("synchronization context")]
    [DataRow("synchronization context of where")]
    [DataRow("value for of a synchronization context")]
    public void ADictionarysChangeWhichCannotBeFollowedOnTheThreadOfAContextEndsAndLeavesTheViewRightOrFaulted(string view)
    {
        var isThrown = true;
        for (var comparisons = 0; isThrown; ++comparisons)
        {
            var comparer = new Touchy();
            var source = CreateSource(comparer);
            var (observer, _) = Observer(false);
            var query = observer.ObserveReadOnlyDictionary(source);
            var where = query.ObserveWhere((_, item) => item.Score > -100);
            var context = (view is "synchronization context" ? query : where).ObserveUsingSynchronizationContext(new OtherThreadSynchronizationContext());
            var value = context.ObserveValueForOrDefault("e");
            var changing = new Thread(() =>
            {
                comparer.UntilItThrowsOnce = comparisons;
                source.Add("e", new(3));
                comparer.UntilItThrowsOnce = -1;
            }) { IsBackground = true };
            changing.Start();
            Assert.IsTrue(changing.Join(TimeSpan.FromSeconds(20)), $"the change never ended where the comparer threw after {comparisons} comparisons");
            bool IsRightOrFaulted() =>
                context.OperationFault is not null || Show(context).Shown == "a=1, b=2, c=-3, d=4, e=3" && (value.Evaluation.Fault is not null || value.Evaluation.Result?.Score == 3);
            Assert.IsTrue(SpinWait.SpinUntil(IsRightOrFaulted, TimeSpan.FromSeconds(5)), $"{comparisons}");
            isThrown = comparer.Thrown > 0;
            source.Add("f", new(4));
            Assert.IsNull(query.OperationFault, $"{comparisons}");
            Assert.IsNull(context.OperationFault, $"{comparisons}");
            Assert.AreEqual("a=1, b=2, c=-3, d=4, e=3, f=4", Show(context).Shown, $"{comparisons}");
            Assert.AreEqual(3, value.Evaluation.Result?.Score, $"{comparisons}");
            value.Dispose();
            context.Dispose();
            where.Dispose();
            query.Dispose();
        }
    }

    /// <summary>
    /// A context which does everything on one thread of its own, one after another, as the sender waits
    /// </summary>
    sealed class OneThreadSynchronizationContext :
        SynchronizationContext,
        IDisposable
    {
        public OneThreadSynchronizationContext()
        {
            var thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var work in works.GetConsumingEnumerable())
                    work();
            }) { IsBackground = true };
            thread.Start();
        }

        readonly BlockingCollection<Action> works = [];

        public ManualResetEventSlim IsSent { get; } = new();

        public void Dispose() =>
            works.CompleteAdding();

        public override void Post(SendOrPostCallback d, object? state) =>
            works.Add(() => d(state));

        public override void Send(SendOrPostCallback d, object? state)
        {
            var done = new TaskCompletionSource<object?>();
            works.Add(() =>
            {
                try
                {
                    d(state);
                    done.SetResult(null);
                }
                catch (Exception ex)
                {
                    done.SetException(ex);
                }
            });
            IsSent.Set();
            done.Task.GetAwaiter().GetResult();
        }
    }

    [TestMethod]
    public void AnElementsChangeWhichCannotBeFollowedDoesNotWaitForAChangeWhichWaitsForItsThread()
    {
        var comparer = new Touchy();
        var source = CreateSource(comparer);
        var changed = source["b"];
        var (observer, _) = Observer(false);
        using var context = new OneThreadSynchronizationContext();
        var query = observer.ObserveReadOnlyDictionary(source);
        var where = query.ObserveWhere((_, item) => item.Score > 0);
        var onContext = query.ObserveUsingSynchronizationContext(context);
        context.IsSent.Reset();
        context.Post(_ =>
        {
            context.IsSent.Wait(TimeSpan.FromSeconds(20));
            comparer.IsThrowing = true;
            changed.Score = -1;
            comparer.IsThrowing = false;
        }, null);
        var adding = new Thread(() => source.Add("e", new(3))) { IsBackground = true };
        adding.Start();
        Assert.IsTrue(adding.Join(TimeSpan.FromSeconds(30)), "each thread waits for the other");
        Assert.IsTrue(SpinWait.SpinUntil(() => query.OperationFault is not null, TimeSpan.FromSeconds(5)));
        Assert.IsNotNull(where.OperationFault);
        source.Add("f", new(4));
        Assert.IsNull(query.OperationFault);
        Assert.AreEqual("a=1, d=4, e=3, f=4", Show(where).Shown);
        onContext.Dispose();
        where.Dispose();
        query.Dispose();
    }

    static bool SetScore(Item item, int score)
    {
        item.Score = score;
        return true;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementsChangeWhichCannotBeFollowedIsShownAsAFaultWhereMakingAnotherViewMadeIt(bool observesElementsDirectly)
    {
        var comparer = new Touchy();
        var source = CreateSource(comparer);
        var changed = source["b"];
        var (observer, reports) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        using var where = query.ObserveWhere((_, item) => item.Score > 0);
        comparer.UntilItThrowsOnce = 0;
        using (query.ObserveAny((_, _) => SetScore(changed, -1)))
        {
            Assert.AreEqual(1, comparer.Thrown);
            Assert.IsNotEmpty(reports);
            Assert.IsInstanceOfType<NotSupportedException>(query.OperationFault);
            Assert.IsNotNull(where.OperationFault);
        }
        source.Add("e", new(3));
        Assert.IsNull(query.OperationFault);
        Assert.AreEqual("a=1, d=4, e=3", Show(where).Shown);
    }

    [TestMethod]
    [DynamicData(nameof(LookUps))]
    public void LookingUpAKeyTheComparerRefusesThrowsAndLeavesTheQueryWithoutAFault(string dictionary, string lookUp)
    {
        var comparer = new Touchy { Refused = "refused" };
        var source = CreateSource(comparer);
        var (observer, reports) = Observer(false);
        using var query = observer.ObserveReadOnlyDictionary(source);
        using var observed = dictionaries[dictionary](query);
        var announced = 0;
        ((INotifyDictionaryChanged<string, Item>)query).DictionaryChanged += (_, e) => announced += e.Action is NotifyDictionaryChangedAction.Reset ? 100 : 1;
        Assert.ThrowsExactly<NotSupportedException>(() => lookUps[lookUp](observed, "refused"));
        Assert.IsNull(query.OperationFault);
        Assert.IsNull(observed.OperationFault);
        var isLookedUp = false;
        ((INotifyDictionaryChanged<string, Item>)observed).DictionaryChanged += (_, _) =>
        {
            isLookedUp = true;
            Assert.ThrowsExactly<NotSupportedException>(() => lookUps[lookUp](observed, "refused"));
        };
        source.Add("e", new(3));
        Assert.IsTrue(isLookedUp);
        Assert.AreEqual(1, announced);
        Assert.IsNull(query.OperationFault);
        Assert.IsNull(observed.OperationFault);
        Assert.AreEqual("a=1, b=2, c=-3, d=4, e=3", Show(observed).Shown);
        Assert.IsEmpty(reports);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APredicateWhichLooksUpAKeyTheComparerRefusesFaultsItsOwnQueryAlone(bool observesElementsDirectly)
    {
        var source = CreateSource(new() { Refused = "refused" });
        var (observer, _) = Observer(observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary(source);
        using var where = query.ObserveWhere((key, item) => query.ContainsKey(item.Score > 4 ? "refused" : key));
        Assert.IsNull(where.OperationFault);
        source["a"].Score = 5;
        Assert.IsNotNull(where.OperationFault);
        Assert.IsNull(query.OperationFault);
        source["a"].Score = 1;
        Assert.IsNull(where.OperationFault);
        Assert.AreEqual("a=1, b=2, c=-3, d=4", Show(where).Shown);
    }

    /// <summary>
    /// Yields what is shown without which of the pairs whose keys clash it is, since that depends on the order in which they came to
    /// </summary>
    static string WithoutWhichClashes(string shown, string view) =>
        view == "select of keys which clash" ? string.Join(", ", shown.Split(", ").Where(part => part.StartsWith('['))) : shown;

    [TestMethod]
    [DynamicData(nameof(Views))]
    public void AtRestAViewIsRightOrShowsTheFaultWhereTwoThreadsChangeElementsAndTheDictionary(string view, bool observesElementsDirectly)
    {
        var faults = 0;
        for (var seed = 0; seed < 30; ++seed)
        {
            var comparer = new Touchy();
            var source = CreateSource(comparer);
            var (observer, _) = Observer(observesElementsDirectly);
            using var query = observer.ObserveReadOnlyDictionary(source);
            using var observed = views[view](query);
            var items = source.Values.ToList();
            using var start = new Barrier(2);
            using var isDictionaryAtRest = new ManualResetEventSlim();
            var elements = new Thread(() =>
            {
                var random = new Random(seed);
                start.SignalAndWait();
                for (var step = 0; step < 80; ++step)
                {
                    if (step == 40)
                    {
                        isDictionaryAtRest.Wait(TimeSpan.FromMinutes(1));
                        comparer.UntilItThrowsOnce = -1;
                    }
                    if (random.Next(6) == 0)
                        comparer.UntilItThrowsOnce = random.Next(12);
                    items[random.Next(items.Count)].Score = random.Next(-4, 12);
                }
                if (seed != 0)
                    return;
                comparer.UntilItThrowsOnce = -1;
                items[1].Score = -4;
                comparer.IsThrowing = true;
                items[1].Score = 20;
                comparer.IsThrowing = false;
            });
            elements.Start();
            start.SignalAndWait();
            for (var step = 0; step < 10; ++step)
            {
                source.Add($"e{step}", new(step - 5));
                if (step % 3 == 2)
                    source.Remove($"e{step - 1}");
            }
            isDictionaryAtRest.Set();
            Assert.IsTrue(elements.Join(TimeSpan.FromMinutes(1)));
            comparer.UntilItThrowsOnce = -1;
            string ShownAnew() =>
                WithoutWhichClashes(ShowAnew(source, view, observesElementsDirectly).Shown, view);
            SpinWait.SpinUntil(() => query.OperationFault is not null || ShownAnew() == WithoutWhichClashes(Show(observed).Shown, view), TimeSpan.FromSeconds(5));
            var actual = Show(observed);
            if (query.OperationFault is not null)
            {
                Assert.IsNotNull(actual.Fault, $"{seed}");
                ++faults;
            }
            else
                Assert.AreEqual(WithoutWhichClashes(ShowAnew(source, view, observesElementsDirectly).Shown, view), WithoutWhichClashes(actual.Shown, view), $"{seed}");
            source.Add("f", new(3));
            Assert.IsNull(query.OperationFault, $"{seed}");
            Assert.AreEqual(WithoutWhichClashes(ShowAnew(source, view, observesElementsDirectly).Shown, view), WithoutWhichClashes(Show(observed).Shown, view), $"{seed}");
        }
        Assert.IsTrue(faults > 0);
    }
}