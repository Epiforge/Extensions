namespace Epiforge.Extensions.Components.Tests;

/// <summary>
/// A handler of a disposal event subscribed after one which throws is still called, a disposal whose <c>Disposing</c> handler throws still disposes of the object and raises <c>Disposed</c>, and the first exception reaches whatever disposed of the object
/// </summary>
[TestClass]
public class DisposalHandlersPastThrows
{
    class PlainSync :
        PlainSyncDisposable
    {
        internal int disposals;

        protected override bool DisposeCore()
        {
            ++disposals;
            return true;
        }
    }

    class PlainAsync :
        PlainAsyncDisposable
    {
        internal int disposals;

        protected override ValueTask<bool> DisposeAsyncCore()
        {
            ++disposals;
            return new(true);
        }
    }

    class Plain :
        PlainDisposable
    {
        internal int disposals;

        protected override bool DisposeCore()
        {
            ++disposals;
            return true;
        }

        protected override ValueTask<bool> DisposeAsyncCore()
        {
            ++disposals;
            return new(true);
        }
    }

    class Sync :
        Components.SyncDisposable
    {
        public Sync(ILogger? logger = null) =>
            Logger = logger;

        internal int disposals;

        protected override bool Dispose(bool disposing)
        {
            ++disposals;
            return true;
        }
    }

    class Async :
        Components.AsyncDisposable
    {
        public Async(ILogger? logger = null) =>
            Logger = logger;

        internal int disposals;

        protected override ValueTask<bool> DisposeAsyncCore()
        {
            ++disposals;
            return new(true);
        }
    }

    class Both :
        Components.Disposable
    {
        public Both(ILogger? logger = null) =>
            Logger = logger;

        internal int disposals;

        protected override bool Dispose(bool disposing)
        {
            ++disposals;
            return true;
        }
    }

    class DynamicSync :
        Components.DynamicSyncDisposable
    {
        public DynamicSync(ILogger? logger = null) =>
            Logger = logger;

        internal int disposals;

        protected override bool Dispose(bool disposing)
        {
            ++disposals;
            return true;
        }
    }

    class DynamicAsync :
        Components.DynamicAsyncDisposable
    {
        public DynamicAsync(ILogger? logger = null) =>
            Logger = logger;

        internal int disposals;

        protected override ValueTask<bool> DisposeAsyncCore()
        {
            ++disposals;
            return new(true);
        }
    }

    class DynamicBoth :
        Components.DynamicDisposable
    {
        public DynamicBoth(ILogger? logger = null) =>
            Logger = logger;

        internal int disposals;

        protected override bool Dispose(bool disposing)
        {
            ++disposals;
            return true;
        }
    }

    public sealed class FirstHandlerException :
        Exception
    {
    }

    public sealed class SecondHandlerException :
        Exception
    {
    }

    /// <summary>
    /// Makes an object of the kind named, yielding it, how many times it was disposed of, and how to dispose of it as the kind named does
    /// </summary>
    static (object Disposable, Func<int> Disposals, Func<Task> Dispose) Make(string kind, ILogger? logger = null)
    {
        switch (kind)
        {
            case "plain sync":
                var plainSync = new PlainSync();
                return (plainSync, () => plainSync.disposals, () => { plainSync.Dispose(); return Task.CompletedTask; });
            case "plain async":
                var plainAsync = new PlainAsync();
                return (plainAsync, () => plainAsync.disposals, () => plainAsync.DisposeAsync().AsTask());
            case "plain":
                var plain = new Plain();
                return (plain, () => plain.disposals, () => { plain.Dispose(); return Task.CompletedTask; });
            case "plain, asynchronously":
                var plainAsynchronously = new Plain();
                return (plainAsynchronously, () => plainAsynchronously.disposals, () => plainAsynchronously.DisposeAsync().AsTask());
            case "sync":
                var sync = new Sync(logger);
                return (sync, () => sync.disposals, () => { sync.Dispose(); return Task.CompletedTask; });
            case "async":
                var async = new Async(logger);
                return (async, () => async.disposals, () => async.DisposeAsync().AsTask());
            case "both":
                var both = new Both(logger);
                return (both, () => both.disposals, () => { both.Dispose(); return Task.CompletedTask; });
            case "both, asynchronously":
                var bothAsynchronously = new Both(logger);
                return (bothAsynchronously, () => bothAsynchronously.disposals, () => bothAsynchronously.DisposeAsync().AsTask());
            case "dynamic sync":
                var dynamicSync = new DynamicSync(logger);
                return (dynamicSync, () => dynamicSync.disposals, () => { dynamicSync.Dispose(); return Task.CompletedTask; });
            case "dynamic async":
                var dynamicAsync = new DynamicAsync(logger);
                return (dynamicAsync, () => dynamicAsync.disposals, () => dynamicAsync.DisposeAsync().AsTask());
            case "dynamic both":
                var dynamicBoth = new DynamicBoth(logger);
                return (dynamicBoth, () => dynamicBoth.disposals, () => { dynamicBoth.Dispose(); return Task.CompletedTask; });
            default:
                var dynamicBothAsynchronously = new DynamicBoth(logger);
                return (dynamicBothAsynchronously, () => dynamicBothAsynchronously.disposals, () => dynamicBothAsynchronously.DisposeAsync().AsTask());
        }
    }

    static async Task<Exception?> CaughtAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static void Subscribe(object disposable, string eventName, EventHandler handler)
    {
        if (eventName == "Disposing")
            ((INotifyDisposing)disposable).Disposing += handler;
        else
            ((INotifyDisposed)disposable).Disposed += handler;
    }

    [TestMethod]
    [DataRow("plain sync", "Disposing")]
    [DataRow("plain async", "Disposing")]
    [DataRow("plain", "Disposing")]
    [DataRow("plain, asynchronously", "Disposing")]
    [DataRow("sync", "Disposing")]
    [DataRow("async", "Disposing")]
    [DataRow("both", "Disposing")]
    [DataRow("both, asynchronously", "Disposing")]
    [DataRow("dynamic sync", "Disposing")]
    [DataRow("dynamic async", "Disposing")]
    [DataRow("dynamic both", "Disposing")]
    [DataRow("dynamic both, asynchronously", "Disposing")]
    [DataRow("plain sync", "Disposed")]
    [DataRow("plain async", "Disposed")]
    [DataRow("plain", "Disposed")]
    [DataRow("plain, asynchronously", "Disposed")]
    [DataRow("sync", "Disposed")]
    [DataRow("async", "Disposed")]
    [DataRow("both", "Disposed")]
    [DataRow("both, asynchronously", "Disposed")]
    [DataRow("dynamic sync", "Disposed")]
    [DataRow("dynamic async", "Disposed")]
    [DataRow("dynamic both", "Disposed")]
    [DataRow("dynamic both, asynchronously", "Disposed")]
    public async Task EveryHandlerOfADisposalEventIsCalledThoughOneThrows(string kind, string eventName)
    {
        var (disposable, _, dispose) = Make(kind);
        var firstCalls = 0;
        var secondCalls = 0;
        Subscribe(disposable, eventName, (_, _) =>
        {
            ++firstCalls;
            throw new FirstHandlerException();
        });
        Subscribe(disposable, eventName, (_, _) =>
        {
            ++secondCalls;
            throw new SecondHandlerException();
        });
        var thrown = await CaughtAsync(dispose);
        Assert.AreEqual(1, firstCalls, "the first handler was not called once");
        Assert.AreEqual(1, secondCalls, "the handler subscribed after one which threw was not called");
        Assert.IsInstanceOfType<FirstHandlerException>(thrown, $"the disposal did not throw what the first handler threw; it threw {thrown?.GetType().Name ?? "nothing"}");
    }

    [TestMethod]
    [DataRow("plain sync")]
    [DataRow("plain async")]
    [DataRow("plain")]
    [DataRow("plain, asynchronously")]
    [DataRow("sync")]
    [DataRow("async")]
    [DataRow("both")]
    [DataRow("both, asynchronously")]
    [DataRow("dynamic sync")]
    [DataRow("dynamic async")]
    [DataRow("dynamic both")]
    [DataRow("dynamic both, asynchronously")]
    public async Task ADisposalWhoseDisposingHandlerThrowsStillDisposesAndRaisesDisposed(string kind)
    {
        var (disposable, disposals, dispose) = Make(kind);
        var disposedCalls = 0;
        ((INotifyDisposing)disposable).Disposing += (_, _) => throw new FirstHandlerException();
        ((INotifyDisposed)disposable).Disposed += (_, _) => ++disposedCalls;
        var thrown = await CaughtAsync(dispose);
        Assert.IsInstanceOfType<FirstHandlerException>(thrown, $"the disposal did not throw what the Disposing handler threw; it threw {thrown?.GetType().Name ?? "nothing"}");
        Assert.AreEqual(1, disposals(), "the object was not disposed of, a Disposing handler having thrown");
        Assert.IsTrue(((IDisposalStatus)disposable).IsDisposed, "the object is not marked disposed, a Disposing handler having thrown");
        Assert.AreEqual(1, disposedCalls, "Disposed was not raised, a Disposing handler having thrown");
        await dispose();
        Assert.AreEqual(1, disposals(), "the object was disposed of again");
    }

    [TestMethod]
    [DataRow("sync")]
    [DataRow("async")]
    [DataRow("both")]
    [DataRow("both, asynchronously")]
    [DataRow("dynamic sync")]
    [DataRow("dynamic async")]
    [DataRow("dynamic both")]
    [DataRow("dynamic both, asynchronously")]
    public async Task ADisposalWhoseIsDisposedHandlerThrowsStillRaisesDisposed(string kind)
    {
        var (disposable, _, dispose) = Make(kind);
        var disposedCalls = 0;
        ((INotifyPropertyChanged)disposable).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IDisposalStatus.IsDisposed))
                throw new FirstHandlerException();
        };
        ((INotifyDisposed)disposable).Disposed += (_, _) => ++disposedCalls;
        var thrown = await CaughtAsync(dispose);
        Assert.IsInstanceOfType<FirstHandlerException>(thrown, $"the disposal did not throw what the handler of IsDisposed threw; it threw {thrown?.GetType().Name ?? "nothing"}");
        Assert.AreEqual(1, disposedCalls, "Disposed was not raised, a handler of IsDisposed having thrown");
    }

    [TestMethod]
    [DataRow("sync")]
    [DataRow("async")]
    [DataRow("both")]
    [DataRow("both, asynchronously")]
    [DataRow("dynamic sync")]
    [DataRow("dynamic async")]
    [DataRow("dynamic both")]
    [DataRow("dynamic both, asynchronously")]
    public async Task ADisposalWhoseIsDisposedChangingHandlerThrowsStillMarksTheObjectDisposed(string kind)
    {
        var (disposable, disposals, dispose) = Make(kind);
        var disposedCalls = 0;
        ((INotifyPropertyChanging)disposable).PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(IDisposalStatus.IsDisposed))
                throw new FirstHandlerException();
        };
        ((INotifyDisposed)disposable).Disposed += (_, _) => ++disposedCalls;
        var thrown = await CaughtAsync(dispose);
        Assert.IsInstanceOfType<FirstHandlerException>(thrown, $"the disposal did not throw what the handler of IsDisposed changing threw; it threw {thrown?.GetType().Name ?? "nothing"}");
        Assert.IsTrue(((IDisposalStatus)disposable).IsDisposed, "the object is not marked disposed, a handler of IsDisposed changing having thrown");
        Assert.AreEqual(1, disposedCalls, "Disposed was not raised once, a handler of IsDisposed changing having thrown");
        await dispose();
        Assert.AreEqual(1, disposals(), "the object was disposed of again");
    }

    sealed class RecordingLogger :
        ILogger
    {
        public List<string> EventNames { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(LogLevel logLevel) =>
            true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            EventNames.Add(eventId.Name ?? string.Empty);
    }

    [TestMethod]
    [DataRow("sync")]
    [DataRow("async")]
    [DataRow("both")]
    [DataRow("both, asynchronously")]
    [DataRow("dynamic sync")]
    [DataRow("dynamic async")]
    [DataRow("dynamic both")]
    [DataRow("dynamic both, asynchronously")]
    public async Task ADisposalWhoseIsDisposedChangingHandlerThrowsStillRaisesIsDisposedChanged(string kind)
    {
        var (disposable, _, dispose) = Make(kind);
        var changed = 0;
        ((INotifyPropertyChanging)disposable).PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(IDisposalStatus.IsDisposed))
                throw new FirstHandlerException();
        };
        ((INotifyPropertyChanged)disposable).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IDisposalStatus.IsDisposed))
                ++changed;
        };
        var thrown = await CaughtAsync(dispose);
        Assert.IsInstanceOfType<FirstHandlerException>(thrown, $"the disposal did not throw what the handler of IsDisposed changing threw; it threw {thrown?.GetType().Name ?? "nothing"}");
        Assert.AreEqual(1, changed, "IsDisposed changed was not raised once, a handler of IsDisposed changing having thrown");
    }

    [TestMethod]
    [DataRow("sync")]
    [DataRow("async")]
    [DataRow("both")]
    [DataRow("both, asynchronously")]
    [DataRow("dynamic sync")]
    [DataRow("dynamic async")]
    [DataRow("dynamic both")]
    [DataRow("dynamic both, asynchronously")]
    public async Task ADisposalTracesTheChangeOfIsDisposed(string kind)
    {
        var logger = new RecordingLogger();
        var (_, _, dispose) = Make(kind, logger);
        await dispose();
        Assert.IsTrue(logger.EventNames.Contains("Epiforge_Extensions_Components_SetBackingFieldTriggered"), $"the change of IsDisposed was not traced; the events traced were [{string.Join(", ", logger.EventNames)}]");
    }

    [TestMethod]
    public void AHandlerRemovedFromADisposalEventIsNotCalled()
    {
        var disposable = new PlainSync();
        var calls = 0;
        EventHandler counting = (_, _) => ++calls;
        disposable.Disposed += counting;
        disposable.Disposed += counting;
        disposable.Disposed -= counting;
        disposable.Dispose();
        Assert.AreEqual(1, calls, "a handler added twice and removed once was not called once");
    }
}
