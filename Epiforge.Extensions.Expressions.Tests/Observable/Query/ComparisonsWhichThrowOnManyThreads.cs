namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Hashing and ordering which throw while one thread changes a source, another changes its elements and a third builds and reads queries leave a distinct query and a maximum holding every element they do not fault once all is quiet
/// </summary>
[TestClass]
public class ComparisonsWhichThrowOnManyThreads
{
    sealed class Trouble
    {
        public volatile bool Stirs;

        public void Meet()
        {
            if (Stirs && Random.Shared.Next(12) == 0)
                throw new InvalidOperationException("a comparison threw");
        }
    }

    sealed class Key(Trouble trouble, int number) :
        IComparable
    {
        public int Number { get; } = number;

        public int CompareTo(object? obj)
        {
            trouble.Meet();
            return Number.CompareTo(((Key)obj!).Number);
        }

        public override bool Equals(object? obj) =>
            obj is Key other && other.Number == Number;

        public override int GetHashCode()
        {
            trouble.Meet();
            return Number;
        }
    }

    sealed class Holder(Key key) :
        INotifyPropertyChanged
    {
        Key key = key;

        public Key Key
        {
            get => Volatile.Read(ref key);
            set
            {
                Volatile.Write(ref key, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static IReadOnlyList<Key> Faulted(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => [.. aggregate.InnerExceptions.SelectMany(Faulted)],
            _ => [((EvaluationFaultException)fault).Element is Holder holder ? holder.Key : (Key)((EvaluationFaultException)fault).Element!]
        };

    [TestMethod]
    [DataRow(false, true, false)]
    [DataRow(true, true, false)]
    [DataRow(false, false, true)]
    [DataRow(true, false, true)]
    public void QueriesHoldEveryElementTheyDoNotFaultOnceAllIsQuiet(bool observesElementsDirectly, bool throws, bool resets)
    {
        for (var seed = 0; seed < 20; ++seed)
        {
            var trouble = new Trouble();
            var random = new Random(seed);
            var unexpected = new ConcurrentQueue<string>();
            var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
            observer.UnhandledException += (_, e) =>
            {
                if (e.Kind != ObserverFaultKind.ConsumerComparison)
                    unexpected.Enqueue($"{e.Kind}: {e.Exception}");
                e.Handled = true;
            };
            Holder Make(Random random) =>
                new(new(trouble, random.Next(10)));
            var steady = Enumerable.Range(0, 6).Select(_ => Make(random)).ToArray();
            var source = new ObservableRangeCollection<Holder>(steady);
            using var sourceQuery = observer.ObserveReadOnlyList(source);
            using var keys = sourceQuery.ObserveSelect(holder => holder.Key);
            using var distinct = keys.ObserveDistinct();
            using var max = keys.ObserveMax();
            trouble.Stirs = throws;
            void Stir(int salt, Action<Random> act)
            {
                var own = new Random(seed * 31 + salt);
                try
                {
                    for (var step = 0; step < 300; ++step)
                        act(own);
                }
                catch (Exception ex)
                {
                    unexpected.Enqueue($"thrown out of a change or a build: {ex}");
                }
            }
            Thread[] threads =
            [
                new(() => Stir(1, own =>
                {
                    if (resets && own.Next(4) == 0)
                        source.Reset([.. source]);
                    else if (source.Count > 6 && own.Next(2) == 0)
                        source.RemoveAt(6 + own.Next(source.Count - 6));
                    else
                        source.Insert(own.Next(3) == 0 ? 6 : source.Count, Make(own));
                })),
                new(() => Stir(2, own => steady[own.Next(steady.Length)].Key = new(trouble, own.Next(10)))),
                new(() => Stir(3, own =>
                {
                    if (own.Next(4) == 0)
                    {
                        using var built = keys.ObserveMin();
                        _ = built.Evaluation;
                    }
                    foreach (var _ in distinct)
                        ;
                    _ = max.Evaluation;
                }))
            ];
            foreach (var thread in threads)
            {
                thread.IsBackground = true;
                thread.Start();
            }
            foreach (var thread in threads)
                Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(2)), $"seed {seed}: the threads did not end");
            trouble.Stirs = false;
            Assert.AreEqual(0, unexpected.Count, $"seed {seed}: {string.Join("; ", unexpected)}");
            var numbers = source.Select(holder => holder.Key.Number).ToList();
            Assert.AreEqual(string.Join(",", numbers), string.Join(",", keys.Select(key => key.Number)), $"seed {seed}: the projection does not hold what its source does");
            foreach (var faulted in Faulted(distinct.OperationFault))
                Assert.IsTrue(numbers.Remove(faulted.Number), $"seed {seed}: the distinct query faults an element its source does not hold");
            Assert.AreEqual(string.Join(",", numbers.Distinct().OrderBy(number => number)), string.Join(",", distinct.Select(key => key.Number).OrderBy(number => number)), $"seed {seed}");
            if (max.Evaluation.Fault is { } fault)
                Assert.IsTrue(Faulted(fault).All(faulted => source.Any(holder => holder.Key.Number == faulted.Number)), $"seed {seed}: the maximum faults an element its source does not hold");
            else
                Assert.AreEqual(source.Max(holder => holder.Key.Number), max.Evaluation.Result.Number, $"seed {seed}");
        }
    }
}