namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class LiveQueriesFlattenedAsTheyChange
{
    static readonly FieldInfo takingUp = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("TakingUp", BindingFlags.Static | BindingFlags.NonPublic)!;

    static readonly FieldInfo read = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("Read", BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// Another thread begins to change a query just before the flattening copies it and goes on until it has, the query being long enough that its copy takes many times as long as a change, and the change being made on a thread which is already running so that it begins as the copy does
    /// </summary>
    [Soak]
    [Timeout(60000)]
    [DataRow("group", "build", false)]
    [DataRow("group", "build", true)]
    [DataRow("group", "return", false)]
    [DataRow("group", "return", true)]
    [DataRow("filter", "build", false)]
    [DataRow("filter", "build", true)]
    [DataRow("filter", "return", false)]
    [DataRow("filter", "return", true)]
    public void AQueryChangedAsItIsCopiedIsTakenWhole(string kind, string reads, bool observesElementsDirectly)
    {
        for (var attempt = 0; attempt < 8; ++attempt)
            CopyAsAnotherThreadChanges(kind, reads, observesElementsDirectly);
    }

    static void CopyAsAnotherThreadChanges(string kind, string reads, bool observesElementsDirectly)
    {
        const int count = 300000;
        var observer = Observer(observesElementsDirectly);
        var reports = new ConcurrentQueue<string>();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception.Message}");
        };
        var collection = new ObservableRangeCollection<int>(Enumerable.Range(0, count));
        var source = observer.ObserveReadOnlyList(collection);
        IEnumerable<int> inner = kind is "group" ? source.ObserveGroupBy(element => 0)[0] : source.ObserveWhere(element => element >= 0);
        var chosen = new ObservableCollection<IEnumerable<int>>();
        if (reads is "build")
            chosen.Add(inner);
        var outer = observer.ObserveReadOnlyList(chosen);
        IObservableCollectionQuery<int>? flattened = reads is "return" ? outer.ObserveSelectMany(sequence => sequence) : null;
        using var spinning = new ManualResetEventSlim();
        var isCopying = false;
        var isTaken = false;
        takingUp.SetValue(null, (Action<object>)(sequence =>
        {
            if (!ReferenceEquals(sequence, inner))
                return;
            spinning.Wait(FrozenThreads.Bound);
            Volatile.Write(ref isCopying, true);
        }));
        read.SetValue(null, (Action<object>)(sequence =>
        {
            if (ReferenceEquals(sequence, inner))
                Volatile.Write(ref isTaken, true);
        }));
        try
        {
            Assert.AreEqual("", FrozenThreads.Run(() =>
            {
                try
                {
                    if (reads is "return")
                        chosen.Add(inner);
                    else
                        flattened = outer.ObserveSelectMany(sequence => sequence);
                }
                finally
                {
                    Volatile.Write(ref isTaken, true);
                    Volatile.Write(ref isCopying, true);
                }
            }, () =>
            {
                spinning.Set();
                while (!Volatile.Read(ref isCopying))
                    ;
                for (var i = 0; !Volatile.Read(ref isTaken) || i < 2; ++i)
                {
                    collection.Add(count + i);
                    if (i % 2 == 1)
                        collection.RemoveAt(collection.Count - 2);
                }
            }));
        }
        finally
        {
            takingUp.SetValue(null, null);
            read.SetValue(null, null);
        }
        Assert.AreEqual("", string.Join("; ", reports));
        var (missing, extra) = (collection.Except(flattened!).Count(), flattened!.Count - flattened.Distinct().Count());
        Assert.AreEqual("0 missing, 0 held twice", $"{missing} missing, {extra} held twice");
        Assert.AreEqual(collection.Count, flattened.Count);
    }
}
