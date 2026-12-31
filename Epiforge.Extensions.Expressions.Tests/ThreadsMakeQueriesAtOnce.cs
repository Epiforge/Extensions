namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ThreadsMakeQueriesAtOnce
{
    /// <summary>
    /// Runs two makings at once, each of which goes on only once the other has begun
    /// </summary>
    static IObservableCollectionQuery<T>[] Together<T>(Func<Action, IObservableCollectionQuery<T>> make)
    {
        using var met = new Barrier(2);
        var makings = Enumerable.Range(0, 2).Select(_ => Task.Factory.StartNew(() =>
        {
            var hasMet = false;
            return make(() =>
            {
                if (hasMet)
                    return;
                hasMet = true;
                Assert.IsTrue(met.SignalAndWait(TimeSpan.FromSeconds(10)), "one kept the other waiting");
            });
        }, TaskCreationOptions.LongRunning)).ToArray();
        Task.WaitAll(makings);
        return Array.ConvertAll(makings, making => making.Result);
    }

    [TestMethod]
    public void AndTheirGettersWaitForEachOther()
    {
        var race = new Race(50, 70, 40);
        var made = Together(meet => race.All.ObserveWhere(runner => Met(meet) && runner.Minutes < 60));
        Assert.IsTrue(made.All(query => query.OperationFault is null));
        race.Runners.Add(new("late", 45));
        race.Runners[0].Minutes = 65;
        foreach (var query in made)
        {
            CollectionAssert.AreEqual(race.Fast.ToList(), query.ToList());
            query.Dispose();
        }
        race.AssertIsRight();
    }

    [TestMethod]
    public void AndTheirListWaitsForBothToReadIt()
    {
        var list = new Shared { new("a", 1), new("b", 2) };
        var observer = new CollectionObserver(
#if RELEASED_EXPRESSIONS
            new ExpressionObserver()
#endif
        );
        var made = Together(meet =>
        {
            Shared.Meet.Value = meet;
            return observer.ObserveReadOnlyList(list);
        });
        Assert.AreEqual(1, list.Handlers);
        using (observer.ObserveReadOnlyList(list))
            Assert.AreEqual(1, list.Handlers);
        list.Add(new("c", 3));
        foreach (var query in made)
            CollectionAssert.AreEqual(list.ToList(), query.ToList());
        made[0].Dispose();
        Assert.AreEqual(1, list.Handlers);
        made[1].Dispose();
        Assert.AreEqual(0, list.Handlers);
    }

    [TestMethod]
    public void AlsoWhereTheyTakeItForDifferentTypes()
    {
        var list = new Shared { new("a", 1), new("b", 2) };
        var observer = new CollectionObserver();
        var asked = 0;
        var made = Together<object>(meet =>
        {
            Shared.Meet.Value = meet;
            if (Interlocked.Increment(ref asked) == 1)
                return observer.ObserveReadOnlyList<object>(list);
            using var own = observer.ObserveReadOnlyList(list);
            return own.ObserveCast<object>();
        });
        Assert.AreEqual(1, list.Handlers);
        list.Add(new("c", 3));
        foreach (var query in made)
        {
            CollectionAssert.AreEqual(list.ToArray(), query.ToArray());
            query.Dispose();
        }
        Assert.AreEqual(0, list.Handlers);
    }

    static bool Met(Action meet)
    {
        meet();
        return true;
    }

    sealed class Shared :
        ObservableCollection<Runner>,
        IEnumerable<Runner>
    {
        int handlers;

        public static ThreadLocal<Action?> Meet { get; } = new();

        public int Handlers =>
            handlers;

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                Interlocked.Increment(ref handlers);
                base.CollectionChanged += value;
            }
            remove
            {
                Interlocked.Decrement(ref handlers);
                base.CollectionChanged -= value;
            }
        }

        IEnumerator<Runner> IEnumerable<Runner>.GetEnumerator()
        {
            Meet.Value?.Invoke();
            return GetEnumerator();
        }
    }

    /// <summary>
    /// Has something happen while a lambda is read
    /// </summary>
    sealed class Interruption(Expression body, Action what) :
        Expression
    {
        public override bool CanReduce =>
            true;

        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            body.Type;

        public override Expression Reduce()
        {
            what();
            return body;
        }
    }

    static IObservableCollectionQuery<int> Interrupted(IObservableCollectionQuery<Runner> all, Action what)
    {
        var runner = Expression.Parameter(typeof(Runner));
        return all.ObserveSelect(Expression.Lambda<Func<Runner, int>>(new Interruption(Expression.Property(runner, nameof(Runner.Minutes)), what), runner));
    }

    [TestMethod]
    public void ButNotOverAHandleWhichIsDisposedOfMeanwhile()
    {
        var runners = new ObservableCollection<Runner> { new("a", 1) };
        var observer = new CollectionObserver();
        var (one, other) = (observer.ObserveReadOnlyList(runners), observer.ObserveReadOnlyList(runners));
        var minutes = Interrupted(one, other.Dispose);
        runners.Add(new("b", 2));
        Assert.AreEqual(2, minutes.Count);
        minutes.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => Interrupted(one, one.Dispose));
        Assert.AreEqual(0, observer.QueriesHeld);
        using var again = observer.ObserveReadOnlyList(runners);
        Assert.AreEqual(2, again.Count);
    }
}
