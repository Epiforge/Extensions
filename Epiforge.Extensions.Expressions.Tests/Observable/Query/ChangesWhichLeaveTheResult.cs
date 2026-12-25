namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A change of an element of a filter or projection which reads nothing but its members is evaluated for once whatever it leads to, and nothing which comes meanwhile is lost where it leaves the result as it was
/// </summary>
[TestClass]
public class ChangesWhichLeaveTheResult
{
    sealed class Ranked(int rank) :
        INotifyPropertyChanged
    {
        static readonly PropertyChangedEventArgs rankChanged = new(nameof(Rank));

        int rank = rank;

        public Action? OnRead { get; set; }

        public int Rank
        {
            get
            {
                ++Reads;
                var value = rank;
                if (OnRead is { } onRead)
                {
                    OnRead = null;
                    onRead();
                }
                return value;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, rankChanged);
            }
        }

        public int Reads { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static void OnAnotherThread(Action action)
    {
        var thread = new Thread(() => action())
        {
            IsBackground = true
        };
        thread.Start();
        Assert.IsTrue(thread.Join(patience), "the other thread never returned");
    }

    [TestMethod]
    [DataRow(8, true)]
    [DataRow(1, false)]
    public void AFilterEvaluatesOnce(int rank, bool stays)
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        element.Reads = 0;
        element.Rank = rank;
        Assert.AreEqual(1, element.Reads);
        Assert.AreEqual(stays ? 1 : 0, query.Count);
    }

    [TestMethod]
    [DataRow(8, 0)]
    [DataRow(900, 9)]
    public void AProjectionEvaluatesOnce(int rank, int result)
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(ranked => ranked.Rank / 100);
        element.Reads = 0;
        element.Rank = rank;
        Assert.AreEqual(1, element.Reads);
        Assert.AreEqual(result, query[0]);
    }

    [TestMethod]
    public void AFilterSettlesOnWhatAGetterMakesItsElement()
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        element.OnRead = () => element.Rank = 1;
        element.Rank = 8;
        Assert.AreEqual(0, query.Count);
    }

    [TestMethod]
    public void AProjectionSettlesOnWhatAGetterMakesItsElement()
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(ranked => ranked.Rank / 100);
        element.OnRead = () => element.Rank = 900;
        element.Rank = 8;
        Assert.AreEqual(9, query[0]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChangeOfAnotherElementMeanwhileIsTaken(bool onAnotherThread)
    {
        var element = new Ranked(9);
        var other = new Ranked(1);
        var source = new ObservableRangeCollection<Ranked>([element, other]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        element.OnRead = () =>
        {
            if (onAnotherThread)
                OnAnotherThread(() => other.Rank = 9);
            else
                other.Rank = 9;
        };
        element.Rank = 8;
        CollectionAssert.AreEqual(new[] { element, other }, query.ToList());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementRemovedMeanwhileLeaves(bool onAnotherThread)
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        element.OnRead = () =>
        {
            if (onAnotherThread)
                OnAnotherThread(() => source.RemoveAt(0));
            else
                source.RemoveAt(0);
        };
        element.Rank = 8;
        Assert.AreEqual(0, query.Count);
    }

    [TestMethod]
    public void AQueryDisposedOfMeanwhileLeavesNothingCached()
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        var observer = ElementObservation.Observer(true);
        using (var sourceQuery = observer.ObserveReadOnlyList(source))
        {
            var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
            element.OnRead = () => query.Dispose();
            element.Rank = 8;
        }
        element.Reads = 0;
        element.Rank = 7;
        Assert.AreEqual(0, element.Reads);
        Assert.AreEqual(0, observer.ExpressionObserver.CachedObservableExpressions);
    }

    [TestMethod]
    public void AChangeAnEvaluationOfAnotherQueryLedToIsCountedAlongItsLine()
    {
        const int bound = 2000;
        var (first, second, other) = (new Ranked(9), new Ranked(9), new Ranked(9));
        var source = new ObservableRangeCollection<Ranked>([first, second]);
        var otherSource = new ObservableRangeCollection<Ranked>([other]);
        var observer = ElementObservation.Observer(true);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var otherSourceQuery = observer.ObserveReadOnlyList(otherSource);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        using var otherQuery = otherSourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        var evaluations = 0;
        void Follow(Ranked read, Ranked next) =>
            read.OnRead = () =>
            {
                if (++evaluations >= bound)
                    return;
                other.OnRead = () =>
                {
                    Follow(next, read);
                    next.Rank = 8;
                };
                other.Rank = 8;
            };
        Follow(first, second);
        first.Rank = 8;
        Assert.IsTrue(evaluations < bound, "two queries whose evaluations led to one another never settled");
    }

    [TestMethod]
    [DataRow(8, 1, "Remove")]
    [DataRow(1, 8, "Remove Add")]
    public void AChangeOfItOnAnotherThreadMeanwhileIsTaken(int rank, int meanwhile, string moves)
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var filter = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        var told = new List<string>();
        ((INotifyCollectionChanged)filter).CollectionChanged += (_, e) => told.Add($"{e.Action}");
        element.OnRead = () => OnAnotherThread(() => element.Rank = meanwhile);
        element.Rank = rank;
        Assert.AreEqual(meanwhile > 5 ? 1 : 0, filter.Count);
        Assert.AreEqual(moves, string.Join(" ", told));
    }

    [TestMethod]
    public void AProjectionsChangeOfItOnAnotherThreadMeanwhileIsTaken()
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(ranked => ranked.Rank / 100);
        element.OnRead = () => OnAnotherThread(() => element.Rank = 900);
        element.Rank = 8;
        Assert.AreEqual(9, query[0]);
    }

    [TestMethod]
    public void AProjectionsFaultClearsWhereItsResultIsTheOneShownForAFault()
    {
        var element = new Ranked(4);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(ranked => 12 / ranked.Rank);
        element.Rank = 0;
        Assert.IsNotNull(query.OperationFault);
        element.Reads = 0;
        element.Rank = 60;
        Assert.AreEqual(1, element.Reads);
        Assert.IsNull(query.OperationFault);
        Assert.AreEqual(0, query[0]);
    }

    [TestMethod]
    public void AFaultIsKeptAndClearsAfterOneEvaluationEach()
    {
        var element = new Ranked(4);
        var source = new ObservableRangeCollection<Ranked>([element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => 12 / ranked.Rank > 5);
        element.Reads = 0;
        element.Rank = 0;
        Assert.AreEqual(1, element.Reads);
        Assert.IsNotNull(query.OperationFault);
        element.Reads = 0;
        element.Rank = 6;
        Assert.AreEqual(1, element.Reads);
        Assert.IsNull(query.OperationFault);
        Assert.AreEqual(0, query.Count);
    }

    [TestMethod]
    public void EveryPlaceOfAnElementHeldTwiceFollowsIt()
    {
        var element = new Ranked(9);
        var source = new ObservableRangeCollection<Ranked>([element, new(1), element]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        element.Rank = 8;
        Assert.AreEqual(2, query.Count);
        element.Rank = 1;
        Assert.AreEqual(0, query.Count);
    }

    public sealed class Made(Origin origin) :
        IDisposable,
        INotifyPropertyChanged
    {
        int rank = 9;

        public bool IsDisposed { get; private set; }

        public Action? OnRead { get; set; }

        public Origin Origin { get; } = origin;

        public int Rank
        {
            get
            {
                if (OnRead is { } onRead)
                {
                    OnRead = null;
                    onRead();
                }
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Dispose() =>
            IsDisposed = true;
    }

    public sealed class Origin;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueIsNotDisposedOfAsItIsEvaluatedFor(bool onAnotherThread)
    {
        var source = new ObservableRangeCollection<Origin>([new()]);
        var options = new ExpressionObserverOptions
        {
            ObservesElementsDirectly = true
        };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Origin));
        using var sourceQuery = new CollectionObserver(new ExpressionObserver(options)).ObserveReadOnlyList(source);
        using var making = sourceQuery.ObserveSelect(origin => new Made(origin));
        using var query = making.ObserveWhere(value => value.Rank > 5);
        ElementObservation.AssertObserves(query, true);
        var made = query[0];
        var disposedOfAsRead = false;
        made.OnRead = () =>
        {
            if (onAnotherThread)
                OnAnotherThread(() => source.RemoveAt(0));
            else
                source.RemoveAt(0);
            disposedOfAsRead = made.IsDisposed;
        };
        made.Rank = 8;
        Assert.IsFalse(disposedOfAsRead, "the value was disposed of as the query evaluated for it");
        Assert.AreEqual(0, query.Count);
        Assert.IsTrue(made.IsDisposed, "the value was never disposed of");
    }
}
