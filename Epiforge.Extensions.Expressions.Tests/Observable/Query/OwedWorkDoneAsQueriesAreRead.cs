namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Reading a query counts as using its observer, and so has what an interrupt of a thread kept from being done be done first
/// </summary>
[TestClass]
public class OwedWorkDoneAsQueriesAreRead
{
    /// <summary>
    /// An element the first thread to listen to which is interrupted as it does
    /// </summary>
    public sealed class Item(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        internal Action? Adding { get; set; }

        internal int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public string Label =>
            label;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new(nameof(Rank)));
            }
        }

        internal Action? Removing { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                var adding = Adding;
                Adding = null;
                adding?.Invoke();
                handlers += value;
            }
            remove
            {
                var removing = Removing;
                Removing = null;
                removing?.Invoke();
                handlers -= value;
            }
        }

        public override string ToString() =>
            label;
    }

    static readonly Dictionary<string, (Func<IObservableCollectionQuery<Item>, object> Make, Func<Item[], string> Expected)> queries = new()
    {
        ["Where"] = (source => source.ObserveWhere(item => item.Rank > 4), items => Show(items.Where(item => item.Rank > 4))),
        ["Select"] = (source => source.ObserveSelect(item => item.Rank), items => Show(items.Select(item => item.Rank))),
        ["OrderBy"] = (source => source.ObserveOrderBy(item => item.Rank), items => Show(items.OrderBy(item => item.Rank))),
        ["Skip of Where"] = (source => source.ObserveWhere(item => item.Rank > 4).ObserveSkip(1), items => Show(items.Where(item => item.Rank > 4).Skip(1))),
        ["SyncRoot of Select"] = (source => source.ObserveSelect(item => item.Rank).ObserveUsingSyncRoot(new object()), items => Show(items.Select(item => item.Rank))),
        ["Sum"] = (source => source.ObserveSum(item => item.Rank), items => $"{items.Sum(item => item.Rank)}"),
        ["Count"] = (source => source.ObserveCount(item => item.Rank > 4), items => $"{items.Count(item => item.Rank > 4)}"),
        ["First of OrderBy"] = (source => source.ObserveOrderBy(item => item.Rank).ObserveFirst(), items => $"{items.MinBy(item => item.Rank)}"),
        ["Dictionary"] = (source => source.ObserveToDictionary(item => item.Label, item => item.Rank), items => Show(items.Select(item => $"{item.Label}={item.Rank}"))),
        ["GroupBy"] = (source => source.ObserveGroupBy(item => item.Rank), items => Show(items.Select(item => item.Rank).OrderBy(x => x)))
    };

    static string Show(IEnumerable values) =>
        string.Join(",", values.Cast<object>());

    static string Read(object query) =>
        query switch
        {
            IObservableScalarQuery<int> scalar => $"{scalar.Evaluation.Result}",
            IObservableScalarQuery<Item> scalar => $"{scalar.Evaluation.Result}",
            IObservableDictionaryQuery<string, int> dictionary => Show(dictionary.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}")),
            IObservableCollectionQuery<IObservableGrouping<int, Item>> groupings => Show(groupings.Where(grouping => grouping.Count > 0).Select(grouping => grouping.Key).OrderBy(x => x)),
            _ => Show((IEnumerable)query)
        };

    static void Interrupted()
    {
        Thread.CurrentThread.Interrupt();
        Thread.Sleep(Timeout.Infinite);
    }

    static void MeetInterrupt()
    {
        try
        {
            Thread.Sleep(1);
        }
        catch (ThreadInterruptedException)
        {
            return;
        }
        Assert.Fail("the thread did not meet its interrupt");
    }

    static void OnAnotherThread(Action action)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        })
        {
            IsBackground = true
        };
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "the thread did not end");
        Assert.IsNull(thrown);
    }

    static (ObservableRangeCollection<Item> Source, Item[] Items, CollectionObserver Observer) Begin()
    {
        var items = new[] { new Item("a", 5), new Item("b", 1), new Item("c", 3) };
        return (new(items), items, ElementObservation.Observer(true));
    }

    public static IEnumerable<object[]> QueryRows =>
        from name in queries.Keys from sameThread in new[] { true, false } select new object[] { name, sameThread };

    /// <summary>
    /// An element which was not listened to for an interrupt changes unheard; what reads the query next, whichever thread it is, finds the change in it
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DynamicData(nameof(QueryRows))]
    public void AReadFindsWhatAnUnheardElementChanged(string name, bool sameThread)
    {
        var (source, items, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        object? query = null;
        items[1].Adding = Interrupted;
        void build()
        {
            query = queries[name].Make(root);
            MeetInterrupt();
        }
        if (sameThread)
            build();
        else
            OnAnotherThread(build);
        items[1].Rank = 7;
        Assert.AreEqual(queries[name].Expected(items), Read(query!));
        items[1].Rank = 2;
        Assert.AreEqual(queries[name].Expected(items), Read(query!), "the element is still not heard");
        (query as IDisposable)!.Dispose();
        Assert.AreEqual(name.Contains(" of ", StringComparison.Ordinal) ? 1 : 0, items[1].Handlers, "the element has not one handler for each query which still reads it");
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<int>, object?>> collectionReads = new()
    {
        ["Contains"] = query => query.Contains(7),
        ["CopyTo"] = query =>
        {
            var copy = new int[3];
            ((ICollection<int>)query).CopyTo(copy, 0);
            return Show(copy);
        },
        ["CopyTo of an ICollection"] = query =>
        {
            var copy = new int[3];
            ((ICollection)query).CopyTo(copy, 0);
            return Show(copy);
        },
        ["GetEnumerator"] = Show,
        ["GetRange"] = query => Show(query.GetRange(0, 3)),
        ["IndexOf"] = query => ((IList<int>)query).IndexOf(7),
        ["IndexOf of an IList"] = query => ((IList)query).IndexOf(7),
        ["Contains of an IList"] = query => ((IList)query).Contains(7),
        ["indexer"] = query => query[1],
        ["indexer of an IList"] = query => ((IList)query)[1],
        ["indexer of an IList<T>"] = query => ((IList<int>)query)[1]
    };

    public static IEnumerable<object[]> CollectionReadRows =>
        collectionReads.Keys.Select(name => new object[] { name });

    [TestMethodOnItsOwnThread]
    [DynamicData(nameof(CollectionReadRows))]
    public void EveryReadOfACollectionDoesWhatIsOwed(string name)
    {
        var (source, items, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        items[1].Adding = Interrupted;
        using var query = root.ObserveSelect(item => item.Rank);
        MeetInterrupt();
        items[1].Rank = 7;
        var read = collectionReads[name](query);
        Assert.AreEqual(collectionReads[name](query), read);
        Assert.AreEqual("5,7,3", Show(query));
        Assert.AreEqual(name switch
        {
            "Contains" or "Contains of an IList" => true,
            "IndexOf" or "IndexOf of an IList" or "indexer" or "indexer of an IList" or "indexer of an IList<T>" => name.StartsWith("IndexOf", StringComparison.Ordinal) ? 1 : 7,
            _ => (object)"5,7,3"
        }, read);
    }

    static readonly Dictionary<string, Func<IObservableDictionaryQuery<string, int>, object?>> dictionaryReads = new()
    {
        ["ContainsKey"] = query => query.ContainsKey("b7"),
        ["CopyTo"] = query =>
        {
            var copy = new KeyValuePair<string, int>[3];
            ((ICollection<KeyValuePair<string, int>>)query).CopyTo(copy, 0);
            return copy.Any(pair => pair.Key == "b7");
        },
        ["Contains"] = query => ((ICollection<KeyValuePair<string, int>>)query).Contains(new("b7", 7)),
        ["GetEnumerator"] = query => query.Any(pair => pair.Key == "b7"),
        ["GetRange"] = query => query.GetRange(["b7"]).Count == 1,
        ["Keys"] = query => ((IReadOnlyDictionary<string, int>)query).Keys.Contains("b7"),
        ["Keys of an IDictionary"] = query => ((IDictionary<string, int>)query).Keys.Contains("b7"),
        ["TryGetValue"] = query => ((IReadOnlyDictionary<string, int>)query).TryGetValue("b7", out _),
        ["Values"] = query => ((IReadOnlyDictionary<string, int>)query).Values.Contains(7),
        ["Values of an IDictionary"] = query => ((IDictionary<string, int>)query).Values.Contains(7),
        ["indexer"] = query => ((IReadOnlyDictionary<string, int>)query)["b7"] == 7,
        ["indexer of an IDictionary"] = query => ((IDictionary<string, int>)query)["b7"] == 7
    };

    public static IEnumerable<object[]> DictionaryReadRows =>
        dictionaryReads.Keys.Select(name => new object[] { name });

    [TestMethodOnItsOwnThread]
    [DynamicData(nameof(DictionaryReadRows))]
    public void EveryReadOfADictionaryDoesWhatIsOwed(string name)
    {
        var (source, items, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        items[1].Adding = Interrupted;
        using var query = root.ObserveToDictionary(item => item.Label + item.Rank, item => item.Rank);
        MeetInterrupt();
        items[1].Rank = 7;
        Assert.AreEqual(true, dictionaryReads[name](query));
    }

    [TestMethodOnItsOwnThread]
    [DataRow("Count")]
    [DataRow("Count of an ICollection")]
    [DataRow("a dictionary's Count")]
    [DataRow("a lookup by its key")]
    [DataRow("a lookup's keys")]
    [DataRow("a lookup's ContainsKey")]
    [DataRow("a grouping's Count")]
    [DataRow("a grouping's enumerator")]
    [DataRow("a grouping's indexer")]
    public void EveryOtherReadDoesWhatIsOwed(string name)
    {
        var (source, _, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        using var where = root.ObserveWhere(item => item.Rank > 4);
        using var dictionary = where.ObserveToDictionary(item => item.Label);
        using var late = where.ObserveToLookup(item => item.Label);
        using var group = where.ObserveGroupBy(item => 0);
        var grouped = group[0];
        var arriving = new Item("d", 1) { Adding = Interrupted };
        source.Add(arriving);
        MeetInterrupt();
        arriving.Rank = 7;
        Assert.IsTrue(name switch
        {
            "Count" => where.Count == 2,
            "Count of an ICollection" => ((ICollection)where).Count == 2,
            "a dictionary's Count" => dictionary.Count == 2,
            "a lookup by its key" => late["d"].Count == 1,
            "a lookup's keys" => ((IReadOnlyDictionary<string, IObservableGrouping<string, Item>>)late).Keys.Contains("d"),
            "a lookup's ContainsKey" => ((IReadOnlyDictionary<string, IObservableGrouping<string, Item>>)late).ContainsKey("d"),
            "a grouping's Count" => grouped.Count == 2,
            "a grouping's enumerator" => Show(grouped) == "a,d",
            _ => grouped[1] == arriving
        });
    }

    /// <summary>
    /// Building a query uses its observer too, and takes off a handler an interrupt of a thread left
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow("a build")]
    [DataRow("a read")]
    public void AHandlerAnInterruptLeftComesOffAtTheNextUse(string use)
    {
        var (source, items, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        var query = root.ObserveSelect(item => item.Rank);
        items[1].Removing = Interrupted;
        query.Dispose();
        MeetInterrupt();
        Assert.AreEqual(1, items[1].Handlers);
        if (use == "a read")
            _ = root.Count;
        else
            observer.ObserveReadOnlyList([1]).Dispose();
        Assert.AreEqual(0, items[1].Handlers);
    }

    /// <summary>
    /// A thread owed an interrupt itself does nothing which is owed, and reads what the query holds
    /// </summary>
    [TestMethodOnItsOwnThread]
    public void AReadByAThreadOwedAnInterruptLeavesWhatIsOwed()
    {
        var (source, items, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        var added = 0;
        items[1].Adding = Interrupted;
        using var query = root.ObserveSelect(item => item.Rank);
        MeetInterrupt();
        items[1].Adding = () =>
        {
            ++added;
            Interrupted();
        };
        _ = query.Count;
        MeetInterrupt();
        Assert.AreEqual(1, added);
        items[1].Rank = 7;
        Assert.AreEqual("5,7,3", Show(query));
    }

    /// <summary>
    /// A handler reading the query which called it finds it as the notification leaves it, and what is owed is done once the change has ended
    /// </summary>
    [TestMethod]
    public void AReadWithinAChangeFindsWhatTheNotificationTells()
    {
        var (source, items, observer) = Begin();
        var unheard = new Item("z", 1);
        var others = new ObservableRangeCollection<Item>();
        using var root = observer.ObserveReadOnlyList(source);
        using var otherRoot = observer.ObserveReadOnlyList(others);
        using var concat = otherRoot.ObserveWhere(item => item.Rank > 4).ObserveConcat(root);
        var found = new List<string>();
        concat.CollectionChanged += (_, e) =>
        {
            if (others.Count == 0)
            {
                unheard.Adding = Interrupted;
                OnAnotherThread(() =>
                {
                    others.Add(unheard);
                    MeetInterrupt();
                });
                unheard.Rank = 7;
            }
            found.Add($"{concat[e.NewStartingIndex]}");
        };
        source.Add(new("d", 9));
        Assert.AreEqual("d,z", Show(found));
        Assert.AreEqual("z,a,b,c,d", Show(concat));
    }

#if NET10_0_OR_GREATER
    /// <summary>
    /// Reading with nothing owed allocates nothing
    /// </summary>
    [TestMethod]
    public void AReadWithNothingOwedAllocatesNothing()
    {
        var (source, _, observer) = Begin();
        using var root = observer.ObserveReadOnlyList(source);
        using var select = root.ObserveSelect(item => item.Rank);
        using var sum = root.ObserveSum(item => item.Rank);
        using var dictionary = root.ObserveToDictionary(item => item.Label, item => item.Rank);
        var read = 0;
        void reads()
        {
            for (var i = 0; i < 1000; ++i)
                read += select.Count + select[1] + sum.Evaluation.Result + dictionary.Count + dictionary["a"];
        }
        reads();
        var before = GC.GetAllocatedBytesForCurrentThread();
        reads();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before, $"{read}");
    }
#endif
}
