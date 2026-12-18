namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter, a projection or an ordering whose lambda reads a member a getter of which changes another element or the source itself, read as the query takes a change of its source or as it is built, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class SourceChangeGetters
{
    static void Rebuild<T>(List<T> rebuilt, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                rebuilt.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<T>());
                break;
            case NotifyCollectionChangedAction.Remove:
                rebuilt.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                break;
            case NotifyCollectionChangedAction.Replace:
                rebuilt.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                rebuilt.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<T>());
                break;
            case NotifyCollectionChangedAction.Move:
                rebuilt.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                rebuilt.InsertRange(e.NewStartingIndex, e.OldItems.Cast<T>());
                break;
            default:
                throw new InvalidOperationException("the query reset");
        }
    }

    static string Logged(NotifyCollectionChangedEventArgs e) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => $"+{string.Join(",", e.NewItems!.Cast<object>())}@{e.NewStartingIndex}",
            NotifyCollectionChangedAction.Remove => $"-{string.Join(",", e.OldItems!.Cast<object>())}@{e.OldStartingIndex}",
            NotifyCollectionChangedAction.Replace => $"~{string.Join(",", e.OldItems!.Cast<object>())}>{string.Join(",", e.NewItems!.Cast<object>())}@{e.NewStartingIndex}",
            _ => e.Action.ToString()
        };

    /// <summary>
    /// Builds a filter or a projection over the elements given, has the query enumerated first where asked, which makes the snapshot a change of its source then patches, changes the source, and asserts that the query then holds what LINQ makes of the source and that a list rebuilt from what it announced holds the same, yielding what it announced
    /// </summary>
    static string Played<T>(bool observesElementsDirectly, bool enumerateFirst, SharedChangeHolds.Paced[] start, Expression<Func<SharedChangeHolds.Paced, bool>>? predicate, Expression<Func<SharedChangeHolds.Paced, T>>? selector, Action<ObservableRangeCollection<SharedChangeHolds.Paced>> change, Func<IEnumerable<SharedChangeHolds.Paced>, IEnumerable<T>> expected)
    {
        var source = new ObservableRangeCollection<SharedChangeHolds.Paced>(start);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = predicate is not null ? (IObservableCollectionQuery<T>)(object)sourceQuery.ObserveWhere(predicate) : sourceQuery.ObserveSelect(selector!);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var rebuilt = enumerateFirst ? query.ToList() : [.. Enumerable.Range(0, query.Count).Select(i => query[i])];
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            log.Add(Logged(e));
            Rebuild(rebuilt, e);
        };
        change(source);
        var wanted = expected(source).ToList();
        var held = Enumerable.Range(0, query.Count).Select(i => query[i]).ToList();
        CollectionAssert.AreEqual(wanted, held, $"the query does not hold what its source makes, where it announced {string.Join(" ", log)}");
        CollectionAssert.AreEqual(wanted, query.ToList(), $"enumerating the query does not yield what its source makes, where it announced {string.Join(" ", log)}");
        CollectionAssert.AreEqual(wanted, rebuilt, $"a list rebuilt from what the query announced does not hold what its source makes, where it announced {string.Join(" ", log)}");
        return string.Join(" ", log);
    }

    static void AssertAlike(Func<bool, string> played) =>
        Assert.AreEqual(played(false), played(true), "observing its elements itself, the query did not announce what a query observing each element announces, in its order");

    static void AssertAlike(string? announcedDirectly, Func<bool, string> played)
    {
        if (announcedDirectly is null)
        {
            AssertAlike(played);
            return;
        }
        played(false);
        Assert.AreEqual(announcedDirectly, played(true), "observing its elements itself, the query did not announce, in its order, what it announces taking each change at its turn");
    }

    /// <summary>
    /// The soak's seed 1375: the getter of an element replacing another brings an element after it into the filter
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFiltersReplacementWhoseGetterChangesALaterElementIsTakenAsItsSourceMakesIt(bool enumerateFirst) =>
        AssertAlike(direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 5);
            var x = new SharedChangeHolds.Paced("x", 5);
            var b = new SharedChangeHolds.Paced("b", 1);
            var y = new SharedChangeHolds.Paced("y", 5);
            y.OnNextRankRead(() => b.Rank = 9);
            return Played<SharedChangeHolds.Paced>(direct, enumerateFirst, [a, x, b], paced => paced.Rank > 3, null, source => source[1] = y, source => source.Where(paced => paced.Rank > 3));
        });

    /// <summary>
    /// The soak's seed 526: the getter of an element replacing another changes what an element after it projects to
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AProjectionsReplacementWhoseGetterChangesALaterElementIsTakenAsItsSourceMakesIt(bool enumerateFirst) =>
        AssertAlike(direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 5);
            var x = new SharedChangeHolds.Paced("x", 5);
            var b = new SharedChangeHolds.Paced("b", 1);
            var y = new SharedChangeHolds.Paced("y", 6);
            y.OnNextRankRead(() => b.Rank = 9);
            return Played(direct, enumerateFirst, [a, x, b], null, paced => paced.Rank * 10, source => source[1] = y, source => source.Select(paced => paced.Rank * 10));
        });

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFiltersBatchArrivalWhoseLaterGetterChangesAnEarlierElementOfTheBatchIsTakenAsItsSourceMakesIt(bool enumerateFirst) =>
        AssertAlike(direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 5);
            var x = new SharedChangeHolds.Paced("x", 1);
            var y = new SharedChangeHolds.Paced("y", 5);
            y.OnNextRankRead(() => x.Rank = 9);
            return Played<SharedChangeHolds.Paced>(direct, enumerateFirst, [a], paced => paced.Rank > 3, null, source => source.AddRange([x, y]), source => source.Where(paced => paced.Rank > 3));
        });

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AProjectionsBatchArrivalWhoseLaterGetterChangesAnEarlierElementOfTheBatchIsTakenAsItsSourceMakesIt(bool enumerateFirst) =>
        AssertAlike(direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 5);
            var x = new SharedChangeHolds.Paced("x", 1);
            var y = new SharedChangeHolds.Paced("y", 5);
            y.OnNextRankRead(() => x.Rank = 9);
            return Played(direct, enumerateFirst, [a], null, paced => paced.Rank * 10, source => source.AddRange([x, y]), source => source.Select(paced => paced.Rank * 10));
        });

    /// <summary>
    /// The control: an insertion's getter changing a later element leaves no index stale, and is announced after the insertion on both paths
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFiltersInsertionWhoseGetterChangesALaterElementIsAnnouncedAfterTheInsertion(bool enumerateFirst) =>
        AssertAlike(direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 5);
            var b = new SharedChangeHolds.Paced("b", 1);
            var y = new SharedChangeHolds.Paced("y", 5);
            y.OnNextRankRead(() => b.Rank = 9);
            var announced = Played<SharedChangeHolds.Paced>(direct, enumerateFirst, [a, b], paced => paced.Rank > 3, null, source => source.Insert(1, y), source => source.Where(paced => paced.Rank > 3));
            Assert.AreEqual("+y@1 +b@2", announced, "the getter's change was not announced after the insertion");
            return announced;
        });

    /// <summary>
    /// The control: the element replaced is let go of before the arriving one is evaluated, so its change reaches nothing, on either path, before the fix or after it
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFiltersReplacementWhoseGetterChangesTheElementReplacedIsTakenAsItsSourceMakesIt(bool enumerateFirst) =>
        AssertAlike(direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 5);
            var x = new SharedChangeHolds.Paced("x", 5);
            var y = new SharedChangeHolds.Paced("y", 5);
            y.OnNextRankRead(() => x.Rank = 1);
            return Played<SharedChangeHolds.Paced>(direct, enumerateFirst, [a, x], paced => paced.Rank > 3, null, source => source[1] = y, source => source.Where(paced => paced.Rank > 3));
        });

    static void AssertBuiltAsItsSourceMakesIt<T>(bool observesElementsDirectly, Func<IObservableCollectionQuery<SharedChangeHolds.Paced>, IObservableCollectionQuery<T>> build, Func<IEnumerable<SharedChangeHolds.Paced>, IEnumerable<T>> expected)
    {
        var x = new SharedChangeHolds.Paced("x", 1);
        var y = new SharedChangeHolds.Paced("y", 5);
        var source = new ObservableRangeCollection<SharedChangeHolds.Paced>(new[] { x, y });
        y.OnNextRankRead(() => x.Rank = 9);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = build(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var wanted = expected(source).ToList();
        Assert.AreEqual(wanted.Count, query.Count, "the query does not count what its source makes");
        CollectionAssert.AreEqual(wanted, query.ToList(), "the query does not hold what its source makes");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFilterBuiltWhereALaterGetterChangesAnEarlierElementHoldsWhatItsSourceMakes(bool observesElementsDirectly) =>
        AssertBuiltAsItsSourceMakesIt(observesElementsDirectly, sourceQuery => sourceQuery.ObserveWhere(paced => paced.Rank > 3), source => source.Where(paced => paced.Rank > 3));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AProjectionBuiltWhereALaterGetterChangesAnEarlierElementHoldsWhatItsSourceMakes(bool observesElementsDirectly) =>
        AssertBuiltAsItsSourceMakesIt(observesElementsDirectly, sourceQuery => sourceQuery.ObserveSelect(paced => paced.Rank * 10), source => source.Select(paced => paced.Rank * 10));

    /// <summary>
    /// The review's seed 5: a filter's source resets, and the getter of a later element changes an earlier one into the filter as it is read; the filter announces the reset, and then the change, on both paths, and holds the change back until it announces it, so that a list which reads the filter again at the reset, and a filter built on it, hold what its source makes
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFiltersResetWhoseLaterGetterChangesAnEarlierElementIsAnnouncedAfterTheReset(bool observesElementsDirectly)
    {
        var a = new SharedChangeHolds.Paced("a", 5);
        var x = new SharedChangeHolds.Paced("x", 1);
        var y = new SharedChangeHolds.Paced("y", 5);
        var source = new ObservableRangeCollection<SharedChangeHolds.Paced>(new[] { a });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(paced => paced.Rank > 3);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        using var chained = query.ObserveWhere(paced => paced.Rank > 0);
        var reread = query.ToList();
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
        {
            log.Add(Logged(e));
            if (e.Action == NotifyCollectionChangedAction.Reset)
                reread = query.ToList();
            else
                Rebuild(reread, e);
        };
        y.OnNextRankRead(() => x.Rank = 9);
        source.Reset(new[] { x, y });
        var wanted = source.Where(paced => paced.Rank > 3).ToList();
        CollectionAssert.AreEqual(wanted, query.ToList(), $"the filter does not hold what its source makes, where it announced {string.Join(" ", log)}");
        CollectionAssert.AreEqual(wanted, reread, $"a list which read the filter again at its reset does not hold what its source makes, where it announced {string.Join(" ", log)}");
        CollectionAssert.AreEqual(wanted, chained.ToList(), $"a filter built on the filter does not hold what its source makes, where it announced {string.Join(" ", log)}");
        Assert.AreEqual("Reset +x@0", string.Join(" ", log), "the filter did not announce the getter's change after its reset");
    }

    /// <summary>
    /// The review's smallest case: an element arrives whose getter changes an earlier element into the filter as it is read, and a handler of the arrival's announcement changes another element out of it; a list rebuilt from what the filter announces, and a filter built on it, hold what its source makes, and the filter announces as on the other path
    /// </summary>
    [TestMethod]
    public void AFiltersArrivalWhoseGetterChangesAnEarlierElementWhileAHandlerChangesAnotherIsAnnouncedInStep() =>
        AssertAlike("+c@1 +a@0 -b@1", direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 4);
            var b = new SharedChangeHolds.Paced("b", 10);
            var c = new SharedChangeHolds.Paced("c", 8);
            var source = new ObservableRangeCollection<SharedChangeHolds.Paced>(new[] { a, b });
            using var sourceQuery = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(paced => paced.Rank >= 5 && paced.Rank % 3 != 0);
            ElementObservation.AssertObserves(query, direct);
            using var chained = query.ObserveWhere(paced => paced.Rank > 0);
            var rebuilt = query.ToList();
            var log = new List<string>();
            var handled = false;
            query.CollectionChanged += (_, e) =>
            {
                log.Add(Logged(e));
                Rebuild(rebuilt, e);
                if (!handled)
                {
                    handled = true;
                    b.Rank = 2;
                }
            };
            c.OnNextRankRead(() => a.Rank = 7);
            source.Add(c);
            var wanted = source.Where(paced => paced.Rank >= 5 && paced.Rank % 3 != 0).ToList();
            CollectionAssert.AreEqual(wanted, query.ToList(), $"the filter does not hold what its source makes, where it announced {string.Join(" ", log)}");
            CollectionAssert.AreEqual(wanted, rebuilt, $"a list rebuilt from what the filter announced does not hold what its source makes, where it announced {string.Join(" ", log)}");
            CollectionAssert.AreEqual(wanted, chained.ToList(), $"a filter built on the filter does not hold what its source makes, where it announced {string.Join(" ", log)}");
            return string.Join(" ", log);
        });

    /// <summary>
    /// An element arrives whose getter changes two earlier elements into the filter as it is read, and a handler of the first of those changes' announcements changes a later element out of it; each change is announced before the next is taken, so that a list rebuilt from what the filter announces, and a filter built on it, hold what its source makes, and the filter announces as on the other path
    /// </summary>
    [TestMethod]
    public void AFiltersArrivalWhoseGetterChangesTwoEarlierElementsWhileAHandlerOfTheFirstChangesAnotherIsAnnouncedInStep() =>
        AssertAlike("+y@1 +a@0 +b@1 -d@2", direct =>
        {
            var a = new SharedChangeHolds.Paced("a", 1);
            var b = new SharedChangeHolds.Paced("b", 1);
            var d = new SharedChangeHolds.Paced("d", 5);
            var y = new SharedChangeHolds.Paced("y", 5);
            var source = new ObservableRangeCollection<SharedChangeHolds.Paced>(new[] { a, b, d });
            using var sourceQuery = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(paced => paced.Rank > 3);
            ElementObservation.AssertObserves(query, direct);
            using var chained = query.ObserveWhere(paced => paced.Rank > 0);
            var rebuilt = query.ToList();
            var log = new List<string>();
            var handled = false;
            query.CollectionChanged += (_, e) =>
            {
                log.Add(Logged(e));
                Rebuild(rebuilt, e);
                if (!handled && e.NewItems?.Contains(a) == true)
                {
                    handled = true;
                    d.Rank = 1;
                }
            };
            y.OnNextRankRead(() =>
            {
                a.Rank = 9;
                b.Rank = 9;
            });
            source.Add(y);
            var wanted = source.Where(paced => paced.Rank > 3).ToList();
            CollectionAssert.AreEqual(wanted, query.ToList(), $"the filter does not hold what its source makes, where it announced {string.Join(" ", log)}");
            CollectionAssert.AreEqual(wanted, rebuilt, $"a list rebuilt from what the filter announced does not hold what its source makes, where it announced {string.Join(" ", log)}");
            CollectionAssert.AreEqual(wanted, chained.ToList(), $"a filter built on the filter does not hold what its source makes, where it announced {string.Join(" ", log)}");
            Assert.IsTrue(handled, "no handler changed the later element, so this row does not try what it is for");
            return string.Join(" ", log);
        });

    /// <summary>
    /// An element which counts its handlers, can do something once as its rank is next read, and refuses to be compared for equality with another
    /// </summary>
    public sealed class Grudging(string label, int rank) :
        INotifyPropertyChanged
    {
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        Action? onRankRead;
        int rank = rank;

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                var value = rank;
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                return value;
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
                    handlers -= value;
                    --handlerCount;
                }
            }
        }

        public override bool Equals(object? obj) =>
            ReferenceEquals(this, obj) ? true : throw new InvalidOperationException("compared for equality");

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(this);

        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A filter built where a later getter makes an earlier element fault, with another element faulting already and elements which refuse to be compared, either holds what its source makes or throws having let go of everything it listened to
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFilterWhoseBuildingThrowsAsAGettersChangeIsTakenLetsGoOfEverything(bool observesElementsDirectly)
    {
        var z = new Grudging("z", 0);
        var x = new Grudging("x", 5);
        var y = new Grudging("y", 5);
        var source = new ObservableRangeCollection<Grudging>(new[] { z, x, y });
        y.OnNextRankRead(() => x.Rank = 0);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IObservableCollectionQuery<Grudging>? query = null;
        try
        {
            query = sourceQuery.ObserveWhere(grudging => 10 / grudging.Rank > 0);
        }
        catch (Exception)
        {
            Assert.AreEqual(0, z.HandlerCount + x.HandlerCount + y.HandlerCount, "the filter whose building threw still listens to its elements");
            return;
        }
        using (query)
        {
            ElementObservation.AssertObserves(query, observesElementsDirectly);
            CollectionAssert.AreEqual(new[] { y }, query.ToList(), "the filter does not hold what its source makes");
            Assert.IsNotNull(query.OperationFault, "the filter holds no fault for the elements its predicate threw for");
        }
    }

    /// <summary>
    /// An element which can run something the next time its rank is read
    /// </summary>
    public sealed class Arriving(string name, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Action? onRankRead;
        int rank = rank;

        public string Name { get; } = name;

        public int Rank
        {
            get
            {
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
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

        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public override string ToString() =>
            Name;
    }

    static string Held(object query) =>
        string.Join(",", ((IEnumerable)query).Cast<object>());

    /// <summary>
    /// An element whose getter, the first time it is read, adds another element to the source, so that the other arrives within its arrival; both are held as LINQ makes them, and the first follows its team afterward
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnArrivalWithinAnArrivalLeavesTheOuterElementHeard(bool observesElementsDirectly)
    {
        var team = new Team { Rank = 1 };
        var source = new ObservableCollection<Member>();
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(member => (member.UseTeam ? member.Team!.Rank : 0) + member.Trigger > 5);
        string Expected() =>
            string.Join(",", source.Where(member => (member.UseTeam ? member.Team!.Rank : 0) + member.Trigger > 5));
        var e2 = new Member("e2") { UseTeam = false };
        var e1 = new Member("e1") { UseTeam = true, Team = team };
        e1.OnNextTriggerRead(() => source.Add(e2));
        source.Add(e1);
        Assert.AreEqual(2, source.Count, "the getter did not add the other element, so this row does not try what it is for");
        Assert.AreEqual(Expected(), Held(query), "the filter does not hold what its source makes once both arrived");
        team.Rank = 10;
        Assert.AreEqual(Expected(), Held(query), "the filter does not hold what its source makes once the team followed changed");
        e1.Team = new Team { Rank = 20 };
        Assert.AreEqual(Expected(), Held(query), "the filter does not hold what its source makes once the element came to follow another team");
    }

    /// <summary>
    /// An ordering: an element whose getter, the first time it is read, adds another element to the source; both are held as LINQ makes them, and the first follows its team afterward
    /// </summary>
    [TestMethod]
    [DataRow(false, "order by")]
    [DataRow(true, "order by")]
    public void AnArrivalWithinAnArrivalLeavesTheOuterElementHeardInAnOrdering(bool observesElementsDirectly, string kind)
    {
        var team = new Team { Rank = 1 };
        var source = new ObservableCollection<Member>();
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = kind == "select" ? (IDisposable)sourceQuery.ObserveSelect(member => (member.UseTeam ? member.Team!.Rank : 0) + member.Trigger) : sourceQuery.ObserveOrderBy(member => (member.UseTeam ? member.Team!.Rank : 0) + member.Trigger);
        string Expected() =>
            kind == "select" ? string.Join(",", source.Select(member => (member.UseTeam ? member.Team!.Rank : 0) + member.Trigger)) : string.Join(",", source.OrderBy(member => (member.UseTeam ? member.Team!.Rank : 0) + member.Trigger));
        var e2 = new Member("e2") { UseTeam = false };
        var e1 = new Member("e1") { UseTeam = true, Team = team };
        e1.OnNextTriggerRead(() => source.Add(e2));
        source.Add(e1);
        Assert.AreEqual(2, source.Count, "the getter did not add the other element, so this row does not try what it is for");
        Assert.AreEqual(Expected(), Held(query), "the query does not hold what its source makes once both arrived");
        team.Rank = 10;
        Assert.AreEqual(Expected(), Held(query), "the query does not hold what its source makes once the team followed changed");
        e1.Team = new Team { Rank = 20 };
        Assert.AreEqual(Expected(), Held(query), "the query does not hold what its source makes once the element came to follow another team");
        e1.Team.Rank = -5;
        Assert.AreEqual(Expected(), Held(query), "the query does not hold what its source makes once the team newly followed changed");
    }

    /// <summary>
    /// After taking what the lambda shares failed once, an arrival within an arrival which takes what the lambda shares leaves nothing behind once the filter is disposed of
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void AnArrivalWithinAnArrivalTakingWhatIsSharedAfterTakingItFailedLeavesNothingBehind(int depth)
    {
        var gate = new RefusingGate();
        var source = new ObservableCollection<Member>();
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(member => member.Trigger + gate.Value > 5);
        var first = new Member("a");
        source.Add(first);
        source.Remove(first);
        var refusing = new RefusingGate { RefusesNextHandler = true, Value = 10 };
        gate = refusing;
        try
        {
            source.Add(new Member("b"));
        }
        catch (InvalidOperationException)
        {
        }
        Assert.IsFalse(refusing.RefusesNextHandler, "the gate was not asked for a handler as the lambda's shared part was taken again, so this row does not try what it is for");
        var e1 = new Member("e1");
        var e2 = new Member("e2");
        var e3 = new Member("e3");
        e1.OnNextTriggerRead(() => source.Add(e2));
        if (depth > 1)
            e2.OnNextTriggerRead(() => source.Add(e3));
        source.Add(e1);
        Assert.AreEqual(2 + depth, source.Count, "the getters did not add the other elements, so this row does not try what it is for");
        Assert.AreNotEqual(0, refusing.HandlerCount, "nothing took the lambda's shared part within the arrival, so this row does not try what it is for");
        query.Dispose();
        sourceQuery.Dispose();
        Assert.AreEqual(0, refusing.HandlerCount, "the gate keeps a handler of the lambda's shared part once the filter was disposed of");
    }

    /// <summary>
    /// A gate whose next handler can be refused once by throwing, which counts the handlers it keeps
    /// </summary>
    public sealed class RefusingGate :
        INotifyPropertyChanged
    {
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        int value;

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public bool RefusesNextHandler { get; set; }

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (RefusesNextHandler)
                {
                    RefusesNextHandler = false;
                    throw new InvalidOperationException("the gate refused a handler");
                }
                handlers += value;
                Interlocked.Increment(ref handlerCount);
            }
            remove
            {
                handlers -= value;
                Interlocked.Decrement(ref handlerCount);
            }
        }
    }

    /// <summary>
    /// An element whose getter, the first time it is read, adds the element to the source again; the query holds what its source makes once the arrival is done
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    public void AnElementWhoseGetterAddsItAgainIsHeldAsItsSourceMakesIt(string kind, bool observesElementsDirectly)
    {
        var a = new Arriving("a", 1);
        var x = new Arriving("x", 6);
        var source = new ObservableRangeCollection<Arriving>([a]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = kind == "where" ? (IDisposable)sourceQuery.ObserveWhere(item => item.Rank > 3) : sourceQuery.ObserveSelect(item => item.Rank);
        var log = new List<string>();
        ((INotifyCollectionChanged)query).CollectionChanged += (_, args) => log.Add(Logged(args));
        x.OnNextRankRead(() => source.Add(x));
        source.Add(x);
        Assert.AreEqual(3, source.Count, "the getter did not add the element again, so this row does not try what it is for");
        var expected = kind == "where" ? string.Join(",", source.Where(item => item.Rank > 3)) : string.Join(",", source.Select(item => item.Rank));
        Assert.AreEqual(expected, Held(query), $"the query does not hold what its source makes once the arrival is done, where it announced {string.Join(" ", log)}");
    }

    /// <summary>
    /// An element whose getter, the first time it is read, adds another element to the source; the query holds what its source makes once the arrival is done, and its announcements replay onto what it holds
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    public void AnElementWhoseGetterAddsAnotherIsHeldAsItsSourceMakesIt(string kind, bool observesElementsDirectly)
    {
        var a = new Arriving("a", 1);
        var x = new Arriving("x", 6);
        var y = new Arriving("y", 7);
        var source = new ObservableRangeCollection<Arriving>([a]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = kind == "where" ? (IDisposable)sourceQuery.ObserveWhere(item => item.Rank > 3) : sourceQuery.ObserveSelect(item => item.Rank);
        var log = new List<string>();
        var mirror = new AnnouncementMirror<object>(((IEnumerable)query).Cast<object>(), item => item.ToString()!);
        ((INotifyCollectionChanged)query).CollectionChanged += (_, args) =>
        {
            log.Add(Logged(args));
            mirror.Apply(args, ((IEnumerable)query).Cast<object>());
        };
        x.OnNextRankRead(() => source.Add(y));
        source.Add(x);
        Assert.AreEqual(3, source.Count, "the getter did not add the other element, so this row does not try what it is for");
        var expected = kind == "where" ? string.Join(",", source.Where(item => item.Rank > 3)) : string.Join(",", source.Select(item => item.Rank));
        Assert.AreEqual(expected, Held(query), $"the query does not hold what its source makes once the arrival is done, where it announced {string.Join(" ", log)}");
        Assert.IsNull(mirror.Divergence, $"the announcements disagree with what they replay onto: {mirror.Divergence}; announced {string.Join(" ", log)}");
        Assert.AreEqual(expected, mirror.Held, $"a list replaying the announcements does not hold what the query does, where it announced {string.Join(" ", log)}");
    }

    /// <summary>
    /// An element whose getter, the first time it is read, empties the source and adds another element; the query holds what its source makes once the arrival is done, and its announcements replay onto what it holds
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    public void AnElementWhoseGetterResetsTheSourceIsHeldAsItsSourceMakesIt(string kind, bool observesElementsDirectly)
    {
        var a = new Arriving("a", 5);
        var x = new Arriving("x", 6);
        var z = new Arriving("z", 7);
        var source = new ObservableRangeCollection<Arriving>([a]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = kind == "where" ? (IDisposable)sourceQuery.ObserveWhere(item => item.Rank > 3) : sourceQuery.ObserveSelect(item => item.Rank);
        var log = new List<string>();
        var mirror = new AnnouncementMirror<object>(((IEnumerable)query).Cast<object>(), item => item.ToString()!);
        ((INotifyCollectionChanged)query).CollectionChanged += (_, args) =>
        {
            log.Add(Logged(args));
            mirror.Apply(args, ((IEnumerable)query).Cast<object>());
        };
        x.OnNextRankRead(() =>
        {
            source.Clear();
            source.Add(z);
        });
        source.Add(x);
        Assert.AreEqual(1, source.Count, "the getter did not empty the source and add the other element, so this row does not try what it is for");
        var expected = kind == "where" ? string.Join(",", source.Where(item => item.Rank > 3)) : string.Join(",", source.Select(item => item.Rank));
        Assert.AreEqual(expected, Held(query), $"the query does not hold what its source makes once the arrival is done, where it announced {string.Join(" ", log)}");
        Assert.IsNull(mirror.Divergence, $"the announcements disagree with what they replay onto: {mirror.Divergence}; announced {string.Join(" ", log)}");
        Assert.AreEqual(expected, mirror.Held, $"a list replaying the announcements does not hold what the query does, where it announced {string.Join(" ", log)}");
    }

    public sealed class Team :
        INotifyPropertyChanged
    {
        int rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// An element which may follow a team, and whose trigger, the first time it is read once armed, runs something
    /// </summary>
    public sealed class Member(string name) :
        INotifyPropertyChanged
    {
        Action? onTrigger;
        Team? team;
        bool useTeam;

        public string Name { get; } = name;

        public Team? Team
        {
            get => team;
            set
            {
                team = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Team)));
            }
        }

        public int Trigger
        {
            get
            {
                if (Interlocked.Exchange(ref onTrigger, null) is { } triggered)
                    triggered();
                return 0;
            }
        }

        public bool UseTeam
        {
            get => useTeam;
            set
            {
                useTeam = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UseTeam)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void OnNextTriggerRead(Action triggered) =>
            Volatile.Write(ref onTrigger, triggered);

        public override string ToString() =>
            Name;
    }
}
