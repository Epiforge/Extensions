namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself keeps one unit for an element, however many times it occurs: one evaluation, one set of pins and one fault, from the arrival of its first occurrence until its last leaves; each occurrence publishes for itself, a later occurrence takes what the unit last committed, and a source change that takes an occurrence away and brings it back neither forgets the unit nor pins it again
/// </summary>
[TestClass]
public class UnitsByInstance
{
    public sealed class Counted(string label, int rank) :
        INotifyPropertyChanged
    {
        bool faulty;
        int rank = rank;
        int reads;

        public bool Faulty
        {
            get => faulty;
            set
            {
                faulty = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                ++reads;
                if (faulty)
                    throw new InvalidOperationException($"{Label}'s rank cannot be read");
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int Reads =>
            reads;

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// An element equal to another by its rank, so that two instances are equal by <see cref="object.Equals(object?)"/> and are still two units
    /// </summary>
    public sealed class Equated(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public string Label { get; } = label;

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

        public override bool Equals(object? obj) =>
            obj is Equated other && other.Rank == Rank;

        public override int GetHashCode() =>
            0;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// An element which announces nothing, so that the query keeps it without listening to it, counting the reads of its rank
    /// </summary>
    public sealed class Plain(string label, int rank)
    {
        int reads;

        public string Label { get; } = label;

        public int Rank
        {
            get
            {
                ++reads;
                return rank;
            }
        }

        public int Reads =>
            reads;

        public override string ToString() =>
            Label;
    }

    static class Config
    {
        public static int Limit;
    }

    /// <summary>
    /// A value every unit reads which reads nothing of an element, and announces its changes
    /// </summary>
    public sealed class Gate(int value) :
        INotifyPropertyChanged
    {
        int value = value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static IDisposable Query(string kind, IObservableCollectionQuery<Counted> sourceQuery) =>
        kind switch
        {
            "where" => sourceQuery.ObserveWhere(counted => counted.Rank > Config.Limit),
            "select" => sourceQuery.ObserveSelect(counted => counted.Rank - Config.Limit),
            _ => sourceQuery.ObserveOrderBy(counted => (IComparable)(counted.Rank - Config.Limit))
        };

    static void AssertObserves(string kind, IDisposable query)
    {
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
    }

    static string Held(IDisposable query) =>
        string.Join(",", ((IEnumerable)query).Cast<object>());

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementTwiceInTheSourceIsReadOnceAtTheBuildAndOnceForAChange(string kind)
    {
        Config.Limit = 0;
        var a = new Counted("a", 5);
        var source = new ObservableRangeCollection<Counted>([a, a]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var before = a.Reads;
        using var query = Query(kind, sourceQuery);
        AssertObserves(kind, query);
        Assert.AreEqual(1, a.Reads - before, "an element occurring twice was read more than once at the build");
        before = a.Reads;
        a.Rank = 6;
        Assert.AreEqual(1, a.Reads - before, "an element occurring twice was read more than once for one change");
    }

    [TestMethod]
    [DataRow("where", "a,a")]
    [DataRow("select", "5,5")]
    public void ALaterOccurrenceTakesWhatTheUnitCommittedThoughAPinnedValueMoved(string kind, string expected)
    {
        Config.Limit = 0;
        var a = new Counted("a", 5);
        var source = new ObservableRangeCollection<Counted>([a]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        AssertObserves(kind, query);
        Config.Limit = 10;
        source.Add(a);
        Assert.AreEqual(expected, Held(query), "the later occurrence was evaluated again, with the value as it is now");
    }

    [TestMethod]
    [DataRow("where", false, "a")]
    [DataRow("where", true, "a,a")]
    [DataRow("select", false, "5")]
    [DataRow("select", true, "5,5")]
    public void AnElementReplacedByItselfIsNotPinnedAgain(string kind, bool twice, string expected)
    {
        Config.Limit = 0;
        var a = new Counted("a", 5);
        var source = new ObservableRangeCollection<Counted>(twice ? [a, a] : [a]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        AssertObserves(kind, query);
        Config.Limit = 10;
        source[0] = a;
        Assert.AreEqual(expected, Held(query), "an element replaced by itself pinned its value again");
    }

    [TestMethod]
    [DataRow("where", "a,a")]
    [DataRow("select", "5,5")]
    public void AnElementNotListenedToIsOneUnitHoweverOftenItOccurs(string kind, string expected)
    {
        Config.Limit = 0;
        var a = new Plain("a", 5);
        var source = new ObservableRangeCollection<Plain>([a, a]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var before = a.Reads;
        IDisposable query = kind == "where" ? sourceQuery.ObserveWhere(plain => plain.Rank > Config.Limit) : sourceQuery.ObserveSelect(plain => plain.Rank - Config.Limit);
        using (query)
        {
            ElementObservation.AssertObserves(query, true);
            Assert.AreEqual(1, a.Reads - before, "an element not listened to and occurring twice was read more than once at the build");
            Config.Limit = 10;
            source.Add(a);
            source[0] = a;
            Assert.AreEqual(expected + "," + expected.Split(',')[0], Held(query), "an occurrence of an element not listened to was evaluated again, with the value as it is now");
        }
    }

    [TestMethod]
    public void AnElementTwiceInAnOrderingWhoseKeyFaultsCountsAFaultForEachOccurrence()
    {
        Config.Limit = 0;
        var a = new Counted("a", 5);
        var b = new Counted("b", 3);
        var source = new ObservableRangeCollection<Counted>([a, a, b]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(counted => (IComparable)counted.Rank);
        OrderingObservedDirectly.AssertObserves(ordering, true);
        a.Faulty = true;
        var faults = ordering.OperationFault is AggregateException aggregate ? aggregate.InnerExceptions.Count : ordering.OperationFault is null ? 0 : 1;
        Assert.AreEqual(2, faults, $"the fault was {ordering.OperationFault?.ToString() ?? "none"}");
    }

    [TestMethod]
    [DataRow("where", "b,a")]
    [DataRow("select", "3,5")]
    public void ARangeSwappedInPlaceAfterAPinnedValueMovedIsNotPinnedAgain(string kind, string expected)
    {
        Config.Limit = 0;
        var a = new Counted("a", 5);
        var b = new Counted("b", 3);
        var source = new ObservableRangeCollection<Counted>([a, b]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        AssertObserves(kind, query);
        Config.Limit = 10;
        source.ReplaceRange(0, 2, [b, a]);
        Assert.AreEqual(expected, Held(query), "an element whose occurrence a swap took away and brought back pinned its value again");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void TwoInstancesEqualByEqualsAreTwoUnits(string kind)
    {
        var first = new Equated("first", 5);
        var second = new Equated("second", 5);
        var source = new ObservableRangeCollection<Equated>([first, second]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IDisposable query = kind == "where" ? sourceQuery.ObserveWhere(equated => equated.Rank > 4) : sourceQuery.ObserveSelect(equated => equated.Rank);
        using (query)
        {
            ElementObservation.AssertObserves(query, true);
            first.Rank = 1;
            Assert.AreEqual(kind == "where" ? "second" : "1,5", Held(query), "two instances equal by Equals shared a unit");
        }
    }

    [TestMethod]
    [DataRow("where", "remove", "Remove 1 a | Remove 0 b")]
    [DataRow("where", "self", "Remove 2 a | Remove 0 a | Remove 0 b")]
    [DataRow("select", "remove", "Replace 1 a | Replace 0 b")]
    [DataRow("select", "self", "Replace 2 a | Replace 0 a | Replace 1 b")]
    public void AUnitWhoseFirstOccurrenceLeftKeepsItsPlaceInTheOrderOfEvaluation(string kind, string change, string expected)
    {
        var a = new Counted("a", 5);
        var b = new Counted("b", 6);
        var gate = new Gate(0);
        var source = new ObservableRangeCollection<Counted>([a, b, a]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IDisposable query = kind == "where" ? sourceQuery.ObserveWhere(counted => counted.Rank > gate.Value) : sourceQuery.ObserveSelect(counted => counted.Rank - gate.Value);
        using (query)
        {
            ElementObservation.AssertObserves(query, true);
            if (change == "remove")
                source.RemoveAt(0);
            else
                source[0] = a;
            var log = new List<string>();
            ((INotifyCollectionChanged)query).CollectionChanged += (_, e) => log.Add(e.Action == NotifyCollectionChangedAction.Remove ? $"Remove {e.OldStartingIndex} {e.OldItems![0]}" : $"{e.Action} {e.NewStartingIndex} {source[e.NewStartingIndex]}");
            gate.Value = 10;
            Assert.AreEqual(expected, string.Join(" | ", log), "a unit whose first occurrence left was evaluated in a later place than the one it arrived in");
        }
    }

    [TestMethod]
    [DataRow("self")]
    [DataRow("swap")]
    public void AnOrderingWhoseSourceTakesAnOccurrenceAwayAndBringsItBackAnnouncesNothing(string change)
    {
        Config.Limit = 0;
        var a = new Counted("a", 5);
        var b = new Counted("b", 3);
        var source = new ObservableRangeCollection<Counted>([a, b]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(counted => (IComparable)counted.Rank);
        OrderingObservedDirectly.AssertObserves(ordering, true);
        var log = new List<string>();
        ordering.CollectionChanged += (_, e) => log.Add($"{e.Action} {Held(ordering)}");
        if (change == "self")
            source[0] = a;
        else
            source.ReplaceRange(0, 2, [b, a]);
        Assert.AreEqual("", string.Join(" | ", log), "the ordering announced an element that never left the source as leaving and arriving");
        Assert.AreEqual("b,a", Held(ordering));
    }

    [TestMethod]
    public void AnElementAnOrderingCouldNotListenToIsListenedToAgainAsItIsReplacedByItself()
    {
        var x = new ElementsHeardAgain.Refusing(5);
        var m = new ElementsHeardAgain.Refusing(9);
        var labels = new Dictionary<object, string> { [x] = "x", [m] = "m" };
        var source = new ObservableRangeCollection<ElementsHeardAgain.Refusing>([x]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(refusing => (IComparable)refusing.Rank);
        OrderingObservedDirectly.AssertObserves(ordering, true);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(m);
        m.OnPurpose = onPurpose;
        using var reported = onPurpose.Expect();
        m.Refuse(1);
        try
        {
            source.Add(m);
        }
        catch (ElementsHeardAgain.RefusedException)
        {
        }
        m.Rank = 1;
        source[1] = m;
        Assert.AreEqual("m,x", string.Join(",", ordering.Cast<object>().Select(item => labels[item])), "a change made while the ordering could not listen to the element was not taken as the element was replaced by itself");
        m.Rank = 20;
        Assert.AreEqual("x,m", string.Join(",", ordering.Cast<object>().Select(item => labels[item])), "an element the ordering could not listen to was not listened to again as it was replaced by itself, so a later change of it was not heard");
    }

    [TestMethod]
    [DataRow("5,6,7,8", "5,0,7,0", "Replace 1 1 | Replace 3 1")]
    [DataRow("5,6,7,8,9", "5,0,0,8,0", "Replace 1 2 | Replace 4 1")]
    [DataRow("5,6,7,8", "0,6,7,0", "Replace 0 1 | Replace 3 1")]
    public void AProjectionWhoseSourceReplacesARangeAnnouncesEachRunOfUnequalResultsByItself(string before, string after, string expected)
    {
        var source = new ObservableRangeCollection<Counted>(before.Split(',').Select((rank, i) => new Counted($"o{i}", int.Parse(rank))));
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var projection = sourceQuery.ObserveSelect(counted => counted.Rank);
        ElementObservation.AssertObserves(projection, true);
        var log = new List<string>();
        projection.CollectionChanged += (_, e) => log.Add($"{e.Action} {e.NewStartingIndex} {e.NewItems!.Count}");
        var ranks = after.Split(',').Select(int.Parse).ToArray();
        source.ReplaceRange(0, ranks.Length, ranks.Select((rank, i) => new Counted($"n{i}", rank == 0 ? 100 + i : rank)).ToArray());
        Assert.AreEqual(expected, string.Join(" | ", log), "a replacement whose indices are some equal and some not was not announced a run of unequal indices at a time");
        Assert.AreEqual(string.Join(",", ranks.Select((rank, i) => rank == 0 ? 100 + i : rank)), Held(projection));
    }

    [TestMethod]
    [DataRow("itself")]
    [DataRow("an equal instance")]
    public void AProjectionWhoseSourceReplacesAnElementWithAnEqualResultAnnouncesNothing(string by)
    {
        var a = new Counted("a", 5);
        var twin = new Counted("twin", 5);
        var source = new ObservableRangeCollection<Counted>([a]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var projection = sourceQuery.ObserveSelect(counted => counted.Rank);
        ElementObservation.AssertObserves(projection, true);
        var log = new List<string>();
        projection.CollectionChanged += (_, e) => log.Add(e.Action.ToString());
        source[0] = by == "itself" ? a : twin;
        Assert.AreEqual("", string.Join(" | ", log), "an index whose result is equal before and after was announced");
    }
}
