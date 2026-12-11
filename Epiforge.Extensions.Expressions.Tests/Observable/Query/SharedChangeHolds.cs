namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose predicate compares a member of its element with a value it shares, given a change of that value, while other threads change its elements, its source and the value, and while handlers and getters change them on the same thread, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class SharedChangeHolds
{
    /// <summary>
    /// An element which announces every change, counts how many reads of its rank are under way at once, and can do something once as its rank is next read, having read the rank it will yield
    /// </summary>
    public sealed class Paced(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int inside;
        int mostInside;
        Action? onRankRead;
        int rank = rank;
        int reads;
        readonly object tally = new();

        public string Label { get; } = label;

        public int MostInside
        {
            get
            {
                lock (tally)
                    return mostInside;
            }
        }

        public int Rank
        {
            get
            {
                lock (tally)
                    if (++inside > mostInside)
                        mostInside = inside;
                try
                {
                    var value = Volatile.Read(ref rank);
                    Interlocked.Increment(ref reads);
                    if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                        reading();
                    return value;
                }
                finally
                {
                    lock (tally)
                        --inside;
                }
            }
            set
            {
                Volatile.Write(ref rank, value);
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int Reads =>
            Volatile.Read(ref reads);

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
            }
        }

        /// <summary>
        /// Has the next read of <see cref="Rank"/> do the specified thing before yielding the rank it read
        /// </summary>
        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A read of an element's rank held until the row lets it go, with when it began and whether it has gone on
    /// </summary>
    sealed class HeldRead :
        IDisposable
    {
        public HeldRead(Paced paced) =>
            paced.OnNextRankRead(() =>
            {
                Entered.Set();
                Released.Wait(patience);
                Volatile.Write(ref wentOn, 1);
            });

        int wentOn;

        public bool WentOn =>
            Volatile.Read(ref wentOn) != 0;

        public ManualResetEventSlim Entered { get; } = new();

        public ManualResetEventSlim Released { get; } = new();

        public void Dispose()
        {
            Released.Set();
            Entered.Dispose();
        }

        public void AwaitEntered(string what) =>
            Assert.IsTrue(Entered.Wait(patience), $"{what} never read the rank it was to be held at");
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(20);

    static void AssertHoldsWhatItsSourceDoes(IEnumerable<Paced> source, IEnumerable<Paced> query, ElementChangeClaims.Claimed shared) =>
        CollectionAssert.AreEqual(source.Where(paced => paced.Rank > shared.Rank).ToList(), query.ToList(), "the filter does not hold what its source does");

    static void AssertReturnsWhileHeld(Task changing, HeldRead held, string what)
    {
        Assert.IsTrue(changing.Wait(patience), $"{what} did not return while another thread was evaluating");
        Assert.IsFalse(held.WentOn, $"{what} returned only once the held read had gone on");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherThreadsChangeOfAPlaceASharedChangeIsEvaluatingIsNotEvaluatedAtOnceReturnsAtOnceAndIsEvaluatedAfterward(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Paced("a", 5);
        var p = new Paced("p", 5);
        var b = new Paced("b", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { a, p, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Task sharing;
        using (var held = new HeldRead(p))
        {
            sharing = Task.Run(() => shared.Rank = 6);
            held.AwaitEntered("the shared change");
            AssertReturnsWhileHeld(Task.Run(() => p.Rank = 10), held, "the change of the place");
            Assert.AreEqual(1, p.MostInside, "the place was evaluated by two threads at once");
        }
        Assert.IsTrue(sharing.Wait(patience), "the shared change did not end");
        Assert.AreEqual(1, p.MostInside, "the place was evaluated by two threads at once");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ASharedChangeOfAPlaceAnotherThreadIsEvaluatingIsNotEvaluatedAtOnceReturnsAtOnceAndIsEvaluatedAfterward(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Paced("a", 10);
        var p = new Paced("p", 5);
        var b = new Paced("b", 10);
        var source = new ObservableRangeCollection<Paced>(new[] { a, p, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Task changing;
        using (var held = new HeldRead(p))
        {
            changing = Task.Run(() => p.Rank = 7);
            held.AwaitEntered("the change of the place");
            AssertReturnsWhileHeld(Task.Run(() => shared.Rank = 8), held, "the shared change");
            Assert.AreEqual(1, p.MostInside, "the place was evaluated by two threads at once");
        }
        Assert.IsTrue(changing.Wait(patience), "the change of the place did not end");
        Assert.AreEqual(1, p.MostInside, "the place was evaluated by two threads at once");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherThreadsChangeOfAPlaceASharedChangeMovedAndHasYetToCommitReturnsAtOnceAndIsEvaluatedAfterward(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var p = new Paced("p", 5);
        var q = new Paced("q", 10);
        var source = new ObservableRangeCollection<Paced>(new[] { p, q });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Task sharing;
        using (var held = new HeldRead(q))
        {
            sharing = Task.Run(() => shared.Rank = 6);
            held.AwaitEntered("the shared change");
            AssertReturnsWhileHeld(Task.Run(() => p.Rank = 10), held, "the change of the place");
        }
        Assert.IsTrue(sharing.Wait(patience), "the shared change did not end");
        Assert.AreEqual(1, p.MostInside, "the place was evaluated by two threads at once");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherThreadsSharedChangeWhileASharedChangeEvaluatesReturnsAtOnceAndIsTakenAfterward(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var p = new Paced("p", 5);
        var q = new Paced("q", 5);
        var r = new Paced("r", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { p, q, r });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Task sharing;
        using (var held = new HeldRead(q))
        {
            sharing = Task.Run(() => shared.Rank = 4);
            held.AwaitEntered("the first shared change");
            AssertReturnsWhileHeld(Task.Run(() => shared.Rank = 6), held, "the second shared change");
        }
        Assert.IsTrue(sharing.Wait(patience), "the first shared change did not end");
        Assert.AreEqual(1, q.MostInside, "the place was evaluated by two threads at once");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherThreadsRemovalAndAdditionWhileASharedChangeEvaluatesAreTakenAndALeftPlaceIsNotEvaluated(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var q = new Paced("q", 5);
        var p = new Paced("p", 5);
        var r = new Paced("r", 10);
        var source = new ObservableRangeCollection<Paced>(new[] { q, p });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Task sharing;
        int readsOfLeft;
        using (var held = new HeldRead(q))
        {
            sharing = Task.Run(() => shared.Rank = 6);
            held.AwaitEntered("the shared change");
            AssertReturnsWhileHeld(Task.Run(() =>
            {
                source.Remove(p);
                source.Add(r);
            }), held, "the removal and addition");
            readsOfLeft = p.Reads;
        }
        Assert.IsTrue(sharing.Wait(patience), "the shared change did not end");
        Assert.AreEqual(readsOfLeft, p.Reads, "the filter evaluated its predicate for an element which had left");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DisposalWhileASharedChangeEvaluatesReturnsAtOnceAndNothingIsAnnouncedAfterIt(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var q = new Paced("q", 5);
        var p = new Paced("p", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { q, p });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var disposed = 0;
        var announcedAfter = 0;
        query.CollectionChanged += (_, _) =>
        {
            if (Volatile.Read(ref disposed) != 0)
                Interlocked.Increment(ref announcedAfter);
        };
        Task sharing;
        int readsOfLater;
        using (var held = new HeldRead(q))
        {
            sharing = Task.Run(() => shared.Rank = 6);
            held.AwaitEntered("the shared change");
            AssertReturnsWhileHeld(Task.Run(() =>
            {
                query.Dispose();
                Volatile.Write(ref disposed, 1);
            }), held, "the disposal");
            readsOfLater = p.Reads;
        }
        Assert.IsTrue(sharing.Wait(patience), "the shared change did not end");
        Assert.AreEqual(0, Volatile.Read(ref announcedAfter), "the filter announced a change after it was disposed");
        Assert.AreEqual(readsOfLater, p.Reads, "the filter evaluated its predicate after it was disposed");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHandlersChangeOfAWaitingPlaceAsAChangeAnotherThreadLeftIsTakenIsTaken(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Paced("a", 5);
        var p = new Paced("p", 10);
        var q = new Paced("q", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { a, p, q });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems && oldItems.Contains(p))
                q.Rank = 20;
        };
        Task sharing;
        using (var held = new HeldRead(p))
        {
            sharing = Task.Run(() => shared.Rank = 6);
            held.AwaitEntered("the shared change");
            AssertReturnsWhileHeld(Task.Run(() => p.Rank = 1), held, "the change of the place");
        }
        Assert.IsTrue(sharing.Wait(patience), "the shared change did not end");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherThreadsChangeOfAPlaceAsItIsCommittedAndBeforeItIsLetGoIsEvaluatedAfterward(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Paced("a", 5);
        var p = new Paced("p", 5);
        var b = new Paced("b", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { a, p, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var changed = 0;
        var heldAsChanged = 0;
        Task? changing = null;
        void ChangeOnAnotherThread()
        {
            if (Interlocked.Exchange(ref changed, 1) == 0)
                changing = Task.Run(() => p.Rank = 10);
        }
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems && oldItems.Contains(p))
                ChangeOnAnotherThread();
        };
        var seam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("CommittedByHold", BindingFlags.Static | BindingFlags.NonPublic)!;
        seam.SetValue(null, new Action<object?>(element =>
        {
            if (ReferenceEquals(element, p))
            {
                Volatile.Write(ref heldAsChanged, 1);
                ChangeOnAnotherThread();
                Assert.IsTrue(changing!.Wait(patience), "the change of the place did not return while the place was held");
            }
        }));
        try
        {
            Assert.IsTrue(Task.Run(() => shared.Rank = 6).Wait(patience), "the shared change did not end");
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.AreEqual(1, Volatile.Read(ref changed), "the place was never changed");
        Assert.AreEqual(observesElementsDirectly ? 1 : 0, Volatile.Read(ref heldAsChanged), "the place was not changed between its commit and its letting go");
        Assert.IsTrue(changing!.Wait(patience), "the change of the place did not end");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    /// <summary>
    /// Another thread's change of a place between its commit and its letting go, where a handler of the place's announcement throws, still has the place evaluated again and let go, so that the change and every change of it after are taken
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherThreadsChangeOfAPlaceAsItIsCommittedWhereAHandlerOfItsAnnouncementThrowsIsEvaluatedAfterwardAndLetGo(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Paced("a", 5);
        var p = new Paced("p", 5);
        var b = new Paced("b", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { a, p, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var changed = 0;
        var heldAsChanged = 0;
        var thrown = 0;
        Task? changing = null;
        void ChangeOnAnotherThread()
        {
            if (Interlocked.Exchange(ref changed, 1) == 0)
                changing = Task.Run(() => p.Rank = 10);
        }
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems && oldItems.Contains(p) && Interlocked.Exchange(ref thrown, 1) == 0)
            {
                ChangeOnAnotherThread();
                throw new InvalidOperationException("thrown by a handler of the place's announcement");
            }
        };
        var seam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("CommittedByHold", BindingFlags.Static | BindingFlags.NonPublic)!;
        seam.SetValue(null, new Action<object?>(element =>
        {
            if (ReferenceEquals(element, p))
            {
                Volatile.Write(ref heldAsChanged, 1);
                ChangeOnAnotherThread();
                Assert.IsTrue(changing!.Wait(patience), "the change of the place did not return while the place was held");
            }
        }));
        try
        {
            var sharing = Task.Run(() => shared.Rank = 6);
            Assert.IsTrue(((IAsyncResult)sharing).AsyncWaitHandle.WaitOne(patience), "the shared change did not end");
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.AreEqual(1, Volatile.Read(ref thrown), "the handler never threw");
        Assert.AreEqual(observesElementsDirectly ? 1 : 0, Volatile.Read(ref heldAsChanged), "the place was not changed between its commit and its letting go");
        Assert.IsTrue(changing!.Wait(patience), "the change of the place did not end");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
        Assert.IsTrue(Task.Run(() => p.Rank = 1).Wait(patience), "a later change of the place did not end");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
        Assert.IsTrue(Task.Run(() => p.Rank = 20).Wait(patience), "a later change of the place did not end");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    /// <summary>
    /// Another thread's change of a place between its commit and its letting go, where a handler of the place's announcement changes it again on its own thread, is announced in a sequence a list rebuilt from it follows to what the filter holds
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherThreadsChangeOfAPlaceAsItIsCommittedWhereAHandlerOfItsAnnouncementChangesItAgainIsAnnouncedConsistently(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Paced("a", 5);
        var p = new Paced("p", 5);
        var b = new Paced("b", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { a, p, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var rebuilt = query.ToList();
        var changed = 0;
        var handled = 0;
        Task? changing = null;
        void ChangeOnAnotherThread()
        {
            if (Interlocked.Exchange(ref changed, 1) == 0)
                changing = Task.Run(() => p.Rank = 10);
        }
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Remove)
                rebuilt.RemoveAt(e.OldStartingIndex);
            else if (e.Action == NotifyCollectionChangedAction.Add)
                rebuilt.Insert(e.NewStartingIndex, (Paced)e.NewItems![0]!);
            if (e.OldItems is { } oldItems && oldItems.Contains(p) && Interlocked.Exchange(ref handled, 1) == 0)
            {
                ChangeOnAnotherThread();
                p.Rank = 20;
            }
        };
        var seam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("CommittedByHold", BindingFlags.Static | BindingFlags.NonPublic)!;
        seam.SetValue(null, new Action<object?>(element =>
        {
            if (ReferenceEquals(element, p))
            {
                ChangeOnAnotherThread();
                Assert.IsTrue(changing!.Wait(patience), "the change of the place did not return while the place was held");
            }
        }));
        try
        {
            Assert.IsTrue(Task.Run(() => shared.Rank = 6).Wait(patience), "the shared change did not end");
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.IsTrue(changing!.Wait(patience), "the change of the place did not end");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
        CollectionAssert.AreEqual(query.ToList(), rebuilt, "a list rebuilt from what the filter announced does not hold what the filter does");
    }

    /// <summary>
    /// Something which throws as a place committed by its hold is about to be let go, after another thread asked for the place, still has the place evaluated again and let go
    /// </summary>
    [TestMethod]
    public void APlaceCommittedByItsHoldWhereSomethingThrowsBeforeItIsLetGoIsEvaluatedAfterwardAndLetGo()
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Paced("a", 5);
        var p = new Paced("p", 5);
        var b = new Paced("b", 5);
        var source = new ObservableRangeCollection<Paced>(new[] { a, p, b });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, true);
        var thrown = 0;
        var seam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("CommittedByHold", BindingFlags.Static | BindingFlags.NonPublic)!;
        seam.SetValue(null, new Action<object?>(element =>
        {
            if (ReferenceEquals(element, p) && Interlocked.Exchange(ref thrown, 1) == 0)
            {
                Assert.IsTrue(Task.Run(() => p.Rank = 10).Wait(patience), "the change of the place did not return while the place was held");
                throw new InvalidOperationException("thrown before the place was let go");
            }
        }));
        try
        {
            var sharing = Task.Run(() => shared.Rank = 6);
            Assert.IsTrue(((IAsyncResult)sharing).AsyncWaitHandle.WaitOne(patience), "the shared change did not end");
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.AreEqual(1, Volatile.Read(ref thrown), "nothing threw before the place was let go");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
        Assert.IsTrue(Task.Run(() => p.Rank = 1).Wait(patience), "a later change of the place did not end");
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true, 20)]
    [DataRow(false, 20)]
    [DataRow(true, 70)]
    [DataRow(false, 70)]
    public void SharedFlipsOnOneThreadAndChangesOfPlacesOnAnotherLoseNothing(bool observesElementsDirectly, int count)
    {
        var shared = new ElementChangeClaims.Claimed(-4);
        var elements = Enumerable.Range(0, count).Select(i => new Paced($"e{i}", i)).ToArray();
        var source = new ObservableRangeCollection<Paced>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var random = new Random(count);
        using var start = new Barrier(2);
        for (var round = 0; round < 1000; ++round)
        {
            var element = elements[random.Next(count)];
            var rank = random.Next(2) == 0 ? -10 : count + 10;
            var delay = random.NextDouble() * count;
            var flipping = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                shared.Rank = shared.Rank < 0 ? count : -4;
            });
            var changing = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (waited.Elapsed.Ticks / 10.0 < delay)
                    Thread.SpinWait(4);
                element.Rank = rank;
            });
            Assert.IsTrue(Task.WaitAll([flipping, changing], patience), $"the threads of round {round} did not end");
            AssertHoldsWhatItsSourceDoes(source, query, shared);
        }
    }

    static string Announcements(bool observesElementsDirectly, (string Label, int Rank)[] start, Func<ElementChangeClaims.Claimed, Expression<Func<Paced, bool>>> predicate, int from, int to, Action<ObservableRangeCollection<Paced>>? rearrange = null, Action<string, Dictionary<string, Paced>, ElementChangeClaims.Claimed>? onAnnounced = null, Action<Dictionary<string, Paced>, ElementChangeClaims.Claimed>? beforeChange = null, Action<ObservableRangeCollection<Paced>, Dictionary<string, Paced>, ElementChangeClaims.Claimed>? beforeChangeOfSource = null)
    {
        var shared = new ElementChangeClaims.Claimed(from);
        var byLabel = new Dictionary<string, Paced>();
        var source = new ObservableRangeCollection<Paced>(start.Select(element => byLabel.TryGetValue(element.Label, out var known) ? known : byLabel[element.Label] = new Paced(element.Label, element.Rank)).ToList());
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(predicate(shared));
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        rearrange?.Invoke(source);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems)
                foreach (Paced paced in oldItems)
                {
                    log.Add($"-{paced.Label}@{e.OldStartingIndex}");
                    onAnnounced?.Invoke($"-{paced.Label}", byLabel, shared);
                }
            if (e.NewItems is { } newItems)
                foreach (Paced paced in newItems)
                {
                    log.Add($"+{paced.Label}@{e.NewStartingIndex}");
                    onAnnounced?.Invoke($"+{paced.Label}", byLabel, shared);
                }
        };
        beforeChange?.Invoke(byLabel, shared);
        beforeChangeOfSource?.Invoke(source, byLabel, shared);
        shared.Rank = to;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(paced => paced.Label)));
        return string.Join(" ", log);
    }

    static string AnnouncementsOfSeveral(bool observesElementsDirectly, (string Label, int Rank)[] start, int from, int[] tos, Action<string, Dictionary<string, Paced>, ElementChangeClaims.Claimed>? onAnnounced = null, Action<int, ObservableRangeCollection<Paced>, Dictionary<string, Paced>, ElementChangeClaims.Claimed>? beforeEach = null)
    {
        var shared = new ElementChangeClaims.Claimed(from);
        var byLabel = new Dictionary<string, Paced>();
        var source = new ObservableRangeCollection<Paced>(start.Select(element => byLabel.TryGetValue(element.Label, out var known) ? known : byLabel[element.Label] = new Paced(element.Label, element.Rank)).ToList());
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems)
                foreach (Paced paced in oldItems)
                {
                    log.Add($"-{paced.Label}@{e.OldStartingIndex}");
                    onAnnounced?.Invoke($"-{paced.Label}", byLabel, shared);
                }
            if (e.NewItems is { } newItems)
                foreach (Paced paced in newItems)
                {
                    log.Add($"+{paced.Label}@{e.NewStartingIndex}");
                    onAnnounced?.Invoke($"+{paced.Label}", byLabel, shared);
                }
        };
        for (var i = 0; i < tos.Length; ++i)
        {
            beforeEach?.Invoke(i, source, byLabel, shared);
            try
            {
                shared.Rank = tos[i];
            }
            catch (Exception)
            {
                log.Add("threw");
            }
            log.Add(query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(paced => paced.Label)));
        }
        return string.Join(" ", log);
    }

    static long AllocatedPerSharedChange(bool observesElementsDirectly, bool flips)
    {
        var shared = new ElementChangeClaims.Claimed(-4);
        var source = new ObservableRangeCollection<Paced>(Enumerable.Range(0, 200).Select(i => new Paced($"e{i}", i)).ToList());
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        void Change() =>
            shared.Rank = flips ? shared.Rank < 0 ? 1000 : -4 : shared.Rank ^ 2;
        for (var i = 0; i < 100; ++i)
            Change();
        const int changes = 1000;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < changes; ++i)
            Change();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / changes;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASharedValueChangeAllocatesNoMoreObservingItsElementsItselfThanBuildingAnObservationOfEach(bool flips)
    {
        var ordinary = AllocatedPerSharedChange(false, flips);
        var direct = AllocatedPerSharedChange(true, flips);
        Assert.IsTrue(direct <= ordinary, $"observing its elements itself, a change of the shared value allocated {direct} B, where building an observation of each allocated {ordinary} B");
    }

    [TestMethod]
    [DataRow("-e0")]
    [DataRow("-e40")]
    public void AHandlersChangeOfTheSharedValueAsItIsCommittedAndTheChangesAfterItAreAnnouncedAsAFilterObservingEachElementAnnouncesThem(string at) =>
        AssertAnnouncedAlike(direct => AnnouncementsOfSeveral(direct, Ranked(70), -4, [1000, -4, 30, 1000], Once(at, (_, shared) => shared.Rank = 30)));

    [TestMethod]
    [DataRow("-e0")]
    [DataRow("-e40")]
    public void TheChangesOfTheSharedValueAfterOneAHandlerThrewInAreAnnouncedAsAFilterObservingEachElementAnnouncesThem(string at) =>
        AssertAnnouncedAlike(direct => AnnouncementsOfSeveral(direct, Ranked(70), -4, [1000, -4, 30, 1000], Once(at, (_, _) => throw new InvalidOperationException("thrown by a handler"))));

    [TestMethod]
    [DataRow(-4, 1000)]
    [DataRow(-4, -2)]
    public void AGettersChangeAsTheSharedValueChangesAfterTheSourceChangedIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int from, int to) =>
        AssertAnnouncedAlike(direct => AnnouncementsOfSeveral(direct, Ranked(70), from, [to, from, to], null, (i, source, byLabel, _) =>
        {
            if (i == 1)
            {
                source.RemoveAt(0);
                source.RemoveAt(0);
                source.Add(new Paced("n", 35));
            }
            byLabel["e10"].OnNextRankRead(() => byLabel["e50"].Rank = byLabel["e50"].Rank < 0 ? 50 : -10);
        }));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementAGetterAddedAsTheSharedValueChangedIsEvaluatedOnceForEachChangeAfter(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(-4);
        var elements = Enumerable.Range(0, 40).Select(i => new Paced($"e{i}", i)).ToArray();
        var source = new ObservableRangeCollection<Paced>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var added = new Paced("n", 50);
        elements[10].OnNextRankRead(() =>
        {
            source.Add(added);
            shared.Rank = 30;
        });
        shared.Rank = 1000;
        for (var i = 0; i < 3; ++i)
        {
            var readsBefore = added.Reads;
            shared.Rank = i % 2 == 0 ? 20 : 25;
            Assert.AreEqual(1, added.Reads - readsBefore, $"the element added as the shared value changed was not evaluated once for change {i} after");
        }
        AssertHoldsWhatItsSourceDoes(source, query, shared);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SharedChangesOnTwoThreadsAtOnceLoseNothing(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(-4);
        var elements = Enumerable.Range(0, 70).Select(i => new Paced($"e{i}", i)).ToArray();
        var source = new ObservableRangeCollection<Paced>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var random = new Random(70);
        using var start = new Barrier(2);
        for (var round = 0; round < 500; ++round)
        {
            var first = random.Next(-10, 80);
            var second = random.Next(-10, 80);
            var delay = random.NextDouble() * 40;
            var one = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                shared.Rank = first;
            });
            var other = Task.Run(() =>
            {
                start.SignalAndWait(patience);
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (waited.Elapsed.Ticks / 10.0 < delay)
                    Thread.SpinWait(4);
                shared.Rank = second;
            });
            Assert.IsTrue(Task.WaitAll([one, other], patience), $"the threads of round {round} did not end");
            AssertHoldsWhatItsSourceDoes(source, query, shared);
        }
    }

    static void AssertAnnouncedAlike(Func<bool, string> announcements) =>
        Assert.AreEqual(announcements(false), announcements(true), "observing its elements itself, the filter did not announce what a filter observing each element announces, in its order");

    static Action<string, Dictionary<string, Paced>, ElementChangeClaims.Claimed> Once(string announcement, Action<Dictionary<string, Paced>, ElementChangeClaims.Claimed> act)
    {
        var done = false;
        return (announced, byLabel, shared) =>
        {
            if (!done && announced == announcement)
            {
                done = true;
                act(byLabel, shared);
            }
        };
    }

    static (string Label, int Rank)[] Ranked(int count) =>
        [.. Enumerable.Range(0, count).Select(i => ($"e{i}", i))];

    static Action<ObservableRangeCollection<Paced>>? Rearranged(string how) =>
        how switch
        {
            "reversed" => source =>
            {
                for (var i = 0; i < source.Count; ++i)
                    source.Move(source.Count - 1, i);
            },
            "rotated" => source =>
            {
                for (var i = 0; i < source.Count / 3; ++i)
                    source.Move(0, source.Count - 1);
            },
            "interleaved" => source =>
            {
                for (var i = 1; i <= source.Count / 2; ++i)
                    source.Move(i, source.Count - 1);
            },
            _ => null
        };

    [TestMethod]
    [DataRow(40, -4, -2, "")]
    [DataRow(40, -4, -2, "reversed")]
    [DataRow(70, -4, -2, "interleaved")]
    [DataRow(40, -4, 1000, "")]
    [DataRow(40, 1000, -4, "")]
    [DataRow(70, -4, 1000, "reversed")]
    [DataRow(70, 1000, -4, "reversed")]
    [DataRow(70, -4, 1000, "rotated")]
    [DataRow(70, 1000, -4, "interleaved")]
    [DataRow(70, 10, 50, "")]
    [DataRow(70, 50, 10, "rotated")]
    [DataRow(70, 10, 50, "interleaved")]
    public void TheSharedValueCellsShapesAreAnnouncedAsAFilterObservingEachElementAnnouncesThem(int count, int from, int to, string rearranged) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(count), shared => paced => paced.Rank > shared.Rank, from, to, Rearranged(rearranged)));

    [TestMethod]
    [DataRow("-e0", "e5", 2000, "")]
    [DataRow("-e0", "e5", -10, "")]
    [DataRow("-e0", "e60", 2000, "")]
    [DataRow("-e0", "e60", 2000, "reversed")]
    [DataRow("-e10", "e3", 2000, "")]
    [DataRow("-e10", "e10", 2000, "")]
    [DataRow("-e10", "e11", -10, "interleaved")]
    [DataRow("-e40", "e1", 2000, "rotated")]
    [DataRow("-e40", "e69", 2000, "rotated")]
    public void AHandlersChangeOfAPlaceAsTheSharedValueFlipsIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(string at, string changed, int rank, string rearranged) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(70), shared => paced => paced.Rank > shared.Rank, -4, 1000, Rearranged(rearranged), Once(at, (byLabel, _) => byLabel[changed].Rank = rank)));

    [TestMethod]
    [DataRow("e10", "e3", 2000, -4, 1000)]
    [DataRow("e10", "e30", 2000, -4, 1000)]
    [DataRow("e10", "e60", 2000, -4, 1000)]
    [DataRow("e10", "e60", -10, -4, -2)]
    [DataRow("e10", "e3", -10, -4, -2)]
    [DataRow("e10", "e10", 2000, -4, 1000)]
    [DataRow("e60", "e10", -10, 1000, -4)]
    [DataRow("e60", "e65", 2000, 1000, -4)]
    public void AGettersChangeOfAPlaceAsTheSharedValueChangesIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(string reading, string changed, int rank, int from, int to) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(70), shared => paced => paced.Rank > shared.Rank, from, to, null, null, (byLabel, _) => byLabel[reading].OnNextRankRead(() => byLabel[changed].Rank = rank)));

    [TestMethod]
    [DataRow("e10", -4, 1000, 30)]
    [DataRow("e10", -4, -2, 1000)]
    [DataRow("e60", 1000, -4, 30)]
    public void AGettersChangeOfTheSharedValueAsItChangesIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(string reading, int from, int to, int then) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(70), shared => paced => paced.Rank > shared.Rank, from, to, null, null, (byLabel, shared) => byLabel[reading].OnNextRankRead(() => shared.Rank = then)));

    [TestMethod]
    [DataRow("e10", -4, 1000, 50, 30)]
    [DataRow("e10", -4, 1000, 20, 30)]
    [DataRow("e60", 1000, -4, 50, 30)]
    public void AGettersAdditionAndChangeOfTheSharedValueAsItChangesAreAnnouncedAsAFilterObservingEachElementAnnouncesThem(string reading, int from, int to, int addedRank, int then) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(70), shared => paced => paced.Rank > shared.Rank, from, to, null, null, null, (source, byLabel, shared) => byLabel[reading].OnNextRankRead(() =>
        {
            source.Add(new Paced("n", addedRank));
            shared.Rank = then;
        })));

    [TestMethod]
    [DataRow("-e0", 30)]
    [DataRow("-e40", -10)]
    [DataRow("-e69", 30)]
    public void AHandlersChangeOfTheSharedValueAsItFlipsIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(string at, int then) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(70), shared => paced => paced.Rank > shared.Rank, -4, 1000, null, Once(at, (_, shared) => shared.Rank = then)));

    [TestMethod]
    [DataRow(-4, 1000, "")]
    [DataRow(1000, -4, "reversed")]
    [DataRow(-4, -2, "")]
    public void AnElementOccurringTwiceAsTheSharedValueChangesIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int from, int to, string rearranged) =>
        AssertAnnouncedAlike(direct => Announcements(direct, [.. Ranked(40), ("e5", 5), ("e39", 39), ("e5", 5)], shared => paced => paced.Rank > shared.Rank, from, to, Rearranged(rearranged)));

    [TestMethod]
    [DataRow(-4, 1000)]
    [DataRow(1000, -4)]
    [DataRow(-4, -2)]
    public void AHandlersChangeOfAnElementOccurringTwiceAsTheSharedValueFlipsIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int from, int to) =>
        AssertAnnouncedAlike(direct => Announcements(direct, [.. Ranked(40), ("e5", 5), ("e39", 39), ("e5", 5)], shared => paced => paced.Rank > shared.Rank, from, to, null, Once(from < to ? "-e0" : "+e0", (byLabel, _) => byLabel["e5"].Rank = from < to ? 2000 : -10)));

    [TestMethod]
    [DataRow(10, 20)]
    [DataRow(20, 10)]
    [DataRow(10, 35)]
    [DataRow(35, 10)]
    [DataRow(-4, 1000)]
    [DataRow(10, 1000)]
    [DataRow(10, -100)]
    public void FaultsTheSharedValueGivesAndTakesAwayAreAnnouncedAsAFilterObservingEachElementAnnouncesThem(int from, int to) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(40), shared => paced => 100 / (paced.Rank - shared.Rank) > 3, from, to, Rearranged("interleaved")));

    [TestMethod]
    [DataRow("e10", "e30", 20)]
    [DataRow("e30", "e5", 20)]
    [DataRow("e10", "e12", 15)]
    public void AGettersChangeGivingAPlaceAFaultAsTheSharedValueChangesIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(string reading, string changed, int rank) =>
        AssertAnnouncedAlike(direct => Announcements(direct, Ranked(40), shared => paced => 100 / (paced.Rank - shared.Rank) > 3, 10, 20, null, null, (byLabel, _) => byLabel[reading].OnNextRankRead(() => byLabel[changed].Rank = rank)));
}
