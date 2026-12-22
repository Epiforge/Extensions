namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Filters, projections, lookups and dictionaries of a collection evaluate what they first read without holding the collection's query, so that a thread building one waits for no other thread to build over, or to change, what it reads; what other threads change meanwhile is taken once each, in order, before the build is over
/// </summary>
[TestClass]
public class FirstReadsOutsideTheirSource
{
    /// <summary>
    /// A collection which counts the handlers of its changes
    /// </summary>
    public sealed class CountingCollection<T>(IEnumerable<T> elements) :
        ObservableCollection<T>(elements)
    {
        public int Handlers;

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                Interlocked.Increment(ref Handlers);
                base.CollectionChanged += value;
            }
            remove
            {
                Interlocked.Decrement(ref Handlers);
                base.CollectionChanged -= value;
            }
        }
    }

    /// <summary>
    /// An element which does something once, as its value is next read
    /// </summary>
    public sealed class Element(string name, int value) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;
        Action? onNextRead;
        int value = value;

        public int Handlers;
        public List<Made> MadeOfThis = [];
        public bool Refuses;

        public Made Made
        {
            get
            {
                Interlocked.Exchange(ref onNextRead, null)?.Invoke();
                var made = new Made(Current);
                lock (MadeOfThis)
                    MadeOfThis.Add(made);
                return made;
            }
        }

        public int Current =>
            Volatile.Read(ref value);

        public string Name =>
            name;

        public int Value
        {
            get
            {
                Interlocked.Exchange(ref onNextRead, null)?.Invoke();
                return Current;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Refuses)
                    throw new NotSupportedException();
                Interlocked.Increment(ref Handlers);
                propertyChanged += value;
            }
            remove
            {
                Interlocked.Decrement(ref Handlers);
                propertyChanged -= value;
            }
        }

        public void Change(int changed)
        {
            Volatile.Write(ref value, changed);
            propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Made)));
        }

        public void OnNextRead(Action action) =>
            onNextRead = action;

        public override string ToString() =>
            name;
    }

    public sealed class Multiplying(ObservableCollection<Multiplying> source, int generations)
    {
        bool isRead;

        public int Value
        {
            get
            {
                if (!isRead)
                {
                    isRead = true;
                    if (generations > 0)
                        source.Add(new(source, generations - 1));
                }
                return 1;
            }
        }
    }

    public sealed class Rented;

    /// <summary>
    /// A list which throws as its last element is read, once it is to
    /// </summary>
    sealed class ThrowingList(int count) :
        IReadOnlyList<Rented>
    {
        readonly Rented element = new();
        internal bool Throws;

        public Rented this[int index] =>
            Throws && index == count - 1 ? throw new NotSupportedException() : element;

        public int Count =>
            count;

        public IEnumerator<Rented> GetEnumerator() =>
            Enumerable.Range(0, count).Select(index => this[index]).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    public sealed class Made(int value) :
        IDisposable
    {
        Action? onNextRead;
        int disposals;

        public int Disposals =>
            Volatile.Read(ref disposals);

        public bool WasReadOnceDisposed;

        public int Value
        {
            get
            {
                Interlocked.Exchange(ref onNextRead, null)?.Invoke();
                WasReadOnceDisposed |= Disposals != 0;
                return value;
            }
        }

        public void Dispose() =>
            Interlocked.Increment(ref disposals);

        public void OnNextRead(Action action) =>
            onNextRead = action;
    }

    sealed class ThrowingComparer :
        IEqualityComparer<int>
    {
        internal int Throws;

        public bool Equals(int x, int y) =>
            x == y;

        public int GetHashCode(int obj) =>
            Volatile.Read(ref Throws) == 0 ? obj : throw new NotSupportedException();
    }

    const string dictionary = "dictionary";
    const string filter = "filter";
    const string lookup = "lookup";
    const string projection = "projection";

    static readonly FieldInfo hearing = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("Hearing", BindingFlags.Static | BindingFlags.NonPublic)!;

    static readonly TimeSpan bound = TimeSpan.FromSeconds(5);

    static CollectionObserver Observer(bool observesElementsDirectly, List<string> reports)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddPropertyValueDisposal(typeof(Element).GetProperty(nameof(Element.Made))!);
        var observer = new CollectionObserver(new ExpressionObserver(options));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add($"{e.Kind}: {e.Exception.Message}");
        };
        return observer;
    }

    static List<Element> Elements(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new Element($"e{i}", i))];

    /// <summary>
    /// Builds a query of the specified kind, yielding it with what shows what it holds
    /// </summary>
    static (IDisposable Query, Func<string> Held) Build(string kind, IObservableCollectionQuery<Element> source, IEqualityComparer<int>? comparer = null)
    {
        switch (kind)
        {
            case filter:
                var where = source.ObserveWhere(element => element.Value % 3 != 1);
                return (where, () => string.Join(",", where));
            case projection:
                var select = source.ObserveSelect(element => element.Value);
                return (select, () => string.Join(",", select));
            case lookup:
                var toLookup = source.ObserveToLookup(element => element.Value % 3, comparer ?? EqualityComparer<int>.Default);
                return (toLookup, () => string.Join(";", Enumerable.Range(0, 3).Select(key => $"{key}:{(toLookup.TryGetValue(key, out var grouping) ? string.Join(",", grouping.OrderBy(element => element.Name, StringComparer.Ordinal)) : "")}")));
            default:
                var toDictionary = source.ObserveToDictionary(element => element.Value, element => element, comparer ?? EqualityComparer<int>.Default);
                return (toDictionary, () => string.Join(",", toDictionary.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}")));
        }
    }

    static string Makes(string kind, IEnumerable<Element> elements) =>
        kind switch
        {
            filter => string.Join(",", elements.Where(element => element.Current % 3 != 1)),
            projection => string.Join(",", elements.Select(element => element.Current)),
            lookup => string.Join(";", Enumerable.Range(0, 3).Select(key => $"{key}:{string.Join(",", elements.Where(element => element.Current % 3 == key).OrderBy(element => element.Name, StringComparer.Ordinal))}")),
            _ => string.Join(",", elements.OrderBy(element => element.Current).Select(element => $"{element.Current}:{element}"))
        };

    static Task Begin(Action action) =>
        Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// Has another thread do something as the value of the element specified is next read, which waits for that thread, within the bound, yielding whether it had ended
    /// </summary>
    static Func<bool> OnNextRead(Element element, Action action)
    {
        var ended = false;
        element.OnNextRead(() => ended = Begin(action).Wait(bound));
        return () => ended;
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(filter, false)]
    [DataRow(projection, false)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    [DataRow(dictionary, false)]
    [DataRow(dictionary, true)]
    public void ThreadsBuildQueriesWhoseGettersBuildOverEachOthersSources(string kind, bool observesElementsDirectly)
    {
        var reports = new List<string>();
        var observer = Observer(observesElementsDirectly, reports);
        var left = Elements(3);
        var right = Elements(4);
        var leftSource = observer.ObserveReadOnlyList(new ObservableCollection<Element>(left));
        var rightSource = observer.ObserveReadOnlyList(new ObservableCollection<Element>(right));
        var met = new Barrier(2);
        var meetings = 0;
        void cross(Element element, IObservableCollectionQuery<Element> other) =>
            element.OnNextRead(() =>
            {
                if (met.SignalAndWait(bound))
                    Interlocked.Increment(ref meetings);
                other.ObserveCount().Dispose();
            });
        cross(left[1], rightSource);
        cross(right[1], leftSource);
        (IDisposable Query, Func<string> Held) ofLeft = (null!, null!), ofRight = (null!, null!);
        var ended = Task.WaitAll([Begin(() => ofLeft = Build(kind, leftSource)), Begin(() => ofRight = Build(kind, rightSource))], bound);
        Assert.IsTrue(ended, "the threads wait for each other");
        Assert.AreEqual(2, meetings);
        Assert.AreEqual(Makes(kind, left), ofLeft.Held());
        Assert.AreEqual(Makes(kind, right), ofRight.Held());
        ofLeft.Query.Dispose();
        ofRight.Query.Dispose();
        leftSource.Dispose();
        rightSource.Dispose();
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual("", string.Join(";", reports));
    }

    public static IEnumerable<object[]> Changes =>
        from kind in new[] { filter, projection, lookup, dictionary }
        from source in new[] { "list", "ordering" }
        from change in new[] { "add", "insert", "remove", "replace", "move", "clear", "element read", "element yet to be read", "element read and removed", "all" }
        select new object[] { kind, source, change };

    static void Change(string change, ObservableCollection<Element> list)
    {
        switch (change)
        {
            case "add":
                list.Add(new("added", 20));
                break;
            case "insert":
                list.Insert(1, new("inserted", 21));
                break;
            case "remove":
                list.RemoveAt(0);
                break;
            case "replace":
                list[1] = new("replacing", 22);
                break;
            case "move":
                list.Move(0, 3);
                break;
            case "clear":
                list.Clear();
                break;
            case "element read":
                list[0].Change(28);
                break;
            case "element yet to be read":
                list[^1].Change(24);
                break;
            case "element read and removed":
                var removed = list[0];
                removed.Change(25);
                list.RemoveAt(0);
                removed.Change(26);
                break;
            default:
                foreach (var each in new[] { "add", "element read", "insert", "move", "element yet to be read", "replace", "element read and removed" })
                    Change(each, list);
                break;
        }
    }

    [TestMethod]
    [Timeout(60000)]
    [DynamicData(nameof(Changes))]
    public void WhatAnotherThreadChangesAsAQueryFirstReadsIsTakenOnceAndInOrder(string kind, string source, string change)
    {
        var reports = new List<string>();
        var observer = Observer(false, reports);
        var list = new ObservableCollection<Element>(Elements(5));
        using (var root = observer.ObserveReadOnlyList(list))
        using (var over = source is "ordering" ? root.ObserveOrderBy(element => element.Name) : observer.ObserveReadOnlyList(list))
        {
            IEnumerable<Element> made() => source is "ordering" ? list.OrderBy(element => element.Name, StringComparer.Ordinal) : list;
            var ended = OnNextRead(list[2], () => Change(change, list));
            var (query, held) = Build(kind, over);
            Assert.IsTrue(ended(), "the thread waited for the build");
            Assert.AreEqual(Makes(kind, made()), held());
            list.Add(new("later", 30));
            list[0].Change(31);
            Assert.AreEqual(Makes(kind, made()), held());
            query.Dispose();
        }
        Assert.AreEqual("", string.Join(";", reports));
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(filter)]
    [DataRow(projection)]
    [DataRow(lookup)]
    [DataRow(dictionary)]
    public void ABuildWhichThrowsAsAnotherThreadsChangesWaitLeavesNothingSubscribed(string kind)
    {
        var observer = Observer(false, []);
        var elements = Elements(5);
        var list = new CountingCollection<Element>(elements);
        var comparer = new ThrowingComparer();
        var source = observer.ObserveReadOnlyList(list);
        var ended = OnNextRead(elements[2], () =>
        {
            list.Add(new("added", 20));
            elements[0].Change(21);
            list.RemoveAt(1);
            elements[3].Refuses = true;
            comparer.Throws = 1;
        });
        var threw = false;
        try
        {
            Build(kind, source, comparer).Query.Dispose();
        }
        catch (Exception)
        {
            threw = true;
        }
        Assert.IsTrue(ended(), "the thread waited for the build");
        comparer.Throws = 0;
        source.Dispose();
        Assert.AreEqual(kind is lookup or dictionary, threw);
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual(0, list.Handlers);
        Assert.AreEqual(0, elements.Sum(element => element.Handlers));
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(filter)]
    [DataRow(projection)]
    [DataRow(lookup)]
    [DataRow(dictionary)]
    public void ASourceLetGoOfByAnotherThreadAsItsChangesWaitIsFollowedUntilTheQueryIsLetGoOf(string kind)
    {
        var observer = Observer(false, []);
        var elements = Elements(5);
        var list = new CountingCollection<Element>(elements);
        var source = observer.ObserveReadOnlyList(list);
        var others = observer.ObserveReadOnlyList(list);
        var ended = OnNextRead(elements[2], () =>
        {
            list.Add(new("added", 20));
            others.Dispose();
        });
        var (query, held) = Build(kind, source);
        Assert.IsTrue(ended(), "the thread waited for the build");
        Assert.AreEqual(Makes(kind, list), held());
        query.Dispose();
        source.Dispose();
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual(0, list.Handlers);
        Assert.AreEqual(0, elements.Sum(element => element.Handlers));
    }

    [TestMethod]
    [Timeout(60000)]
    public void ValuesMadeAsAnotherThreadChangesWhatTheyAreMadeOfAreDisposedOfOnce()
    {
        var observer = Observer(false, []);
        var elements = Elements(5);
        var list = new ObservableCollection<Element>(elements);
        using (var source = observer.ObserveReadOnlyList(list))
        {
            var ended = OnNextRead(elements[2], () =>
            {
                elements[0].Change(20);
                elements[4].Change(21);
                list.RemoveAt(1);
                list.Move(0, 2);
            });
            using var query = source.ObserveSelect(element => element.Made);
            Assert.IsTrue(ended(), "the thread waited for the build");
            Assert.AreEqual(string.Join(",", list.Select(element => element.Current)), string.Join(",", query.Select(made => made.Value)));
            Assert.IsFalse(query.Any(made => made.Disposals != 0));
        }
        Assert.IsTrue(elements.SelectMany(element => element.MadeOfThis).All(made => made.Disposals == 1));
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AValueItsSourceMadeIsNotDisposedOfAsAQueryFirstReadsIt(bool isDisposedOfByRemake)
    {
        var observer = Observer(false, []);
        var elements = Elements(5);
        var list = new ObservableCollection<Element>(elements);
        using (var root = observer.ObserveReadOnlyList(list))
        using (var source = root.ObserveSelect(element => element.Made))
        {
            var ended = false;
            var read = elements[2].MadeOfThis.Single();
            read.OnNextRead(() => ended = Begin(() =>
            {
                if (isDisposedOfByRemake)
                    elements[2].Change(20);
                else
                    list.RemoveAt(2);
            }).Wait(bound));
            using var query = source.ObserveWhere(made => made.Value >= 0);
            Assert.IsTrue(ended, "the thread waited for the build");
            Assert.IsFalse(read.WasReadOnceDisposed);
            Assert.AreEqual(string.Join(",", list.Select(element => element.Current)), string.Join(",", query.Select(made => made.Value)));
        }
        Assert.IsTrue(elements.SelectMany(element => element.MadeOfThis).All(made => made.Disposals == 1));
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(filter)]
    [DataRow(projection)]
    [DataRow(lookup)]
    [DataRow(dictionary)]
    public void ASecondThreadAskingForAQueryBeingBuiltDoesNotWaitForIt(string kind)
    {
        var observer = Observer(false, []);
        var elements = Elements(5);
        var list = new CountingCollection<Element>(elements);
        var source = observer.ObserveReadOnlyList(list);
        (IDisposable Query, Func<string> Held) second = (null!, null!);
        var ended = OnNextRead(elements[2], () => second = Build(kind, source));
        var (query, held) = Build(kind, source);
        Assert.IsTrue(ended(), "the thread waited for the build");
        list.Add(new("added", 20));
        Assert.AreEqual(Makes(kind, list), held());
        Assert.AreEqual(Makes(kind, list), second.Held());
        query.Dispose();
        list.Add(new("added again", 21));
        Assert.AreEqual(Makes(kind, list), second.Held());
        second.Query.Dispose();
        source.Dispose();
        Assert.AreEqual(0, observer.CachedObservableQueries);
        Assert.AreEqual(0, list.Handlers);
    }

    /// <summary>
    /// What a synchronized query tells its handlers of a change a getter makes in a first read waits until the first read is over, as it did when the first read held its source
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(filter)]
    [DataRow(projection)]
    [DataRow(lookup)]
    [DataRow(dictionary)]
    public void WhatWaitsForNoLockToBeHeldWaitsForAFirstRead(string kind)
    {
        var observer = Observer(false, []);
        var elements = Elements(3);
        var changed = new ObservableCollection<Element>();
        var order = new List<string>();
        using var source = observer.ObserveReadOnlyList(new ObservableCollection<Element>(elements));
        using var other = observer.ObserveReadOnlyList(changed);
        using var synchronized = other.ObserveUsingSynchronizationCallback(new object(), static (_, _, access, _) => access());
        synchronized.CollectionChanged += (_, e) => order.Add($"heard {e.NewItems![0]}");
        foreach (var element in elements)
            element.OnNextRead(() =>
            {
                order.Add($"read {element}");
                changed.Add(element);
            });
        var (query, _) = Build(kind, source);
        query.Dispose();
        Assert.AreEqual("read e0,read e1,read e2,heard e0,heard e1,heard e2", string.Join(",", order));
    }

    /// <summary>
    /// A source which holds a change it has yet to announce to a query taking a reset announced before, which has the query read the source again, change and all: the change is then announced as the query reads the added element again, or once the query is built
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(filter, true)]
    [DataRow(filter, false)]
    [DataRow(projection, true)]
    [DataRow(projection, false)]
    [DataRow(lookup, true)]
    [DataRow(lookup, false)]
    [DataRow(dictionary, true)]
    [DataRow(dictionary, false)]
    public void AChangeReadBeforeItIsAnnouncedIsTakenOnce(string kind, bool isAnnouncedAsItIsRead)
    {
        var reports = new List<string>();
        var observer = Observer(false, reports);
        var elements = Elements(5);
        var list = new ObservableRangeCollection<Element>(elements);
        var added = new Element("f", 21);
        using var held = new ManualResetEventSlim();
        using var announces = new ManualResetEventSlim();
        Func<Element, string> name = element =>
        {
            if (ReferenceEquals(element, added))
            {
                held.Set();
                announces.Wait(bound);
            }
            return element.Name;
        };
        using (var root = observer.ObserveReadOnlyList(list))
        using (var source = root.ObserveOrderBy(element => element.Name))
        using (var told = source.ObserveSelect(element => name(element)))
        {
            Task? adding = null;
            var isAnnounced = false;
            var isHeld = false;
            void announce()
            {
                announces.Set();
                isAnnounced = adding!.Wait(bound);
            }
            var ended = OnNextRead(elements[2], () =>
            {
                list.Reset(elements);
                adding = Begin(() => list.Add(added));
                isHeld = held.Wait(bound);
                if (isAnnouncedAsItIsRead)
                    added.OnNextRead(announce);
            });
            var (query, shown) = Build(kind, source);
            Assert.IsTrue(ended(), "the thread waited for the build");
            Assert.IsTrue(isHeld, "the source never held the change");
            if (!isAnnouncedAsItIsRead)
                announce();
            Assert.IsTrue(isAnnounced, "the change was not announced");
            Assert.AreEqual(Makes(kind, list), shown());
            list.Add(new("later", 30));
            list.RemoveAt(0);
            Assert.AreEqual(Makes(kind, list.OrderBy(element => element.Name, StringComparer.Ordinal)), shown());
            query.Dispose();
        }
        Assert.AreEqual("", string.Join(";", reports));
    }

    /// <summary>
    /// A source which announces without holding itself, as one observing its elements itself does, may do so just as a query it is being taken up by ends that: the change is then delivered to the query rather than kept where nothing would take it
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [Timeout(60000)]
    [DataRow(filter)]
    [DataRow(projection)]
    [DataRow(lookup)]
    [DataRow(dictionary)]
    public void AChangeAnnouncedAsABuildEndsIsTaken(string kind)
    {
        var reports = new List<string>();
        var observer = Observer(true, reports);
        var elements = Elements(5);
        using var hears = new ManualResetEventSlim();
        using var built = new ManualResetEventSlim();
        var changer = 0;
        var waitedForTheBuild = false;
        hearing.SetValue(null, (Action<object>)(eventArguments =>
        {
            if (eventArguments is NotifyCollectionChangedEventArgs && Environment.CurrentManagedThreadId == Volatile.Read(ref changer))
            {
                hears.Set();
                waitedForTheBuild = built.Wait(bound);
            }
        }));
        try
        {
            using (var root = observer.ObserveReadOnlyList(new ObservableCollection<Element>(elements)))
            using (var source = root.ObserveSelect(element => element.Value))
            {
                Task? changing = null;
                var isHeard = false;
                Func<int, int> read = value =>
                {
                    if (value == 2 && changing is null)
                    {
                        changing = Begin(() =>
                        {
                            Volatile.Write(ref changer, Environment.CurrentManagedThreadId);
                            elements[0].Change(20);
                        });
                        isHeard = hears.Wait(bound);
                    }
                    return value;
                };
                (IDisposable Query, Func<IEnumerable<int>> Held) make()
                {
                    switch (kind)
                    {
                        case filter:
                            var where = source.ObserveWhere(value => read(value) >= 0);
                            return (where, () => where);
                        case projection:
                            var select = source.ObserveSelect(value => read(value));
                            return (select, () => select);
                        case lookup:
                            var toLookup = source.ObserveToLookup(value => read(value));
                            return (toLookup, () => toLookup.Keys.Where(key => toLookup.TryGetValue(key, out var grouping) && grouping.Count > 0));
                        default:
                            var toDictionary = source.ObserveToDictionary(value => read(value), value => value);
                            return (toDictionary, () => toDictionary.Keys);
                    }
                }
                var (query, held) = make();
                built.Set();
                Assert.IsTrue(isHeard, "the source announced nothing as the query was built");
                Assert.IsTrue(changing!.Wait(bound), "the change never ended");
                Assert.IsTrue(waitedForTheBuild, "the change was delivered before the build ended");
                Assert.AreEqual("1,2,3,4,20", string.Join(",", held().OrderBy(value => value)));
                query.Dispose();
            }
        }
        finally
        {
            hearing.SetValue(null, null);
        }
        Assert.AreEqual("", string.Join(";", reports));
    }

    /// <summary>
    /// A synchronized query changes while a concatenation reading through to it is held, so that a query over the concatenation taking a reset announced as it was built reads the concatenation whole before it evaluates any of it
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow(filter)]
    [DataRow(projection)]
    [DataRow(lookup)]
    [DataRow(dictionary)]
    public void WhatASourceReadsThroughToChangesAsAResetOfItIsTaken(string kind)
    {
        var reports = new List<string>();
        var observer = Observer(false, reports);
        var first = Elements(2);
        var list = new ObservableRangeCollection<Element>([new("a", 10)]);
        var replacing = new Element("b", 11);
        var added = new Element("d", 14);
        using var isAdded = new ManualResetEventSlim();
        Func<Element, string> name = element =>
        {
            if (ReferenceEquals(element, added))
                isAdded.Set();
            return element.Name;
        };
        using (var root = observer.ObserveReadOnlyList(list))
        using (var synchronized = root.ObserveUsingSyncRoot(new object()))
        using (var told = synchronized.ObserveSelect(element => name(element)))
        using (var before = observer.ObserveReadOnlyList(first))
        using (var source = before.ObserveConcat(synchronized))
        {
            Task? adding = null;
            var wasAdded = false;
            var ended = OnNextRead(first[1], () =>
            {
                replacing.OnNextRead(() =>
                {
                    adding = Begin(() => list.Add(added));
                    wasAdded = isAdded.Wait(bound);
                });
                list.Reset([replacing, new("c", 12)]);
            });
            var (query, held) = Build(kind, source);
            Assert.IsTrue(ended(), "the thread waited for the build");
            Assert.IsTrue(wasAdded, "nothing was added as the reset was taken");
            Assert.IsTrue(adding!.Wait(bound), "the change never ended");
            Assert.AreEqual(Makes(kind, first.Concat(list)), held());
            query.Dispose();
        }
        Assert.AreEqual("", string.Join(";", reports));
    }

    /// <summary>
    /// Every element adds another as it is read, and each of those one more, after which no more are added
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    public void ABuildWhichManyElementsChangeAFewTimesEachIsNotTakenForOneWithoutEnd()
    {
        const int count = 70000;
        var source = new ObservableCollection<Multiplying>();
        for (var i = 0; i < count; ++i)
            source.Add(new(source, 2));
        using var sourceQuery = Observer(false, []).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(element => element.Value);
        Assert.HasCount(3 * count, source, "the elements did not add what this row has them add");
        Assert.HasCount(3 * count, query);
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(false)]
    [DataRow(true)]
    public void AnArrayRentedForAFirstReadWhichThrowsIsGivenBack(bool isReadByIndex)
    {
        const int count = 8;
        var list = new ThrowingList(count);
        var observer = Observer(isReadByIndex, []);
        using var read = observer.ObserveReadOnlyList(list);
        using var none = observer.ObserveReadOnlyList(Array.Empty<Rented>());
        using var source = isReadByIndex ? observer.ObserveReadOnlyList(list) : read.ObserveConcat(none);
        var rented = System.Buffers.ArrayPool<Rented>.Shared.Rent(count);
        System.Buffers.ArrayPool<Rented>.Shared.Return(rented);
        list.Throws = true;
        var threw = false;
        try
        {
            source.ObserveWhere(element => element != null).Dispose();
        }
        catch (NotSupportedException)
        {
            threw = true;
        }
        Assert.IsTrue(threw, "the list never threw");
        var rentedAgain = System.Buffers.ArrayPool<Rented>.Shared.Rent(count);
        System.Buffers.ArrayPool<Rented>.Shared.Return(rentedAgain);
        Assert.AreSame(rented, rentedAgain);
    }
}
