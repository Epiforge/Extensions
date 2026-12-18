namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query its consumer lets go of from a getter its lambda reads as elements arrive disposes of every value the arrival made, as it does of what it held before
/// </summary>
[TestClass]
public class DisposalDuringArrival
{
    /// <summary>
    /// An element counting what the lambda made for it and disposed of, whose rank, once armed, runs an action as it is next read
    /// </summary>
    public sealed class Item(string label, int rank) :
        INotifyPropertyChanged
    {
        int disposed;
        PropertyChangedEventHandler? handlers;
        int made;
        int rank = rank;

        public Action? OnNextRankRead { get; set; }

        public bool RefusesHandlers { get; set; }

        public int Disposed =>
            Volatile.Read(ref disposed);

        public string Label { get; } = label;

        public int Made =>
            Volatile.Read(ref made);

        public int Rank
        {
            get
            {
                if (OnNextRankRead is { } action)
                {
                    OnNextRankRead = null;
                    action();
                }
                return rank;
            }
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (RefusesHandlers)
                    throw new InvalidOperationException($"{Label} refuses handlers");
                handlers += value;
            }
            remove => handlers -= value;
        }


        internal void Disposing() =>
            Interlocked.Increment(ref disposed);

        internal void Making() =>
            Interlocked.Increment(ref made);

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// What the lambda makes for an element, disposed of with the observation which made it
    /// </summary>
    public sealed class Tag :
        IDisposable
    {
        public Tag(Item item)
        {
            Item = item;
            item.Making();
        }

        public Item Item { get; }

        public string Label =>
            Item.Label;

        public void Dispose() =>
            Item.Disposing();
    }

    static CollectionObserver Observer()
    {
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Tag), typeof(Item));
        return new(ExpressionObserverHelpers.Create(options));
    }

    static IDisposable Build(string kind, IObservableCollectionQuery<Item> source) =>
        kind switch
        {
            "select" => source.ObserveSelect(item => new Tag(item).Label + item.Rank),
            "where" => source.ObserveWhere(item => new Tag(item).Label == item.Label && item.Rank > 0),
            "order by" => source.ObserveOrderBy(item => (IComparable)(new Tag(item).Label + item.Rank)),
            "select many" => source.ObserveSelectMany(item => new[] { new Tag(item).Label + item.Rank }),
            "to dictionary" => source.ObserveToDictionary(item => new Tag(item).Label + item.Rank),
            "group by" => source.ObserveGroupBy(item => new Tag(item).Label + item.Rank),
            "to lookup" => source.ObserveToLookup(item => new Tag(item).Label + item.Rank),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    static IDisposable Build(string kind, IObservableDictionaryQuery<string, Item> source) =>
        kind switch
        {
            "dictionary select" => source.ObserveSelect((key, item) => key, (key, item) => new Tag(item).Label + item.Rank),
            "dictionary where" => source.ObserveWhere((key, item) => new Tag(item).Label == key && item.Rank > 0),
            "dictionary to collection" => source.ObserveToCollection((key, item) => new Tag(item).Label + item.Rank),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    static void AssertEachMadeValueDisposedOnce(IEnumerable<Item> items)
    {
        foreach (var item in items)
            Assert.AreEqual(item.Made, item.Disposed, $"{item.Label}: {item.Made} made, {item.Disposed} disposed of once a getter let go of the query during an arrival");
    }

    /// <summary>
    /// A query a getter lets go of as one element arrives disposes of what the arrival made
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("order by")]
    [DataRow("select many")]
    [DataRow("to dictionary")]
    [DataRow("group by")]
    [DataRow("to lookup")]
    public void AQueryLetGoOfAsAnElementArrivesDisposesOfWhatTheArrivalMade(string kind)
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source = Observer().ObserveReadOnlyList(arriving);
        var query = Build(kind, source);
        Assert.AreEqual(1, e.Made, "the query made nothing for an element as it was built, so this row does not try what it is for");
        f.OnNextRankRead = query.Dispose;
        arriving.Add(f);
        Assert.IsNull(f.OnNextRankRead, "nothing read the arriving element's rank, so this row does not try what it is for");
        source.Dispose();
        AssertEachMadeValueDisposedOnce([e, f]);
    }

    /// <summary>
    /// A query a getter lets go of as the first of several elements arriving together is evaluated disposes of what the arrival made for each
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("order by")]
    [DataRow("select many")]
    [DataRow("to dictionary")]
    [DataRow("group by")]
    [DataRow("to lookup")]
    public void AQueryLetGoOfAsElementsArriveTogetherDisposesOfWhatTheArrivalMadeForEach(string kind)
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var g = new Item("g", 7);
        var h = new Item("h", 8);
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source = Observer().ObserveReadOnlyList(arriving);
        var query = Build(kind, source);
        g.OnNextRankRead = query.Dispose;
        arriving.AddRange([f, g, h]);
        Assert.IsNull(g.OnNextRankRead, "nothing read the arriving element's rank, so this row does not try what it is for");
        source.Dispose();
        AssertEachMadeValueDisposedOnce([e, f, g, h]);
    }

    /// <summary>
    /// A query of a dictionary a getter lets go of as an entry arrives disposes of what the arrival made
    /// </summary>
    [TestMethod]
    [DataRow("dictionary select")]
    [DataRow("dictionary where")]
    [DataRow("dictionary to collection")]
    public void AQueryOfADictionaryLetGoOfAsAnEntryArrivesDisposesOfWhatTheArrivalMade(string kind)
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var entries = new ObservableDictionary<string, Item> { ["e"] = e };
        var source = Observer().ObserveReadOnlyDictionary(entries);
        var query = Build(kind, source);
        Assert.AreEqual(1, e.Made, "the query made nothing for an entry as it was built, so this row does not try what it is for");
        f.OnNextRankRead = query.Dispose;
        entries.Add("f", f);
        Assert.IsNull(f.OnNextRankRead, "nothing read the arriving entry's rank, so this row does not try what it is for");
        source.Dispose();
        AssertEachMadeValueDisposedOnce([e, f]);
    }

    /// <summary>
    /// Once a getter has let go of a query as elements arrive together, nothing the query raises reaches its consumers, though the change goes on to its end
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("order by")]
    [DataRow("select many")]
    [DataRow("to dictionary")]
    [DataRow("group by")]
    [DataRow("to lookup")]
    public void NothingAQueryRaisesReachesItsConsumersOnceAGetterLetGoOfIt(string kind)
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var g = new Item("g", 7);
        var h = new Item("h", 8);
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source = Observer().ObserveReadOnlyList(arriving);
        var query = Build(kind, source);
        var letGo = false;
        var heardSince = 0;
        if (query is INotifyCollectionChanged collection)
            collection.CollectionChanged += (_, _) => heardSince += letGo ? 1 : 0;
        if (query is INotifyPropertyChanged properties)
            properties.PropertyChanged += (_, _) => heardSince += letGo ? 1 : 0;
        g.OnNextRankRead = () =>
        {
            query.Dispose();
            letGo = true;
        };
        arriving.AddRange([f, g, h]);
        Assert.IsTrue(letGo, "nothing read the arriving element's rank, so this row does not try what it is for");
        Assert.AreEqual(0, heardSince, "the query raised something to its consumers once it was let go of");
        source.Dispose();
        AssertEachMadeValueDisposedOnce([e, f, g, h]);
    }

    /// <summary>
    /// A query a getter lets go of as elements arrive together, the change then ending in a throw as a later element refuses its handler, disposes of what the arrival made for each element it observed
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("order by")]
    [DataRow("select many")]
    [DataRow("to dictionary")]
    [DataRow("group by")]
    [DataRow("to lookup")]
    public void AQueryLetGoOfInAChangeWhichThenThrowsDisposesOfWhatTheArrivalMade(string kind)
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var g = new Item("g", 7);
        var h = new Item("h", 8) { RefusesHandlers = true };
        using var refused = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor && ReferenceEquals(report.Subject, h));
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source = Observer().ObserveReadOnlyList(arriving);
        var query = Build(kind, source);
        g.OnNextRankRead = query.Dispose;
        try
        {
            arriving.AddRange([f, g, h]);
        }
        catch (InvalidOperationException)
        {
        }
        Assert.IsNull(g.OnNextRankRead, "nothing read the arriving element's rank, so this row does not try what it is for");
        source.Dispose();
        AssertEachMadeValueDisposedOnce([e, f, g]);
    }

    /// <summary>
    /// A query let go of on another thread while a getter of an arriving element runs waits for the change to end, and every value the arrival made is disposed of exactly once
    /// </summary>
    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("order by")]
    [DataRow("select many")]
    [DataRow("to dictionary")]
    [DataRow("group by")]
    [DataRow("to lookup")]
    public void AQueryLetGoOfOnAnotherThreadAsAnElementArrivesDisposesOfWhatTheArrivalMade(string kind)
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source = Observer().ObserveReadOnlyList(arriving);
        var query = Build(kind, source);
        Thread? disposer = null;
        f.OnNextRankRead = () =>
        {
            disposer = new Thread(query.Dispose) { IsBackground = true };
            disposer.Start();
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (disposer.IsAlive && (disposer.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0 && waited.Elapsed < TimeSpan.FromSeconds(5))
                Thread.Yield();
        };
        arriving.Add(f);
        Assert.IsNotNull(disposer, "nothing read the arriving element's rank, so this row does not try what it is for");
        Assert.IsTrue(disposer.Join(TimeSpan.FromSeconds(10)), "letting go of the query on another thread did not end once the change had");
        source.Dispose();
        AssertEachMadeValueDisposedOnce([e, f]);
    }

    /// <summary>
    /// A projection a getter lets go of as the first of several elements arriving together is evaluated follows the change to its end without failing
    /// </summary>
    [TestMethod]
    public void AProjectionLetGoOfAsElementsArriveTogetherFollowsTheChangeToItsEnd()
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var g = new Item("g", 7);
        var h = new Item("h", 8);
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source = Observer().ObserveReadOnlyList(arriving);
        var query = source.ObserveSelect(item => new Tag(item).Label + item.Rank);
        g.OnNextRankRead = query.Dispose;
        arriving.AddRange([f, g, h]);
        Assert.IsNull(g.OnNextRankRead, "nothing read the arriving element's rank, so this row does not try what it is for");
        Assert.AreEqual(4, arriving.Count);
        source.Dispose();
    }

    /// <summary>
    /// A dictionary made of a collection which a getter lets go of as one element arrives follows the change to its end without failing
    /// </summary>
    [TestMethod]
    public void ADictionaryLetGoOfAsAnElementArrivesFollowsTheChangeToItsEnd()
    {
        var e = new Item("e", 5);
        var f = new Item("f", 6);
        var arriving = new ObservableRangeCollection<Item>([e]);
        var source = Observer().ObserveReadOnlyList(arriving);
        var query = source.ObserveToDictionary(item => new Tag(item).Label + item.Rank);
        f.OnNextRankRead = query.Dispose;
        arriving.Add(f);
        Assert.IsNull(f.OnNextRankRead, "nothing read the arriving element's rank, so this row does not try what it is for");
        Assert.AreEqual(2, arriving.Count);
        source.Dispose();
    }

    /// <summary>
    /// An element counting the handlers it was given and took back, whose rank, once armed, runs an action as it is next read
    /// </summary>
    public sealed class Counted(string label, int rank) :
        INotifyPropertyChanged
    {
        int adds;
        PropertyChangedEventHandler? handlers;
        int rank = rank;
        int removes;

        public int Adds =>
            Volatile.Read(ref adds);

        public string Label { get; } = label;

        public Action? OnNextRankRead { get; set; }

        public int Rank
        {
            get
            {
                if (OnNextRankRead is { } action)
                {
                    OnNextRankRead = null;
                    action();
                }
                return rank;
            }
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public int Removes =>
            Volatile.Read(ref removes);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Interlocked.Increment(ref adds);
                handlers += value;
            }
            remove
            {
                Interlocked.Increment(ref removes);
                handlers -= value;
            }
        }

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// A query observing its elements itself, let go of by a getter as elements arrive together, follows the change to its end, raises nothing to its consumers once let go of, and takes back every handler it gave its elements
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryObservingItsElementsItselfLetGoOfAsElementsArriveTakesBackEveryHandler(string kind)
    {
        var e = new Counted("e", 5);
        var f = new Counted("f", 6);
        var g = new Counted("g", 7);
        var h = new Counted("h", 8);
        var arriving = new ObservableRangeCollection<Counted>([e]);
        var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(arriving);
        IDisposable query = kind switch
        {
            "where" => source.ObserveWhere(item => item.Rank > 0),
            "select" => source.ObserveSelect(item => item.Rank),
            _ => source.ObserveOrderBy(item => (IComparable)item.Rank)
        };
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
        var letGo = false;
        var heardSince = 0;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => heardSince += letGo ? 1 : 0;
        g.OnNextRankRead = () =>
        {
            query.Dispose();
            letGo = true;
        };
        arriving.AddRange([f, g, h]);
        Assert.IsTrue(letGo, "nothing read the arriving element's rank, so this row does not try what it is for");
        Assert.AreEqual(0, heardSince, "the query raised something to its consumers once it was let go of");
        source.Dispose();
        foreach (var item in new[] { e, f, g, h })
            Assert.AreEqual(item.Adds, item.Removes, $"{item.Label} was given {item.Adds} handlers and {item.Removes} were taken back");
    }
}
