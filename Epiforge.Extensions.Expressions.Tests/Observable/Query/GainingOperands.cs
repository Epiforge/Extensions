namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An evaluation which enters an operand the evaluation before it did not is made again, and where that one enters yet another every operand is heeded for the one after it, so that a source entering a different operand at every read is evaluated a few times and settles rather than being evaluated for as long as it keeps changing its mind
/// </summary>
[TestClass]
public class GainingOperands
{
    /// <summary>
    /// An element which, once told to alternate, answers <see cref="Flip"/> false and true by turns for as many reads as it was told, entering the other operand of a conditional at each read, and true after that
    /// </summary>
    public sealed class Flipper(int a, int b) :
        INotifyPropertyChanged
    {
        int alternations;
        int reads;

        public int A =>
            a;

        public int B =>
            b;

        public bool Flip
        {
            get
            {
                if (Interlocked.Decrement(ref alternations) < 0)
                {
                    Interlocked.Exchange(ref alternations, 0);
                    return true;
                }
                return Interlocked.Increment(ref reads) % 2 == 0;
            }
        }

        public int Reads =>
            Volatile.Read(ref reads);

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Alternate(int times)
        {
            Volatile.Write(ref reads, 0);
            Volatile.Write(ref alternations, times);
        }

        public void Touch() =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flip)));
    }

    const int alternations = 40;
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static void TouchElsewhere(Flipper flipper)
    {
        var touching = Task.Factory.StartNew(flipper.Touch, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(touching.Wait(patience), "the change never finished");
    }

    [TestMethod]
    public void AnObservationOfASourceEnteringAnotherOperandAtEveryReadSettlesAfterAFewEvaluations()
    {
        var flipper = new Flipper(2, 0);
        var observer = ExpressionObserverHelpers.Create(true);
        using var observation = observer.Observe(f => f.Flip ? f.A : f.B, flipper);
        Assert.AreEqual(2, observation.Evaluation.Result);
        flipper.Alternate(alternations);
        TouchElsewhere(flipper);
        Assert.IsTrue(flipper.Reads <= 4, $"the observation was evaluated {flipper.Reads} times for one change; every operand was not heeded after the second gain");
        Assert.AreEqual((null, 0), observation.Evaluation, "the observation does not hold what its last evaluation read");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryOfAnElementEnteringAnotherOperandAtEveryReadSettlesAfterAFewEvaluations(string kind)
    {
        var flipper = new Flipper(2, 0);
        var other = new Flipper(1, 1);
        var source = new ObservableRangeCollection<Flipper>(new[] { flipper, other });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(f => (f.Flip ? f.A : f.B) > 0),
            "select" => (IDisposable)sourceQuery.ObserveSelect(f => f.Flip ? f.A : f.B),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(f => (IComparable)(f.Flip ? f.A : f.B))
        };
        string held() =>
            kind switch
            {
                "where" => string.Join(",", ((IEnumerable<Flipper>)query).Select(f => ReferenceEquals(f, flipper) ? "flipper" : "other")),
                "select" => string.Join(",", (IEnumerable<int>)query),
                _ => string.Join(",", ((IEnumerable<Flipper>)query).Select(f => ReferenceEquals(f, flipper) ? "flipper" : "other"))
            };
        Assert.AreEqual(kind switch { "where" => "flipper,other", "select" => "2,1", _ => "other,flipper" }, held());
        flipper.Alternate(alternations);
        TouchElsewhere(flipper);
        Assert.IsTrue(flipper.Reads <= 4, $"the element was evaluated {flipper.Reads} times for one change; every operand was not heeded after the second gain");
        Assert.AreEqual(kind switch { "where" => "other", "select" => "0,1", _ => "flipper,other" }, held(), "the query does not hold what the last evaluation of the element read");
    }
}
