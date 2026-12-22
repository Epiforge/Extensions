namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A concatenation whose second operand is a query implemented outside this library, read while that operand changes on another thread after the concatenation has begun observing it
/// </summary>
/// <remarks>
/// The row holds a subscriber inside one change to the operand while another thread changes it again. Both run on threads of their own, so neither waits on a busy thread pool. The second change may rightly wait for the subscriber to finish, and the test cannot tell a change which is waiting from one which is merely slow, so once the change has begun it gives it a moment to finish and then lets the subscriber go on. A correct concatenation only ever shows what it has announced, which is all this row asserts
/// </remarks>
[TestClass]
public class ConcatenationUnderChange
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A query implemented outside this library, which answers each member a list answers by asking the list, and nothing else
    /// </summary>
    public class ForeignQuery :
        DispatchProxy
    {
        public object? Target { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            var target = Target!;
            var declaringType = targetMethod.DeclaringType!;
            if (declaringType.IsInterface && declaringType.IsAssignableFrom(target.GetType()))
            {
                var map = target.GetType().GetInterfaceMap(declaringType);
                return map.TargetMethods[Array.IndexOf(map.InterfaceMethods, targetMethod)].Invoke(target, args);
            }
            return targetMethod.Name switch
            {
                "get_OperationFault" => null,
                "get_CachedObservableQueries" => 0,
                "get_IsDisposed" => false,
                "Dispose" or "add_Disposed" or "remove_Disposed" or "add_Disposing" or "remove_Disposing" or "add_PropertyChanging" or "remove_PropertyChanging" => null,
                _ => throw new NotSupportedException($"{targetMethod.Name} is not something a list answers")
            };
        }
    }

    [TestMethod]
    public void AConcatenationReadInsideOneChangeToAForeignOperandShowsWhatItAnnouncedWhileAnotherChangeWaits()
    {
        var inner = new ObservableRangeCollection<int>([2, 3]);
        var second = DispatchProxy.Create<IObservableCollectionQuery<int>, ForeignQuery>();
        ((ForeignQuery)(object)second).Target = inner;
        using var first = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<int>([1]));
        using var concatenated = first.ObserveConcat(second);
        var held = new ManualResetEventSlim();
        var released = new ManualResetEventSlim();
        var readings = new List<string>();
        var armed = 1;
        concatenated.CollectionChanged += (sender, e) =>
        {
            if (Interlocked.Exchange(ref armed, 0) != 1)
                return;
            held.Set();
            if (!released.Wait(patience))
                throw new TimeoutException("the test never released the held subscriber");
            readings.Add($"announced {e.NewItems![0]} at {e.NewStartingIndex}, read {concatenated[e.NewStartingIndex]} there, count {concatenated.Count}");
        };
        var adding = Task.Factory.StartNew(() => inner.Add(4), TaskCreationOptions.LongRunning);
        if (!held.Wait(patience))
            Assert.Fail("the first change was never announced");
        var changeBegan = new ManualResetEventSlim();
        var changing = Task.Factory.StartNew(() =>
        {
            changeBegan.Set();
            inner.Insert(0, 0);
        }, TaskCreationOptions.LongRunning);
        if (!changeBegan.Wait(patience))
            Assert.Fail("the second change never began");
        changing.Wait(TimeSpan.FromMilliseconds(200));
        released.Set();
        if (!adding.Wait(patience))
            Assert.Fail("the first change never finished");
        if (!changing.Wait(patience))
            Assert.Fail("the second change never finished");
        CollectionAssert.AreEqual(new[] { "announced 4 at 3, read 4 there, count 4" }, readings, $"inside the first change the concatenation showed: {string.Join("; ", readings)}");
        CollectionAssert.AreEqual(new[] { 1, 0, 2, 3, 4 }, concatenated.ToList(), $"the concatenation ends holding {string.Join(",", concatenated)}");
    }

    /// <summary>
    /// A foreign query which reports a fault it is given and equals every other of its kind
    /// </summary>
    public class FaultingForeignQuery :
        ForeignQuery
    {
        Exception? fault;
        PropertyChangedEventHandler? propertyChanged;

        public override bool Equals(object? obj) =>
            obj is FaultingForeignQuery;

        public void Fault(object sender, Exception? value)
        {
            fault = value;
            propertyChanged?.Invoke(sender, new PropertyChangedEventArgs(nameof(IObservableCollectionQuery<int>.OperationFault)));
        }

        public override int GetHashCode() =>
            1;

        /// <summary>
        /// Gets how many handlers hear the query's properties
        /// </summary>
        public int Handlers =>
            propertyChanged?.GetInvocationList().Length ?? 0;

        /// <summary>
        /// Gets or sets what is done once as the fault is read, after what is read is decided and before it is given
        /// </summary>
        public Action? AsItIsRead { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case "add_PropertyChanged":
                    propertyChanged += (PropertyChangedEventHandler?)args![0];
                    return null;
                case "get_OperationFault":
                    var read = fault;
                    var asItIsRead = AsItIsRead;
                    AsItIsRead = null;
                    asItIsRead?.Invoke();
                    return read;
                case "remove_PropertyChanged":
                    propertyChanged -= (PropertyChangedEventHandler?)args![0];
                    return null;
                default:
                    return base.Invoke(targetMethod, args);
            }
        }
    }

    static IObservableCollectionQuery<int> Faulting(params int[] elements)
    {
        var query = DispatchProxy.Create<IObservableCollectionQuery<int>, FaultingForeignQuery>();
        ((ForeignQuery)(object)query).Target = new ObservableRangeCollection<int>(elements);
        return query;
    }

    /// <summary>
    /// A concatenation built with a foreign operand which has a fault already reports the fault from the start, and stops reporting it as the operand does
    /// </summary>
    [TestMethod]
    public void AConcatenationBuiltWithAFaultedForeignOperandReportsTheFault()
    {
        var second = Faulting(2, 3);
        var fault = new InvalidOperationException("the operand's own");
        ((FaultingForeignQuery)(object)second).Fault(second, fault);
        using var first = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<int>([1]));
        using var concatenated = first.ObserveConcat(second);
        Assert.AreSame(fault, concatenated.OperationFault, "the concatenation did not report the fault its operand had when it was built");
        ((FaultingForeignQuery)(object)second).Fault(second, null);
        Assert.IsNull(concatenated.OperationFault, "the concatenation still reported the fault after it cleared");
    }

    /// <summary>
    /// A concatenation built while its foreign operand clears its fault on another thread ends without the fault, though it read the fault before it was cleared
    /// </summary>
    [TestMethod]
    public void AConcatenationBuiltAsAForeignOperandClearsItsFaultEndsWithoutTheFault()
    {
        var second = Faulting(2, 3);
        var foreign = (FaultingForeignQuery)(object)second;
        foreign.Fault(second, new InvalidOperationException("the operand's own"));
        Thread? clearing = null;
        var clearedOrWaited = false;
        foreign.AsItIsRead = () =>
        {
            clearing = new Thread(() => foreign.Fault(second, null)) { IsBackground = true };
            clearing.Start();
            clearedOrWaited = SpinWait.SpinUntil(() => !clearing.IsAlive || (clearing.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, patience);
        };
        using var first = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<int>([1]));
        using var concatenated = first.ObserveConcat(second);
        Assert.IsNotNull(clearing, "the concatenation never read the operand's fault as it was built");
        Assert.IsTrue(clearedOrWaited, "the operand neither cleared its fault nor waited for the concatenation to be built");
        Assert.IsTrue(clearing.Join(patience), "the operand never finished clearing its fault");
        Assert.IsNull(concatenated.OperationFault, "the concatenation still reports a fault its operand cleared as it was built");
    }

    /// <summary>
    /// A concatenation whose foreign operand throws as its fault is read throws that as it is built, as for anything else it reads of the operand then, and leaves nothing behind
    /// </summary>
    [TestMethod]
    public void AConcatenationWhoseForeignOperandThrowsAsItsFaultIsReadLeavesNothingBehind()
    {
        var second = Faulting(2, 3);
        var foreign = (FaultingForeignQuery)(object)second;
        var thrown = new NotSupportedException("the operand's own");
        foreign.AsItIsRead = () => throw thrown;
        var observer = CollectionObserverHelpers.Create();
        using (var first = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([1])))
        {
            Exception? caught = null;
            try
            {
                first.ObserveConcat(second).Dispose();
            }
            catch (Exception ex)
            {
                caught = ex;
            }
            Assert.AreSame(thrown, caught is TargetInvocationException { InnerException: { } inner } ? inner : caught, "what the operand threw did not reach whoever asked for the concatenation");
            Assert.AreEqual(0, foreign.Handlers, "a handler was left on the operand");
            Assert.AreEqual(0, first.CachedObservableQueries, "a query was left cached");
            Assert.AreEqual(1, observer.CachedObservableQueries, "an observation of the operand was left");
            using (var concatenated = first.ObserveConcat(second))
                CollectionAssert.AreEqual(new[] { 1, 2, 3 }, concatenated.ToList());
            Assert.AreEqual(0, foreign.Handlers, "a handler was left on the operand once the concatenation was let go of");
        }
        Assert.AreEqual(0, observer.CachedObservableQueries);
    }

    /// <summary>
    /// A concatenation with one foreign operand is not handed out for another which merely equals it
    /// </summary>
    [TestMethod]
    public void AConcatenationWithAForeignOperandEqualToAnotherHoldsTheOperandAskedFor()
    {
        var second = Faulting(2);
        var other = Faulting(3);
        using var first = CollectionObserverHelpers.Create().ObserveReadOnlyList(new ObservableRangeCollection<int>([1]));
        using (var concatenated = first.ObserveConcat(second))
        using (var concatenatedWithOther = first.ObserveConcat(other))
        using (var again = first.ObserveConcat(other))
        {
            CollectionAssert.AreEqual(new[] { 1, 2 }, concatenated.ToList());
            CollectionAssert.AreEqual(new[] { 1, 3 }, concatenatedWithOther.ToList(), "the concatenation with one operand was handed out for another which equals it");
            Assert.AreEqual(2, first.CachedObservableQueries);
        }
        Assert.AreEqual(0, first.CachedObservableQueries);
    }
}
