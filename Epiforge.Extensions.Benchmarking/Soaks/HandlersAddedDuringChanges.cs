namespace Epiforge.Extensions.Components.Tests;

/// <summary>
/// Adds a handler to each of a set of sources and reads it, on one thread, while another thread changes them, and counts the sources which changed after they were read without raising the handler
/// </summary>
/// <remarks>
/// Nothing can hold a thread between a store and the read which follows it, so this makes the attempt many times rather than forcing an interleaving, and a count of none means the fault was not met rather than that it cannot be
/// </remarks>
static class HandlersAddedDuringChanges
{
    static readonly TimeSpan duration = TimeSpan.FromSeconds(2);
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 4000;

    internal static int Missed<TSource>(TSource[] sources, Func<TSource, int> read, Action<TSource, int> write)
        where TSource : INotifyPropertyChanged
    {
        var heard = new int[sources.Length];
        var handlers = new PropertyChangedEventHandler[sources.Length];
        for (var i = 0; i < sources.Length; ++i)
        {
            var index = i;
            handlers[i] = (_, _) => Interlocked.Increment(ref heard[index]);
        }
        var found = new int[sources.Length];
        var missed = 0;
        var parked = false;
        var pausing = false;
        var stop = false;
        Exception? thrown = null;
        using var resume = new ManualResetEventSlim(true);
        var writer = new Thread(() =>
        {
            try
            {
                var next = 0;
                while (!Volatile.Read(ref stop))
                {
                    if (Volatile.Read(ref pausing))
                    {
                        Volatile.Write(ref parked, true);
                        resume.Wait();
                        Volatile.Write(ref parked, false);
                        continue;
                    }
                    ++next;
                    write(sources[next % sources.Length], next);
                }
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        })
        { IsBackground = true };
        writer.Start();
        try
        {
            var watch = Stopwatch.StartNew();
            for (var round = 0; round < rounds && missed == 0 && watch.Elapsed < duration; ++round)
            {
                for (var i = 0; i < sources.Length; ++i)
                {
                    Volatile.Write(ref heard[i], 0);
                    sources[i].PropertyChanged += handlers[i];
                    found[i] = read(sources[i]);
                }
                resume.Reset();
                Volatile.Write(ref pausing, true);
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref parked) || !writer.IsAlive, patience))
                    throw new TimeoutException("the thread changing the sources never stopped between changes");
                for (var i = 0; i < sources.Length; ++i)
                {
                    if (read(sources[i]) != found[i] && Volatile.Read(ref heard[i]) == 0)
                        ++missed;
                    sources[i].PropertyChanged -= handlers[i];
                }
                Volatile.Write(ref pausing, false);
                resume.Set();
                if (!SpinWait.SpinUntil(() => !Volatile.Read(ref parked) || !writer.IsAlive, patience))
                    throw new TimeoutException("the thread changing the sources never went on");
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            Volatile.Write(ref pausing, false);
            resume.Set();
            writer.Join(patience);
        }
        if (thrown is not null)
            throw new InvalidOperationException("the thread changing the sources threw", thrown);
        return missed;
    }
}
