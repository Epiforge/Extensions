namespace Epiforge.Extensions.Components.Tests;

[TestClass]
public class WritingALogChangesNothing
{
    /// <summary>
    /// A logger which writes what it is given as loggers do, or fails
    /// </summary>
    sealed class Written(string fails) :
        Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            fails is "asked" ? throw new InvalidOperationException("the logger failed") : true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _ = fails is "writing" ? throw new InvalidOperationException("the logger failed") : formatter(state, exception);
    }

    sealed class ASyncDisposable :
        Components.SyncDisposable
    {
        public ASyncDisposable(Microsoft.Extensions.Logging.ILogger? logger) =>
            Logger = logger;

        protected override bool Dispose(bool disposing) =>
            true;
    }

    sealed class AAsyncDisposable :
        Components.AsyncDisposable
    {
        public AAsyncDisposable(Microsoft.Extensions.Logging.ILogger? logger) =>
            Logger = logger;

        protected override ValueTask<bool> DisposeAsyncCore() =>
            new(true);
    }

    sealed class ADisposable :
        Components.Disposable
    {
        public ADisposable(Microsoft.Extensions.Logging.ILogger? logger) =>
            Logger = logger;

        protected override bool Dispose(bool disposing) =>
            true;

        protected override ValueTask<bool> DisposeAsyncCore() =>
            new(true);
    }

    sealed class ADynamicSyncDisposable :
        Components.DynamicSyncDisposable
    {
        public ADynamicSyncDisposable(Microsoft.Extensions.Logging.ILogger? logger) =>
            Logger = logger;

        protected override bool Dispose(bool disposing) =>
            true;
    }

    sealed class ADynamicAsyncDisposable :
        Components.DynamicAsyncDisposable
    {
        public ADynamicAsyncDisposable(Microsoft.Extensions.Logging.ILogger? logger) =>
            Logger = logger;

        protected override ValueTask<bool> DisposeAsyncCore() =>
            new(true);
    }

    sealed class ADynamicDisposable :
        Components.DynamicDisposable
    {
        public ADynamicDisposable(Microsoft.Extensions.Logging.ILogger? logger) =>
            Logger = logger;

        protected override bool Dispose(bool disposing) =>
            true;

        protected override ValueTask<bool> DisposeAsyncCore() =>
            new(true);
    }

    static async Task<string> Seen(string kind, Microsoft.Extensions.Logging.ILogger? logger)
    {
        var heard = new List<string>();
        try
        {
            object made = kind switch
            {
                nameof(Components.SyncDisposable) => new ASyncDisposable(logger),
                nameof(Components.AsyncDisposable) => new AAsyncDisposable(logger),
                nameof(Components.Disposable) => new ADisposable(logger),
                nameof(Components.DynamicSyncDisposable) => new ADynamicSyncDisposable(logger),
                nameof(Components.DynamicAsyncDisposable) => new ADynamicAsyncDisposable(logger),
                _ => new ADynamicDisposable(logger)
            };
            ((INotifyPropertyChanged)made).PropertyChanged += (sender, e) => heard.Add(e.PropertyName!);
            if (made is IDisposable disposable)
                disposable.Dispose();
            else
                await ((IAsyncDisposable)made).DisposeAsync().ConfigureAwait(false);
            for (var type = made.GetType(); type is not null; type = type.BaseType)
                if (type.GetMethod("Finalize", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic) is { } finalizer && type != typeof(object))
                {
                    finalizer.Invoke(made, null);
                    heard.Add("finalized");
                }
        }
        catch (Exception ex)
        {
            heard.Add($"threw {(ex.InnerException ?? ex).GetType().Name}");
        }
        return string.Join(", ", heard);
    }

    public static IEnumerable<object?[]> Watched =>
        from kind in new[] { nameof(Components.SyncDisposable), nameof(Components.AsyncDisposable), nameof(Components.Disposable), nameof(Components.DynamicSyncDisposable), nameof(Components.DynamicAsyncDisposable), nameof(Components.DynamicDisposable) }
        from fails in new[] { "writing", "asked" }
        select new object?[] { kind, fails };

    /// <summary>
    /// An object is disposed of, announces it and is finalized the same whether or not anything is written of it, though the logger fails
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Watched))]
    public async Task ForADisposable(string kind, string fails)
    {
        var unwritten = await Seen(kind, null).ConfigureAwait(false);
        Assert.IsTrue(unwritten.EndsWith("finalized"), unwritten);
        Assert.AreEqual(unwritten, await Seen(kind, new Written(fails)).ConfigureAwait(false));
    }
}
