namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A concatenation, which keeps no elements of its own, shows what its operands hold, and whatever is built over it or follows what it announces comes to hold the same, whatever becomes of a change of one of them
/// </summary>
[TestClass]
public class ConcatenationContents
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

    /// <summary>
    /// A thread interrupted as it waits for another to finish building over the concatenation may leave without its change; the next change, though it would fit without that one, finds it missing and has the concatenation and what is over it whole again
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void TheChangeAfterAnInterruptedOneFindsItMissing(bool changesFirst, bool direct)
    {
        var observer = Observer(direct);
        var contents = new ObservableRangeCollection<int>([1, 2, 3]);
        using var changing = observer.ObserveReadOnlyList(contents);
        using var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([7, 8]));
        using var concatenated = changesFirst ? changing.ObserveConcat(other) : other.ObserveConcat(changing);
        using var over = concatenated.ObserveWhere(item => item > 0);
        using var entered = new ManualResetEventSlim();
        using var released = new ManualResetEventSlim();
        int held(int item)
        {
            entered.Set();
            released.Wait(10000);
            return item;
        }
        Func<int, int> hold = held;
        var building = new Thread(() =>
        {
            using var built = concatenated.ObserveSelect(item => hold(item));
        })
        { IsBackground = true };
        building.Start();
        Assert.IsTrue(entered.Wait(10000), "nothing was built");
        var interrupted = new Thread(() =>
        {
            try
            {
                contents.Add(9);
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException)
            {
            }
        })
        { IsBackground = true };
        interrupted.Start();
        Assert.IsTrue(SpinWait.SpinUntil(() => (interrupted.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, 10000), "the change never waited");
        interrupted.Interrupt();
        Thread.Sleep(50);
        released.Set();
        Assert.IsTrue(building.Join(10000));
        Assert.IsTrue(interrupted.Join(10000));
        contents.Insert(0, 10);
        var expected = changesFirst ? "10,1,2,3,9,7,8" : "7,8,10,1,2,3,9";
        Assert.AreEqual(expected, Show(concatenated));
        Assert.AreEqual(expected, Show(over));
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

    static void Mirror(List<int> mirror, NotifyCollectionChangedEventArgs e, IEnumerable<int> contents)
    {
        if (e.Action is NotifyCollectionChangedAction.Reset)
        {
            mirror.Clear();
            foreach (var item in contents)
                mirror.Add(item);
            return;
        }
        if (e.OldItems is { } oldItems)
        {
            Assert.AreEqual(Show(oldItems), Show(mirror.GetRange(e.OldStartingIndex, oldItems.Count)), "what is announced as having been held was not");
            mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
        }
        if (e.NewItems is { } newItems)
            mirror.InsertRange(e.NewStartingIndex, newItems.Cast<int>());
    }

    /// <remarks>
    /// A replacement of two elements by one is made in two steps, between which no handler is to change the collection, as it would then describe the second as it stood before
    /// </remarks>
    static void Change(Random random, ObservableRangeCollection<int> contents, ref int next, ref int nested)
    {
        var count = contents.Count;
        switch (random.Next(count < 3 ? 2 : 7))
        {
            case 0:
                contents.Insert(random.Next(count + 1), next++);
                break;
            case 1:
                contents.InsertRange(random.Next(count + 1), [next++, next++, next++]);
                break;
            case 2:
                contents.RemoveAt(random.Next(count));
                break;
            case 3:
                contents.RemoveRange(random.Next(count - 1), 2);
                break;
            case 4:
                contents.Move(random.Next(count), random.Next(count));
                break;
            case 5:
                ++nested;
                contents.ReplaceRange(random.Next(count - 1), 2, [next++]);
                --nested;
                break;
            default:
                if (count > 12)
                    contents.Reset([next++, next++, next++, next++]);
                else
                    contents[random.Next(count)] = next++;
                break;
        }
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

    /// <summary>
    /// Two threads each change a source as others build queries over trees of concatenations of both, and handlers of each source's changes change it again and build more, though none over the other source, whose lock its own thread may hold as it waits for this one; at rest, each holds what its sources do, and each announcement followed it there
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(300000)]
    public void TreesOfConcatenationsHoldWhatTheirSourcesDoAsThreadsChangeThemAndBuild(bool direct)
    {
        for (var seed = 0; seed < 200; ++seed)
        {
            var observer = ElementObservation.Observer(direct);
            var reports = new ConcurrentQueue<Exception>();
            observer.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                reports.Enqueue(e.Exception);
            };
            var sources = new[] { new ObservableRangeCollection<int>([1, 2, 3, 4, 5]), new ObservableRangeCollection<int>([1001, 1002, 1003]) };
            var roots = sources.Select(source => observer.ObserveReadOnlyList(source)).ToArray();
            var filters = roots.Select(root => root.ObserveWhere(item => item % 3 != 0)).ToArray();
            var leaves = new (IObservableCollectionQuery<int> Query, Func<IEnumerable<int>> Expected)[]
            {
                (roots[0], () => sources[0]),
                (roots[1], () => sources[1]),
                (filters[0], () => sources[0].Where(item => item % 3 != 0)),
                (filters[1], () => sources[1].Where(item => item % 3 != 0)),
                (filters[0].ObserveSkip(1), () => sources[0].Where(item => item % 3 != 0).Skip(1)),
                (roots[1].ObservePrepend(-2), () => sources[1].Prepend(-2))
            };
            var random = new Random(seed);
            var trees = Enumerable.Range(0, 3).Select(i => Tree(random, i, leaves)).ToArray();
            var mirrors = new List<(IObservableCollectionQuery<int> Query, List<int> Contents)>();
            foreach (var (query, _) in trees)
            {
                var mirror = new List<int>(query);
                query.CollectionChanged += (_, e) => Mirror(mirror, e, query);
                mirrors.Add((query, mirror));
            }
            var built = new ConcurrentQueue<(IObservableCollectionQuery<int> Query, Func<IEnumerable<int>> Expected)>();
            void build(Random random, int kinds)
            {
                var (query, expected) = trees[random.Next(trees.Length)];
                var (other, otherExpected) = leaves[random.Next(leaves.Length)];
                built.Enqueue(random.Next(kinds) switch
                {
                    0 => (query.ObserveWhere(item => item % 7 != 0), () => expected().Where(item => item % 7 != 0)),
                    1 => (query.ObserveSelect(item => item + 1), () => expected().Select(item => item + 1)),
                    2 => (query.ObserveConcat(other), () => expected().Concat(otherExpected())),
                    _ => (other.ObserveConcat(query).ObserveSkip(2), () => otherExpected().Concat(expected()).Skip(2))
                });
            }
            var threads = new List<Thread>();
            var thrown = new ConcurrentQueue<Exception>();
            void start(Action act)
            {
                var thread = new Thread(() =>
                {
                    try
                    {
                        act();
                    }
                    catch (Exception ex)
                    {
                        thrown.Enqueue(ex);
                    }
                })
                { IsBackground = true };
                threads.Add(thread);
                thread.Start();
            }
            using var together = new Barrier(3);
            for (var i = 0; i < sources.Length; ++i)
            {
                var source = sources[i];
                var changing = new Random(seed * 10 + i);
                var next = 1000 * i + 100;
                var nested = 0;
                filters[i].CollectionChanged += (_, _) =>
                {
                    if (nested > 0 || changing.Next(4) != 0)
                        return;
                    ++nested;
                    Change(changing, source, ref next, ref nested);
                    --nested;
                };
                roots[i].CollectionChanged += (_, _) =>
                {
                    if (changing.Next(8) == 0)
                        build(changing, 2);
                };
                start(() =>
                {
                    together.SignalAndWait();
                    for (var change = 0; change < 60; ++change)
                        Change(changing, source, ref next, ref nested);
                });
            }
            start(() =>
            {
                var building = new Random(seed * 10 + 5);
                together.SignalAndWait();
                for (var i = 0; i < 25; ++i)
                    build(building, 4);
            });
            foreach (var thread in threads)
                Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(60)), $"seed {seed}: a thread never ended");
            Assert.AreEqual(0, thrown.Count, $"seed {seed}: {thrown.FirstOrDefault()}");
            Assert.AreEqual(0, reports.Count, $"seed {seed}: {reports.FirstOrDefault()}");
            foreach (var (query, expected) in trees.Concat(built))
                Assert.AreEqual(Show(expected()), Show(query), $"seed {seed}: {query}");
            foreach (var (query, mirror) in mirrors)
                Assert.AreEqual(Show(query), Show(mirror), $"seed {seed}: what {query} announced");
            foreach (var (query, _) in built)
                query.Dispose();
        }
    }
}
