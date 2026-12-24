namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler of a grouping or of a lookup itself changes the source or a key as it is told of one change: the whole of that change is told before the one the handler made is taken, so that a copy kept by applying each announcement as it comes, as a bound control keeps one, holds what the grouping does
/// </summary>
[TestClass]
public class GroupingsTellAChangeBeforeTheNext
{
    const string added = "an element added";
    const string changed = nameof(INotifyCollectionChanged.CollectionChanged);
    const string grouping = "grouping";
    const string key = "a key changed";
    const string lookup = "lookup";
    const string property = nameof(INotifyPropertyChanged.PropertyChanged);
    const string reset = "a reset";

    [TestMethod]
    [DataRow(grouping, false, changed, added, added)]
    [DataRow(grouping, false, changed, added, reset)]
    [DataRow(grouping, false, changed, added, key)]
    [DataRow(grouping, false, changed, reset, added)]
    [DataRow(grouping, false, property, added, added)]
    [DataRow(grouping, false, property, reset, reset)]
    [DataRow(grouping, false, property, key, key)]
    [DataRow(grouping, true, changed, added, added)]
    [DataRow(grouping, true, changed, added, reset)]
    [DataRow(grouping, true, changed, added, key)]
    [DataRow(grouping, true, changed, reset, added)]
    [DataRow(grouping, true, property, added, added)]
    [DataRow(grouping, true, property, reset, reset)]
    [DataRow(grouping, true, property, key, key)]
    [DataRow(lookup, false, changed, added, added)]
    [DataRow(lookup, false, changed, added, reset)]
    [DataRow(lookup, false, changed, added, key)]
    [DataRow(lookup, false, changed, reset, added)]
    [DataRow(lookup, false, property, added, added)]
    [DataRow(lookup, false, property, reset, reset)]
    [DataRow(lookup, false, property, key, key)]
    [DataRow(lookup, true, changed, added, added)]
    [DataRow(lookup, true, changed, added, reset)]
    [DataRow(lookup, true, changed, added, key)]
    [DataRow(lookup, true, changed, reset, added)]
    [DataRow(lookup, true, property, added, added)]
    [DataRow(lookup, true, property, reset, reset)]
    [DataRow(lookup, true, property, key, key)]
    public void ACopyKeptFromWhatIsAnnounced(string kind, bool direct, string raised, string first, string second)
    {
        using var scene = new GroupingScene(kind, direct);
        var groups = scene.Groups;
        List<IObservableGrouping<int, GroupingScene.Element>> copy = [.. (IEnumerable<IObservableGrouping<int, GroupingScene.Element>>)groups];
        Dictionary<int, IObservableGrouping<int, GroupingScene.Element>> copyByKey = copy.ToDictionary(group => group.Key);
        List<string> outOfPlace = [];
        groups.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is { } oldItems)
            {
                if (e.OldStartingIndex + oldItems.Count > copy.Count || !copy.GetRange(e.OldStartingIndex, oldItems.Count).SequenceEqual(oldItems.Cast<IObservableGrouping<int, GroupingScene.Element>>()))
                    outOfPlace.Add($"{oldItems.Count} left from {e.OldStartingIndex} of {copy.Count}");
                else
                    copy.RemoveRange(e.OldStartingIndex, oldItems.Count);
            }
            if (e.NewItems is { } newItems)
            {
                if (e.NewStartingIndex > copy.Count)
                    outOfPlace.Add($"{newItems.Count} came at {e.NewStartingIndex} of {copy.Count}");
                else
                    copy.InsertRange(e.NewStartingIndex, newItems.Cast<IObservableGrouping<int, GroupingScene.Element>>());
            }
        };
        if (groups is INotifyDictionaryChanged<int, IObservableGrouping<int, GroupingScene.Element>> dictionary)
            dictionary.DictionaryChanged += (_, e) =>
            {
                foreach (var (leaving, _) in e.OldItems)
                    if (!copyByKey.Remove(leaving))
                        outOfPlace.Add($"{leaving} left, which was not there");
                foreach (var (coming, group) in e.NewItems)
                    if (!copyByKey.TryAdd(coming, group))
                        outOfPlace.Add($"{coming} came, which was there");
            };
        var done = false;
        void tell()
        {
            if (done)
                return;
            done = true;
            change(second, 7, 6);
        }
        if (raised == changed)
            groups.CollectionChanged += (_, _) => tell();
        else
            groups.PropertyChanged += (_, _) => tell();
        change(first, 8, 9);
        Assert.IsTrue(done);
        Assert.AreEqual(0, outOfPlace.Count, string.Join("; ", outOfPlace));
        Assert.IsTrue(copy.SequenceEqual(groups), $"the copy holds the groups {string.Join(" ", copy.Select(group => group.Key))}, and the {kind} {string.Join(" ", groups.Select(group => group.Key))}");
        if (kind == lookup)
            Assert.IsTrue(copyByKey.Values.ToHashSet().SetEquals(groups), "the copy by key does not hold what the lookup does");
        scene.AssertAsAfresh("once the handler's change was taken");
        scene.AssertNothingIsLeft();

        void change(string what, int one, int another)
        {
            switch (what)
            {
                case added:
                    scene.Source.AddRange([new("x", one), new("y", another)]);
                    break;
                case reset:
                    scene.Source.Reset([scene.B, new("x", one), new("y", another)]);
                    break;
                default:
                    scene.C.Rank = one;
                    break;
            }
        }
    }
}
