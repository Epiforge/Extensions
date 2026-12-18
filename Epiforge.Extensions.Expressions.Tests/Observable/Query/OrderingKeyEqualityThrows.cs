namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An ordering whose key compares equal to a key of another type by throwing, compared between an ordering observing its elements itself and one building an observation of each key of each element
/// </summary>
[TestClass]
public class OrderingKeyEqualityThrows
{
    /// <summary>
    /// A key of a rank, ordered before every <see cref="Unranked"/>, whose equality casts what it is compared with and so throws for an <see cref="Unranked"/>
    /// </summary>
    public sealed class Ranked(int rank) :
        IComparable
    {
        public int Rank { get; } = rank;

        public int CompareTo(object? obj) =>
            obj switch
            {
                Ranked ranked => Rank.CompareTo(ranked.Rank),
                Unranked => -1,
                _ => 1
            };

        public override bool Equals(object? obj) =>
            Rank == ((Ranked)obj!).Rank;

        public override int GetHashCode() =>
            Rank;

        public override string ToString() =>
            $"{Rank}";
    }

    /// <summary>
    /// A key of no rank, ordered after every <see cref="Ranked"/>, whose equality never throws
    /// </summary>
    public sealed class Unranked :
        IComparable
    {
        public int CompareTo(object? obj) =>
            obj is Unranked ? 0 : 1;

        public override bool Equals(object? obj) =>
            obj is Unranked;

        public override int GetHashCode() =>
            0;

        public override string ToString() =>
            "-";
    }

    /// <summary>
    /// An element with a rank, which can do something once as it is next read, a flag, and a key of its rank where it is flagged and of no rank where it is not, which can also do something once as it is next read
    /// </summary>
    public sealed class Item(string label, int rank, bool flag) :
        INotifyPropertyChanged
    {
        bool flag = flag;
        Action? onKeyRead;
        Action? onRankRead;
        int rank = rank;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public IComparable Key
        {
            get
            {
                if (Interlocked.Exchange(ref onKeyRead, null) is { } reading)
                    reading();
                return flag ? new Ranked(rank) : new Unranked();
            }
        }

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Has the next read of <see cref="Key"/> do the specified thing before yielding the key
        /// </summary>
        public void OnNextKeyRead(Action reading) =>
            Volatile.Write(ref onKeyRead, reading);

        /// <summary>
        /// Has the next read of <see cref="Rank"/> do the specified thing before yielding the rank
        /// </summary>
        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public override string ToString() =>
            Label;
    }

    static string Attempt(Action act)
    {
        try
        {
            act();
            return "none";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    static string Labels(IEnumerable<Item> ordering) =>
        string.Join(",", ordering.Select(item => item.Label));

    /// <summary>
    /// Makes an element's key, which reads only the element, change from a rank to no rank, which compares the two by throwing, by itself or from a getter read for an element arriving, then gives the element its rank back and a rank which belongs first, writing what was thrown to the setters and the operation fault, and asserting that the ordering holds its elements by their ranks
    /// </summary>
    static void AssertMovesAfterThrowingEquality(bool observesElementsDirectly, bool asAnotherArrives)
    {
        var a = new Item("a", 1, true);
        var b = new Item("b", 2, true);
        var c = new Item("c", 3, true);
        var source = new ObservableRangeCollection<Item>([a, b, c]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Key);
        OrderingObservedDirectly.AssertObserves(query, observesElementsDirectly);
        var unflagged = "not reached";
        var arrived = "none";
        if (asAnotherArrives)
        {
            var d = new Item("d", 4, true);
            d.OnNextKeyRead(() => unflagged = Attempt(() => c.Flag = false));
            arrived = Attempt(() => source.Add(d));
        }
        else
            unflagged = Attempt(() => c.Flag = false);
        var afterUnflagged = $"{Labels(query)} fault {query.OperationFault?.GetType().Name ?? "none"}";
        var flagged = Attempt(() => c.Flag = true);
        var ranked = Attempt(() => c.Rank = 0);
        Console.WriteLine($"{(observesElementsDirectly ? "observing elements directly" : "by an observation of each key")}, {(asAnotherArrives ? "as another arrives" : "by itself")}: unflagging threw {unflagged}, the arrival threw {arrived}, then held {afterUnflagged}; flagging again threw {flagged}; ranking first threw {ranked}; holds {Labels(query)} fault {query.OperationFault?.GetType().Name ?? "none"}");
        Assert.AreEqual(asAnotherArrives ? "c,a,b,d" : "c,a,b", Labels(query), "once a key's equality threw, the element did not move as its key changed again");
        Assert.AreEqual("none", ranked, "a change of the element after its key's equality threw was not taken cleanly");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementTakenAtOnceMovesOnceItsKeysEqualityHasThrown(bool observesElementsDirectly) =>
        AssertMovesAfterThrowingEquality(observesElementsDirectly, false);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementClaimedByItsThreadAsAnotherArrivesMovesOnceItsKeysEqualityHasThrown(bool observesElementsDirectly) =>
        AssertMovesAfterThrowingEquality(observesElementsDirectly, true);
    /// <summary>
    /// Makes a change of what the key shares within a shared change, from a getter read for the first element as it is evaluated, leave a later element not yet evaluated with no rank, which compares by throwing, then gives every element its rank back in reverse, writing what was thrown and the operation fault, and asserting that the ordering holds its elements by their ranks
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementAGetterLeavesWithNoRankWithinASharedChangeMovesOnceItsKeysEqualityHasThrown(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Item("a", 1, true);
        var b = new Item("b", 5, true);
        var c = new Item("c", 9, true);
        var source = new ObservableRangeCollection<Item>([a, b, c]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Rank >= shared.Rank ? (IComparable)new Ranked(item.Rank) : new Unranked());
        OrderingObservedDirectly.AssertObserves(query, observesElementsDirectly);
        var nested = "not reached";
        a.OnNextRankRead(() => nested = Attempt(() => shared.Rank = 7));
        var outer = Attempt(() => shared.Rank = 1);
        var afterShared = $"{Labels(query)} fault {query.OperationFault?.GetType().Name ?? "none"}";
        var reset = Attempt(() => shared.Rank = 0);
        var reranked = Attempt(() =>
        {
            a.Rank = 30;
            b.Rank = 20;
            c.Rank = 10;
        });
        Console.WriteLine($"{(observesElementsDirectly ? "observing elements directly" : "by an observation of each key")}: the getter's change threw {nested}, the shared change threw {outer}, then held {afterShared}; the reset threw {reset}; reranking threw {reranked}; holds {Labels(query)} fault {query.OperationFault?.GetType().Name ?? "none"}");
        Assert.AreEqual("c,b,a", Labels(query), "once a key's equality threw within a shared change, an element did not move as its key changed again");
        Assert.AreEqual("none", reranked, "changes of the elements after a key's equality threw within a shared change were not taken cleanly");
    }

    /// <summary>
    /// Makes a handler of the first move a shared change commits change what the key shares back, which gives an element still to be committed, noted with no rank, its rank again and so compares by throwing, writing what was thrown and the operation fault, and asserting that the ordering holds its elements by the keys they have
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementStillToBeCommittedWhoseKeysEqualityThrowsWithinASharedChangeIsHeldByTheKeyItHas(bool observesElementsDirectly)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Item("a", 1, true);
        var b = new Item("b", 5, true);
        var c = new Item("c", 9, true);
        var source = new ObservableRangeCollection<Item>([a, b, c]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(item => item.Rank >= shared.Rank ? (IComparable)new Ranked(item.Rank) : new Unranked());
        OrderingObservedDirectly.AssertObserves(query, observesElementsDirectly);
        var nested = "not reached";
        var done = false;
        query.CollectionChanged += (_, e) =>
        {
            if (done)
                return;
            done = true;
            nested = Attempt(() => shared.Rank = 0);
        };
        var outer = Attempt(() => shared.Rank = 6);
        var afterShared = $"{Labels(query)} fault {query.OperationFault?.GetType().Name ?? "none"}";
        var reranked = Attempt(() =>
        {
            a.Rank = 30;
            b.Rank = 20;
            c.Rank = 10;
        });
        Console.WriteLine($"{(observesElementsDirectly ? "observing elements directly" : "by an observation of each key")}: the handler's change threw {nested}, the shared change threw {outer}, then held {afterShared}; reranking threw {reranked}; holds {Labels(query)} fault {query.OperationFault?.GetType().Name ?? "none"}");
        Assert.AreEqual("a,b,c", afterShared.Split(' ')[0], "once a key's equality threw within a shared change, the ordering did not hold its elements by the keys they have");
        Assert.AreEqual("c,b,a", Labels(query), "once a key's equality threw within a shared change, an element did not move as its key changed again");
        Assert.AreEqual("none", reranked, "changes of the elements after a key's equality threw within a shared change were not taken cleanly");
    }

    static string DescribeFault(Exception? fault) =>
        fault switch
        {
            null => "none",
            AggregateException aggregate => $"[{string.Join(" / ", aggregate.InnerExceptions.Select(DescribeFault))}]",
            EvaluationFaultException evaluation => $"{evaluation.Element}: {DescribeFault(evaluation.InnerException)}",
            _ => $"{fault.GetType().Name} {fault.Message}"
        };

    /// <summary>
    /// What an ordering makes of a key whose equality throws as a change of the specified kind compares it: what the setters threw, what the ordering held and its operation fault, then what it holds and its operation fault once every key compares cleanly again
    /// </summary>
    static string FaultedAndRestored(bool observesElementsDirectly, string scenario)
    {
        var shared = new ElementChangeClaims.Claimed(0);
        var a = new Item("a", 1, true);
        var b = new Item("b", 5, true);
        var c = new Item("c", 9, true);
        var source = new ObservableRangeCollection<Item>([a, b, c]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var bySharedRank = scenario is "shared" or "getter within shared";
        using var query = scenario == "claimed by two keys"
            ? sourceQuery.ObserveOrderBy((item => item.Key, false), (item => item.Label, false))
            : bySharedRank
                ? sourceQuery.ObserveOrderBy(item => item.Rank >= shared.Rank ? (IComparable)new Ranked(item.Rank) : new Unranked())
                : sourceQuery.ObserveOrderBy(item => item.Key);
        OrderingObservedDirectly.AssertObserves(query, observesElementsDirectly);
        string thrown;
        switch (scenario)
        {
            case "claimed as another arrives":
                var d = new Item("d", 12, true);
                var arriving = "not reached";
                d.OnNextKeyRead(() => arriving = Attempt(() => c.Flag = false));
                thrown = $"{Attempt(() => source.Add(d))}/{arriving}";
                break;
            case "shared":
                thrown = Attempt(() => shared.Rank = 6);
                break;
            case "getter within shared":
                var nested = "not reached";
                a.OnNextRankRead(() => nested = Attempt(() => shared.Rank = 7));
                thrown = $"{Attempt(() => shared.Rank = 1)}/{nested}";
                break;
            default:
                thrown = Attempt(() => c.Flag = false);
                break;
        }
        var faulted = $"threw {thrown}; held {Labels(query)}; fault {DescribeFault(query.OperationFault)}";
        var restoring = bySharedRank ? Attempt(() => shared.Rank = 0) : Attempt(() => c.Flag = true);
        var described = $"{faulted} | restoring threw {restoring}; held {Labels(query)}; fault {DescribeFault(query.OperationFault)}";
        Console.WriteLine($"{(observesElementsDirectly ? "observing elements directly" : "by an observation of each key")}, {scenario}: {described}");
        return described;
    }

    [TestMethod]
    [DataRow("at once")]
    [DataRow("claimed as another arrives")]
    [DataRow("claimed by two keys")]
    [DataRow("shared")]
    [DataRow("getter within shared")]
    public void AKeysEqualityWhichThrowsFaultsTheElementObservingElementsDirectlyAsObservingEachKey(string scenario)
    {
        var observingEachKey = FaultedAndRestored(false, scenario);
        var observingDirectly = FaultedAndRestored(true, scenario);
        if (scenario == "getter within shared")
            Assert.AreEqual("threw none/none; held c,a,b; fault none | restoring threw none; held a,b,c; fault none", observingDirectly, "observing its elements itself, the ordering did not hold at rest what a fresh build holds, the fault of its key's equality clearing as the change it was handed is evaluated without an old key");
        else
            Assert.AreEqual(observingEachKey, observingDirectly, "observing its elements itself, the ordering did not make of a key whose equality throws what one observing each key makes of it");
        StringAssert.DoesNotMatch(observingDirectly.Split(';')[0], new System.Text.RegularExpressions.Regex("Exception"), "a setter threw where the ordering should have faulted the element");
        StringAssert.EndsWith(observingDirectly, "fault none", "the element did not come back without a fault once its key compared cleanly again");
    }
}