namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
[DoNotParallelize]
public class ReportsOfSynchronizationWhichThrows
{
    public sealed class SynchronizationRefusedException() :
        Exception("the synchronization refuses to deliver");

    /// <summary>
    /// A synchronization context which runs what it is given on the calling thread, at once, except that it refuses the number of deliveries specified first
    /// </summary>
    public sealed class RefusingContext(int refusals) :
        SynchronizationContext
    {
        int refusals = refusals;

        public int Refused { get; private set; }

        public void Refuse(int count) =>
            Volatile.Write(ref refusals, count);

        void Deliver(SendOrPostCallback d, object? state)
        {
            if (Interlocked.Decrement(ref refusals) >= 0)
            {
                ++Refused;
                throw new SynchronizationRefusedException();
            }
            d(state);
        }

        public override void Post(SendOrPostCallback d, object? state) =>
            Deliver(d, state);

        public override void Send(SendOrPostCallback d, object? state) =>
            Deliver(d, state);
    }

    /// <summary>
    /// A synchronization callback which runs the access method it is given, except that it refuses the number of deliveries specified first, without running it
    /// </summary>
    public sealed class RefusingCallback(int refusals)
    {
        int refusals = refusals;

        public int Refused { get; private set; }

        /// <summary>
        /// The lock the access method is run under, which a test reading the query holds as it reads
        /// </summary>
        public object Gate { get; } = new();

        public void Synchronize(IEnumerable collection, object context, Action accessMethod, bool writeAccess)
        {
            if (Interlocked.Decrement(ref refusals) >= 0)
            {
                ++Refused;
                throw new SynchronizationRefusedException();
            }
            lock (Gate)
                accessMethod();
        }
    }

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
    /// Runs an action with no synchronization context current on the thread, which a thread of the pool can otherwise have from the work that queued it, yielding what it threw
    /// </summary>
    static Exception? OffContext(Action action)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            return Caught(action);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    static (CollectionObserver Observer, List<CollectionObserverUnhandledExceptionEventArgs> Reports) Observed()
    {
        var collectionObserver = CollectionObserverHelpers.Create();
        var reports = new List<CollectionObserverUnhandledExceptionEventArgs>();
        collectionObserver.UnhandledException += (_, e) =>
        {
            lock (reports)
                reports.Add(e);
            e.Handled = true;
        };
        return (collectionObserver, reports);
    }

    static string Described(List<CollectionObserverUnhandledExceptionEventArgs> reports)
    {
        lock (reports)
            return string.Join(" | ", reports.Select(report => $"{report.Kind} of {report.Subject}: {report.Exception.Message}"));
    }

    static void AssertOneSynchronizationReport(List<CollectionObserverUnhandledExceptionEventArgs> reports, object subject)
    {
        lock (reports)
        {
            Assert.AreEqual(1, reports.Count, Described(reports));
            Assert.AreEqual(ObserverFaultKind.ConsumerSynchronization, reports[0].Kind, Described(reports));
            Assert.AreSame(subject, reports[0].Subject, Described(reports));
            Assert.IsInstanceOfType<SynchronizationRefusedException>(reports[0].Exception);
            Assert.IsNotNull(reports[0].Query, "the report names no query");
        }
    }

    static string Held(IEnumerable<int> query, object gate)
    {
        lock (gate)
            return string.Join(",", query);
    }

    static void AssertEventually(Func<bool> condition, Func<string> described) =>
        Assert.IsTrue(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(10)), described());

    /// <summary>
    /// d-1: a query kept consistent on a synchronization context whose delivery is refused once reports the refusal on its observer, naming the context, throws nothing to the source's changer, and delivers what it held back with its next delivery
    /// </summary>
    [TestMethod]
    public void AContextWhichRefusesADeliveryIsReportedAndTheChangeIsDeliveredNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContext(context);
        var thrown = Caught(() => source.Add(1));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, context);
        Assert.IsNull(Caught(() => source.Add(2)));
        CollectionAssert.AreEqual(new[] { 1, 2 }, synchronized.ToArray());
    }

    /// <summary>
    /// d-2: a query kept consistent by a synchronization callback which refuses a delivery once without calling its access method reports the refusal on its observer, naming the callback's target, throws nothing to the source's changer, and delivers what it held back with its next delivery
    /// </summary>
    [TestMethod]
    public void ACallbackWhichRefusesADeliveryIsReportedAndTheChangeIsDeliveredNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        var callback = new RefusingCallback(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallback(new object(), callback.Synchronize);
        var thrown = Caught(() => source.Add(1));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(1, callback.Refused, "the callback refused nothing, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, callback);
        Assert.IsNull(Caught(() => source.Add(2)));
        CollectionAssert.AreEqual(new[] { 1, 2 }, synchronized.ToArray());
    }

    /// <summary>
    /// d-3: a query kept consistent on a synchronization context which refuses the delivery of its source's fault once reports the refusal, and applies the source's current fault with its next delivery, of contents
    /// </summary>
    [TestMethod]
    public void AContextWhichRefusesTheDeliveryOfAFaultIsReportedAndTheFaultIsAppliedNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<TestPerson>([new TestPerson("John")]);
        var context = new RefusingContext(0);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var whereQuery = sourceQuery.ObserveWhere(person => person.Name!.Length == 4);
        using var synchronized = whereQuery.ObserveUsingSynchronizationContext(context);
        Assert.IsNull(synchronized.OperationFault);
        context.Refuse(1);
        var thrown = Caught(() => source.Add(new TestPerson()));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.IsNotNull(whereQuery.OperationFault, "the source did not fault, so this row does not try what it is for");
        Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
        Assert.IsNull(synchronized.OperationFault, "the delivery refused was not the fault's, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, context);
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Jane"))));
        Assert.IsNotNull(synchronized.OperationFault, "the query's fault was not applied at its next delivery");
    }

    /// <summary>
    /// d-4: a dictionary kept consistent on a synchronization context whose delivery is refused once reports the refusal on its observer, naming the context, throws nothing to the source's changer, and delivers what it held back with its next delivery
    /// </summary>
    [TestMethod]
    public void ADictionarysContextWhichRefusesADeliveryIsReportedAndTheChangeIsDeliveredNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableDictionary<int, string>();
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyDictionary(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContext(context);
        var thrown = Caught(() => source.Add(1, "one"));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, context);
        Assert.IsNull(Caught(() => source.Add(2, "two")));
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, synchronized.Keys.ToArray());
    }

    /// <summary>
    /// d′-1: a query kept eventually consistent on a synchronization context whose post is refused once reports the refusal on its observer, naming the context, throws nothing to the source's changer, and delivers what it held back with its next delivery
    /// </summary>
    [TestMethod]
    public void AnEventualContextWhichRefusesAPostIsReportedAndTheChangeIsDeliveredNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContextEventually(context);
        var thrown = Caught(() => source.Add(1));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, context);
        Assert.IsNull(Caught(() => source.Add(2)));
        AssertEventually(() => synchronized.SequenceEqual([1, 2]), () => $"the query holds [{string.Join(",", synchronized)}]");
    }

    /// <summary>
    /// d′-2: a query kept eventually consistent by a synchronization callback which refuses a delivery once without calling its access method reports the refusal, naming the callback's target, and goes on delivering, the refused change first
    /// </summary>
    [TestMethod]
    public void AnEventualCallbackWhichRefusesADeliveryIsReportedAndDeliveringGoesOn()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        var callback = new RefusingCallback(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallbackEventually(new object(), callback.Synchronize);
        Assert.IsNull(Caught(() => source.Add(1)));
        AssertEventually(() => callback.Refused == 1, () => "the callback refused nothing, so this row does not try what it is for");
        Assert.IsNull(Caught(() => source.Add(2)));
        AssertEventually(() => Held(synchronized, callback.Gate) == "1,2", () => $"the query holds [{Held(synchronized, callback.Gate)}]; the reports were {Described(reports)}");
        AssertOneSynchronizationReport(reports, callback);
    }

    /// <summary>
    /// d′-3: a dictionary kept eventually consistent on a synchronization context whose post is refused once reports the refusal on its observer, naming the context, throws nothing to the source's changer, and delivers what it held back with its next delivery
    /// </summary>
    [TestMethod]
    public void AnEventualDictionarysContextWhichRefusesAPostIsReportedAndTheChangeIsDeliveredNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableDictionary<int, string>();
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyDictionary(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContextEventually(context);
        var thrown = Caught(() => source.Add(1, "one"));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, context);
        Assert.IsNull(Caught(() => source.Add(2, "two")));
        AssertEventually(() => synchronized.Count == 2, () => $"the dictionary holds [{string.Join(",", synchronized.Keys)}]");
    }

    /// <summary>
    /// d′-4: a query kept eventually consistent under a sync root, a handler of whose change throws once, reports the throw as the handler's and goes on delivering
    /// </summary>
    [TestMethod]
    public void AnEventualSyncRootWhoseHandlerThrowsGoesOnDelivering()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        var syncRoot = new object();
        using var synchronized = sourceQuery.ObserveUsingSyncRootEventually(syncRoot);
        var throws = 1;
        synchronized.CollectionChanged += (_, _) =>
        {
            if (Interlocked.Decrement(ref throws) >= 0)
                throw new InvalidOperationException("the handler throws once");
        };
        Assert.IsNull(Caught(() => source.Add(1)));
        AssertEventually(() => Held(synchronized, syncRoot) == "1", () => $"the query holds [{Held(synchronized, syncRoot)}]");
        Assert.IsNull(Caught(() => source.Add(2)));
        AssertEventually(() => Held(synchronized, syncRoot) == "1,2", () => $"the query holds [{Held(synchronized, syncRoot)}]; the reports were {Described(reports)}");
        lock (reports)
        {
            Assert.AreEqual(1, reports.Count, Described(reports));
            Assert.AreEqual(ObserverFaultKind.ConsumerHandler, reports[0].Kind);
        }
    }

    /// <summary>
    /// A query kept consistent on a synchronization context whose delivery of its source's fault from another thread was refused applies the source's current fault with its next delivery, though that delivery is made on the context's own thread (review of D, finding 1)
    /// </summary>
    [TestMethod]
    public void AFaultRefusedFromAnotherThreadIsAppliedByADeliveryOnTheContextsOwnThread()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<TestPerson>([new TestPerson("John")]);
        var context = new RefusingContext(0);
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
            using var whereQuery = sourceQuery.ObserveWhere(person => person.Name!.Length == 4);
            using var synchronized = whereQuery.ObserveUsingSynchronizationContext(context);
            context.Refuse(1);
            var thrown = Task.Run(() => OffContext(() => source.Add(new TestPerson()))).Result;
            Assert.IsNull(thrown, $"the change threw {thrown}");
            Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
            Assert.IsNull(synchronized.OperationFault, "the delivery refused was not the fault's, so this row does not try what it is for");
            AssertOneSynchronizationReport(reports, context);
            Assert.IsNull(Caught(() => source.Add(new TestPerson("Jane"))));
            Assert.IsNotNull(synchronized.OperationFault, "the query's fault was not applied at its next delivery, made on the context's own thread");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /// <summary>
    /// A dictionary kept consistent on a synchronization context whose delivery of its source's fault from another thread was refused applies the source's current fault with its next delivery, though that delivery is made on the context's own thread (review of D, finding 1)
    /// </summary>
    [TestMethod]
    public void ADictionarysFaultRefusedFromAnotherThreadIsAppliedByADeliveryOnTheContextsOwnThread()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableDictionary<int, string?> { { 1, "one" } };
        var context = new RefusingContext(0);
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            using var sourceQuery = collectionObserver.ObserveReadOnlyDictionary(source);
            using var whereQuery = sourceQuery.ObserveWhere((key, value) => value!.Length > 0);
            using var synchronized = whereQuery.ObserveUsingSynchronizationContext(context);
            context.Refuse(1);
            var thrown = Task.Run(() => OffContext(() => source.Add(2, null))).Result;
            Assert.IsNull(thrown, $"the change threw {thrown}");
            Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
            Assert.IsNull(synchronized.OperationFault, "the delivery refused was not the fault's, so this row does not try what it is for");
            AssertOneSynchronizationReport(reports, context);
            Assert.IsNull(Caught(() => source.Add(3, "three")));
            Assert.IsNotNull(synchronized.OperationFault, "the dictionary's fault was not applied at its next delivery, made on the context's own thread");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    public sealed class DefectException() :
        Exception("a defect of the library, stood for by a test");

    static readonly FieldInfo applyingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Applying", BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// Makes the first apply, by the query specified, of a change bringing 1 throw, standing for a defect of the library, until disposed of
    /// </summary>
    public sealed class DefectApplyingOne :
        IDisposable
    {
        public DefectApplyingOne(object query)
        {
            var applies = Inner(query);
            applyingSeam.SetValue(null, (Action<object, object>)((applying, change) =>
            {
                if (ReferenceEquals(applying, applies) && Brings(change) && Interlocked.Increment(ref met) == 1)
                    throw new DefectException();
            }));
        }

        int met;

        public int Met =>
            Volatile.Read(ref met);

        static bool Brings(object change) =>
            change switch
            {
                NotifyCollectionChangedEventArgs { Action: NotifyCollectionChangedAction.Add } collectionChange => collectionChange.NewItems!.Contains(1),
                NotifyDictionaryChangedEventArgs<int, string> { Action: NotifyDictionaryChangedAction.Add } dictionaryChange => dictionaryChange.NewItems.Any(keyValuePair => keyValuePair.Key == 1),
                _ => false
            };

        public void Dispose() =>
            applyingSeam.SetValue(null, null);
    }

    /// <summary>
    /// A synchronization callback which runs the access method it is given while holding the lock of the context it is given
    /// </summary>
    static void Locking(IEnumerable collection, object context, Action accessMethod, bool writeAccess)
    {
        lock (context)
            accessMethod();
    }

    /// <summary>
    /// Yields the query a handle given out to a caller stands for
    /// </summary>
    static object Inner(object query) =>
        query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;

    static int PendingCount(object query)
    {
        var inner = Inner(query);
        return ((ICollection)inner.GetType().GetField("pending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(inner)!).Count;
    }

    static void AssertOneDefect(List<CollectionObserverUnhandledExceptionEventArgs> reports, DefectApplyingOne defect, int refusals)
    {
        Assert.AreEqual(1, defect.Met, "the change bringing 1 was not applied, so this row does not try what it is for");
        lock (reports)
        {
            Assert.AreEqual(2 + refusals, reports.Count, Described(reports));
            Assert.AreEqual(refusals, reports.Count(report => report.Kind is ObserverFaultKind.ConsumerSynchronization), Described(reports));
            Assert.AreEqual(1, reports.Count(report => report.Kind is ObserverFaultKind.OwnerOutOfStep), Described(reports));
            var defectReport = reports.Single(report => report.Kind is ObserverFaultKind.LibraryDefect);
            Assert.IsInstanceOfType<DefectException>(defectReport.Exception);
        }
    }

    /// <summary>
    /// A query kept consistent on a synchronization context, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change heard behind it, and is a copy of its source with its source's fault after its next change (review of D, finding 2)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingAContextsChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContext(context);
        using var defect = new DefectApplyingOne(synchronized);
        Assert.IsNull(Caught(() => source.Add(1)));
        Assert.IsNull(Caught(() => source.Add(2)));
        Assert.IsNotNull(synchronized.OperationFault, "the query does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(3)));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, synchronized.ToArray());
        Assert.IsNull(synchronized.OperationFault, "the query shows a fault its source does not have");
        AssertOneDefect(reports, defect, 1);
    }

    /// <summary>
    /// A query kept consistent by a synchronization callback, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change heard behind it, and is a copy of its source with its source's fault after its next change (review of D, finding 2)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingACallbacksChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var callback = new RefusingCallback(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallback(new object(), callback.Synchronize);
        using var defect = new DefectApplyingOne(synchronized);
        Assert.IsNull(Caught(() => source.Add(1)));
        Assert.IsNull(Caught(() => source.Add(2)));
        Assert.IsNotNull(synchronized.OperationFault, "the query does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(3)));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, synchronized.ToArray());
        Assert.IsNull(synchronized.OperationFault, "the query shows a fault its source does not have");
        AssertOneDefect(reports, defect, 1);
    }

    /// <summary>
    /// A dictionary kept consistent on a synchronization context, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change heard behind it, and is a copy of its source with its source's fault after its next change (review of D, finding 2)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingADictionarysContextsChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableDictionary<int, string> { { 0, "zero" } };
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyDictionary(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContext(context);
        using var defect = new DefectApplyingOne(synchronized);
        var announced = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)synchronized).CollectionChanged += (_, e) => announced.Add(e.Action);
        Assert.IsNull(Caught(() => source.Add(1, "one")));
        Assert.IsNull(Caught(() => source.Add(2, "two")));
        Assert.IsNotNull(synchronized.OperationFault, "the dictionary does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(3, "three")));
        CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, synchronized.Keys.ToArray());
        Assert.IsNull(synchronized.OperationFault, "the dictionary shows a fault its source does not have");
        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Reset }, announced, "the dictionary announced a change heard before the defect, or no copy of its source");
        AssertOneDefect(reports, defect, 1);
    }

    /// <summary>
    /// A query kept eventually consistent on a synchronization context, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change heard behind it, and is a copy of its source with its source's fault after its next change (review of D, finding 2)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingAnEventualContextsChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContextEventually(context);
        using var defect = new DefectApplyingOne(synchronized);
        Assert.IsNull(Caught(() => source.Add(1)));
        Assert.IsNull(Caught(() => source.Add(2)));
        Assert.IsNotNull(synchronized.OperationFault, "the query does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(3)));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, synchronized.ToArray());
        Assert.IsNull(synchronized.OperationFault, "the query shows a fault its source does not have");
        AssertOneDefect(reports, defect, 1);
    }

    /// <summary>
    /// A dictionary kept eventually consistent on a synchronization context, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change heard behind it, and is a copy of its source with its source's fault after its next change (review of D, finding 2)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingAnEventualDictionarysContextsChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableDictionary<int, string> { { 0, "zero" } };
        var context = new RefusingContext(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyDictionary(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContextEventually(context);
        using var defect = new DefectApplyingOne(synchronized);
        var announced = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)synchronized).CollectionChanged += (_, e) => announced.Add(e.Action);
        Assert.IsNull(Caught(() => source.Add(1, "one")));
        Assert.IsNull(Caught(() => source.Add(2, "two")));
        Assert.IsNotNull(synchronized.OperationFault, "the dictionary does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(3, "three")));
        CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, synchronized.Keys.ToArray());
        Assert.IsNull(synchronized.OperationFault, "the dictionary shows a fault its source does not have");
        CollectionAssert.AreEqual(new[] { NotifyCollectionChangedAction.Reset }, announced, "the dictionary announced a change heard before the defect, or no copy of its source");
        AssertOneDefect(reports, defect, 1);
    }

    /// <summary>
    /// A query kept eventually consistent by a synchronization callback, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change its loop took behind it, and is a copy of its source with its source's fault after its next change (review of D, finding 2)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingAnEventualCallbacksChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var context = new object();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallbackEventually(context, Locking);
        using var defect = new DefectApplyingOne(synchronized);
        lock (context)
        {
            Assert.IsNull(Caught(() => source.Add(1)));
            Assert.IsNull(Caught(() => source.Add(2)));
        }
        AssertEventually(() => synchronized.OperationFault is not null, () => $"the query does not show itself out of step; the reports were {Described(reports)}");
        Assert.IsNull(Caught(() => source.Add(3)));
        AssertEventually(() => Held(synchronized, context) == "0,1,2,3" && synchronized.OperationFault is null, () => $"the query holds [{Held(synchronized, context)}] with the fault {synchronized.OperationFault}; the reports were {Described(reports)}");
        AssertOneDefect(reports, defect, 0);
    }

    /// <summary>
    /// A query kept eventually consistent under a sync root, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change its loop took behind it, and is a copy of its source with its source's fault after its next change (review of D, finding 2)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingAnEventualSyncRootsChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var syncRoot = new object();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSyncRootEventually(syncRoot);
        using var defect = new DefectApplyingOne(synchronized);
        lock (syncRoot)
        {
            Assert.IsNull(Caught(() => source.Add(1)));
            Assert.IsNull(Caught(() => source.Add(2)));
        }
        AssertEventually(() => synchronized.OperationFault is not null, () => $"the query does not show itself out of step; the reports were {Described(reports)}");
        Assert.IsNull(Caught(() => source.Add(3)));
        AssertEventually(() => Held(synchronized, syncRoot) == "0,1,2,3" && synchronized.OperationFault is null, () => $"the query holds [{Held(synchronized, syncRoot)}] with the fault {synchronized.OperationFault}; the reports were {Described(reports)}");
        AssertOneDefect(reports, defect, 0);
    }

    /// <summary>
    /// A query kept consistent under a sync root, applying one of whose changes fails, reports the defect, shows itself out of step, passes over the change heard behind it, and is a copy of its source with its source's fault after its next change (review of D, findings 3 and 4)
    /// </summary>
    [TestMethod]
    public void ADefectApplyingASyncRootsChangeIsReportedAndWhatWasHeardBeforeItIsPassedOverForACopy()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var syncRoot = new object();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSyncRoot(syncRoot);
        using var defect = new DefectApplyingOne(synchronized);
        Task<Exception?> adding1, adding2;
        lock (syncRoot)
        {
            adding1 = Task.Run(() => OffContext(() => source.Add(1)));
            AssertEventually(() => PendingCount(synchronized) == 1, () => "the change bringing 1 was not queued");
            adding2 = Task.Run(() => OffContext(() => source.Add(2)));
            AssertEventually(() => PendingCount(synchronized) == 2, () => "the change bringing 2 was not queued behind it");
        }
        Assert.IsNull(adding1.Result);
        Assert.IsNull(adding2.Result);
        Assert.IsNotNull(synchronized.OperationFault, "the query does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(3)));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, synchronized.ToArray());
        Assert.IsNull(synchronized.OperationFault, "the query shows a fault its source does not have");
        AssertOneDefect(reports, defect, 0);
    }

    /// <summary>
    /// A synchronization callback which runs the access method it is given and then throws, the number of times specified first
    /// </summary>
    public sealed class ThrowingAfterCallback(int throws)
    {
        int throws = throws;

        public object Gate { get; } = new();

        public int Thrown { get; private set; }

        public void Synchronize(IEnumerable collection, object context, Action accessMethod, bool writeAccess)
        {
            lock (Gate)
                accessMethod();
            if (Interlocked.Decrement(ref throws) >= 0)
            {
                ++Thrown;
                throw new SynchronizationRefusedException();
            }
        }
    }

    /// <summary>
    /// A synchronization context which runs what is posted to it later, on threads of the pool, several at once where several are posted
    /// </summary>
    public sealed class PoolContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            ThreadPool.QueueUserWorkItem(_ => d(state));

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    static List<int> HeardAdded(INotifyCollectionChanged query)
    {
        var heard = new List<int>();
        query.CollectionChanged += (_, e) =>
        {
            lock (heard)
                heard.AddRange(e.NewItems!.Cast<int>());
        };
        return heard;
    }

    static void AssertNoReports(List<CollectionObserverUnhandledExceptionEventArgs> reports)
    {
        lock (reports)
            Assert.AreEqual(0, reports.Count, Described(reports));
    }

    /// <summary>
    /// A query kept eventually consistent on a synchronization context which refuses the post of its source's fault once reports the refusal, and applies the source's current fault with its next drain (review of D, finding 6)
    /// </summary>
    [TestMethod]
    public void AnEventualContextWhichRefusesThePostOfAFaultIsReportedAndTheFaultIsAppliedNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<TestPerson>([new TestPerson("John")]);
        var context = new RefusingContext(0);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var whereQuery = sourceQuery.ObserveWhere(person => person.Name!.Length == 4);
        using var synchronized = whereQuery.ObserveUsingSynchronizationContextEventually(context);
        Assert.IsNull(synchronized.OperationFault);
        context.Refuse(1);
        var thrown = Caught(() => source.Add(new TestPerson()));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.IsNotNull(whereQuery.OperationFault, "the source did not fault, so this row does not try what it is for");
        Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
        Assert.IsNull(synchronized.OperationFault, "the post refused was not the fault's, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, context);
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Jane"))));
        Assert.IsNotNull(synchronized.OperationFault, "the query's fault was not applied at its next drain");
    }

    /// <summary>
    /// A dictionary kept eventually consistent on a synchronization context which refuses the post of its source's fault once reports the refusal, and applies the source's current fault with its next drain (review of D, finding 6)
    /// </summary>
    [TestMethod]
    public void AnEventualDictionarysContextWhichRefusesThePostOfAFaultIsReportedAndTheFaultIsAppliedNextTime()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableDictionary<int, string?> { { 1, "one" } };
        var context = new RefusingContext(0);
        using var sourceQuery = collectionObserver.ObserveReadOnlyDictionary(source);
        using var whereQuery = sourceQuery.ObserveWhere((key, value) => value!.Length > 0);
        using var synchronized = whereQuery.ObserveUsingSynchronizationContextEventually(context);
        Assert.IsNull(synchronized.OperationFault);
        context.Refuse(1);
        var thrown = Caught(() => source.Add(2, null));
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.IsNotNull(whereQuery.OperationFault, "the source did not fault, so this row does not try what it is for");
        Assert.AreEqual(1, context.Refused, "the context refused nothing, so this row does not try what it is for");
        Assert.IsNull(synchronized.OperationFault, "the post refused was not the fault's, so this row does not try what it is for");
        AssertOneSynchronizationReport(reports, context);
        Assert.IsNull(Caught(() => source.Add(3, "three")));
        Assert.IsNotNull(synchronized.OperationFault, "the dictionary's fault was not applied at its next drain");
    }

    /// <summary>
    /// A query kept eventually consistent by a synchronization callback which refused a delivery is a copy of its source after its source resets (review of D, finding 6)
    /// </summary>
    [TestMethod]
    public void AnEventualCallbacksResetIsDeliveredAfterADeliveryItRefused()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var callback = new RefusingCallback(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallbackEventually(new object(), callback.Synchronize);
        Assert.IsNull(Caught(() => source.Add(1)));
        AssertEventually(() => callback.Refused == 1, () => "the callback refused nothing, so this row does not try what it is for");
        Assert.IsNull(Caught(() => source.Reset([5, 6])));
        AssertEventually(() => Held(synchronized, callback.Gate) == "5,6", () => $"the query holds [{Held(synchronized, callback.Gate)}]; the reports were {Described(reports)}");
        AssertOneSynchronizationReport(reports, callback);
    }

    /// <summary>
    /// A query kept consistent by a synchronization callback which throws once after running its access method reports the throw and applies each change once (review of D, finding 6)
    /// </summary>
    [TestMethod]
    public void ACallbackWhichThrowsAfterApplyingIsReportedAndAppliesEachChangeOnce()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        var callback = new ThrowingAfterCallback(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallback(new object(), callback.Synchronize);
        Assert.IsNull(Caught(() => source.Add(1)));
        Assert.AreEqual(1, callback.Thrown, "the callback threw nothing, so this row does not try what it is for");
        Assert.IsNull(Caught(() => source.Add(2)));
        CollectionAssert.AreEqual(new[] { 1, 2 }, synchronized.ToArray());
        AssertOneSynchronizationReport(reports, callback);
    }

    /// <summary>
    /// A query kept eventually consistent by a synchronization callback which throws once after running its access method reports the throw and applies each change once (review of D, finding 6)
    /// </summary>
    [TestMethod]
    public void AnEventualCallbackWhichThrowsAfterApplyingIsReportedAndAppliesEachChangeOnce()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        var callback = new ThrowingAfterCallback(1);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallbackEventually(new object(), callback.Synchronize);
        var heard = HeardAdded(synchronized);
        Assert.IsNull(Caught(() => source.Add(1)));
        AssertEventually(() => callback.Thrown == 1, () => "the callback threw nothing, so this row does not try what it is for");
        Assert.IsNull(Caught(() => source.Add(2)));
        AssertEventually(() => { lock (callback.Gate) return synchronized.Count == 2; }, () => $"the query holds [{Held(synchronized, callback.Gate)}]");
        Assert.IsNull(Caught(() => source.Add(3)));
        AssertEventually(() => { lock (callback.Gate) return synchronized.Count == 3; }, () => $"the query holds [{Held(synchronized, callback.Gate)}]");
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, synchronized.ToArray());
        lock (heard)
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, heard);
        AssertOneSynchronizationReport(reports, callback);
    }

    /// <summary>
    /// A query kept eventually consistent on a synchronization context which runs what is posted later, on several threads at once, delivers every change of its source once and in order (review of D, finding 6)
    /// </summary>
    [TestMethod]
    public void AnEventualContextWhichRunsWhatIsPostedOnSeveralThreadsDeliversEveryChangeInOrder()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContextEventually(new PoolContext());
        var heard = HeardAdded(synchronized);
        var expected = Enumerable.Range(0, 500).ToArray();
        foreach (var element in expected)
            source.Add(element);
        AssertEventually(() => { lock (heard) return heard.Count >= expected.Length; }, () => $"{heard.Count} of {expected.Length} changes were delivered; the reports were {Described(reports)}");
        lock (heard)
            CollectionAssert.AreEqual(expected, heard);
        CollectionAssert.AreEqual(expected, synchronized.ToArray());
        AssertNoReports(reports);
    }

    /// <summary>
    /// A query kept eventually consistent on a synchronization context which runs what is posted at once delivers a change its own handler caused after every handler has heard the change that caused it
    /// </summary>
    [TestMethod]
    public void AnEventualContextsChangeCausedByAHandlerOfItsOwnIsDeliveredAfterTheChangeThatCausedIt()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationContextEventually(new RefusingContext(0));
        synchronized.CollectionChanged += (_, e) =>
        {
            if (e.NewItems is [1])
                source.Add(2);
        };
        var heard = HeardAdded(synchronized);
        Assert.IsNull(Caught(() => source.Add(1)));
        CollectionAssert.AreEqual(new[] { 1, 2 }, heard);
        CollectionAssert.AreEqual(new[] { 1, 2 }, synchronized.ToArray());
        AssertNoReports(reports);
    }

    /// <summary>
    /// A query kept eventually consistent by a synchronization callback which runs the access method later, on several threads at once, delivers every change of its source once and in order (review of D, finding 7)
    /// </summary>
    [TestMethod]
    public void AnEventualCallbackWhichRunsTheAccessMethodLaterOnSeveralThreadsDeliversEveryChangeInOrder()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSynchronizationCallbackEventually(new object(), (collection, context, accessMethod, writeAccess) => ThreadPool.QueueUserWorkItem(_ => accessMethod()));
        var heard = HeardAdded(synchronized);
        var expected = Enumerable.Range(0, 500).ToArray();
        foreach (var element in expected)
            source.Add(element);
        AssertEventually(() => { lock (heard) return heard.Count >= expected.Length; }, () => $"{heard.Count} of {expected.Length} changes were delivered; the reports were {Described(reports)}");
        lock (heard)
            CollectionAssert.AreEqual(expected, heard);
        CollectionAssert.AreEqual(expected, synchronized.ToArray());
        AssertNoReports(reports);
    }

    /// <summary>
    /// Makes the first apply, by the query specified, of each element added for which the test given holds throw, standing for a defect of the library, until disposed of
    /// </summary>
    public sealed class DefectApplying :
        IDisposable
    {
        public DefectApplying(object query, Func<object?, bool> fails)
        {
            var applies = Inner(query);
            var failed = new HashSet<object>();
            applyingSeam.SetValue(null, (Action<object, object>)((applying, change) =>
            {
                if (!ReferenceEquals(applying, applies) || change is not NotifyCollectionChangedEventArgs { Action: NotifyCollectionChangedAction.Add, NewItems: { } newItems })
                    return;
                foreach (var item in newItems)
                    if (item is not null && fails(item))
                        lock (failed)
                            if (failed.Add(item))
                            {
                                Interlocked.Increment(ref met);
                                throw new DefectException();
                            }
            }));
        }

        int met;

        public int Met =>
            Volatile.Read(ref met);

        public void Dispose() =>
            applyingSeam.SetValue(null, null);
    }

    /// <summary>
    /// A query kept consistent on a synchronization context, out of step after a defect, keeps showing that it is out of step though its source's fault changes, and shows its source's fault once it is a copy of its source again (review of finding 2, F3)
    /// </summary>
    [TestMethod]
    public void AContextsQueryOutOfStepShowsItsSourcesFaultOnlyOnceItIsACopyAgain()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<TestPerson>([new TestPerson("John")]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var whereQuery = sourceQuery.ObserveWhere(person => person.Name!.Length == 4);
        using var synchronized = whereQuery.ObserveUsingSynchronizationContext(new RefusingContext(0));
        using var defect = new DefectApplying(synchronized, item => item is TestPerson { Name: "Bugg" });
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Bugg"))));
        Assert.AreEqual(1, defect.Met, "nothing failed, so this row does not try what it is for");
        var outOfStep = synchronized.OperationFault;
        Assert.IsNotNull(outOfStep, "the query does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(new TestPerson())));
        Assert.IsNotNull(whereQuery.OperationFault, "the source did not fault, so this row does not try what it is for");
        Assert.AreSame(outOfStep, synchronized.OperationFault, "the query out of step shows its source's fault before it is a copy of its source again");
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Jane"))));
        Assert.AreSame(whereQuery.OperationFault, synchronized.OperationFault, "the query put right does not show its source's fault");
        CollectionAssert.AreEqual(whereQuery.ToArray(), synchronized.ToArray());
    }

    /// <summary>
    /// A query kept eventually consistent by a synchronization callback, out of step after a defect, keeps showing that it is out of step though its source's fault changes, and shows its source's fault once it is a copy of its source again (review of finding 2, F3)
    /// </summary>
    [TestMethod]
    public void AnEventualCallbacksQueryOutOfStepShowsItsSourcesFaultOnlyOnceItIsACopyAgain()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<TestPerson>([new TestPerson("John")]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var whereQuery = sourceQuery.ObserveWhere(person => person.Name!.Length == 4);
        using var synchronized = whereQuery.ObserveUsingSynchronizationCallbackEventually(new object(), Locking);
        using var defect = new DefectApplying(synchronized, item => item is TestPerson { Name: "Bugg" });
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Bugg"))));
        AssertEventually(() => synchronized.OperationFault is not null, () => $"the query does not show itself out of step; the reports were {Described(reports)}");
        Assert.AreEqual(1, defect.Met, "nothing failed, so this row does not try what it is for");
        var outOfStep = synchronized.OperationFault;
        Assert.IsNull(Caught(() => source.Add(new TestPerson())));
        Assert.IsNotNull(whereQuery.OperationFault, "the source did not fault, so this row does not try what it is for");
        Assert.AreSame(outOfStep, synchronized.OperationFault, "the query out of step shows its source's fault before it is a copy of its source again");
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Jane"))));
        AssertEventually(() => ReferenceEquals(whereQuery.OperationFault, synchronized.OperationFault), () => $"the query put right shows {synchronized.OperationFault} in place of its source's fault");
        CollectionAssert.AreEqual(whereQuery.ToArray(), synchronized.ToArray());
    }

    /// <summary>
    /// A query kept consistent under a sync root, out of step after a defect, keeps showing that it is out of step though its source's fault changes, and shows its source's fault once it is a copy of its source again (review of finding 2, F3)
    /// </summary>
    [TestMethod]
    public void ASyncRootsQueryOutOfStepShowsItsSourcesFaultOnlyOnceItIsACopyAgain()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<TestPerson>([new TestPerson("John")]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var whereQuery = sourceQuery.ObserveWhere(person => person.Name!.Length == 4);
        using var synchronized = whereQuery.ObserveUsingSyncRoot(new object());
        using var defect = new DefectApplying(synchronized, item => item is TestPerson { Name: "Bugg" });
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Bugg"))));
        Assert.AreEqual(1, defect.Met, "nothing failed, so this row does not try what it is for");
        var outOfStep = synchronized.OperationFault;
        Assert.IsNotNull(outOfStep, "the query does not show itself out of step");
        Assert.IsNull(Caught(() => source.Add(new TestPerson())));
        Assert.IsNotNull(whereQuery.OperationFault, "the source did not fault, so this row does not try what it is for");
        Assert.AreSame(outOfStep, synchronized.OperationFault, "the query out of step shows its source's fault before it is a copy of its source again");
        Assert.IsNull(Caught(() => source.Add(new TestPerson("Jane"))));
        Assert.AreSame(whereQuery.OperationFault, synchronized.OperationFault, "the query put right does not show its source's fault");
        CollectionAssert.AreEqual(whereQuery.ToArray(), synchronized.ToArray());
    }

    /// <summary>
    /// A query kept consistent under a sync root, which applies the copy that puts it right and then fails on a change after it, stays out of step through a later apply which finds nothing to apply (review of finding 2, F1)
    /// </summary>
    [TestMethod]
    public void ASyncRootsCopyFollowedByAFailureInTheSameApplyLeavesTheQueryOutOfStep()
    {
        var (collectionObserver, reports) = Observed();
        var source = new ObservableRangeCollection<int>([0]);
        var syncRoot = new object();
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var synchronized = sourceQuery.ObserveUsingSyncRoot(syncRoot);
        using var defect = new DefectApplying(synchronized, item => item is 1 or 4);
        Assert.IsNull(Caught(() => source.Add(1)));
        Assert.IsNotNull(synchronized.OperationFault, "the query does not show itself out of step");
        Task<Exception?> adding3, adding4;
        lock (syncRoot)
        {
            adding3 = Task.Run(() => OffContext(() => source.Add(3)));
            AssertEventually(() => PendingCount(synchronized) == 1, () => "the copy taken for the change bringing 3 was not queued");
            adding4 = Task.Run(() => OffContext(() => source.Add(4)));
            AssertEventually(() => PendingCount(synchronized) == 2, () => "the change bringing 4 was not queued behind it");
        }
        Assert.IsNull(adding3.Result);
        Assert.IsNull(adding4.Result);
        Assert.AreEqual(2, defect.Met, "the change bringing 4 did not fail, so this row does not try what it is for");
        Assert.IsNotNull(synchronized.OperationFault, "the query whose last apply failed shows its source's fault");
        Assert.IsNull(Caught(() => source.Add(5)));
        CollectionAssert.AreEqual(new[] { 0, 1, 3, 4, 5 }, synchronized.ToArray());
        Assert.IsNull(synchronized.OperationFault, "the query put right shows a fault its source does not have");
    }
}
