namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself keeps, for each unit, the values nothing announces which that unit's own evaluation read, puts units reading the same values on one base and units reading others on bases of their own, observes none of them apart, and lets go of what no unit reads any more
/// </summary>
[TestClass]
[DoNotParallelize]
public class BasesOfUnits
{
    public sealed class Holder(int value) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int adds;
        int removes;
        int value = value;

        public int Adds =>
            adds;

        public int Handlers =>
            adds - removes;

        public int Removes =>
            removes;

        public bool RemoveThrows { get; set; }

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
                ++adds;
                handlers += value;
            }
            remove
            {
                ++removes;
                if (RemoveThrows)
                {
                    RemoveThrows = false;
                    throw new InvalidOperationException("removing a handler throws");
                }
                handlers -= value;
            }
        }
    }

    public readonly record struct Code(int N);

    /// <summary>
    /// A value a lambda makes from an element and which its query must dispose of, whose disposal throws once when told to
    /// </summary>
    public sealed class Made(Item item) :
        IDisposable
    {
        public static bool DisposalThrows { get; set; }

        public int Rank =>
            item.Rank;

        public void Dispose()
        {
            if (!DisposalThrows)
                return;
            DisposalThrows = false;
            throw new InvalidOperationException("disposing of a made value throws");
        }
    }

    public sealed class Item(string label) :
        INotifyPropertyChanged
    {
        bool a;
        bool b;
        int div = 1;
        bool flag;
        int id;
        Code key;
        Holder? link;
        int rank;
        int rankReads;

        public bool A
        {
            get => a;
            set => Set(ref a, value, nameof(A));
        }

        public bool B
        {
            get => b;
            set => Set(ref b, value, nameof(B));
        }

        public int Div
        {
            get => div;
            set => Set(ref div, value, nameof(Div));
        }

        public bool Flag
        {
            get => flag;
            set => Set(ref flag, value, nameof(Flag));
        }

        public int Id
        {
            get => id;
            set => Set(ref id, value, nameof(Id));
        }

        public Code Key
        {
            get => key;
            set => Set(ref key, value, nameof(Key));
        }

        public string Label { get; } = label;

        public Holder? Link
        {
            get => link;
            set => Set(ref link, value, nameof(Link));
        }

        public Action? OnNextRankRead { get; set; }

        public int Rank
        {
            get
            {
                ++rankReads;
                var reading = OnNextRankRead;
                OnNextRankRead = null;
                reading?.Invoke();
                return rank;
            }
            set => Set(ref rank, value, nameof(Rank));
        }

        public int RankReads =>
            rankReads;

        void Set<T>(ref T field, T value, string name)
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public override string ToString() =>
            Label;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A value nothing announces, read through a static, which counts its reads
    /// </summary>
    public static class Counted
    {
        static int current;

        public static int Reads { get; set; }

        public static int Value
        {
            get
            {
                ++Reads;
                return current;
            }
            set => current = value;
        }
    }

    /// <summary>
    /// A value nothing announces, read through a static whose getter throws while armed
    /// </summary>
    public static class Faulting
    {
        public static bool Throws { get; set; }

        public static int Value =>
            Throws ? throw new InvalidOperationException("reading the value throws") : 2;
    }

    /// <summary>
    /// A value of a type the runtime does not compare, whose equality counts the calls made while the listener decides
    /// </summary>
    public readonly struct Key(int part) :
        IEquatable<Key>
    {
        public static int CalledWhileDeciding { get; set; }

        public static bool Deciding { get; set; }

        public int Part { get; } = part;

        public bool Equals(Key other)
        {
            if (Deciding)
                ++CalledWhileDeciding;
            return Part == other.Part;
        }

        public override bool Equals(object? obj) =>
            obj is Key other && Equals(other);

        public override int GetHashCode() =>
            Part;
    }

    /// <summary>
    /// A source which announces a replacement with no index, which a query answers with a Reset
    /// </summary>
    public sealed class IndexlessSource(IEnumerable<Item> items) :
        IReadOnlyList<Item>,
        INotifyCollectionChanged
    {
        readonly List<Item> items = [.. items];

        public Item this[int index] =>
            items[index];

        public int Count =>
            items.Count;

        public IEnumerator<Item> GetEnumerator() =>
            items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public void ReplaceWithoutIndex(Item old, Item replacement)
        {
            items[items.IndexOf(old)] = replacement;
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, (object)replacement, (object)old));
        }

        public event NotifyCollectionChangedEventHandler? CollectionChanged;
    }

    sealed class Fixing(object value) :
        ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node) =>
            node.Expression is ConstantExpression { Value: not null } closure && node.Member is FieldInfo field && ReferenceEquals(field.GetValue(closure.Value), value) ? Expression.Constant(value, node.Type) : base.VisitMember(node);
    }

    sealed class Tally
    {
        public int Value;
    }

    const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Dictionary<string, Tally> tallies = [];
    static readonly Assembly library = typeof(ExpressionObserverOptions).Assembly;
    static readonly string[] seamNames = ["Evaluating", "Evaluated", "Scanning", "Scanned", "Mirrored", "Deciding"];

    [TestInitialize]
    public void Initialize()
    {
        Counted.Value = 0;
        Counted.Reads = 0;
        Faulting.Throws = false;
        Key.Deciding = false;
        Key.CalledWhileDeciding = 0;
    }

    [TestCleanup]
    public void Cleanup()
    {
        var seams = library.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!;
        foreach (var name in seamNames)
            seams.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, null);
        tallies.Clear();
    }

    static FieldInfo Seam(string name)
    {
        var field = library.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
        if (field is null)
            Assert.Fail($"the listener has no seam {name}, so this row cannot see what it is for");
        return field!;
    }

    static void Counting(string name)
    {
        var tally = new Tally();
        Seam(name).SetValue(null, (Action<object?>)(_ => ++tally.Value));
        tallies[name] = tally;
    }

    static int Count(string name) =>
        tallies[name].Value;

    static object Listener(object query)
    {
        var holder = query;
        for (var type = holder.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetField("listener", instance) is { } listenerField && listenerField.GetValue(holder) is { } listener)
                return listener;
            if (type.GetField("keyListeners", instance) is { } keyListenersField && keyListenersField.GetValue(holder) is Array { Length: > 0 } keyListeners && keyListeners.GetValue(0) is { } keyListener)
                return keyListener;
            if (type.GetField("query", instance) is { } queryField && queryField.GetValue(holder) is { } inner && !ReferenceEquals(inner, holder))
                return Listener(inner);
        }
        Assert.Fail($"{query.GetType().Name} holds no listener, so this row does not try what it is for");
        return null!;
    }

    static int ObservedApart(object query)
    {
        var listener = Listener(query);
        return listener.GetType().GetField("apart", instance)?.GetValue(listener) is ICollection apart ? apart.Count : 0;
    }

    static int LiveBases(object query)
    {
        var listener = Listener(query);
        var field = listener.GetType().GetField("newest", instance);
        if (field is null)
            Assert.Fail("the listener keeps no newest base, so this row cannot count the live bases");
        var count = 0;
        for (var on = field!.GetValue(listener); on is not null; on = on.GetType().GetField("Older", instance)!.GetValue(on))
            ++count;
        return count;
    }

    /// <summary>
    /// The first part the newest live base holds, or <c>null</c> where it holds none or no base is live
    /// </summary>
    static object? NewestPart(object query)
    {
        var listener = Listener(query);
        if (listener.GetType().GetField("newest", instance)?.GetValue(listener) is not { } newest)
            return null;
        return newest.GetType().GetField("Parts", instance)?.GetValue(newest) is Array { Length: > 0 } parts ? parts.GetValue(0) : null;
    }

    static void AssertNoneApart(object query, string when) =>
        Assert.AreEqual(0, ObservedApart(query), $"a unit was observed apart {when}");

    static void AssertObservesDirectly(string kind, object query)
    {
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(query, true);
        else
            ElementObservation.AssertObserves(query, true);
    }

    static void AssertValues(IEnumerable<int> query, string when, params int[] expected) =>
        CollectionAssert.AreEqual(expected, query.ToList(), $"the query holds {string.Join(",", query)} rather than {string.Join(",", expected)} {when}");

    static IEnumerable<Exception> Flattened(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Flattened),
            _ => [fault]
        };

    static bool IsFaultOf(Exception? fault, Item item) =>
        Flattened(fault).OfType<EvaluationFaultException>().Any(entry => ReferenceEquals(entry.Element, item));

    static bool IsOwed(Exception? fault, Item item) =>
        Flattened(fault).OfType<UnsettledUnitException>().Any(entry => ReferenceEquals(entry.Element, item));

    static Expression<Func<Item, T>> Fixed<T>(Expression<Func<Item, T>> lambda, object value) =>
        (Expression<Func<Item, T>>)new Fixing(value).Visit(lambda)!;

    /// <summary>
    /// An observer with no optimizer, so that a capture reaches the query as a read of the closure rather than as a constant
    /// </summary>
    static CollectionObserver Observer() =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));

    static IObservableCollectionQuery<Item> Source(ObservableRangeCollection<Item> items) =>
        Observer().ObserveReadOnlyList(items);

    /// <summary>
    /// Units reading different values of a captured local as they arrive each keep what they read through changes of their own, and none is observed apart
    /// </summary>
    [TestMethod]
    public void UnitsReadingDifferentCapturedValuesAsTheyArriveEachKeepWhatTheyRead()
    {
        var threshold = 3;
        var a = new Item("a") { Rank = 5 };
        var b = new Item("b") { Rank = 5 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank > threshold ? 1 : 0);
        ElementObservation.AssertObserves(query, true);
        threshold = 6;
        items.Add(b);
        AssertValues(query, "once b arrived reading the moved threshold", 1, 0);
        a.Rank = 4;
        AssertValues(query, "once a's rank changed after b arrived reading another threshold", 1, 0);
        b.Rank = 7;
        AssertValues(query, "once b's rank changed", 1, 1);
        b.Rank = 6;
        a.Rank = 3;
        AssertValues(query, "once both ranks changed again", 0, 0);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// Units reading different holders through a captured local are evaluated, each, only for a change of the holder it read, and a holder no unit reads any more has no handler of the query's
    /// </summary>
    [TestMethod]
    public void UnitsReadingDifferentHoldersAreEvaluatedOnlyForChangesOfTheirOwn()
    {
        var h1 = new Holder(10);
        var h2 = new Holder(20);
        var holder = h1;
        var a = new Item("a") { Rank = 1 };
        var b = new Item("b") { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + holder.Value);
        ElementObservation.AssertObserves(query, true);
        holder = h2;
        items.Add(b);
        AssertValues(query, "once b arrived reading the second holder", 11, 21);
        var aReads = a.RankReads;
        h2.Value = 25;
        AssertValues(query, "once the second holder changed", 11, 26);
        Assert.AreEqual(aReads, a.RankReads, "a was evaluated for a change of a holder it does not read");
        var bReads = b.RankReads;
        h1.Value = 15;
        AssertValues(query, "once the first holder changed", 16, 26);
        Assert.AreEqual(bReads, b.RankReads, "b was evaluated for a change of a holder it does not read");
        AssertNoneApart(query, "though each unit read every value it reads");
        items.Remove(b);
        Assert.AreEqual(0, h2.Handlers, "the holder only b read kept a handler once b left");
        Assert.AreEqual(1, h1.Handlers, "the holder a reads did not keep one handler");
    }

    /// <summary>
    /// Once a captured holder moves, every later arrival reading it shares one base with one handler on the holder
    /// </summary>
    [TestMethod]
    public void ArrivalsReadingAMovedHolderShareOneHandlerOnIt()
    {
        var h1 = new Holder(10);
        var h2 = new Holder(20);
        var holder = h1;
        var items = new ObservableRangeCollection<Item>([new Item("first")]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + holder.Value);
        ElementObservation.AssertObserves(query, true);
        holder = h2;
        items.AddRange(Enumerable.Range(0, 100).Select(i => new Item($"e{i}") { Rank = i }).ToList());
        AssertValues(query, "once a hundred arrived reading the moved holder", [10, .. Enumerable.Range(0, 100).Select(i => i + 20)]);
        Assert.AreEqual(1, h2.Handlers, "the moved holder does not have one handler of the query's");
        Assert.AreEqual(1, h1.Handlers, "the first holder does not have one handler of the query's");
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit whose arrival read a fault where the others read a value keeps that fault, and the others are not faulted
    /// </summary>
    [TestMethod]
    public void AnArrivalWhichReadAFaultKeepsItAndTheOthersDoNot()
    {
        var a = new Item("a") { Rank = 1 };
        var b = new Item("b") { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + Faulting.Value);
        ElementObservation.AssertObserves(query, true);
        Faulting.Throws = true;
        items.Add(b);
        Faulting.Throws = false;
        Assert.IsTrue(IsFaultOf(query.OperationFault, b), "b did not arrive faulted");
        b.Rank = 4;
        Assert.IsTrue(IsFaultOf(query.OperationFault, b), "b let go of the fault it read as it arrived");
        a.Rank = 7;
        Assert.IsFalse(IsFaultOf(query.OperationFault, a), "a was faulted by what b read");
        Assert.AreEqual(9, query[0], "a does not hold its own value");
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit which arrived without reaching a value nothing announces reads it at its own first reach, through a captured local or a static, and reads it once for as long as it holds it
    /// </summary>
    [TestMethod]
    [DataRow("captured", true)]
    [DataRow("captured", false)]
    [DataRow("static", true)]
    [DataRow("static", false)]
    public void AUnitReadsAValueItDidNotReachAsItArrivedAtItsOwnFirstReach(string read, bool moves)
    {
        var v = 2;
        Counted.Value = 2;
        var a = new Item("a") { Flag = true, Rank = 3 };
        var b = new Item("b") { Rank = 3 };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = read == "captured" ? source.ObserveSelect(x => x.Flag && x.Rank > v ? 1 : 0) : source.ObserveSelect(x => x.Flag && x.Rank > Counted.Value ? 1 : 0);
        ElementObservation.AssertObserves(query, true);
        AssertValues(query, "once both arrived", 1, 0);
        if (moves)
        {
            v = 5;
            Counted.Value = 5;
        }
        b.Flag = true;
        AssertValues(query, "once b reached the value", 1, moves ? 0 : 1);
        b.Rank = 6;
        AssertValues(query, "once b's rank changed", 1, 1);
        a.Rank = 4;
        AssertValues(query, "once a's rank changed", 1, 1);
        if (read == "static")
            Assert.AreEqual(2, Counted.Reads, "the static was not read once by each unit for its hold");
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit which arrived faulted before it reached a value nothing announces reads the value as it is once it reaches it
    /// </summary>
    [TestMethod]
    public void AUnitWhichArrivedFaultedReadsTheValueAsItIsOnceItReachesIt()
    {
        var threshold = 3;
        var a = new Item("a");
        var b = new Item("b") { Div = 0 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => 10 / x.Div + threshold);
        ElementObservation.AssertObserves(query, true);
        items.Add(b);
        Assert.IsTrue(IsFaultOf(query.OperationFault, b), "b did not arrive faulted");
        threshold = 7;
        b.Div = 1;
        a.Div = 2;
        AssertValues(query, "once b reached the threshold after it moved", 8, 17);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit which arrived faulted before it reached a collection a captured local holds reads the collection the local holds once it reaches it, hears that collection's changes and not those of the collection the local held as it arrived
    /// </summary>
    [TestMethod]
    public void AUnitWhichArrivedFaultedListensToTheCollectionItReachesRatherThanTheOneHeldAsItArrived()
    {
        var list = new ObservableCollection<int>([1]);
        var list1 = list;
        var list2 = new ObservableCollection<int>([1, 2]);
        var a = new Item("a") { Div = 0 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => 10 / x.Div + list.Count);
        ElementObservation.AssertObserves(query, true);
        Assert.IsTrue(IsFaultOf(query.OperationFault, a), "a did not arrive faulted");
        list = list2;
        a.Div = 1;
        AssertValues(query, "once a reached the collection after the local moved", 12);
        list2.Add(3);
        AssertValues(query, "once the collection a reached changed", 13);
        Counting("Evaluated");
        list1.Add(2);
        Assert.AreEqual(0, Count("Evaluated"), "a change of the collection the local held as a arrived was heard");
        AssertValues(query, "once the collection the local held as a arrived changed", 13);
        AssertNoneApart(query, "though a read every value it reads");
    }

    /// <summary>
    /// A unit which arrived faulted before it reached a captured collection whose contents the lambda watches listens, once it reaches it, to the collection the local holds then, and not to the one it held as the unit arrived
    /// </summary>
    [TestMethod]
    public void AUnitWhichArrivedFaultedListensToTheContentsItReachesRatherThanThoseHeldAsItArrived()
    {
        var list = new ObservableCollection<int>([1]);
        var list1 = list;
        var list2 = new ObservableCollection<int>([1, 2]);
        var a = new Item("a") { Div = 0, Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => 10 / x.Div + (list.Contains(x.Rank) ? 1 : 0));
        ElementObservation.AssertObserves(query, true);
        Assert.IsTrue(IsFaultOf(query.OperationFault, a), "a did not arrive faulted");
        list = list2;
        a.Div = 1;
        AssertValues(query, "once a reached the collection after the local moved", 11);
        list2.Remove(1);
        AssertValues(query, "once the collection a reached changed", 10);
        Counting("Evaluated");
        list1.Add(2);
        Assert.AreEqual(0, Count("Evaluated"), "a change of the collection the local held as a arrived was heard");
        AssertNoneApart(query, "though a read every value it reads");
    }

    /// <summary>
    /// A unit filling a value the first arrival left unread reads the static once across its later changes
    /// </summary>
    [TestMethod]
    public void AUnitFillingAValueLeftUnreadReadsItOnceAcrossLaterChanges()
    {
        Counted.Value = 5;
        var a = new Item("a") { Rank = 1 };
        var b = new Item("b") { Flag = true, Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Flag ? Counted.Value + x.Rank : x.Rank);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual(0, Counted.Reads, "the first arrival read the static it did not reach");
        items.Add(b);
        b.Rank = 2;
        b.Rank = 3;
        a.Rank = 2;
        AssertValues(query, "once b's rank changed twice and a's once", 2, 8);
        Assert.AreEqual(1, Counted.Reads, "the static was not read once, by b, across its changes");
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit reaching a captured holder in a branch reads the holder captured when it reaches it, is evaluated only for changes of that holder, and once it leaves, a holder it alone read has no handler of the query's
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AUnitReachingAHolderInABranchReadsTheHolderCapturedWhenItReachesIt(bool moves)
    {
        var h1 = new Holder(10);
        var h2 = new Holder(20);
        var h3 = new Holder(30);
        var holder = h1;
        var a = new Item("a") { Flag = true, Rank = 1 };
        var b = new Item("b") { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Flag ? holder.Value + x.Rank : 0);
        ElementObservation.AssertObserves(query, true);
        if (moves)
            holder = h2;
        items.Add(b);
        b.Flag = true;
        AssertValues(query, "once b reached the holder", 11, moves ? 21 : 11);
        if (!moves)
        {
            Assert.AreEqual(1, h1.Adds, "the holder both units read was listened to again when b reached it");
            AssertNoneApart(query, "though each unit read every value it reads");
            return;
        }
        var bReads = b.RankReads;
        h1.Value = 15;
        AssertValues(query, "once the first holder changed", 16, 21);
        Assert.AreEqual(bReads, b.RankReads, "b was evaluated for a change of a holder it does not read");
        var aReads = a.RankReads;
        h2.Value = 25;
        AssertValues(query, "once the second holder changed", 16, 26);
        Assert.AreEqual(aReads, a.RankReads, "a was evaluated for a change of a holder it does not read");
        holder = h3;
        b.Flag = false;
        b.Flag = true;
        AssertValues(query, "once b left the branch and took it again with a third holder captured", 16, 31);
        AssertNoneApart(query, "though each unit read every value it reads");
        items.Remove(b);
        Assert.AreEqual(0, h2.Handlers, "the second holder kept a handler once b left");
        Assert.AreEqual(0, h3.Handlers, "the third holder kept a handler once b left");
        Assert.AreEqual(1, h1.Handlers, "the holder a reads does not have one handler");
    }

    /// <summary>
    /// A unit whose evaluation for a change throws past the lambda once it reached a part is owed, and what it took is let go of, so that once every unit has left the part has no handler of the query's
    /// </summary>
    [TestMethod]
    public void AUnitWhoseEvaluationThrowsPastTheLambdaLetsGoOfWhatItTook()
    {
        var holder = new Holder(10);
        var a = new Item("a") { Flag = true };
        var b = new Item("b");
        var c = new Item("c") { Flag = true };
        var items = new ObservableRangeCollection<Item>([a, b]);
        var observer = Observer();
        observer.UnhandledException += (_, e) => e.Handled = true;
        using var source = observer.ObserveReadOnlyList(items);
        using (var query = source.ObserveSelect(x => x.Flag ? holder.Value + x.Rank : 0))
        {
            ElementObservation.AssertObserves(query, true);
            AssertNoneApart(query, "though each unit read every value it reads");
            Seam("Evaluated").SetValue(null, (Action<object?>)(element =>
            {
                if (ReferenceEquals(element, b))
                    throw new InvalidOperationException("an injected defect past the lambda");
            }));
            b.Flag = true;
            Seam("Evaluated").SetValue(null, null);
            Assert.IsTrue(IsOwed(query.OperationFault, b), "b is not owed once its evaluation threw past the lambda");
            items.Add(c);
            items.Clear();
            Assert.AreEqual(0, holder.Handlers, $"the part kept {holder.Handlers} handlers once every unit left ({holder.Adds} adds, {holder.Removes} removes)");
        }
    }

    /// <summary>
    /// The listener's arrival, entered from within one of its evaluations, is a defect of the library: it is reported once, the evaluated unit is owed, and nothing is left held
    /// </summary>
    [TestMethod]
    public void AnArrivalEnteredWithinAnEvaluationIsReportedAsADefect()
    {
        var holder = new Holder(10);
        var a = new Item("a");
        var stranger = new Item("stranger");
        var items = new ObservableRangeCollection<Item>([a]);
        var reports = new List<ObserverFaultKind>();
        var observer = Observer();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Kind);
            e.Handled = true;
        };
        using var source = observer.ObserveReadOnlyList(items);
        using (var query = source.ObserveSelect(x => x.Rank + holder.Value))
        {
            ElementObservation.AssertObserves(query, true);
            var listener = Listener(query);
            var arrive = listener.GetType().GetMethod("EvaluateArriving", instance, null, [typeof(Item), typeof(object), typeof(Exception).MakeByRefType()], null)!;
            Seam("Evaluating").SetValue(null, (Action<object?>)(element =>
            {
                if (!ReferenceEquals(element, a))
                    return;
                try
                {
                    arrive.Invoke(listener, [stranger, stranger, null]);
                }
                catch (TargetInvocationException ex) when (ex.InnerException is not null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                }
            }));
            a.Rank = 1;
            Seam("Evaluating").SetValue(null, null);
            CollectionAssert.AreEqual(new[] { ObserverFaultKind.LibraryDefect }, reports, $"the arrival within an evaluation was reported as {string.Join(", ", reports)} rather than once as a defect of the library");
            Assert.IsTrue(IsOwed(query.OperationFault, a), "the unit whose evaluation was entered is not owed");
            a.Rank = 2;
        }
        Assert.AreEqual(0, holder.Handlers, "the holder kept a handler once the query was disposed of");
    }

    /// <summary>
    /// An arrival refused as a defect because the listener was evaluating is owed, and once taken and gone it leaves the base the other units are on as it found it, so the part they read is kept and its changes heard
    /// </summary>
    [TestMethod]
    public void AnArrivalRefusedAsADefectLeavesTheBaseItNeverJoinedAsItFoundIt()
    {
        var holder = new Holder(10);
        var a = new Item("a") { Rank = 1 };
        var c = new Item("c") { Rank = 2 };
        var items = new ObservableRangeCollection<Item>([a]);
        var observer = Observer();
        observer.UnhandledException += (_, e) => e.Handled = true;
        using var source = observer.ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(Fixed(x => x.Rank + holder.Value, holder));
        ElementObservation.AssertObserves(query, true);
        AssertValues(query, "once a arrived", 11);
        var listener = Listener(query);
        var evaluating = listener.GetType().GetField("evaluating", instance)!;
        evaluating.SetValue(listener, true);
        try
        {
            items.Add(c);
        }
        finally
        {
            evaluating.SetValue(listener, false);
        }
        Assert.IsTrue(IsOwed(query.OperationFault, c), "the arrival refused as a defect is not owed");
        c.Rank = 3;
        AssertValues(query, "once c, owed, changed", 11, 13);
        items.Remove(c);
        Assert.AreEqual(1, holder.Handlers, "the holder does not have one handler while a reads it");
        holder.Value = 20;
        AssertValues(query, "once the holder changed after c left", 21);
    }

    /// <summary>
    /// A unit which left a branch and took it again reads the captured value as it is then, for each owner, rather than the value the base was made with
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AUnitWhichLeftABranchReadsTheValueAsItIsWhenItTakesItAgain(string kind)
    {
        var v = 5;
        var a = new Item("a") { Flag = true, Rank = 3, Id = 2 };
        var b = new Item("b") { Flag = true, Rank = 3, Id = 1 };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        IDisposable query;
        Func<string> held;
        if (kind == "where")
        {
            var filtered = source.ObserveWhere(x => x.Flag && x.Rank > v);
            (query, held) = (filtered, () => string.Join(",", filtered.Select(one => one.Label)));
        }
        else if (kind == "select")
        {
            var projected = source.ObserveSelect(x => x.Flag && x.Rank > v ? 1 : 0);
            (query, held) = (projected, () => string.Join(",", projected));
        }
        else
        {
            var ordered = source.ObserveOrderBy(x => (IComparable)((x.Flag && x.Rank > v ? 100 : 0) + x.Id));
            (query, held) = (ordered, () => string.Join(",", ordered.Select(one => one.Label)));
        }
        using (query)
        {
            AssertObservesDirectly(kind, query);
            b.Flag = false;
            v = 1;
            b.Flag = true;
            a.Rank = 4;
            Assert.AreEqual(kind switch { "where" => "b", "select" => "0,1", _ => "a,b" }, held(), "b did not read the value as it was when it took the branch again, or a did not keep what it read");
            AssertNoneApart(query, "though each unit read every value it reads");
        }
    }

    /// <summary>
    /// A unit whose evaluation decided against the branch holding a captured value and then threw lets the value go, and reads it as it is when it takes the branch again
    /// </summary>
    [TestMethod]
    public void AUnitWhichDecidedAgainstABranchAndThenThrewReadsTheValueAfresh()
    {
        var v = 3;
        var b = new Item("b") { Flag = true };
        var items = new ObservableRangeCollection<Item>([b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => (x.Flag ? v : 0) + 10 / x.Div);
        ElementObservation.AssertObserves(query, true);
        AssertValues(query, "once b arrived", 13);
        b.Div = 0;
        b.Flag = false;
        v = 7;
        b.Div = 1;
        AssertValues(query, "once b recovered outside the branch", 10);
        b.Flag = true;
        AssertValues(query, "once b took the branch again", 17);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit whose evaluation decided against a branch and then threw, and which takes the branch again while it still throws, reads the captured value as it is then, which it shows once it no longer throws
    /// </summary>
    [TestMethod]
    public void AUnitWhichDecidedAgainstABranchAndThenThrewReadsTheValueAfreshWhileItStillThrows()
    {
        var v = 3;
        var b = new Item("b") { Flag = true };
        var items = new ObservableRangeCollection<Item>([b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => (x.Flag ? v : 0) + 10 / x.Div);
        ElementObservation.AssertObserves(query, true);
        AssertValues(query, "once b arrived", 13);
        b.Div = 0;
        b.Flag = false;
        v = 7;
        b.Flag = true;
        b.Div = 1;
        AssertValues(query, "once b took the branch again and recovered", 17);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A part of a lambda reading no value nothing announces, in a branch, is let go of once every unit has left the branch, and taken again when one takes it
    /// </summary>
    [TestMethod]
    public void APartInABranchIsLetGoOfOnceEveryUnitHasLeftTheBranch()
    {
        var holder = new Holder(10);
        var a = new Item("a") { Flag = true };
        var b = new Item("b") { Flag = true };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(Fixed(x => x.Flag ? holder.Value : 0, holder));
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual(1, holder.Handlers, "the part does not have one handler once both units reached it");
        a.Flag = false;
        Assert.AreEqual(1, holder.Handlers, "the part does not keep one handler while b still reads it");
        b.Flag = false;
        Assert.AreEqual(0, holder.Handlers, "the part kept a handler once every unit left its branch");
        a.Flag = true;
        Assert.AreEqual(1, holder.Handlers, "the part does not have one handler once a took the branch again");
        AssertValues(query, "once a took the branch again", 10, 0);
    }

    /// <summary>
    /// A unit which arrived and joined, and reached a captured value in a branch only later, keeps its own first read of it, whatever later reads of the same base's value
    /// </summary>
    [TestMethod]
    public void AUnitKeepsItsOwnFirstReadOfAValueItReachedAfterJoining()
    {
        var w = 1;
        var v = 0;
        var a = new Item("a") { A = true };
        var b = new Item("b");
        var c = new Item("c") { A = true };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + (x.A ? w : 0) + (x.B ? v : 0));
        ElementObservation.AssertObserves(query, true);
        w = 2;
        b.A = true;
        items.Add(c);
        v = 20;
        c.B = true;
        v = 30;
        c.Rank = 1;
        AssertValues(query, "once c's rank changed after v moved again", 1, 2, 23);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A part a unit reached after joining a base its split made is let go of once every unit reading it has left
    /// </summary>
    [TestMethod]
    public void APartAUnitReachedAfterJoiningIsLetGoOfOnceItsReadersLeave()
    {
        var w = 1;
        var holder = new Holder(20);
        var a = new Item("a") { A = true };
        var b = new Item("b");
        var c = new Item("c") { A = true };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + (x.A ? w : 0) + (x.B ? holder.Value : 0));
        ElementObservation.AssertObserves(query, true);
        w = 2;
        b.A = true;
        items.Add(c);
        c.B = true;
        AssertValues(query, "once c reached the holder", 1, 2, 22);
        AssertNoneApart(query, "though each unit read every value it reads");
        items.Remove(b);
        items.Remove(c);
        Assert.AreEqual(0, holder.Handlers, "the holder kept a handler once every unit reading it left");
    }

    /// <summary>
    /// A unit which split onto a base of its own reads, at its own first reach, a value it had not read, rather than one another unit read into that base
    /// </summary>
    [TestMethod]
    public void AUnitWhichSplitReadsAtItsOwnFirstReachRatherThanAnotherUnitsRead()
    {
        var w = 1;
        var v = 0;
        var a = new Item("a") { A = true };
        var b = new Item("b");
        var c = new Item("c") { A = true, B = true };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + (x.A ? w : 0) + (x.B ? v : 0));
        ElementObservation.AssertObserves(query, true);
        w = 2;
        b.A = true;
        v = 10;
        items.Add(c);
        v = 20;
        b.B = true;
        AssertValues(query, "once b reached v after c read it", 1, 22, 12);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// Once the units of a base have left, its holder has no handler of the query's, and a later arrival reading another holder is on the only base there is
    /// </summary>
    [TestMethod]
    public void ABaseWhoseUnitsHaveLeftEnds()
    {
        var h1 = new Holder(10);
        var h2 = new Holder(20);
        var holder = h1;
        var a = new Item("a") { Flag = true };
        var b = new Item("b");
        var c = new Item("c") { Flag = true };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Flag ? holder.Value : 0);
        ElementObservation.AssertObserves(query, true);
        items.Remove(a);
        items.Remove(b);
        Assert.AreEqual(0, h1.Handlers, "the first holder kept a handler once every unit left");
        holder = h2;
        items.Add(c);
        AssertValues(query, "once c arrived reading the second holder", 20);
        Assert.AreEqual(1, h2.Handlers, "the second holder does not have one handler");
        Assert.AreEqual(1, LiveBases(query), "c is not on the only live base");
    }

    /// <summary>
    /// A change of a part every unit shares, where each unit is on a base of its own, is taken in one scan visiting each unit once, and evaluates each unit once
    /// </summary>
    [TestMethod]
    public void AChangeOfAPartSharedByUnitsOnBasesOfTheirOwnIsTakenInOneScan()
    {
        const int n = 2000;
        var key = new Code(1);
        var holder = new Holder(0);
        var items = new ObservableRangeCollection<Item>(Enumerable.Range(0, n).Select(i => new Item($"e{i}") { Key = new Code(1), Rank = i % 5 }));
        using var source = Source(items);
        using var query = source.ObserveWhere(Fixed(x => x.Key == key && x.Rank > holder.Value, holder));
        ElementObservation.AssertObserves(query, true);
        AssertNoneApart(query, "though each unit read every value it reads");
        Counting("Scanning");
        Counting("Scanned");
        Counting("Evaluated");
        holder.Value = 2;
        Assert.AreEqual(n * 2 / 5, query.Count, "the filter does not hold what LINQ gives once the part changed");
        Assert.AreEqual(1, Count("Scanning"), "the change of the part was not taken in one scan");
        Assert.IsTrue(Count("Scanned") <= n, $"the scan visited {Count("Scanned")} memberships, more than the {n} there are");
        Assert.AreEqual(n, Count("Evaluated"), "each unit was not evaluated once for the change of the part");
    }

    /// <summary>
    /// A change of a part units on several bases share is taken in one scan, evaluating each unit once
    /// </summary>
    [TestMethod]
    public void AChangeOfAPartSharedAcrossBasesEvaluatesEachUnitOnce()
    {
        var v = 1;
        var holder = new Holder(0);
        var a = new Item("a");
        var b = new Item("b");
        var c = new Item("c");
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(Fixed(x => x.Rank + v + holder.Value, holder));
        ElementObservation.AssertObserves(query, true);
        v = 2;
        items.Add(b);
        v = 3;
        items.Add(c);
        AssertNoneApart(query, "though each unit read every value it reads");
        Counting("Scanning");
        var evaluated = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        Seam("Evaluated").SetValue(null, (Action<object?>)(element => evaluated[element!] = evaluated.GetValueOrDefault(element!) + 1));
        holder.Value = 10;
        AssertValues(query, "once the part changed", 11, 12, 13);
        Assert.AreEqual(1, Count("Scanning"), "the change of the part was not taken in one scan");
        Assert.AreEqual("a:1,b:1,c:1", string.Join(",", new[] { a, b, c }.Select(item => $"{item.Label}:{evaluated.GetValueOrDefault(item)}")), "each unit was not evaluated once for the change of the part");
    }

    /// <summary>
    /// An arrival reading the same captured holder as a base still live joins it rather than making another, once a later base has ended
    /// </summary>
    [TestMethod]
    public void AnArrivalJoinsTheNewestLiveBase()
    {
        var hA = new Holder(1);
        var hB = new Holder(2);
        var hC = new Holder(3);
        var holder = hA;
        var a = new Item("a");
        var b = new Item("b");
        var c = new Item("c");
        var d = new Item("d");
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + holder.Value);
        ElementObservation.AssertObserves(query, true);
        holder = hB;
        items.Add(b);
        holder = hC;
        items.Add(c);
        items.Remove(c);
        holder = hB;
        items.Add(d);
        AssertValues(query, "once d arrived reading the second holder", 1, 2, 2);
        AssertNoneApart(query, "though each unit read every value it reads");
        Assert.AreEqual(2, LiveBases(query), "d did not join the base of the holder it read");
    }

    /// <summary>
    /// A change of a part queued behind the removal of the only unit reading it evaluates no unit and reports nothing
    /// </summary>
    [TestMethod]
    public void AChangeOfAPartWhoseReadersHaveLeftEvaluatesNoUnit()
    {
        var h1 = new Holder(1);
        var h2 = new Holder(2);
        var holder = h1;
        var a = new Item("a");
        var u = new Item("u");
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + holder.Value);
        ElementObservation.AssertObserves(query, true);
        holder = h2;
        items.Add(u);
        var aReads = a.RankReads;
        u.OnNextRankRead = () =>
        {
            items.Remove(u);
            h2.Value = 5;
        };
        u.Rank = 1;
        AssertValues(query, "once u left within its own evaluation", 1);
        Assert.AreEqual(aReads, a.RankReads, "a was evaluated for a change of a part only u read");
        Assert.AreEqual(0, h2.Handlers, "the holder only u read kept a handler");
    }

    /// <summary>
    /// A change of a member read by a part every base keys by its own holder reaches the units of every base
    /// </summary>
    [TestMethod]
    public void AChangeReadByPartsKeyedByDifferentHoldersReachesEveryUnit()
    {
        var h1 = new Holder(10);
        var h2 = new Holder(20);
        var cfg = new Holder(0);
        var holder = h1;
        var a = new Item("a");
        var b = new Item("b");
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + (holder.Value + cfg.Value));
        ElementObservation.AssertObserves(query, true);
        holder = h2;
        items.Add(b);
        cfg.Value = 7;
        AssertValues(query, "once the member both parts read changed", 17, 27);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit holding two parts which read the same member is evaluated once for a change of it
    /// </summary>
    [TestMethod]
    public void AUnitHoldingTwoPartsReadingOneMemberIsEvaluatedOnceForItsChange()
    {
        var holderA = new Holder(10);
        var holderB = new Holder(20);
        var cfg = new Holder(0);
        var a = new Item("a");
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + (holderA.Value + cfg.Value) + (holderB.Value + cfg.Value));
        ElementObservation.AssertObserves(query, true);
        var reads = a.RankReads;
        cfg.Value = 7;
        AssertValues(query, "once the member both parts read changed", 44);
        Assert.AreEqual(reads + 1, a.RankReads, "a was not evaluated once for the change both its parts heard");
    }

    /// <summary>
    /// A part with nothing pinned, in a branch, is built once and keeps one handler while any unit reads it, and has none once every unit has left the branch
    /// </summary>
    [TestMethod]
    public void APartInABranchKeepsOneHandlerWhileAnyUnitReadsIt()
    {
        var holder = new Holder(10);
        var a = new Item("a") { Flag = true };
        var b = new Item("b") { Flag = true };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(Fixed(x => x.Flag ? holder.Value + x.Rank : 0, holder));
        ElementObservation.AssertObserves(query, true);
        items.Add(b);
        a.Flag = false;
        b.Rank = 2;
        AssertValues(query, "once a left the branch and b's rank changed", 0, 12);
        Assert.AreEqual(1, holder.Adds, "the part was listened to again while b still read it");
        Assert.AreEqual(0, holder.Removes, "the part's handler was removed while b still read it");
        b.Flag = false;
        Assert.AreEqual(0, holder.Handlers, "the part kept a handler once every unit left its branch");
    }

    /// <summary>
    /// A unit which split onto a base of its own without reaching a part takes no hold of the part, so that the part has no handler once every unit reading it has left its branch
    /// </summary>
    [TestMethod]
    public void AUnitWhichSplitWithoutReachingAPartTakesNoHoldOfIt()
    {
        var v = 1;
        var holder = new Holder(10);
        var a = new Item("a") { Flag = true, Rank = 5 };
        var b = new Item("b") { Rank = 5 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(Fixed(x => x.Rank > v && (x.Flag ? holder.Value : 0) >= 0 ? 1 : 0, holder));
        ElementObservation.AssertObserves(query, true);
        v = 2;
        items.Add(b);
        AssertNoneApart(query, "though each unit read every value it reads");
        a.Flag = false;
        Assert.AreEqual(0, holder.Handlers, "the part kept a handler once the only unit reading it left its branch");
    }

    /// <summary>
    /// A source reset to its own elements keeps the parts its units read, rather than letting them go and building them again
    /// </summary>
    [TestMethod]
    [DataRow("constant", "reset")]
    [DataRow("captured", "reset")]
    [DataRow("constant", "replacement without an index")]
    [DataRow("captured", "replacement without an index")]
    public void ASourceResetToItsOwnElementsKeepsThePartsItsUnitsRead(string holding, string how)
    {
        var holder = new Holder(3);
        var a = new Item("a") { Rank = 5 };
        var b = new Item("b") { Rank = 1 };
        Expression<Func<Item, int>> lambda = x => x.Rank > holder.Value ? 1 : 0;
        if (holding == "constant")
            lambda = Fixed(lambda, holder);
        var observer = Observer();
        if (how == "reset")
        {
            var items = new ObservableRangeCollection<Item>([a, b]);
            using var source = observer.ObserveReadOnlyList(items);
            using var query = source.ObserveSelect(lambda);
            ElementObservation.AssertObserves(query, true);
            items.Reset([a, b]);
            AssertValues(query, "once the source was reset to its own elements", 1, 0);
        }
        else
        {
            var items = new IndexlessSource([a, b]);
            using var source = observer.ObserveReadOnlyList(items);
            using var query = source.ObserveSelect(lambda);
            ElementObservation.AssertObserves(query, true);
            items.ReplaceWithoutIndex(a, a);
            AssertValues(query, "once the source replaced an element with itself without an index", 1, 0);
        }
        Assert.AreEqual(1, holder.Adds, "the part was listened to again across the Reset");
        Assert.AreEqual(1, holder.Removes, "the part's handler was removed before the query was disposed of, or not once after");
    }

    /// <summary>
    /// Units splitting onto bases of their own over a captured value the runtime does not compare run none of its equality while the listener decides
    /// </summary>
    [TestMethod]
    public void UnitsSplittingOverAValueTheRuntimeDoesNotCompareRunNoneOfItsEqualityInADecision()
    {
        var key = new Key(1);
        var items = new ObservableRangeCollection<Item>([new Item("a")]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + key.Part);
        ElementObservation.AssertObserves(query, true);
        Seam("Deciding").SetValue(null, (Action<bool>)(deciding => Key.Deciding = deciding));
        key = new Key(2);
        items.Add(new Item("b"));
        key = new Key(1);
        items.Add(new Item("c"));
        AssertValues(query, "once three arrived over moving keys", 1, 2, 1);
        Assert.AreEqual(0, Key.CalledWhileDeciding, "the key's equality ran while the listener decided");
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    static readonly Dictionary<int, Holder> lookedUp = [];

    /// <summary>
    /// Yields the holder kept for a key's part, an announcing object reached through a value the runtime does not compare, so that what reads it is a part pinning that value
    /// </summary>
    static Holder Lookup(Key key) =>
        lookedUp[key.Part];

    /// <summary>
    /// A unit which splits from its base as it is evaluated for a change of its own, keeping a part its base holds which was not the first taken over a value the runtime does not compare, runs none of that value's equality in the decision
    /// </summary>
    [TestMethod]
    public void AUnitSplittingForAChangeOfItsOwnKeepsItsPartRunningNoneOfItsEqualityInADecision()
    {
        lookedUp.Clear();
        lookedUp[1] = new Holder(1);
        lookedUp[2] = new Holder(2);
        var key = new Key(1);
        var v = 3;
        var b = new Item("b");
        var c = new Item("c");
        var items = new ObservableRangeCollection<Item>([new Item("a")]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + Lookup(key).Value + (x.Flag ? v : 0));
        ElementObservation.AssertObserves(query, true);
        key = new Key(2);
        items.Add(b);
        items.Add(c);
        b.Flag = true;
        v = 5;
        Seam("Deciding").SetValue(null, (Action<bool>)(deciding => Key.Deciding = deciding));
        c.Flag = true;
        AssertValues(query, "once c took the branch after the value moved", 1, 5, 7);
        Assert.AreEqual(0, Key.CalledWhileDeciding, "the key's equality ran while the listener decided");
        Assert.AreEqual(1, lookedUp[2].Handlers, "the part c kept is not the one holder listened to once");
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A unit which splits from its base as it is evaluated for a change of its own, being the last of the base's units to hold a part it keeps, takes its own hold of the part before the base lets go of it, so the part is neither torn down nor built again and its holder keeps its one handler
    /// </summary>
    [TestMethod]
    public void TheLastHolderOfAPartSplittingKeepsThePartWithoutTearingItDown()
    {
        var holder = new Holder(10);
        var v = 3;
        var a = new Item("a") { A = true, Flag = true };
        var b = new Item("b") { Flag = true };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + (x.A ? holder.Value : 0) + (x.Flag ? v : 0));
        ElementObservation.AssertObserves(query, true);
        a.Flag = false;
        v = 5;
        a.Flag = true;
        AssertValues(query, "once a took the branch after the value moved", 15, 3);
        Assert.AreEqual(1, holder.Adds, "the holder was given another handler as a split from its base");
        Assert.AreEqual(1, holder.Handlers, "the holder does not have one handler once a split from its base");
        holder.Value = 20;
        AssertValues(query, "once the holder changed", 25, 3);
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A part let go of once every unit has left its branch, whose holder's accessor throws as the part stops listening, is reported once as an accessor's throw, the units' results stand, none is owed, and later arrivals and departures take as many handlers off the holder as they put on it
    /// </summary>
    [TestMethod]
    public void APartWhoseAccessorThrowsAsItIsLetGoOfIsReportedAndTheResultsStand()
    {
        var holder = new Holder(4);
        var a = new Item("a") { Flag = true, Rank = 1 };
        var b = new Item("b") { Flag = true, Rank = 2 };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using (var query = source.ObserveSelect(Fixed(x => x.Flag ? holder.Value + x.Rank : 0, holder)))
        {
            ElementObservation.AssertObserves(query, true);
            AssertValues(query, "once both arrived in the branch", 5, 6);
            a.Flag = false;
            holder.RemoveThrows = true;
            try
            {
                using var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor);
                b.Flag = false;
                Assert.AreEqual(1, reported.Reports.Count, "the accessor which threw was not reported once, as an accessor's throw");
            }
            finally
            {
                holder.RemoveThrows = false;
            }
            AssertValues(query, "once every unit left the branch", 0, 0);
            Assert.IsFalse(IsOwed(query.OperationFault, a) || IsOwed(query.OperationFault, b), "a unit is owed for an accessor which threw");
            items.Add(new Item("c") { Flag = true });
            AssertValues(query, "once c arrived in the branch", 0, 0, 4);
            items.Clear();
        }
        Assert.AreEqual(holder.Adds, holder.Removes, $"the holder had {holder.Adds} handlers put on it and {holder.Removes} taken off");
    }

    /// <summary>
    /// A unit which leaves while the holder it follows a link to throws as the query stops listening to it lets go of its base all the same, so the part it read is let go of once no unit reads it, and the throw is reported once as an accessor's throw
    /// </summary>
    [TestMethod]
    public void AUnitLeavingWhileALinkItFollowsThrowsLetsGoOfItsBase()
    {
        var holder = new Holder(4);
        var linked = new Holder(1);
        var a = new Item("a") { Link = linked, Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(Fixed(x => x.Link!.Value + holder.Value, holder));
        ElementObservation.AssertObserves(query, true);
        AssertValues(query, "once a arrived", 5);
        Assert.AreEqual(1, holder.Handlers, "the holder does not have one handler while a reads it");
        linked.RemoveThrows = true;
        try
        {
            using var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor);
            items.Remove(a);
            Assert.AreEqual(1, reported.Reports.Count, "the accessor which threw was not reported once, as an accessor's throw");
        }
        finally
        {
            linked.RemoveThrows = false;
        }
        Assert.AreEqual(0, holder.Handlers, "the holder kept a handler once the only unit reading it left");
    }

    /// <summary>
    /// A unit which leaves while disposing of a value its lambda made throws lets go of its base all the same, so the part it read is let go of once no unit reads it
    /// </summary>
    [TestMethod]
    public void AUnitLeavingWhileDisposingOfWhatItMadeThrowsLetsGoOfItsBase()
    {
        var holder = new Holder(4);
        var a = new Item("a") { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Item));
        using var source = new CollectionObserver(new ExpressionObserver(options)).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(Fixed(x => new Made(x).Rank + holder.Value, holder));
        ElementObservation.AssertObserves(query, true);
        AssertValues(query, "once a arrived", 5);
        Assert.AreEqual(1, holder.Handlers, "the holder does not have one handler while a reads it");
        Made.DisposalThrows = true;
        var caught = 0;
        try
        {
            using var reported = UnhandledReports.Expect(report => report.Exception is InvalidOperationException);
            try
            {
                items.Remove(a);
            }
            catch (InvalidOperationException)
            {
                ++caught;
            }
            Assert.AreEqual(1, reported.Reports.Count + caught, "what the disposal threw was not reported or thrown once");
        }
        finally
        {
            Made.DisposalThrows = false;
        }
        Assert.AreEqual(0, holder.Handlers, "the holder kept a handler once the only unit reading it left");
    }

    /// <summary>
    /// An arrival reading another value than the base's, or a fault, is evaluated once
    /// </summary>
    [TestMethod]
    [DataRow("another value")]
    [DataRow("a fault")]
    public void AnArrivalReadingAnotherValueOrAFaultIsEvaluatedOnce(string reads)
    {
        var threshold = 3;
        var b = new Item("b");
        var items = new ObservableRangeCollection<Item>([new Item("a")]);
        using var source = Source(items);
        using var query = reads == "a fault" ? source.ObserveSelect(x => x.Rank + Faulting.Value) : source.ObserveSelect(x => x.Rank + threshold);
        ElementObservation.AssertObserves(query, true);
        threshold = 6;
        Faulting.Throws = reads == "a fault";
        var evaluated = 0;
        Seam("Evaluated").SetValue(null, (Action<object?>)(element =>
        {
            if (ReferenceEquals(element, b))
                ++evaluated;
        }));
        items.Add(b);
        Faulting.Throws = false;
        Assert.AreEqual(1, evaluated, "the arrival was not evaluated once");
        AssertNoneApart(query, "though each unit read every value it reads");
    }

    /// <summary>
    /// A change taken for many units of one base, each holding every value the base holds, copies the base into the evaluation state once at most
    /// </summary>
    [TestMethod]
    public void AChangeTakenForTheUnitsOfOneBaseCopiesItOnceAtMost()
    {
        var v = 1;
        var holder = new Holder(0);
        var items = new ObservableRangeCollection<Item>(Enumerable.Range(0, 100).Select(i => new Item($"e{i}") { Rank = i }));
        using var source = Source(items);
        using var query = source.ObserveSelect(Fixed(x => x.Rank + v + holder.Value, holder));
        ElementObservation.AssertObserves(query, true);
        Counting("Mirrored");
        holder.Value = 1;
        AssertValues(query, "once the part changed", [.. Enumerable.Range(0, 100).Select(i => i + 2)]);
        Assert.IsTrue(Count("Mirrored") <= 1, $"the base was copied {Count("Mirrored")} times for one change of its units");
    }

    /// <summary>
    /// A unit arriving while a captured string its part reads holds a value equal to the one its base pinned, though another instance, joins the base and reads the part the base holds, which is neither built again nor torn down, and the arrival is evaluated once
    /// </summary>
    [TestMethod]
    public void AnArrivalPinningAnEqualStringJoinsTheBaseAndReadsThePartItHolds()
    {
        var holder = new Holder(4);
        var key = "k";
        var a = new Item("a") { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => x.Rank + (holder.Value + key).Length);
        ElementObservation.AssertObserves(query, true);
        AssertValues(query, "once a arrived", 3);
        var part = NewestPart(query);
        Assert.IsNotNull(part, "the base holds no part, so the row does not try what it is for");
        key = new string('k', 1);
        var b = new Item("b") { Rank = 2 };
        items.Add(b);
        AssertValues(query, "once b arrived", 3, 4);
        Assert.AreSame(part, NewestPart(query), "the part a read was torn down and another built for an arrival pinning an equal string");
        Assert.AreEqual(1, LiveBases(query), "the arrival pinning an equal string did not join the base");
        Assert.AreEqual(1, b.RankReads, "the arrival was evaluated again");
    }

    /// <summary>
    /// A part a unit arriving in a reset replaced on its base, and which a later arrival in the same reset reads again on that base once the first left the part's branch, is held by the base again rather than lost, so that the part goes on being heard and nothing keeps a handler once the query is disposed of
    /// </summary>
    [TestMethod]
    public void APartReplacedAndTakenBackWithinOneResetIsHeldAgainByItsBase()
    {
        var holder = new Holder(10);
        var key = 1;
        var c = new Item("c") { Flag = true, Rank = 1 };
        var items = new ObservableRangeCollection<Item>([c]);
        using (var source = Source(items))
        using (var query = source.ObserveSelect(x => (x.Flag ? holder.Value + key : 0) + x.Rank))
        {
            ElementObservation.AssertObserves(query, true);
            AssertValues(query, "once c arrived", 12);
            key = 2;
            var a = new Item("a") { Flag = true, Rank = 2 };
            var b = new Item("b") { Flag = true, Rank = 3 };
            a.OnNextRankRead = () =>
            {
                key = 1;
                a.Flag = false;
            };
            items.Reset([a, b]);
            AssertValues(query, "once the source was reset", 2, 14);
            holder.Value = 20;
            AssertValues(query, "once the holder changed", 2, 24);
        }
        Assert.AreEqual(0, holder.Handlers, "a part kept a handler on the holder once the query was disposed of");
    }

    /// <summary>
    /// Two parts let go of in one take, the first of which throws as it stops listening, are both let go of: the throw is reported once, as an accessor's, and the second part keeps no handler
    /// </summary>
    [TestMethod]
    public void APartLetGoOfAfterOneWhoseAccessorThrowsIsLetGoOfInTheSameTake()
    {
        var h1 = new Holder(4);
        var h2 = new Holder(5);
        var a = new Item("a") { Flag = true, Rank = 1 };
        var b = new Item("b") { Flag = true, Rank = 2 };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Source(items);
        using (var query = source.ObserveSelect(Fixed(Fixed(x => x.Flag ? h1.Value + x.Rank + h2.Value : 0, h1), h2)))
        {
            ElementObservation.AssertObserves(query, true);
            AssertValues(query, "once both arrived in the branch", 10, 11);
            a.Flag = false;
            h1.RemoveThrows = true;
            try
            {
                using var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.EventAccessor);
                b.Flag = false;
                Assert.AreEqual(1, reported.Reports.Count, "the accessor which threw was not reported once, as an accessor's throw");
            }
            finally
            {
                h1.RemoveThrows = false;
            }
            AssertValues(query, "once every unit left the branch", 0, 0);
            Assert.AreEqual(0, h2.Handlers, "the part let go of after the one whose accessor threw kept a handler");
        }
    }
}
