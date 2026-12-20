namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
public class FirstListeningOnTheConsumersEvent
{
    public sealed class Cell :
        INotifyPropertyChanged
    {
        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnObservationFirstListeningToAnObjectAsAnotherThreadChangesItIsNotStaleAtRest(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var duration = TimeSpan.FromSeconds(55);
        var stale = 0L;
        var rounds = 0L;
        Cell? cell = null;
        var go = 0;
        var done = 0;
        var stop = false;
        var writer = new Thread(() =>
        {
            var seen = 0;
            while (!Volatile.Read(ref stop))
            {
                var now = Volatile.Read(ref go);
                if (now == seen)
                    continue;
                seen = now;
                Volatile.Read(ref cell)!.Value = 1;
                Interlocked.Increment(ref done);
            }
        })
        { IsBackground = true };
        writer.Start();
        var deadline = DateTime.UtcNow + duration;
        try
        {
            while (DateTime.UtcNow < deadline)
            {
                var fresh = new Cell();
                Volatile.Write(ref cell, fresh);
                var before = Volatile.Read(ref done);
                Interlocked.Increment(ref go);
                using var observation = observer.Observe(() => fresh.Value);
                var spun = new SpinWait();
                while (Volatile.Read(ref done) == before)
                    spun.SpinOnce(-1);
                if (observation.Evaluation.Result != 1)
                    ++stale;
                ++rounds;
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            writer.Join(10000);
        }
        Assert.AreEqual(0L, stale, $"{stale} of {rounds} observations, each the first listener on its object, rested at the old value after another thread stored the new one and raised");
    }
}
