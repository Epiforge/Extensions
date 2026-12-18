namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An evaluation which throws, rather than faulting, keeps the evaluation another thread asked for meanwhile: the observation is evaluated again before it is let go of, and the first exception is reported, not thrown into whatever made the change
/// </summary>
[TestClass]
public class EvaluationRequestsPastThrows
{
    public sealed class Calls
    {
        int holdNext;

        public ManualResetEventSlim Evaluating { get; } = new();

        public ManualResetEventSlim Go { get; } = new();

        /// <summary>
        /// Yields the value, first waiting for <see cref="Go"/> where told to hold the next evaluation
        /// </summary>
        public int Held(int value)
        {
            if (Interlocked.Exchange(ref holdNext, 0) != 0)
            {
                Evaluating.Set();
                Go.Wait(TimeSpan.FromSeconds(30));
            }
            return value;
        }

        public void HoldNext() =>
            Volatile.Write(ref holdNext, 1);
    }

    public sealed class Item :
        INotifyPropertyChanged
    {
        int open;
        int value;

        public bool Open
        {
            get => Volatile.Read(ref open) != 0;
            set
            {
                Volatile.Write(ref open, value ? 1 : 0);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Open)));
            }
        }

        public Part Partner { get; } = new();

        public int Value
        {
            get => Volatile.Read(ref value);
            set
            {
                Volatile.Write(ref this.value, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// What an item reaches only once it is open, whose <see cref="Failing"/> member throws the first time it is read once armed, and whose next handler added once armed throws instead of being added
    /// </summary>
    public sealed class Part :
        INotifyPropertyChanged
    {
        int fails;
        PropertyChangedEventHandler? propertyChanged;
        int throwOnAdd;
        ThrownOnPurpose? onPurpose;

        public bool Failing =>
            Interlocked.Exchange(ref fails, 0) != 0 ? throw new InvalidOperationException("this part fails the first time it is read") : true;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref throwOnAdd, 0) != 0)
                    throw onPurpose!.Keep(new PartAdditionException(), this);
                propertyChanged += value;
            }
            remove => propertyChanged -= value;
        }

        public void FailNextRead() =>
            Volatile.Write(ref fails, 1);

        internal void ThrowOnNextAdd(ThrownOnPurpose onPurpose)
        {
            this.onPurpose = onPurpose;
            Volatile.Write(ref throwOnAdd, 1);
        }
    }

    public sealed class PartAdditionException :
        Exception
    {
        public PartAdditionException() :
            base("adding a handler to this part throws")
        {
        }
    }

    /// <summary>
    /// The evaluation entering the open branch reads a part which faults and then cannot be subscribed to, so that the evaluation throws; another thread changes the value the evaluation already read while it is under way
    /// </summary>
    [TestMethod]
    public void AnEvaluationWhichThrowsKeepsTheEvaluationAnotherThreadAskedFor()
    {
        var calls = new Calls();
        var item = new Item();
        var observer = ExpressionObserverHelpers.Create(true);
        var observation = observer.Observe(i => calls.Held(i.Value) + (i.Open ? (i.Partner.Failing ? 1 : 0) : 0), item);
        try
        {
            Assert.AreEqual(0, observation.Evaluation.Result);
            item.Partner.FailNextRead();
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
            onPurpose.About(item.Partner);
            using var reported = onPurpose.Expect();
            item.Partner.ThrowOnNextAdd(onPurpose);
            calls.HoldNext();
            var opening = Task.Run(() => item.Open = true);
            Assert.IsTrue(calls.Evaluating.Wait(TimeSpan.FromSeconds(30)), "the observation was not evaluated");
            item.Value = 5;
            calls.Go.Set();
            Assert.IsTrue(((IAsyncResult)opening).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(30)), "opening the item did not finish");
            onPurpose.AssertReported(reported, opening.Exception?.InnerException, "opening the item", 1);
            Assert.AreEqual((null, 6), observation.Evaluation, "the observation lost the evaluation another thread asked for while the one which threw was under way");
        }
        finally
        {
            calls.Go.Set();
            observation.Dispose();
        }
    }
}
