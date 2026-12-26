namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;
using static MadeValuesHeldOutOfSight;

/// <summary>
/// A value one query constructed, which a method hands back to another that is to dispose of what the method returns, is disposed of only once neither holds it, and once
/// </summary>
[TestClass]
public partial class MadeValuesHandedBack
{
    static readonly string[] modes = ["direct", "accelerated", "graph"];

    static CollectionObserver Observer(World world, string mode)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Part));
        options.AddMethodReturnValueDisposal(typeof(MadeValuesHandedBack).GetMethod(nameof(Pooled))!);
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) => Reported(world, e);
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) => Reported(world, e);
        return observer;
    }

    public static Made Same(Made value) =>
        value;

    static IObservableCollectionQuery<KeyValuePair<Made, bool>> Over(IObservableCollectionQuery<Part> parts, IObservableCollectionQuery<Made> made, string how) =>
        how is "First" ? parts.ObserveSelect(part => new KeyValuePair<Made, bool>(made.First(), part.Size > 0)) : parts.ObserveSelect(part => new KeyValuePair<Made, bool>(Same(made[0]), part.Size > 0));

    static IEnumerable<object[]> Rows =>
        from mode in modes from how in new[] { "First", "the consumer's" } from isOneObserver in new[] { true, false } from isMakerFirst in new[] { true, false } select new object[] { mode, how, isOneObserver, isMakerFirst };

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void IsDisposedOfOnceNeitherHoldsIt(string mode, string how, bool isOneObserver, bool isMakerFirst)
    {
        var world = new World();
        var observer = Observer(world, mode);
        var source = new ObservableRangeCollection<Part>([new(world, "v", 5)]);
        var made = observer.ObserveReadOnlyList(source).ObserveSelect(part => new Made(part));
        var value = made[0];
        var others = new ObservableRangeCollection<Part>([new(world, "t", 0), new(world, "u", 0)]);
        var query = Over((isOneObserver ? observer : Observer(world, mode)).ObserveReadOnlyList(others), made, how);
        Assert.AreSame(value, query[0].Key);
        others.RemoveAt(0);
        world.AssertHeldTo(value);
        if (isMakerFirst)
        {
            made.Dispose();
            world.AssertHeldTo(value);
            query.Dispose();
        }
        else
        {
            others.Clear();
            world.AssertHeldTo(value);
            source.Clear();
        }
        world.AssertHeldTo();
    }

    static readonly ConditionalWeakTable<World, Made?[]> pools = new();

    /// <summary>
    /// Hands out again the instance handed out before to any part of as even or odd a size, until that instance is disposed of
    /// </summary>
    public static Made Pooled(Part part)
    {
        var pool = pools.GetValue(part.World, _ => new Made?[2]);
        ref var pooled = ref pool[part.Size & 1];
        if (pooled is not { Disposals: 0 })
            pooled = new(part);
        return pooled;
    }

    static (IDisposable Query, Func<IEnumerable<Made>> Held) OverPooled(IObservableCollectionQuery<Part> parts, bool isWithin)
    {
        if (isWithin)
        {
            var pairs = parts.ObserveSelect(part => new KeyValuePair<Made, int>(Pooled(part), part.Size));
            return (pairs, () => pairs.Select(pair => pair.Key));
        }
        var query = parts.ObserveSelect(part => Pooled(part));
        return (query, () => query);
    }

    static IEnumerable<object[]> PooledRows =>
        from mode in modes from isWithin in new[] { false, true } from how in new[] { "Clear", "Reset", "RemoveRange", "Dispose" } select new object[] { mode, isWithin, how };

    /// <summary>
    /// One instance which a method hands out to several elements, all of which let go of it in one change, is disposed of once
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(PooledRows))]
    public void AnInstanceSeveralElementsLetGoOfAtOnceIsDisposedOfOnce(string mode, bool isWithin, string how)
    {
        var world = new World();
        var source = new ObservableRangeCollection<Part>(Enumerable.Range(0, 4).Select(i => new Part(world, $"{i}", 2)));
        var parts = Observer(world, mode).ObserveReadOnlyList(source);
        var (query, held) = OverPooled(parts, isWithin);
        var value = held().First();
        Assert.IsTrue(held().All(one => ReferenceEquals(one, value)));
        source.RemoveAt(0);
        world.AssertHeldTo(value);
        switch (how)
        {
            case "Clear":
                source.Clear();
                break;
            case "Reset":
                source.Reset([]);
                break;
            case "RemoveRange":
                source.RemoveRange(0, 3);
                break;
            default:
                query.Dispose();
                break;
        }
        world.AssertHeldTo();
    }

    static IEnumerable<object[]> PooledAgain =>
        from mode in modes from isWithin in new[] { false, true } select new object[] { mode, isWithin };

    /// <summary>
    /// Elements come, one after another, to an instance which a method hands out to each as what it made for the element is made again, and the instance is disposed of only once the last of them has let go of it, and once
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(PooledAgain))]
    public void AnInstanceElementsComeToAsItIsMadeAgainIsHeldByEach(string mode, bool isWithin)
    {
        var world = new World();
        var source = new ObservableRangeCollection<Part>(Enumerable.Range(0, 3).Select(i => new Part(world, $"{i}", 2)));
        var (query, held) = OverPooled(Observer(world, mode).ObserveReadOnlyList(source), isWithin);
        var even = held().First();
        source[0].Size = 3;
        var odd = held().First();
        Assert.AreNotSame(even, odd);
        world.AssertHeldTo(even, odd);
        source[1].Size = 5;
        source[2].Size = 7;
        Assert.IsTrue(held().All(one => ReferenceEquals(one, odd)));
        world.AssertHeldTo(odd);
        source.RemoveAt(0);
        world.AssertHeldTo(odd);
        source.Clear();
        world.AssertHeldTo();
        query.Dispose();
        world.AssertHeldTo();
    }
}
