namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What the first observation of a lambda which makes values to be disposed of allocates, most of which is what compiling it takes, so that the code compiled for such a lambda cannot grow unnoticed
/// </summary>
[TestClass]
public class CompilingLambdasWhichMakeValues
{
    public sealed class Subject :
        INotifyPropertyChanged
    {
        public int Rank => 7;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    public sealed class Made :
        IDisposable,
        INotifyPropertyChanged
    {
        public int Value => 7;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public void Dispose()
        {
        }
    }

    public class Maker
    {
        public Made Make(Subject subject) =>
            new();

        public Made MakeFrom(Made made) =>
            new();
    }

    static long AllocatedByAFirstObservation(Func<Maker, Expression<Func<Subject, int>>> lambda)
    {
        var options = new ExpressionObserverOptions();
        options.AddMethodReturnValueDisposal(typeof(Maker).GetMethod(nameof(Maker.Make))!);
        options.AddMethodReturnValueDisposal(typeof(Maker).GetMethod(nameof(Maker.MakeFrom))!);
        var observer = new ExpressionObserver(options);
        var subject = new Subject();
        var allocated = new long[21];
        for (var i = 0; i < allocated.Length; ++i)
        {
            var made = lambda(new Maker());
            var before = GC.GetAllocatedBytesForCurrentThread();
            var observation = observer.Observe(made, subject);
            allocated[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(7, observation.Evaluation.Result);
            observation.Dispose();
        }
        Array.Sort(allocated);
        return allocated[allocated.Length / 2];
    }

    [TestMethod]
    public void MakingAValueThroughFourOthersCostsLittleMoreThanMakingOneThroughOne()
    {
        var two = AllocatedByAFirstObservation(maker => subject => maker.MakeFrom(maker.Make(subject)).Value);
        var five = AllocatedByAFirstObservation(maker => subject => maker.MakeFrom(maker.MakeFrom(maker.MakeFrom(maker.MakeFrom(maker.Make(subject))))).Value);
        Assert.IsTrue(five <= 3 * two, $"observing a value made through four others allocated {five} B, where one made through one other allocated {two} B");
    }

#if IS_NET_10_0_OR_GREATER
    [TestMethod]
    public void ObservingAMadeValueAllocatesWithinItsCeiling()
    {
        var allocated = AllocatedByAFirstObservation(maker => subject => maker.Make(subject).Value);
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? 32_000 : 24_000;
        Assert.IsTrue(allocated <= allowed, $"a first observation allocated {allocated} B, which is more than the {allowed} B it may");
    }

    [TestMethod]
    public void ObservingAMadeValueReachedAtOnceAllocatesNothingForSettlingWhatItReads()
    {
        var allocated = AllocatedByAFirstObservation(maker => subject => maker.Make(subject).Value);
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? 25_500 : 16_500;
        Assert.IsTrue(allocated <= allowed, $"a first observation allocated {allocated} B, which is more than the {allowed} B it may");
    }
#endif
}
