namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class WhoeverHoldsAValueDisposesOfIt
{
    readonly Dictionary<int, Counted> known = [];
    readonly List<Counted> all = [];
    IDisposable? ending;

    [return: DisposeWhenDiscarded]
    Counted Of(int key)
    {
        if (!known.TryGetValue(key, out var counted) || counted.HasEnded)
            all.Add(known[key] = counted = new());
        ++counted.HandedOut;
        return counted;
    }

    [TestMethod]
    public void OnceForEachTimeItWasHandedOut()
    {
        var runners = new ObservableCollection<Runner> { new("one", 1), new("two", 1), new("three", 1) };
        using var those = new CollectionObserver().ObserveReadOnlyList(runners);
        using var made = those.ObserveSelect(runner => Of(runner.Minutes));
        Assert.AreEqual((3, 0), (all[0].HandedOut, all[0].Disposed));
        for (var gone = 1; gone <= 3; ++gone)
        {
            runners.RemoveAt(0);
            Assert.AreEqual((gone, gone == 3), (all[0].Disposed, all[0].HasEnded));
        }
        Assert.AreEqual(1, all.Count);
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AlsoByTwoQueries()
    {
        using var those = new CollectionObserver().ObserveReadOnlyList<Runner>([new("one", 1), new("two", 1), new("three", 1)]);
        var one = those.ObserveSelect(runner => Of(runner.Minutes));
        var other = those.ObserveWhere(runner => runner.Minutes > 0).ObserveSelect(runner => Of(runner.Minutes));
        one.Dispose();
        Assert.AreEqual((6, 3, false), (all[0].HandedOut, all[0].Disposed, all[0].HasEnded));
        other.Dispose();
        Assert.AreEqual((1, 6, true), (all.Count, all[0].Disposed, all[0].HasEnded));
    }

    [TestMethod]
    public void WhereItIsReplacedOnceTheNewOneWasTold()
    {
        var runner = new Runner("one", 1);
        using var those = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]);
        using var made = those.ObserveSelect(runner => Of(runner.Minutes));
        var told = -1;
        made.CollectionChanged += (_, _) => told = all[0].Disposed;
        runner.Minutes = 2;
        Assert.AreEqual((0, 1, 0), (told, all[0].Disposed, all[1].Disposed));
        Assert.AreSame(all[1], made[0]);
    }

    [return: DisposeWhenDiscarded]
    Counted OfAny(int key) =>
        Of(key % 1);

    [TestMethod]
    public void AlsoWhereThePlaceIsHandedTheSameOneAgain()
    {
        var runner = new Runner("one", 1);
        var told = 0;
        using (var made = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => OfAny(runner.Minutes)))
        {
            made.CollectionChanged += (_, _) => ++told;
            for (var again = 1; again <= 2; ++again)
            {
                ++runner.Minutes;
                Assert.AreEqual((again + 1, again, false, 0), (all.Single().HandedOut, all[0].Disposed, all[0].HasEnded, told));
            }
        }
        Assert.AreEqual((3, true), (all[0].Disposed, all[0].HasEnded));
    }

    [TestMethod]
    public void AlsoIfItsElementLeftMeanwhile()
    {
        var runners = new ObservableCollection<Runner> { new("one", 1), new("two", 1) };
        using var made = new CollectionObserver().ObserveReadOnlyList(runners).ObserveSelect(runner => OfOneWhoLeaves(runners, runner.Minutes));
        runners[0].Minutes = 2;
        Assert.AreEqual((1, 1), (runners.Count, made.Count));
        Assert.AreEqual(1, all.Sum(counted => counted.HandedOut - counted.Disposed));
    }

    [return: DisposeWhenDiscarded]
    Counted OfOneWhoLeaves(ObservableCollection<Runner> runners, int key)
    {
        if (key == 2 && runners.Count == 2)
            runners.RemoveAt(0);
        return Of(key);
    }

    [TestMethod]
    public void AlsoIfItsQueryIsDisposedOfMeanwhile()
    {
        var runner = new Runner("one", 1);
        var made = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => OfOneWhichEnds(runner.Minutes));
        ending = made;
        runner.Minutes = 2;
        Assert.AreEqual((2, 2), (all.Sum(counted => counted.HandedOut), all.Sum(counted => counted.Disposed)));
    }

    [return: DisposeWhenDiscarded]
    Counted OfOneWhichEnds(int key)
    {
        if (key == 2)
            ending?.Dispose();
        return Of(key);
    }

    [TestMethod]
    public void AlsoIfTheLambdaThrowsAfterwards()
    {
        var runner = new Runner("one", 1);
        using (var made = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => ThrowsAtTwo(Of(runner.Minutes), runner.Minutes)))
        {
            runner.Minutes = 2;
            runner.Minutes = 3;
            Assert.AreSame(all[^1], made[0]);
            Assert.AreEqual(1, all.Sum(counted => counted.HandedOut - counted.Disposed));
        }
        Assert.AreEqual(0, all.Sum(counted => counted.HandedOut - counted.Disposed));
    }

    static Counted ThrowsAtTwo(Counted counted, int number) =>
        number == 2 ? throw new InvalidOperationException() : counted;

    [return: DisposeWhenDiscarded]
    static IObservableCollectionQuery<int> Above(IObservableCollectionQuery<int> numbers, int limit) =>
        numbers.ObserveWhere(number => number > 1);

    [TestMethod]
    public void AQueryWhichEqualOnesShareIsHeldByEachWhoAskedForIt()
    {
        var observer = new CollectionObserver();
        using var numbers = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2, 3 });
        var runners = new ObservableCollection<Runner> { new("one", 1), new("two", 2) };
        using var those = observer.ObserveReadOnlyList(runners);
        var held = observer.QueriesHeld;
        var made = those.ObserveSelect(runner => Above(numbers, runner.Minutes));
        var (first, second) = (made[0], made[1]);
        Assert.AreNotSame(first, second);
        runners.RemoveAt(0);
        Assert.AreEqual((true, false, 2), (first.IsDisposed, second.IsDisposed, second.Count));
        made.Dispose();
        Assert.AreEqual((true, held), (second.IsDisposed, observer.QueriesHeld));
    }

    sealed class Counted :
        IDisposable
    {
        internal int Disposed;

        internal int HandedOut;

        internal bool HasEnded =>
            Disposed == HandedOut;

        public void Dispose() =>
            ++Disposed;
    }
}
