namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Where a handler of a query's change throws as the query hears a change of one of its elements, every other query of that element still hears it, every occurrence of it in the query still takes it, and what each handler threw is reported, not thrown into the change, on both ways of observing elements
/// </summary>
[TestClass]
public class ElementHandlersPastThrows
{
    public sealed class FirstHandlerException :
        Exception
    {
    }

    public sealed class SecondHandlerException :
        Exception
    {
    }

    sealed record Built(IDisposable Query, Func<string> Held, Func<string> Expected, INotifyCollectionChanged Changes);

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static Built Build(CollectionObserver observer, string kind, ObservableRangeCollection<WatchedMember> source, Expression<Func<WatchedMember, int>> selector, bool observesElementsDirectly, WatchedMember watched, List<IDisposable> keep)
    {
        var sourceQuery = observer.ObserveReadOnlyList(source);
        keep.Add(sourceQuery);
        var compiled = selector.Compile();
        IDisposable query;
        Func<string> held;
        Func<string> expected;
        switch (kind)
        {
            case "where":
                var predicate = Expression.Lambda<Func<WatchedMember, bool>>(Expression.GreaterThan(selector.Body, Expression.Constant(2)), selector.Parameters);
                var where = sourceQuery.ObserveWhere(predicate);
                query = where;
                held = () => string.Join(",", where.Select(element => element.Name));
                expected = () => string.Join(",", source.Where(element => compiled(element) > 2).Select(element => element.Name));
                break;
            case "select":
                var select = sourceQuery.ObserveSelect(selector);
                query = select;
                held = () => string.Join(",", select);
                expected = () => string.Join(",", source.Select(compiled));
                break;
            default:
                var orderBy = sourceQuery.ObserveOrderBy(Expression.Lambda<Func<WatchedMember, IComparable>>(Expression.Convert(selector.Body, typeof(IComparable)), selector.Parameters));
                query = orderBy;
                held = () => string.Join(",", orderBy.Select(element => element.Name));
                expected = () => string.Join(",", source.OrderBy(compiled).Select(element => element.Name));
                break;
        }
        keep.Add(query);
        if (kind == "orderBy")
            Assert.AreEqual(observesElementsDirectly, ElementObservation.IsObservedDirectly(watched), observesElementsDirectly ? "the ordering did not observe its elements itself, so the row does not try the path it is for" : "the ordering observed its elements itself where the row asks for an observation of each");
        else
            ElementObservation.AssertObserves(query, observesElementsDirectly);
        return new Built(query, held, expected, (INotifyCollectionChanged)query);
    }

    /// <summary>
    /// Three queries over three sources each holding one element: the handler of the first built throws, as does that of the second, and the third only records; a change of the element is heard by all three, each holds what its source does, and what the handlers threw is reported, not thrown into the change, the first handler having thrown first
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("orderBy", false)]
    [DataRow("orderBy", true)]
    public void EveryQueryOfAnElementHearsItsChangeThoughTheHandlerOfAQueryHearingItBeforeThrows(string kind, bool observesElementsDirectly) =>
        EveryQueryHears(kind, observesElementsDirectly, false);

    /// <summary>
    /// As <see cref="EveryQueryOfAnElementHearsItsChangeThoughTheHandlerOfAQueryHearingItBeforeThrows"/>, each query being built by an observer of its own: what the handlers threw is reported, not thrown into the change, and every query is told of the change and holds it, on both ways of observing elements, the limit by which a throwing handler of another observer's query kept the others from hearing it being lifted
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("orderBy", false)]
    [DataRow("orderBy", true)]
    public void EveryQueryOfAnElementHearsItsChangeThoughTheHandlerOfAQueryOfAnotherObserverHearingItBeforeThrows(string kind, bool observesElementsDirectly) =>
        EveryQueryHears(kind, observesElementsDirectly, true);

    static void EveryQueryHears(string kind, bool observesElementsDirectly, bool separateObservers)
    {
        var element = new WatchedMember("e", 1);
        var other = new WatchedMember("h", 3);
        var sharedObserver = ElementObservation.Observer(observesElementsDirectly);
        var keep = new List<IDisposable>();
        var calls = new List<string>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var built = new Built[3];
            for (var i = 0; i < built.Length; ++i)
            {
                var offset = i;
                var source = new ObservableRangeCollection<WatchedMember>(kind == "orderBy" ? [element, other] : [element]);
                built[i] = Build(separateObservers ? ElementObservation.Observer(observesElementsDirectly) : sharedObserver, kind, source, kind == "select" ? x => x.Rank + offset : x => x.Rank, observesElementsDirectly, element, keep);
                var label = $"q{i + 1}";
                built[i].Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
                {
                    calls.Add($"{label}:{e.Action}");
                    if (offset == 0)
                        throw onPurpose.Keep(new FirstHandlerException());
                    if (offset == 1)
                        throw onPurpose.Keep(new SecondHandlerException());
                });
            }
            var thrown = Caught(() => element.Rank = 5);
            var record = $"thrown {thrown?.GetType().Name ?? "nothing"}; calls [{string.Join(" ", calls)}]; {string.Join("; ", built.Select((b, i) => $"q{i + 1} held [{b.Held()}] expected [{b.Expected()}]"))}";
            Console.WriteLine(record);
            onPurpose.AssertReported(reported, thrown, "the change");
            Assert.IsInstanceOfType<FirstHandlerException>(onPurpose.Thrown[0], $"the first handler did not throw first: {record}");
            for (var i = 0; i < built.Length; ++i)
            {
                Assert.IsTrue(calls.Any(call => call.StartsWith($"q{i + 1}:", StringComparison.Ordinal)), $"q{i + 1} was not told of the change: {record}");
                Assert.AreEqual(built[i].Expected(), built[i].Held(), $"q{i + 1} did not hold what its source does: {record}");
            }
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// One query over a source holding an element twice and another element reaching it, whose handler throws the first time it is called: every occurrence, and the element reaching it, still takes the change, what the handler threw is reported, not thrown into the change, and a later change is taken as well
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("orderBy", false)]
    [DataRow("orderBy", true)]
    public void EveryOccurrenceOfAnElementTakesItsChangeThoughAHandlerOfTheQueryThrows(string kind, bool observesElementsDirectly)
    {
        var element = new WatchedMember("e", 1);
        var reaching = new WatchedMember("f", 2) { Partner = element };
        var gate = new WatchedMember("gate", 1);
        var source = new ObservableRangeCollection<WatchedMember>([element, reaching, new WatchedMember("g", 3), element]);
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var keep = new List<IDisposable>();
        var calls = new List<string>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var built = Build(observer, kind, source, x => x.Partner != null ? x.Partner.Rank * 100 + gate.Rank : x.Rank + gate.Rank, observesElementsDirectly, element, keep);
            built.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
            {
                calls.Add($"{e.Action}");
                if (calls.Count == 1)
                    throw onPurpose.Keep(new FirstHandlerException());
            });
            var thrown = Caught(() => element.Rank = 5);
            var afterFirst = $"thrown {thrown?.GetType().Name ?? "nothing"}; calls [{string.Join(" ", calls)}]; held [{built.Held()}] expected [{built.Expected()}]";
            var heldAfterFirst = built.Held();
            var expectedAfterFirst = built.Expected();
            var thrownLater = Caught(() => element.Rank = 7);
            var record = $"{afterFirst}; later thrown {thrownLater?.GetType().Name ?? "nothing"}, held [{built.Held()}] expected [{built.Expected()}]";
            Console.WriteLine(record);
            onPurpose.AssertReported(reported, thrown, "the change", 1);
            Assert.AreEqual(expectedAfterFirst, heldAfterFirst, $"the query did not hold what its source does once the change was done: {record}");
            Assert.IsNull(thrownLater, $"the later change threw: {record}");
            Assert.AreEqual(built.Expected(), built.Held(), $"the query did not hold what its source does after the later change: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// Three queries of one observer over three sources each holding one element, the second built throwing as it is told: the third, built after the one which throws, still takes the change, and the first, built before it, is told of the change once
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("orderBy", false)]
    [DataRow("orderBy", true)]
    public void AQueryBuiltAfterOneWhoseHandlerThrowsTakesTheChangeAndOneBuiltBeforeIsToldOnce(string kind, bool observesElementsDirectly)
    {
        var element = new WatchedMember("e", 1);
        var other = new WatchedMember("h", 3);
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var keep = new List<IDisposable>();
        var calls = new List<string>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var built = new Built[3];
            for (var i = 0; i < built.Length; ++i)
            {
                var offset = i;
                var source = new ObservableRangeCollection<WatchedMember>(kind == "orderBy" ? [element, other] : [element]);
                built[i] = Build(observer, kind, source, kind == "select" ? x => x.Rank + offset : x => x.Rank, observesElementsDirectly, element, keep);
                var label = $"q{i}";
                built[i].Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
                {
                    calls.Add($"{label}:{e.Action}");
                    if (offset == 1)
                        throw onPurpose.Keep(new FirstHandlerException());
                });
            }
            var thrown = Caught(() => element.Rank = 5);
            var record = $"thrown {thrown?.GetType().Name ?? "nothing"}; calls [{string.Join(" ", calls)}]; {string.Join("; ", built.Select((b, i) => $"q{i} held [{b.Held()}] expected [{b.Expected()}]"))}";
            Console.WriteLine(record);
            onPurpose.AssertReported(reported, thrown, "the change", 1);
            Assert.AreEqual(1, calls.Count(call => call.StartsWith("q0:", StringComparison.Ordinal)), $"the query built before the one which threw was not told of the change exactly once: {record}");
            Assert.AreEqual(1, calls.Count(call => call.StartsWith("q2:", StringComparison.Ordinal)), $"the query built after the one which threw was not told of the change exactly once: {record}");
            for (var i = 0; i < built.Length; ++i)
                Assert.AreEqual(built[i].Expected(), built[i].Held(), $"q{i} did not hold what its source does: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// An observation of a member of an element, made by the same observer after a query of the element whose handler throws as it is told of a change of the member: what the handler threw is reported, not thrown into the change, and the observation holds the member's new value on both ways of observing elements, the limit by which it held the value it had where an observation of each element is built being lifted
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("orderBy", false)]
    [DataRow("orderBy", true)]
    public void AnObservationOfAnElementMadeAfterAQueryWhoseHandlerThrowsHoldsTheChange(string kind, bool observesElementsDirectly)
    {
        var element = new WatchedMember("e", 1);
        var other = new WatchedMember("h", 3);
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var keep = new List<IDisposable>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var built = Build(observer, kind, new ObservableRangeCollection<WatchedMember>(kind == "orderBy" ? [element, other] : [element]), x => x.Rank, observesElementsDirectly, element, keep);
            built.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
            var observation = observer.ExpressionObserver.Observe(() => element.Rank);
            keep.Add(observation);
            var thrown = Caught(() => element.Rank = 5);
            var record = $"thrown {thrown?.GetType().Name ?? "nothing"}; observation holds {observation.Evaluation.Result} (fault {observation.Evaluation.Fault?.GetType().Name ?? "none"}); query held [{built.Held()}] expected [{built.Expected()}]";
            Console.WriteLine(record);
            onPurpose.AssertReported(reported, thrown, "the change");
            Assert.AreEqual(5, observation.Evaluation.Result, $"the observation made after the query did not hold the change: {record}");
            Assert.AreEqual(built.Expected(), built.Held(), $"the query did not hold what its source does: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// A handler of a projection, called as the projection takes a change of what its lambda shares, changes an element the projection also holds, and a handler of another projection of that element throws as it is told: the projection taking the shared change, the one which threw and a third of the element each hold what their sources do once the shared change is done, what the handler threw is reported, not thrown into the shared change, and later changes are taken by all three
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryWhoseHandlerThrowsAsAnotherTakesASharedChangeLeavesEveryQueryTakingLaterChanges(bool observesElementsDirectly)
    {
        var element = new WatchedMember("e", 1);
        var changed = new WatchedMember("c", 2);
        var gate = new WatchedMember("gate", 1);
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var keep = new List<IDisposable>();
        var calls = new List<string>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var taking = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([element, changed]), x => x.Rank + gate.Rank, observesElementsDirectly, element, keep);
            var throwing = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([changed]), x => x.Rank * 10, observesElementsDirectly, element, keep);
            var third = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([changed]), x => x.Rank * 100, observesElementsDirectly, element, keep);
            var armed = false;
            taking.Changes.CollectionChanged += (_, e) =>
            {
                calls.Add($"taking:{e.Action}");
                if (armed)
                {
                    armed = false;
                    changed.Rank = 5;
                }
            };
            var throwOnce = true;
            throwing.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
            {
                calls.Add($"throwing:{e.Action}");
                if (throwOnce)
                {
                    throwOnce = false;
                    throw onPurpose.Keep(new FirstHandlerException());
                }
            });
            third.Changes.CollectionChanged += (_, e) => calls.Add($"third:{e.Action}");
            armed = true;
            var thrown = Caught(() => gate.Rank = 2);
            string held() => $"taking held [{taking.Held()}] expected [{taking.Expected()}]; throwing held [{throwing.Held()}] expected [{throwing.Expected()}]; third held [{third.Held()}] expected [{third.Expected()}]";
            var afterShared = $"thrown {thrown?.GetType().Name ?? "nothing"}; calls [{string.Join(" ", calls)}]; {held()}";
            var heldAfterShared = (taking.Held(), throwing.Held(), third.Held());
            var expectedAfterShared = (taking.Expected(), throwing.Expected(), third.Expected());
            var thrownLater = Caught(() =>
            {
                changed.Rank = 7;
                element.Rank = 3;
                gate.Rank = 4;
            });
            var record = $"{afterShared}; later thrown {thrownLater?.GetType().Name ?? "nothing"}, {held()}";
            Console.WriteLine(record);
            onPurpose.AssertReported(reported, thrown, "the shared change", 1);
            Assert.AreEqual(expectedAfterShared, heldAfterShared, $"a query did not hold what its source does once the shared change was done: {record}");
            Assert.IsNull(thrownLater, $"a later change threw: {record}");
            Assert.AreEqual(taking.Expected(), taking.Held(), $"the projection which took the shared change did not take later changes: {record}");
            Assert.AreEqual(throwing.Expected(), throwing.Held(), $"the projection whose handler threw did not take later changes: {record}");
            Assert.AreEqual(third.Expected(), third.Held(), $"the third projection did not take later changes: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// A query of elements which is let go of without being disposed, along with its source and elements, is collected while its observer lives on
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("orderBy", false)]
    [DataRow("orderBy", true)]
    public void AQueryLetGoOfUndisposedIsCollectedWhileItsObserverLives(string kind, bool observesElementsDirectly)
    {
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var dropped = BuildAndDrop(observer, kind, observesElementsDirectly);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(dropped.IsAlive, "a query let go of without being disposed outlived it while its observer lived");
        GC.KeepAlive(observer);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference BuildAndDrop(CollectionObserver observer, string kind, bool observesElementsDirectly)
    {
        var element = new WatchedMember("e", 1);
        var source = new ObservableRangeCollection<WatchedMember>([element, new WatchedMember("f", 2)]);
        var keep = new List<IDisposable>();
        var built = Build(observer, kind, source, x => x.Rank, observesElementsDirectly, element, keep);
        element.Rank = 3;
        return new WeakReference(built.Query);
    }

    /// <summary>
    /// Queries of one observer which observe their elements themselves each allocate about as much to be built and to be disposed of, the last thousand of four thousand no more than a quarter more than the first thousand do, however many others its observer has, as they would not where each added or removed copied every other
    /// </summary>
    [TestMethod]
    public void QueriesOfOneObserverAllocateAsMuchEachHoweverManyItHas()
    {
        const int count = 4000;
        const int block = 1000;
        var observer = ElementObservation.Observer(true);
        var sourceQueries = new IObservableCollectionQuery<WatchedMember>[count];
        for (var i = 0; i < count; ++i)
            sourceQueries[i] = observer.ObserveReadOnlyList(new ObservableRangeCollection<WatchedMember>([new WatchedMember("e", i)]));
        var queries = new IObservableCollectionQuery<int>[count];
        try
        {
            var built = new long[count / block];
            for (var b = 0; b < built.Length; ++b)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = b * block; i < (b + 1) * block; ++i)
                    queries[i] = sourceQueries[i].ObserveSelect(x => x.Rank + 1);
                built[b] = (GC.GetAllocatedBytesForCurrentThread() - before) / block;
            }
            ElementObservation.AssertObserves(queries[0], true);
            var disposed = new long[count / block];
            for (var b = 0; b < disposed.Length; ++b)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = b * block; i < (b + 1) * block; ++i)
                {
                    queries[i].Dispose();
                    queries[i] = null!;
                }
                disposed[b] = (GC.GetAllocatedBytesForCurrentThread() - before) / block;
            }
            var record = $"built per query [{string.Join(", ", built)}] B; disposed per query [{string.Join(", ", disposed)}] B";
            Console.WriteLine(record);
            Assert.IsTrue(built[^1] <= built[0] + Math.Max(built[0] / 4, 64), $"the last of the queries allocated more than a quarter more to be built than the first did: {record}");
            Assert.IsTrue(disposed[0] <= disposed[^1] + Math.Max(disposed[^1] / 4, 64), $"the first of the queries disposed of, with the most others alive, allocated more than a quarter more to be disposed of than the last did: {record}");
        }
        finally
        {
            foreach (var query in queries)
                query?.Dispose();
            foreach (var sourceQuery in sourceQueries)
                sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// An element whose getter, the first time it is read once armed, waits for another thread to reach the same point and then changes another element, as a getter with a side effect does
    /// </summary>
    public sealed class Triggering(string name, Barrier meeting, WatchedMember changed) :
        INotifyPropertyChanged
    {
        int armed = 1;

        /// <summary>
        /// Gets whether the other thread was met, which it must have been for the change to be made while both threads hold a lock
        /// </summary>
        public bool Met { get; private set; }

        public string Name { get; } = name;

        public int Rank
        {
            get
            {
                if (Interlocked.Exchange(ref armed, 0) == 1)
                {
                    Met = meeting.SignalAndWait(TimeSpan.FromSeconds(10));
                    changed.Rank += 1;
                }
                return 1;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public override string ToString() =>
            Name;
    }

    /// <summary>
    /// Two threads each add an element to a projection of its own, so that each holds that projection's lock as the element arrives, and the element's getter changes an element of a third and a fourth projection respectively, whose handlers throw: each thread hears the change past what the handler threw while the other still holds its projection's lock, and both finish
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TwoThreadsHearingAChangePastAThrowWhileEachHoldsAQuerysLockBothFinish(bool observesElementsDirectly)
    {
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var first = new WatchedMember("e", 1);
        var second = new WatchedMember("f", 1);
        var meeting = new Barrier(2);
        var firstSource = new ObservableRangeCollection<Triggering>();
        var secondSource = new ObservableRangeCollection<Triggering>();
        var keep = new List<IDisposable>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var firstSourceQuery = observer.ObserveReadOnlyList(firstSource);
            keep.Add(firstSourceQuery);
            var firstQuery = firstSourceQuery.ObserveSelect(x => x.Rank);
            keep.Add(firstQuery);
            var secondSourceQuery = observer.ObserveReadOnlyList(secondSource);
            keep.Add(secondSourceQuery);
            var secondQuery = secondSourceQuery.ObserveSelect(x => x.Rank);
            keep.Add(secondQuery);
            var throwingFirst = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([first]), x => x.Rank, observesElementsDirectly, first, keep);
            throwingFirst.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
            var throwingSecond = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([second]), x => x.Rank, observesElementsDirectly, second, keep);
            throwingSecond.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new SecondHandlerException()));
            var thrown = new Exception?[2];
            var triggering = new[] { new Triggering("t", meeting, first), new Triggering("u", meeting, second) };
            var threads = new[]
            {
                new Thread(() => thrown[0] = Caught(() => firstSource.Add(triggering[0]))) { IsBackground = true },
                new Thread(() => thrown[1] = Caught(() => secondSource.Add(triggering[1]))) { IsBackground = true }
            };
            foreach (var thread in threads)
                thread.Start();
            var finished = threads.Select(thread => thread.Join(TimeSpan.FromSeconds(10))).ToArray();
            var record = $"finished [{string.Join(", ", finished)}]; met [{string.Join(", ", triggering.Select(element => element.Met))}]; thrown [{string.Join(", ", thrown.Select(ex => ex?.GetType().Name ?? "nothing"))}]";
            Console.WriteLine(record);
            Assert.IsTrue(finished.All(done => done), $"a thread did not finish: {record}");
            Assert.IsTrue(triggering.All(element => element.Met), $"the threads did not meet, so this row does not try what it is for: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// An element whose getter, the first time it is read, does something, as a getter with a side effect does
    /// </summary>
    public sealed class SideEffecting(string name, Action effect) :
        INotifyPropertyChanged
    {
        int armed = 1;

        public string Name { get; } = name;

        public int Rank
        {
            get
            {
                if (Interlocked.Exchange(ref armed, 0) == 1)
                    effect();
                return 1;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public override string ToString() =>
            Name;
    }

    /// <summary>
    /// An element arriving at a projection has a getter which changes an element of two other projections of the same observer, the first of which has a handler which throws: what the handler threw is reported, not thrown into the change, and the second is given the change at once, by its own turn, while the arrival still holds the projection's locks, whether the projections observe their elements themselves or an observation of each is built
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeHeardPastAThrowWhileAQuerysLockIsHeldIsGivenToTheOthersAtOnce(bool observesElementsDirectly)
    {
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var element = new WatchedMember("e", 1);
        var source = new ObservableRangeCollection<SideEffecting>();
        var keep = new List<IDisposable>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var sourceQuery = observer.ObserveReadOnlyList(source);
            keep.Add(sourceQuery);
            var arriving = sourceQuery.ObserveSelect(x => x.Rank);
            keep.Add(arriving);
            var throwing = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([element]), x => x.Rank, observesElementsDirectly, element, keep);
            throwing.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
            var other = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([element]), x => x.Rank * 10, observesElementsDirectly, element, keep);
            Exception? thrownWithin = null;
            string? heldWithin = null;
            var thrownAdding = Caught(() => source.Add(new SideEffecting("t", () =>
            {
                thrownWithin = Caught(() => element.Rank = 5);
                heldWithin = other.Held();
            })));
            var record = $"thrown within {thrownWithin?.GetType().Name ?? "nothing"}; other held within [{heldWithin}]; thrown adding {thrownAdding?.GetType().Name ?? "nothing"}; other held after [{other.Held()}] expected [{other.Expected()}]; throwing held [{throwing.Held()}] expected [{throwing.Expected()}]";
            Console.WriteLine(record);
            onPurpose.AssertReported(reported, thrownWithin, "the change", 1);
            Assert.AreEqual("50", heldWithin, $"the other projection did not hold what it was to while the arrival held the projection's locks: {record}");
            Assert.IsNull(thrownAdding, $"the arrival threw: {record}");
            Assert.AreEqual(other.Expected(), other.Held(), $"the other projection did not hold what its source does once the arrival let go of the projection's locks: {record}");
            Assert.AreEqual(throwing.Expected(), throwing.Held(), $"the projection whose handler threw did not hold what its source does: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// Two projections of one observer over sources holding one element which hands its handlers to an object it wraps, which raises its changes as the sender, the first built having a handler which throws: where an observation of each element is built, what the handler threw is reported, not thrown into the change, and the second projection holds the change; where the projections observe their elements themselves, neither is given the change, so that nothing is thrown
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionOfAnElementRaisingWithAnotherSenderIsGivenAChangePastAThrowOnlyWhereAnObservationOfEachIsBuilt(bool observesElementsDirectly)
    {
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var proxy = new ForeignSenders.Proxy("p", 1);
        var keep = new List<IDisposable>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var firstSourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<ForeignSenders.Proxy>([proxy]));
            keep.Add(firstSourceQuery);
            var first = firstSourceQuery.ObserveSelect(x => x.Rank);
            keep.Add(first);
            ElementObservation.AssertObserves(first, observesElementsDirectly);
            first.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
            var secondSourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<ForeignSenders.Proxy>([proxy]));
            keep.Add(secondSourceQuery);
            var second = secondSourceQuery.ObserveSelect(x => x.Rank * 10);
            keep.Add(second);
            var thrown = Caught(() => proxy.Inner.Rank = 5);
            var record = $"thrown {thrown?.GetType().Name ?? "nothing"}; first held [{string.Join(",", first)}]; second held [{string.Join(",", second)}]";
            Console.WriteLine(record);
            if (observesElementsDirectly)
            {
                onPurpose.AssertReported(reported, thrown, "the change", 0);
                Assert.AreEqual("1", string.Join(",", first), $"the projection whose handler throws did not ignore the change: {record}");
                Assert.AreEqual("10", string.Join(",", second), $"the second projection did not ignore the change: {record}");
                return;
            }
            onPurpose.AssertReported(reported, thrown, "the change", 1);
            Assert.AreEqual("5", string.Join(",", first), $"the projection whose handler threw did not hold the change: {record}");
            Assert.AreEqual("50", string.Join(",", second), $"the second projection did not hold the change: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// An element which, the first time once armed, does something as a handler is removed from it, or as its hash code is asked for, as an element with such side effects does
    /// </summary>
    public sealed class Hooking(string name, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Action? onHash;
        Action? onRemove;
        int rank = rank;

        public string Name { get; } = name;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove
            {
                Interlocked.Exchange(ref onRemove, null)?.Invoke();
                handlers -= value;
            }
        }

        public void ArmHash(Action effect) =>
            onHash = effect;

        public void ArmRemove(Action effect) =>
            onRemove = effect;

        public override bool Equals(object? obj) =>
            ReferenceEquals(this, obj);

        public override int GetHashCode()
        {
            Interlocked.Exchange(ref onHash, null)?.Invoke();
            return RuntimeHelpers.GetHashCode(this);
        }

        public override string ToString() =>
            Name;
    }

    static (bool[] Finished, bool[] Met, Exception?[] Thrown) RunMeeting(Action first, Action second, Func<bool>[] met)
    {
        var thrown = new Exception?[2];
        var threads = new[]
        {
            new Thread(() => thrown[0] = Caught(first)) { IsBackground = true },
            new Thread(() => thrown[1] = Caught(second)) { IsBackground = true }
        };
        foreach (var thread in threads)
            thread.Start();
        return (threads.Select(thread => thread.Join(TimeSpan.FromSeconds(10))).ToArray(), met.Select(one => one()).ToArray(), thrown);
    }

    /// <summary>
    /// Two threads each dispose of a projection of their own observing its elements itself, whose element, as the projection stops listening to it, changes an element of a third and a fourth projection respectively, whose handlers throw: each thread holds the projection it disposes of as the change is heard past what the handler threw, and both finish; where an observation of each element is built, the observer lets go of the elements' handlers one thread at a time, so the threads cannot meet there
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    public void TwoThreadsDisposingQueriesWhoseElementsChangeOthersAsTheyAreLetGoBothFinish(bool observesElementsDirectly)
    {
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var first = new WatchedMember("e", 1);
        var second = new WatchedMember("f", 1);
        var meeting = new Barrier(2);
        var firstElement = new Hooking("h", 1);
        var secondElement = new Hooking("i", 1);
        var keep = new List<IDisposable>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var firstSourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Hooking>([firstElement]));
            keep.Add(firstSourceQuery);
            var firstQuery = firstSourceQuery.ObserveSelect(x => x.Rank);
            var secondSourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Hooking>([secondElement]));
            keep.Add(secondSourceQuery);
            var secondQuery = secondSourceQuery.ObserveSelect(x => x.Rank);
            ElementObservation.AssertObserves(firstQuery, observesElementsDirectly);
            var throwingFirst = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([first]), x => x.Rank, observesElementsDirectly, first, keep);
            throwingFirst.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
            var throwingSecond = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([second]), x => x.Rank, observesElementsDirectly, second, keep);
            throwingSecond.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new SecondHandlerException()));
            var met = new bool[2];
            firstElement.ArmRemove(() =>
            {
                met[0] = meeting.SignalAndWait(TimeSpan.FromSeconds(10));
                first.Rank += 1;
            });
            secondElement.ArmRemove(() =>
            {
                met[1] = meeting.SignalAndWait(TimeSpan.FromSeconds(10));
                second.Rank += 1;
            });
            var (finished, metAll, thrown) = RunMeeting(firstQuery.Dispose, secondQuery.Dispose, [() => met[0], () => met[1]]);
            var record = $"finished [{string.Join(", ", finished)}]; met [{string.Join(", ", metAll)}]; thrown [{string.Join(", ", thrown.Select(ex => ex?.GetType().Name ?? "nothing"))}]";
            Console.WriteLine(record);
            if (!finished.All(done => done))
                keep.Clear();
            Assert.IsTrue(finished.All(done => done), $"a thread did not finish: {record}");
            Assert.IsTrue(metAll.All(done => done), $"the threads did not meet, so this row does not try what it is for: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// Two threads each ask an ordering of their own for the rank of an object whose hash code, as the ordering looks for a rank query of it, changes an element of a projection whose handler throws: each thread holds the ordering it asks as the change is heard past what the handler threw, and both finish
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TwoThreadsAskingOrderingsForRanksOfObjectsWhoseHashCodesChangeOthersBothFinish(bool observesElementsDirectly)
    {
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var first = new WatchedMember("e", 1);
        var second = new WatchedMember("f", 1);
        var meeting = new Barrier(2);
        var firstAsked = new Hooking("p", 2);
        var secondAsked = new Hooking("q", 2);
        var keep = new List<IDisposable>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var firstSourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Hooking>([new Hooking("h", 1)]));
            keep.Add(firstSourceQuery);
            var firstOrdering = firstSourceQuery.ObserveOrderBy(x => x.Rank);
            keep.Add(firstOrdering);
            var secondSourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Hooking>([new Hooking("i", 1)]));
            keep.Add(secondSourceQuery);
            var secondOrdering = secondSourceQuery.ObserveOrderBy(x => x.Rank);
            keep.Add(secondOrdering);
            var throwingFirst = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([first]), x => x.Rank, observesElementsDirectly, first, keep);
            throwingFirst.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
            var throwingSecond = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([second]), x => x.Rank, observesElementsDirectly, second, keep);
            throwingSecond.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new SecondHandlerException()));
            var met = new bool[2];
            firstAsked.ArmHash(() =>
            {
                met[0] = meeting.SignalAndWait(TimeSpan.FromSeconds(10));
                first.Rank += 1;
            });
            secondAsked.ArmHash(() =>
            {
                met[1] = meeting.SignalAndWait(TimeSpan.FromSeconds(10));
                second.Rank += 1;
            });
            IDisposable? firstRank = null;
            IDisposable? secondRank = null;
            var (finished, metAll, thrown) = RunMeeting(() => firstRank = firstSourceQuery.ObserveRank(firstAsked, x => x.Rank, false), () => secondRank = secondSourceQuery.ObserveRank(secondAsked, x => x.Rank, false), [() => met[0], () => met[1]]);
            var record = $"finished [{string.Join(", ", finished)}]; met [{string.Join(", ", metAll)}]; thrown [{string.Join(", ", thrown.Select(ex => ex?.GetType().Name ?? "nothing"))}]";
            Console.WriteLine(record);
            if (!finished.All(done => done))
                keep.Clear();
            Assert.IsTrue(finished.All(done => done), $"a thread did not finish: {record}");
            Assert.IsTrue(metAll.All(done => done), $"the threads did not meet, so this row does not try what it is for: {record}");
            if (firstRank is not null)
                keep.Add(firstRank);
            if (secondRank is not null)
                keep.Add(secondRank);
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }

    /// <summary>
    /// Asking an ordering of one observer for the rank of an object whose hash code changes an element of two projections of the observer, the first of which has a handler which throws: what the handler threw is reported, not thrown into the change, and the second projection is given the change at once, by its own turn, while the ordering is still being asked, whether the queries observe their elements themselves or an observation of each is built
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeHeardPastAThrowWhileAnOrderingIsAskedForARankIsGivenToTheOthersAtOnce(bool observesElementsDirectly)
    {
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var element = new WatchedMember("e", 1);
        var asked = new Hooking("p", 2);
        var keep = new List<IDisposable>();
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        try
        {
            using var reported = onPurpose.Expect();
            var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Hooking>([new Hooking("h", 1)]));
            keep.Add(sourceQuery);
            var ordering = sourceQuery.ObserveOrderBy(x => x.Rank);
            keep.Add(ordering);
            var throwing = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([element]), x => x.Rank, observesElementsDirectly, element, keep);
            throwing.Changes.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new FirstHandlerException()));
            var other = Build(observer, "select", new ObservableRangeCollection<WatchedMember>([element]), x => x.Rank * 10, observesElementsDirectly, element, keep);
            Exception? thrownWithin = null;
            string? heldWithin = null;
            asked.ArmHash(() =>
            {
                thrownWithin = Caught(() => element.Rank = 5);
                heldWithin = other.Held();
            });
            var rank = sourceQuery.ObserveRank(asked, x => x.Rank, false);
            keep.Add(rank);
            var record = $"thrown within {thrownWithin?.GetType().Name ?? "nothing"}; other held within [{heldWithin}]; other held after [{other.Held()}] expected [{other.Expected()}]";
            Console.WriteLine(record);
            onPurpose.AssertReported(reported, thrownWithin, "the change", 1);
            Assert.AreEqual("50", heldWithin, $"the other projection did not hold what it was to while the ordering was being asked: {record}");
            Assert.AreEqual(other.Expected(), other.Held(), $"the other projection did not hold what its source does once the ordering had been asked: {record}");
        }
        finally
        {
            for (var i = keep.Count - 1; i >= 0; --i)
                Caught(keep[i].Dispose);
        }
    }
}
