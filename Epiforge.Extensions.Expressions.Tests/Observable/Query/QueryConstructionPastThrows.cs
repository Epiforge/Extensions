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

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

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
                    throw new FragileAdditionException();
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
            Assert.ThrowsExactly<FragileAdditionException>(() => Query(kind, sourceQuery), "building the query did not throw, so this row does not try what it is for");
            for (var i = 0; i < elements.Length; ++i)
                Assert.AreEqual(0, elements[i].HandlerCount, $"the query whose building threw kept a handler on element {i}");
            var query = Query(kind, sourceQuery);
            try
            {
                CollectionAssert.AreEqual(kind == "order by" ? new[] { 3, 5, 7 } : new[] { 5, 3, 7 }, Ranks(kind, query), "the query built again does not hold what its source does");
                elements[0].Rank = 1;
                CollectionAssert.AreEqual(new[] { 1, 3, 7 }, Ranks(kind, query), "the query built again does not follow an element");
            }
            finally
            {
                query.Dispose();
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
            var thrown = Caught(change switch
            {
                "add" => () => source.Add(arriving),
                "replace" => () => source[1] = arriving,
                _ => () => source.AddRange(new[] { arriving, after })
            });
            Assert.IsInstanceOfType<FragileAdditionException>(thrown, $"the change did not throw what the element's accessor threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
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
            var thrown = Caught(() => source.Reset(replacements));
            Assert.IsInstanceOfType<FragileAdditionException>(thrown, $"the reset did not throw what the element's accessor threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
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
