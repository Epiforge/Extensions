namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose predicate reads a value it shares among its elements, given a change of that value which it takes for many elements at once, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class SharedChangeRuns
{
    /// <summary>
    /// An element which announces every change, counts the reads of its rank, and can do something once as its rank is next read
    /// </summary>
    public sealed class Counted(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Action? onRankRead;
        int rank = rank;
        int reads;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                Interlocked.Increment(ref reads);
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                return rank;
            }
            set
            {
                rank = value;
                Interlocked.MemoryBarrier();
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
        /// Has the next read of <see cref="Rank"/> do the specified thing before yielding the rank
        /// </summary>
        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// An element whose rank can announce a change of itself as it is read, and which reaches a partner
    /// </summary>
    public sealed class EchoingPartnered(int rank) :
        INotifyPropertyChanged
    {
        int echoesLeft;
        PropertyChangedEventHandler? handlers;
        Action? onRankRead;
        int other;
        EchoingPartnered? partner;
        int rank = rank;

        public int Other
        {
            get => other;
            set
            {
                other = value;
                Raise(nameof(Other));
            }
        }

        public EchoingPartnered? Partner
        {
            get => partner;
            set
            {
                partner = value;
                Raise(nameof(Partner));
            }
        }

        public int Rank
        {
            get
            {
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                if (Volatile.Read(ref echoesLeft) > 0 && Interlocked.Decrement(ref echoesLeft) >= 0)
                    Raise(nameof(Rank));
                return rank;
            }
            set
            {
                rank = value;
                Raise(nameof(Rank));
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
            }
        }

        /// <summary>
        /// Has each of the next reads of <see cref="Rank"/> announce a change of it, the specified number of times
        /// </summary>
        public void Echo(int times) =>
            Volatile.Write(ref echoesLeft, times);

        /// <summary>
        /// Has the next read of <see cref="Rank"/> do the specified thing before yielding the rank
        /// </summary>
        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        void Raise(string propertyName)
        {
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>
    /// What a projection makes of an element, a distinct object each time, holding its element and the value it was made with
    /// </summary>
    public sealed class ProjectedRow(EchoingPartnered element, int value)
    {
        public EchoingPartnered Element { get; } = element;

        public int Value { get; } = value;
    }

    static bool NamesNeverSettling(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
            if (current.Message.Contains("never settled", StringComparison.Ordinal))
                return true;
        return false;
    }

    [TestMethod]
    [DataRow(true, 4, "a,b,c")]
    [DataRow(false, 4, "a,b,c")]
    [DataRow(true, 10, "a,b")]
    [DataRow(false, 10, "a,b")]
    public void WhatASharedChangeAndAHandlersChangeOfAnElementDoAreAnnouncedInTheOrderEachElementsObservationWouldAnnounceThem(bool observesElementsDirectly, int changedRank, string expected)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Counted("a", 5);
        var b = new Counted("b", 5);
        var c = new Counted("c", 5);
        var source = new ObservableRangeCollection<Counted>(new[] { a, b, c });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(counted => counted.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var removed = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Remove)
                return;
            foreach (Counted counted in e.OldItems!)
            {
                removed.Add(counted.Label);
                if (counted == a)
                    c.Rank = changedRank;
            }
        };
        shared.Rank = 6;
        Assert.AreEqual(expected, string.Join(",", removed), "the filter did not announce what a shared change and a handler's change of an element did in the order a filter observing each element announces them");
        CollectionAssert.AreEqual(source.Where(counted => counted.Rank > shared.Rank).ToList(), query.ToList(), "the filter does not hold what its source does");
    }

    static List<string> RemovalsAsSharedChanges(Counted[] elements, Action<Counted, List<string>>? onRemoved, Action? beforeChange, ElementChangeClaims.Claimed shared, int sharedRank, bool observesElementsDirectly = true)
    {
        var source = new ObservableRangeCollection<Counted>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(counted => counted.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var removed = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Remove)
                return;
            foreach (Counted counted in e.OldItems!)
            {
                removed.Add(counted.Label);
                onRemoved?.Invoke(counted, removed);
            }
        };
        beforeChange?.Invoke();
        shared.Rank = sharedRank;
        CollectionAssert.AreEqual(source.Where(counted => counted.Rank > shared.Rank).ToList(), query.ToList(), "the filter does not hold what its source does");
        return removed;
    }

    /// <summary>
    /// A handler's change of a place far down a shared change's order, which leaves it as the change made it, leaves the place its turn, as a filter observing each element announces it
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHandlersChangeOfAPlaceFarDownASharedChangeLeavingItAsTheChangeMadeItLeavesItsTurn(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = new Counted[40];
        elements[0] = new Counted("a", 5);
        elements[1] = new Counted("b", 5);
        for (var i = 2; i < 39; ++i)
            elements[i] = new Counted($"f{i}", 10);
        elements[39] = new Counted("c", 5);
        var removed = RemovalsAsSharedChanges(elements, (counted, _) =>
        {
            if (counted.Label == "a")
                elements[39].Rank = 4;
        }, null, shared, 6, observesElementsDirectly);
        Assert.AreEqual("a,b,c", string.Join(",", removed), "a handler's change of a place which left it as the shared change made it did not leave the place its turn");
    }

    /// <summary>
    /// A handler's change which gives a place waiting its turn in a shared change a fault announces the place at once, before the places ahead of it, as a filter observing each element does
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHandlersChangeGivingAPlaceWaitingInASharedChangeAFaultAnnouncesItAtOnce(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Counted("a", 1);
        var b = new Counted("b", 1);
        var c = new Counted("c", 1);
        var source = new ObservableRangeCollection<Counted>(new[] { a, b, c });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(counted => 10 / counted.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var removed = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Remove)
                return;
            foreach (Counted counted in e.OldItems!)
            {
                removed.Add(counted.Label);
                if (counted == a)
                    c.Rank = 0;
            }
        };
        shared.Rank = 20;
        Assert.AreEqual(observesElementsDirectly ? "a,b,c" : "a,c,b", string.Join(",", removed), observesElementsDirectly ? "a handler's change which gave a waiting place a fault was not announced at the place's turn" : "a handler's change which gave a waiting place a fault did not announce it at once");
        Assert.IsNotNull(query.OperationFault, "the filter held no fault for the place its predicate threw for");
        Assert.AreEqual(0, query.Count, "the filter does not hold what its source does");
    }

    /// <summary>
    /// Pins what the direct path announces where a handler changes a place the run let go because the shared change left it as it was: the change is announced at once, ahead of places of the run whose turn has not come; a ruling is still to be made, as above
    /// </summary>
    [TestMethod]
    public void OnTheDirectPathAHandlersChangeOfAPlaceTheRunLetGoIsAnnouncedAtOnce()
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = new[] { new Counted("a", 5), new Counted("y", 10), new Counted("b", 5) };
        var removed = RemovalsAsSharedChanges(elements, (counted, _) =>
        {
            if (counted.Label == "a")
                elements[1].Rank = 1;
        }, null, shared, 6);
        Assert.AreEqual("a,y,b", string.Join(",", removed));
    }

    /// <summary>
    /// A getter read as a shared change is taken, which changes a place the change left as it was, has that change announced after what the change did to the places taken before it, as a filter observing each element and the release's direct path announce it
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AGettersChangeOfAPlaceAsASharedChangeIsTakenIsAnnouncedAfterThePlacesBeforeIt(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var elements = new[] { new Counted("x", 5), new Counted("y", 7), new Counted("z", 7) };
        var removed = RemovalsAsSharedChanges(elements, null, () => elements[2].OnNextRankRead(() => elements[1].Rank = 0), shared, 6, observesElementsDirectly);
        Assert.AreEqual("x,y", string.Join(",", removed), "a change a getter made as the shared change was taken was announced ahead of what the change did to a place taken before it");
    }

    [TestMethod]
    [DataRow(true, 7, false)]
    [DataRow(true, 8, true)]
    [DataRow(false, 7, false)]
    [DataRow(false, 8, true)]
    public void AnElementAHandlerChangesAsASharedChangeIsCommittedWhichAnnouncesItselfOnSevenReadsSettlesAndOnEightFaults(bool observesElementsDirectly, int echoes, bool faults)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new SelfAnnouncingElements.Echoing(5);
        var y = new SelfAnnouncingElements.Echoing(5);
        var source = new ObservableRangeCollection<SelfAnnouncingElements.Echoing>(new[] { a, y });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(echoing => echoing.Rank + echoing.Other > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var faultsHeld = new List<string>();
        ((INotifyPropertyChanged)query).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(query.OperationFault))
                faultsHeld.Add(query.OperationFault is null ? "none" : NamesNeverSettling(query.OperationFault) ? "never settled" : "fault");
        };
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems![0] == a)
            {
                y.Echo(echoes);
                y.Other = 1;
                if (!observesElementsDirectly)
                    y.Echo(0);
            }
        };
        shared.Rank = 6;
        if (observesElementsDirectly)
        {
            Assert.AreEqual(faults ? "never settled none" : string.Empty, string.Join(" ", faultsHeld), "the filter did not hold y as never settled when the shared change's take read it on each of eight evaluations, and clear the fault when the handed change was taken with the echo spent");
            Assert.IsNull(query.OperationFault, $"the filter held a fault at rest: {query.OperationFault}");
        }
        else
            Assert.AreEqual(faults, NamesNeverSettling(query.OperationFault), $"the fault was {query.OperationFault?.ToString() ?? "none"}");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHandlersChangeOfAPlaceWaitingInASharedChangeWhichEntersAnotherOperandHasThatOperandHeeded(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new SelfAnnouncingElements.Echoing(5) { Other = 1 };
        var q = new SelfAnnouncingElements.Echoing(5) { Other = 1 };
        var source = new ObservableRangeCollection<SelfAnnouncingElements.Echoing>(new[] { a, q });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(echoing => echoing.Rank > shared.Rank && echoing.Other > 0);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        query.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems![0] == a)
            {
                q.Other = -1;
                q.Rank = 10;
            }
        };
        shared.Rank = 6;
        q.Other = 1;
        CollectionAssert.AreEqual(new[] { q }, query.ToList(), "the filter did not take a change of a member read in an operand a handler's change made the place enter");
    }

    /// <summary>
    /// What a filter announces, in order, as a shared value changes, observing its elements itself or building an observation of each, followed by whether it holds a fault and what it holds
    /// </summary>
    static string Announcements(bool observesElementsDirectly, (string Label, int Rank)[] start, Func<ElementChangeClaims.Claimed, Expression<Func<Counted, bool>>> predicate, int sharedRank, Action<string, Dictionary<string, Counted>>? onAnnounced, Action<Dictionary<string, Counted>>? beforeChange = null)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var byLabel = new Dictionary<string, Counted>();
        var source = new ObservableRangeCollection<Counted>(start.Select(element => byLabel.TryGetValue(element.Label, out var known) ? known : byLabel[element.Label] = new Counted(element.Label, element.Rank)).ToList());
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(predicate(shared));
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems)
                foreach (Counted counted in oldItems)
                {
                    log.Add($"-{counted.Label}");
                    onAnnounced?.Invoke($"-{counted.Label}", byLabel);
                }
            if (e.NewItems is { } newItems)
                foreach (Counted counted in newItems)
                {
                    log.Add($"+{counted.Label}");
                    onAnnounced?.Invoke($"+{counted.Label}", byLabel);
                }
        };
        beforeChange?.Invoke(byLabel);
        shared.Rank = sharedRank;
        log.Add(query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(counted => counted.Label)));
        return string.Join(" ", log);
    }

    static void AssertAnnouncedAlike(Func<bool, string> announcements) =>
        Assert.AreEqual(announcements(false), announcements(true), "observing its elements itself, the filter did not announce what a filter observing each element announces, in its order");

    static void AssertAnnouncedAlike(string? announcedDirectly, Func<bool, string> announcements)
    {
        if (announcedDirectly is null)
        {
            AssertAnnouncedAlike(announcements);
            return;
        }
        announcements(false);
        Assert.AreEqual(announcedDirectly, announcements(true), "observing its elements itself, the filter did not announce, in its order, what it announces taking each change at its turn");
    }

    static Action<string, Dictionary<string, Counted>> Once(string announcement, Action<Dictionary<string, Counted>> act)
    {
        var done = false;
        return (announced, byLabel) =>
        {
            if (!done && announced == announcement)
            {
                done = true;
                act(byLabel);
            }
        };
    }

    [TestMethod]
    public void AHandlersChangeOfAPlaceWhoseTurnHasPassedIsAnnouncedAsAFilterObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike("-a -b -c +a no fault a", direct => Announcements(direct, [("a", 5), ("b", 5), ("c", 5)], shared => counted => counted.Rank > shared.Rank, 6, Once("-b", byLabel => byLabel["a"].Rank = 10)));

    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(5)]
    public void AHandlersChangeOfAPlaceWaitingWithAFaultIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAnnouncedAlike(changedRank switch
        {
            1 => "-a -b -c no fault ",
            5 => "-a -b -c fault ",
            _ => null
        }, direct => Announcements(direct, [("a", 3), ("b", 3), ("c", 5)], shared => counted => 10 / (counted.Rank - shared.Rank) > 0, 5, Once("-a", byLabel => byLabel["c"].Rank = changedRank)));

    [TestMethod]
    [DataRow(9)]
    [DataRow(1)]
    public void AGettersChangeOfAPlaceWaitingIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAnnouncedAlike(changedRank switch
        {
            9 => "-x -y +y no fault y,z",
            _ => null
        }, direct => Announcements(direct, [("x", 5), ("y", 5), ("z", 7)], shared => counted => counted.Rank > shared.Rank, 6, null, byLabel => byLabel["z"].OnNextRankRead(() => byLabel["y"].Rank = changedRank)));

    [TestMethod]
    public void AGettersChangeOfAPlaceFarDownASharedChangeIsAnnouncedAsAFilterObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike(direct => Announcements(direct, [("x", 5), ("z", 7), .. Enumerable.Range(0, 37).Select(i => ($"f{i}", 10)), ("w", 10)], shared => counted => counted.Rank > shared.Rank, 6, null, byLabel => byLabel["z"].OnNextRankRead(() => byLabel["w"].Rank = 1)));

    [TestMethod]
    public void AGettersChangeOfAnElementOccurringTwiceIsAnnouncedAsAFilterObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike(direct => Announcements(direct, [("x", 5), ("d", 10), ("z", 7), ("d", 10)], shared => counted => counted.Rank > shared.Rank, 6, null, byLabel => byLabel["z"].OnNextRankRead(() => byLabel["d"].Rank = 1)));

    [TestMethod]
    [DataRow(10)]
    [DataRow(4)]
    public void AHandlersChangeOfAnElementOccurringTwiceIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAnnouncedAlike(changedRank switch
        {
            4 => "-a -d -d -b no fault ",
            _ => null
        }, direct => Announcements(direct, [("a", 5), ("d", 5), ("b", 5), ("d", 5)], shared => counted => counted.Rank > shared.Rank, 6, Once("-a", byLabel => byLabel["d"].Rank = changedRank)));

    [TestMethod]
    public void AHandlersChangeOfAPlaceAGetterChangedAsItWaitedToBeEvaluatedIsAnnouncedAsAFilterObservingEachElementAnnouncesIt()
    {
        Dictionary<string, Counted>? byLabel = null;
        var announced = Announcements(true, [("x", 5), ("z", 7), ("q", 5), ("p", 0)], shared => counted => counted.Rank > shared.Rank, 6, Once("-x", labeled => labeled["p"].Rank = 10), labeled =>
        {
            byLabel = labeled;
            labeled["z"].OnNextRankRead(() => labeled["p"].Rank = 2);
        });
        Assert.AreEqual("-x -q no fault z", announced, "observing its elements itself, the filter did not announce, in its order, what it announces taking the handler's change of p after the getter's");
        var shared = new ElementChangeClaims.Claimed(6);
        var final = new ObservableRangeCollection<Counted>(new[] { "x", "z", "q", "p" }.Select(label => byLabel![label]));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(final);
        using var fresh = sourceQuery.ObserveWhere(counted => counted.Rank > shared.Rank);
        Assert.AreEqual(string.Join(",", fresh.Select(counted => counted.Label)), announced.Split(' ')[^1], "what the filter held at rest is not what a filter built over the final state holds");
    }

    [TestMethod]
    public void AHandlersChangeOfAWaitingPlaceWhichAnnouncesItselfAndSettlesWhereTheChangeLeftItIsAnnouncedAsAFilterObservingEachElementAnnouncesIt()
    {
        static string EchoAnnouncements(bool observesElementsDirectly)
        {
            var shared = new ElementChangeClaims.Claimed(0);
            var a = new SelfAnnouncingElements.Echoing(5);
            var b = new SelfAnnouncingElements.Echoing(5);
            var y = new SelfAnnouncingElements.Echoing(5);
            var labels = new Dictionary<SelfAnnouncingElements.Echoing, string> { [a] = "a", [b] = "b", [y] = "y" };
            var source = new ObservableRangeCollection<SelfAnnouncingElements.Echoing>(new[] { a, b, y });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(echoing => echoing.Rank + echoing.Other > shared.Rank);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            var log = new List<string>();
            var done = false;
            query.CollectionChanged += (_, e) =>
            {
                if (e.OldItems is { } oldItems)
                    foreach (SelfAnnouncingElements.Echoing echoing in oldItems)
                        log.Add($"-{labels[echoing]}");
                if (e.NewItems is { } newItems)
                    foreach (SelfAnnouncingElements.Echoing echoing in newItems)
                        log.Add($"+{labels[echoing]}");
                if (!done && e.Action == NotifyCollectionChangedAction.Remove && e.OldItems![0] == a)
                {
                    done = true;
                    y.Echo(1);
                    y.Other = -1;
                }
            };
            shared.Rank = 6;
            log.Add(query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(echoing => labels[echoing])));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(EchoAnnouncements);
    }

    [TestMethod]
    public void AHandlersChangeWhichLeavesAWaitingPlaceFaultedIsAnnouncedAsAFilterObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike("-a -b -c -d fault ", direct => Announcements(direct, [("a", 3), ("b", 3), ("c", 5), ("d", 3)], shared => counted => 10 / (counted.Rank - shared.Rank) + 10 / (counted.Rank - 200) > 0, 5, Once("-a", byLabel => byLabel["c"].Rank = 200)));

    [TestMethod]
    [DataRow(10, 1)]
    [DataRow(1, 10)]
    public void AHandlersChangeOfAWaitingPlaceWhoseEvaluationChangesAnotherWaitingPlaceWhoseEvaluationChangesItBackIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int changedRank, int changedBackRank) =>
        AssertAnnouncedAlike((changedRank, changedBackRank) switch
        {
            (1, 10) => "-a -i -k +i no fault i,j",
            (10, 1) => "-a -k -i no fault j",
            _ => null
        }, direct => Announcements(direct, [("a", 5), ("i", 5), ("j", 5), ("k", 5)], shared => counted => counted.Rank > shared.Rank, 6, Once("-a", byLabel =>
        {
            byLabel["i"].OnNextRankRead(() => byLabel["j"].Rank = 10);
            byLabel["j"].OnNextRankRead(() => byLabel["i"].Rank = changedBackRank);
            byLabel["i"].Rank = changedRank;
        })));

    [TestMethod]
    [DataRow(1, null)]
    [DataRow(3, null)]
    [DataRow(7, null)]
    [DataRow(8, null)]
    [DataRow(12, "-a -b -y no fault ")]
    [DataRow(20, "-a -b -y never settled ")]
    [DataRow(1000, "-a -b -y never settled ")]
    public void AHandlersChangeOfAWaitingPlaceWhichReachesBeyondAndAnnouncesItselfIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes, string? announcedDirectly)
    {
        string PartneredAnnouncements(bool observesElementsDirectly)
        {
            var shared = new ElementChangeClaims.Claimed(0);
            var partner = new EchoingPartnered(0);
            var a = new EchoingPartnered(5) { Partner = partner };
            var b = new EchoingPartnered(5) { Partner = partner };
            var y = new EchoingPartnered(5) { Partner = partner };
            var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [b] = "b", [y] = "y" };
            var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, b, y });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            var log = new List<string>();
            var done = false;
            query.CollectionChanged += (_, e) =>
            {
                if (e.OldItems is { } oldItems)
                    foreach (EchoingPartnered element in oldItems)
                        log.Add($"-{labels[element]}");
                if (e.NewItems is { } newItems)
                    foreach (EchoingPartnered element in newItems)
                        log.Add($"+{labels[element]}");
                if (!done && e.Action == NotifyCollectionChangedAction.Remove && e.OldItems![0] == a)
                {
                    done = true;
                    y.Echo(echoes);
                    y.Other = 1;
                }
            };
            shared.Rank = 6;
            log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element])));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(announcedDirectly, PartneredAnnouncements);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(8)]
    [DataRow(12)]
    [DataRow(1000)]
    public void AChangeOfAPlaceWhichReachesBeyondAndAnnouncesItselfIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes)
    {
        static string PartneredAnnouncements(bool observesElementsDirectly, int echoes)
        {
            var partner = new EchoingPartnered(0);
            var a = new EchoingPartnered(5) { Partner = partner };
            var y = new EchoingPartnered(5) { Partner = partner };
            var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [y] = "y" };
            var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, y });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > 6);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            var log = new List<string>();
            query.CollectionChanged += (_, e) =>
            {
                if (e.OldItems is { } oldItems)
                    foreach (EchoingPartnered element in oldItems)
                        log.Add($"-{labels[element]}");
                if (e.NewItems is { } newItems)
                    foreach (EchoingPartnered element in newItems)
                        log.Add($"+{labels[element]}");
            };
            y.Echo(echoes);
            y.Other = 1;
            log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element])));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(direct => PartneredAnnouncements(direct, echoes));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(8)]
    [DataRow(12)]
    [DataRow(1000)]
    public void AGettersChangeOfAWaitingPlaceWhichReachesBeyondAndAnnouncesItselfIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes)
    {
        string PartneredAnnouncements(bool observesElementsDirectly)
        {
            var shared = new ElementChangeClaims.Claimed(0);
            var partner = new EchoingPartnered(0);
            var x = new EchoingPartnered(5) { Partner = partner };
            var y = new EchoingPartnered(5) { Partner = partner };
            var z = new EchoingPartnered(7) { Partner = partner };
            var labels = new Dictionary<EchoingPartnered, string> { [x] = "x", [y] = "y", [z] = "z" };
            var source = new ObservableRangeCollection<EchoingPartnered>(new[] { x, y, z });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            var log = new List<string>();
            query.CollectionChanged += (_, e) =>
            {
                if (e.OldItems is { } oldItems)
                    foreach (EchoingPartnered element in oldItems)
                        log.Add($"-{labels[element]}");
                if (e.NewItems is { } newItems)
                    foreach (EchoingPartnered element in newItems)
                        log.Add($"+{labels[element]}");
            };
            z.OnNextRankRead(() =>
            {
                y.Echo(echoes);
                y.Other = 1;
            });
            shared.Rank = 6;
            log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element])));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(PartneredAnnouncements);
    }

    /// <summary>
    /// What a filter whose predicate reaches a partner where an element's other value is set announces, in order, as a shared value changes and then as the specified changes follow, observing its elements itself or building an observation of each, followed by whether it holds a fault and what it holds
    /// </summary>
    static string PartneredAnnouncements(bool observesElementsDirectly, Action<string, Dictionary<string, EchoingPartnered>> onAnnounced, Action<Dictionary<string, EchoingPartnered>, ElementChangeClaims.Claimed>? after = null, Action<Dictionary<string, EchoingPartnered>>? before = null)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var partner = new EchoingPartnered(0);
        var byLabel = new Dictionary<string, EchoingPartnered> { ["partner"] = partner };
        foreach (var label in new[] { "a", "b", "y", "c" })
            byLabel[label] = new EchoingPartnered(5) { Partner = partner };
        var labels = byLabel.ToDictionary(pair => pair.Value, pair => pair.Key);
        var source = new ObservableRangeCollection<EchoingPartnered>(new[] { byLabel["a"], byLabel["b"], byLabel["y"], byLabel["c"] });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems)
                foreach (EchoingPartnered element in oldItems)
                {
                    log.Add($"-{labels[element]}");
                    onAnnounced($"-{labels[element]}", byLabel);
                }
            if (e.NewItems is { } newItems)
                foreach (EchoingPartnered element in newItems)
                {
                    log.Add($"+{labels[element]}");
                    onAnnounced($"+{labels[element]}", byLabel);
                }
        };
        before?.Invoke(byLabel);
        shared.Rank = 6;
        log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
        log.Add(string.Join(",", query.Select(element => labels[element])));
        if (after is not null)
        {
            log.Add("then");
            after(byLabel, shared);
            log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element])));
        }
        return string.Join(" ", log);
    }

    static Action<string, Dictionary<string, EchoingPartnered>> InTurn(params (string Announcement, Action<Dictionary<string, EchoingPartnered>> Act)[] steps)
    {
        var done = new bool[steps.Length];
        return (announced, byLabel) =>
        {
            for (var i = 0; i < steps.Length; ++i)
                if (!done[i] && steps[i].Announcement == announced)
                {
                    done[i] = true;
                    steps[i].Act(byLabel);
                    return;
                }
        };
    }

    static void ReachBeyond(Dictionary<string, EchoingPartnered> byLabel, int echoes)
    {
        byLabel["y"].Echo(echoes);
        byLabel["y"].Other = 1;
    }

    [TestMethod]
    [DataRow(3, 10, null)]
    [DataRow(3, 1, null)]
    [DataRow(12, 10, "-a -b -y -c +y no fault y")]
    [DataRow(12, 1, "-a -b -y -c no fault ")]
    public void AHandlersLaterChangeOfAWaitingPlaceObservedApartSinceAnEarlierHandlersChangeIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes, int changedRank, string? announcedDirectly) =>
        AssertAnnouncedAlike(announcedDirectly, direct => PartneredAnnouncements(direct, InTurn(("-a", byLabel => ReachBeyond(byLabel, echoes)), ("-b", byLabel => byLabel["y"].Rank = changedRank))));

    [TestMethod]
    [DataRow(3, 10, null)]
    [DataRow(3, -10, null)]
    [DataRow(12, 10, "-a -b -y -c +y no fault y")]
    [DataRow(12, -10, "-a -b -y -c no fault ")]
    public void AHandlersChangeOfWhatAWaitingPlaceObservedApartSinceAnEarlierHandlersChangeReachesIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes, int partnerRank, string? announcedDirectly) =>
        AssertAnnouncedAlike(announcedDirectly, direct => PartneredAnnouncements(direct, InTurn(("-a", byLabel => ReachBeyond(byLabel, echoes)), ("-b", byLabel => byLabel["partner"].Rank = partnerRank))));

    [TestMethod]
    [DataRow(7, false)]
    [DataRow(8, true)]
    public void AnElementAnnouncingItselfOnSevenReadsInARowSettlesOnASharedChangeAndOnEightFaults(int echoes, bool faults)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var element = new SelfAnnouncingElements.Echoing(5);
        var source = new ObservableRangeCollection<SelfAnnouncingElements.Echoing>(new[] { element });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(echoing => echoing.Rank + echoing.Other > shared.Rank);
        ElementObservation.AssertObserves(query, true);
        element.Echo(echoes);
        shared.Rank = -1;
        element.Echo(0);
        Assert.AreEqual(faults, NamesNeverSettling(query.OperationFault), $"the fault was {query.OperationFault?.ToString() ?? "none"}");
        if (!faults)
            Assert.AreEqual(1, query.Count, "the filter does not hold the element which settled");
    }

    [TestMethod]
    [DataRow(true)]
    public void AnElementLeavingAsASharedChangeIsTakenIsNotEvaluatedForIt(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Counted("a", 5);
        var b = new Counted("b", 5);
        var source = new ObservableRangeCollection<Counted>(new[] { a, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(counted => counted.Rank > shared.Rank);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        a.OnNextRankRead(() => source.Remove(b));
        var readsBefore = b.Reads;
        shared.Rank = -1;
        Assert.AreEqual(readsBefore + 1, b.Reads, "the filter did not evaluate its predicate once for an element which left as the shared change was taken, the take committing before the leaving is taken");
        CollectionAssert.AreEqual(new[] { a }, query.ToList(), "the filter does not hold what its source does");
    }

    /// <summary>
    /// What a projection or an ordering announces, in order, as a shared value changes with one of its elements observed apart among others observed directly, observing its elements itself or building an observation of each
    /// </summary>
    static string PartneredQueryAnnouncements(bool observesElementsDirectly, Func<IObservableCollectionQuery<EchoingPartnered>, ElementChangeClaims.Claimed, IDisposable> observe, int[] ranks)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var partner = new EchoingPartnered(0);
        var labels = new Dictionary<object, string>();
        var elements = new List<EchoingPartnered>();
        foreach (var (label, rank) in new[] { "a", "b", "y", "c" }.Zip(ranks))
        {
            var element = new EchoingPartnered(rank) { Partner = partner };
            labels[element] = label;
            elements.Add(element);
        }
        var source = new ObservableRangeCollection<EchoingPartnered>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = observe(sourceQuery, shared);
        var log = new List<string>();
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object>() ?? []).Select(item => labels.TryGetValue(item, out var label) ? label : $"{item}"))}]>[{string.Join(",", (e.NewItems?.Cast<object>() ?? []).Select(item => labels.TryGetValue(item, out var label) ? label : $"{item}"))}]");
        elements[2].Other = 1;
        log.Add("then");
        shared.Rank = 6;
        return string.Join(" ", log);
    }

    [TestMethod]
    public void AProjectionsSharedChangeMovingAPlaceObservedApartAmongOthersIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike(direct => PartneredQueryAnnouncements(direct, (sourceQuery, shared) =>
        {
            var query = sourceQuery.ObserveSelect(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) - shared.Rank);
            ElementObservation.AssertObserves(query, direct);
            return query;
        }, [5, 9, 5, 9]));

    [TestMethod]
    public void AnOrderingsSharedChangeMovingAPlaceObservedApartAmongOthersIsAnnouncedAsAnOrderingObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike(direct => PartneredQueryAnnouncements(direct, (sourceQuery, shared) =>
        {
            var query = sourceQuery.ObserveOrderBy(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank ? 0 : 1);
            var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
            Assert.AreEqual(direct, built.GetType().GetField("keyListeners", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(built) is not null, $"the ordering {(direct ? "did not listen" : "listened")} to its elements where the row asks otherwise: {built.GetType().GetProperty("WhyElementsAreNotObservedDirectly", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(built)}");
            return query;
        }, [5, 9, 5, 9]));

    [TestMethod]
    public void ASharedChangeMovingAPlaceObservedApartAmongOthersIsAnnouncedAsAFilterObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike(direct => PartneredAnnouncements(direct, (_, _) => { }, (byLabel, shared) =>
        {
            byLabel["y"].Other = 1;
            shared.Rank = 0;
        }));

    [TestMethod]
    [DataRow(3, null)]
    [DataRow(12, "-a -b -y -c no fault  then +y -y +c +a +b +y -c -y no fault a,b")]
    public void ChangesAfterASharedChangeInWhichAWaitingPlaceCameToBeObservedApartAreAnnouncedAsAFilterObservingEachElementAnnouncesThem(int echoes, string? announcedDirectly) =>
        AssertAnnouncedAlike(announcedDirectly, direct => PartneredAnnouncements(direct, InTurn(("-a", byLabel => ReachBeyond(byLabel, echoes))), (byLabel, shared) =>
        {
            byLabel["partner"].Rank = 10;
            byLabel["y"].Other = 0;
            byLabel["partner"].Rank = 20;
            byLabel["y"].Rank = 1;
            byLabel["c"].Other = 1;
            shared.Rank = 0;
            byLabel["y"].Other = 1;
            byLabel["partner"].Rank = -10;
            shared.Rank = 4;
            byLabel["a"].Rank = 9;
        }));

    [TestMethod]
    [DataRow(true, "-a -b -y -c no fault  then +y +a +b +c no fault a,b,y,c")]
    [DataRow(false, "-a -b -y -c no fault  then +a +b +c +y no fault a,b,y,c")]
    public void ASharedChangeAPlaceObservedApartMakesAsItIsEvaluatedForAChangeOfItsOwnIsOrderedByWhatTheTakeSeesAtItsTurnAsCodeOutsideTheTakeChangingStateInTheSamePropagationIs(bool observesElementsDirectly, string announced) =>
        Assert.AreEqual(announced, PartneredAnnouncements(observesElementsDirectly, (_, _) => { }, (byLabel, shared) =>
        {
            byLabel["y"].Other = 1;
            byLabel["partner"].OnNextRankRead(() => shared.Rank = 0);
            byLabel["partner"].Rank = 3;
        }), "a shared change a place observed apart made as it was evaluated for a change of its own was not ordered as the exception for code outside the take orders it");

    [TestMethod]
    [DataRow(10, "-a -b -y -c no fault  then never settled ")]
    [DataRow(1, "-a -b -y -c no fault  then never settled ")]
    public void AChangeAfterASharedChangeOfAPlaceObservedApartWhichNeverSettledIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int changedRank, string? announcedDirectly) =>
        AssertAnnouncedAlike(announcedDirectly, direct => PartneredAnnouncements(direct, InTurn(("-a", byLabel => ReachBeyond(byLabel, 12))), (byLabel, _) =>
        {
            byLabel["y"].Echo(1000);
            byLabel["y"].Rank = changedRank;
        }));

    [TestMethod]
    [DataRow(3, 10)]
    [DataRow(3, 1)]
    [DataRow(12, 10)]
    [DataRow(12, 1)]
    public void AHandlersLaterChangeOfAWaitingPlaceObservedApartSinceAnEarlierHandlersChangeWhichNeverSettlesIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes, int changedRank) =>
        AssertAnnouncedAlike((echoes, changedRank) switch
        {
            (12, 1) => "-a -b -y -c never settled ",
            (12, 10) => "-a -b -y -c never settled ",
            _ => null
        }, direct => PartneredAnnouncements(direct, InTurn(("-a", byLabel => ReachBeyond(byLabel, echoes)), ("-b", byLabel =>
        {
            byLabel["y"].Echo(1000);
            byLabel["y"].Rank = changedRank;
        }))));

    [TestMethod]
    [DataRow(4)]
    [DataRow(10)]
    public void AHandlersChangeOfAWaitingPlaceObservedApartIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAnnouncedAlike(direct => PartneredAnnouncements(direct, InTurn(("-a", byLabel => byLabel["y"].Rank = changedRank)), before: byLabel => byLabel["y"].Other = 1));

    [TestMethod]
    public void AHandlersChangeGivingAWaitingPlaceObservedApartAFaultIsAnnouncedAsAFilterObservingEachElementAnnouncesIt() =>
        AssertAnnouncedAlike("-a -b -y -c fault ", direct => PartneredAnnouncements(direct, InTurn(("-a", byLabel => byLabel["y"].Partner = null)), before: byLabel => byLabel["y"].Other = 1));

    [TestMethod]
    [DataRow(0, 10)]
    [DataRow(3, 10)]
    [DataRow(3, 1)]
    [DataRow(1000, 10)]
    public void AChangeOfAPlaceObservedApartWhichAnnouncesItselfIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes, int changedRank) =>
        AssertAnnouncedAlike(direct => PartneredAnnouncements(direct, (_, _) => { }, (byLabel, _) =>
        {
            byLabel["y"].Other = 1;
            byLabel["y"].Echo(echoes);
            byLabel["y"].Rank = changedRank;
        }));

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void AChangeOfAnElementFollowedItselfIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int added)
    {
        static string FollowedAnnouncements(bool observesElementsDirectly, int added)
        {
            var a = new ObservableCollection<int> { 1, 2 };
            var y = new ObservableCollection<int> { 1 };
            var b = new ObservableCollection<int> { 1, 2, 3 };
            var labels = new Dictionary<ObservableCollection<int>, string> { [a] = "a", [y] = "y", [b] = "b" };
            var source = new ObservableRangeCollection<ObservableCollection<int>>(new[] { a, y, b });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(collection => collection.Count > 2);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            var log = new List<string>();
            query.CollectionChanged += (_, e) =>
                log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<ObservableCollection<int>>() ?? []).Select(element => labels[element]))}]>[{string.Join(",", (e.NewItems?.Cast<ObservableCollection<int>>() ?? []).Select(element => labels[element]))}]");
            for (var i = 0; i < added; ++i)
                y.Add(i);
            y.Clear();
            log.Add(query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element])));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(direct => FollowedAnnouncements(direct, added));
    }

    [TestMethod]
    [DataRow(0, 4)]
    [DataRow(0, 10)]
    [DataRow(3, 4)]
    [DataRow(3, 10)]
    public void AHandlersChangeInASharedChangeOfAnElementWithOneOccurrenceObservedApartAndOneNotIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int echoes, int changedRank)
    {
        static string MixedAnnouncements(bool observesElementsDirectly, int echoes, int changedRank)
        {
            var shared = new ElementChangeClaims.Claimed(0);
            var partner = new EchoingPartnered(0);
            var a = new EchoingPartnered(5) { Partner = partner };
            var m = new EchoingPartnered(5) { Partner = partner, Other = 1 };
            var b = new EchoingPartnered(5) { Partner = partner };
            var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [m] = "m", [b] = "b" };
            var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, m, b });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            m.Other = 0;
            source.Add(m);
            var log = new List<string>();
            var done = false;
            query.CollectionChanged += (_, e) =>
            {
                log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<EchoingPartnered>() ?? []).Select(element => labels[element]))}]>[{string.Join(",", (e.NewItems?.Cast<EchoingPartnered>() ?? []).Select(element => labels[element]))}]");
                if (!done && e.Action == NotifyCollectionChangedAction.Remove && e.OldItems![0] == a)
                {
                    done = true;
                    m.Echo(echoes);
                    m.Rank = changedRank;
                }
            };
            shared.Rank = 6;
            log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element])));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike((echoes, changedRank) switch
        {
            (0, 4) => "Remove 0>-1 [a]>[] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] Remove 0>-1 [b]>[] no fault ",
            (3, 4) => "Remove 0>-1 [a]>[] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] Remove 0>-1 [b]>[] no fault ",
            _ => null
        }, direct => MixedAnnouncements(direct, echoes, changedRank));
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(1)]
    public void AChangeOfAnElementWithOneOccurrenceObservedApartAndOneNotIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int changedRank)
    {
        static string MixedAnnouncements(bool observesElementsDirectly, int changedRank)
        {
            var partner = new EchoingPartnered(0);
            var a = new EchoingPartnered(5) { Partner = partner };
            var m = new EchoingPartnered(5) { Partner = partner, Other = 1 };
            var b = new EchoingPartnered(5) { Partner = partner };
            var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [m] = "m", [b] = "b" };
            var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, m, b });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > 6);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            m.Other = 0;
            source.Add(m);
            var log = new List<string>();
            query.CollectionChanged += (_, e) =>
                log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<EchoingPartnered>() ?? []).Select(element => labels[element]))}]>[{string.Join(",", (e.NewItems?.Cast<EchoingPartnered>() ?? []).Select(element => labels[element]))}]");
            m.Rank = changedRank;
            log.Add(query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element])));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(direct => MixedAnnouncements(direct, changedRank));
    }

    /// <summary>
    /// What a projection or an ordering announces as an element occurring twice, its first occurrence observed apart and its second not, changes its rank, observing its elements itself or building an observation of each, followed by what it holds
    /// </summary>
    static string MixedQueryAnnouncements(bool observesElementsDirectly, Func<IObservableCollectionQuery<EchoingPartnered>, IDisposable> observe, int changedRank)
    {
        var partner = new EchoingPartnered(0);
        var a = new EchoingPartnered(3) { Partner = partner };
        var m = new EchoingPartnered(5) { Partner = partner, Other = 1 };
        var b = new EchoingPartnered(7) { Partner = partner };
        var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [m] = "m", [b] = "b" };
        var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, m, b });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = observe(sourceQuery);
        m.Other = 0;
        source.Add(m);
        string Describe(object? item) =>
            item switch
            {
                EchoingPartnered element => labels[element],
                ProjectedRow row => $"{labels[row.Element]}:{row.Value}",
                _ => $"{item}"
            };
        var log = new List<string> { string.Join(",", ((IEnumerable)query).Cast<object?>().Select(Describe)) };
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(Describe))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(Describe))}]");
        m.Rank = changedRank;
        log.Add(string.Join(",", ((IEnumerable)query).Cast<object?>().Select(Describe)));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(10)]
    public void AProjectionsChangeOfAnElementWithOneOccurrenceObservedApartAndOneNotIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAnnouncedAlike(direct => MixedQueryAnnouncements(direct, sourceQuery =>
        {
            var query = sourceQuery.ObserveSelect(element => new ProjectedRow(element, element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank)));
            ElementObservation.AssertObserves(query, direct);
            return query;
        }, changedRank));

    [TestMethod]
    [DataRow(1)]
    [DataRow(10)]
    public void AnOrderingsChangeOfAnElementWithOneOccurrenceObservedApartAndOneNotIsAnnouncedAsAnOrderingObservingEachElementAnnouncesIt(int changedRank) =>
        AssertAnnouncedAlike(direct => MixedQueryAnnouncements(direct, sourceQuery =>
        {
            var query = sourceQuery.ObserveOrderBy(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank));
            var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
            Assert.AreEqual(direct, built.GetType().GetField("keyListeners", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(built) is not null, "the ordering did not observe its elements as the row asks");
            return query;
        }, changedRank));

    [TestMethod]
    [DataRow(0, 10)]
    [DataRow(3, 10)]
    [DataRow(1000, 10)]
    public void AProjectionsChangeOfAPlaceObservedApartWhichAnnouncesItselfIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt(int echoes, int changedRank)
    {
        static string ProjectedAnnouncements(bool observesElementsDirectly, int echoes, int changedRank)
        {
            var partner = new EchoingPartnered(0);
            var a = new EchoingPartnered(3) { Partner = partner };
            var y = new EchoingPartnered(5) { Partner = partner, Other = 1 };
            var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [y] = "y" };
            var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, y });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(element => new ProjectedRow(element, element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank)));
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            var log = new List<string>();
            query.CollectionChanged += (_, e) =>
                log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<ProjectedRow?>() ?? []).Select(row => row is null ? "none" : $"{labels[row.Element]}:{row.Value}"))}]>[{string.Join(",", (e.NewItems?.Cast<ProjectedRow?>() ?? []).Select(row => row is null ? "none" : $"{labels[row.Element]}:{row.Value}"))}]");
            y.Echo(echoes);
            y.Rank = changedRank;
            log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(row => row is null ? "none" : $"{labels[row.Element]}:{row.Value}")));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(direct => ProjectedAnnouncements(direct, echoes, changedRank));
    }

    /// <summary>
    /// What a filter or a projection announces as an element occurring twice, both observed directly, comes to have its first occurrence observed apart while a handler of what that announced makes the second evaluate as before, and then changes its rank, observing its elements itself or building an observation of each, followed by what it holds
    /// </summary>
    static string BecameMixedAnnouncements(bool observesElementsDirectly, bool select)
    {
        var partner = new EchoingPartnered(5);
        var a = new EchoingPartnered(3) { Partner = partner };
        var m = new EchoingPartnered(5) { Partner = partner };
        var b = new EchoingPartnered(9) { Partner = partner };
        var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [m] = "m", [b] = "b" };
        var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, m, b, m });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = select ? (IDisposable)sourceQuery.ObserveSelect(element => new ProjectedRow(element, element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank))) : sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > 6);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        string Describe(object? item) =>
            item switch
            {
                EchoingPartnered element => labels[element],
                ProjectedRow row => $"{labels[row.Element]}:{row.Value}",
                _ => $"{item}"
            };
        var log = new List<string> { string.Join(",", ((IEnumerable)query).Cast<object?>().Select(Describe)) };
        var done = false;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(Describe))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(Describe))}]");
            if (!done)
            {
                done = true;
                m.Other = 0;
            }
        };
        m.Other = 1;
        log.Add("then");
        m.Rank = 10;
        log.Add(string.Join(",", ((IEnumerable)query).Cast<object?>().Select(Describe)));
        return string.Join(" ", log);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeOfAnElementWhoseFirstOccurrenceCameToBeObservedApartWhileItsSecondDidNotIsAnnouncedAsAQueryObservingEachElementAnnouncesIt(bool select) =>
        AssertAnnouncedAlike(select switch
        {
            false => "b Add -1>0 []>[m] Add -1>2 []>[m] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] then Add -1>0 []>[m] Add -1>2 []>[m] m,b,m",
            true => "a:3,m:5,b:9,m:5 Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] Replace 1>1 [m:10]>[m:5] Replace 3>3 [m:10]>[m:5] then Replace 1>1 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] a:3,m:10,b:9,m:10"
        }, direct => BecameMixedAnnouncements(direct, select));

    [TestMethod]
    [DataRow(0, 5)]
    [DataRow(40, 5)]
    [DataRow(0, 0)]
    [DataRow(40, 0)]
    public void AGettersChangeInASharedChangeMakingTheFirstOccurrenceOfAnElementObservedApartIsAnnouncedAsAFilterObservingEachElementAnnouncesIt(int between, int partnerRank)
    {
        static string GetterAnnouncements(bool observesElementsDirectly, int between, int partnerRank)
        {
            var shared = new ElementChangeClaims.Claimed(0);
            var partner = new EchoingPartnered(partnerRank);
            var a = new EchoingPartnered(5) { Partner = partner };
            var m = new EchoingPartnered(5) { Partner = partner };
            var z = new EchoingPartnered(7) { Partner = partner };
            var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [m] = "m", [z] = "z" };
            var fillers = Enumerable.Range(0, between).Select(i => new EchoingPartnered(10) { Partner = partner }).ToList();
            for (var i = 0; i < fillers.Count; ++i)
                labels[fillers[i]] = $"f{i}";
            var source = new ObservableRangeCollection<EchoingPartnered>(new[] { a, m, z }.Concat(fillers).Append(m));
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank);
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            var log = new List<string>();
            query.CollectionChanged += (_, e) =>
                log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<EchoingPartnered>() ?? []).Select(element => labels[element]))}]>[{string.Join(",", (e.NewItems?.Cast<EchoingPartnered>() ?? []).Select(element => labels[element]))}]");
            z.OnNextRankRead(() => m.Other = 1);
            shared.Rank = 6;
            log.Add("then");
            m.Rank = 2;
            log.Add(NamesNeverSettling(query.OperationFault) ? "never settled" : query.OperationFault is null ? "no fault" : "fault");
            log.Add(string.Join(",", query.Select(element => labels[element]).Where(label => !label.StartsWith('f'))));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike((between, partnerRank) switch
        {
            (0, 5) => "Remove 0>-1 [a]>[] Remove 0>-1 [m]>[] Remove 1>-1 [m]>[] Add -1>0 []>[m] Add -1>2 []>[m] then no fault m,z,m",
            (40, 5) => "Remove 0>-1 [a]>[] Remove 0>-1 [m]>[] Remove 41>-1 [m]>[] Add -1>0 []>[m] Add -1>42 []>[m] then no fault m,z,m",
            _ => null
        }, direct => GetterAnnouncements(direct, between, partnerRank));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionsChangeOfAnElementArrivingTwiceInOneBatchWhoseFirstOccurrenceIsObservedApartAndChangesItBackIsAnnouncedAsAProjectionObservingEachElementAnnouncesIt(bool addedLater)
    {
        static string BatchAnnouncements(bool observesElementsDirectly, bool addedLater)
        {
            var partner = new EchoingPartnered(5);
            var a = new EchoingPartnered(3) { Partner = partner };
            var m = new EchoingPartnered(5) { Partner = partner, Other = 1 };
            var labels = new Dictionary<EchoingPartnered, string> { [a] = "a", [m] = "m" };
            m.OnNextRankRead(() => m.Other = 0);
            var source = new ObservableRangeCollection<EchoingPartnered>(addedLater ? new[] { a } : new[] { a, m, m });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(element => element.Other == 0 ? new ProjectedRow(element, element.Rank) : new ProjectedRow(element, element.Rank + element.Partner!.Rank));
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            if (addedLater)
                source.AddRange(new[] { m, m });
            string Describe(ProjectedRow? row) =>
                row is null ? "none" : $"{labels[row.Element]}:{row.Value}";
            var log = new List<string> { string.Join(",", query.Select(Describe)) };
            query.CollectionChanged += (_, e) =>
                log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<ProjectedRow?>() ?? []).Select(Describe))}]>[{string.Join(",", (e.NewItems?.Cast<ProjectedRow?>() ?? []).Select(Describe))}]");
            m.Rank = 10;
            log.Add(string.Join(",", query.Select(Describe)));
            return string.Join(" ", log);
        }
        AssertAnnouncedAlike(direct => BatchAnnouncements(direct, addedLater));
    }
}
