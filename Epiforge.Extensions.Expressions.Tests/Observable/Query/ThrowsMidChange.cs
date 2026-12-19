namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query whose source changes while an element's accessor or key throws finishes the change: it holds what its source does, raises the change, keeps its count and fault right, and throws the first exception once it has
/// </summary>
[TestClass]
public class ThrowsMidChange
{
    public sealed class LabeledException(string label) :
        Exception($"{label} threw")
    {
        public string Label { get; } = label;
    }

    /// <summary>
    /// A key compared by the rank it was read with, whose comparison throws while its element is told to, from its own CompareTo and, unless its element is told otherwise, from the CompareTo of a key compared with it
    /// </summary>
    public sealed class LabeledKey(int rank, Labeled owner) :
        IComparable
    {
        public Labeled Owner { get; } = owner;

        public int Rank { get; } = rank;

        public int CompareTo(object? obj)
        {
            var other = (LabeledKey)obj!;
            if (Owner.ComparisonThrows())
                throw Owner.ComparisonThrew();
            if (!other.Owner.ThrowsOnlyFromItsOwnCompare && other.Owner.ComparisonThrows())
                throw other.Owner.ComparisonThrew();
            return Rank.CompareTo(other.Rank);
        }

        public override bool Equals(object? obj) =>
            Owner.EqualityThrows() ? throw new LabeledException(Owner.Label) : base.Equals(obj);

        public override int GetHashCode() =>
            base.GetHashCode();
    }

    /// <summary>
    /// An element named by a label, which counts its handlers and can refuse the next one added or throw as the next is removed, each exception naming it
    /// </summary>
    public sealed class Labeled(string label, int rank) :
        INotifyPropertyChanged
    {
        int handlerCount;
        PropertyChangedEventHandler? handlers;
        ThrownOnPurpose? onPurpose;
        int rank = rank;
        int throwOnAdd;
        int throwOnCompare;
        readonly List<LabeledException> comparisonsThrown = [];
        int equalsCalls;
        int throwOnEquals;
        int throwOnRemove;
        int tier;

        public int HandlerCount =>
            Volatile.Read(ref handlerCount);

        public LabeledKey Key =>
            rank < 0 ? throw new InvalidOperationException("a negative rank has no key") : new(rank, this);

        public string Label { get; } = label;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                var raising = Volatile.Read(ref handlers);
                raising?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                raising?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public bool ThrowsOnCompare { get; set; }

        /// <summary>
        /// Gets or sets whether comparing the element's key throws only from that key's own CompareTo, as a key type whose comparison faults for something of its own does, leaving a key compared with it to compare as usual
        /// </summary>
        public bool ThrowsOnlyFromItsOwnCompare { get; set; }

        public int Tier
        {
            get => tier;
            set
            {
                tier = value;
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Tier)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref throwOnAdd, 0) != 0)
                    throw Volatile.Read(ref onPurpose)!.Keep(new LabeledException(Label), this);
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
                    throw Volatile.Read(ref onPurpose)!.Keep(new LabeledException(Label), this);
            }
        }

        public bool ComparisonThrows() =>
            ThrowsOnCompare || Interlocked.Exchange(ref throwOnCompare, 0) != 0;

        /// <summary>
        /// Gets what comparing the element's key threw each time it did, in order
        /// </summary>
        public IReadOnlyList<LabeledException> ComparisonsThrown
        {
            get
            {
                lock (comparisonsThrown)
                    return [.. comparisonsThrown];
            }
        }

        /// <summary>
        /// Makes what comparing the element's key throws, keeping it
        /// </summary>
        public LabeledException ComparisonThrew()
        {
            var thrown = new LabeledException(Label);
            lock (comparisonsThrown)
                comparisonsThrown.Add(thrown);
            return thrown;
        }

        public bool EqualityThrows() =>
            Interlocked.Exchange(ref throwOnEquals, 0) != 0;

        /// <summary>
        /// Gets how many times the element was compared by its Equals
        /// </summary>
        public int EqualsCalls =>
            Volatile.Read(ref equalsCalls);

        public override bool Equals(object? obj)
        {
            Interlocked.Increment(ref equalsCalls);
            return EqualityThrows() ? throw new LabeledException(Label) : base.Equals(obj);
        }

        public override int GetHashCode() =>
            base.GetHashCode();

        internal void ThrowOnNextAdd(ThrownOnPurpose keeping)
        {
            Volatile.Write(ref onPurpose, keeping);
            Volatile.Write(ref throwOnAdd, 1);
        }

        public void ThrowOnNextCompare() =>
            Volatile.Write(ref throwOnCompare, 1);

        public void ThrowOnNextEquals() =>
            Volatile.Write(ref throwOnEquals, 1);

        internal void ThrowOnNextRemove(ThrownOnPurpose keeping)
        {
            Volatile.Write(ref onPurpose, keeping);
            Volatile.Write(ref throwOnRemove, 1);
        }

        public override string ToString() =>
            Label;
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

    static string Labels(IEnumerable<Labeled> elements) =>
        string.Join(",", elements.Select(element => element.Label));

    static string LabelOf(Exception? thrown) =>
        thrown is LabeledException labeled ? labeled.Label : $"no labeled exception but {thrown?.GetType().Name ?? "nothing"}";

    static IEnumerable<EvaluationFaultException> FaultsIn(Exception? fault) =>
        fault switch
        {
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(FaultsIn),
            EvaluationFaultException evaluationFault => [evaluationFault],
            _ => []
        };

    /// <summary>
    /// Asserts that comparing the key of <paramref name="element"/> threw in <paramref name="call"/>, that <paramref name="thrown"/>, what the call threw, is nothing, and that the query holds the element being placed (<paramref name="placed"/>, where the row knows it) faulted with what that comparison threw, as a comparison which throws as an element is placed faults the element being placed
    /// </summary>
    static void AssertFaultedByItsComparison(IObservableCollectionQuery<Labeled> query, Labeled element, Exception? thrown, string call, Labeled? placed)
    {
        var comparisonsThrown = element.ComparisonsThrown;
        Assert.AreNotEqual(0, comparisonsThrown.Count, $"comparing the key of {element.Label} did not throw in {call}, so this row does not try what it is for");
        Assert.IsNull(thrown, $"{call} threw {thrown?.GetType().Name}: {thrown?.Message}");
        Assert.IsTrue(FaultsIn(query.OperationFault).Any(fault => (placed is null || ReferenceEquals(fault.Element, placed)) && fault.InnerException is LabeledException comparing && comparisonsThrown.Contains(comparing)), $"the query does not hold the element being placed faulted with what comparing the key of {element.Label} threw in {call}; its fault is {query.OperationFault?.ToString() ?? "none"}");
    }

    /// <summary>
    /// An ordering whose source resets to, or gains, an element whose key's own comparison throws faults that element with what it threw rather than throwing it, withholding it while every other element is placed, finishes the change, raises a reset or, for an element it withholds, nothing, counts the elements it holds, and follows them once the comparison stops throwing
    /// </summary>
    [TestMethod]
    [DataRow("reset", true)]
    [DataRow("reset", false)]
    [DataRow("add", true)]
    [DataRow("add", false)]
    public void AnOrderingFinishesAChangeInWhichAKeysComparisonThrows(string change, bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), new Labeled("b", 3) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Key);
        var raised = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) => raised.Add(e.Action);
        var throwing = new Labeled("t", 5) { ThrowsOnCompare = true, ThrowsOnlyFromItsOwnCompare = true };
        var thrown = Caught(change == "reset" ? () => source.Reset(new[] { new Labeled("c", 2), throwing, new Labeled("d", 4) }) : () => source.Add(throwing));
        AssertFaultedByItsComparison(query, throwing, thrown, "the change", throwing);
        Assert.AreEqual(2, query.Count, "the ordering does not count what its source holds but the element withheld as its comparison faulted it");
        if (change == "reset")
            Assert.IsTrue(raised.Contains(NotifyCollectionChangedAction.Reset), $"the ordering did not raise the change; it raised [{string.Join(", ", raised)}]");
        else
            Assert.AreEqual(0, raised.Count, $"the ordering announced the element it withholds; it raised [{string.Join(", ", raised)}]");
        throwing.ThrowsOnCompare = false;
        throwing.Rank = 0;
        Assert.AreEqual(change == "reset" ? "t,c,d" : "t,a,b", Labels(query), "the ordering does not follow the element once its key compares again");
    }

    /// <summary>
    /// A query observing its elements itself, to which an element arrives which refuses its handler, takes a change of that element made while nothing listened to it once the element arrives again and is listened to, for every occurrence of it
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AChangeOfAnElementMadeWhileNothingListenedToItIsTakenOnceItIsListenedTo(string kind)
    {
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), new Labeled("b", 3) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(labeled => labeled.Rank > 0),
            "select" => sourceQuery.ObserveSelect(labeled => labeled.Rank),
            _ => sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Rank)
        };
        using (query)
        {
            string held() =>
                kind == "select" ? string.Join(",", (IEnumerable<int>)query) : Labels((IEnumerable<Labeled>)query);
            var unheard = new Labeled("u", 9);
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
            onPurpose.About(unheard);
            using var reported = onPurpose.Expect();
            unheard.ThrowOnNextAdd(onPurpose);
            onPurpose.AssertReported(reported, Caught(() => source.Add(unheard)), "the arrival", 1);
            unheard.Rank = -1;
            source.Add(unheard);
            Assert.AreEqual(kind switch { "where" => "a,b", "select" => "1,3,-1,-1", _ => "u,u,a,b" }, held(), "the query does not hold, for every occurrence, the change made while nothing listened to the element");
        }
    }

    /// <summary>
    /// A flattening whose source resets, or removes an inner collection, while letting go of an inner collection throws finishes the change, raises it, and counts what it holds
    /// </summary>
    [TestMethod]
    [DataRow("reset")]
    [DataRow("remove")]
    public void AFlatteningFinishesAChangeThoughLettingGoOfAnInnerCollectionThrows(string change)
    {
        var inners = new[] { new QueryTeardownPastThrows.Inner([1]), new QueryTeardownPastThrows.Inner([2]), new QueryTeardownPastThrows.Inner([3]) };
        var source = new ObservableRangeCollection<QueryTeardownPastThrows.Inner>(inners);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelectMany(inner => inner);
        var raised = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) => raised.Add(e.Action);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(inners[1]);
        using var reported = onPurpose.Expect();
        inners[1].ThrowOnLastRemove(onPurpose);
        var replacement = new QueryTeardownPastThrows.Inner([4, 5]);
        var thrown = Caught(change == "reset" ? () => source.Reset(new[] { replacement }) : () => source.RemoveAt(1));
        onPurpose.AssertReported(reported, thrown, "letting go of the inner collection", 1);
        Assert.AreEqual(change == "reset" ? "4,5" : "1,3", string.Join(",", query), "the flattening does not hold what its source does");
        Assert.AreEqual(2, query.Count, "the flattening does not count what it holds");
        Assert.IsTrue(raised.Count != 0, "the flattening did not raise the change");
        if (change == "reset")
            for (var i = 0; i < inners.Length; ++i)
                Assert.AreEqual(0, inners[i].HandlerCount, $"the flattening kept a handler on old inner collection {i}");
        else
            Assert.AreEqual(0, inners[1].HandlerCount, "the flattening kept a handler on the inner collection removed");
    }

    static Dictionary<string, Labeled> ByLabel(params Labeled[] values) =>
        values.ToDictionary(value => value.Label);

    /// <summary>
    /// Where letting go of two values throws, what each threw is reported, the first's first, not thrown into the change; the query finishes the change, raises it, counts what it holds and takes no fault
    /// </summary>
    [TestMethod]
    [DataRow("dictionary made a collection", "dispose")]
    [DataRow("dictionary made a collection", "reset")]
    [DataRow("collection made a dictionary", "dispose")]
    [DataRow("collection made a dictionary", "reset")]
    public void WhereLettingGoOfTwoValuesThrowsTheFirstIsThrown(string kind, string change)
    {
        var values = new[] { new Labeled("a", 1), new Labeled("b", 2), new Labeled("c", 3) };
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(values[0]);
        onPurpose.About(values[2]);
        using var reported = onPurpose.Expect();
        values[0].ThrowOnNextRemove(onPurpose);
        values[2].ThrowOnNextRemove(onPurpose);
        var replacements = new[] { new Labeled("x", 7), new Labeled("y", 8) };
        Exception? thrown;
        if (kind == "dictionary made a collection")
        {
            var source = new ObservableDictionary<string, Labeled>(ByLabel(values));
            using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyDictionary(source);
            var query = sourceQuery.ObserveToCollection((key, value) => value.Rank);
            var raised = 0;
            query.CollectionChanged += (_, _) => ++raised;
            thrown = Caught(change == "dispose" ? query.Dispose : () => source.Reset(ByLabel(replacements)));
            if (change == "reset")
            {
                Assert.AreEqual(2, query.Count, "the query does not count what it holds");
                Assert.AreNotEqual(0, raised, "the query did not raise the reset");
                Assert.IsNull(query.OperationFault, "the query took a fault");
                query.Dispose();
            }
        }
        else
        {
            var source = new ObservableRangeCollection<Labeled>(values);
            using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
            var query = sourceQuery.ObserveToDictionary(labeled => labeled.Label, labeled => labeled.Rank);
            var raised = 0;
            query.CollectionChanged += (_, _) => ++raised;
            thrown = Caught(change == "dispose" ? query.Dispose : () => source.Reset(replacements));
            if (change == "reset")
            {
                Assert.AreEqual(2, query.Count, "the query does not count what it holds");
                Assert.AreNotEqual(0, raised, "the query did not raise the reset");
                Assert.IsNull(query.OperationFault, "the query took a fault");
                query.Dispose();
            }
        }
        onPurpose.AssertReported(reported, thrown, change == "dispose" ? "the Dispose" : "the reset", 2);
        Assert.AreEqual("a", LabelOf(reported.Reports[0].Exception), "what was reported first was not what letting go of the first value threw");
        for (var i = 0; i < values.Length; ++i)
            Assert.AreEqual(0, values[i].HandlerCount, $"something kept a handler on value {values[i].Label}");
    }

    /// <summary>
    /// Where two elements refuse their handlers as they arrive, together or in a reset, each refusal is reported, the first's first, not thrown into the change; the query finishes the change, raises it, counts what it holds and takes no fault
    /// </summary>
    [TestMethod]
    [DataRow("where", "batch")]
    [DataRow("select", "batch")]
    [DataRow("where", "reset")]
    [DataRow("select", "reset")]
    [DataRow("order by", "reset")]
    public void WhereTwoArrivingElementsRefuseTheirHandlersTheFirstIsThrown(string kind, string change)
    {
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), new Labeled("b", 3) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IObservableQuery query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(labeled => labeled.Rank > 0),
            "select" => sourceQuery.ObserveSelect(labeled => labeled.Rank),
            _ => sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Rank)
        };
        using (query)
        {
            var raised = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => raised.Add(e.Action);
            var arriving = new[] { new Labeled("x", 7), new Labeled("y", 8), new Labeled("z", 9) };
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
            onPurpose.About(arriving[0]);
            onPurpose.About(arriving[2]);
            using var reported = onPurpose.Expect();
            arriving[0].ThrowOnNextAdd(onPurpose);
            arriving[2].ThrowOnNextAdd(onPurpose);
            var thrown = Caught(change == "batch" ? () => source.AddRange(arriving) : () => source.Reset(arriving));
            onPurpose.AssertReported(reported, thrown, "the change", 2);
            Assert.AreEqual("x", LabelOf(reported.Reports[0].Exception), "what was reported first was not what the first refusal threw");
            Assert.AreEqual(change == "batch" ? 5 : 3, ((IEnumerable)query).Cast<object>().Count(), "the query does not count what it holds");
            Assert.IsTrue(raised.Contains(change == "batch" ? NotifyCollectionChangedAction.Add : NotifyCollectionChangedAction.Reset), $"the query did not raise the change; it raised [{string.Join(", ", raised)}]");
            Assert.IsNull((query as IObservableCollectionQuery<Labeled>)?.OperationFault ?? (query as IObservableCollectionQuery<int>)?.OperationFault, "the query took a fault");
        }
    }

    /// <summary>
    /// A query observing its elements itself, whose source removes elements whose evaluation faulted, lets go of every element removed without comparing a faulted element by its Equals, finishes the change, raises it, counts what it holds, keeps its fault right, and follows its source afterward
    /// </summary>
    [TestMethod]
    [DataRow("where", "range")]
    [DataRow("where", "single")]
    [DataRow("select", "range")]
    [DataRow("select", "single")]
    public void AQueryLetsGoOfEveryElementRemovedThoughComparingAFaultedElementThrows(string kind, string change)
    {
        var a = new Labeled("a", 1);
        var b = new Labeled("b", 3);
        var p = new Labeled("p", -1);
        var removing = change == "range" ? new[] { p, new Labeled("q", 2), new Labeled("r", -2) } : new[] { p };
        var source = new ObservableRangeCollection<Labeled>(new[] { a }.Concat(removing).Append(b));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IObservableQuery query = kind == "where" ? sourceQuery.ObserveWhere(labeled => labeled.Key.Rank > 0) : sourceQuery.ObserveSelect(labeled => labeled.Key.Rank);
        using (query)
        {
            Exception? fault() =>
                query is IObservableCollectionQuery<Labeled> filtered ? filtered.OperationFault : ((IObservableCollectionQuery<int>)query).OperationFault;
            int count() =>
                (query as IObservableCollectionQuery<Labeled>)?.Count ?? ((IObservableCollectionQuery<int>)query).Count;
            string held() =>
                kind == "where" ? Labels((IEnumerable<Labeled>)query) : string.Join(",", (IEnumerable<int>)query);
            Assert.IsNotNull(fault(), "no element faulted, so this row does not try what it is for");
            var raised = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => raised.Add(e.Action);
            var equalsCalls = p.EqualsCalls;
            if (change == "range")
                source.RemoveRange(1, removing.Length);
            else
                source.RemoveAt(1);
            Assert.AreEqual(equalsCalls, p.EqualsCalls, "removing the faulted element compared it by its Equals");
            Assert.AreEqual(kind == "where" ? "a,b" : "1,3", held(), "the query does not hold what its source does");
            Assert.AreEqual(2, count(), "the query does not count what it holds");
            if (kind == "select" || change == "range")
                Assert.IsTrue(raised.Contains(NotifyCollectionChangedAction.Remove), $"the query did not raise the removal; it raised [{string.Join(", ", raised)}]");
            Assert.IsNull(fault(), "the query kept a fault of an element removed");
            for (var i = 0; i < removing.Length; ++i)
                Assert.AreEqual(0, removing[i].HandlerCount, $"the query kept a handler on removed element {removing[i].Label}");
            source.Add(new Labeled("c", 4));
            a.Rank = 0;
            Assert.AreEqual(kind == "where" ? "b,c" : "0,3,4", held(), "the query does not follow its source after the change");
        }
    }

    /// <summary>
    /// A query observing its elements itself, whose faulted element changes to evaluate without a fault, takes the change without comparing that element by its Equals, keeps its fault right, and follows the element afterward
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void AQueryTakesAChangeOfAFaultedElementThoughComparingItThrows(string kind)
    {
        var p = new Labeled("p", -1);
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), p, new Labeled("b", 3) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IObservableQuery query = kind == "where" ? sourceQuery.ObserveWhere(labeled => labeled.Key.Rank > 0) : sourceQuery.ObserveSelect(labeled => labeled.Key.Rank);
        using (query)
        {
            Exception? fault() =>
                query is IObservableCollectionQuery<Labeled> filtered ? filtered.OperationFault : ((IObservableCollectionQuery<int>)query).OperationFault;
            string held() =>
                kind == "where" ? Labels((IEnumerable<Labeled>)query) : string.Join(",", (IEnumerable<int>)query);
            Assert.IsNotNull(fault(), "the element did not fault, so this row does not try what it is for");
            var equalsCalls = p.EqualsCalls;
            p.Rank = 2;
            Assert.AreEqual(equalsCalls, p.EqualsCalls, "taking the change of the faulted element compared it by its Equals");
            Assert.AreEqual(kind == "where" ? "a,p,b" : "1,2,3", held(), "the query did not take the change of the element whose comparison threw");
            Assert.IsNull(fault(), "the query kept the fault of an element which no longer faults");
            p.Rank = 0;
            Assert.AreEqual(kind == "where" ? "a,b" : "1,0,3", held(), "the query does not follow the element after the change");
        }
    }

    /// <summary>
    /// A selection observing its elements itself, whose element's result changes while comparing the old result with the new throws, faults the element with what the comparison threw rather than throwing it, does not take the new result, raises a replacement, and follows the element afterward
    /// </summary>
    [TestMethod]
    public void ASelectionFaultsAnElementWhoseResultsCannotBeComparedAndDoesNotTakeTheNewOne()
    {
        var p = new Labeled("p", 2);
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), p, new Labeled("b", 3) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(labeled => labeled.Key);
        var raised = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) => raised.Add(e.Action);
        p.ThrowOnNextEquals();
        var thrown = Caught(() => p.Rank = 5);
        Assert.IsNull(thrown, $"the change of the element threw {thrown}");
        var fault = FaultsIn(query.OperationFault).Single();
        Assert.AreSame(p, fault.Element, "the fault does not name the element whose results could not be compared");
        Assert.AreEqual("p", LabelOf(fault.InnerException), "the element was not faulted with what comparing its results threw");
        Assert.IsFalse(query.Any(key => key?.Rank == 5), "the selection took the result whose comparison threw");
        Assert.IsTrue(raised.Contains(NotifyCollectionChangedAction.Replace), $"the selection did not raise the replacement; it raised [{string.Join(", ", raised)}]");
        p.Rank = 7;
        Assert.AreEqual("1,7,3", string.Join(",", query.Select(key => key.Rank)), "the selection does not follow the element after the change");
    }

    public sealed class Tally
    {
        public int Reads { get; private set; }

        public int Read(int rank)
        {
            ++Reads;
            return rank;
        }
    }

    public sealed class HandlerException :
        Exception
    {
    }

    /// <summary>
    /// An ordering whose element's key changes to one whose own comparison throws, outside any change of its source, faults the element with what the comparison threw rather than throwing it, withholds the element while it is faulted, and follows the element once its key compares again
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOrderingFinishesAKeyChangeWhoseComparisonThrows(bool observesElementsDirectly)
    {
        var moving = new Labeled("x", -1);
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), new Labeled("b", 3), moving });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Key);
        Assert.AreEqual(2, query.Count, "the element whose key faults was not withheld, so this row does not try what it is for");
        moving.ThrowsOnlyFromItsOwnCompare = true;
        moving.ThrowsOnCompare = true;
        var thrown = Caught(() => moving.Rank = 0);
        AssertFaultedByItsComparison(query, moving, thrown, "the key change", moving);
        Assert.AreEqual(2, query.Count, "the ordering does not count every element but the one its comparison faulted");
        Assert.IsFalse(query.Contains(moving), "the ordering placed the element whose comparison faulted it");
        moving.ThrowsOnCompare = false;
        moving.Rank = 2;
        Assert.AreEqual("a,x,b", Labels(query), "the ordering does not follow the element once its key compares again");
        source.RemoveRange(0, 2);
        Assert.AreEqual("x", Labels(query), "the ordering does not hold what its source does");
    }

    /// <summary>
    /// An ordering whose element's key changes outside any change of its source, a comparison throwing as the element is placed, faults the element with what the comparison threw rather than throwing it to whatever changed the key, though another thread changes the source after the ordering lets go of its lock and before the key change returns
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AKeyChangeThrowsWhatItsComparisonThrewThoughAnotherThreadChangesTheSourceBeforeItDoes(bool observesElementsDirectly)
    {
        var placing = new Labeled("x", -1);
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), new Labeled("b", 3), placing });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Key);
        using var synchronized = query.ObserveUsingSyncRoot(new object());
        Assert.IsNotNull(query.OperationFault, "the element whose key faults left no fault, so this row does not try what it is for");
        var moved = false;
        var finished = false;
        Exception? thrownElsewhere = null;
        synchronized.PropertyChanged += (_, e) =>
        {
            if (!moved && e.PropertyName == nameof(IObservableCollectionQuery<Labeled>.OperationFault))
            {
                moved = true;
                var moving = Task.Run(() => Caught(() => source.Move(0, 1)));
                finished = moving.Wait(TimeSpan.FromSeconds(30));
                thrownElsewhere = finished ? moving.Result : null;
            }
        };
        placing.ThrowOnNextCompare();
        var thrown = Caught(() => placing.Rank = 0);
        Assert.IsTrue(moved, "the source was not changed on another thread after the ordering let go of its lock, so this row does not try what it is for");
        Assert.IsTrue(finished, "the change of the source on another thread did not finish");
        Assert.IsNull(thrownElsewhere, "the change of the source on another thread threw what the key change's comparison threw");
        AssertFaultedByItsComparison(query, placing, thrown, "the key change", placing);
        placing.Rank = 5;
        Assert.AreEqual("a,b,x", Labels(query), "the ordering does not hold what its source does");
    }

    /// <summary>
    /// An ordering by two keys whose element changed while nothing listened to it evaluates both keys again once it listens to the element, though a handler throws as the first key's change is announced
    /// </summary>
    [TestMethod]
    public void AnOrderingEvaluatesEveryKeyOfAnElementHeardAgainThoughTheFirstKeysComparisonThrows()
    {
        var tally = new Tally();
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 5), new Labeled("b", 30) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy((labeled => (IComparable)labeled.Key, false), (labeled => (IComparable)tally.Read(labeled.Rank), false));
        var unheard = new Labeled("u", 15);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(unheard);
        using var reported = onPurpose.Expect();
        unheard.ThrowOnNextAdd(onPurpose);
        onPurpose.AssertReported(reported, Caught(() => source.Add(unheard)), "the arrival", 1);
        unheard.Rank = 3;
        unheard.ThrowsOnCompare = true;
        var reads = tally.Reads;
        var thrown = Caught(() => source.Add(unheard));
        AssertFaultedByItsComparison(query, unheard, thrown, "the arrival by which the element was heard again", unheard);
        Assert.AreNotEqual(reads, tally.Reads, "the second key of the element heard again was not evaluated again, the first key's comparison having thrown");
    }

    /// <summary>
    /// An ordering by two members of its elements, observing its elements itself, whose element changed both while nothing listened to it takes the change of the second once it listens to the element, though a handler throws as the first's change moves the element, and that exception is reported, not thrown into whatever made the change
    /// </summary>
    [TestMethod]
    public void AnOrderingTakesTheSecondKeysChangeOfAnElementHeardAgainThoughAHandlerThrowsAsTheFirstsMovesIt()
    {
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("p", 1) { Tier = 1 }, new Labeled("q", 1) { Tier = 5 }, new Labeled("s", 5) { Tier = 5 } });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy((labeled => (IComparable)labeled.Rank, false), (labeled => (IComparable)labeled.Tier, false));
        var unheard = new Labeled("x", 9) { Tier = 9 };
        var refusing = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        refusing.About(unheard);
        using (var refused = refusing.Expect())
        {
            unheard.ThrowOnNextAdd(refusing);
            refusing.AssertReported(refused, Caught(() => source.Add(unheard)), "the arrival", 1);
        }
        unheard.Rank = 1;
        unheard.Tier = 3;
        var thrownByHandler = false;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
        {
            if (!thrownByHandler && e.Action == NotifyCollectionChangedAction.Move)
            {
                thrownByHandler = true;
                throw onPurpose.Keep(new HandlerException());
            }
        });
        var thrown = Caught(() => source.Add(unheard));
        onPurpose.AssertReported(reported, thrown, "the arrival by which the element was heard again", 1);
        Assert.AreEqual("p,x,x,q,s", Labels(query), "the ordering did not take the change of the second key of the element heard again, a handler having thrown as the first key's change moved it");
    }

    /// <summary>
    /// Two elements which changed while nothing listened to them are both evaluated again once listened to, though announcing the first's change throws, and that exception is reported, not thrown into whatever made the change
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void EveryElementHeardAgainIsEvaluatedThoughAnnouncingTheFirstThrows(string kind)
    {
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), new Labeled("b", 3) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IDisposable query = kind == "where" ? sourceQuery.ObserveWhere(labeled => labeled.Rank > 0) : sourceQuery.ObserveSelect(labeled => labeled.Rank);
        using (query)
        {
            var u = new Labeled("u", 9);
            var v = new Labeled("v", 8);
            var refusing = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
            refusing.About(u);
            refusing.About(v);
            using (refusing.Expect())
            {
                u.ThrowOnNextAdd(refusing);
                Caught(() => source.Add(u));
                v.ThrowOnNextAdd(refusing);
                Caught(() => source.Add(v));
            }
            u.Rank = -1;
            v.Rank = -2;
            var thrownByHandler = false;
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, e) =>
            {
                if (!thrownByHandler && e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace)
                {
                    thrownByHandler = true;
                    throw onPurpose.Keep(new HandlerException());
                }
            });
            var thrown = Caught(() => source.AddRange(new[] { u, v }));
            onPurpose.AssertReported(reported, thrown, "the change", 1);
            Assert.AreEqual(kind == "where" ? "a,b" : "1,3,-1,-2,-1,-2", kind == "where" ? Labels((IEnumerable<Labeled>)query) : string.Join(",", (IEnumerable<int>)query), "an element heard again was not evaluated again, announcing the first having thrown");
        }
    }

    /// <summary>
    /// A key whose own comparison throws, at any place among many elements an ordering takes in one change, faults only its own element, and only where its comparison was made as that element was placed, a comparison of it made in sorting the change's elements all at once being made again one element at a time: every element placed against it is placed, and the change finishes
    /// </summary>
    [TestMethod]
    [DataRow("reset")]
    [DataRow("add")]
    public void AnOrderingSortsManyElementsThoughAComparisonThrowsWhereverTheElementStands(string change)
    {
        var throwing = 0;
        for (var place = 0; place < 30; ++place)
        {
            var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("first", 1000) });
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Key);
            var arriving = new Labeled[30];
            for (var i = 0; i < arriving.Length; ++i)
                arriving[i] = new Labeled(i == place ? "t" : $"e{i}", (i * 7919) % 31) { ThrowsOnCompare = i == place, ThrowsOnlyFromItsOwnCompare = true };
            var thrown = Caught(change == "reset" ? () => source.Reset(arriving) : () => source.AddRange(arriving));
            Assert.IsNull(thrown, $"the change, with the throwing element at {place}, threw {thrown?.GetType().Name}: {thrown?.Message}");
            Assert.IsTrue(FaultsIn(query.OperationFault).All(fault => ReferenceEquals(fault.Element, arriving[place])), $"with the throwing element at {place}, an element other than it was faulted; the fault is {query.OperationFault?.ToString() ?? "none"}");
            var faulted = FaultsIn(query.OperationFault).Any();
            if (faulted)
            {
                ++throwing;
                AssertFaultedByItsComparison(query, arriving[place], thrown, $"the change, with the throwing element at {place},", arriving[place]);
            }
            Assert.AreEqual((change == "reset" ? 30 : 31) - (faulted ? 1 : 0), query.Count, $"with the throwing element at {place}, the ordering does not count what its source holds but the element its comparison faulted");
        }
        Assert.AreNotEqual(0, throwing, "the throwing element was never faulted as it was placed, so this row does not try what it is for");
    }

    /// <summary>
    /// An ordering holding an element whose key's own comparison comes to throw places every element arriving after it against that key, the arriving element's key being the one whose comparison is made, faulting nothing; the element whose key throws is faulted, and withheld, only once it is placed itself, as its key changes
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOrderingPlacesElementsAgainstAKeyWhoseOwnComparisonThrowsAndFaultsOnlyThatKeysElement(bool observesElementsDirectly)
    {
        var throwing = new Labeled("t", 5) { ThrowsOnlyFromItsOwnCompare = true };
        var source = new ObservableRangeCollection<Labeled>(new[] { throwing });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Key);
        throwing.ThrowsOnCompare = true;
        var thrown = Caught(() => source.AddRange(new[] { new Labeled("a", 1), new Labeled("b", 7) }));
        Assert.IsNull(thrown, $"placing elements against the key threw {thrown?.GetType().Name}: {thrown?.Message}");
        Assert.AreEqual(0, throwing.ComparisonsThrown.Count, "the key's own comparison was made as other elements were placed");
        Assert.IsNull(query.OperationFault, "an element placed against the key was faulted");
        Assert.AreEqual("a,t,b", Labels(query), "the ordering does not hold what its source does");
        thrown = Caught(() => throwing.Rank = 6);
        AssertFaultedByItsComparison(query, throwing, thrown, "the key change", throwing);
        Assert.AreEqual("a,b", Labels(query), "the ordering placed the element whose own comparison faulted it");
    }
}
