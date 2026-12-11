namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A selection observing its elements itself asks once, for each change of an element it takes, whether the element's new result is the one it has
/// </summary>
[TestClass]
public class ResultComparisonCounts
{
    /// <summary>
    /// Counts how often results are asked whether they equal another
    /// </summary>
    public sealed class Tally
    {
        int asked;

        public int Asked =>
            Volatile.Read(ref asked);

        public void Ask() =>
            Interlocked.Increment(ref asked);
    }

    /// <summary>
    /// A result equal to another of the same value, which tallies each time it is asked
    /// </summary>
    public sealed class Counted(int value, Tally tally)
    {
        public int Value { get; } = value;

        public override bool Equals(object? obj)
        {
            tally.Ask();
            return obj is Counted other && other.Value == Value;
        }

        public override int GetHashCode() =>
            Value;
    }

    /// <summary>
    /// An element whose result is made anew from its rank each time it is read
    /// </summary>
    public sealed class Ranked(int rank, Tally tally) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Result)));
            }
        }

        public Counted Result =>
            new(rank, tally);

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A selection observing its elements itself, one of whose elements changes so that its result changes, asks once whether the new result is the one it has
    /// </summary>
    [TestMethod]
    public void ASelectionAsksOnceWhetherAChangedResultIsTheOneItHas()
    {
        var tally = new Tally();
        var changing = new Ranked(2, tally);
        var source = new ObservableRangeCollection<Ranked>(new[] { new Ranked(1, tally), changing, new Ranked(3, tally) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(ranked => ranked.Result);
        var askedBefore = tally.Asked;
        changing.Rank = 5;
        var asked = tally.Asked - askedBefore;
        Assert.AreEqual("1,5,3", string.Join(",", query.Select(result => result.Value)), "the selection did not take the element's new result");
        Assert.AreEqual(1, asked, "the selection did not ask once whether the changed result is the one it has");
    }

    /// <summary>
    /// A selection observing its elements itself, one of whose elements changes so that its result is equal to the one it has, asks once whether it is
    /// </summary>
    [TestMethod]
    public void ASelectionAsksOnceWhetherAnUnchangedResultIsTheOneItHas()
    {
        var tally = new Tally();
        var changing = new Ranked(2, tally);
        var source = new ObservableRangeCollection<Ranked>(new[] { new Ranked(1, tally), changing, new Ranked(3, tally) });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(ranked => ranked.Result);
        var raised = 0;
        query.CollectionChanged += (_, _) => ++raised;
        var askedBefore = tally.Asked;
        changing.Rank = 2;
        var asked = tally.Asked - askedBefore;
        Assert.AreEqual("1,2,3", string.Join(",", query.Select(result => result.Value)), "the selection does not hold what its elements yield");
        Assert.AreEqual(0, raised, "the selection announced a result equal to the one it had");
        Assert.AreEqual(1, asked, "the selection did not ask once whether the unchanged result is the one it has");
    }
}
