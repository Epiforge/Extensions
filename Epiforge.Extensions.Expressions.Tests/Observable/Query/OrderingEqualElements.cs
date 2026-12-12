namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An ordering of elements which are equal but not the same object, compared with LINQ and with a mirror of what the ordering announces
/// </summary>
[TestClass]
public class OrderingEqualElements
{
    /// <summary>
    /// An element with a rank, labeled, equal to another by its identifier alone by overriding <see cref="object.Equals(object?)"/>
    /// </summary>
    public sealed class ByOverride(string label, int id, int rank) :
        INotifyPropertyChanged,
        ILabeledRank
    {
        int rank = rank;

        public int Id { get; } = id;

        public string Label { get; } = label;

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

        public override bool Equals(object? obj) =>
            obj is ByOverride other && other.Id == Id;

        public override int GetHashCode() =>
            Id;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// An element with a rank, labeled, equal to another by its identifier alone by implementing <see cref="IEquatable{T}"/>
    /// </summary>
    public sealed class ByEquatable(string label, int id, int rank) :
        INotifyPropertyChanged,
        IEquatable<ByEquatable>,
        ILabeledRank
    {
        int rank = rank;

        public int Id { get; } = id;

        public string Label { get; } = label;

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

        public bool Equals(ByEquatable? other) =>
            other is not null && other.Id == Id;

        public override int GetHashCode() =>
            Id;

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// What a row reads of an element
    /// </summary>
    public interface ILabeledRank
    {
        string Label { get; }

        int Rank { get; set; }
    }

    static void AssertMatches<T>(IObservableCollectionQuery<T> query, ObservableRangeCollection<T> source, AnnouncementMirror<T> mirror, string when)
        where T : ILabeledRank
    {
        var expected = string.Join(",", source.OrderBy(element => element.Rank).Select(element => element.Label));
        var held = string.Join(",", query.Select(element => element.Label));
        Console.WriteLine($"{when}: expected {expected}, held {held}, mirror {mirror.Held}{(mirror.Divergence is { } divergence ? $", diverged: {divergence}" : string.Empty)}");
        Assert.AreEqual(expected, held, $"{when}, the ordering does not hold what LINQ orders the source to");
        Assert.IsNull(mirror.Divergence, $"{when}, the announcements disagreed with what a mirror of them held: {mirror.Divergence}");
        Assert.AreEqual(held, mirror.Held, $"{when}, a mirror of the announcements does not hold what the ordering does");
    }

    static void AssertFollowsEqualElements<T>(bool observesElementsDirectly, Func<string, int, int, T> make, string scenario)
        where T : ILabeledRank
    {
        var x1 = make("x1", 1, 10);
        var x2 = make("x2", 1, 20);
        var others = new[] { make("a", 2, 15), make("b", 3, 25), make("c", 4, 5) };
        var source = new ObservableRangeCollection<T>(scenario == "several" ? [x1, others[0], x2, others[1], x1, others[2], x2] : [x1, others[0], x2, others[1], others[2]]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(element => element.Rank);
        var mirror = new AnnouncementMirror<T>(query, element => element.Label);
        query.CollectionChanged += (_, e) => mirror.Apply(e, query);
        var path = observesElementsDirectly ? "observing elements directly" : "by an observation of each key";
        AssertMatches(query, source, mirror, $"{path}, {scenario}, as built");
        if (scenario == "removal")
        {
            source.Remove(x1);
            AssertMatches(query, source, mirror, $"{path}, {scenario}, once x1 left");
        }
        x2.Rank = 30;
        AssertMatches(query, source, mirror, $"{path}, {scenario}, once x2's rank rose past the rest");
        x2.Rank = 1;
        AssertMatches(query, source, mirror, $"{path}, {scenario}, once x2's rank fell below the rest");
        if (scenario != "removal")
        {
            x1.Rank = 40;
            AssertMatches(query, source, mirror, $"{path}, {scenario}, once x1's rank rose past the rest");
        }
    }

    [TestMethod]
    [DataRow(false, "pair")]
    [DataRow(true, "pair")]
    [DataRow(false, "removal")]
    [DataRow(true, "removal")]
    [DataRow(false, "several")]
    [DataRow(true, "several")]
    public void AnOrderingFollowsEachOfTwoElementsEqualByOverride(bool observesElementsDirectly, string scenario) =>
        AssertFollowsEqualElements(observesElementsDirectly, (label, id, rank) => new ByOverride(label, id, rank), scenario);

    [TestMethod]
    [DataRow(false, "pair")]
    [DataRow(true, "pair")]
    [DataRow(false, "removal")]
    [DataRow(true, "removal")]
    [DataRow(false, "several")]
    [DataRow(true, "several")]
    public void AnOrderingFollowsEachOfTwoElementsEqualByEquatable(bool observesElementsDirectly, string scenario) =>
        AssertFollowsEqualElements(observesElementsDirectly, (label, id, rank) => new ByEquatable(label, id, rank), scenario);

    /// <summary>
    /// Builds a filter, a projection or a grouping of two elements equal by override, the second of which occurs twice where the row asks, changes the second's rank across what the query reads and asserts after each step that the query holds what LINQ makes of the source
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("group by", false)]
    [DataRow("group by", true)]
    public void OtherQueriesFollowEachOfTwoElementsEqualByOverride(string kind, bool observesElementsDirectly)
    {
        var x1 = new ByOverride("x1", 1, 10);
        var x2 = new ByOverride("x2", 1, 20);
        var source = new ObservableRangeCollection<ByOverride>([x1, new("a", 2, 15), x2, new("b", 3, 25), x2]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        Func<string> held;
        Func<string> expected;
        IDisposable query;
        switch (kind)
        {
            case "where":
                var filtered = sourceQuery.ObserveWhere(element => element.Rank > 12);
                query = filtered;
                held = () => string.Join(",", filtered.Select(element => element.Label));
                expected = () => string.Join(",", source.Where(element => element.Rank > 12).Select(element => element.Label));
                break;
            case "select":
                var projected = sourceQuery.ObserveSelect(element => $"{element.Label}:{element.Rank}");
                query = projected;
                held = () => string.Join(",", projected);
                expected = () => string.Join(",", source.Select(element => $"{element.Label}:{element.Rank}"));
                break;
            default:
                var grouped = sourceQuery.ObserveGroupBy(element => element.Rank > 12);
                query = grouped;
                held = () => string.Join(" ", grouped.OrderBy(grouping => grouping.Key).Where(grouping => grouping.Any()).Select(grouping => $"{grouping.Key}:{string.Join(",", grouping.Select(element => element.Label).OrderBy(label => label, StringComparer.Ordinal))}"));
                expected = () => string.Join(" ", source.GroupBy(element => element.Rank > 12).OrderBy(grouping => grouping.Key).Select(grouping => $"{grouping.Key}:{string.Join(",", grouping.Select(element => element.Label).OrderBy(label => label, StringComparer.Ordinal))}"));
                break;
        }
        using (query)
        {
            var path = observesElementsDirectly ? "observing elements directly" : "by an observation of each";
            Assert.AreEqual(expected(), held(), $"{kind}, {path}, as built, the query does not hold what LINQ makes of the source");
            x2.Rank = 5;
            Assert.AreEqual(expected(), held(), $"{kind}, {path}, once x2's rank fell, the query does not hold what LINQ makes of the source");
            x1.Rank = 30;
            Assert.AreEqual(expected(), held(), $"{kind}, {path}, once x1's rank rose, the query does not hold what LINQ makes of the source");
            source.Remove(x2);
            Assert.AreEqual(expected(), held(), $"{kind}, {path}, once one occurrence of x2 left, the query does not hold what LINQ makes of the source");
            x2.Rank = 40;
            Assert.AreEqual(expected(), held(), $"{kind}, {path}, once x2's rank rose, the query does not hold what LINQ makes of the source");
        }
    }
}
