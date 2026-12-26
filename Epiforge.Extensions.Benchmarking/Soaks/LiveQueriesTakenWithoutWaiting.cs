namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class LiveQueriesTakenWithoutWaiting
{
    static IEnumerable<int> Take(string kind, CollectionObserver observer, IObservableCollectionQuery<int> source, IObservableCollectionQuery<int> second)
    {
        var groups = source.ObserveGroupBy(element => element % 2);
        return kind switch
        {
            "group" => groups[0],
            "filter" => source.ObserveWhere(element => element % 3 != 0),
            "ordering" => source.ObserveOrderBy(element => -element),
            "slice of a group" => groups[0].ObserveTake(3),
            "addition to a group" => groups[0].ObserveAppend(-1),
            "groups joined" => groups[0].ObserveConcat(second.ObserveGroupBy(element => element % 2)[0]),
            "group of a lookup" => source.ObserveToLookup(element => element % 2)[0],
            "group seen by another observer" => Observer(false).ObserveReadOnlyList(groups[0]),
            "flattening" => groups.ObserveSelectMany(group => group),
            _ => throw new NotSupportedException(kind)
        };
    }

    /// <summary>
    /// Queries of each kind are flattened and joined, over and over, as two threads change what they are built over without rest
    /// </summary>
    [Soak]
    [Timeout(120000)]
    [DataRow("group", false)]
    [DataRow("group", true)]
    [DataRow("filter", false)]
    [DataRow("filter", true)]
    [DataRow("ordering", false)]
    [DataRow("ordering", true)]
    [DataRow("slice of a group", false)]
    [DataRow("slice of a group", true)]
    [DataRow("addition to a group", false)]
    [DataRow("addition to a group", true)]
    [DataRow("groups joined", false)]
    [DataRow("groups joined", true)]
    [DataRow("group of a lookup", false)]
    [DataRow("group of a lookup", true)]
    [DataRow("group seen by another observer", false)]
    [DataRow("group seen by another observer", true)]
    [DataRow("flattening", false)]
    [DataRow("flattening", true)]
    public void AQueryFlattenedAndJoinedAsItChangesWithoutRestIsRightOnceItDoes(string kind, bool observesElementsDirectly)
    {
        for (var round = 0; round < 60; ++round)
            Assert.AreEqual("", TakeAsOthersChange(kind, observesElementsDirectly, round), $"round {round}");
    }

    static string TakeAsOthersChange(string kind, bool observesElementsDirectly, int round)
    {
        var reports = new ConcurrentQueue<string>();
        var observer = Observer(observesElementsDirectly);
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception.Message}");
        };
        var left = new ObservableRangeCollection<int>(Enumerable.Range(0, 12));
        var right = new ObservableRangeCollection<int>(Enumerable.Range(100, 12));
        var second = observer.ObserveReadOnlyList(right);
        var inner = Take(kind, observer, observer.ObserveReadOnlyList(left), second);
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var early = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        var mirror = new List<int>();
        early.CollectionChanged += (_, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                mirror.Clear();
                mirror.AddRange(early);
                return;
            }
            if (e.OldItems is { } oldItems)
                mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
            if ((e.Action is NotifyCollectionChangedAction.Move ? e.OldItems : e.NewItems) is { } newItems)
                mirror.InsertRange(e.NewStartingIndex, newItems.Cast<int>());
        };
        var flattenings = new List<IObservableCollectionQuery<int>>();
        var joinings = new List<IObservableCollectionQuery<int>>();
        var isTaken = false;
        void change(ObservableRangeCollection<int> collection, int first)
        {
            var random = new Random(round);
            for (var i = first; !Volatile.Read(ref isTaken); ++i)
                if (random.Next(4) is var drawn && drawn == 0)
                    collection.Move(random.Next(collection.Count), random.Next(collection.Count));
                else if (drawn == 1)
                    collection.Insert(random.Next(collection.Count), i);
                else if (collection.Count > 12)
                    collection.RemoveAt(random.Next(collection.Count));
                else
                    collection.AddRange([i, ++i]);
        }
        var thrown = FrozenThreads.Run(() =>
        {
            try
            {
                for (var i = 0; i < 4; ++i)
                {
                    chosen.Add(inner);
                    flattenings.Add(observer.ObserveReadOnlyList(new ObservableCollection<IEnumerable<int>>([inner])).ObserveSelectMany(sequence => sequence));
                    joinings.Add(second.ObserveConcat((IObservableCollectionQuery<int>)inner));
                    if (i < 3)
                        chosen.RemoveAt(0);
                }
            }
            finally
            {
                Volatile.Write(ref isTaken, true);
            }
        }, () => change(left, 1000), () => change(right, 1000000));
        if (thrown.Length > 0)
            return thrown;
        string compare()
        {
            var expected = Text(inner);
            var joined = Text(right.Concat(inner));
            return !reports.IsEmpty ? string.Join("; ", reports.Distinct()) : Text(early) != expected ? $"holds {Text(early)} for {expected}" : Text(mirror) != expected ? $"its events make {Text(mirror)} for {expected}" : flattenings.Any(flattening => Text(flattening) != expected) ? "one built meanwhile is wrong" : joinings.Any(joining => Text(joining) != joined) ? "a concatenation is wrong" : "";
        }
        if (compare() is { Length: > 0 } wrong)
            return wrong;
        left.Add(2000000);
        right.Add(2000002);
        return compare() is { Length: > 0 } wrongLater ? $"after a later change, {wrongLater}" : "";
    }
}
