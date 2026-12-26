namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ConcatenationContents
{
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
    /// Two threads each change a source as others build queries over trees of concatenations of both, and handlers of each source's changes change it again and build more, though none over the other source, whose lock its own thread may hold as it waits for this one; at rest, each holds what its sources do, and each announcement followed it there
    /// </summary>
    [Soak]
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
