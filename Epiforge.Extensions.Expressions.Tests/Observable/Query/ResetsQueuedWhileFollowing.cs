namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A source reset by a handler of a query's own notification while the query follows a change of that source, and changed again before the query reaches the reset, so that the reset and the change after it wait in the query's queue, and the query reads the source at the reset with the later change already in it
/// </summary>
[TestClass]
public class ResetsQueuedWhileFollowing
{
    /// <summary>
    /// An element announcing changes of its rank
    /// </summary>
    public sealed class Ranked(string name, int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public string Name { get; } = name;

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
            Name;
    }

    /// <summary>
    /// An element which runs an action, once, as a handler is removed from it
    /// </summary>
    public sealed class Leaving(string name, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;

        public string Name { get; } = name;

        public Action? OnUnsubscribed { get; set; }

        public int Rank { get; } = rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => propertyChanged += value;
            remove
            {
                propertyChanged -= value;
                if (OnUnsubscribed is { } action)
                {
                    OnUnsubscribed = null;
                    action();
                }
            }
        }

        public override string ToString() =>
            Name;
    }

    static void ChangeBehindTheReset(ObservableRangeCollection<Ranked> source, string behind, Ranked e3, Ranked e4, Ranked e6)
    {
        source.Reset([e4, e3]);
        switch (behind)
        {
            case "add":
                source.Add(e6);
                break;
            case "remove":
                source.Remove(e3);
                break;
            case "replace":
                source[0] = e6;
                break;
            case "move":
                source.Move(0, 1);
                break;
            case "reset":
                source.Reset([e6]);
                break;
        }
    }

    static void ChangeBehindTheReset(ObservableDictionary<int, int> source, string behind)
    {
        source.Reset(new Dictionary<int, int> { { 4, 4 }, { 3, 3 } });
        switch (behind)
        {
            case "add":
                source.Add(6, 6);
                break;
            case "remove":
                source.Remove(3);
                break;
            case "replace":
                source[3] = 30;
                break;
            case "reset":
                source.Reset(new Dictionary<int, int> { { 6, 6 } });
                break;
        }
    }

    static void Replay<T>(List<T> mirror, NotifyCollectionChangedEventArgs e, IEnumerable<T> query)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                mirror.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<T>());
                break;
            case NotifyCollectionChangedAction.Remove:
                mirror.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                break;
            case NotifyCollectionChangedAction.Replace:
                mirror.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                mirror.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<T>());
                break;
            case NotifyCollectionChangedAction.Move:
                var moved = mirror.GetRange(e.OldStartingIndex, e.OldItems!.Count);
                mirror.RemoveRange(e.OldStartingIndex, moved.Count);
                mirror.InsertRange(e.NewStartingIndex, moved);
                break;
            default:
                mirror.Clear();
                mirror.AddRange(query);
                break;
        }
    }

    static string Show<T>(IEnumerable<T> items) =>
        string.Join(",", items);

    /// <summary>
    /// An ordering whose subscriber resets the source and changes it again as it hears an arrival holds what LINQ orders of the source, and a later subscriber replaying what it hears holds the same, whichever change waits behind the reset
    /// </summary>
    [TestMethod]
    [DataRow("add", false)]
    [DataRow("add", true)]
    [DataRow("remove", false)]
    [DataRow("remove", true)]
    [DataRow("replace", false)]
    [DataRow("replace", true)]
    [DataRow("move", false)]
    [DataRow("move", true)]
    [DataRow("reset", false)]
    [DataRow("reset", true)]
    public void AnOrderingFollowsNoChangeQueuedBehindAResetItReadsTheSourceFor(string behind, bool observesElementsDirectly)
    {
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        var e1 = new Ranked("e1", 1);
        var e3 = new Ranked("e3", 3);
        var e4 = new Ranked("e4", 4);
        var e6 = new Ranked("e6", 6);
        var source = new ObservableRangeCollection<Ranked>();
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(x => x.Rank);
        var mirror = new List<Ranked>(query);
        var reacted = false;
        query.CollectionChanged += (_, _) =>
        {
            if (!reacted)
            {
                reacted = true;
                ChangeBehindTheReset(source, behind, e3, e4, e6);
            }
        };
        query.CollectionChanged += (_, e) => Replay(mirror, e, query);
        source.Add(e1);
        Assert.AreEqual(Show(source.OrderBy(x => x.Rank)), Show(query));
        Assert.AreEqual(Show(query), Show(mirror));
    }

    /// <summary>
    /// A query of individual changes whose subscriber resets the source and changes it again as it hears an arrival holds what the source does, and a later subscriber replaying what it hears holds the same, whichever change waits behind the reset
    /// </summary>
    [TestMethod]
    [DataRow("add")]
    [DataRow("remove")]
    [DataRow("replace")]
    [DataRow("move")]
    [DataRow("reset")]
    public void IndividualChangesFollowNoChangeQueuedBehindAResetTheyReadTheSourceFor(string behind)
    {
        var observer = CollectionObserverHelpers.Create();
        var e1 = new Ranked("e1", 1);
        var e3 = new Ranked("e3", 3);
        var e4 = new Ranked("e4", 4);
        var e6 = new Ranked("e6", 6);
        var source = new ObservableRangeCollection<Ranked>();
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveIndividualChanges();
        var mirror = new List<Ranked>(query);
        var reacted = false;
        query.CollectionChanged += (_, _) =>
        {
            if (!reacted)
            {
                reacted = true;
                ChangeBehindTheReset(source, behind, e3, e4, e6);
            }
        };
        query.CollectionChanged += (_, e) => Replay(mirror, e, query);
        source.Add(e1);
        Assert.AreEqual(Show(source), Show(query));
        Assert.AreEqual(Show(query), Show(mirror));
    }

    /// <summary>
    /// A dictionary made of a collection whose subscriber resets the source and changes it again as it hears a key arrive holds one key for each element of the source, without a fault, and holds none once the source is emptied an element at a time, whichever change waits behind the reset
    /// </summary>
    [TestMethod]
    [DataRow("add")]
    [DataRow("remove")]
    [DataRow("replace")]
    [DataRow("move")]
    [DataRow("reset")]
    public void ADictionaryOfACollectionFollowsNoChangeQueuedBehindAResetItReadsTheSourceFor(string behind)
    {
        var observer = CollectionObserverHelpers.Create();
        var e1 = new Ranked("e1", 1);
        var e3 = new Ranked("e3", 3);
        var e4 = new Ranked("e4", 4);
        var e6 = new Ranked("e6", 6);
        var source = new ObservableRangeCollection<Ranked>();
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveToDictionary(x => x.Name);
        var reacted = false;
        ((INotifyDictionaryChanged<string, Ranked>)query).DictionaryChanged += (_, _) =>
        {
            if (!reacted)
            {
                reacted = true;
                ChangeBehindTheReset(source, behind, e3, e4, e6);
            }
        };
        source.Add(e1);
        Assert.AreEqual(Show(source.Select(x => x.Name).OrderBy(x => x)), Show(query.Keys.OrderBy(x => x)));
        Assert.IsNull(query.OperationFault);
        while (source.Count > 0)
            source.RemoveAt(0);
        Assert.AreEqual(0, query.Count);
        Assert.IsNull(query.OperationFault);
    }

    /// <summary>
    /// A filter, a projection or a conversion of a dictionary whose subscriber resets the source and changes it again as it hears a key arrive holds what the source does, whichever change waits behind the reset
    /// </summary>
    [TestMethod]
    [DataRow("where", "add")]
    [DataRow("where", "remove")]
    [DataRow("where", "replace")]
    [DataRow("where", "reset")]
    [DataRow("select", "add")]
    [DataRow("select", "remove")]
    [DataRow("select", "replace")]
    [DataRow("select", "reset")]
    [DataRow("cast", "add")]
    [DataRow("cast", "remove")]
    [DataRow("cast", "replace")]
    [DataRow("cast", "reset")]
    public void ADictionaryQueryFollowsNoChangeQueuedBehindAResetItReadsTheSourceFor(string kind, string behind)
    {
        var observer = CollectionObserverHelpers.Create();
        var source = new ObservableDictionary<int, int>();
        using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
        var reacted = false;
        void react(object? sender, NotifyDictionaryChangedEventArgs<int, int> e)
        {
            if (!reacted)
            {
                reacted = true;
                ChangeBehindTheReset(source, behind);
            }
        }
        IDisposable query;
        Func<string> held;
        switch (kind)
        {
            case "where":
                var whereQuery = sourceQuery.ObserveWhere((key, value) => true);
                ((INotifyDictionaryChanged<int, int>)whereQuery).DictionaryChanged += react;
                query = whereQuery;
                held = () => Show(whereQuery.OrderBy(kv => kv.Key));
                break;
            case "select":
                var selectQuery = sourceQuery.ObserveSelect((key, value) => key, (key, value) => value);
                ((INotifyDictionaryChanged<int, int>)selectQuery).DictionaryChanged += react;
                query = selectQuery;
                held = () => Show(selectQuery.OrderBy(kv => kv.Key));
                break;
            default:
                var castQuery = sourceQuery.ObserveCast<int>();
                ((INotifyDictionaryChanged<int, int>)castQuery).DictionaryChanged += react;
                query = castQuery;
                held = () => Show(castQuery.OrderBy(kv => kv.Key));
                break;
        }
        using (query)
        {
            source.Add(1, 1);
            Assert.AreEqual(Show(source.OrderBy(kv => kv.Key)), held());
        }
    }

    /// <summary>
    /// A query which lets go of an element as it takes a reset of the source, where letting go runs code that adds to the source, holds what LINQ makes of the source: the addition is in what the query reads at the reset, and is not taken again
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    [DataRow("to dictionary", false)]
    [DataRow("to dictionary", true)]
    public void AQueryTakesNoChangeMadeAsItLetsGoAtAResetAgain(string kind, bool observesElementsDirectly)
    {
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        var e1 = new Leaving("e1", 1);
        var e2 = new Leaving("e2", 2);
        var e9 = new Leaving("e9", 9);
        var source = new ObservableRangeCollection<Leaving>([e1]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        IDisposable query;
        Func<string> held;
        Func<string> expected;
        switch (kind)
        {
            case "where":
                var whereQuery = sourceQuery.ObserveWhere(x => x.Rank > 0);
                query = whereQuery;
                held = () => Show(whereQuery);
                expected = () => Show(source.Where(x => x.Rank > 0));
                break;
            case "select":
                var selectQuery = sourceQuery.ObserveSelect(x => x.Rank);
                query = selectQuery;
                held = () => Show(selectQuery);
                expected = () => Show(source.Select(x => x.Rank));
                break;
            case "order by":
                var orderByQuery = sourceQuery.ObserveOrderBy(x => x.Rank);
                query = orderByQuery;
                held = () => Show(orderByQuery);
                expected = () => Show(source.OrderBy(x => x.Rank));
                break;
            default:
                var toDictionaryQuery = sourceQuery.ObserveToDictionary(x => x.Rank);
                query = toDictionaryQuery;
                held = () => Show(toDictionaryQuery.Keys.OrderBy(x => x)) + (toDictionaryQuery.OperationFault is null ? string.Empty : " faulted");
                expected = () => Show(source.Select(x => x.Rank).OrderBy(x => x));
                break;
        }
        using (query)
        {
            e1.OnUnsubscribed = () => source.Add(e9);
            source.Reset([e2]);
            Assert.IsNull(e1.OnUnsubscribed);
            Assert.AreEqual(expected(), held());
        }
    }

    /// <summary>
    /// A filter or a projection of a dictionary which lets go of a value as it takes a reset of the source, where letting go runs code that adds to the source, holds what the source does
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    public void ADictionaryQueryTakesNoChangeMadeAsItLetsGoAtAResetAgain(string kind)
    {
        var observer = CollectionObserverHelpers.Create();
        var v1 = new Leaving("v1", 1);
        var source = new ObservableDictionary<int, Leaving> { { 1, v1 } };
        using var sourceQuery = observer.ObserveReadOnlyDictionary(source);
        IDisposable query;
        Func<string> held;
        if (kind == "where")
        {
            var whereQuery = sourceQuery.ObserveWhere((key, value) => value.Rank > 0);
            query = whereQuery;
            held = () => Show(whereQuery.Keys.OrderBy(x => x));
        }
        else
        {
            var selectQuery = sourceQuery.ObserveSelect((key, value) => key, (key, value) => value.Rank);
            query = selectQuery;
            held = () => Show(selectQuery.Keys.OrderBy(x => x));
        }
        using (query)
        {
            v1.OnUnsubscribed = () => source.Add(9, new Leaving("v9", 9));
            source.Reset(new Dictionary<int, Leaving> { { 2, new Leaving("v2", 2) } });
            Assert.IsNull(v1.OnUnsubscribed);
            Assert.AreEqual(Show(source.Keys.OrderBy(x => x)), held());
        }
    }
}
