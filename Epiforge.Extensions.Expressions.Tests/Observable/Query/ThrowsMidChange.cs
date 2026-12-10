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
    /// A key compared by the rank it was read with, whose comparison throws while its element is told to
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
                throw new LabeledException(Owner.Label);
            if (other.Owner.ComparisonThrows())
                throw new LabeledException(other.Owner.Label);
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
        int rank = rank;
        int throwOnAdd;
        int throwOnCompare;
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
                    throw new LabeledException(Label);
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
                    throw new LabeledException(Label);
            }
        }

        public bool ComparisonThrows() =>
            ThrowsOnCompare || Interlocked.Exchange(ref throwOnCompare, 0) != 0;

        public bool EqualityThrows() =>
            Interlocked.Exchange(ref throwOnEquals, 0) != 0;

        public override bool Equals(object? obj) =>
            EqualityThrows() ? throw new LabeledException(Label) : base.Equals(obj);

        public override int GetHashCode() =>
            base.GetHashCode();

        public void ThrowOnNextAdd() =>
            Volatile.Write(ref throwOnAdd, 1);

        public void ThrowOnNextCompare() =>
            Volatile.Write(ref throwOnCompare, 1);

        public void ThrowOnNextEquals() =>
            Volatile.Write(ref throwOnEquals, 1);

        public void ThrowOnNextRemove() =>
            Volatile.Write(ref throwOnRemove, 1);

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

    /// <summary>
    /// An ordering whose source resets to, or gains, an element whose key's comparison throws finishes the change, raises it, counts the elements, and follows them once the comparison stops throwing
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
        var throwing = new Labeled("t", 5) { ThrowsOnCompare = true };
        var thrown = Caught(change == "reset" ? () => source.Reset(new[] { new Labeled("c", 2), throwing, new Labeled("d", 4) }) : () => source.Add(throwing));
        Assert.AreEqual("t", LabelOf(thrown), "the change did not throw what the comparison threw");
        Assert.AreEqual(3, query.Count, "the ordering does not count what its source holds");
        Assert.IsTrue(raised.Contains(change == "reset" ? NotifyCollectionChangedAction.Reset : NotifyCollectionChangedAction.Add), $"the ordering did not raise the change; it raised [{string.Join(", ", raised)}]");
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
            unheard.ThrowOnNextAdd();
            Assert.AreEqual("u", LabelOf(Caught(() => source.Add(unheard))), "the arrival did not throw, so this row does not try what it is for");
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
        inners[1].ThrowOnLastRemove();
        var replacement = new QueryTeardownPastThrows.Inner([4, 5]);
        var thrown = Caught(change == "reset" ? () => source.Reset(new[] { replacement }) : () => source.RemoveAt(1));
        Assert.IsInstanceOfType<QueryTeardownPastThrows.InnerRemovalException>(thrown, "letting go of the inner collection did not throw, so this row does not try what it is for");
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
    /// Where letting go of two values throws, the first is what is thrown; the query finishes the change, raises it, counts what it holds and takes no fault
    /// </summary>
    [TestMethod]
    [DataRow("dictionary made a collection", "dispose")]
    [DataRow("dictionary made a collection", "reset")]
    [DataRow("collection made a dictionary", "dispose")]
    [DataRow("collection made a dictionary", "reset")]
    public void WhereLettingGoOfTwoValuesThrowsTheFirstIsThrown(string kind, string change)
    {
        var values = new[] { new Labeled("a", 1), new Labeled("b", 2), new Labeled("c", 3) };
        values[0].ThrowOnNextRemove();
        values[2].ThrowOnNextRemove();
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
        Assert.AreEqual("a", LabelOf(thrown), "what was thrown was not what letting go of the first value threw");
        for (var i = 0; i < values.Length; ++i)
            Assert.AreEqual(0, values[i].HandlerCount, $"something kept a handler on value {values[i].Label}");
    }

    /// <summary>
    /// Where two elements refuse their handlers as they arrive, together or in a reset, the first refusal is what is thrown; the query finishes the change, raises it, counts what it holds and takes no fault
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
            arriving[0].ThrowOnNextAdd();
            arriving[2].ThrowOnNextAdd();
            var thrown = Caught(change == "batch" ? () => source.AddRange(arriving) : () => source.Reset(arriving));
            Assert.AreEqual("x", LabelOf(thrown), "what was thrown was not what the first refusal threw");
            Assert.AreEqual(change == "batch" ? 5 : 3, ((IEnumerable)query).Cast<object>().Count(), "the query does not count what it holds");
            Assert.IsTrue(raised.Contains(change == "batch" ? NotifyCollectionChangedAction.Add : NotifyCollectionChangedAction.Reset), $"the query did not raise the change; it raised [{string.Join(", ", raised)}]");
            Assert.IsNull((query as IObservableCollectionQuery<Labeled>)?.OperationFault ?? (query as IObservableCollectionQuery<int>)?.OperationFault, "the query took a fault");
        }
    }

    /// <summary>
    /// A query observing its elements itself, whose source removes elements whose evaluation faulted while comparing a faulted element throws, lets go of every element removed, finishes the change, raises it, counts what it holds, keeps its fault right, throws what the comparison threw, and follows its source afterward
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
            p.ThrowOnNextEquals();
            var thrown = Caught(change == "range" ? () => source.RemoveRange(1, removing.Length) : () => source.RemoveAt(1));
            Assert.AreEqual("p", LabelOf(thrown), "the change did not throw what comparing the faulted element threw");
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
    /// A query observing its elements itself, whose faulted element changes to evaluate without a fault while comparing that element throws, takes the change, keeps its fault right, throws what the comparison threw, and follows the element afterward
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
            p.ThrowOnNextEquals();
            var thrown = Caught(() => p.Rank = 2);
            Assert.AreEqual("p", LabelOf(thrown), "the change of the element did not throw what comparing it threw");
            Assert.AreEqual(kind == "where" ? "a,p,b" : "1,2,3", held(), "the query did not take the change of the element whose comparison threw");
            Assert.IsNull(fault(), "the query kept the fault of an element which no longer faults");
            p.Rank = 0;
            Assert.AreEqual(kind == "where" ? "a,b" : "1,0,3", held(), "the query does not follow the element after the change");
        }
    }

    /// <summary>
    /// A selection observing its elements itself, whose element's result changes while comparing the old result with the new throws, takes the new result, raises its replacement, throws what the comparison threw, and follows the element afterward
    /// </summary>
    [TestMethod]
    public void ASelectionTakesTheNewResultOfAnElementThoughComparingResultsThrows()
    {
        var p = new Labeled("p", 2);
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), p, new Labeled("b", 3) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(labeled => labeled.Key);
        var raised = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) => raised.Add(e.Action);
        p.ThrowOnNextEquals();
        var thrown = Caught(() => p.Rank = 5);
        Assert.AreEqual("p", LabelOf(thrown), "the change of the element did not throw what comparing its results threw");
        Assert.AreEqual("1,5,3", string.Join(",", query.Select(key => key.Rank)), "the selection kept the result it had");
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
    /// An ordering whose element's key changes to one whose comparison throws, outside any change of its source, places the element all the same, counts it, throws what the comparison threw, and follows the element once its key compares again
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
        moving.ThrowsOnCompare = true;
        Assert.AreEqual("x", LabelOf(Caught(() => moving.Rank = 0)), "the key change did not throw what the comparison threw");
        Assert.AreEqual(3, query.Count, "the ordering does not count every element");
        Assert.IsTrue(query.Contains(moving), "the ordering lost the element whose comparison threw");
        moving.ThrowsOnCompare = false;
        moving.Rank = 2;
        Assert.AreEqual("a,x,b", Labels(query), "the ordering does not follow the element once its key compares again");
        source.RemoveRange(0, 2);
        Assert.AreEqual("x", Labels(query), "the ordering does not hold what its source does");
    }

    /// <summary>
    /// An ordering whose element's key changes outside any change of its source, a comparison throwing as the element is placed and a handler throwing as the placement is announced, throws what the comparison threw, since it threw first, and leaves nothing for a later change of its source to throw
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AKeyChangeThrowsWhatItsComparisonThrewThoughAHandlerThrowsAfter(bool observesElementsDirectly)
    {
        var placing = new Labeled("x", -1);
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("a", 1), new Labeled("b", 3), placing });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Key);
        Assert.AreEqual(2, query.Count, "the element whose key faults was not withheld, so this row does not try what it is for");
        var thrownByHandler = false;
        query.CollectionChanged += (_, e) =>
        {
            if (!thrownByHandler)
            {
                thrownByHandler = true;
                throw new HandlerException();
            }
        };
        placing.ThrowOnNextCompare();
        var thrown = Caught(() => placing.Rank = 0);
        Assert.IsTrue(thrownByHandler, "no handler threw as the placement was announced, so this row does not try what it is for");
        Assert.AreEqual("x", LabelOf(thrown), "the key change did not throw what the comparison threw first");
        Assert.IsNull(Caught(() => source.Add(new Labeled("c", 7))), "a later change of the source threw");
        placing.Rank = 5;
        Assert.AreEqual("a,b,x,c", Labels(query), "the ordering does not hold what its source does");
    }

    /// <summary>
    /// An ordering whose element's key changes outside any change of its source, a comparison throwing as the element is placed, throws what the comparison threw to whatever changed the key, though another thread changes the source after the ordering lets go of its lock and before the key change throws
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
        Assert.AreEqual("x", LabelOf(thrown), "the key change did not throw what its comparison threw");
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
        unheard.ThrowOnNextAdd();
        Assert.AreEqual("u", LabelOf(Caught(() => source.Add(unheard))), "the arrival did not throw, so this row does not try what it is for");
        unheard.Rank = 3;
        unheard.ThrowsOnCompare = true;
        var reads = tally.Reads;
        var thrown = Caught(() => source.Add(unheard));
        Assert.AreEqual("u", LabelOf(thrown), "the first key's comparison did not throw as the element was heard again, so this row does not try what it is for");
        Assert.AreNotEqual(reads, tally.Reads, "the second key of the element heard again was not evaluated again, the first key's comparison having thrown");
    }

    /// <summary>
    /// An ordering by two members of its elements, observing its elements itself, whose element changed both while nothing listened to it takes the change of the second once it listens to the element, though a handler throws as the first's change moves the element, and that exception reaches whatever made the change
    /// </summary>
    [TestMethod]
    public void AnOrderingTakesTheSecondKeysChangeOfAnElementHeardAgainThoughAHandlerThrowsAsTheFirstsMovesIt()
    {
        var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("p", 1) { Tier = 1 }, new Labeled("q", 1) { Tier = 5 }, new Labeled("s", 5) { Tier = 5 } });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy((labeled => (IComparable)labeled.Rank, false), (labeled => (IComparable)labeled.Tier, false));
        var unheard = new Labeled("x", 9) { Tier = 9 };
        unheard.ThrowOnNextAdd();
        Assert.AreEqual("x", LabelOf(Caught(() => source.Add(unheard))), "the arrival did not throw, so this row does not try what it is for");
        unheard.Rank = 1;
        unheard.Tier = 3;
        var thrownByHandler = false;
        query.CollectionChanged += (_, e) =>
        {
            if (!thrownByHandler && e.Action == NotifyCollectionChangedAction.Move)
            {
                thrownByHandler = true;
                throw new HandlerException();
            }
        };
        var thrown = Caught(() => source.Add(unheard));
        Assert.IsInstanceOfType<HandlerException>(thrown, $"moving the element heard again did not throw to the change, so this row does not try what it is for; {thrown?.GetType().Name ?? "nothing"} was thrown");
        Assert.AreEqual("p,x,x,q,s", Labels(query), "the ordering did not take the change of the second key of the element heard again, a handler having thrown as the first key's change moved it");
    }

    /// <summary>
    /// Two elements which changed while nothing listened to them are both evaluated again once listened to, though announcing the first's change throws, and that exception reaches whatever made the change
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
            u.ThrowOnNextAdd();
            Caught(() => source.Add(u));
            v.ThrowOnNextAdd();
            Caught(() => source.Add(v));
            u.Rank = -1;
            v.Rank = -2;
            var thrownByHandler = false;
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            {
                if (!thrownByHandler && e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace)
                {
                    thrownByHandler = true;
                    throw new HandlerException();
                }
            };
            var thrown = Caught(() => source.AddRange(new[] { u, v }));
            Assert.IsInstanceOfType<HandlerException>(thrown, $"announcing the first element's change did not throw to the change, so this row does not try what it is for; {thrown?.GetType().Name ?? "nothing"} was thrown");
            Assert.AreEqual(kind == "where" ? "a,b" : "1,3,-1,-2,-1,-2", kind == "where" ? Labels((IEnumerable<Labeled>)query) : string.Join(",", (IEnumerable<int>)query), "an element heard again was not evaluated again, announcing the first having thrown");
        }
    }

    /// <summary>
    /// A comparison which throws as an ordering follows a change of many elements, at any place among them, is taken as finding the keys equal without the sort rejecting the comparer, and the change finishes
    /// </summary>
    [TestMethod]
    [DataRow("reset")]
    [DataRow("add")]
    public void AnOrderingSortsManyElementsThoughAComparisonThrowsWhereverTheElementStands(string change)
    {
        for (var place = 0; place < 30; ++place)
        {
            var source = new ObservableRangeCollection<Labeled>(new[] { new Labeled("first", 1000) });
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveOrderBy(labeled => (IComparable)labeled.Key);
            var arriving = new Labeled[30];
            for (var i = 0; i < arriving.Length; ++i)
                arriving[i] = new Labeled(i == place ? "t" : $"e{i}", (i * 7919) % 31) { ThrowsOnCompare = i == place };
            var thrown = Caught(change == "reset" ? () => source.Reset(arriving) : () => source.AddRange(arriving));
            Assert.AreEqual("t", LabelOf(thrown), $"with the throwing element at {place}, the change threw {thrown}");
            Assert.AreEqual(change == "reset" ? 30 : 31, query.Count, $"with the throwing element at {place}, the ordering does not count what its source holds");
        }
    }
}
