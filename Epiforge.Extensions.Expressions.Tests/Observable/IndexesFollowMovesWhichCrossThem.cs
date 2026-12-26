namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
public class IndexesFollowMovesWhichCrossThem
{
    public sealed class QuietList(IEnumerable<string> items) :
        ObservableRangeCollection<string>(items),
        IReadOnlyList<string>
    {
        public int Reads { get; private set; }

        string IReadOnlyList<string>.this[int index]
        {
            get
            {
                ++Reads;
                return this[index];
            }
        }

        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
        }
    }

    public sealed class Screen(IReadOnlyList<string> rows)
    {
        public IReadOnlyList<string> Rows { get; } = rows;
    }

    const int total = 7;

    static IEnumerable<(int From, int To, int Index)> Moves(int count) =>
        from @from in Enumerable.Range(0, total - count + 1)
        from to in Enumerable.Range(0, total - count + 1)
        where @from != to
        from index in Enumerable.Range(0, total)
        select (@from, to, index);

    static IEnumerable<string> Names =>
        Enumerable.Range(0, total).Select(i => $"row {i}");

    static bool Crosses(int from, int to, int count, int index) =>
        !Names.ElementAt(index).Equals(Moved(from, to, count)[index], StringComparison.Ordinal);

    static List<string> Moved(int from, int to, int count)
    {
        var names = Names.ToList();
        var moving = names.GetRange(from, count);
        names.RemoveRange(from, count);
        names.InsertRange(to, moving);
        return names;
    }

    [TestMethod]
    [DataRow("collection", 1, false)]
    [DataRow("collection", 1, true)]
    [DataRow("collection", 2, false)]
    [DataRow("collection", 2, true)]
    [DataRow("root", 1, false)]
    [DataRow("root", 1, true)]
    [DataRow("root", 2, false)]
    [DataRow("root", 2, true)]
    [DataRow("Select", 1, false)]
    [DataRow("Select", 1, true)]
    [DataRow("Select", 2, false)]
    [DataRow("Select", 2, true)]
    [DataRow("Where", 1, false)]
    [DataRow("Where", 1, true)]
    [DataRow("Where", 2, false)]
    [DataRow("Where", 2, true)]
    public void TheElementAtTheIndexIsShownAndAnnouncedOnce(string kind, int count, bool useDirectSubscription)
    {
        var wrong = new List<string>();
        foreach (var (from, to, index) in Moves(count))
        {
            var collection = count == 1 ? new ObservableCollection<string>(Names) : new ObservableRangeCollection<string>(Names);
            var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
            using var root = new CollectionObserver(observer).ObserveReadOnlyList<string>(collection);
            using var query = kind switch
            {
                "Select" => root.ObserveSelect(name => name.Trim()),
                "Where" => root.ObserveWhere(name => name.Length > 0),
                _ => null
            };
            var screen = new Screen(kind is "collection" ? collection : query ?? root);
            using var observation = observer.Observe(() => screen.Rows[index]);
            var announced = 0;
            observation.PropertyChanged += (_, e) => announced += e.PropertyName is nameof(observation.Evaluation) ? 1 : 0;
            if (collection is ObservableRangeCollection<string> range)
                range.MoveRange(from, to, count);
            else
                collection.Move(from, to);
            var expected = (Moved(from, to, count)[index], Crosses(from, to, count, index) ? 1 : 0);
            var actual = (observation.Evaluation.Result, announced);
            if (observation.Evaluation.Fault is not null || actual != expected)
                wrong.Add($"[{index}] as {count} moved from {from} to {to}: {actual} for {expected}");
        }
        Assert.AreEqual("", string.Join("; ", wrong));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void OnlyAMoveWhichCrossesTheIndexReadsTheListAgain(int count)
    {
        var wrong = new List<string>();
        foreach (var (from, to, index) in Moves(count))
        {
            var list = new QuietList(Names);
            var screen = new Screen(list);
            using var observation = ExpressionObserverHelpers.Create().Observe(() => screen.Rows[index]);
            var announced = 0;
            observation.PropertyChanged += (_, e) => announced += e.PropertyName is nameof(observation.Evaluation) ? 1 : 0;
            var readsBefore = list.Reads;
            list.MoveRange(from, to, count);
            var expected = Crosses(from, to, count, index) ? (1, 1) : (0, 0);
            var actual = (list.Reads - readsBefore, announced);
            if (actual != expected)
                wrong.Add($"[{index}] as {count} moved from {from} to {to}: {actual} reads and announcements for {expected}");
        }
        Assert.AreEqual("", string.Join("; ", wrong));
    }
}
