namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Covers queries kept on a context which has no thread of its own and waits for its turn whenever something is sent to it, even by what it is running already, as a serial dispatch queue's does: whatever a query does there must never send to the context again, since that would wait for itself
/// </summary>
/// <remarks>
/// Each row does what it does on a thread of its own and is failed where that has not finished within a bound, leaving the thread behind, since what waits for itself never finishes
/// </remarks>
[TestClass]
public class ContextsWhichWaitForThemselves
{
    /// <summary>
    /// A context over a serial queue, which runs one thing at a time, each with a context of its own current where the thread it runs on had none, either on the queue's thread or, once the queue is free, on the thread which sent it
    /// </summary>
    sealed class SerialQueueContext :
        SynchronizationContext,
        IDisposable
    {
        sealed class SerialQueue
        {
            internal readonly BlockingCollection<Action> Asked = [];
            internal readonly SemaphoreSlim Free = new(1);
            internal int Sent;
        }

        SerialQueueContext(SerialQueue queue, bool runsOnTheSender)
        {
            this.queue = queue;
            this.runsOnTheSender = runsOnTheSender;
        }

        internal SerialQueueContext(bool runsOnTheSender) :
            this(new SerialQueue(), runsOnTheSender) =>
            new Thread(() =>
            {
                foreach (var asked in queue.Asked.GetConsumingEnumerable())
                    asked();
            })
            { IsBackground = true }.Start();

        readonly SerialQueue queue;
        readonly bool runsOnTheSender;

        internal int Sent =>
            Volatile.Read(ref queue.Sent);

        public void Dispose() =>
            queue.Asked.CompleteAdding();

        public override void Post(SendOrPostCallback d, object? state) =>
            queue.Asked.Add(() => Run(d, state));

        void Run(SendOrPostCallback d, object? state)
        {
            queue.Free.Wait();
            var isAlone = Current is null;
            if (isAlone)
                SetSynchronizationContext(new SerialQueueContext(queue, runsOnTheSender));
            try
            {
                d(state);
            }
            finally
            {
                if (isAlone)
                    SetSynchronizationContext(null);
                queue.Free.Release();
            }
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref queue.Sent);
            if (runsOnTheSender)
            {
                Run(d, state);
                return;
            }
            ExceptionDispatchInfo? thrown = null;
            using var done = new ManualResetEventSlim();
            queue.Asked.Add(() =>
            {
                try
                {
                    Run(d, state);
                }
                catch (Exception ex)
                {
                    thrown = ExceptionDispatchInfo.Capture(ex);
                }
                done.Set();
            });
            done.Wait();
            thrown?.Throw();
        }
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(5);

    static readonly string[] collectionMembers = ["Count", "indexer", "enumeration", "Contains", "IndexOf", "CopyTo", "GetRange"];

    static readonly string[] dictionaryMembers = ["Count", "indexer", "enumeration", "Contains", "ContainsKey", "CopyTo", "GetRange", "Keys", "Values", "TryGetValue"];

    static readonly string[] collectionKinds = ["collection", "collection eventually", "grouping", "slice of a collection", "concatenation of collections"];

    static readonly string[] dictionaryKinds = ["dictionary", "dictionary eventually"];

    public static IEnumerable<object[]> Reads =>
        from runsOnTheSender in new[] { false, true }
        from read in collectionKinds.SelectMany(kind => collectionMembers.Select(member => (kind, member))).Concat(dictionaryKinds.SelectMany(kind => dictionaryMembers.Select(member => (kind, member))))
        select new object[] { read.kind, read.member, runsOnTheSender };

    static void AssertFinishes(Action act)
    {
        ExceptionDispatchInfo? thrown = null;
        var acting = new Thread(() =>
        {
            try
            {
                act();
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
            }
        })
        { IsBackground = true };
        acting.Start();
        Assert.IsTrue(acting.Join(patience), "what was done never finished, the context waiting for itself");
        thrown?.Throw();
    }

    /// <summary>
    /// Lists what a query holds by enumerating it, which reads nothing else of it
    /// </summary>
    static string Listed(IEnumerable<int> elements)
    {
        var listed = new List<int>();
        foreach (var element in elements)
            listed.Add(element);
        return string.Join(",", listed);
    }

    static IObservableCollectionQuery<int> Show(IObservableCollectionQuery<int> query, SynchronizationContext context, bool isEventual) =>
        isEventual ? query.ObserveUsingSynchronizationContextEventually(context) : query.ObserveUsingSynchronizationContext(context);

    static IObservableDictionaryQuery<int, int> Show(IObservableDictionaryQuery<int, int> query, SynchronizationContext context, bool isEventual) =>
        isEventual ? query.ObserveUsingSynchronizationContextEventually(context) : query.ObserveUsingSynchronizationContext(context);

    /// <summary>
    /// Yields a reader of one member of a query of the kind specified holding two, four and six, or one through three and their doubles
    /// </summary>
    static Func<string> Reader(CollectionObserver observer, SynchronizationContext context, string kind, string member)
    {
        if (kind.StartsWith("dictionary", StringComparison.Ordinal))
        {
            var dictionary = Show(observer.ObserveReadOnlyDictionary(new ObservableDictionary<int, int>(new Dictionary<int, int> { [1] = 2, [2] = 4, [3] = 6 })), context, kind.EndsWith("eventually", StringComparison.Ordinal));
            return member switch
            {
                "Count" => () => $"{dictionary.Count}",
                "indexer" => () => $"{dictionary[2]}",
                "enumeration" => () => string.Join(",", dictionary.Select(pair => pair.Value)),
                "Contains" => () => $"{dictionary.Contains(new KeyValuePair<int, int>(2, 4))}",
                "ContainsKey" => () => $"{dictionary.ContainsKey(2)}",
                "CopyTo" => () =>
                {
                    var pairs = new KeyValuePair<int, int>[3];
                    ((ICollection<KeyValuePair<int, int>>)dictionary).CopyTo(pairs, 0);
                    return string.Join(",", pairs.Select(pair => pair.Value));
                },
                "GetRange" => () => string.Join(",", dictionary.GetRange([1, 2]).Select(pair => pair.Value)),
                "Keys" => () => string.Join(",", ((IReadOnlyDictionary<int, int>)dictionary).Keys),
                "Values" => () => string.Join(",", ((IReadOnlyDictionary<int, int>)dictionary).Values),
                "TryGetValue" => () => $"{((IReadOnlyDictionary<int, int>)dictionary).TryGetValue(3, out var value)} {value}",
                _ => throw new ArgumentOutOfRangeException(nameof(member))
            };
        }
        var source = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([2, 4, 6]));
        var collection = kind switch
        {
            "collection" => Show(source, context, false),
            "collection eventually" => Show(source, context, true),
            "grouping" => Show(source.ObserveGroupBy(element => element % 2)[0], context, false),
            "slice of a collection" => Show(source, context, false).ObserveSlice(0..3),
            "concatenation of collections" => Show(source.ObserveWhere(element => element < 6), context, false).ObserveConcat(Show(source.ObserveWhere(element => element == 6), context, true)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        return member switch
        {
            "Count" => () => $"{collection.Count}",
            "indexer" => () => $"{collection[1]}",
            "enumeration" => () => Listed(collection),
            "Contains" => () => $"{collection.Contains(4)}",
            "IndexOf" => () => $"{collection.IndexOf(6)}",
            "CopyTo" => () =>
            {
                var elements = new int[3];
                collection.CopyTo(elements, 0);
                return string.Join(",", elements);
            },
            "GetRange" => () => string.Join(",", collection.GetRange(1, 2)),
            _ => throw new ArgumentOutOfRangeException(nameof(member))
        };
    }

    static string Expected(string kind, string member) =>
        member switch
        {
            "Count" => "3",
            "indexer" => "4",
            "enumeration" or "CopyTo" or "Values" => "2,4,6",
            "Contains" or "ContainsKey" => "True",
            "IndexOf" => "2",
            "GetRange" => kind.StartsWith("dictionary", StringComparison.Ordinal) ? "2,4" : "4,6",
            "Keys" => "1,2,3",
            "TryGetValue" => "True 6",
            _ => throw new ArgumentOutOfRangeException(nameof(member))
        };

    [TestMethod]
    [DynamicData(nameof(Reads))]
    public void AQueryIsReadFromAnotherThread(string kind, string member, bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            Assert.AreEqual(Expected(kind, member), Reader(CollectionObserverHelpers.Create(), context, kind, member)());
        });

    [TestMethod]
    [DynamicData(nameof(Reads))]
    public void AQueryIsReadByAHandlerOfAnotherOnItsContext(string kind, string member, bool runsOnTheSender) =>
        AssertReadByAHandler(kind, member, runsOnTheSender, false);

    [TestMethod]
    [DataRow("collection", "Count", false)]
    [DataRow("collection", "Count", true)]
    [DataRow("dictionary eventually", "indexer", false)]
    [DataRow("dictionary eventually", "indexer", true)]
    public void AQueryIsReadByAHandlerOfOneDeliveredEventuallyOnItsContext(string kind, string member, bool runsOnTheSender) =>
        AssertReadByAHandler(kind, member, runsOnTheSender, true);

    static void AssertReadByAHandler(string kind, string member, bool runsOnTheSender, bool isEventual) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            var observer = CollectionObserverHelpers.Create();
            var read = Reader(observer, context, kind, member);
            var changing = new ObservableRangeCollection<int>([1]);
            using var root = observer.ObserveReadOnlyList(changing);
            using var changed = Show(root, context, isEventual);
            string? found = null;
            using var handled = new ManualResetEventSlim();
            changed.CollectionChanged += (_, _) =>
            {
                try
                {
                    found = read();
                }
                finally
                {
                    handled.Set();
                }
            };
            changing.Add(2);
            handled.Wait();
            Assert.AreEqual(Expected(kind, member), found);
        });

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, false, true)]
    [DataRow(true, false, false)]
    [DataRow(true, false, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void ACollectionOnAContextIsKeptOnItAgain(bool isInnerEventual, bool isOuterEventual, bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            var source = new ObservableRangeCollection<int>([1, 2, 0]);
            using var root = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
            using var divided = root.ObserveSelect(element => 10 / (element - 5));
            using var inner = Show(divided, context, isInnerEventual);
            using var outer = Show(inner, context, isOuterEventual);
            source.Add(6);
            while (Listed(outer) != "-2,-3,-2,10")
                Thread.Sleep(1);
            source.Add(5);
            while (outer.OperationFault is null)
                Thread.Sleep(1);
        });

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, false, true)]
    [DataRow(true, false, false)]
    [DataRow(true, false, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void ADictionaryOnAContextIsKeptOnItAgain(bool isInnerEventual, bool isOuterEventual, bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            var source = new ObservableRangeCollection<int>([1, 2, 3]);
            using var root = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
            using var dictionary = root.ObserveToDictionary(element => element, element => 10 / (element - 5));
            using var inner = Show(dictionary, context, isInnerEventual);
            using var outer = Show(inner, context, isOuterEventual);
            source.Add(6);
            while (!outer.ContainsKey(6))
                Thread.Sleep(1);
            Assert.AreEqual(10, outer[6]);
            source.Add(5);
            while (outer.OperationFault is null)
                Thread.Sleep(1);
        });

    /// <summary>
    /// What a handler changes reaches what is kept on its context once the announcement it handles is over, as it does on any context
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AHandlerOnAContextChangesWhatIsKeptOnIt(bool isEventual, bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            var observer = CollectionObserverHelpers.Create();
            var source = new ObservableRangeCollection<int>([1]);
            var other = new ObservableRangeCollection<int>([1]);
            var otherPairs = new ObservableDictionary<int, int>(new Dictionary<int, int> { [1] = 1 });
            using var root = observer.ObserveReadOnlyList(source);
            using var query = Show(root, context, isEventual);
            using var otherRoot = observer.ObserveReadOnlyList(other);
            using var otherQuery = Show(otherRoot, context, false);
            using var otherPairsRoot = observer.ObserveReadOnlyDictionary(otherPairs);
            using var otherPairsQuery = Show(otherPairsRoot, context, false);
            query.CollectionChanged += (_, _) =>
            {
                other.Add(2);
                otherPairs.Add(2, 2);
            };
            source.Add(2);
            while (Listed(otherQuery) != "1,2" || !otherPairsQuery.ContainsKey(2))
                Thread.Sleep(1);
        });

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AHandlerOnAContextBuildsOverAndLetsGoOfWhatIsKeptOnIt(bool isEventual, bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            var observer = CollectionObserverHelpers.Create();
            var source = new ObservableRangeCollection<int>([1]);
            using var root = observer.ObserveReadOnlyList(source);
            using var query = Show(root, context, isEventual);
            using var otherRoot = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([2, 4]));
            using var other = Show(otherRoot, context, false);
            var found = "";
            using var handled = new ManualResetEventSlim();
            query.CollectionChanged += (_, _) =>
            {
                using (var sum = other.ObserveSum())
                using (var doubled = other.ObserveSelect(element => element * 2))
                using (var again = Show(doubled, context, false))
                    found = $"{sum.Evaluation.Result} {Listed(again)}";
                handled.Set();
            };
            source.Add(2);
            handled.Wait();
            Assert.AreEqual("6 4,8", found);
        });

    /// <summary>
    /// What a thread outside the context sends is sent once, and what a thread which has left the context sends is sent again
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EachReadFromOutsideAContextIsSentToItOnce(bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            using var root = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<int>([1, 2, 3]));
            using var query = Show(root, context, false);
            var before = context.Sent;
            for (var i = 0; i < 3; ++i)
                Assert.AreEqual(3, query.Count);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => query[3]);
            Assert.AreEqual(1, query[0]);
            Assert.AreEqual(5, context.Sent - before);
        });

    static (ObservableRangeCollection<int> Source, IObservableCollectionQuery<int> Query) Made(CollectionObserver observer, SynchronizationContext context, bool isEventual = false)
    {
        var source = new ObservableRangeCollection<int>([1, 2, 3]);
        return (source, Show(observer.ObserveReadOnlyList(source), context, isEventual));
    }

    /// <summary>
    /// A read of what is on a second context, made within the work of a first, ends only its own work, so that a read of what is on the first is still done in place
    /// </summary>
    [TestMethod]
    public void AHandlerReadsWhatIsOnAnotherContextAndThenWhatIsOnItsOwn() =>
        AssertFinishes(() =>
        {
            using var first = new SerialQueueContext(true);
            using var second = new SerialQueueContext(true);
            var observer = CollectionObserverHelpers.Create();
            var (source, query) = Made(observer, first);
            var (_, onItsOwn) = Made(observer, first);
            var (_, onAnother) = Made(observer, second);
            var found = "";
            query.CollectionChanged += (_, _) => found = $"{onAnother[0]} {onItsOwn[1]}";
            source.Add(4);
            Assert.AreEqual("1 2", found);
        });

    /// <summary>
    /// Work on a second context, done by a thread within the work of a first, is within both
    /// </summary>
    [TestMethod]
    public void AHandlerOnAContextReachedFromAnotherReadsWhatIsOnTheFirst() =>
        AssertFinishes(() =>
        {
            using var first = new SerialQueueContext(true);
            using var second = new SerialQueueContext(true);
            var observer = CollectionObserverHelpers.Create();
            var (source, query) = Made(observer, first, true);
            var (_, onTheFirst) = Made(observer, first);
            var (middle, onTheSecond) = Made(observer, second);
            var found = 0;
            using var handled = new ManualResetEventSlim();
            onTheSecond.CollectionChanged += (_, _) =>
            {
                found = onTheFirst[1];
                handled.Set();
            };
            query.CollectionChanged += (_, _) => middle.Add(4);
            source.Add(4);
            handled.Wait();
            Assert.AreEqual(2, found);
        });

    /// <summary>
    /// Being within the work of one context is being within that of no other
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHandlersReadOfWhatIsOnAnotherContextIsSentToIt(bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var first = new SerialQueueContext(runsOnTheSender);
            using var second = new SerialQueueContext(runsOnTheSender);
            var observer = CollectionObserverHelpers.Create();
            var (source, query) = Made(observer, first);
            var (_, onAnother) = Made(observer, second);
            var sent = 0;
            query.CollectionChanged += (_, _) =>
            {
                var before = second.Sent;
                _ = onAnother[0];
                sent = second.Sent - before;
            };
            source.Add(4);
            Assert.AreEqual(1, sent);
        });

    /// <summary>
    /// One thread's being within a context's work is no other thread's
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnotherThreadsReadWaitsUntilAHandlerHasLeftTheContext(bool runsOnTheSender) =>
        AssertFinishes(() =>
        {
            using var context = new SerialQueueContext(runsOnTheSender);
            var observer = CollectionObserverHelpers.Create();
            var (source, query) = Made(observer, context);
            var (_, other) = Made(observer, context);
            using var hasRead = new ManualResetEventSlim();
            var isReadWithin = false;
            query.CollectionChanged += (_, _) =>
            {
                new Thread(() =>
                {
                    _ = other[0];
                    hasRead.Set();
                })
                { IsBackground = true }.Start();
                isReadWithin = hasRead.Wait(TimeSpan.FromMilliseconds(500));
            };
            source.Add(4);
            hasRead.Wait();
            Assert.IsFalse(isReadWithin, "another thread read what is on the context while a handler was on it");
        });

    /// <summary>
    /// A handler on a context leaves its change to a turn whose thread waits for that context, rather than wait for it until the bound, which is made longer here than the row has patience for
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHandlerOnAContextDoesNotWaitForATurnWhoseThreadWaitsForTheContext(bool runsOnTheSender)
    {
        var bound = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.QueryTurnSeams")!.GetField("Bound", BindingFlags.NonPublic | BindingFlags.Static)!;
        var kept = bound.GetValue(null);
        bound.SetValue(null, TimeSpan.FromSeconds(30));
        try
        {
            AssertFinishes(() =>
            {
                using var context = new SerialQueueContext(runsOnTheSender);
                var observer = ElementObservation.Observer(true);
                var people = Enumerable.Range(0, 6).Select(i => new TestPerson(new string('a', i + 1))).ToArray();
                using var shown = observer.ObserveReadOnlyList(new ObservableRangeCollection<TestPerson>(people)).ObserveWhere(person => person.Name!.Length > 2).ObserveUsingSynchronizationContext(context);
                var (source, query) = Made(observer, context);
                Thread? changing = null;
                query.CollectionChanged += (_, _) =>
                {
                    var sent = context.Sent;
                    changing = new Thread(() => people[0].Name = "aaaaaaaa") { IsBackground = true };
                    changing.Start();
                    while (context.Sent == sent)
                        Thread.Sleep(1);
                    people[1].Name = "bbbbbbbb";
                    people[2].Name = "b";
                    people[3].Name = "b";
                };
                source.Add(4);
                changing!.Join();
                Assert.AreEqual("aaaaaaaa,bbbbbbbb,aaaaa,aaaaaa", string.Join(",", shown.Select(person => person.Name)));
            });
        }
        finally
        {
            bound.SetValue(null, kept);
        }
    }
}
