namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;
using static MadeValuesHeldOutOfSight;

public partial class MadeValuesHandedBack
{
    static IEnumerable<object[]> Modes =>
        modes.Select(mode => new object[] { mode });

    /// <summary>
    /// Several threads, each with an observer of its own, make and let go of values of their own as a method hands each of them, over and over, one value which a query none of them changes holds throughout
    /// </summary>
    [Soak]
    [DynamicData(nameof(Modes))]
    public void IsHeldAsSeveralThreadsAreHandedItAndMakeOthers(string mode)
    {
        var world = new World();
        var source = new ObservableRangeCollection<Part>([new(world, "shared", 5)]);
        var made = Observer(world, mode).ObserveReadOnlyList(source).ObserveSelect(part => new Made(part));
        var value = made[0];
        Action working(int number) =>
            () =>
            {
                var random = new Random(number);
                var observer = Observer(world, mode);
                var parts = new ObservableRangeCollection<Part>();
                var list = observer.ObserveReadOnlyList(parts);
                var own = list.ObserveSelect(part => new Made(part));
                var handed = Over(list, made, "the consumer's");
                for (var i = 0; i < 400; ++i)
                {
                    if (parts.Count < 4 || random.Next(2) == 0)
                        parts.Insert(random.Next(parts.Count + 1), new(world, $"{number}.{i}", i));
                    else if (random.Next(3) == 0)
                        parts[random.Next(parts.Count)].Size = -i;
                    else
                        parts.RemoveAt(random.Next(parts.Count));
                    Use(own, "held by its maker");
                    Use(handed, "held as handed back");
                }
                handed.Dispose();
                own.Dispose();
                list.Dispose();
            };
        foreach (var join in Enumerable.Range(0, 4).Select(number => Begun(working(number))).ToArray())
            join();
        world.AssertHeldTo(value);
        source.Clear();
        world.AssertHeldTo();
        made.Dispose();
    }

    /// <summary>
    /// Several threads count one value as held and as let go of, over and over, as one more holds it throughout, so that none ever finds it held no longer and the last to let go of it does
    /// </summary>
    [Soak]
    public void IsCountedWholeAsSeveralThreadsCountIt()
    {
        var type = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.HeldValues", true)!;
        T counting<T>(string name) where T : Delegate =>
            type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<T>();
        var hold = counting<Func<object?, object?>>("Hold");
        var letGo = counting<Func<object, bool>>("LetGo");
        var isHeldNoLonger = counting<Func<object, bool, bool>>("IsHeldNoLonger");
        var value = new Made(new(new World(), "shared", 5));
        hold(value);
        var lost = 0;
        foreach (var join in Enumerable.Range(0, 4).Select(_ => Begun(() =>
        {
            for (var i = 0; i < 200000; ++i)
            {
                hold(value);
                if (isHeldNoLonger(value, letGo(value)))
                    Interlocked.Increment(ref lost);
            }
        })).ToArray())
            join();
        Assert.AreEqual(0, lost, "the value was found held no longer while it was held");
        Assert.IsTrue(isHeldNoLonger(value, letGo(value)), "the value was found held once nothing held it");
    }
}
