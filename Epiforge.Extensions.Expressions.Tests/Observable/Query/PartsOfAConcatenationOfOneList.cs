namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A list kept by replaying what is announced of a part of a concatenation holds what that part does, where both sides of the concatenation are made from one list, so that one change of the list reaches the concatenation as two
/// </summary>
[TestClass]
public class PartsOfAConcatenationOfOneList
{
    static readonly Dictionary<string, Action<ObservableRangeCollection<int>>> changes = new()
    {
        ["add"] = source => source.Add(9),
        ["clear"] = source => source.Clear(),
        ["insert"] = source => source.Insert(0, 9),
        ["move"] = source => source.Move(0, source.Count - 1),
        ["remove all as a range"] = source => source.RemoveRange(0, source.Count),
        ["remove the first"] = source => source.RemoveAt(0),
        ["remove the last"] = source => source.RemoveAt(source.Count - 1),
        ["replace"] = source => source[0] = 9,
        ["reset"] = source => source.Reset([9, 8])
    };

    static readonly Dictionary<string, (Func<IObservableCollectionQuery<int>, IObservableCollectionQuery<int>, IObservableCollectionQuery<int>> Observe, Func<IEnumerable<int>, IEnumerable<int>, IEnumerable<int>> Expect)> parts = new()
    {
        ["halves by position"] = ((source, all) => all.ObserveTake(1).ObserveConcat(all.ObserveSkip(1)), (source, all) => all),
        ["halves by position, take 3"] = ((source, all) => all.ObserveTake(1).ObserveConcat(all.ObserveSkip(1)).ObserveTake(3), (source, all) => all.Take(3)),
        ["overlapping by position, take 3"] = ((source, all) => all.ObserveTake(2).ObserveConcat(all.ObserveSkip(1)).ObserveTake(3), (source, all) => all.Take(2).Concat(all.Skip(1)).Take(3)),
        ["skip 1"] = ((source, all) => source.ObserveSkip(1), (source, all) => source.Skip(1)),
        ["slice ..^1"] = ((source, all) => source.ObserveSlice(..^1), (source, all) => source.Take(..^1)),
        ["slice 1..3"] = ((source, all) => source.ObserveSlice(1..3), (source, all) => source.Take(1..3)),
        ["take 3"] = ((source, all) => source.ObserveTake(3), (source, all) => source.Take(3)),
        ["take 3, appended to"] = ((source, all) => source.ObserveTake(3).ObserveAppend(7), (source, all) => source.Take(3).Append(7)),
        ["take 3, concatenated"] = ((source, all) => source.ObserveTake(3).ObserveConcat(source.ObserveSkip(3)), (source, all) => source),
        ["take 3, concatenated with the list"] = ((source, all) => source.ObserveTake(3).ObserveConcat(all), (source, all) => source.Take(3).Concat(all)),
        ["take 3, skip 1"] = ((source, all) => source.ObserveTake(3).ObserveSkip(1), (source, all) => source.Take(3).Skip(1))
    };

    public static IEnumerable<object[]> Rows =>
        from part in parts.Keys from change in changes.Keys from count in new[] { 1, 2, 3 } from isFilteredFirst in new[] { false, true } select new object[] { part, change, count, isFilteredFirst };

    /// <summary>
    /// The list holds what the part does after a change, and after the source has been filled again
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AListKeptFromWhatIsAnnouncedHoldsWhatThePartDoes(string part, string change, int count, bool isFilteredFirst)
    {
        var source = new ObservableRangeCollection<int>(Enumerable.Range(1, count));
        using var all = CollectionObserverHelpers.Create().ObserveReadOnlyList(source);
        using var filtered = all.ObserveWhere(element => element > 0);
        using var concatenated = isFilteredFirst ? filtered.ObserveConcat(all) : all.ObserveConcat(filtered);
        var (observe, expect) = parts[part];
        using var observed = observe(concatenated, all);
        var mirror = new AnnouncementMirror<int>(observed, element => $"{element}");
        observed.CollectionChanged += (sender, e) => mirror.Apply(e, observed);
        var tally = observed.Count;
        observed.CollectionChanged += (sender, e) => tally = e.Action is NotifyCollectionChangedAction.Reset ? observed.Count : tally + (e.NewItems?.Count ?? 0) - (e.OldItems?.Count ?? 0);
        changes[change](source);
        Agree(change);
        source.Reset([4, 5, 6, 7]);
        Agree("reset");

        void Agree(string after)
        {
            var expected = expect(source.Concat(source), source).ToList();
            CollectionAssert.AreEqual(expected, observed.ToList(), $"after {after}, the part holds {string.Join(",", observed)}");
            Assert.IsNull(mirror.Divergence, $"after {after}, {mirror.Divergence}");
            CollectionAssert.AreEqual(expected, mirror.Items, $"after {after}, the list holds {mirror.Held}, and the part {string.Join(",", observed)}");
            Assert.AreEqual(expected.Count, tally, $"after {after}, a tally kept from what was announced differs from the count");
        }
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// A list kept from what is announced holds what the concatenation of two lists does, where another thread changes one of them as the reset the other brought is heard
    /// </summary>
    [TestMethod]
    [DataRow("concatenation")]
    [DataRow("take 3")]
    [DataRow("take 3, concatenated with an empty list")]
    public void AListKeptHoldsWhatIsHeldWhereAnotherThreadChangesTheOtherSideAsAResetIsHeard(string kind)
    {
        var contents = new ObservableRangeCollection<int>([1]);
        var others = new ObservableRangeCollection<int>([2]);
        var observer = CollectionObserverHelpers.Create();
        using var first = observer.ObserveReadOnlyList(contents);
        using var second = observer.ObserveReadOnlyList(others);
        using var none = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>());
        using var concatenated = first.ObserveConcat(second);
        using var taken = concatenated.ObserveTake(3);
        using var observed = kind switch
        {
            "concatenation" => first.ObserveConcat(second),
            "take 3" => concatenated.ObserveTake(3),
            _ => taken.ObserveConcat(none)
        };
        var mirror = new AnnouncementMirror<int>(observed, element => $"{element}");
        using var isHeard = new ManualResetEventSlim();
        var hasRemoved = false;
        observed.CollectionChanged += (sender, e) =>
        {
            if (!isHeard.IsSet)
            {
                isHeard.Set();
                hasRemoved = SpinWait.SpinUntil(() => second.Count == 0, patience);
            }
            mirror.Apply(e, observed);
        };
        var removing = new Thread(() =>
        {
            isHeard.Wait(patience);
            others.RemoveAt(0);
        }) { IsBackground = true };
        removing.Start();
        contents.Reset([]);
        Assert.IsTrue(removing.Join(patience), "the removal never finished");
        Assert.IsTrue(hasRemoved, "the removal was not seen as the reset was heard");
        Assert.IsNull(mirror.Divergence, mirror.Divergence);
        CollectionAssert.AreEqual(observed.ToList(), mirror.Items);
        others.Add(3);
        CollectionAssert.AreEqual(new[] { 3 }, mirror.Items, $"{mirror.Divergence ?? mirror.Held}");
    }

    /// <summary>
    /// A list kept from what is announced holds what a part does, where its own handler changes a list the part is made from, or throws, as it hears the first reset, before the list is copied or after, the lists starting with one element at most so that what the handler adds has a place in the list kept
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(HandlerRows))]
    public void AListKeptHoldsWhatThePartDoesWhereItsHandlerActsAsAResetIsHeard(string part, string act, bool isBeforeTheCopy, bool isRemoval)
    {
        var contents = new ObservableRangeCollection<int>([1]);
        var others = new ObservableRangeCollection<int>(part.EndsWith("filled") ? [5] : []);
        var observer = CollectionObserverHelpers.Create();
        observer.UnhandledException += (sender, e) => e.Handled = true;
        using var all = observer.ObserveReadOnlyList(contents);
        using var filtered = all.ObserveWhere(element => element > 0);
        using var other = observer.ObserveReadOnlyList(others);
        using var concatenated = all.ObserveConcat(filtered);
        using var taken = concatenated.ObserveTake(3);
        using var joined = taken.ObserveConcat(all);
        using var observed = part switch
        {
            "take 3" => concatenated.ObserveTake(3),
            "two lists" or "two lists, filled" => all.ObserveConcat(other),
            "two lists, take 3" or "two lists, take 3, filled" => all.ObserveConcat(other).ObserveTake(3),
            _ => joined.ObserveConcat(other)
        };
        var mirror = new AnnouncementMirror<int>(observed, element => $"{element}");
        var hasActed = false;
        observed.CollectionChanged += (sender, e) =>
        {
            var isToAct = !hasActed && e.Action is NotifyCollectionChangedAction.Reset;
            hasActed |= isToAct;
            if (isToAct && isBeforeTheCopy && act != "throw")
                Act();
            mirror.Apply(e, observed);
            if (isToAct && (!isBeforeTheCopy || act == "throw"))
                Act();
        };
        if (isRemoval)
            contents.RemoveAt(0);
        else
            contents.Reset([]);
        Agree();
        contents.Add(7);
        others.Add(8);
        Agree();

        void Act()
        {
            switch (act)
            {
                case "add to the other list":
                    others.Add(9);
                    break;
                case "clear the other list":
                    others.Clear();
                    break;
                default:
                    throw new InvalidOperationException("the handler's own");
            }
        }

        void Agree()
        {
            Assert.IsNull(mirror.Divergence, mirror.Divergence);
            CollectionAssert.AreEqual(observed.ToList(), mirror.Items, $"the list holds {mirror.Held}, and the part {string.Join(",", observed)}");
        }
    }

    /// <summary>
    /// A list kept from what is announced holds what the concatenation of a list with a query of it does, where a handler hearing that the query's count has changed resets the list
    /// </summary>
    [TestMethod]
    [DataRow("individual changes, then the list")]
    [DataRow("the list, then individual changes")]
    [DataRow("an ordering, then the list")]
    public void AListKeptHoldsWhatIsHeldWhereAHandlerOfASideResetsTheListAsTheCountChanges(string sides)
    {
        var contents = new ObservableRangeCollection<int>([2]);
        var observer = CollectionObserverHelpers.Create();
        using var all = observer.ObserveReadOnlyList(contents);
        using var side = sides.StartsWith("an ordering") ? all.ObserveOrderBy(element => element) : all.ObserveIndividualChanges();
        using var observed = sides.StartsWith("the list") ? all.ObserveConcat(side) : side.ObserveConcat(all);
        var mirror = new AnnouncementMirror<int>(observed, element => $"{element}");
        observed.CollectionChanged += (sender, e) => mirror.Apply(e, observed);
        var hasReset = false;
        side.PropertyChanged += (sender, e) =>
        {
            if (hasReset || e.PropertyName != nameof(side.Count))
                return;
            hasReset = true;
            contents.Reset([]);
        };
        contents.RemoveAt(0);
        Assert.IsTrue(hasReset, "the handler never heard the count change");
        Assert.IsNull(mirror.Divergence, mirror.Divergence);
        CollectionAssert.AreEqual(observed.ToList(), mirror.Items);
        contents.Add(3);
        CollectionAssert.AreEqual(new[] { 3, 3 }, mirror.Items, $"{mirror.Divergence ?? mirror.Held}");
    }

    public static IEnumerable<object[]> HandlerRows =>
        from part in new[] { "take 3", "two lists", "two lists, filled", "two lists, take 3", "two lists, take 3, filled", "joined with an empty list" } from act in new[] { "add to the other list", "clear the other list", "throw" } from isBeforeTheCopy in new[] { false, true } from isRemoval in new[] { false, true } select new object[] { part, act, isBeforeTheCopy, isRemoval };
}
