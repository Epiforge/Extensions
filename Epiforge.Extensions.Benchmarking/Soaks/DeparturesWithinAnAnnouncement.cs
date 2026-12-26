namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class DeparturesWithinAnAnnouncement
{
    public interface IRanked :
        INotifyPropertyChanged
    {
        int Rank { get; }

        int Weight { get; }
    }

    public sealed class Inner(int rank) :
        IRanked
    {
        int rank = rank;

        public int Weight
        {
            get
            {
                ++WeightReads;
                return 0;
            }
        }

        public int WeightReads { get; set; }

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
    }

    /// <summary>
    /// Elements change on one thread while another takes them out of the source and puts them back, each change crossing the filter's condition or not, and once both threads are done every query holds what LINQ makes of the source
    /// </summary>
    [Soak]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void ElementsLeavingAndComingBackAsTheyChangeOnAnotherThreadLoseNoChange(bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 60; ++seed)
        {
            var inners = Enumerable.Range(0, 12).Select(i => new Inner(i)).ToList();
            var source = new ObservableRangeCollection<IRanked>(inners);
            var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
            using var sourceQuery = observer.ObserveReadOnlyList(source);
            using var filtered = sourceQuery.ObserveWhere(element => element.Rank % 2 == 0);
            using var ordered = filtered.ObserveOrderBy(element => element.Rank);
            using var projected = filtered.ObserveSelect(element => element.Rank * 10);
            using var filteredAgain = filtered.ObserveWhere(element => element.Rank % 3 != 0);
            using var start = new Barrier(2);
            var changing = Task.Run(() =>
            {
                var random = new Random(seed);
                start.SignalAndWait(patience);
                for (var i = 0; i < 100 << seed % 6; ++i)
                    inners[random.Next(inners.Count)].Rank = random.Next(100);
            });
            var moving = Task.Run(() =>
            {
                var random = new Random(seed + 1000);
                start.SignalAndWait(patience);
                for (var i = 0; i < 200; ++i)
                {
                    var index = random.Next(source.Count);
                    var element = source[index];
                    source.RemoveAt(index);
                    source.Insert(random.Next(source.Count + 1), element);
                }
            });
            Assert.IsTrue(Task.WaitAll([changing, moving], patience), $"with seed {seed}, the threads did not finish");
            var kept = source.Where(element => element.Rank % 2 == 0).ToList();
            CollectionAssert.AreEqual(kept, filtered.ToList(), $"with seed {seed}, the filter does not hold what LINQ makes of the source");
            CollectionAssert.AreEqual(kept.Select(element => element.Rank).OrderBy(rank => rank).ToList(), ordered.Select(element => element.Rank).ToList(), $"with seed {seed}, the ordering does not hold what LINQ makes of the source");
            CollectionAssert.AreEqual(kept.Select(element => element.Rank * 10).ToList(), projected.ToList(), $"with seed {seed}, the projection does not hold what LINQ makes of the source");
            CollectionAssert.AreEqual(kept.Where(element => element.Rank % 3 != 0).ToList(), filteredAgain.ToList(), $"with seed {seed}, the second filter does not hold what LINQ makes of the source");
        }
    }
}
