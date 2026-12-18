namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A node held as faulted because what it reads announced a change every time it was read lets go of the value it held as it takes the fault; where disposing of that value throws, what it threw is reported, not thrown into whatever made the change, and the node still takes later changes
/// </summary>
[TestClass]
public class NeverSettledPastThrows
{
    public sealed class Thing(int rank) :
        IDisposable
    {
        int throwsOnDispose;
        ThrownOnPurpose? onPurpose;

        public int Rank =>
            rank;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref throwsOnDispose, 0) != 0)
                throw onPurpose!.Keep(new ThingDisposalException(), this);
        }

        public void Disarm() =>
            Volatile.Write(ref throwsOnDispose, 0);

        internal void ThrowOnDispose(ThrownOnPurpose onPurpose)
        {
            this.onPurpose = onPurpose;
            Volatile.Write(ref throwsOnDispose, 1);
        }
    }

    public sealed class ThingDisposalException :
        Exception
    {
    }

    /// <summary>
    /// Holds a thing, and when told to, announces a change of it as it is read, a set number of times
    /// </summary>
    public sealed class Holder(Thing item) :
        INotifyPropertyChanged
    {
        int echoesLeft;
        Thing item = item;

        public Thing Item
        {
            get
            {
                var value = Volatile.Read(ref item);
                if (Volatile.Read(ref echoesLeft) > 0 && Interlocked.Decrement(ref echoesLeft) >= 0)
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Item)));
                return value;
            }
            set
            {
                Volatile.Write(ref item, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Item)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Echo(int times) =>
            Volatile.Write(ref echoesLeft, times);
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    [TestMethod]
    public void ANodeHeldAsNeverSettledWhoseValueThrowsAsItIsDisposedOfStillTakesLaterChanges()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddPropertyValueDisposal(typeof(Holder).GetProperty(nameof(Holder.Item))!), "the property could not be registered for disposal, so this row does not try what it is for");
        var observer = ExpressionObserverHelpers.Create(false, options);
        var holder = new Holder(new Thing(1));
        var observation = observer.Observe(h => h.Item.Rank, holder);
        var replacement = new Thing(2);
        try
        {
            Assert.AreEqual(1, observation.Evaluation.Result);
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ValueDisposal);
            onPurpose.About(replacement);
            using var reported = onPurpose.Expect();
            replacement.ThrowOnDispose(onPurpose);
            holder.Echo(1000);
            var changing = Task.Factory.StartNew(() => holder.Item = replacement, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Assert.IsTrue(((IAsyncResult)changing).AsyncWaitHandle.WaitOne(patience), "the change of a holder which announces its item as it is read never finished");
            holder.Echo(0);
            onPurpose.AssertReported(reported, changing.Exception?.InnerException, "the change", 1);
            StringAssert.Contains(observation.Evaluation.Fault?.Message ?? string.Empty, "never settled", "the node was not held as faulted");
            var later = Task.Factory.StartNew(() => holder.Item = new Thing(3), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Assert.IsTrue(((IAsyncResult)later).AsyncWaitHandle.WaitOne(patience), "a later change never finished");
            Assert.IsNull(later.Exception, $"a later change threw {later.Exception?.InnerException}");
            Assert.AreEqual((null, 3), observation.Evaluation, "the node did not take a later change, disposing of its value having thrown as it was held as faulted");
        }
        finally
        {
            replacement.Disarm();
            observation.Dispose();
        }
    }
}
