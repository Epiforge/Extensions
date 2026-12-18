namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A change another thread hands to a query whose turn is held, at the moment the thread holding it has found nothing left to take and has yet to let it go, is taken before the turn is let go, by that thread or by the one which handed it
/// </summary>
/// <remarks>
/// The moment is forced through the turn's seam, which the thread holding the turn passes once it finds its inbox empty
/// </remarks>
[TestClass]
public class ChangesHandedAsATurnIsLetGo
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    public sealed class Ranked(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get => Volatile.Read(ref rank);
            set
            {
                Volatile.Write(ref rank, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void AChangeHandedAsTheTurnIsLetGoIsTaken()
    {
        var holding = new Ranked(1);
        var handing = new Ranked(1);
        var source = new ObservableRangeCollection<Ranked>([holding, handing]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ranked => ranked.Rank > 5);
        var seam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.QueryTurnSeams")!.GetField("FoundInboxEmpty", BindingFlags.Static | BindingFlags.NonPublic)!;
        var forced = 0;
        Exception? thrown = null;
        seam.SetValue(null, (Action)(() =>
        {
            if (Interlocked.Exchange(ref forced, 1) != 0)
                return;
            var handOver = new Thread(() =>
            {
                try
                {
                    handing.Rank = 9;
                }
                catch (Exception ex)
                {
                    thrown = ex;
                }
            })
            {
                IsBackground = true
            };
            handOver.Start();
            Assert.IsTrue(handOver.Join(patience), "the thread handing its change never returned");
        }));
        try
        {
            holding.Rank = 7;
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.AreEqual(1, forced, "the turn was never found with nothing left to take, so this row does not try what it is for");
        Assert.IsNull(thrown, "the thread handing its change threw");
        CollectionAssert.AreEqual(new[] { holding, handing }, query.ToList(), "the change handed as the turn was let go was not taken");
    }
}
