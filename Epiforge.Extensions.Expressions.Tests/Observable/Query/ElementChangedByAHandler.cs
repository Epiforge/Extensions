namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler of a query changes one of the query's elements while the query announces, with a subscriber after the handler: every subscriber hears the announcement under way before the one the change makes, and what each heard replays to what the query holds
/// </summary>
/// <remarks>
/// The order holds because the announcement under way is finished, to every subscriber, before the change is taken
/// </remarks>
[TestClass]
public class ElementChangedByAHandler
{
    public sealed class Ranked(string label, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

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

        public override string ToString() =>
            Label;
    }

    static IDisposable Query(string kind, IObservableCollectionQuery<Ranked> sourceQuery) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(ranked => ranked.Rank > 0),
            "select" => (IDisposable)sourceQuery.ObserveSelect(ranked => ranked.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(ranked => (IComparable)ranked.Rank)
        };

    static List<object?> Contents(IDisposable query) =>
        [.. ((IEnumerable)query).Cast<object?>()];

    /// <summary>
    /// Applies an announcement to what a subscriber holds, yielding why it cannot be applied, or <c>null</c> where it was
    /// </summary>
    static string? Apply(List<object?> held, NotifyCollectionChangedEventArgs e, IDisposable query)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (e.NewStartingIndex < 0 || e.NewStartingIndex > held.Count)
                    return $"an addition at {e.NewStartingIndex} of {held.Count}";
                held.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<object?>());
                return null;
            case NotifyCollectionChangedAction.Remove:
                if (e.OldStartingIndex < 0 || e.OldStartingIndex + e.OldItems!.Count > held.Count || !held.GetRange(e.OldStartingIndex, e.OldItems.Count).SequenceEqual(e.OldItems.Cast<object?>()))
                    return $"a removal of [{string.Join(", ", e.OldItems!.Cast<object?>())}] at {e.OldStartingIndex} from [{string.Join(", ", held)}]";
                held.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                return null;
            case NotifyCollectionChangedAction.Replace:
                if (e.OldStartingIndex < 0 || e.OldStartingIndex + e.OldItems!.Count > held.Count || !held.GetRange(e.OldStartingIndex, e.OldItems.Count).SequenceEqual(e.OldItems.Cast<object?>()))
                    return $"a replacement of [{string.Join(", ", e.OldItems!.Cast<object?>())}] at {e.OldStartingIndex} in [{string.Join(", ", held)}]";
                held.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                held.InsertRange(e.OldStartingIndex, e.NewItems!.Cast<object?>());
                return null;
            case NotifyCollectionChangedAction.Move:
                if (e.OldStartingIndex < 0 || e.OldStartingIndex + e.OldItems!.Count > held.Count || !held.GetRange(e.OldStartingIndex, e.OldItems.Count).SequenceEqual(e.OldItems.Cast<object?>()))
                    return $"a move of [{string.Join(", ", e.OldItems!.Cast<object?>())}] from {e.OldStartingIndex} in [{string.Join(", ", held)}]";
                held.RemoveRange(e.OldStartingIndex, e.OldItems.Count);
                held.InsertRange(e.NewStartingIndex, e.OldItems.Cast<object?>());
                return null;
            default:
                held.Clear();
                held.AddRange(Contents(query));
                return null;
        }
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementAHandlerChangesWhileTheQueryAnnouncesIsHeardAfterTheAnnouncementByEverySubscriber(string kind)
    {
        var anchor = new Ranked("a", 5);
        var arriving = new Ranked("b", 7);
        var source = new ObservableRangeCollection<Ranked>([anchor]);
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        try
        {
            var changing = (INotifyCollectionChanged)query;
            var changed = false;
            var earlier = Contents(query);
            var later = Contents(query);
            var heardByEarlier = new List<NotifyCollectionChangedAction>();
            var heardByLater = new List<NotifyCollectionChangedAction>();
            var misapplied = new List<string>();
            changing.CollectionChanged += (_, e) =>
            {
                heardByEarlier.Add(e.Action);
                if (Apply(earlier, e, query) is { } why)
                    misapplied.Add($"the handler changing the element was told {why}");
                if (!changed && e.Action == NotifyCollectionChangedAction.Add)
                {
                    changed = true;
                    anchor.Rank = kind == "where" ? -1 : 9;
                }
            };
            changing.CollectionChanged += (_, e) =>
            {
                heardByLater.Add(e.Action);
                if (Apply(later, e, query) is { } why)
                    misapplied.Add($"the later subscriber was told {why}");
            };
            source.Add(arriving);
            Assert.IsTrue(changed, "no handler changed the element, so this row does not try what it is for");
            Assert.AreEqual(0, misapplied.Count, string.Join("; ", misapplied));
            Assert.AreEqual(NotifyCollectionChangedAction.Add, heardByLater.FirstOrDefault(), $"the later subscriber heard [{string.Join(", ", heardByLater)}], the element's change before the arrival under way");
            CollectionAssert.AreEqual(heardByEarlier, heardByLater, "the two subscribers heard different announcements");
            var held = Contents(query);
            CollectionAssert.AreEqual(held, earlier, "what the handler changing the element heard does not replay to what the query holds");
            CollectionAssert.AreEqual(held, later, "what the later subscriber heard does not replay to what the query holds");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
        }
    }
}
