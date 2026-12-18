namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query whose source is reset while an element read in building what it holds anew changes, another element or the one being read, announces only what a subscriber following its announcements can take: every announcement applies to what the subscriber holds, the Reset holds what the source gives at the start of the step or at its end, and the subscriber ends holding what the query holds, which is what the source gives at the end
/// </summary>
[TestClass]
public class ChangesWhileAResetIsBuilt
{
    /// <summary>
    /// Follows a query's announcements as a subscriber does, recording each one which does not apply to what the subscriber holds, and what the subscriber holds right after each Reset
    /// </summary>
    sealed class Follower<T>
    {
        public Follower(IObservableCollectionQuery<T> query)
        {
            this.query = query;
            Held.AddRange(query);
            query.CollectionChanged += Changed;
        }

        readonly IObservableCollectionQuery<T> query;
        public readonly List<T> Held = [];
        public readonly List<string> AfterResets = [];
        public readonly List<string> Wrong = [];

        public void Detach() =>
            query.CollectionChanged -= Changed;

        bool Holds(int index, List<T> items) =>
            index >= 0 && index + items.Count <= Held.Count && Held.Skip(index).Take(items.Count).SequenceEqual(items);

        void Changed(object? sender, NotifyCollectionChangedEventArgs e)
        {
            var oldItems = e.OldItems?.Cast<T>().ToList() ?? [];
            var newItems = e.NewItems?.Cast<T>().ToList() ?? [];
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Reset:
                    Held.Clear();
                    Held.AddRange(query);
                    AfterResets.Add(string.Join(",", Held));
                    return;
                case NotifyCollectionChangedAction.Add when e.NewStartingIndex >= 0 && e.NewStartingIndex <= Held.Count:
                    Held.InsertRange(e.NewStartingIndex, newItems);
                    return;
                case NotifyCollectionChangedAction.Remove when Holds(e.OldStartingIndex, oldItems):
                    Held.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    return;
                case NotifyCollectionChangedAction.Replace when Holds(e.OldStartingIndex, oldItems):
                    Held.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    Held.InsertRange(e.OldStartingIndex, newItems);
                    return;
                case NotifyCollectionChangedAction.Move when Holds(e.OldStartingIndex, oldItems):
                    Held.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    Held.InsertRange(e.NewStartingIndex, newItems);
                    return;
            }
            Wrong.Add($"a {e.Action} of [{string.Join(",", oldItems)}] at {e.OldStartingIndex} to [{string.Join(",", newItems)}] at {e.NewStartingIndex} where the subscriber holds [{string.Join(",", Held)}]");
        }
    }

    static string Follow<T>(IObservableCollectionQuery<T> query, ObservableRangeCollection<OracleItem> items, string atStart, string atEnd)
    {
        var follower = new Follower<T>(query);
        items.Reset([.. items]);
        follower.Detach();
        var report = new List<string>(follower.Wrong);
        foreach (var afterReset in follower.AfterResets)
            if (afterReset != atStart && afterReset != atEnd)
                report.Add($"after the Reset the subscriber holds [{afterReset}], which the source gives at no point of the step");
        if (!follower.Held.SequenceEqual(query))
            report.Add($"the subscriber ends holding [{string.Join(",", follower.Held)}], the query [{string.Join(",", query)}]");
        if (string.Join(",", query) != atEnd)
            report.Add($"the query ends holding [{string.Join(",", query)}]");
        return string.Join("; ", report);
    }

    /// <summary>
    /// Builds the query over a source of an element whose rank changes from 3 to 7 while the Reset is built, with others of ranks 4, or 1 and 5; where the element is the one read, each predicate, projection and key reads the rank twice, so that a value read across the change is not one the element gives at either rank
    /// </summary>
    [TestMethod]
    [DataRow("Select", true, false, "30,40", "70,40")]
    [DataRow("Select", false, false, "30,40", "70,40")]
    [DataRow("Where", true, false, "", "changed")]
    [DataRow("Where", false, false, "", "changed")]
    [DataRow("OrderBy", true, false, "changed,reader", "reader,changed")]
    [DataRow("OrderBy", false, false, "changed,reader", "reader,changed")]
    [DataRow("Select", true, true, "33,11,55", "77,11,55")]
    [DataRow("Select", false, true, "33,11,55", "77,11,55")]
    [DataRow("Where", true, true, "changed,first,last", "changed,first,last")]
    [DataRow("Where", false, true, "changed,first,last", "changed,first,last")]
    [DataRow("OrderBy", true, true, "first,changed,last", "first,last,changed")]
    [DataRow("OrderBy", false, true, "first,changed,last", "first,last,changed")]
    public void AChangeWhileAResetIsBuiltIsAnnouncedAgainstWhatTheResetHeld(string @operator, bool observesElementsDirectly, bool readsTheChangedElement, string atStart, string atEnd)
    {
        var changed = new OracleItem("changed") { Rank = 3 };
        var reader = new OracleItem("reader") { Rank = 4 };
        var first = new OracleItem("first") { Rank = 1 };
        var last = new OracleItem("last") { Rank = 5 };
        var items = new ObservableRangeCollection<OracleItem>(readsTheChangedElement ? [changed, first, last] : [changed, reader]);
        var observer = ElementObservation.Observer(observesElementsDirectly);
        using var source = observer.ObserveReadOnlyList(items);
        string report;
        if (@operator == "Select")
        {
            using var query = readsTheChangedElement ? source.ObserveSelect(x => x.Rank * 10 + x.Rank) : source.ObserveSelect(x => x.Rank * 10);
            (readsTheChangedElement ? changed : reader).OnNextRankRead(() => changed.Rank = 7);
            report = Follow(query, items, atStart, atEnd);
        }
        else
        {
            using var query = (@operator, readsTheChangedElement) switch
            {
                ("Where", false) => source.ObserveWhere(x => x.Rank > 5),
                ("Where", true) => source.ObserveWhere(x => (x.Rank * 10 + x.Rank) % 11 == 0),
                ("OrderBy", false) => source.ObserveOrderBy(x => x.Rank),
                _ => source.ObserveOrderBy(x => x.Rank * 10 - x.Rank * 9)
            };
            (readsTheChangedElement ? changed : reader).OnNextRankRead(() => changed.Rank = 7);
            report = Follow(query, items, atStart, atEnd);
        }
        Assert.AreEqual("", report);
    }
}
