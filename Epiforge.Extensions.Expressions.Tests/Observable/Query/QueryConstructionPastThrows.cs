namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query whose building throws, as an element refuses a handler, holds on to nothing it subscribed to before that, and the same query built again afterwards follows its source
/// </summary>
[TestClass]
public class QueryConstructionPastThrows
{
    /// <summary>
    /// An element which counts its handlers, a removal counting only where it removed one, and can refuse the next one added
    /// </summary>
    public sealed class Fragile(int rank) :
        INotifyPropertyChanged
    {
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        Action? onNextRead;
        int rank = rank;
        int addsBeforeThrow;
        int throwOnAdd;
        int throwOnRemove;
        readonly List<FragileAdditionException> refusals = [];

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        /// <summary>
        /// Gets what the element threw each time it refused a handler, in order
        /// </summary>
        public IReadOnlyList<FragileAdditionException> Refusals
        {
            get
            {
                lock (refusals)
                    return [.. refusals];
            }
        }

        public int Rank
        {
            get
            {
                Interlocked.Exchange(ref onNextRead, null)?.Invoke();
                return rank;
            }
            set
            {
                rank = value;
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref throwOnAdd, 0) != 0 || Volatile.Read(ref addsBeforeThrow) > 0 && Interlocked.Decrement(ref addsBeforeThrow) == 0)
                {
                    var refusal = new FragileAdditionException();
                    lock (refusals)
                        refusals.Add(refusal);
                    throw refusal;
                }
                lock (this)
                {
                    handlers += value;
                    ++handlerCount;
                }
            }
            remove
            {
                lock (this)
                {
                    var before = handlers;
                    handlers -= value;
                    if (!ReferenceEquals(before, handlers))
                        --handlerCount;
                }
                if (Interlocked.Exchange(ref throwOnRemove, 0) != 0)
                    throw new FragileRemovalException();
            }
        }

        /// <summary>
        /// Has the next read of <see cref="Rank"/> do the specified action before yielding the rank
        /// </summary>
        public void OnNextRead(Action action) =>
            Volatile.Write(ref onNextRead, action);

        public void ThrowOnNextAdd() =>
            Volatile.Write(ref throwOnAdd, 1);

        /// <summary>
        /// Has the handler added after the specified number of further additions throw instead of being added
        /// </summary>
        public void ThrowOnAddAfter(int additions) =>
            Volatile.Write(ref addsBeforeThrow, additions + 1);

        /// <summary>
        /// Has the next removal of a handler throw <see cref="FragileRemovalException"/> once the handler is removed
        /// </summary>
        public void ThrowOnNextRemove() =>
            Volatile.Write(ref throwOnRemove, 1);
    }

    public sealed class FragileAdditionException :
        Exception
    {
        public FragileAdditionException() :
            base("this element refuses a handler")
        {
        }
    }

    public sealed class FragileRemovalException :
        Exception
    {
        public FragileRemovalException() :
            base("removing a handler from this element throws")
        {
        }
    }

    static IDisposable Query(string kind, IObservableCollectionQuery<Fragile> sourceQuery) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(fragile => fragile.Rank > 0),
            "select" => (IDisposable)sourceQuery.ObserveSelect(fragile => fragile.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(fragile => (IComparable)fragile.Rank)
        };

    static List<int> Ranks(string kind, IDisposable query) =>
        kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<Fragile>)query).Select(fragile => fragile.Rank)];

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    public void AQueryWhoseBuildingThrowsHoldsOnToNothingAndCanBeBuiltAgain(string kind, bool observesElementsDirectly)
    {
        var elements = new[] { new Fragile(5), new Fragile(3), new Fragile(7) };
        var source = new ObservableRangeCollection<Fragile>(elements);
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        try
        {
            elements[1].ThrowOnNextAdd();
            using var reported = ExpectRefusals(elements[1]);
            IDisposable? built = null;
            var thrown = Caught(() => built = Query(kind, sourceQuery));
            AssertRefusalsReported(reported, elements[1].Refusals, 1, thrown, "building the query");
            var query = built!;
            try
            {
                for (var i = 0; i < elements.Length; ++i)
                    Assert.AreEqual(i == 1 ? 0 : 1, elements[i].HandlerCount, $"the query built past a refusal does not listen to element {i} as it listens to every element but the refusing one");
                query = Query(kind, sourceQuery);
                CollectionAssert.AreEqual(kind == "order by" ? new[] { 3, 5, 7 } : new[] { 5, 3, 7 }, Ranks(kind, query), "the query built again does not hold what its source does");
                elements[0].Rank = 1;
                CollectionAssert.AreEqual(new[] { 1, 3, 7 }, Ranks(kind, query), "the query built again does not follow an element");
            }
            finally
            {
                query.Dispose();
                if (!ReferenceEquals(query, built))
                    built!.Dispose();
            }
            for (var i = 0; i < elements.Length; ++i)
                Assert.AreEqual(0, elements[i].HandlerCount, $"something kept a handler on element {i} once the query built again was disposed of");
        }
        finally
        {
            sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// A build which finds the same query built and cached meanwhile, here by a build made from within its own first read of an element, lets go of what it built and takes the query cached; where letting go of what it built throws, it holds nothing of the cached query, which goes once the other build's handle does
    /// </summary>
    /// <remarks>
    /// Only a query which observes its elements itself lets go of an element as it lets go of what it built; the observations an ordinary query makes of an element are shared with the query cached, so letting go of them reaches nothing which could throw
    /// </remarks>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void ABuildWhichFindsTheQueryCachedAndThrowsLettingGoHoldsNothingOfIt(string kind)
    {
        var elements = new[] { new Fragile(5), new Fragile(3) };
        var source = new ObservableRangeCollection<Fragile>(elements);
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        try
        {
            IDisposable? within = null;
            elements[0].OnNextRead(() =>
            {
                within = Query(kind, sourceQuery);
                elements[0].ThrowOnNextRemove();
            });
            var thrown = Assert.ThrowsExactly<FragileRemovalException>(() => Query(kind, sourceQuery), "letting go of what the outer build made did not throw, so this row does not try what it is for");
            Assert.IsNotNull(within, "no build was made from within the outer build's read, so this row does not try what it is for");
            CollectionAssert.AreEqual(kind == "order by" ? new[] { 3, 5 } : new[] { 5, 3 }, Ranks(kind, within), "the query built within the outer build does not hold what its source does");
            within.Dispose();
            for (var i = 0; i < elements.Length; ++i)
                Assert.AreEqual(0, elements[i].HandlerCount, $"the cached query kept a handler on element {i} once the only handle given out was let go of, the build which found it cached having thrown letting go of what it made; what was thrown: {thrown.StackTrace}");
        }
        finally
        {
            sourceQuery.Dispose();
        }
    }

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

    /// <summary>
    /// Declares that the row expects every refusal of a handler <paramref name="refusals"/> gives to be reported as what an event accessor threw, with a subject <paramref name="isSubject"/> accepts
    /// </summary>
    internal static UnhandledReports.Expectation ExpectRefusals(Func<IReadOnlyList<FragileAdditionException>> refusals, Func<object?, bool> isSubject) =>
        UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor && isSubject(report.Subject) && refusals().Contains(report.Exception));

    /// <summary>
    /// Declares that the row expects every refusal of a handler by <paramref name="refusing"/> to be reported as what an event accessor threw, with the element as its subject
    /// </summary>
    internal static UnhandledReports.Expectation ExpectRefusals(Fragile refusing) =>
        ExpectRefusals(() => refusing.Refusals, subject => ReferenceEquals(subject, refusing));

    /// <summary>
    /// Asserts that the element refused a handler the specified number of times so far, that <paramref name="thrown"/>, what the call in which it refused threw, is nothing, and that each refusal was reported once, in order, under <paramref name="expected"/>
    /// </summary>
    internal static void AssertRefusalsReported(UnhandledReports.Expectation expected, IReadOnlyList<FragileAdditionException> refusals, int? count, Exception? thrown, string call)
    {
        if (count is { } times)
            Assert.AreEqual(times, refusals.Count, $"the element did not refuse a handler as often as {call} asked of it, so this row does not try what it is for");
        else
            Assert.AreNotEqual(0, refusals.Count, $"the element refused no handler in {call}, so this row does not try what it is for");
        Assert.IsNull(thrown, $"{call} threw {thrown?.GetType().Name}: {thrown?.Message}");
        CollectionAssert.AreEqual(refusals.ToList(), expected.Reports.Select(report => report.Exception).Where(exception => exception is FragileAdditionException refusal && refusals.Contains(refusal)).ToList(), $"the element's refusals in {call} were not each reported once, as what its accessor threw, with the element as the subject");
    }

    /// <summary>
    /// A query observing its elements itself, to which an element arrives which refuses its handler, finishes the change, holds the element as it is, and listens to the element once it arrives again
    /// </summary>
    [TestMethod]
    [DataRow("where", "add")]
    [DataRow("select", "add")]
    [DataRow("where", "replace")]
    [DataRow("select", "replace")]
    [DataRow("where", "batch")]
    [DataRow("select", "batch")]
    public void AQueryToWhichAnElementArrivesWhichRefusesItsHandlerFinishesTheChangeAndListensToItWhenItArrivesAgain(string kind, string change)
    {
        var elements = new[] { new Fragile(5), new Fragile(3), new Fragile(7) };
        var source = new ObservableRangeCollection<Fragile>(elements);
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        try
        {
            var arriving = new Fragile(9);
            var after = new Fragile(4);
            arriving.ThrowOnNextAdd();
            using var reported = ExpectRefusals(arriving);
            var thrown = Caught(change switch
            {
                "add" => () => source.Add(arriving),
                "replace" => () => source[1] = arriving,
                _ => () => source.AddRange(new[] { arriving, after })
            });
            AssertRefusalsReported(reported, arriving.Refusals, 1, thrown, "the change");
            var expected = change switch
            {
                "add" => new[] { 5, 3, 7, 9 },
                "replace" => new[] { 5, 9, 7 },
                _ => new[] { 5, 3, 7, 9, 4 }
            };
            CollectionAssert.AreEqual(expected, Ranks(kind, query), "the query did not finish the change in which the element refused its handler");
            if (change == "batch")
            {
                after.Rank = 6;
                expected = [5, 3, 7, 9, 6];
                CollectionAssert.AreEqual(expected, Ranks(kind, query), "the query does not follow an element which arrived after the one which refused its handler");
            }
            source.Add(arriving);
            Assert.AreNotEqual(0, arriving.HandlerCount, "the query did not listen to the element when it arrived again");
            arriving.Rank = 8;
            CollectionAssert.AreEqual(expected.Select(rank => rank == 9 ? 8 : rank).Append(8).ToArray(), Ranks(kind, query), "the query does not follow the element which arrived again");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    static List<int> Expected(string kind, IEnumerable<Fragile> source) =>
        kind switch
        {
            "where" => [.. source.Where(fragile => fragile.Rank > 0).Select(fragile => fragile.Rank)],
            "select" => [.. source.Select(fragile => fragile.Rank)],
            _ => [.. source.Select(fragile => fragile.Rank).OrderBy(rank => rank)]
        };

    /// <summary>
    /// A query, whether it observes its elements itself or builds an observation of each, to which an element arrives which refuses its handler finishes the change holding what its source does, takes the element's next arrival without throwing, and follows the element from then on
    /// </summary>
    [TestMethod]
    [DataRow(false, "where", "add")]
    [DataRow(false, "select", "add")]
    [DataRow(false, "order by", "add")]
    [DataRow(false, "where", "replace")]
    [DataRow(false, "select", "replace")]
    [DataRow(false, "order by", "replace")]
    [DataRow(false, "where", "batch")]
    [DataRow(false, "select", "batch")]
    [DataRow(false, "order by", "batch")]
    [DataRow(false, "where", "reset")]
    [DataRow(false, "select", "reset")]
    [DataRow(false, "order by", "reset")]
    [DataRow(true, "where", "add")]
    [DataRow(true, "select", "add")]
    [DataRow(true, "order by", "add")]
    [DataRow(true, "where", "replace")]
    [DataRow(true, "select", "replace")]
    [DataRow(true, "order by", "replace")]
    [DataRow(true, "where", "batch")]
    [DataRow(true, "select", "batch")]
    [DataRow(true, "order by", "batch")]
    [DataRow(true, "where", "reset")]
    [DataRow(true, "select", "reset")]
    [DataRow(true, "order by", "reset")]
    public void AQueryToWhichAnElementArrivesWhichRefusesItsHandlerHoldsWhatItsSourceDoes(bool observesElementsDirectly, string kind, string change)
    {
        var source = new ObservableRangeCollection<Fragile>(new[] { new Fragile(5), new Fragile(3), new Fragile(7) });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        var arriving = new Fragile(9);
        try
        {
            arriving.ThrowOnNextAdd();
            using var reported = ExpectRefusals(arriving);
            var thrown = Caught(change switch
            {
                "add" => () => source.Add(arriving),
                "replace" => () => source[1] = arriving,
                "batch" => () => source.AddRange(new[] { arriving, new Fragile(4) }),
                _ => () => source.Reset(new[] { new Fragile(2), arriving, new Fragile(4) })
            });
            AssertRefusalsReported(reported, arriving.Refusals, 1, thrown, "the change");
            CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query did not finish the change in which the element refused its handler holding what its source does");
            thrown = Caught(() => source.Add(arriving));
            Assert.IsNull(thrown, $"the element's next arrival threw {thrown?.GetType().Name}: {thrown?.Message}");
            CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query does not hold what its source does once the element arrived again");
            arriving.Rank = 8;
            CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query does not follow the element which refused its handler once it arrived again");
            source.Remove(arriving);
            CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query does not hold what its source does once an occurrence of the element left");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, arriving.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
    }

    /// <summary>
    /// A query, whether it observes its elements itself or builds an observation of each, holding several occurrences of an element which refused its handler, refused as each arrived or as the first of a batch did, holds what its source does and follows every occurrence once the element is heard again, as each occurrence leaves, and holds no handler on it once disposed of
    /// </summary>
    [TestMethod]
    [DataRow(false, "where", "twice")]
    [DataRow(false, "select", "twice")]
    [DataRow(false, "order by", "twice")]
    [DataRow(false, "where", "batch")]
    [DataRow(false, "select", "batch")]
    [DataRow(false, "order by", "batch")]
    [DataRow(true, "where", "twice")]
    [DataRow(true, "select", "twice")]
    [DataRow(true, "order by", "twice")]
    [DataRow(true, "where", "batch")]
    [DataRow(true, "select", "batch")]
    [DataRow(true, "order by", "batch")]
    public void AQueryHoldingSeveralOccurrencesOfAnElementWhichRefusedItsHandlerFollowsEachOnceTheElementIsHeardAgain(bool observesElementsDirectly, string kind, string history)
    {
        var source = new ObservableRangeCollection<Fragile>(new[] { new Fragile(5), new Fragile(3) });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        var arriving = new Fragile(9);
        try
        {
            arriving.ThrowOnNextAdd();
            using var reported = ExpectRefusals(arriving);
            var arrival = Caught(() => source.Add(arriving));
            AssertRefusalsReported(reported, arriving.Refusals, 1, arrival, "the first arrival");
            if (history == "twice")
            {
                arriving.ThrowOnNextAdd();
                arrival = Caught(() => source.Add(arriving));
                AssertRefusalsReported(reported, arriving.Refusals, 2, arrival, "the second arrival");
                var thrown = Caught(() => source.Add(arriving));
                Assert.IsNull(thrown, $"the element's third arrival threw {thrown?.GetType().Name}: {thrown?.Message}");
            }
            else
            {
                arriving.ThrowOnNextAdd();
                arrival = Caught(() => source.AddRange(new[] { arriving, arriving }));
                AssertRefusalsReported(reported, arriving.Refusals, 2, arrival, "the batch");
            }
            CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query does not hold what its source does once the element was heard again");
            arriving.Rank = 8;
            CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query does not follow every occurrence of the element once it was heard again");
            var rank = 8;
            while (source.Contains(arriving))
            {
                source.Remove(arriving);
                CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query does not hold what its source does once an occurrence of the element left");
                arriving.Rank = --rank;
                CollectionAssert.AreEqual(Expected(kind, source), Ranks(kind, query), "the query does not follow the occurrences of the element left once one left");
            }
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, arriving.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
    }

    /// <summary>
    /// An element equal to every other of its name, which counts its handlers and can refuse the next one added
    /// </summary>
    public sealed class Namesake(string name, int rank) :
        INotifyPropertyChanged
    {
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        int rank = rank;
        int throwOnAdd;
        readonly List<FragileAdditionException> refusals = [];

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public string Name { get; } = name;

        /// <summary>
        /// Gets what the element threw each time it refused a handler, in order
        /// </summary>
        public IReadOnlyList<FragileAdditionException> Refusals
        {
            get
            {
                lock (refusals)
                    return [.. refusals];
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref throwOnAdd, 0) != 0)
                {
                    var refusal = new FragileAdditionException();
                    lock (refusals)
                        refusals.Add(refusal);
                    throw refusal;
                }
                lock (this)
                {
                    handlers += value;
                    ++handlerCount;
                }
            }
            remove
            {
                lock (this)
                {
                    var before = handlers;
                    handlers -= value;
                    if (!ReferenceEquals(before, handlers))
                        --handlerCount;
                }
            }
        }

        public override bool Equals(object? obj) =>
            obj is Namesake other && other.Name == Name;

        public override int GetHashCode() =>
            Name.GetHashCode(StringComparison.Ordinal);

        public void ThrowOnNextAdd() =>
            Volatile.Write(ref throwOnAdd, 1);
    }

    /// <summary>
    /// A filter or a projection, whether it observes its elements itself or builds an observation of each, to which an element arrives which refuses its handler, and then an element equal to it but distinct from it, follows each occurrence by its own element, and holds no handler on either once disposed of; an ordering keeps one entry for elements which are equal, on both paths, and is not asked
    /// </summary>
    [TestMethod]
    [DataRow(false, "where")]
    [DataRow(false, "select")]
    [DataRow(true, "where")]
    [DataRow(true, "select")]
    public void AnElementEqualToOneWhichRefusedItsHandlerDoesNotTakeOverItsOccurrences(bool observesElementsDirectly, string kind)
    {
        var source = new ObservableRangeCollection<Namesake>(new[] { new Namesake("x", 5) });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = kind == "select" ? (IDisposable)sourceQuery.ObserveSelect(namesake => namesake.Rank) : sourceQuery.ObserveWhere(namesake => namesake.Rank > 0);
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<Namesake>)query).Select(namesake => namesake.Rank)];
        List<int> Expected() =>
            kind == "select" ? [.. source.Select(namesake => namesake.Rank)] : [.. source.Where(namesake => namesake.Rank > 0).Select(namesake => namesake.Rank)];
        var refusing = new Namesake("m", 9);
        var namesake = new Namesake("m", 7);
        try
        {
            refusing.ThrowOnNextAdd();
            using var reported = ExpectRefusals(() => refusing.Refusals, subject => ReferenceEquals(subject, refusing));
            var arrival = Caught(() => source.Add(refusing));
            AssertRefusalsReported(reported, refusing.Refusals, 1, arrival, "the element's arrival");
            var thrown = Caught(() => source.Add(namesake));
            Assert.IsNull(thrown, $"the arrival of an element equal to the one which refused its handler threw {thrown?.GetType().Name}: {thrown?.Message}");
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once an element equal to the one which refused its handler arrived");
            namesake.Rank = 3;
            CollectionAssert.AreEqual(Expected(), Held(), "a change of the element equal to the one which refused its handler is not held as its source holds it");
            source.RemoveAt(2);
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once the element equal to the one which refused its handler left");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
        Assert.AreEqual(0, namesake.HandlerCount, "something kept a handler on the element equal to it, once the query was disposed of");
    }

    /// <summary>
    /// An element of a value type announcing the changes of the element it wraps, which can refuse a handler, so that every copy of it refuses as one
    /// </summary>
    public readonly struct Owned(Fragile owner) :
        INotifyPropertyChanged
    {
        public Fragile Owner { get; } = owner;

        public int Rank =>
            Owner.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Owner.PropertyChanged += value;
            remove => Owner.PropertyChanged -= value;
        }
    }

    /// <summary>
    /// A filter or a projection of elements of a value type, to which an element arrives which refuses a handler, follows each occurrence of the element once an occurrence of it arrives whose observation can be, as it leaves, and holds no handler on what it reaches once disposed of; a filter observing its elements itself listens to none of a value type, so it meets no refusal and is not asked
    /// </summary>
    [TestMethod]
    [DataRow(false, "where")]
    [DataRow(false, "select")]
    [DataRow(true, "select")]
    public void AQueryOfElementsOfAValueTypeFollowsAnElementWhoseObservationCouldNotBeBuiltOnceItCanBe(bool observesElementsDirectly, string kind)
    {
        var owner = new Fragile(9);
        var source = new ObservableRangeCollection<Owned>(new[] { new Owned(new Fragile(5)) });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = kind == "select" ? (IDisposable)sourceQuery.ObserveSelect(owned => owned.Rank) : sourceQuery.ObserveWhere(owned => owned.Rank > 0);
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<Owned>)query).Select(owned => owned.Owner.Rank)];
        List<int> Expected() =>
            kind == "select" ? [.. source.Select(owned => owned.Owner.Rank)] : [.. source.Where(owned => owned.Owner.Rank > 0).Select(owned => owned.Owner.Rank)];
        try
        {
            owner.ThrowOnNextAdd();
            using var reported = ExpectRefusals(() => owner.Refusals, subject => subject is Owned owned && ReferenceEquals(owned.Owner, owner));
            var arrival = Caught(() => source.Add(new Owned(owner)));
            AssertRefusalsReported(reported, owner.Refusals, 1, arrival, "the element's arrival");
            var thrown = Caught(() => source.Add(new Owned(owner)));
            Assert.IsNull(thrown, $"the element's next arrival threw {thrown?.GetType().Name}: {thrown?.Message}");
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once the element arrived again");
            owner.Rank = -2;
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not follow every occurrence of the element once it arrived again");
            source.RemoveAt(1);
            owner.Rank = 3;
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not follow the occurrence of the element left once one left");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, owner.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
    }

    /// <summary>
    /// An element of a value type announcing the changes of the element it wraps, which can refuse a handler, equal to every other wrapping the same element whatever its label
    /// </summary>
    public readonly struct Labeled(Fragile owner, string label) :
        INotifyPropertyChanged,
        IEquatable<Labeled>
    {
        public string Label { get; } = label;

        public Fragile Owner { get; } = owner;

        public int Rank =>
            Owner.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Owner.PropertyChanged += value;
            remove => Owner.PropertyChanged -= value;
        }

        public bool Equals(Labeled other) =>
            ReferenceEquals(Owner, other.Owner);

        public override bool Equals(object? obj) =>
            obj is Labeled other && Equals(other);

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(Owner);
    }

    /// <summary>
    /// A filter or a projection of elements of a value type, to which an element arrives which refuses a handler, and then an element equal to it which differs in what equality passes over, holds each occurrence as its own element once the element is heard again; a filter observing its elements itself listens to none of a value type, so it meets no refusal and is not asked
    /// </summary>
    [TestMethod]
    [DataRow(false, "where")]
    [DataRow(false, "select")]
    [DataRow(true, "select")]
    public void AnOccurrenceOfAValueTypeHeardAgainKeepsWhatEqualityPassesOver(bool observesElementsDirectly, string kind)
    {
        var owner = new Fragile(9);
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled(new Fragile(5), "x") });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = kind == "select" ? (IDisposable)sourceQuery.ObserveSelect(labeled => labeled.Label + ":" + labeled.Rank) : sourceQuery.ObserveWhere(labeled => labeled.Rank > 0);
        List<string> Held() =>
            kind == "select" ? [.. (IEnumerable<string>)query] : [.. ((IEnumerable<Labeled>)query).Select(labeled => labeled.Label + ":" + labeled.Rank)];
        List<string> Expected() =>
            [.. source.Where(labeled => kind == "select" || labeled.Rank > 0).Select(labeled => labeled.Label + ":" + labeled.Rank)];
        try
        {
            owner.ThrowOnNextAdd();
            using var reported = ExpectRefusals(() => owner.Refusals, subject => subject is Labeled labeled && ReferenceEquals(labeled.Owner, owner));
            var arrival = Caught(() => source.Add(new Labeled(owner, "a")));
            AssertRefusalsReported(reported, owner.Refusals, 1, arrival, "the element's arrival");
            var thrown = Caught(() => source.Add(new Labeled(owner, "b")));
            Assert.IsNull(thrown, $"the arrival of an element equal to the one which refused its handler threw {thrown?.GetType().Name}: {thrown?.Message}");
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold each occurrence as its own element once the element was heard again");
            owner.Rank = 7;
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not follow each occurrence as its own element once the element was heard again");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, owner.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
    }

    /// <summary>
    /// A query observing its elements itself whose source resets to elements one of which refuses its handler finishes the reset, holds every new element, listens to that element once it arrives again, and holds on to nothing once disposed of
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    [DataRow("order by, two keys")]
    public void AQueryWhoseSourceResetsToAnElementWhichRefusesItsHandlerFinishesTheReset(string kind)
    {
        var source = new ObservableRangeCollection<Fragile>(new[] { new Fragile(5), new Fragile(3) });
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = kind == "order by, two keys" ? (IDisposable)sourceQuery.ObserveOrderBy((fragile => (IComparable)fragile.Rank, false), (fragile => (IComparable)(fragile.Rank * 2), false)) : Query(kind, sourceQuery);
        var rankKind = kind.StartsWith("order by", StringComparison.Ordinal) ? "order by" : kind;
        var refusing = new Fragile(9);
        var replacements = new[] { new Fragile(2), refusing, new Fragile(4) };
        try
        {
            if (kind == "order by, two keys")
                refusing.ThrowOnAddAfter(1);
            else
                refusing.ThrowOnNextAdd();
            using var reported = ExpectRefusals(refusing);
            var thrown = Caught(() => source.Reset(replacements));
            AssertRefusalsReported(reported, refusing.Refusals, 1, thrown, "the reset");
            CollectionAssert.AreEqual(rankKind == "order by" ? new[] { 2, 4, 9 } : new[] { 2, 9, 4 }, Ranks(rankKind, query), "the query did not finish the reset");
            replacements[2].Rank = 6;
            CollectionAssert.AreEqual(rankKind == "order by" ? new[] { 2, 6, 9 } : new[] { 2, 9, 6 }, Ranks(rankKind, query), "the query does not follow an element of the reset");
            source.Add(refusing);
            refusing.Rank = 1;
            CollectionAssert.AreEqual(rankKind == "order by" ? new[] { 1, 1, 2, 6 } : new[] { 2, 1, 6, 1 }, Ranks(rankKind, query), "the query does not follow the element which refused its handler once it arrived again");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
        for (var i = 0; i < replacements.Length; ++i)
            Assert.AreEqual(0, replacements[i].HandlerCount, $"something kept a handler on element {i} once the query was disposed of");
    }
}
