namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A flattening of queries of the library takes each as another thread changes it, whether as the flattening is built or as the query is first returned to it: nothing throws, no element is missing or held twice, and no two threads come to wait for each other for good
/// </summary>
[TestClass]
[DoNotParallelize]
public class LiveQueriesFlattenedAsTheyChange
{
    static readonly FieldInfo delivering = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("Delivering", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo takingUp = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("TakingUp", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo read = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("Read", BindingFlags.Static | BindingFlags.NonPublic)!;

    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static string Text(IEnumerable<int> elements) =>
        string.Join(",", elements.OrderBy(element => element));

    /// <summary>
    /// A flattening is built, or is returned a group for the first time, once another thread has changed the group and before that thread has announced it
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("build", "add", false)]
    [DataRow("build", "add", true)]
    [DataRow("build", "remove", false)]
    [DataRow("build", "remove", true)]
    [DataRow("return", "add", false)]
    [DataRow("return", "add", true)]
    [DataRow("return", "remove", false)]
    [DataRow("return", "remove", true)]
    public void AGroupTakenBetweenAChangeOfItAndItsAnnouncementTakesTheChangeOnce(string reads, string change, bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<int>([0, 1, 2, 3, 4]);
        var groups = observer.ObserveReadOnlyList(collection).ObserveGroupBy(element => element % 2);
        var projected = groups.ObserveSelect<IEnumerable<int>>(group => group);
        var changed = groups[0];
        var returned = new ObservableCollection<IEnumerable<int>>();
        var flattened = reads is "return" ? observer.ObserveReadOnlyList(returned).ObserveSelectMany(sequence => sequence) : null;
        var overlapping = new FrozenThreads.Overlap(() =>
        {
            if (reads is "return")
                returned.Add(changed);
            else
                flattened = groups.ObserveSelectMany(group => group);
        });
        delivering.SetValue(null, (Action<object>)(dependent =>
        {
            if (ReferenceEquals(dependent, changed))
                overlapping.Meet();
        }));
        try
        {
            Assert.AreEqual("", overlapping.Run(() =>
            {
                if (change is "add")
                    collection.Add(6);
                else
                    collection.Remove(0);
            }));
        }
        finally
        {
            delivering.SetValue(null, null);
        }
        Assert.AreEqual(Text(collection.Where(element => reads is "build" || element % 2 == 0)), Text(flattened!));
        collection.Add(8);
        Assert.AreEqual(Text(collection.Where(element => reads is "build" || element % 2 == 0)), Text(flattened!));
        projected.Dispose();
    }

    /// <summary>
    /// Another thread begins to change a query just before the flattening copies it and goes on until it has, the query being long enough that its copy takes many times as long as a change, and the change being made on a thread which is already running so that it begins as the copy does
    /// </summary>
    [TestMethod]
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

    /// <summary>
    /// One thread changes the outer list so that it returns another group as a second thread announces a change of a group already flattened
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AnotherGroupIsReturnedAsAGroupAlreadyFlattenedChanges(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<int>([0, 1, 2, 3]);
        var groups = observer.ObserveReadOnlyList(collection).ObserveGroupBy(element => element % 2);
        var chosen = new ObservableCollection<IObservableGrouping<int, int>>([groups[0]]);
        var other = groups[1];
        var overlapping = new FrozenThreads.Overlap(() => chosen.Add(other));
        groups[0].CollectionChanged += (_, _) => overlapping.Meet();
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(group => group);
        Assert.AreEqual("", overlapping.Run(() => collection.Add(4)));
        Assert.AreEqual("0,1,2,3,4", Text(flattened));
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryIsReturnedAsItChangesWhereAnotherOverItIsFlattenedAlready(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<int>([0, 1, 2, 3]);
        var inner = observer.ObserveReadOnlyList(collection).ObserveDistinct();
        var over = inner.ObserveCast<object>().ObserveOfType<int>();
        var chosen = new ObservableCollection<IEnumerable<int>>([over]);
        var overlapping = new FrozenThreads.Overlap(() => chosen.Add(inner));
        over.CollectionChanged += (_, _) => overlapping.Meet();
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        Assert.AreEqual("", overlapping.Run(() => collection.Add(4)));
        Assert.AreEqual("0,0,1,1,2,2,3,3,4,4", Text(flattened));
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AFlatteningIsBuiltOfAnotherAndOfAYoungerQueryThatOneFlattensAsTheYoungerChanges(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var first = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        var collection = new ObservableCollection<int>([0, 1]);
        var inner = observer.ObserveReadOnlyList(collection).ObserveDistinct();
        IObservableCollectionQuery<int>? second = null;
        var both = observer.ObserveReadOnlyList(new ObservableCollection<IEnumerable<int>>([first, inner]));
        var overlapping = new FrozenThreads.Overlap(() => second = both.ObserveSelectMany(sequence => sequence));
        inner.CollectionChanged += (_, _) => overlapping.Meet();
        chosen.Add(inner);
        Assert.AreEqual("", overlapping.Run(() => collection.Add(2)));
        Assert.AreEqual("0,0,1,1,2,2", Text(second!));
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AFlatteningIsBuiltOverAProjectionOlderThanAQueryItYieldsAsThatQueryChanges(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var outer = observer.ObserveReadOnlyList(chosen);
        var projected = outer.ObserveSelect<IEnumerable<int>>(sequence => sequence);
        var collection = new ObservableCollection<int>([0, 1]);
        var inner = observer.ObserveReadOnlyList(collection).ObserveDistinct();
        IObservableCollectionQuery<int>? flattened = null;
        var overlapping = new FrozenThreads.Overlap(() => flattened = outer.ObserveSelectMany(sequence => sequence));
        inner.CollectionChanged += (_, _) => overlapping.Meet();
        chosen.Add(inner);
        Assert.AreEqual("", overlapping.Run(() => collection.Add(2)));
        Assert.AreEqual("0,1,2", Text(flattened!));
        projected.Dispose();
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AFlatteningIsBuiltOverAnOlderProjectionAsAHandlerOfAQueryItYieldsChangesTheOuterSource(bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var outer = observer.ObserveReadOnlyList(chosen);
        var projected = outer.ObserveSelect<IEnumerable<int>>(sequence => sequence);
        var collection = new ObservableCollection<int>([0, 1]);
        var inner = observer.ObserveReadOnlyList(collection).ObserveDistinct();
        chosen.Add(inner);
        IObservableCollectionQuery<int>? flattened = null;
        var overlapping = new FrozenThreads.Overlap(() => flattened = outer.ObserveSelectMany(sequence => sequence));
        inner.CollectionChanged += (_, _) =>
        {
            overlapping.Meet();
            chosen.Add([7]);
        };
        Assert.AreEqual("", overlapping.Run(() => collection.Add(2)));
        Assert.AreEqual("0,1,2,7", Text(flattened!));
        projected.Dispose();
    }

    /// <summary>
    /// Shapes which ended under the cure tried before as they do today: groups flattened as one is added, a group returned as it announces, one query returned twice, and a flattening of a query which returns that query
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("as a group is added", false)]
    [DataRow("as a group is added", true)]
    [DataRow("group returned", false)]
    [DataRow("group returned", true)]
    [DataRow("returned twice", false)]
    [DataRow("returned twice", true)]
    [DataRow("of itself", false)]
    [DataRow("of itself", true)]
    public void AFlatteningEndsAsItsQueriesAnnounce(string shape, bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var collection = new ObservableCollection<int>([0, 1, 2, 3]);
        var source = observer.ObserveReadOnlyList(collection);
        IObservableCollectionQuery<int>? flattened = null;
        FrozenThreads.Overlap overlapping;
        string expected;
        if (shape is "as a group is added")
        {
            var groups = source.ObserveGroupBy(element => element % 5);
            overlapping = new(() => flattened = groups.ObserveSelectMany(group => group));
            groups.ObserveWhere(group => true).CollectionChanged += (_, _) => overlapping.Meet();
            expected = "0,1,2,3,4";
        }
        else if (shape is "of itself")
        {
            var inner = source.ObserveDistinct();
            overlapping = new(() => flattened = inner.ObserveSelectMany(element => inner));
            inner.CollectionChanged += (_, _) => overlapping.Meet();
            expected = "0,0,0,0,0,1,1,1,1,1,2,2,2,2,2,3,3,3,3,3,4,4,4,4,4";
        }
        else
        {
            var chosen = new ObservableCollection<IEnumerable<int>>();
            IEnumerable<int> inner;
            if (shape is "group returned")
                inner = source.ObserveGroupBy(element => element % 2)[0];
            else
            {
                inner = source.ObserveDistinct();
                chosen.Add(inner);
            }
            overlapping = new(() => chosen.Add(inner));
            ((INotifyCollectionChanged)inner).CollectionChanged += (_, _) => overlapping.Meet();
            flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
            expected = shape is "group returned" ? "0,2,4" : "0,0,1,1,2,2,3,3,4,4";
        }
        Assert.AreEqual("", overlapping.Run(() => collection.Add(4)));
        Assert.AreEqual(expected, Text(flattened!));
    }

    /// <summary>
    /// A flattening is joined with a query it flattens, made after it, as another thread changes that query
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("flattening first", false)]
    [DataRow("flattening first", true)]
    [DataRow("query first", false)]
    [DataRow("query first", true)]
    public void AFlatteningIsJoinedWithAYoungerQueryItFlattensAsThatQueryChanges(string order, bool observesElementsDirectly)
    {
        var observer = Observer(observesElementsDirectly);
        var chosen = new ObservableCollection<IEnumerable<int>>();
        var flattened = observer.ObserveReadOnlyList(chosen).ObserveSelectMany(sequence => sequence);
        var collection = new ObservableCollection<int>([0, 1]);
        var inner = observer.ObserveReadOnlyList(collection).ObserveDistinct();
        IObservableCollectionQuery<int>? joined = null;
        var overlapping = new FrozenThreads.Overlap(() => joined = order is "query first" ? inner.ObserveConcat(flattened) : flattened.ObserveConcat(inner));
        inner.CollectionChanged += (_, _) => overlapping.Meet();
        chosen.Add(inner);
        Assert.AreEqual("", overlapping.Run(() => collection.Add(2)));
        Assert.AreEqual("0,0,1,1,2,2", Text(joined!));
        collection.Add(3);
        Assert.AreEqual("0,0,1,1,2,2,3,3", Text(joined!));
    }
}
