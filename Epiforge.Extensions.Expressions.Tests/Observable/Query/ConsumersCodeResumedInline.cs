namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A consumer's method which awaits something the consumer's own code completes as the library calls it goes on inside that call, on its thread, where it is a user of the library like any other
/// </summary>
[TestClass]
[DoNotParallelize]
public class ConsumersCodeResumedInline
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    sealed class Ranked(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public bool IsInterrupting;

        public int Rank
        {
            get
            {
                if (IsInterrupting)
                {
                    IsInterrupting = false;
                    Thread.CurrentThread.Interrupt();
                    Thread.Sleep(Timeout.Infinite);
                }
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Completing(Action complete) :
        Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            complete();
    }

    static readonly Assembly library = typeof(ExpressionObserverOptions).Assembly;

    /// <summary>
    /// Has the library do something as work of its own handed to a thread of the pool, as it tells of a deadlock
    /// </summary>
    static void HandOff(Action work) =>
        ThreadPool.UnsafeQueueUserWorkItem(_ => library.GetType("Epiforge.Extensions.Expressions.Observable.OwedInterrupts")!.GetMethod("HandedOff", BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(typeof(Action)).Invoke(null, [work, (Action<Action>)(static act => act()), false, null]), null);

    static CollectionObserver Observer(ConcurrentQueue<string> reports)
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true }));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind} {e.Exception}");
        };
        return observer;
    }

    /// <summary>
    /// A method resumed by what the library calls in the way specified changes an element, a getter of which meets an interrupt, which the method meets once where it goes on on a thread of its own, and which is reported once where it goes on on a thread of the pool; either way it finds its query right as it next reads it
    /// </summary>
    [TestMethod]
    [DataRow("a value's disposal", KindsOfThread.ThePools)]
    [DataRow("a report's handler", KindsOfThread.ItsOwn)]
    [DataRow("a report's handler", KindsOfThread.ThePools)]
    [DataRow("a report's handler on the pool", KindsOfThread.ThePools)]
    [DataRow("a deadlock's handler", KindsOfThread.ThePools)]
    [DataRow("a logger", KindsOfThread.ThePools)]
    [DataRow("an eventual query's callback", KindsOfThread.ThePools)]
    public void AMethodResumedInsideWhatTheLibraryCallsHasItsInterruptGivenBackOrReported(string resumedBy, string thread) =>
        KindsOfThread.Run(thread, () => ResumeAMethodInsideWhatTheLibraryCalls(resumedBy, thread == KindsOfThread.ThePools));

    static void ResumeAMethodInsideWhatTheLibraryCalls(string resumedBy, bool isPools)
    {
        var reports = new ConcurrentQueue<string>();
        var changed = new Ranked(3);
        using var root = Observer(reports).ObserveReadOnlyList(new ObservableRangeCollection<Ranked>([new(1), new(2), changed]));
        using var ranks = root.ObserveSelect(element => element.Rank);
        var completion = new TaskCompletionSource<object?>();
        Thread? completedOn = null;
        Thread? resumedOn = null;
        var isInside = false;
        var met = 0;
        string? contents = null;
        void complete()
        {
            completedOn = Thread.CurrentThread;
            isInside = true;
            completion.TrySetResult(null);
            isInside = false;
        }
        async Task resuming()
        {
            await completion.Task.ConfigureAwait(false);
            resumedOn = isInside ? Thread.CurrentThread : null;
            changed.IsInterrupting = true;
            try
            {
                changed.Rank = 9;
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                ++met;
            }
            try
            {
                contents = string.Join(",", ranks);
                Thread.Sleep(0);
            }
            catch (ThreadInterruptedException)
            {
                ++met;
            }
        }
        var resumed = resuming();
        var calling = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions()));
        calling.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            if (resumedBy.StartsWith("a report", StringComparison.Ordinal))
                complete();
            else
                reports.Enqueue($"{e.Kind} {e.Exception}");
        };
        var source = new ObservableRangeCollection<int>([1]);
        using var sourceQuery = calling.ObserveReadOnlyList(source);
        using var access = new SemaphoreSlim(1);
        using var eventual = sourceQuery.ObserveUsingSynchronizationCallbackEventually(access, (_, _, accessMethod, _) =>
        {
            accessMethod();
            if (resumedBy == "an eventual query's callback")
                complete();
        });
        switch (resumedBy)
        {
            case "a value's disposal":
                var people = new ObservableCollection<AsyncDisposableTestPerson> { AsyncDisposableTestPerson.CreateJohn(), AsyncDisposableTestPerson.CreateEmily() };
                using (var expression = ExpressionObserverHelpers.Create(true).Observe(p => p[0] + p[1], people))
                {
                    expression.Evaluation.Result!.Disposed += (_, _) => complete();
                    people[0] = AsyncDisposableTestPerson.CreateJohn();
                }
                break;
            case "a report's handler":
                sourceQuery.CollectionChanged += (_, _) => throw new FormatException();
                source.Add(2);
                break;
            case "a report's handler on the pool":
                eventual.CollectionChanged += (_, _) => throw new FormatException();
                source.Add(2);
                break;
            case "a deadlock's handler":
                calling.QueriesDeadlocked += (_, _) => complete();
                HandOff(() => typeof(CollectionObserver).GetMethod("OnQueriesDeadlocked", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(calling, [null]));
                break;
            case "a logger":
                var logger = (Microsoft.Extensions.Logging.ILogger)Activator.CreateInstance(library.GetType("Epiforge.Extensions.Expressions.Observable.GuardedLogger")!, new Completing(complete))!;
                HandOff(() => logger.Log(Microsoft.Extensions.Logging.LogLevel.Critical, default, 0, null, static (_, _) => string.Empty));
                break;
            default:
                source.Add(2);
                break;
        }
        Assert.IsTrue(resumed.Wait(patience), "the method was never resumed");
        Assert.IsNotNull(resumedOn, "the method was not resumed inside what the library called, so this row proves nothing");
        Assert.AreSame(completedOn, resumedOn);
        Assert.AreEqual(isPools, resumedOn.IsThreadPoolThread);
        Assert.AreEqual($"{(isPools ? 0 : 1)} met, 1,2,9", $"{met} met, {contents}");
        Assert.AreEqual(isPools ? 1 : 0, reports.Count, string.Join(" ##### ", reports));
        Assert.IsTrue(reports.All(report => report.StartsWith($"{ObserverFaultKind.Interrupt} ", StringComparison.Ordinal) && report.Contains(nameof(ThreadInterruptedException), StringComparison.Ordinal)), string.Join(" ##### ", reports));
    }
}
