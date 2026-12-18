namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose predicate reads a value it shares, given changes of that value on one thread and of its elements on others while elements come and go and handlers change elements and throw, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class SoakWhereSharedComeAndGo
{
    public sealed class Shared :
        PropertyChangeNotifier
    {
        int offset;

        public int Offset
        {
            get => offset;
            set => SetBackedProperty(ref offset, in value);
        }
    }

    sealed class HandlerException :
        Exception
    {
    }

    static bool reentering;
    [ThreadStatic]
    static int role;

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFilterHoldsWhatItsElementsDoOnceQuietAfterElementsComeAndGoAsWhatItsPredicateSharesAndItsElementsChangeAndHandlersThrow(bool observesElementsDirectly) =>
        Run(observesElementsDirectly);

    static void Run(bool observesElementsDirectly)
    {
        var pool = new ConstructionDuringChange.Ranked[64];
        for (var i = 0; i < pool.Length; ++i)
            pool[i] = new();
        var shared = new Shared();
        var source = new ObservableRangeCollection<ConstructionDuringChange.Ranked>();
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(ranked => (ranked.Rank + shared.Offset) % 2 == 0);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        using (query)
        {
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            void handler(object? sender, NotifyCollectionChangedEventArgs e)
            {
                var random = Random.Shared;
                if (!reentering && random.Next(4) == 0)
                {
                    reentering = true;
                    try
                    {
                        pool[random.Next(pool.Length)].Rank = random.Next(1000);
                    }
                    finally
                    {
                        reentering = false;
                    }
                }
                if (random.Next(8) == 0)
                    throw onPurpose.Keep(new HandlerException());
            }
            static void attempt(Action action)
            {
                try
                {
                    action();
                }
                catch (HandlerException)
                {
                }
            }
            query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(handler);
            var coming = new Random(300);
            var sharedChanges = 0;
            var roles = 0;
            var wrong = ElementObservationUnderChange.Wrong(3, random =>
            {
                if (role == 0)
                    role = Interlocked.Increment(ref roles);
                if (role == 1)
                {
                    attempt(() => shared.Offset = random.Next(1000));
                    Interlocked.Increment(ref sharedChanges);
                }
                else
                    attempt(() => pool[random.Next(pool.Length)].Rank = random.Next(1000));
            }, () =>
            {
                for (var i = 0; i < 16; ++i)
                    attempt(() =>
                    {
                        if (source.Count > 48 || source.Count > 0 && coming.Next(3) == 0)
                            source.RemoveAt(coming.Next(source.Count));
                        else
                            source.Add(pool[coming.Next(pool.Length)]);
                    });
            }, () => query.SequenceEqual(source.Where(ranked => (ranked.Rank + shared.Offset) % 2 == 0)));
            query.CollectionChanged -= handler;
            Assert.IsTrue(sharedChanges > 0, "no thread changed what the predicate shares");
            Assert.AreEqual(0, wrong, "a query did not hold what its elements held once nothing was changing, elements having come and gone while one thread changed what the predicate shares, other threads changed elements, and handlers changed them and threw");
        }
    }
}
