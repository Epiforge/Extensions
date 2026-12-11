namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A projection whose building takes a change an element announced while the source was being observed holds on to nothing once that throws
/// </summary>
[TestClass]
public class ProjectionBuiltAmidChange
{
    /// <summary>
    /// A result whose comparison can be had to throw once
    /// </summary>
    public sealed class Touchy(int value) :
        IEquatable<Touchy>
    {
        static int armed;

        public int Value { get; } = value;

        /// <summary>
        /// Has the next comparison of any two results throw <see cref="TouchyException"/>
        /// </summary>
        public static void ArmOnce() =>
            Volatile.Write(ref armed, 1);

        public static void Disarm() =>
            Volatile.Write(ref armed, 0);

        public bool Equals(Touchy? other)
        {
            if (Interlocked.Exchange(ref armed, 0) != 0)
                throw new TouchyException();
            return other is not null && other.Value == Value;
        }

        public override bool Equals(object? obj) =>
            Equals(obj as Touchy);

        public override int GetHashCode() =>
            Value;
    }

    public sealed class TouchyException :
        Exception
    {
        public TouchyException() :
            base("comparing these results throws")
        {
        }
    }

    /// <summary>
    /// A projection building an observation of each element, whose building takes a change one element's getter made of another element already observed and finds that comparing what it held with what that element evaluates to now throws, either is built holding what its source does, or throws and holds no handler on any element
    /// </summary>
    [TestMethod]
    public void AProjectionWhoseBuildingThrowsTakingAChangeAnElementMadeAsItWasObservedHoldsOnToNothing()
    {
        var changed = new QueryConstructionPastThrows.Fragile(5);
        var changing = new QueryConstructionPastThrows.Fragile(3);
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { changed, changing });
        var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var tookTheChange = false;
        changing.OnNextRead(() =>
        {
            changed.Rank = 4;
            Touchy.ArmOnce();
            tookTheChange = true;
        });
        IObservableCollectionQuery<Touchy>? query = null;
        Exception? thrown = null;
        try
        {
            try
            {
                query = sourceQuery.ObserveSelect(fragile => new Touchy(fragile.Rank));
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            finally
            {
                Touchy.Disarm();
            }
            Assert.IsTrue(tookTheChange, "the getter which changes another element was never read, so this row does not try what it is for");
            if (query is not null)
                CollectionAssert.AreEqual(source.Select(fragile => fragile.Rank).ToList(), query.Select(touchy => touchy.Value).ToList(), "the projection built does not hold what its source does");
            else
            {
                Assert.IsInstanceOfType<TouchyException>(thrown, $"building the projection threw something other than what comparing its results threw: {thrown?.GetType().Name}: {thrown?.Message}");
                Assert.AreEqual(0, changed.HandlerCount, "the projection whose building threw kept a handler on the element changed as the source was observed");
                Assert.AreEqual(0, changing.HandlerCount, "the projection whose building threw kept a handler on the element whose getter made the change");
            }
        }
        finally
        {
            query?.Dispose();
            sourceQuery.Dispose();
        }
        Assert.AreEqual(0, changed.HandlerCount, "something kept a handler on the element changed as the source was observed, once everything was disposed of");
        Assert.AreEqual(0, changing.HandlerCount, "something kept a handler on the element whose getter made the change, once everything was disposed of");
    }
}
