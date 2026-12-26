namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A concatenation, which keeps no elements of its own, shows what its operands hold, and whatever is built over it or follows what it announces comes to hold the same, whatever becomes of a change of one of them
/// </summary>
[TestClass]
public partial class ConcatenationContents
{
    static CollectionObserver Observer(bool direct)
    {
        var observer = ElementObservation.Observer(direct);
        observer.UnhandledException += (_, e) => e.Handled = true;
        return observer;
    }

    static string Show(IEnumerable items) =>
        string.Join(",", items.Cast<object>());

    /// <summary>
    /// An enumeration under way as either operand changes goes on with what the concatenation held as it began, and one begun afterward reads the change
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnEnumerationUnderWayReadsWhatWasHeldAsItBegan(bool changesFirst)
    {
        var observer = Observer(true);
        var contents = new ObservableRangeCollection<int>([1, 2, 3]);
        var others = new ObservableRangeCollection<int>([7, 8]);
        using var first = observer.ObserveReadOnlyList(contents);
        using var second = observer.ObserveReadOnlyList(others);
        using var concatenated = first.ObserveConcat(second);
        var read = new List<int>();
        foreach (var item in concatenated)
        {
            read.Add(item);
            (changesFirst ? contents : others).Insert(0, item * 10);
        }
        Assert.AreEqual("1,2,3,7,8", Show(read));
        Assert.AreEqual(Show(contents.Concat(others)), Show(concatenated));
        Assert.AreEqual(10, concatenated.Count);
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<IObservableGrouping<int, int>>, IObservableCollectionQuery<IObservableGrouping<int, int>>>> views = new()
    {
        ["append"] = source => source.ObserveAppend(null!),
        ["append of skip"] = source => source.ObserveSkip(1).ObserveAppend(null!),
        ["prepend"] = source => source.ObservePrepend(null!),
        ["prepend of append"] = source => source.ObserveAppend(null!).ObservePrepend(null!),
        ["skip"] = source => source.ObserveSkip(1),
        ["skip of append"] = source => source.ObserveAppend(null!).ObserveSkip(1),
        ["skip of skip"] = source => source.ObserveSkip(1).ObserveSkip(1),
        ["slice from end"] = source => source.ObserveSlice(^3..),
        ["take"] = source => source.ObserveTake(3)
    };

    static readonly Dictionary<string, Func<IObservableCollectionQuery<IObservableGrouping<int, int>>, IObservableCollectionQuery<IObservableGrouping<int, int>>, IObservableCollectionQuery<string>>> builds = new()
    {
        ["concatenation"] = (view, _) => view.ObserveConcat(view).ObserveSelect(group => Key(group)),
        ["concatenation, first"] = (view, groups) => view.ObserveConcat(groups).ObserveSelect(group => Key(group)),
        ["concatenation, second"] = (view, groups) => groups.ObserveConcat(view).ObserveSelect(group => Key(group)),
        ["select"] = (view, _) => view.ObserveSelect(group => Key(group)),
        ["where"] = (view, _) => view.ObserveWhere(group => Key(group) != "-").ObserveSelect(group => Key(group))
    };

    static string Key(IObservableGrouping<int, int>? group) =>
        group is null ? "+" : $"{group.Key}";

    public static IEnumerable<object[]> StepRows =>
        from view in views.Keys from build in builds.Keys from isBuiltBefore in new[] { true, false } from direct in new[] { true, false } select new object[] { view, build, isBuiltBefore, direct };

    /// <summary>
    /// A grouping makes a step for each new group before it announces any; a query built over a view of it as the first is announced, when the view has heard of none, takes each once, as does one built before
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(StepRows))]
    public void AViewOfWhatMadeSeveralStepsBeforeAnnouncingAnyIsReadWithEachOnce(string view, string build, bool isBuiltBefore, bool direct)
    {
        var contents = new ObservableRangeCollection<int>([1, 2]);
        var root = Observer(direct).ObserveReadOnlyList(contents);
        using var groups = root.ObserveGroupBy(item => item);
        using var earlier = groups.ObserveSelect(group => group.Key);
        using var over = views[view](groups);
        var built = isBuiltBefore ? builds[build](over, groups) : null;
        earlier.CollectionChanged += (_, _) => built ??= builds[build](over, groups);
        contents.AddRange([3, 4, 5]);
        Assert.IsNotNull(built);
        var contentsAfresh = new ObservableRangeCollection<int>([1, 2, 3, 4, 5]);
        using var afresh = Observer(direct).ObserveReadOnlyList(contentsAfresh).ObserveGroupBy(item => item);
        using var expected = builds[build](views[view](afresh), afresh);
        Assert.AreEqual(Show(expected), Show(built));
        contents.RemoveAt(1);
        contentsAfresh.RemoveAt(1);
        Assert.AreEqual(Show(expected), Show(built));
        built.Dispose();
    }

    /// <summary>
    /// Makes a tree of concatenations over two sources, which it gives to none, one or several of its operands, with what it holds worked out from what the sources do
    /// </summary>
    static (IObservableCollectionQuery<int> Query, Func<IEnumerable<int>> Expected) Tree(Random random, int depth, (IObservableCollectionQuery<int> Query, Func<IEnumerable<int>> Expected)[] leaves)
    {
        var (first, firstExpected) = depth == 0 ? leaves[random.Next(leaves.Length)] : Tree(random, depth - 1, leaves);
        var (second, secondExpected) = random.Next(4) == 0 ? (first, firstExpected) : depth > 1 && random.Next(2) == 0 ? Tree(random, depth - 1, leaves) : leaves[random.Next(leaves.Length)];
        var concatenated = first.ObserveConcat(second);
        IEnumerable<int> expected() =>
            firstExpected().Concat(secondExpected());
        return random.Next(5) switch
        {
            0 => (concatenated.ObserveSkip(1), () => expected().Skip(1)),
            1 => (concatenated.ObserveAppend(-1), () => expected().Append(-1)),
            2 => (concatenated.ObserveWhere(item => item % 5 != 0), () => expected().Where(item => item % 5 != 0)),
            _ => (concatenated, expected)
        };
    }
}
