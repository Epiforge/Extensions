namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter building an observation of each occurrence, whose predicate throws one and the same exception for several elements, as where what it shares throws, keeps the fault of each element apart from the others'; a filter asked to observe its elements itself builds an observation of each for such a predicate
/// </summary>
[TestClass]
public class FaultsSharedByElements
{
    public sealed class Ranked(int rank, bool skip) :
        INotifyPropertyChanged
    {
        Action? onNextRead;
        int rank = rank;

        public int Rank
        {
            get
            {
                Interlocked.Exchange(ref onNextRead, null)?.Invoke();
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public bool Skip { get; } = skip;

        public event PropertyChangedEventHandler? PropertyChanged;

        public void OnNextRead(Action reading) =>
            Volatile.Write(ref onNextRead, reading);
    }

    public sealed class Holder :
        INotifyPropertyChanged
    {
        public static readonly InvalidOperationException Thrown = new("the limit cannot be read");

        public int Limit =>
            throw Thrown;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
            }
            remove
            {
            }
        }
    }

    /// <summary>
    /// Two elements fault with the same exception thrown by what the predicate shares; one of them comes to fault with another exception of its own; once both have left, beside an element the predicate passes over, the filter reports no fault
    /// </summary>
    [TestMethod]
    public void AnElementFaultingAnewDoesNotTakeTheSharedFaultOfAnotherElement()
    {
        var holder = new Holder();
        var a = new Ranked(1, false);
        var b = new Ranked(1, false);
        var c = new Ranked(1, true);
        var source = new ObservableRangeCollection<Ranked>(new[] { a, b, c });
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Skip || 10 / ranked.Rank > holder.Limit);
        ElementObservation.AssertObserves(query, false);
        Assert.IsNotNull(query.OperationFault, "the filter did not report the fault of elements whose predicate throws");
        b.Rank = 0;
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting faults where two elements still fault");
        source.Remove(a);
        Assert.IsNotNull(query.OperationFault, "the filter stopped reporting the fault of an element still held, another having been removed");
        source.Remove(b);
        Assert.IsNull(query.OperationFault, $"the filter still reported a fault once no element whose predicate throws remained: {query.OperationFault?.Message}");
    }

    /// <summary>
    /// An element occurring once arrives again in a range whose earlier element's getter makes the element's predicate throw as it is read; the filter reports an entry for each occurrence of the element, as many as it has, however the change of the element is taken
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementArrivingAgainAsAGetterMakesItFaultHasAnEntryForEachOccurrence(bool observesElementsDirectly)
    {
        var shared = new Ranked(0, false);
        var x = new Ranked(1, false);
        var y = new Ranked(5, false);
        var source = new ObservableRangeCollection<Ranked>(new[] { x });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => 10 / (ranked.Rank - shared.Rank) > 0);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        Assert.IsNull(query.OperationFault, "the filter reported a fault before any element's predicate threw");
        y.OnNextRead(() => shared.Rank = 1);
        source.AddRange(new[] { y, x });
        Assert.AreEqual(1, shared.Rank, "no getter changed what the predicate shares as the range arrived, so this row does not try what it is for");
        var entries = query.OperationFault is AggregateException aggregate ? aggregate.InnerExceptions.Count : query.OperationFault is null ? 0 : 1;
        Assert.AreEqual(2, entries, $"the filter does not report an entry for each faulting occurrence: {query.OperationFault?.Message}");
    }
}
