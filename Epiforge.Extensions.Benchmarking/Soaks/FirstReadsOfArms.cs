namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class FirstReadsOfArms
{
    /// <summary>
    /// Threads which make, change, read once and dispose of observations sharing what their arms read are never given anything the sources never held together, and leave the last value of each to be shown
    /// </summary>
    [Soak]
    public void ObservationsMadeAndSwitchedOnSeveralThreadsNeverShowADefault()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        var wrong = new ConcurrentQueue<string>();
        var thrown = new ConcurrentQueue<Exception>();
        for (var round = 0; round < 60 && wrong.IsEmpty && thrown.IsEmpty; ++round)
        {
            var source = new Source { Lingers = true, Slow = 1000 };
            Expression<Func<Subject, object>> inAnArm = s => Wrap(s.Flag ? source.Slow + 1 : 0);
            Expression<Func<Subject, object>> outsideAny = s => Wrap(source.Slow + 1);
            Expression<Func<Subject, object>> alone = s => Wrap(s.Flag ? source.Slow : 0);
            var starting = new Barrier(4);
            Thread Observing(int kind) =>
                Start(() =>
                {
                    var subject = new Subject { Flag = kind == 0 };
                    starting.SignalAndWait(patience);
                    using var observation = observer.Observe(kind == 2 ? outsideAny : inAnArm, subject);
                    subject.Flag = true;
                    if (Read(observation) is not int read || read < 1001)
                        wrong.Enqueue($"round {round}, kind {kind}: {Read(observation)}");
                }, thrown);
            var threads = new[] { Observing(0), Observing(1), Observing(2) };
            var last = new Subject();
            using (var lasting = observer.Observe(alone, last))
            {
                starting.SignalAndWait(patience);
                last.Flag = true;
                for (var value = 1001; value < 1004; ++value)
                    source.Slow = value;
                foreach (var thread in threads)
                    Join(thread, "a round");
                if (!Equals(Read(lasting), 1003))
                    wrong.Enqueue($"round {round}, last: {Read(lasting)}");
            }
            if (observer.CachedObservableExpressions != 0 || source.Handlers != 0)
                wrong.Enqueue($"round {round}: {observer.CachedObservableExpressions} nodes and {source.Handlers} handlers left");
        }
        Assert.IsTrue(thrown.IsEmpty, string.Join("; ", thrown));
        Assert.IsTrue(wrong.IsEmpty, string.Join("; ", wrong));
    }
}
