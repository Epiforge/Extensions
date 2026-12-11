#if IS_NET_7_0_OR_GREATER
namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter observing its elements itself lets go of an element's place where the thread evaluating for a change of the element is aborted within the read, so that a later change of the element is still taken
/// </summary>
[TestClass]
public class AbortedEvaluations
{
    /// <summary>
    /// An element whose rank, once armed, is read without end, until the thread reading it is aborted or the element is released
    /// </summary>
    public sealed class Stalled(int rank) :
        INotifyPropertyChanged
    {
        int armed;
        int rank = rank;
        int released;

        public int Rank
        {
            get
            {
                if (Interlocked.Exchange(ref armed, 0) == 1)
                {
                    Reading.Set();
                    while (Volatile.Read(ref released) == 0)
                        Thread.SpinWait(64);
                }
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public ManualResetEventSlim Reading { get; } = new();

        /// <summary>
        /// Has the next read of <see cref="Rank"/> go on until the thread reading it is aborted or the element is released
        /// </summary>
        public void Arm() =>
            Volatile.Write(ref armed, 1);

        /// <summary>
        /// Ends a read which is going on, and has no later read go on
        /// </summary>
        public void Release() =>
            Volatile.Write(ref released, 1);

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A change of an element, made after the thread evaluating for an earlier change of it was aborted within the read, is taken
    /// </summary>
    [TestMethod]
    [Timeout(30000)]
    public void AChangeOfAnElementIsTakenThoughTheThreadEvaluatingForAnEarlierOneWasAborted()
    {
        var element = new Stalled(1);
        var source = new ObservableRangeCollection<Stalled>(new[] { element });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(stalled => stalled.Rank > 3);
        Assert.AreEqual(0, query.Count);
        using var aborting = new CancellationTokenSource();
        Exception? thrown = null;
        var changing = new Thread(() =>
        {
            try
            {
#pragma warning disable SYSLIB0046
                System.Runtime.ControlledExecution.Run(() => element.Rank = 2, aborting.Token);
#pragma warning restore SYSLIB0046
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        })
        {
            IsBackground = true
        };
        element.Arm();
        try
        {
            changing.Start();
            Assert.IsTrue(element.Reading.Wait(patience), "the change was never evaluated");
            aborting.Cancel();
            Assert.IsTrue(changing.Join(patience), "the thread evaluating for the change was never aborted");
            Assert.IsInstanceOfType<OperationCanceledException>(thrown, $"what the aborted change threw was {thrown?.ToString() ?? "nothing"}");
        }
        finally
        {
            element.Release();
        }
        element.Rank = 5;
        Assert.AreEqual(1, query.Count, "a change made after the thread evaluating for the element was aborted was not taken");
    }
}
#endif
