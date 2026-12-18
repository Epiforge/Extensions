namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Elements whose getters announce changes to one another as they are read, so that evaluating one asks for the other and the other for the first, on one thread, and an observation whose being held as faulted is met by a handler which throws
/// </summary>
[TestClass]
public class SelfAnnouncingCycles
{
    /// <summary>
    /// An element whose rank, when told to, announces a change of its partner's rank as it is read, a set number of times
    /// </summary>
    public sealed class Crossing :
        INotifyPropertyChanged
    {
        public Crossing(int rank) =>
            this.rank = rank;

        int echoesLeft;
        PropertyChangedEventHandler? handlers;
        int rank;
        int reads;

        public Crossing? Partner { get; set; }

        public int PeekRank =>
            Volatile.Read(ref rank);

        public int Rank
        {
            get
            {
                Interlocked.Increment(ref reads);
                var value = rank;
                if (Volatile.Read(ref echoesLeft) > 0 && Interlocked.Decrement(ref echoesLeft) >= 0)
                    Partner?.Raise(nameof(Rank));
                return value;
            }
            set
            {
                rank = value;
                Raise(nameof(Rank));
            }
        }

        public int Reads =>
            Volatile.Read(ref reads);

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

        /// <summary>
        /// Has each of the next reads of <see cref="Rank"/> announce a change of the partner's, the specified number of times
        /// </summary>
        public void Echo(int times) =>
            Volatile.Write(ref echoesLeft, times);

        void Raise(string propertyName)
        {
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public override string ToString() =>
            $"({rank})";
    }

    /// <summary>
    /// How many times each element announces its partner in the rows below, enough that a path which evaluated again for each would be seen to, and few enough that it finishes
    /// </summary>
    const int endlessEchoes = 1000;

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static bool NamesNeverSettling(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("never settled", StringComparison.Ordinal))
                return true;
            if (current is AggregateException aggregate && aggregate.InnerExceptions.Any(NamesNeverSettling))
                return true;
        }
        return false;
    }

    static IDisposable Query(string kind, IObservableCollectionQuery<Crossing> sourceQuery) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(crossing => crossing.Rank > 3),
            "select" => (IDisposable)sourceQuery.ObserveSelect(crossing => crossing.Rank + 1),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(crossing => (IComparable)crossing.Rank)
        };

    static Exception? FaultOf(IDisposable query) =>
        query switch
        {
            IObservableCollectionQuery<Crossing> elements => elements.OperationFault,
            IObservableCollectionQuery<int> ranks => ranks.OperationFault,
            _ => throw new ArgumentException("the query is of no kind this row builds", nameof(query))
        };

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void TwoElementsOfOneQueryWhichAnnounceEachOtherEveryTimeTheyAreReadFaultRatherThanBeingEvaluatedWithoutEnd(string kind)
    {
        var first = new Crossing(5);
        var second = new Crossing(6);
        first.Partner = second;
        second.Partner = first;
        var source = new ObservableRangeCollection<Crossing>(new[] { first, second });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = Query(kind, sourceQuery);
        Assert.IsNull(FaultOf(query));
        var reads = first.Reads + second.Reads;
        first.Echo(endlessEchoes);
        second.Echo(endlessEchoes);
        var changing = Task.Factory.StartNew(() => first.Rank = 7, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(changing.Wait(patience), "the change of an element which announces its partner, whose getter announces it back, never finished");
        first.Echo(0);
        second.Echo(0);
        Assert.IsTrue(first.Reads + second.Reads - reads < 100, $"the two elements were read {first.Reads + second.Reads - reads} times for one change, each evaluated again for the other's announcements");
        Assert.IsTrue(NamesNeverSettling(FaultOf(query)), $"the fault was {FaultOf(query)?.ToString() ?? "none"}");
    }

    [TestMethod]
    public void ElementsOfTwoQueriesWhichAnnounceEachOtherEveryTimeTheyAreReadFaultRatherThanBeingEvaluatedWithoutEnd()
    {
        var first = new Crossing(5);
        var second = new Crossing(6);
        first.Partner = second;
        second.Partner = first;
        var observer = ElementObservation.Observer(true);
        using var firstSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<Crossing>(new[] { first }));
        using var secondSource = observer.ObserveReadOnlyList(new ObservableRangeCollection<Crossing>(new[] { second }));
        using var where = firstSource.ObserveWhere(crossing => crossing.Rank > 3);
        using var otherWhere = secondSource.ObserveWhere(crossing => crossing.Rank > 4);
        var reads = first.Reads + second.Reads;
        first.Echo(endlessEchoes);
        second.Echo(endlessEchoes);
        var changing = Task.Factory.StartNew(() => first.Rank = 7, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(changing.Wait(patience), "the change of an element which announces another query's element, whose getter announces it back, never finished");
        first.Echo(0);
        second.Echo(0);
        Assert.IsTrue(first.Reads + second.Reads - reads < 100, $"the two elements were read {first.Reads + second.Reads - reads} times for one change, each evaluated again for the other's announcements");
        Assert.IsTrue(NamesNeverSettling(where.OperationFault) || NamesNeverSettling(otherWhere.OperationFault), $"the faults were {where.OperationFault?.ToString() ?? "none"} and {otherWhere.OperationFault?.ToString() ?? "none"}");
    }

    [TestMethod]
    public void AnObservationHeldAsFaultedWhileAHandlerOfThatThrowsStillTakesLaterChanges()
    {
        var element = new SelfAnnouncingElements.Echoing(5);
        var observer = ExpressionObserverHelpers.Create(true);
        using var observation = observer.Observe(echoing => echoing.Rank + echoing.Other, element);
        var throwing = 1;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        observation.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((sender, e) =>
        {
            if (observation.Evaluation.Fault is not null && Interlocked.Exchange(ref throwing, 0) == 1)
                throw onPurpose.Keep(new InvalidOperationException("a handler of the observation's being held as faulted threw"));
        });
        element.Echo(endlessEchoes);
        var changing = Task.Factory.StartNew(() =>
        {
            try
            {
                element.Rank = 6;
            }
            catch (InvalidOperationException)
            {
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(changing.Wait(patience), "the change of an element which announces itself as it is read never finished");
        Assert.AreEqual(0, throwing, "the handler never threw, so this row does not try what it is for");
        element.Echo(0);
        var later = Task.Factory.StartNew(() => element.Rank = 9, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(later.Wait(patience), "a later change never finished");
        Assert.IsNull(observation.Evaluation.Fault, $"the observation did not take a later change, its being held as faulted having thrown; the fault was {observation.Evaluation.Fault}");
        Assert.AreEqual(9, observation.Evaluation.Result);
    }
}
