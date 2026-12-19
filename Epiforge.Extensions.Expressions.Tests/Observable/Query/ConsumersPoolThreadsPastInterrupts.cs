namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A consumer's own work on the thread pool, a task, calling into the library where a handler of the consumer's meets an interrupt, which is given back as the consumer would have met it without the library: thrown out of a call which may throw, met and reported where the call is to throw nothing or is a change of a source, which has others yet to tell of the change, and never left set on the pool's thread for the pool's own waits or an unrelated work item to meet
/// </summary>
[TestClass]
public class ConsumersPoolThreadsPastInterrupts
{
    static readonly string[] Shapes = ["a query", "an observation"];

    static IEnumerable<object[]> ShapesAndInterrupts =>
        Shapes.SelectMany(shape => new[] { "its thread interrupted, a handler waits", "a handler throws an interrupt no thread was sent" }.Select(how => new object[] { shape, how }));

    /// <summary>
    /// Counts the work items run on the specified thread of the pool which met an interrupt set on it, queuing work until one runs there or so many tries have gone
    /// </summary>
    static int InterruptsLeftOn(Thread pool)
    {
        var found = 0;
        for (var tries = 0; tries < 400 && Volatile.Read(ref found) == 0; ++tries)
        {
            using var ran = new ManualResetEventSlim();
            for (var i = 0; i < 8; ++i)
                ThreadPool.UnsafeQueueUserWorkItem(_ =>
                {
                    if (Thread.CurrentThread != pool)
                        return;
                    try
                    {
                        Thread.Sleep(0);
                        Thread.Sleep(1);
                    }
                    catch (ThreadInterruptedException)
                    {
                        Interlocked.Increment(ref found);
                    }
                    ran.Set();
                }, null);
            ran.Wait(20);
        }
        return found;
    }

    /// <summary>
    /// A task changes a source of a query or an observation, a handler of whose changes meets an interrupt, by waiting once its thread is interrupted or by throwing one no thread was sent; the change throws nothing, so that the source goes on to tell whatever else hears it, the interrupt is reported once, and the pool's thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ShapesAndInterrupts))]
    public void AnInterruptAHandlerMeetsAsAConsumersTaskChangesASourceIsReportedAndTheChangeThrowsNothing(string shape, string how)
    {
        var reports = new ConcurrentQueue<Exception>();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true });
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        expressionObserver.UnhandledException += (_, e) =>
        {
            if (e.Kind != ObserverFaultKind.Interrupt)
                return;
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        var list = new ObservableRangeCollection<int>([1, 2, 3]);
        var item = new InterruptedPlays.Item(1);
        var throws = how.StartsWith("a handler throws", StringComparison.Ordinal);
        void handler()
        {
            if (throws)
                throw new ThreadInterruptedException("the consumer's own");
            Thread.Sleep(10);
        }
        using var root = observer.ObserveReadOnlyList(list);
        IDisposable made;
        if (shape == "a query")
        {
            var query = root.ObserveSelect(x => x * 2);
            query.CollectionChanged += (_, _) => handler();
            made = query;
        }
        else
        {
            var observation = observer.ExpressionObserver.Observe(() => item.Rank);
            observation.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IObservableExpression<int>.Evaluation))
                    handler();
            };
            made = observation;
        }
        Thread? pool = null;
        var task = Task.Run(() =>
        {
            pool = Thread.CurrentThread;
            if (!throws)
                Thread.CurrentThread.Interrupt();
            if (shape == "a query")
                list.Add(4);
            else
                item.Rank = 2;
        });
        Assert.IsTrue(((IAsyncResult)task).AsyncWaitHandle.WaitOne(5000), "the task never ended");
        var left = InterruptsLeftOn(pool!);
        made.Dispose();
        Assert.AreEqual(TaskStatus.RanToCompletion, task.Status, $"the change threw {task.Exception?.InnerException}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        Assert.AreEqual(1, reports.Count, $"reported: {string.Join("; ", reports.Select(report => report.GetType().Name))}");
        Assert.IsInstanceOfType<ThreadInterruptedException>(reports.Single().InnerException);
    }

    /// <summary>
    /// A task disposes of a query or an observation, a handler of whose disposal meets an interrupt, by waiting once its thread is interrupted or by throwing one no thread was sent; the disposal throws nothing, the interrupt is reported as a fault, and the pool's thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ShapesAndInterrupts))]
    public void AnInterruptAHandlerMeetsAsAConsumersTaskDisposesIsReportedAndLeavesThePoolUninterrupted(string shape, string how)
    {
        var reports = new ConcurrentQueue<Exception>();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true });
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        expressionObserver.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue(e.Exception);
        };
        var list = new ObservableRangeCollection<int>([1, 2, 3]);
        var item = new InterruptedPlays.Item(1);
        var throws = how.StartsWith("a handler throws", StringComparison.Ordinal);
        using var root = observer.ObserveReadOnlyList(list);
        IDisposable made = shape == "a query" ? root.ObserveSelect(x => x * 2) : observer.ExpressionObserver.Observe(() => item.Rank);
        ((INotifyDisposed)made).Disposed += (_, _) =>
        {
            if (throws)
                throw new ThreadInterruptedException("the consumer's own");
            Thread.Sleep(10);
        };
        Thread? pool = null;
        var task = Task.Run(() =>
        {
            pool = Thread.CurrentThread;
            if (!throws)
                Thread.CurrentThread.Interrupt();
            made.Dispose();
        });
        Assert.IsTrue(((IAsyncResult)task).AsyncWaitHandle.WaitOne(5000), "the task never ended");
        var left = InterruptsLeftOn(pool!);
        Assert.AreEqual(TaskStatus.RanToCompletion, task.Status, $"the disposal threw {task.Exception?.InnerException?.GetType().Name}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        Assert.AreEqual(1, reports.Count, $"reported: {string.Join("; ", reports.Select(report => report.GetType().Name))}");
        Assert.IsTrue(reports.Single() is ThreadInterruptedException || reports.Single().InnerException is ThreadInterruptedException, $"reported {reports.Single()}");
    }

    /// <summary>
    /// A source whose handler of property changes refuses, once, by throwing an interrupt no thread was sent, as the library adds it
    /// </summary>
    sealed class RefusingOnce :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;
        int refused;

        public int Rank { get; set; } = 1;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Interlocked.Exchange(ref refused, 1) == 0)
                    throw new ThreadInterruptedException("the consumer's own, from an event accessor");
                propertyChanged += value;
            }
            remove => propertyChanged -= value;
        }
    }

    static CollectionObserver ReportingObserver(ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)> reports, out ExpressionObserver expressionObserver, Action<CollectionObserverUnhandledExceptionEventArgs>? handling = null, bool observesElementsDirectly = true, bool isAccelerated = true)
    {
        expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly, UseObservationAcceleration = isAccelerated });
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue((e.Kind, e.Exception));
            handling?.Invoke(e);
        };
        expressionObserver.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue((e.Kind, e.Exception));
        };
        return observer;
    }

    /// <summary>
    /// A task changes a source, a handler of whose query changes another source, inside the library's raise of the first change, a handler of the second's query throwing an interrupt no thread was sent; the inner change, a call inside another, throws and reports nothing, so the outer handler goes on, the outer change throws nothing and reports the interrupt once, both queries are copies of their sources, and the pool's thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    public void AnInterruptMetInACallInsideAnotherIsReportedOnceByTheOuterCall()
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        var observer = ReportingObserver(reports, out _);
        var outer = new ObservableRangeCollection<int>([1, 2, 3]);
        var inner = new ObservableRangeCollection<int>([1]);
        using var outerRoot = observer.ObserveReadOnlyList(outer);
        using var outerQuery = outerRoot.ObserveSelect(x => x * 2);
        using var innerRoot = observer.ObserveReadOnlyList(inner);
        using var innerQuery = innerRoot.ObserveSelect(x => x * 3);
        var innerReturned = false;
        outerQuery.CollectionChanged += (_, _) =>
        {
            inner.Add(2);
            innerReturned = true;
        };
        innerQuery.CollectionChanged += (_, _) => throw new ThreadInterruptedException("the consumer's own");
        Thread? pool = null;
        var task = Task.Run(() =>
        {
            pool = Thread.CurrentThread;
            outer.Add(4);
        });
        Assert.IsTrue(((IAsyncResult)task).AsyncWaitHandle.WaitOne(5000), "the task never ended");
        var left = InterruptsLeftOn(pool!);
        Assert.IsTrue(innerReturned, "the inner change threw out of the library's raise of the outer one");
        Assert.AreEqual(TaskStatus.RanToCompletion, task.Status, $"the outer change threw {task.Exception?.InnerException}");
        CollectionAssert.AreEqual(outer.Select(x => x * 2).ToList(), outerQuery.ToList());
        CollectionAssert.AreEqual(inner.Select(x => x * 3).ToList(), innerQuery.ToList());
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        AssertReportedOnce(reports);
    }

    /// <summary>
    /// A task makes an observation of a source whose accessor throws an interrupt no thread was sent as the library adds its handler, a make which has nothing to report through until the observation exists, and then reads the observation; the read, which owes nothing itself, throws nothing, and reports what the make left owed, once, as an interrupt left by an earlier call, and the pool's thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    public void AnInterruptAnEarlierCallLeftOwedIsReportedByTheNextCallRatherThanThrownOutOfIt()
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        ReportingObserver(reports, out var expressionObserver);
        var source = new RefusingOnce();
        Thread? pool = null;
        IObservableExpression<int>? observation = null;
        var task = Task.Run(() =>
        {
            pool = Thread.CurrentThread;
            observation = expressionObserver.Observe(() => source.Rank);
            _ = observation.Evaluation;
        });
        Assert.IsTrue(((IAsyncResult)task).AsyncWaitHandle.WaitOne(5000), "the task never ended");
        var left = InterruptsLeftOn(pool!);
        observation?.Dispose();
        Assert.AreEqual(TaskStatus.RanToCompletion, task.Status, $"the task threw {task.Exception?.InnerException}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        var interrupts = reports.Where(report => report.Kind == ObserverFaultKind.Interrupt).ToList();
        Assert.AreEqual(1, interrupts.Count, $"reported: {string.Join("; ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}"))}");
        Assert.IsInstanceOfType<ThreadInterruptedException>(interrupts[0].Exception.InnerException);
        StringAssert.Contains(interrupts[0].Exception.Message, "left owed by an earlier call");
    }

    /// <summary>
    /// A source which, once told to, announces a reset and, read again, first changes another source and then throws an exception of its own
    /// </summary>
    sealed class ThrowingOnReread(Action before, Exception thrown) :
        IReadOnlyList<int>,
        INotifyCollectionChanged
    {
        bool throws;

        public int this[int index] =>
            index == 0 ? 1 : throw new ArgumentOutOfRangeException(nameof(index));

        public int Count =>
            1;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public IEnumerator<int> GetEnumerator()
        {
            if (throws)
            {
                before();
                throw thrown;
            }
            return ((IEnumerable<int>)[1]).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public void Reset()
        {
            throws = true;
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    /// <summary>
    /// A task resets a source which, read again by its query, first changes another source, a handler of whose query throws an interrupt no thread was sent, the inner change a call inside the reset which leaves the interrupt owed, and then throws an exception of its own, which the reset throws; that exception goes on out of the task's call whatever the handler of the interrupt's report does, the interrupt is reported once rather than lost or thrown in its place, and the pool's thread is left with no interrupt set; a report whose handler throws is thrown on the thread pool, as any is, and one whose handler meets an interrupt is not, the report having reached it
    /// </summary>
    [TestMethod]
    [DataRow("marks it handled")]
    [DataRow("throws once it has marked it handled")]
    [DataRow("meets an interrupt once it has marked it handled")]
    public void AnInterruptOwedAsACallEndsByThrowingAnotherExceptionIsReportedAndTheOtherGoesOn(string reportsHandler)
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        var handlerThrew = new InvalidOperationException("the report's handler's own");
        var observer = ReportingObserver(reports, out _, e =>
        {
            if (e.Kind != ObserverFaultKind.Interrupt)
                return;
            if (reportsHandler.StartsWith("throws", StringComparison.Ordinal))
                throw handlerThrew;
            if (reportsHandler.StartsWith("meets", StringComparison.Ordinal))
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(1);
            }
        });
        using var unhandled = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.Interrupt);
        var inner = new ObservableRangeCollection<int>([1]);
        using var innerRoot = observer.ObserveReadOnlyList(inner);
        using var innerQuery = innerRoot.ObserveSelect(x => x * 3);
        innerQuery.CollectionChanged += (_, _) => throw new ThreadInterruptedException("the consumer's own");
        var thrown = new InvalidOperationException("the source's own, as it is read again");
        var innerChanged = false;
        var source = new ThrowingOnReread(() =>
        {
            inner.Add(2);
            innerChanged = true;
        }, thrown);
        using var root = observer.ObserveReadOnlyList(source);
        using var query = root.ObserveSelect(x => x * 2);
        Thread? pool = null;
        var task = Task.Run(() =>
        {
            pool = Thread.CurrentThread;
            source.Reset();
        });
        Assert.IsTrue(((IAsyncResult)task).AsyncWaitHandle.WaitOne(5000), "the task never ended");
        var left = InterruptsLeftOn(pool!);
        Assert.IsTrue(innerChanged, "the source was never read again, so this row proves nothing");
        Assert.AreEqual(TaskStatus.Faulted, task.Status, "the reset threw nothing");
        Assert.AreSame(thrown, task.Exception!.InnerException, $"the reset threw {task.Exception.InnerException}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        var interrupts = reports.Where(report => report.Kind == ObserverFaultKind.Interrupt).ToList();
        Assert.AreEqual(1, interrupts.Count, $"reported: {string.Join("; ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}"))}");
        Assert.IsInstanceOfType<ThreadInterruptedException>(interrupts[0].Exception.InnerException);
        Assert.AreEqual(reportsHandler.StartsWith("throws", StringComparison.Ordinal) ? 1 : 0, unhandled.Reports.Count, "a report was thrown on the thread pool as it should not have been, or was not as it should have been");
    }

    sealed class InterruptedDisposal :
        IAsyncDisposable
    {
        public static int Begun;

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref Begun);
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(1);
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// An observation made with a value disposed of asynchronously, and waited for, is disposed of by a thread with a synchronization context, so that the value's disposal begins on a thread of the pool, where an interrupt meets it at once; the disposal is reported once, as the value's, holding the interrupt, the disposal throws nothing, and the disposing thread is not interrupted
    /// </summary>
    [TestMethod]
    public void AnInterruptAsAValuesAsyncDisposalBeginsOnThePoolIsReportedAsTheDisposals()
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { BlockOnAsyncDisposal = true });
        expressionObserver.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue((e.Kind, e.Exception));
        };
        InterruptedDisposal.Begun = 0;
        var observation = expressionObserver.Observe(() => new InterruptedDisposal());
        Exception? disposerThrew = null;
        var disposerInterrupted = false;
        var disposer = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
            try
            {
                observation.Dispose();
            }
            catch (Exception ex)
            {
                disposerThrew = ex;
            }
            try
            {
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                disposerInterrupted = true;
            }
        });
        disposer.Start();
        Assert.IsTrue(disposer.Join(10000), "the disposal never ended");
        Assert.AreEqual(1, InterruptedDisposal.Begun, "the value's disposal was not begun once, so this row proves nothing");
        Assert.IsNull(disposerThrew, $"the disposal threw {disposerThrew}");
        Assert.IsFalse(disposerInterrupted, "the disposing thread was interrupted");
        Assert.AreEqual(1, reports.Count, $"reported: {string.Join("; ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}"))}");
        Assert.AreEqual(ObserverFaultKind.ValueDisposal, reports.Single().Kind);
        Assert.IsTrue(reports.Single().Exception is ThreadInterruptedException || reports.Single().Exception.InnerException is ThreadInterruptedException || reports.Single().Exception is AggregateException { InnerException: ThreadInterruptedException }, $"reported {reports.Single().Exception}");
    }

    /// <summary>
    /// An element whose rank is announced
    /// </summary>
    sealed class Ranked :
        INotifyPropertyChanged
    {
        int rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A task changes an element a filter observes, its query's handler meeting an interrupt of the task's thread; a thread of the task's own sees the interrupt at its next wait, and nothing is reported; on a thread of the pool the change throws nothing, the interrupt is reported once, and the thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    [DataRow(true, KindsOfThread.ThePools)]
    [DataRow(false, KindsOfThread.ThePools)]
    [DataRow(true, KindsOfThread.ItsOwn)]
    [DataRow(false, KindsOfThread.ItsOwn)]
    public void AnInterruptAHandlerMeetsAsAConsumersTaskChangesAnElementReachesAThreadOfTheTasksOwnAndIsReportedOnThePools(bool observesElementsDirectly, string thread)
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        observer.UnhandledException += (_, e) =>
        {
            if (e.Kind != ObserverFaultKind.Interrupt)
                return;
            e.Handled = true;
            reports.Enqueue((e.Kind, e.Exception));
        };
        var element = new Ranked();
        var elements = new ObservableRangeCollection<Ranked>([element]);
        using var root = observer.ObserveReadOnlyList(elements);
        using var query = root.ObserveWhere(e => e.Rank > 0);
        query.CollectionChanged += (_, _) =>
        {
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(10);
        };
        Thread? ranOn = null;
        var ranOnThePool = false;
        ThreadInterruptedException? seen = null;
        var isPools = thread == KindsOfThread.ThePools;
        var task = Task.Factory.StartNew(() =>
        {
            ranOn = Thread.CurrentThread;
            ranOnThePool = ranOn.IsThreadPoolThread;
            try
            {
                element.Rank = 1;
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException interrupt)
            {
                seen = interrupt;
            }
        }, CancellationToken.None, isPools ? TaskCreationOptions.None : TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(((IAsyncResult)task).AsyncWaitHandle.WaitOne(5000), "the task never ended");
        Assert.AreEqual(isPools, ranOnThePool);
        var left = isPools ? InterruptsLeftOn(ranOn!) : 0;
        Assert.AreEqual(TaskStatus.RanToCompletion, task.Status, $"the task threw {task.Exception?.InnerException}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        Assert.AreEqual(1, query.Count);
        if (isPools)
        {
            Assert.IsNull(seen, "the task's thread saw the interrupt");
            AssertReportedOnce(reports);
        }
        else
        {
            Assert.IsNotNull(seen, "the task's thread never saw the interrupt");
            Assert.IsTrue(reports.IsEmpty, $"reported: {string.Join("; ", reports.Select(report => report.Kind))}");
        }
    }

    /// <summary>
    /// Does something as a task, yielding what it threw and how many later work items on its thread met an interrupt it left set there
    /// </summary>
    static (Exception? Threw, int Left) AsATask(Action act)
    {
        Thread? pool = null;
        var task = Task.Run(() =>
        {
            pool = Thread.CurrentThread;
            act();
        });
        Assert.IsTrue(((IAsyncResult)task).AsyncWaitHandle.WaitOne(5000), "the task never ended");
        return (task.Exception?.InnerException, InterruptsLeftOn(pool!));
    }

    /// <summary>
    /// Yields a handler which, the first time it is called, does something and then waits, its thread interrupted
    /// </summary>
    static Action InterruptedOnce(Action? before = null)
    {
        var isDone = false;
        return () =>
        {
            if (isDone)
                return;
            isDone = true;
            before?.Invoke();
            Thread.CurrentThread.Interrupt();
            Thread.Sleep(10);
        };
    }

    static void AssertReportedOnce(ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)> reports)
    {
        Assert.AreEqual($"{ObserverFaultKind.Interrupt}", string.Join("; ", reports.Select(report => report.Kind)));
        Assert.IsInstanceOfType<ThreadInterruptedException>(reports.Single().Exception.InnerException);
    }

    /// <summary>
    /// A task changes an element two filters of one observer observe, and an observation beside them, a handler of the first filter's meeting an interrupt of the task's thread; the change throws nothing, so that the element goes on to tell whatever else hears it, the second filter and the observation are right, the interrupt is reported once, and the pool's thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnInterruptMetAsAConsumersTaskChangesAnElementKeepsTheChangeFromNothingElseWhichHearsTheElement(bool observesElementsDirectly)
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        var observer = ReportingObserver(reports, out var expressionObserver, observesElementsDirectly: observesElementsDirectly);
        var element = new Ranked();
        using var root = observer.ObserveReadOnlyList(new ObservableRangeCollection<Ranked>([element]));
        using var first = root.ObserveWhere(e => e.Rank > 0);
        using var second = root.ObserveWhere(e => e.Rank > 0 && e.Rank < 10);
        using var observation = expressionObserver.Observe(e => e.Rank * 2, element);
        var meet = InterruptedOnce();
        first.CollectionChanged += (_, _) => meet();
        var (threw, left) = AsATask(() => element.Rank = 1);
        Assert.AreEqual("1, 1, 2", $"{first.Count}, {second.Count}, {observation.Evaluation.Result}");
        Assert.IsNull(threw, $"the change threw {threw}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        AssertReportedOnce(reports);
    }

    /// <summary>
    /// A task changes a list two observers observe, a handler of the first's query meeting an interrupt of the task's thread, and the list is then changed again; the first change throws nothing, so that the list goes on to tell the second observer, both queries hold what the list does after either change, the interrupt is reported once, and the pool's thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    [DataRow("an arrival")]
    [DataRow("a removal")]
    public void AnInterruptMetAsAConsumersTaskChangesAListKeepsTheChangeFromNoOtherObserverOfTheList(string change)
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        var list = new ObservableRangeCollection<int>([1, 2, 3]);
        using var firstRoot = ReportingObserver(reports, out _).ObserveReadOnlyList(list);
        using var first = firstRoot.ObserveSelect(x => x * 10);
        using var secondRoot = ReportingObserver(reports, out _).ObserveReadOnlyList(list);
        using var second = secondRoot.ObserveSelect(x => x * 10);
        var meet = InterruptedOnce();
        first.CollectionChanged += (_, _) => meet();
        string held() =>
            $"{string.Join(",", first)}; {string.Join(",", second)}";
        var (threw, left) = AsATask(() =>
        {
            if (change == "an arrival")
                list.Add(4);
            else
                list.RemoveAt(0);
        });
        var once = held();
        list.Add(5);
        Assert.AreEqual(change == "an arrival" ? "10,20,30,40; 10,20,30,40 then 10,20,30,40,50; 10,20,30,40,50" : "20,30; 20,30 then 20,30,50; 20,30,50", $"{once} then {held()}");
        Assert.IsNull(threw, $"the change threw {threw}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        AssertReportedOnce(reports);
    }

    static int Same(int value) =>
        value;

    /// <summary>
    /// A task changes what is observed, a handler disposing of everything which observes it and then meeting an interrupt of the task's thread; the change throws nothing, the interrupt is reported once, to the observer's own handler, though nothing is left of what heard the change, and the pool's thread is left with no interrupt set
    /// </summary>
    [TestMethod]
    [DataRow("an observation", true)]
    [DataRow("an observation", false)]
    [DataRow("two observations which share a part", true)]
    [DataRow("two observations which share a part", false)]
    [DataRow("a query", true)]
    [DataRow("a query", false)]
    public void AnInterruptMetOnceAHandlerHasDisposedOfWhatHeardTheChangeIsReported(string shape, bool isAccelerated)
    {
        var reports = new ConcurrentQueue<(ObserverFaultKind Kind, Exception Exception)>();
        var observer = ReportingObserver(reports, out var expressionObserver, isAccelerated: isAccelerated);
        var changed = new Ranked();
        var made = new List<IDisposable>();
        var meet = InterruptedOnce(() =>
        {
            foreach (var one in made)
                one.Dispose();
        });
        if (shape == "a query")
        {
            var root = observer.ObserveReadOnlyList(new ObservableRangeCollection<Ranked>([changed]));
            var query = root.ObserveWhere(e => e.Rank > 0);
            query.CollectionChanged += (_, _) => meet();
            made.AddRange([query, root]);
        }
        else
            for (var i = shape == "an observation" ? 1 : 0; i < 2; ++i)
            {
                var observation = expressionObserver.Observe((Ranked e) => e.Rank + Same(changed.Rank), new Ranked());
                observation.PropertyChanged += (_, _) => meet();
                made.Add(observation);
            }
        var (threw, left) = AsATask(() => changed.Rank = 1);
        Assert.IsNull(threw, $"the change threw {threw}");
        Assert.AreEqual(0, left, "the pool's thread was left interrupted");
        AssertReportedOnce(reports);
    }
}
