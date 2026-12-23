namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element whose own equality, hashing or ordering throws as a distinct query or a query for the greatest or least element takes it is faulted, the others being held as they are, until it leaves or the source is read whole again; what one throws as it leaves is reported as a comparison
/// </summary>
[TestClass]
public class ElementsWhoseComparisonThrows
{
    /// <summary>
    /// Decides whether each comparison throws
    /// </summary>
    public sealed class Trouble
    {
        public Func<object?, bool> Throws { get; set; } = _ => false;

        public List<Exception> Thrown { get; } = [];

        public void Meet(object? element)
        {
            if (!Throws(element))
                return;
            var exception = new InvalidOperationException("a comparison threw");
            Thrown.Add(exception);
            throw exception;
        }
    }

    public interface IRanked
    {
        int Rank { get; }
    }

    public class Plain(Trouble trouble, int rank) :
        IRanked,
        IComparable
    {
        public int Rank { get; } = rank;

        public int CompareTo(object? obj)
        {
            trouble.Meet(this);
            trouble.Meet(obj);
            return Rank.CompareTo(((IRanked)obj!).Rank);
        }

        public override bool Equals(object? obj)
        {
            trouble.Meet(this);
            trouble.Meet(obj);
            return obj is IRanked other && other.Rank == Rank;
        }

        public override int GetHashCode()
        {
            trouble.Meet(this);
            return Rank;
        }

        public override string ToString() =>
            $"{Rank}";
    }

    /// <summary>
    /// An element whose equal instances a query keeps apart
    /// </summary>
    public sealed class Disposable(Trouble trouble, int rank) :
        Plain(trouble, rank),
        IDisposable
    {
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// An element which could not be disposed of, so that a query counts its equal instances together
    /// </summary>
    public sealed class Sealed(Trouble trouble, int rank) :
        Plain(trouble, rank);

    public readonly struct Structure(Trouble trouble, int rank) :
        IRanked,
        IComparable
    {
        readonly Trouble trouble = trouble;

        public int Rank { get; } = rank;

        public int CompareTo(object? obj)
        {
            trouble.Meet(this);
            trouble.Meet(obj);
            return Rank.CompareTo(((IRanked)obj!).Rank);
        }

        public override bool Equals(object? obj)
        {
            trouble?.Meet(this);
            trouble?.Meet(obj);
            return obj is IRanked other && other.Rank == Rank;
        }

        public override int GetHashCode()
        {
            trouble?.Meet(this);
            return Rank;
        }

        public override string ToString() =>
            $"{Rank}";
    }

    static IReadOnlyList<object?> Faulted(Exception? fault, Trouble trouble)
    {
        if (fault is null)
            return [];
        if (fault is AggregateException aggregate)
            return [.. aggregate.InnerExceptions.SelectMany(inner => Faulted(inner, trouble))];
        Assert.IsInstanceOfType<EvaluationFaultException>(fault);
        Assert.IsTrue(trouble.Thrown.Any(thrown => ReferenceEquals(thrown, fault.InnerException)), "a fault is not of what a comparison threw");
        return [((EvaluationFaultException)fault).Element];
    }

    static (CollectionObserver Observer, List<ObserverFaultKind> Reports) Observer(Trouble trouble)
    {
        var reports = new List<ObserverFaultKind>();
        var observer = new CollectionObserver(new ExpressionObserver());
        observer.UnhandledException += (_, e) =>
        {
            Assert.IsTrue(trouble.Thrown.Any(thrown => ReferenceEquals(thrown, e.Exception)), $"{e.Exception}");
            reports.Add(e.Kind);
            e.Handled = true;
        };
        return (observer, reports);
    }

    static (IDisposable Query, Func<Exception?> Fault, Func<string> Shown) Observe(IObservableCollectionQuery<Plain> source, string kind)
    {
        if (kind == "distinct")
        {
            var distinct = source.ObserveDistinct();
            return (distinct, () => distinct.OperationFault, () => string.Join(",", distinct.Select(element => element.Rank)));
        }
        var extreme = kind switch
        {
            "max" => source.ObserveMax(),
            "min" => source.ObserveMin(),
            "max by" => source.ObserveMaxBy(element => element),
            _ => source.ObserveMinBy(element => element)
        };
        return (extreme, () => extreme.Evaluation.Fault, () => $"{extreme.Evaluation.Result?.Rank}");
    }

    [TestMethod]
    [DataRow("distinct", "1,2,3", "1,2")]
    [DataRow("max", "3", "2")]
    [DataRow("min", "1", "1")]
    [DataRow("max by", "3", "2")]
    [DataRow("min by", "1", "1")]
    public void AnElementWhoseComparisonThrowsAsItArrivesIsFaultedUntilItLeaves(string kind, string withAnother, string before)
    {
        var trouble = new Trouble();
        var (observer, reports) = Observer(trouble);
        var touchy = new Plain(trouble, 5);
        var source = new ObservableRangeCollection<Plain>([new(trouble, 1), new(trouble, 2)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        var (query, fault, shown) = Observe(sourceQuery, kind);
        using (query)
        {
            trouble.Throws = element => ReferenceEquals(element, touchy);
            source.Add(touchy);
            Assert.AreSame(touchy, Faulted(fault(), trouble).Single());
            if (kind == "distinct")
                Assert.AreEqual(before, shown());
            source.Add(new(trouble, 3));
            Assert.AreSame(touchy, Faulted(fault(), trouble).Single());
            if (kind == "distinct")
                Assert.AreEqual(withAnother, shown());
            source.RemoveAt(2);
            Assert.IsNull(fault());
            Assert.AreEqual(withAnother, shown());
            Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
        }
    }

    [TestMethod]
    [DataRow("distinct", "1,2")]
    [DataRow("max", "2")]
    [DataRow("min", "1")]
    [DataRow("max by", "2")]
    [DataRow("min by", "1")]
    public void AnElementWhoseComparisonThrowsAsTheQueryIsBuiltIsFaultedUntilTheSourceIsReadAgain(string kind, string without)
    {
        var trouble = new Trouble();
        var (observer, reports) = Observer(trouble);
        var touchy = new Plain(trouble, 0);
        Plain[] elements = [new(trouble, 1), touchy, new(trouble, 2)];
        var source = new ObservableRangeCollection<Plain>(elements);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        trouble.Throws = element => ReferenceEquals(element, touchy);
        var (query, fault, shown) = Observe(sourceQuery, kind);
        using (query)
        {
            Assert.AreSame(touchy, Faulted(fault(), trouble).Single());
            source.Reset(elements);
            Assert.AreSame(touchy, Faulted(fault(), trouble).Single());
            if (kind == "distinct")
                Assert.AreEqual(without, shown());
            trouble.Throws = _ => false;
            source.Reset(elements);
            Assert.IsNull(fault());
            Assert.AreEqual(kind switch { "distinct" => "1,2,0", "max" or "max by" => "2", _ => "0" }, shown());
            Assert.AreEqual(0, reports.Count, string.Join(", ", reports));
        }
    }

    [TestMethod]
    [DataRow("distinct", "1,2")]
    [DataRow("max", "2")]
    [DataRow("min", "1")]
    [DataRow("max by", "2")]
    [DataRow("min by", "1")]
    public void AnElementWhoseComparisonThrowsAsItLeavesIsHeldNoMoreAndReported(string kind, string without)
    {
        var trouble = new Trouble();
        var (observer, reports) = Observer(trouble);
        var touchy = new Plain(trouble, kind.StartsWith("min", StringComparison.Ordinal) ? 0 : 5);
        var source = new ObservableRangeCollection<Plain>([new(trouble, 1), touchy, new(trouble, 2)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        var (query, fault, shown) = Observe(sourceQuery, kind);
        using (query)
        {
            trouble.Throws = element => ReferenceEquals(element, touchy);
            source.RemoveAt(1);
            Assert.AreEqual(without, shown());
            Assert.IsNull(fault());
            Assert.AreNotEqual(0, reports.Count);
            Assert.IsTrue(reports.All(report => report == ObserverFaultKind.ConsumerComparison), string.Join(", ", reports));
        }
    }

    [TestMethod]
    [DataRow("plain")]
    [DataRow("disposable")]
    [DataRow("sealed")]
    [DataRow("structure")]
    public void ComparisonsWhichThrowAtRandomLeaveADistinctQueryAndAMaximumHoldingEveryElementNotFaulted(string kind)
    {
        for (var seed = 0; seed < 150; ++seed)
            switch (kind)
            {
                case "plain":
                    Play(seed, static (trouble, rank) => new Plain(trouble, rank));
                    break;
                case "disposable":
                    Play(seed, static (trouble, rank) => new Disposable(trouble, rank));
                    break;
                case "sealed":
                    Play(seed, static (trouble, rank) => new Sealed(trouble, rank));
                    break;
                default:
                    Play(seed, static (trouble, rank) => new Structure(trouble, rank));
                    break;
            }
    }

    /// <summary>
    /// Whether two boxes are of one occurrence: one instance, or structures of the same fields, whatever the bytes between those hold
    /// </summary>
    static bool IsSame(object? element, object? other) =>
        element is Structure structure && other is Structure otherStructure ? structure.Rank == otherStructure.Rank : ReferenceEquals(element, other);

    static void Play<T>(int seed, Func<Trouble, int, T> make)
        where T : IRanked
    {
        var random = new Random(seed);
        var trouble = new Trouble();
        var (observer, reports) = Observer(trouble);
        var made = Enumerable.Range(0, 12).Select(index => make(trouble, index % 5)).ToArray();
        var source = new ObservableRangeCollection<T>([made[0], made[6]]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var distinct = sourceQuery.ObserveDistinct();
        using var max = sourceQuery.ObserveMax();
        var told = distinct.ToList();
        distinct.CollectionChanged += (_, e) =>
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    told.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<T>());
                    break;
                case NotifyCollectionChangedAction.Remove:
                    told.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                    break;
                case NotifyCollectionChangedAction.Replace:
                    told[e.NewStartingIndex] = (T)e.NewItems![0]!;
                    break;
                default:
                    told = [.. distinct];
                    break;
            }
        };
        for (var step = 0; step < 60; ++step)
        {
            var oneIn = random.Next(4) == 0 ? 0 : random.Next(2, 25);
            trouble.Throws = _ => oneIn > 0 && random.Next(oneIn) == 0;
            switch (random.Next(8))
            {
                case 0 or 1 or 2:
                    source.Insert(random.Next(source.Count + 1), made[random.Next(made.Length)]);
                    break;
                case 3 or 4 when source.Count > 0:
                    source.RemoveAt(random.Next(source.Count));
                    break;
                case 5:
                    source.AddRange([made[random.Next(made.Length)], made[random.Next(made.Length)]]);
                    break;
                case 6 when source.Count > 0:
                    source[random.Next(source.Count)] = made[random.Next(made.Length)];
                    break;
                default:
                    if (random.Next(3) == 0)
                        source.Reset([.. Enumerable.Range(0, random.Next(6)).Select(_ => made[random.Next(made.Length)])]);
                    break;
            }
            trouble.Throws = _ => false;
            var where = $"seed {seed}, step {step}";
            var held = source.Select(element => (object)element).ToList();
            foreach (var faulted in Faulted(distinct.OperationFault, trouble))
            {
                var index = held.FindIndex(element => IsSame(element, faulted));
                Assert.IsTrue(index >= 0, $"{where}: the distinct query faults an element its source does not hold");
                held.RemoveAt(index);
            }
            Assert.AreEqual(string.Join(",", held.Select(element => ((IRanked)element).Rank).Distinct().OrderBy(rank => rank)), string.Join(",", distinct.Select(element => element.Rank).OrderBy(rank => rank)), $"{where}: the distinct query does not hold what its source does");
            Assert.IsTrue(distinct.All(element => source.Any(occurring => typeof(T) != typeof(Disposable) || ReferenceEquals(occurring, element))), $"{where}: the distinct query holds an instance its source does not");
            Assert.AreEqual(string.Join(",", distinct.Select(element => element.Rank)), string.Join(",", told.Select(element => element.Rank)), $"{where}: the distinct query told of other elements than it holds");
            if (source.Count == 0)
                Assert.IsNotInstanceOfType<EvaluationFaultException>(max.Evaluation.Fault, where);
            else if (max.Evaluation.Fault is null)
                Assert.AreEqual(source.Max(element => element.Rank), max.Evaluation.Result.Rank, where);
            else
                Assert.IsTrue(Faulted(max.Evaluation.Fault, trouble).All(faulted => source.Any(element => IsSame(element, faulted))), $"{where}: the maximum faults an element its source does not hold");
        }
        source.Clear();
        Assert.IsNull(distinct.OperationFault);
        Assert.AreEqual(0, distinct.Count);
        source.AddRange([made[0], made[4]]);
        Assert.IsNull(max.Evaluation.Fault);
        Assert.AreEqual(4, max.Evaluation.Result.Rank);
        Assert.IsTrue(reports.All(report => report == ObserverFaultKind.ConsumerComparison), string.Join(", ", reports.Distinct()));
    }

    /// <summary>
    /// A source which tells of a structure let go of by a box of the row's own, whose fields are the same and whose other bytes need not be
    /// </summary>
    sealed class Telling(params Structure[] elements) :
        List<Structure>(elements),
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Take(Structure element)
        {
            Add(element);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (object)element, Count - 1));
        }

        public void LetGo(int index, object told)
        {
            RemoveAt(index);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, told, index));
        }
    }

    [TestMethod]
    public void AStructureFaultedIsLetGoOfWhateverTheBytesBetweenItsFieldsHold()
    {
        var trouble = new Trouble();
        var (observer, reports) = Observer(trouble);
        var source = new Telling(new Structure(trouble, 1));
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var distinct = sourceQuery.ObserveDistinct();
        using var max = sourceQuery.ObserveMax();
        trouble.Throws = _ => true;
        source.Take(new Structure(trouble, 5));
        trouble.Throws = _ => false;
        Assert.IsNotNull(distinct.OperationFault);
        Assert.IsNotNull(max.Evaluation.Fault);
        source.Take(new Structure(trouble, 5));
        object told = source[1];
        Unsafe.Add(ref Unsafe.As<Structure, byte>(ref Unsafe.Unbox<Structure>(told)), Unsafe.SizeOf<Structure>() - 1) ^= 1;
        Assert.AreEqual(5, ((Structure)told).Rank);
        source.LetGo(1, told);
        Assert.IsNull(distinct.OperationFault);
        Assert.IsNull(max.Evaluation.Fault);
        Assert.AreEqual("1,5", string.Join(",", distinct.Select(element => element.Rank)));
        Assert.AreEqual(5, max.Evaluation.Result.Rank);
        Assert.AreEqual(0, reports.Count);
    }
}