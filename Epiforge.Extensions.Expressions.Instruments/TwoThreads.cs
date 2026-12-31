namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// One thread changes a list while others keep copies of queries over it, which either side disposes of: each copy ends as the list does, none ever shows what was disposed of, nobody else goes deaf, nothing made is forgotten, and the queries which lambdas make are never let go of on another thread than the list's
/// </summary>
static class TwoThreads
{
    internal static int Run(int rounds)
    {
        var looks = 0L;
        var behind = 0L;
        for (var round = 0; round < rounds; ++round)
            try
            {
                Play(new(round), ref looks, ref behind);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"round {round} failed: {ex.GetBaseException()}");
                return 1;
            }
        Console.WriteLine($"held: {rounds} rounds, {looks:N0} looks at copies, of which {behind:N0} while the list was changing");
        return 0;
    }

    static void Play(Random random, ref long looks, ref long behind)
    {
        var observer = new CollectionObserver();
        var faults = new ConcurrentQueue<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            faults.Enqueue(e.Exception);
            e.Handled = true;
        };
        var runners = new ObservableRangeCollection<Runner>(Enumerable.Range(0, 20).Select(i => new Runner($"{i}", random.Next(100))));
        foreach (var runner in runners)
            runner.Splits.Add(random.Next(9));
        var all = observer.ObserveReadOnlyList(runners);
        var ranks = all.ObserveSelect(runner => all.ObserveCount(other => other.Minutes > runner.Minutes).Evaluation.Result);
        var bibs = new List<Bib>();
        var made = observer.ObserveReadOnlyList(runners).ObserveOrderBy(runner => runner.Minutes).ObserveSelect(runner => new Bib(runner.Minutes, bibs));
        var sum = random.Next(2) == 0 ? made.ObserveSum(bib => bib.Value) : null;
        using var context = new Pump();
        var gate = new object();
        var splits = all.ObserveSelect(runner => observer.ObserveReadOnlyList(runner.Splits).ObserveUsingSynchronizationContextEventually(context)).ObserveUsingSynchronizationContextEventually(context).ObserveSelectMany(copy => copy);
        var onContext = made.ObserveUsingSynchronizationContextEventually(context);
        var guarded = made.ObserveUsingSynchronizationCallbackEventually(gate, static (_, gate, access, _) =>
        {
            lock (gate)
                access();
        });
        var isChanging = true;
        var (seen, late) = (0L, 0L);
        void Look(IObservableCollectionQuery<Bib> copy)
        {
            Assert.IsFalse(copy.Any(bib => bib.IsDisposed), "a copy shows what was disposed of");
            Interlocked.Increment(ref seen);
            if (Volatile.Read(ref isChanging))
                Interlocked.Increment(ref late);
        }
        var fast = onContext.ObserveWhere(bib => bib.Value < 50);
        var count = onContext.ObserveCount();
        var further = onContext.ObserveUsingSynchronizationCallbackEventually(gate, static (_, gate, access, _) =>
        {
            lock (gate)
                access();
        });
        var there = made.ObserveCount();
        sum ??= made.ObserveSum(bib => bib.Value);
        onContext.CollectionChanged += (_, _) => Look(onContext);
        guarded.CollectionChanged += (_, _) => Look(guarded);
        further.CollectionChanged += (_, _) => Look(further);
        for (var i = 0; i < 300; ++i)
        {
            if (random.Next(4) == 0)
            {
                var copy = made.ObserveUsingSynchronizationContextEventually(context);
                copy.CollectionChanged += (_, _) => Look(copy);
                runners.Add(new($"b{i}", random.Next(100)));
                if (random.Next(2) == 0)
                    context.Post(static copy => ((IDisposable)copy!).Dispose(), copy);
                else
                {
                    Thread.SpinWait(random.Next(3000));
                    copy.Dispose();
                }
            }
            if (random.Next(3) == 0 && runners.Count > 0)
                runners[random.Next(runners.Count)].Splits.Insert(0, random.Next(9));
            switch (random.Next(5))
            {
                case 0:
                    runners.Insert(random.Next(runners.Count + 1), new($"n{i}", random.Next(100)));
                    break;
                case 1 when runners.Count > 0:
                    runners.RemoveAt(random.Next(runners.Count));
                    break;
                case 2:
                    runners.Reset(Enumerable.Range(0, random.Next(30)).Select(j => new Runner($"r{i} {j}", random.Next(100))).ToList());
                    break;
                default:
                    if (runners.Count > 0)
                        runners[random.Next(runners.Count)].Minutes = random.Next(100);
                    break;
            }
        }
        Volatile.Write(ref isChanging, false);
        var expected = runners.Select(runner => runner.Minutes).OrderBy(minutes => minutes).ToList();
        context.Finish(() =>
        {
            CollectionAssert.AreEqual(expected, onContext.Select(bib => bib.Value).ToList());
            CollectionAssert.AreEqual(expected.Where(minutes => minutes < 50).ToList(), fast.Select(bib => bib.Value).ToList());
            Assert.AreEqual(expected.Count, count.Evaluation.Result);
            Assert.IsNull(splits.OperationFault);
            CollectionAssert.AreEqual(runners.SelectMany(runner => runner.Splits).ToList(), splits.ToList());
        });
        Assert.IsTrue(SpinWait.SpinUntil(() =>
        {
            lock (gate)
                return expected.SequenceEqual(guarded.Select(bib => bib.Value));
        }, TimeSpan.FromSeconds(30)), "the guarded copy never caught up");
        Assert.IsTrue(SpinWait.SpinUntil(() =>
        {
            lock (gate)
                return expected.SequenceEqual(further.Select(bib => bib.Value));
        }, TimeSpan.FromSeconds(30)), "the copy of a copy never caught up");
        Assert.AreEqual((expected.Count, expected.Sum()), (there.Evaluation.Result, sum.Evaluation.Result), "a query beside the copies went deaf");
        CollectionAssert.AreEqual(runners.Select(runner => runners.Count(other => other.Minutes > runner.Minutes)).ToList(), ranks.ToList());
        Assert.IsTrue(SpinWait.SpinUntil(() => bibs.Count(bib => !bib.IsDisposed) == expected.Count, TimeSpan.FromSeconds(30)), "something made was never disposed of");
        foreach (var held in new IDisposable[] { fast, count, further, onContext, guarded, sum, made })
            held.Dispose();
        runners.Add(new("last", 1));
        Assert.AreEqual(runners.Count, there.Evaluation.Result, "a query was let go of though somebody holds it");
        if (!faults.IsEmpty)
            throw faults.First();
        looks += seen;
        behind += late;
    }

    /// <summary>
    /// Something a lambda made, and says so
    /// </summary>
    sealed class Bib :
        IDisposable
    {
        internal Bib(int value, List<Bib> all)
        {
            Value = value;
            all.Add(this);
        }

        volatile bool isDisposed;

        internal bool IsDisposed =>
            isDisposed;

        internal int Value { get; }

        public void Dispose() =>
            isDisposed = true;
    }

    /// <summary>
    /// A synchronization context with a thread of its own
    /// </summary>
    sealed class Pump :
        SynchronizationContext,
        IDisposable
    {
        internal Pump()
        {
            thread = new(() =>
            {
                foreach (var one in posted.GetConsumingEnumerable())
                    one();
            }) { IsBackground = true };
            thread.Start();
        }

        readonly BlockingCollection<Action> posted = [];
        readonly Thread thread;

        public void Dispose() =>
            posted.CompleteAdding();

        /// <summary>
        /// Runs something once all posted before it has run, and throws what it throws
        /// </summary>
        internal void Finish(Action last)
        {
            var end = new TaskCompletionSource();
            posted.Add(() =>
            {
                try
                {
                    last();
                    end.SetResult();
                }
                catch (Exception ex)
                {
                    end.SetException(ex);
                }
            });
            if (!end.Task.Wait(TimeSpan.FromSeconds(30)))
                throw new TimeoutException("the context never got to it");
        }

        public override void Post(SendOrPostCallback d, object? state) =>
            posted.Add(() => d(state));
    }
}
