namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query holding an occurrence of an element which refused its handler follows what it can still hear of it, and announces as the other path does once the element is heard again
/// </summary>
[TestClass]
public class UnheardOccurrences
{
    /// <summary>
    /// A value every element's lambda reads, which announces each change of it, counts its handlers and can throw as the next one is removed
    /// </summary>
    public sealed class Gate :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int throwOnRemove;
        int value;

        public int HandlerCount =>
            Volatile.Read(ref handlers)?.GetInvocationList().Length ?? 0;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                    handlers -= value;
                if (Interlocked.Exchange(ref throwOnRemove, 0) != 0)
                    throw new GateRemovalException();
            }
        }

        /// <summary>
        /// Has the next removal of a handler throw <see cref="GateRemovalException"/> once the handler is removed
        /// </summary>
        public void ThrowOnNextRemove() =>
            Volatile.Write(ref throwOnRemove, 1);
    }

    public sealed class GateRemovalException :
        Exception
    {
        public GateRemovalException() :
            base("removing a handler from the gate throws")
        {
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
    /// A query, whether it observes its elements itself or builds an observation of each, holding an occurrence of an element which refused its handler as it arrived, follows a change of a value its lambda reads of something other than the element, as it cannot hear the element but can hear that, and holds what its source does
    /// </summary>
    [TestMethod]
    [DataRow(false, "where", true)]
    [DataRow(false, "select", true)]
    [DataRow(false, "order by", true)]
    [DataRow(false, "where", false)]
    [DataRow(false, "select", false)]
    [DataRow(false, "order by", false)]
    [DataRow(true, "where", true)]
    [DataRow(true, "select", true)]
    [DataRow(true, "order by", true)]
    [DataRow(true, "where", false)]
    [DataRow(true, "select", false)]
    [DataRow(true, "order by", false)]
    public void AQueryHoldingAnOccurrenceOfAnElementWhichRefusedItsHandlerFollowsAChangeOfWhatItsLambdaSharesWithTheOthers(bool observesElementsDirectly, string kind, bool anotherArrives)
    {
        var gate = new Gate { Value = 1 };
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(5), new QueryConstructionPastThrows.Fragile(2) });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(fragile => fragile.Rank + gate.Value > 4),
            "select" => (IDisposable)sourceQuery.ObserveSelect(fragile => fragile.Rank + gate.Value),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(fragile => (IComparable)(fragile.Rank * gate.Value))
        };
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<QueryConstructionPastThrows.Fragile>)query).Select(fragile => fragile.Rank)];
        List<int> Expected() =>
            kind switch
            {
                "where" => [.. source.Where(fragile => fragile.Rank + gate.Value > 4).Select(fragile => fragile.Rank)],
                "select" => [.. source.Select(fragile => fragile.Rank + gate.Value)],
                _ => [.. source.OrderBy(fragile => fragile.Rank * gate.Value).Select(fragile => fragile.Rank)]
            };
        var refusing = new QueryConstructionPastThrows.Fragile(3);
        try
        {
            refusing.ThrowOnNextAdd();
            var thrown = Caught(() => source.Add(refusing));
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(thrown, $"the arrival did not throw what the element's accessor threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
            if (anotherArrives)
                source.Add(new QueryConstructionPastThrows.Fragile(4));
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once the element refused its handler");
            gate.Value = kind == "order by" ? -1 : 4;
            CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow a change of what its lambda shares with the others for the occurrence of the element which refused its handler; it holds [{string.Join(",", Held())}]");
            gate.Value = kind == "order by" ? 2 : 0;
            CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow a second change of what its lambda shares with the others for the occurrence of the element which refused its handler; it holds [{string.Join(",", Held())}]");
            source.Remove(refusing);
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once the occurrence of the element which refused its handler left");
            gate.Value = kind == "order by" ? -3 : 5;
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not follow a change of what its lambda shares with the others once the occurrence of the element which refused its handler left");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
        Assert.AreEqual(0, gate.HandlerCount, "something kept a handler on what the lambda shares with the others, once the query was disposed of");
    }

    static string Describe(NotifyCollectionChangedEventArgs e) =>
        $"{e.Action} old@{e.OldStartingIndex}[{string.Join(",", e.OldItems?.Cast<object>().Select(Rank) ?? [])}] new@{e.NewStartingIndex}[{string.Join(",", e.NewItems?.Cast<object>().Select(Rank) ?? [])}]";

    static object? Rank(object item) =>
        item is QueryConstructionPastThrows.Fragile fragile ? fragile.Rank : item;

    static (List<string> Announced, List<int> Held, List<int> Expected) AnnounceAChangeOfAnElementHeardAgain(bool observesElementsDirectly, string kind, string history)
    {
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(5), new QueryConstructionPastThrows.Fragile(2) });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(fragile => fragile.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(fragile => fragile.Rank * 10),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(fragile => (IComparable)fragile.Rank)
        };
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<QueryConstructionPastThrows.Fragile>)query).Select(fragile => fragile.Rank)];
        List<int> Expected() =>
            kind switch
            {
                "where" => [.. source.Where(fragile => fragile.Rank > 3).Select(fragile => fragile.Rank)],
                "select" => [.. source.Select(fragile => fragile.Rank * 10)],
                _ => [.. source.Select(fragile => fragile.Rank).OrderBy(rank => rank)]
            };
        var refusing = new QueryConstructionPastThrows.Fragile(1);
        var announced = new List<string>();
        try
        {
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Insert(1, refusing)), "the first arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            if (history == "thrice")
            {
                refusing.ThrowOnNextAdd();
                Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Insert(0, refusing)), "the second arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            }
            var thrown = history == "range" ? Caught(() => source.InsertRange(3, new[] { new QueryConstructionPastThrows.Fragile(4), refusing })) : Caught(() => source.Add(refusing));
            Assert.IsNull(thrown, $"the arrival by which the element was heard again threw {thrown?.GetType().Name}: {thrown?.Message}");
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => announced.Add(Describe(e));
            refusing.Rank = 4;
            announced.Add("|");
            refusing.Rank = 0;
            return (announced, Held(), Expected());
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// A query building an observation of each occurrence, holding several occurrences of an element which refused its handler as one or two of them arrived and was heard again as another did, alone or within a range, announces a change of the element as one observing its elements itself does
    /// </summary>
    [TestMethod]
    [DataRow("where", "twice")]
    [DataRow("select", "twice")]
    [DataRow("order by", "twice")]
    [DataRow("where", "range")]
    [DataRow("select", "range")]
    [DataRow("order by", "range")]
    [DataRow("where", "thrice")]
    [DataRow("select", "thrice")]
    [DataRow("order by", "thrice")]
    public void AQueryHoldingOccurrencesOfAnElementHeardAgainAnnouncesAChangeOfItAsTheOtherPathDoes(string kind, string history)
    {
        var ordinary = AnnounceAChangeOfAnElementHeardAgain(false, kind, history);
        var direct = AnnounceAChangeOfAnElementHeardAgain(true, kind, history);
        CollectionAssert.AreEqual(direct.Expected, direct.Held, "the query observing its elements itself does not hold what its source does");
        CollectionAssert.AreEqual(ordinary.Expected, ordinary.Held, "the query building an observation of each occurrence does not hold what its source does");
        CollectionAssert.AreEqual(direct.Announced, ordinary.Announced, $"the paths announce the change of the element differently; building an observation of each occurrence: {string.Join("; ", ordinary.Announced)}; observing elements itself: {string.Join("; ", direct.Announced)}");
    }

    /// <summary>
    /// A projection building an observation of each occurrence, holding two occurrences of an element which refused its handler, which changed while unheard, takes what every occurrence evaluates to once the element is heard again even where letting go of what the occurrences heard throws, throws that once the change has been taken, and keeps no handler on the element or on what the lambda shares once disposed of
    /// </summary>
    [TestMethod]
    public void AProjectionWhoseOccurrencesHeldForARefusingElementThrowLettingGoAsItIsHeardAgainTakesEveryOccurrence()
    {
        var gate = new Gate { Value = 1 };
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(5) });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelect(fragile => fragile.Rank + gate.Value);
        List<int> Expected() =>
            [.. source.Select(fragile => fragile.Rank + gate.Value)];
        var refusing = new QueryConstructionPastThrows.Fragile(3);
        try
        {
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the first arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the second arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            refusing.Rank = 7;
            gate.ThrowOnNextRemove();
            var thrown = Caught(() => source.Add(refusing));
            Assert.IsInstanceOfType<GateRemovalException>(thrown, $"the arrival by which the element was heard again did not throw what letting go of what its occurrences heard threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
            CollectionAssert.AreEqual(Expected(), query.ToList(), $"the projection does not hold what its source does once the element was heard again; it holds [{string.Join(",", query)}]");
            refusing.Rank = 9;
            CollectionAssert.AreEqual(Expected(), query.ToList(), $"the projection does not follow every occurrence of the element once it was heard again; it holds [{string.Join(",", query)}]");
            gate.Value = 2;
            CollectionAssert.AreEqual(Expected(), query.ToList(), $"the projection does not follow a change of what its lambda shares once the element was heard again; it holds [{string.Join(",", query)}]");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the projection was disposed of");
        Assert.AreEqual(0, gate.HandlerCount, "something kept a handler on what the lambda shares with the others, once the projection was disposed of");
    }

    /// <summary>
    /// An ordering building an observation of each key, by one key or two, holding two occurrences of an element which refused its handler, which changed while unheard, takes what the element's keys evaluate to once the element is heard again even where letting go of what the first of its stand-ins heard throws, every key being given its observation before any stand-in is let go of, throws that once the change has been taken, and keeps no handler on the element or on what the key shares once disposed of
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOrderingWhoseKeyHeldForARefusingElementThrowsLettingGoAsItIsHeardAgainTakesTheElement(bool byTwoKeys)
    {
        var gate = new Gate { Value = 1 };
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(5) });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var query = byTwoKeys
            ? sourceQuery.ObserveOrderBy((fragile => (IComparable)(fragile.Rank * gate.Value), false), (fragile => (IComparable)(fragile.Rank + gate.Value), false))
            : sourceQuery.ObserveOrderBy(fragile => (IComparable)(fragile.Rank * gate.Value));
        List<int> Held() =>
            [.. query.Select(fragile => fragile.Rank)];
        List<int> Expected() =>
            [.. source.OrderBy(fragile => fragile.Rank * gate.Value).Select(fragile => fragile.Rank)];
        var refusing = new QueryConstructionPastThrows.Fragile(3);
        try
        {
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the first arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the second arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            refusing.Rank = 7;
            gate.ThrowOnNextRemove();
            var thrown = Caught(() => source.Add(refusing));
            Assert.IsInstanceOfType<GateRemovalException>(thrown, $"the arrival by which the element was heard again did not throw what letting go of what its stand-in heard threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
            CollectionAssert.AreEqual(Expected(), Held(), $"the ordering does not hold what its source does once the element was heard again; it holds [{string.Join(",", Held())}]");
            refusing.Rank = 9;
            CollectionAssert.AreEqual(Expected(), Held(), $"the ordering does not follow the element once it was heard again; it holds [{string.Join(",", Held())}]");
            gate.Value = -1;
            CollectionAssert.AreEqual(Expected(), Held(), $"the ordering does not follow a change of what its key shares once the element was heard again; it holds [{string.Join(",", Held())}]");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the ordering was disposed of");
        Assert.AreEqual(0, gate.HandlerCount, "something kept a handler on what the key shares with the others, once the ordering was disposed of");
    }

    static readonly ObservableRangeCollection<int> sharedValues = new();

    /// <summary>
    /// A value which counts how often it is read
    /// </summary>
    public sealed class CountedGate :
        INotifyPropertyChanged
    {
        int reads;
        int value;

        public int Reads =>
            Volatile.Read(ref reads);

        public int Value
        {
            get
            {
                Interlocked.Increment(ref reads);
                return value;
            }
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A query building an observation of each occurrence, holding an occurrence of an element which refused its handler, follows a change of the contents of a collection its lambda indexes by what it reads of the element, whether the collection is captured or a static field, and follows the index the element reads once that changed while it was unheard and something it hears was changed since
    /// </summary>
    [TestMethod]
    [DataRow("where", "captured")]
    [DataRow("select", "captured")]
    [DataRow("order by", "captured")]
    [DataRow("where", "static")]
    [DataRow("select", "static")]
    [DataRow("order by", "static")]
    [DataRow("where", "index replaced")]
    [DataRow("select", "index replaced")]
    [DataRow("order by", "index replaced")]
    public void AQueryHoldingAnOccurrenceOfAnElementWhichRefusedItsHandlerFollowsTheContentsOfACollectionItsLambdaIndexes(string kind, string collection)
    {
        var values = collection == "static" ? sharedValues : new ObservableRangeCollection<int>();
        values.Reset(new[] { 10, 20, 30 });
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(0) });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        IDisposable query = (kind, collection) switch
        {
            ("where", "static") => (IDisposable)sourceQuery.ObserveWhere(fragile => sharedValues[fragile.Rank] > 50),
            ("where", _) => (IDisposable)sourceQuery.ObserveWhere(fragile => values[fragile.Rank] > 50),
            ("select", "static") => (IDisposable)sourceQuery.ObserveSelect(fragile => sharedValues[fragile.Rank]),
            ("select", _) => (IDisposable)sourceQuery.ObserveSelect(fragile => values[fragile.Rank]),
            (_, "static") => (IDisposable)sourceQuery.ObserveOrderBy(fragile => (IComparable)sharedValues[fragile.Rank]),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(fragile => (IComparable)values[fragile.Rank])
        };
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<QueryConstructionPastThrows.Fragile>)query).Select(fragile => values[fragile.Rank])];
        List<int> Expected() =>
            kind switch
            {
                "where" => [.. source.Where(fragile => values[fragile.Rank] > 50).Select(fragile => values[fragile.Rank])],
                "select" => [.. source.Select(fragile => values[fragile.Rank])],
                _ => [.. source.Select(fragile => values[fragile.Rank]).Order()]
            };
        var refusing = new QueryConstructionPastThrows.Fragile(1);
        try
        {
            refusing.ThrowOnNextAdd();
            var thrown = Caught(() => source.Add(refusing));
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(thrown, $"the arrival did not throw what the element's accessor threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once the element refused its handler");
            if (collection == "index replaced")
            {
                refusing.Rank = 2;
                values[1] = 55;
                CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow the occurrence of the element which refused its handler once what it heard changed; it holds [{string.Join(",", Held())}]");
                values[2] = 77;
                CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow the contents at the index the element which refused its handler reads now; it holds [{string.Join(",", Held())}]");
            }
            else
            {
                values[1] = 99;
                CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow a change of the contents its lambda indexes for the occurrence of the element which refused its handler; it holds [{string.Join(",", Held())}]");
                values[0] = 77;
                CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow a change of the contents its lambda indexes for the other occurrence; it holds [{string.Join(",", Held())}]");
            }
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
    }

    /// <summary>
    /// A query building an observation of each occurrence, holding an occurrence of an element which refused its handler, reads what only a branch of its lambda the element does not take reads no more often than it does where the element was heard
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryHoldingAnOccurrenceOfAnElementWhichRefusedItsHandlerReadsABranchItDoesNotTakeNoMoreThanWereTheElementHeard(string kind)
    {
        (int Reads, List<int> Held, List<int> Expected) Run(bool refuses)
        {
            var gate = new CountedGate { Value = 1 };
            var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(0) });
            var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
            IDisposable query = kind switch
            {
                "where" => (IDisposable)sourceQuery.ObserveWhere(fragile => (fragile.Rank > 2 ? fragile.Rank + gate.Value : fragile.Rank) % 2 == 1),
                "select" => (IDisposable)sourceQuery.ObserveSelect(fragile => fragile.Rank > 2 ? fragile.Rank + gate.Value : fragile.Rank),
                _ => (IDisposable)sourceQuery.ObserveOrderBy(fragile => (IComparable)(fragile.Rank > 2 ? fragile.Rank * 10 + gate.Value : fragile.Rank * 10))
            };
            List<int> Ranks() =>
                kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<QueryConstructionPastThrows.Fragile>)query).Select(fragile => fragile.Rank)];
            var element = new QueryConstructionPastThrows.Fragile(1);
            try
            {
                if (refuses)
                {
                    element.ThrowOnNextAdd();
                    Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(element)), "the arrival did not throw what the element's accessor threw, so this row does not try what it is for");
                }
                else
                    source.Add(element);
                var before = gate.Reads;
                gate.Value = 2;
                gate.Value = 3;
                var reads = gate.Reads - before;
                return (reads, Ranks(), kind switch
                {
                    "where" => [.. source.Where(fragile => (fragile.Rank > 2 ? fragile.Rank + gate.Value : fragile.Rank) % 2 == 1).Select(fragile => fragile.Rank)],
                    "select" => [.. source.Select(fragile => fragile.Rank > 2 ? fragile.Rank + gate.Value : fragile.Rank)],
                    _ => [.. source.Select(fragile => fragile.Rank).Order()]
                });
            }
            finally
            {
                query.Dispose();
                sourceQuery.Dispose();
            }
        }
        var heard = Run(false);
        var refused = Run(true);
        CollectionAssert.AreEqual(refused.Expected, refused.Held, "the query does not hold what its source does where the element refused its handler");
        Assert.IsTrue(refused.Reads <= heard.Reads, $"what only a branch the element does not take reads was read {refused.Reads} times where the element refused its handler, more than the {heard.Reads} where it was heard");
    }

    /// <summary>
    /// An element which can refuse the next handler added, links to another, and yields a value for a key it is given
    /// </summary>
    public sealed class RefusingLinked(int a) :
        INotifyPropertyChanged
    {
        int a = a;
        RefusingLinked? child;
        PropertyChangedEventHandler? handlers;
        int handlerCount;
        int throwOnAdd;

        public int A
        {
            get => a;
            set
            {
                a = value;
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(A)));
            }
        }

        public RefusingLinked? Child
        {
            get => child;
            set
            {
                child = value;
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Child)));
            }
        }

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref throwOnAdd, 0) != 0 || RefusesEvery)
                    throw new QueryConstructionPastThrows.FragileAdditionException();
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

        /// <summary>
        /// Gets or sets whether every handler added is refused
        /// </summary>
        public bool RefusesEvery { get; set; }

        public int Lookup(int key) =>
            a * 100 - key * a * a;

        public void ThrowOnNextAdd() =>
            Volatile.Write(ref throwOnAdd, 1);
    }

    /// <summary>
    /// A query building an observation of each occurrence, holding an occurrence of an element which refused its handler, follows a change of what its lambda reads beyond the element, through an object the element links to or as what it gives a method of the element
    /// </summary>
    [TestMethod]
    [DataRow("where", "through a link")]
    [DataRow("select", "through a link")]
    [DataRow("order by", "through a link")]
    [DataRow("where", "as an argument")]
    [DataRow("select", "as an argument")]
    [DataRow("order by", "as an argument")]
    public void AQueryHoldingAnOccurrenceOfAnElementWhichRefusedItsHandlerFollowsWhatItsLambdaReadsBeyondTheElement(string kind, string reach)
    {
        var gate = new Gate { Value = 1 };
        var linked = new RefusingLinked(2);
        var source = new ObservableRangeCollection<RefusingLinked>(new[] { new RefusingLinked(4) });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        Func<RefusingLinked, int> value = reach == "through a link" ? element => element.Child != null ? element.Child.A : element.A : element => element.Lookup(gate.Value) + element.A;
        IDisposable query = (kind, reach) switch
        {
            ("where", "through a link") => (IDisposable)sourceQuery.ObserveWhere(element => (element.Child != null ? element.Child.A : element.A) > 5),
            ("where", _) => (IDisposable)sourceQuery.ObserveWhere(element => element.Lookup(gate.Value) + element.A > 50),
            ("select", "through a link") => (IDisposable)sourceQuery.ObserveSelect(element => element.Child != null ? element.Child.A : element.A),
            ("select", _) => (IDisposable)sourceQuery.ObserveSelect(element => element.Lookup(gate.Value) + element.A),
            (_, "through a link") => (IDisposable)sourceQuery.ObserveOrderBy(element => (IComparable)(element.Child != null ? element.Child.A : element.A)),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(element => (IComparable)(element.Lookup(gate.Value) + element.A))
        };
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<RefusingLinked>)query).Select(value)];
        List<int> Expected() =>
            kind switch
            {
                "where" => [.. source.Select(value).Where(held => held > (reach == "through a link" ? 5 : 50))],
                "select" => [.. source.Select(value)],
                _ => [.. source.Select(value).Order()]
            };
        var refusing = new RefusingLinked(1) { Child = reach == "through a link" ? linked : null };
        try
        {
            refusing.ThrowOnNextAdd();
            var thrown = Caught(() => source.Add(refusing));
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(thrown, $"the arrival did not throw what the element's accessor threw, so this row does not try what it is for; it threw {thrown?.GetType().Name ?? "nothing"}");
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once the element refused its handler");
            if (reach == "through a link")
                linked.A = 7;
            else
                gate.Value = kind == "order by" ? 20 : 90;
            CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow a change of what its lambda reads beyond the element which refused its handler; it holds [{string.Join(",", Held())}]");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, refusing.HandlerCount, "something kept a handler on the element which refused one, once the query was disposed of");
        Assert.AreEqual(0, linked.HandlerCount, "something kept a handler on the element linked to, once the query was disposed of");
    }

    /// <summary>
    /// A query building an observation of each occurrence, holding an occurrence of an element which refused its handler, takes a change of what it hears for the element where the element has come to link, unheard, to an object which refuses every handler, throwing nothing but what that refusal could
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryHoldingAnOccurrenceOfAnElementWhichRefusedItsHandlerTakesAChangeItHearsThoughFollowingWhatTheElementReadsNowThrows(string kind)
    {
        var gate = new Gate { Value = 1 };
        var source = new ObservableRangeCollection<RefusingLinked>(new[] { new RefusingLinked(0) { Child = new RefusingLinked(4) } });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(element => element.Child!.A + gate.Value > 10),
            "select" => (IDisposable)sourceQuery.ObserveSelect(element => element.Child!.A + gate.Value),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(element => (IComparable)(element.Child!.A + gate.Value))
        };
        int Value(RefusingLinked element) =>
            element.Child!.A + gate.Value;
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<RefusingLinked>)query).Select(Value)];
        List<int> Expected() =>
            kind switch
            {
                "where" => [.. source.Select(Value).Where(held => held > 10)],
                "select" => [.. source.Select(Value)],
                _ => [.. source.Select(Value).Order()]
            };
        var refusing = new RefusingLinked(0) { Child = new RefusingLinked(1) };
        try
        {
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            CollectionAssert.AreEqual(Expected(), Held(), "the query does not hold what its source does once the element refused its handler");
            refusing.Child = new RefusingLinked(10) { RefusesEvery = true };
            var thrown = Caught(() => gate.Value = 5);
            Assert.IsTrue(thrown is null or QueryConstructionPastThrows.FragileAdditionException, $"the change threw something other than what following what the element now links to could throw: {thrown?.GetType().Name}: {thrown?.Message}");
            CollectionAssert.AreEqual(Expected(), Held(), $"the query does not take the change it heard for the element whose link refuses a handler; it holds [{string.Join(",", Held())}]");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// A query building an observation of each occurrence, holding an occurrence of an element which refused its handler and changed while unheard, holds what the element reads now once it is refused again as another occurrence of it arrives
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryHoldingAnOccurrenceOfAnElementWhichRefusedItsHandlerHoldsWhatItReadsNowOnceItIsRefusedAgain(string kind)
    {
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { new QueryConstructionPastThrows.Fragile(5) });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(fragile => fragile.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(fragile => fragile.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(fragile => (IComparable)fragile.Rank)
        };
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<QueryConstructionPastThrows.Fragile>)query).Select(fragile => fragile.Rank)];
        List<int> Expected() =>
            kind switch
            {
                "where" => [.. source.Select(fragile => fragile.Rank).Where(rank => rank > 3)],
                "select" => [.. source.Select(fragile => fragile.Rank)],
                _ => [.. source.Select(fragile => fragile.Rank).Order()]
            };
        var refusing = new QueryConstructionPastThrows.Fragile(1);
        try
        {
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the first arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            refusing.Rank = 9;
            refusing.ThrowOnNextAdd();
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the second arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            CollectionAssert.AreEqual(Expected(), Held(), $"the query does not hold what the element reads now once it was refused again; it holds [{string.Join(",", Held())}]");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// A query building an observation of each occurrence, holding an occurrence of an element which refuses every handler, follows what it shares with the others while keeping no handler on the element, and throws nothing for it
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryHoldingAnOccurrenceOfAnElementWhichRefusesEveryHandlerFollowsWhatItSharesWithoutHearingTheElement(string kind)
    {
        var gate = new Gate { Value = 1 };
        var source = new ObservableRangeCollection<RefusingLinked>(new[] { new RefusingLinked(2) });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(element => element.A * gate.Value > 5),
            "select" => (IDisposable)sourceQuery.ObserveSelect(element => element.A * gate.Value),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(element => (IComparable)(element.A * gate.Value))
        };
        int Value(RefusingLinked element) =>
            element.A * gate.Value;
        List<int> Held() =>
            kind == "select" ? [.. (IEnumerable<int>)query] : [.. ((IEnumerable<RefusingLinked>)query).Select(Value)];
        List<int> Expected() =>
            kind switch
            {
                "where" => [.. source.Select(Value).Where(held => held > 5)],
                "select" => [.. source.Select(Value)],
                _ => [.. source.Select(Value).Order()]
            };
        var refusing = new RefusingLinked(3) { RefusesEvery = true };
        try
        {
            Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the arrival did not throw what the element's accessor threw, so this row does not try what it is for");
            foreach (var value in new[] { -1, 3 })
            {
                var thrown = Caught(() => gate.Value = value);
                Assert.IsNull(thrown, $"changing what the lambda shares threw {thrown?.GetType().Name}: {thrown?.Message}");
                Assert.AreEqual(0, refusing.HandlerCount, "the query holds a handler on the element which refuses every one");
                CollectionAssert.AreEqual(Expected(), Held(), $"the query does not follow what its lambda shares for the element which refuses every handler; it holds [{string.Join(",", Held())}]");
            }
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }

    /// <summary>
    /// A projection building an observation of each occurrence, holding an occurrence of an element which refused its handler, whose selector decides by a long chain of conditions each reading what it shares, takes the element's arrival in a bounded time
    /// </summary>
    [TestMethod]
    [Timeout(30000)]
    public void AProjectionHoldingAnOccurrenceOfAnElementWhichRefusedItsHandlerTakesItsArrivalPastALongChainOfConditions()
    {
        var gate = new Gate { Value = 1 };
        var element = Expression.Parameter(typeof(RefusingLinked), "element");
        Expression<Func<int>> readGate = () => gate.Value;
        var gateValue = readGate.Body;
        Expression chain = Expression.GreaterThan(Expression.Property(element, nameof(RefusingLinked.A)), Expression.Constant(0));
        for (var i = 0; i < 40; ++i)
            chain = Expression.AndAlso(chain, Expression.GreaterThan(gateValue, Expression.Constant(-i)));
        var selector = Expression.Lambda<Func<RefusingLinked, int>>(Expression.Condition(chain, Expression.Property(element, nameof(RefusingLinked.A)), Expression.Constant(-1)), element);
        var source = new ObservableRangeCollection<RefusingLinked>(new[] { new RefusingLinked(4) });
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(selector);
        var refusing = new RefusingLinked(7);
        refusing.ThrowOnNextAdd();
        Assert.IsInstanceOfType<QueryConstructionPastThrows.FragileAdditionException>(Caught(() => source.Add(refusing)), "the arrival did not throw what the element's accessor threw, so this row does not try what it is for");
        gate.Value = -1;
        CollectionAssert.AreEqual(new[] { -1, -1 }, query.ToList(), "the projection does not follow what its selector shares for the element which refused its handler");
    }
}
