namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ATurnWhoseThreadWaitsForTheOneHandingItAChange
{
    static int Queued(object query)
    {
        const BindingFlags kept = BindingFlags.Instance | BindingFlags.NonPublic;
        var built = query.GetType().GetField("query", kept)?.GetValue(query) ?? query;
        var turn = built.GetType().GetField("turn", kept)!.GetValue(built)!;
        return turn.GetType().GetField("inbox", kept)!.GetValue(turn) is ICollection inbox ? inbox.Count : 0;
    }

    /// <summary>
    /// The context's thread changes elements in every piece of work it does, asking itself for the next at once, as other threads change others without rest: every thread ends, the query and what shows it are right, and no more is queued for the turn than what the context's thread changed, which is all a thread the one with the turn waits for can add, with two changes of each other thread; a change of a rank which takes an element across the filter is queued twice, as the ordering reads the rank and also hears the filter. The bound is longer here than any thread should wait
    /// </summary>
    [Soak]
    [DataRow("an ordering", false, 1, 2)]
    [DataRow("an ordering", false, 3, 2)]
    [DataRow("an ordering", true, 3, 2)]
    [DataRow("a filter and an ordering", true, 3, 2)]
    [DataRow("an ordering", false, 3, 10)]
    public void BothSidesChangingWithoutRestEndWithEveryAnswerRight(string shape, bool observesElementsDirectly, int others, int changesAtOnce)
    {
        var waits = new ConcurrentBag<int>();
        WithSeams(patience, waits.Add, () =>
        {
            using var context = new PumpedContext();
            var all = Enumerable.Range(0, 16).Select(id => new Ranked(id)).ToArray();
            var source = new ObservableRangeCollection<Ranked>(all);
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = Shape(shape, sourceQuery);
            using var view = query.ObserveUsingSynchronizationContext(context);
            var began = Environment.TickCount64;
            var most = 0;
            var isDone = false;
            var changes = 0L;
            using var ended = new ManualResetEventSlim();
            var turn = 0;
            void work()
            {
                for (var i = 0; i < changesAtOnce; ++i)
                    all[i % 4].Rank = (turn * 7 + i) % 19;
                most = Math.Max(most, Queued(query));
                if (++turn < 1000)
                    context.Post(_ => work(), null);
                else
                    ended.Set();
            }
            var threads = Enumerable.Range(0, others).Select(other => Start(() =>
            {
                for (var i = 0; !Volatile.Read(ref isDone); ++i)
                {
                    all[4 + other * 4 + i % 4].Rank = (i * 5 + other) % 23;
                    Interlocked.Increment(ref changes);
                }
            })).ToArray();
            context.Post(_ => work(), null);
            var hasEnded = ended.Wait(TimeSpan.FromSeconds(30));
            Volatile.Write(ref isDone, true);
            var joined = threads.All(thread => thread.Join(TimeSpan.FromSeconds(60)));
            TestContext.WriteLine($"PLAY {shape} {observesElementsDirectly} others={others} at once={changesAtOnce}: turns {turn}, others' changes {Interlocked.Read(ref changes)}, most queued {most}, waits {waits.Count(thread => thread == context.ThreadId)} on the context of {waits.Count}, {Environment.TickCount64 - began} ms");
            Assert.IsTrue(hasEnded, "the context's thread never made its last change");
            Assert.IsTrue(joined, "a thread changing elements never returned");
            var expected = Said(Expected(shape, source));
            Assert.AreEqual($"{expected}; {expected}", $"{Said(query)}; {Said(view)}");
            Assert.IsTrue(most <= turn * changesAtOnce * (shape == "a filter and an ordering" ? 2 : 1) + others * 2, $"{most} changes were queued at once");
        });
    }
}
