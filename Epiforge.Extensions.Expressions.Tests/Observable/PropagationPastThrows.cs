namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A propagation in which evaluating an observation held back to its end throws still evaluates every other observation held back, still announces every observation waiting to announce, and the first exception is reported, not thrown into whatever made the change
/// </summary>
[TestClass]
public class PropagationPastThrows
{
    public sealed class Calls
    {
        int holdNext;

        public ManualResetEventSlim Evaluating { get; } = new();

        public ManualResetEventSlim Go { get; } = new();

        public bool After(DateTime start, DateTime from) =>
            start >= from;

        public bool Before(DateTime start, DateTime to) =>
            start < to;

        public DateTime HeldStart { get; private set; }

        /// <summary>
        /// Yields how many items there are where ready, first waiting for <see cref="Go"/> where told to hold the next evaluation, the start of the slot evaluated for being kept as <see cref="HeldStart"/>
        /// </summary>
        public int HeldCount(ICollection<int> items, bool ready, DateTime start)
        {
            if (Interlocked.Exchange(ref holdNext, 0) != 0)
            {
                HeldStart = start;
                Evaluating.Set();
                Go.Wait(TimeSpan.FromSeconds(30));
            }
            return ready ? items.Count : -1;
        }

        public DateTime EndOfDay(DateTime now) =>
            now.Date.AddDays(1);

        /// <summary>
        /// Yields whether both hold, first waiting for <see cref="Go"/> where told to hold the next evaluation
        /// </summary>
        public bool Held(bool overlaps, bool ready)
        {
            if (Interlocked.Exchange(ref holdNext, 0) != 0)
            {
                Evaluating.Set();
                Go.Wait(TimeSpan.FromSeconds(30));
            }
            return overlaps && ready;
        }

        public void HoldNext() =>
            Volatile.Write(ref holdNext, 1);

        public DateTime StartOfDay(DateTime now) =>
            now.Date;

        public bool Within(DateTime start, DateTime day) =>
            start >= day && start < day.AddDays(1);
    }

    public sealed class Clock :
        INotifyPropertyChanged
    {
        long now = new DateTime(2026, 11, 27, 9, 0, 0).Ticks;

        public DateTime Now
        {
            get => new(Interlocked.Read(ref now));
            set
            {
                Interlocked.Exchange(ref now, value.Ticks);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Now)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// What an element reads beside its window, whose next handler removed once armed throws instead of being removed
    /// </summary>
    public sealed class Holder :
        INotifyPropertyChanged
    {
        bool open = true;
        Part partner = new();

        public bool Open
        {
            get => open;
            set
            {
                open = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Open)));
            }
        }

        public Part Partner
        {
            get => partner;
            set
            {
                partner = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Partner)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Part :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;
        int throwOnRemove;
        ThrownOnPurpose? onPurpose;

        public int HandlerCount { get; private set; }

        public bool Ready =>
            true;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                propertyChanged += value;
                ++HandlerCount;
            }
            remove
            {
                if (Interlocked.Exchange(ref throwOnRemove, 0) != 0)
                    throw onPurpose!.Keep(new PartRemovalException(), this);
                propertyChanged -= value;
                --HandlerCount;
            }
        }

        internal void ThrowOnNextRemove(ThrownOnPurpose onPurpose)
        {
            this.onPurpose = onPurpose;
            Volatile.Write(ref throwOnRemove, 1);
        }
    }

    public sealed class PartRemovalException :
        Exception
    {
        public PartRemovalException() :
            base("removing a handler from this part throws")
        {
        }
    }

    public sealed class Slot(DateTime start)
    {
        public Part Partner { get; } = new();

        public DateTime Start { get; } = start;
    }

    static readonly DateTime tomorrow = new(2026, 11, 28);

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <summary>
    /// The end of the window is read only within the right operand of the conjunction, so it is observed apart from the start, and an observation reading both is held to the end of a propagation moving both rather than evaluated as each moves.
    /// Where an observation held to the end of a propagation is let go of by another thread while it is evaluated, it is torn down by the thread evaluating it as that thread lets go, and what tearing it down throws leaves the other observations held back evaluated and those waiting to announce announced, for this change and for later ones
    /// </summary>
    [TestMethod]
    public void AnEvaluationHeldToTheEndOfAPropagationWhichThrowsSilencesNoOtherObservation()
    {
        var clock = new Clock();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(true);
        var callsConstant = Expression.Constant(calls);
        var slot = Expression.Parameter(typeof(Slot), "slot");
        var start = Expression.Property(slot, nameof(Slot.Start));
        Expression<Func<DateTime>> startOfDay = () => calls.StartOfDay(clock.Now);
        Expression<Func<DateTime>> endOfDay = () => calls.EndOfDay(clock.Now);
        var overlaps = Expression.AndAlso(Expression.Call(callsConstant, typeof(Calls).GetMethod(nameof(Calls.After))!, start, startOfDay.Body), Expression.Call(callsConstant, typeof(Calls).GetMethod(nameof(Calls.Before))!, start, endOfDay.Body));
        var held = Expression.Lambda<Func<Slot, bool>>(Expression.Call(callsConstant, typeof(Calls).GetMethod(nameof(Calls.Held))!, overlaps, Expression.Property(Expression.Property(slot, nameof(Slot.Partner)), nameof(Part.Ready))), slot);
        var windowed = Expression.Lambda<Func<Slot, bool>>(overlaps, slot);
        var within = Expression.Lambda<Func<Slot, bool>>(Expression.Call(callsConstant, typeof(Calls).GetMethod(nameof(Calls.Within))!, start, startOfDay.Body), slot);
        var released = new Slot(tomorrow.AddHours(12));
        var releasedObservation = observer.Observe(held, released);
        var heldObservation = observer.Observe(windowed, new Slot(tomorrow.AddHours(12)));
        var immediateObservation = observer.Observe(within, new Slot(tomorrow.AddHours(12)));
        var immediateAnnouncements = 0;
        immediateObservation.PropertyChanged += (_, _) => Interlocked.Increment(ref immediateAnnouncements);
        try
        {
            Assert.IsFalse(releasedObservation.Evaluation.Result);
            Assert.IsFalse(heldObservation.Evaluation.Result);
            Assert.IsFalse(immediateObservation.Evaluation.Result);
            Assert.AreNotEqual(0, released.Partner.HandlerCount, "nothing subscribed to the part, so this row does not try what it is for");
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
            onPurpose.About(released.Partner);
            using var reported = onPurpose.Expect();
            released.Partner.ThrowOnNextRemove(onPurpose);
            calls.HoldNext();
            var changing = Task.Run(() => clock.Now = tomorrow.AddHours(9));
            Assert.IsTrue(calls.Evaluating.Wait(TimeSpan.FromSeconds(30)), "the observation held to the end of the propagation was not evaluated");
            releasedObservation.Dispose();
            calls.Go.Set();
            Assert.IsTrue(((IAsyncResult)changing).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(30)), "the change did not finish");
            onPurpose.AssertReported(reported, changing.Exception?.InnerException, "the change", 1);
            Assert.IsTrue(heldObservation.Evaluation.Result, "an observation held to the end of the propagation behind the one which threw was never evaluated");
            Assert.IsTrue(immediateObservation.Evaluation.Result, "an observation evaluated within the propagation does not hold the change");
            Assert.AreEqual(1, Volatile.Read(ref immediateAnnouncements), "an observation waiting to announce was not announced, an evaluation held to the end of the propagation having thrown");
            clock.Now = tomorrow.AddDays(1).AddHours(9);
            Assert.IsFalse(heldObservation.Evaluation.Result, "an observation held to the end of the propagation did not take a later change on another thread");
            Assert.IsFalse(immediateObservation.Evaluation.Result, "an observation did not take a later change on another thread");
            Assert.AreEqual(2, Volatile.Read(ref immediateAnnouncements), "an observation left waiting to announce by a propagation which threw never announced a later change on another thread");
        }
        finally
        {
            calls.Go.Set();
            releasedObservation.Dispose();
            heldObservation.Dispose();
            immediateObservation.Dispose();
        }
    }

    /// <summary>
    /// The graph observes a collection captured by a lambda with one node, which tells each node reading it of a change of its contents; where the first told is let go of by another thread while it is evaluated and tearing it down throws, the other still takes the change, and the first exception is reported, not thrown into whatever made it
    /// </summary>
    [TestMethod]
    public void ANodeTellsEveryNodeReadingItOfAChangeOfItsContentsThoughTellingOneThrows()
    {
        var items = new ObservableCollection<int>();
        var calls = new Calls();
        var observer = ExpressionObserverHelpers.Create(false);
        var first = new Slot(tomorrow);
        var second = new Slot(tomorrow.AddHours(1));
        Expression<Func<Slot, int>> counted = slot => calls.HeldCount(items, slot.Partner.Ready, slot.Start);
        var firstObservation = observer.Observe(counted, first);
        var secondObservation = observer.Observe(counted, second);
        try
        {
            Assert.AreEqual(0, firstObservation.Evaluation.Result);
            Assert.AreEqual(0, secondObservation.Evaluation.Result);
            calls.HoldNext();
            var adding = Task.Run(() => items.Add(1));
            Assert.IsTrue(calls.Evaluating.Wait(TimeSpan.FromSeconds(30)), "no observation was told of the change");
            var (heldSlot, released, remaining) = calls.HeldStart == first.Start ? (first, firstObservation, secondObservation) : (second, secondObservation, firstObservation);
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
            onPurpose.About(heldSlot.Partner);
            using var reported = onPurpose.Expect();
            heldSlot.Partner.ThrowOnNextRemove(onPurpose);
            released.Dispose();
            calls.Go.Set();
            Assert.IsTrue(((IAsyncResult)adding).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(30)), "the change did not finish");
            onPurpose.AssertReported(reported, adding.Exception?.InnerException, "the change", 1);
            Assert.AreEqual((null, 1), remaining.Evaluation, "the other observation did not take the change, telling the first of it having thrown");
        }
        finally
        {
            calls.Go.Set();
            firstObservation.Dispose();
            secondObservation.Dispose();
        }
    }

    /// <summary>
    /// An observation told of a change of a member it read only within a branch its last evaluation did not enter lets go of what it reached through that member; where letting go throws, every other observation of the same source is still told of the change, and the first exception is reported, not thrown into whatever made it
    /// </summary>
    [TestMethod]
    public void EveryObservationOfASourceIsToldOfAChangeThoughLettingGoOfWhatOneNoLongerReadsThrows()
    {
        var holder = new Holder();
        var observer = ExpressionObserverHelpers.Create(true);
        var before = observer.Observe(h => h.Partner, holder);
        var branching = observer.Observe(h => h.Open ? h.Partner.Ready : false, holder);
        var after = observer.Observe(h => h.Partner, holder);
        try
        {
            Assert.IsTrue(branching.Evaluation.Result);
            var unread = holder.Partner;
            Assert.AreNotEqual(0, unread.HandlerCount, "nothing subscribed to the part, so this row does not try what it is for");
            holder.Open = false;
            Assert.IsFalse(branching.Evaluation.Result);
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
            onPurpose.About(unread);
            using var reported = onPurpose.Expect();
            unread.ThrowOnNextRemove(onPurpose);
            var replacement = new Part();
            var reached = Caught(() => holder.Partner = replacement);
            onPurpose.AssertReported(reported, reached, "the change", 1);
            var thrown = onPurpose.Thrown[0];
            Assert.AreSame(replacement, before.Evaluation.Result, $"an observation built before the one which threw was not told of the change; what was thrown: {thrown.StackTrace}");
            Assert.AreSame(replacement, after.Evaluation.Result, $"an observation built after the one which threw was not told of the change; what was thrown: {thrown.StackTrace}");
            holder.Open = true;
            Assert.IsTrue(branching.Evaluation.Result, "the observation which threw does not follow its source");
        }
        finally
        {
            before.Dispose();
            branching.Dispose();
            after.Dispose();
        }
    }
}
