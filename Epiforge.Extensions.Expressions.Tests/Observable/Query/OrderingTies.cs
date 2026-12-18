namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Where an ordering places elements whose keys compare equal: each after every element already tied when it joined, whether it joined by arriving, by its key changing or by its key's fault clearing
/// </summary>
[TestClass]
public class OrderingTies
{
    /// <summary>
    /// A key which compares by its rank alone, while two keys of one rank are equal only where their spellings are
    /// </summary>
    sealed record Graded(int Rank, string Spelling) :
        IComparable
    {
        public int CompareTo(object? obj) =>
            Rank.CompareTo(((Graded)obj!).Rank);
    }

    sealed class Ranked(string name, int rank, int second = 0) :
        PropertyChangeNotifier
    {
        Graded graded = new(rank, "first");
        int rank = rank;
        int second = second;

        public Graded Graded
        {
            get => graded;
            set => SetBackedProperty(ref graded, in value);
        }

        /// <summary>
        /// Whether reading the key throws
        /// </summary>
        public bool HasNoKey { get; set; }

        /// <summary>
        /// A key which changes without a word
        /// </summary>
        public IComparable? Key
        {
            get => HasNoKey ? throw new InvalidOperationException("no key") : field;
            set;
        } = rank;

        public string Name { get; } = name;

        public int Rank
        {
            get => rank;
            set => SetBackedProperty(ref rank, in value);
        }

        public int Second
        {
            get => second;
            set => SetBackedProperty(ref second, in value);
        }

        public void SetSilently(int toRank, int toSecond) =>
            (rank, second) = (toRank, toSecond);

        public override string ToString() =>
            Name;
    }

    /// <summary>
    /// A key whose rank can change in place, and which refuses to be compared with one rank
    /// </summary>
    sealed class Mutable(int rank, int refused = -1) :
        IComparable
    {
        public int Rank { get; set; } = rank;

        public int CompareTo(object? obj) =>
            obj is Mutable other && other.Rank != refused && other.Refused != Rank ? Rank.CompareTo(other.Rank) : throw new InvalidOperationException("refused");

        int Refused =>
            refused;
    }

    /// <summary>
    /// A list which names no index as an element is added at its end
    /// </summary>
    sealed class Indexless(IEnumerable<Ranked> elements) :
        ObservableCollection<Ranked>(elements)
    {
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e) =>
            base.OnCollectionChanged(e.Action is NotifyCollectionChangedAction.Add ? new(NotifyCollectionChangedAction.Add, e.NewItems) : e);
    }

    /// <summary>
    /// What every key of an ordering shares
    /// </summary>
    sealed class Common(int floor) :
        PropertyChangeNotifier
    {
        int floor = floor;

        public int Floor
        {
            get => floor;
            set => SetBackedProperty(ref floor, in value);
        }
    }

    static string Describe(NotifyCollectionChangedEventArgs e) =>
        $"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.NewItems ?? e.OldItems)?.Cast<object>() ?? [])}]";

    static string Held(IObservableCollectionQuery<Ranked> ordering) =>
        string.Join(",", ordering);

    /// <summary>
    /// What an ordering announces as a change is made and what it holds after, once it's been checked to observe its elements as asked
    /// </summary>
    static string Announced(IObservableCollectionQuery<Ranked> ordering, bool observesElementsDirectly, Action change)
    {
        OrderingObservedDirectly.AssertObserves(ordering, observesElementsDirectly);
        var announced = new List<string>();
        void announce(object? sender, NotifyCollectionChangedEventArgs e) =>
            announced.Add(Describe(e));
        ordering.CollectionChanged += announce;
        change();
        ordering.CollectionChanged -= announce;
        return $"{string.Join(" ", announced)} {Held(ordering)}".TrimStart();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ElementsJoiningATieInOneChangeStandInTheOrderTheyJoinedIt(bool observesElementsDirectly)
    {
        var common = new Common(0);
        var source = new ObservableRangeCollection<Ranked>([new("a", 1), new("b", 2), new("c", 3), new("d", 4), new("e", 9)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => (IComparable)Math.Max(element.Rank, common.Floor));
        Assert.AreEqual("Move 0>4 [a] Move 0>4 [b] Move 0>4 [c] Move 0>4 [d] e,a,b,c,d", Announced(ordering, observesElementsDirectly, () => common.Floor = 9));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AnElementMovingLaterIntoTheTieNextToItStandsAfterTheTie(bool observesElementsDirectly, bool isDescending)
    {
        var x = new Ranked("x", isDescending ? 3 : 1);
        var source = new ObservableRangeCollection<Ranked>([x, new("y", 2), new("z", 2)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Rank, isDescending);
        Assert.AreEqual("Move 0>2 [x] y,z,x", Announced(ordering, observesElementsDirectly, () => x.Rank = 2));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementMovingIntoATieByItsSecondKeyStandsAfterTheTie(bool observesElementsDirectly)
    {
        var x = new Ranked("x", 1, 1);
        var source = new ObservableRangeCollection<Ranked>([x, new("y", 1, 2), new("z", 1, 2)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy((element => element.Rank, false), (element => element.Second, false));
        Assert.AreEqual("Move 0>2 [x] y,z,x", Announced(ordering, observesElementsDirectly, () => x.Second = 2));
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(false, 1)]
    [DataRow(false, 2)]
    [DataRow(true, 0)]
    [DataRow(true, 1)]
    [DataRow(true, 2)]
    public void AnElementWhoseNewKeyComparesEqualToItsOldOneKeepsItsPlace(bool observesElementsDirectly, int at)
    {
        var source = new ObservableRangeCollection<Ranked>([new("a", 1), new("b", 1), new("c", 1)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Graded);
        Assert.AreEqual("a,b,c", Announced(ordering, observesElementsDirectly, () => source[at].Graded = new(1, "second")));
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(false, 9)]
    [DataRow(true, 0)]
    [DataRow(true, 9)]
    public void AnElementWhichLeavesATieAndComesBackStandsAfterTheTie(bool observesElementsDirectly, int away)
    {
        var source = new ObservableRangeCollection<Ranked>([new("a", 5), new("b", 5), new("c", 5)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Rank);
        Announced(ordering, observesElementsDirectly, () => source[1].Rank = away);
        source[1].Rank = 5;
        Assert.AreEqual("a,c,b", Held(ordering));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ElementsArrivingInOneChangeStandAfterTheTieInTheirOwnOrder(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Ranked>([new("a", 1), new("z", 2)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Rank);
        Assert.AreEqual("Add -1>1 [p,q] a,p,q,z", Announced(ordering, observesElementsDirectly, () => source.InsertRange(0, [new("p", 1), new("q", 1)])));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementWhoseKeyStopsFaultingStandsAfterTheTie(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Ranked>([new("a", 5), new("b", 5), new("c", 5)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Rank / element.Second);
        Assert.AreEqual("", Held(ordering));
        source[1].Second = 1;
        source[0].Second = 1;
        Assert.AreEqual("Add -1>2 [c] b,a,c", Announced(ordering, observesElementsDirectly, () => source[2].Second = 1));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheOccurrencesOfAnElementJoinATieOnceAndStandTogether(bool observesElementsDirectly)
    {
        var a = new Ranked("a", 1);
        var source = new ObservableRangeCollection<Ranked>([a, new("b", 2), a]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Rank);
        Announced(ordering, observesElementsDirectly, () => a.Rank = 2);
        Assert.AreEqual("b,a,a", Held(ordering));
        source.Add(new("c", 2));
        source.Add(a);
        Assert.AreEqual("b,a,a,a,c", Held(ordering));
    }

    /// <summary>
    /// What an ordering by an element's key holds after its source is reset, its ties having come to stand b, c, a, d while its source has them a, b, c, d
    /// </summary>
    static string AfterReset(bool observesElementsDirectly, Action<ObservableRangeCollection<Ranked>, Ranked[]> reset, out Exception? fault)
    {
        Ranked[] elements = [new("a", 5), new("b", 5), new("c", 5), new("d", 5)];
        var source = new ObservableRangeCollection<Ranked>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Key!);
        OrderingObservedDirectly.AssertObserves(ordering, observesElementsDirectly);
        Assert.AreEqual("a,b,c,d", Held(ordering));
        foreach (var element in (Ranked[])[elements[0], elements[3]])
        {
            source.Remove(element);
            source.Add(element);
        }
        Assert.AreEqual("b,c,a,d", Held(ordering));
        reset(source, elements);
        fault = ordering.OperationFault;
        return Held(ordering);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AResetOfTheSourceLeavesTiesWhereTheyStand(bool observesElementsDirectly) =>
        Assert.AreEqual("b,c,a,d", AfterReset(observesElementsDirectly, static (source, elements) => source.Reset([elements[3], elements[2], elements[1], elements[0]]), out _));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ElementsArrivingInAResetStandAfterTheTieInTheSourcesOrder(bool observesElementsDirectly) =>
        Assert.AreEqual("b,c,a,q,p", AfterReset(observesElementsDirectly, static (source, elements) => source.Reset([new("q", 5), elements[0], elements[2], elements[1], new("p", 5)]), out _));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementWhoseKeyChangedWithoutAWordJoinsItsTieInTheReset(bool observesElementsDirectly) =>
        Assert.AreEqual("c,b,q,d,a", AfterReset(observesElementsDirectly, static (source, elements) =>
        {
            elements[0].Key = 6;
            elements[1].Key = 5;
            elements[3].Key = 6;
            elements[2].Key = 4;
            source.Reset([new("q", 5), elements[3], elements[2], elements[1], elements[0]]);
        }, out _));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheOccurrencesOfAnElementKeepItsPlaceThroughAReset(bool observesElementsDirectly) =>
        Assert.AreEqual("b,b,c,a", AfterReset(observesElementsDirectly, static (source, elements) => source.Reset([elements[0], elements[2], elements[1], elements[1]]), out _));

    /// <summary>
    /// An element held back for its key's fault which has a key as the source is reset joins its tie, which is of keys which are nothing
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementHeldBackJoinsItsTieInTheReset(bool observesElementsDirectly)
    {
        Assert.AreEqual("d,c,b,a", AfterReset(observesElementsDirectly, static (source, elements) =>
        {
            foreach (var element in elements)
                element.Key = null;
            elements[0].HasNoKey = true;
            source.Reset([elements[0], elements[3], elements[2], elements[1]]);
            elements[0].HasNoKey = false;
            source.Reset([.. elements]);
        }, out var fault));
        Assert.IsNull(fault);
    }

    /// <summary>
    /// A key which can't be compared with the one its element stood by is taken as another, and nothing of it is a fault
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AKeyWhichCannotBeComparedWithTheOldOneIsAnother(bool observesElementsDirectly)
    {
        Assert.AreEqual("a,b,c,d", AfterReset(observesElementsDirectly, static (source, elements) =>
        {
            foreach (var element in elements)
                element.Key = new Mutable(7);
            source.Reset([.. Enumerable.Reverse(elements)]);
            foreach (var element in elements)
                element.Key = new Mutable(8, 7);
            source.Reset([.. elements]);
        }, out var fault));
        Assert.IsNull(fault);
    }

    /// <summary>
    /// An element whose key refuses to be compared with one the ordering keeps is held back with that fault, and alone
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementWhoseKeyRefusesAKeptOneIsHeldBackAlone(bool observesElementsDirectly)
    {
        Assert.AreEqual("d,c,b", AfterReset(observesElementsDirectly, static (source, elements) =>
        {
            foreach (var element in elements)
                element.Key = new Mutable(7);
            source.Reset([.. Enumerable.Reverse(elements)]);
            elements[0].Key = new Mutable(8, 7);
            elements[1].Key = new Mutable(9);
            source.Reset([.. elements]);
        }, out var fault));
        Assert.IsInstanceOfType<EvaluationFaultException>(fault);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AKeyWhichChangedInPlaceIsInOrderAfterAReset(bool observesElementsDirectly) =>
        Assert.AreEqual("b,d,c,a", AfterReset(observesElementsDirectly, static (source, elements) =>
        {
            var keys = new Mutable[] { new(1), new(2), new(3), new(4) };
            for (var i = 0; i < elements.Length; ++i)
                elements[i].Key = keys[i];
            source.Reset([.. elements]);
            keys[0].Rank = 9;
            keys[2].Rank = 5;
            source.Reset([elements[3], elements[2], elements[1], elements[0]]);
        }, out _));

    /// <summary>
    /// What an ordering by keys which compare by a rank holds after the ranks of the named elements change in place and its source is reset, all of its elements having been tied and standing as named while the source comes to have them the other way around
    /// </summary>
    [TestMethod]
    [DataRow(false, "fedcba", "f", 9, "e,d,c,b,a,f")]
    [DataRow(true, "fedcba", "f", 9, "e,d,c,b,a,f")]
    [DataRow(false, "fedcba", "d", 9, "f,e,c,b,a,d")]
    [DataRow(true, "fedcba", "d", 9, "f,e,c,b,a,d")]
    [DataRow(false, "fedcba", "fd", 9, "e,c,b,a,f,d")]
    [DataRow(true, "fedcba", "fd", 9, "e,c,b,a,f,d")]
    [DataRow(false, "cba", "b", 1, "b,c,a")]
    [DataRow(true, "cba", "b", 1, "b,c,a")]
    [DataRow(false, "fedcba", "ec", 1, "e,c,f,d,b,a")]
    [DataRow(true, "fedcba", "ec", 1, "e,c,f,d,b,a")]
    public void ElementsWhoseKeysChangedInPlaceLeaveTheOthersWhereTheyStandInAReset(bool observesElementsDirectly, string standing, string changing, int rank, string expected)
    {
        var elements = standing.Select(name => new Ranked($"{name}", 0) { Key = new Mutable(5) }).ToList();
        var source = new ObservableRangeCollection<Ranked>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Key!);
        OrderingObservedDirectly.AssertObserves(ordering, observesElementsDirectly);
        Assert.AreEqual(string.Join(",", elements), Held(ordering));
        foreach (var element in elements)
            if (changing.Contains(element.Name, StringComparison.Ordinal))
                ((Mutable)element.Key!).Rank = rank;
        source.Reset(Enumerable.Reverse(elements));
        Assert.AreEqual(expected, Held(ordering));
        Assert.IsNull(ordering.OperationFault);
    }

    /// <summary>
    /// A letter which sorts before z in English sorts after it in Swedish
    /// </summary>
    [TestMethod]
    public void AKeyTheCultureSortsElsewhereLeavesTheOthersWhereTheyStandInAReset()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new("en-US");
            Ranked[] elements = [new("a", 0) { Key = "z" }, new("b", 0) { Key = "z" }, new("c", 0) { Key = "z" }, new("d", 0) { Key = "\u00e4" }];
            var source = new ObservableRangeCollection<Ranked>(Enumerable.Reverse(elements));
            using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
            using var ordering = sourceQuery.ObserveOrderBy(element => element.Key!);
            OrderingObservedDirectly.AssertObserves(ordering, true);
            Assert.AreEqual("d,c,b,a", Held(ordering));
            CultureInfo.CurrentCulture = new("sv-SE");
            source.Reset(elements);
            Assert.AreEqual("c,b,a,d", Held(ordering));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>
    /// A grouping differs from an ordering as its source is reset: it keeps its own place while its elements take the source's order
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGroupingTakesTheSourcesOrderInAReset(bool observesElementsDirectly)
    {
        Ranked[] elements = [new("a", 5), new("b", 5), new("c", 7), new("d", 5)];
        var source = new ObservableRangeCollection<Ranked>(elements);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var groupings = sourceQuery.ObserveGroupBy(element => element.Rank);
        string held() =>
            string.Join(" ", groupings.Select(grouping => $"{grouping.Key}:{string.Join(",", grouping)}"));
        source.Remove(elements[0]);
        source.Insert(0, elements[0]);
        Assert.AreEqual("5:b,d,a 7:c", held());
        source.Reset([elements[2], elements[3], elements[0], elements[1]]);
        Assert.AreEqual("5:d,a,b 7:c", held());
    }

    /// <summary>
    /// A change which names no index is taken by reading the source again, as a reset is
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AnAdditionWithNoIndexLeavesTiesWhereTheyStand(bool observesElementsDirectly, bool isFiltered)
    {
        var source = new Indexless([new("a", 5), new("b", 5), new("c", 5)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var filtered = isFiltered ? sourceQuery.ObserveWhere(element => element.Second == 0) : null;
        using var ordering = (filtered ?? sourceQuery).ObserveOrderBy(element => element.Rank);
        OrderingObservedDirectly.AssertObserves(ordering, observesElementsDirectly);
        source[0].Rank = 9;
        source[0].Rank = 5;
        Assert.AreEqual("b,c,a", Held(ordering));
        source.Add(new("d", 5));
        Assert.AreEqual("b,c,a,d", Held(ordering));
    }

    /// <summary>
    /// A change whose delivery an interrupt ends is told again by having the ordering read everything, which leaves ties where they stand
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public void AnInterruptedDeliveryLeavesTiesWhereTheyStand(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Ranked>([new("a", 5), new("b", 5), new("c", 5)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(element => element.Rank);
        source[0].Rank = 9;
        source[0].Rank = 5;
        Assert.AreEqual("b,c,a", Held(ordering));
        var delivering = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("Delivering", BindingFlags.NonPublic | BindingFlags.Static)!;
        var isCut = false;
        InterruptedPlays.OnAThread(() =>
        {
            var changing = Environment.CurrentManagedThreadId;
            delivering.SetValue(null, (Action<object>)(_ =>
            {
                if (isCut || Environment.CurrentManagedThreadId != changing)
                    return;
                isCut = true;
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            }));
            try
            {
                source.Insert(0, new("d", 5));
            }
            finally
            {
                delivering.SetValue(null, null);
            }
        });
        Assert.IsTrue(isCut, "nothing was delivered");
        Assert.AreEqual("b,c,a,d", Held(ordering));
    }

    /// <summary>
    /// Puts an element where it belongs in an order kept by hand: after every element whose key does not follow its own
    /// </summary>
    static void Join(List<Ranked> order, Ranked element, Comparison<Ranked> comparison)
    {
        var at = order.FindIndex(other => comparison(other, element) > 0);
        order.Insert(at < 0 ? order.Count : at, element);
    }

    /// <summary>
    /// An ordering with few keys and large ties, changed one element at a time, so that elements join ties next to them, a few places off and far across the order, and compared with an order kept by hand after every change
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ElementsStandInTheOrderTheyJoinedTheirTies(bool observesElementsDirectly, bool isDescending)
    {
        var random = new Random(17);
        var made = 0;
        Ranked make() =>
            new($"e{made++}", random.Next(6), random.Next(3));
        var source = new ObservableRangeCollection<Ranked>(Enumerable.Range(0, 120).Select(_ => make()));
        int compare(Ranked x, Ranked y) =>
            (isDescending ? y.Rank.CompareTo(x.Rank) : x.Rank.CompareTo(y.Rank)) is var byRank && byRank != 0 ? byRank : x.Second.CompareTo(y.Second);
        var expected = new List<Ranked>();
        foreach (var element in source)
            Join(expected, element, compare);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy((element => element.Rank, isDescending), (element => element.Second, false));
        OrderingObservedDirectly.AssertObserves(ordering, observesElementsDirectly);
        var mirror = ordering.ToList();
        ordering.CollectionChanged += (sender, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                mirror.Clear();
                mirror.AddRange(ordering);
            }
            if (e.OldItems is { } leaving)
                mirror.RemoveRange(e.OldStartingIndex, leaving.Count);
            if (e.NewItems is { } arriving)
                mirror.InsertRange(e.NewStartingIndex, arriving.Cast<Ranked>());
        };
        Assert.AreEqual(string.Join(",", expected), Held(ordering), "as it was built");
        for (var change = 1; change <= 3000; ++change)
        {
            var choice = random.Next(20);
            if (choice == 0)
            {
                var arriving = make();
                source.Insert(random.Next(source.Count + 1), arriving);
                Join(expected, arriving, compare);
            }
            else if (choice == 1)
            {
                var leaving = source[random.Next(source.Count)];
                source.Remove(leaving);
                expected.Remove(leaving);
            }
            else if (choice == 2)
            {
                var silent = random.Next(3) switch
                {
                    0 => 0,
                    1 => random.Next(4),
                    _ => source.Count
                };
                var joining = new List<Ranked>();
                foreach (var element in source.ToList())
                    if (random.Next(source.Count) < silent)
                    {
                        var (wasRank, wasSecond) = (element.Rank, element.Second);
                        element.SetSilently(random.Next(6), random.Next(3));
                        if ((wasRank, wasSecond) != (element.Rank, element.Second))
                            joining.Add(element);
                    }
                var shuffled = source.Where(_ => random.Next(40) != 0).OrderBy(_ => random.Next()).ToList();
                for (var arriving = random.Next(4); arriving > 0; --arriving)
                    shuffled.Insert(random.Next(shuffled.Count + 1), make());
                source.Reset(shuffled);
                expected = [.. shuffled.Where(element => expected.Contains(element) && !joining.Contains(element)).OrderBy(expected.IndexOf)];
                foreach (var element in shuffled.Except(expected).ToList())
                    Join(expected, element, compare);
            }
            else
            {
                var changing = source[random.Next(source.Count)];
                var (rank, second) = choice < 10 ? (changing.Rank, random.Next(3)) : (random.Next(6), changing.Second);
                if ((rank, second) == (changing.Rank, changing.Second))
                    continue;
                expected.Remove(changing);
                changing.Rank = rank;
                changing.Second = second;
                Join(expected, changing, compare);
            }
            Assert.AreEqual(string.Join(",", expected), Held(ordering), $"after change {change}");
            Assert.AreEqual(Held(ordering), string.Join(",", mirror), $"what it announced, after change {change}");
        }
    }
}
