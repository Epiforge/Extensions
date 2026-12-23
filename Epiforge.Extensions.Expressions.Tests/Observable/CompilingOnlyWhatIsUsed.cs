namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What is compiled of a lambda is what its observations use: nothing for an operand none of them took
/// </summary>
[TestClass]
public class CompilingOnlyWhatIsUsed
{
    public sealed class Item :
        INotifyPropertyChanged
    {
        bool flag;

        public int Disposed;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public int Made;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Made :
        IDisposable,
        INotifyPropertyChanged
    {
        public Made(Item item)
        {
            this.item = item;
            Interlocked.Increment(ref item.Made);
        }

        readonly Item item;

        public int Value => 7;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public void Dispose() =>
            Interlocked.Increment(ref item.Disposed);
    }

    public class Maker
    {
        public Made Make(Item item) =>
            new(item);
    }

    public sealed class Child :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;

        public int Listeners =>
            propertyChanged?.GetInvocationList().Length ?? 0;

        public int Value => 7;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => propertyChanged += value;
            remove => propertyChanged -= value;
        }
    }

    public sealed class Parent :
        INotifyPropertyChanged
    {
        Child child = new();

        public Child Child
        {
            get => child;
            set
            {
                child = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Child)));
            }
        }

        public int Divisor;

        public bool Flag => true;

        Parent? left;

        public Parent? Left
        {
            get => left;
            set
            {
                left = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Left)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static ExpressionObserver MakeObserver()
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        options.AddMethodReturnValueDisposal(typeof(Maker).GetMethod(nameof(Maker.Make))!);
        return new ExpressionObserver(options);
    }

    static long AllocatedByAFirstObservation(bool flag)
    {
        var observer = MakeObserver();
        var allocated = new long[21];
        for (var i = 0; i < allocated.Length; ++i)
        {
            var maker = new Maker();
            var item = new Item { Flag = flag };
            Expression<Func<Item, int>> lambda = one => one.Flag ? maker.Make(one).Value : 0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var observation = observer.Observe(lambda, item);
            allocated[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(flag ? 7 : 0, observation.Evaluation.Result);
            observation.Dispose();
        }
        Array.Sort(allocated);
        return allocated[allocated.Length / 2];
    }

    [TestMethod]
    public void NotTakingABranchWhichReadsThroughAMadeValueCostsLittleMoreThanTakingIt()
    {
        var taking = AllocatedByAFirstObservation(true);
        var notTaking = AllocatedByAFirstObservation(false);
        Assert.IsTrue(notTaking <= taking + 1_000, $"a first observation not taking the branch allocated {notTaking} B, where one taking it allocated {taking} B");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObservationFollowsALinkReplacedWhileAnEarlierOperandFaults(bool isInABranch)
    {
        var divisor = new Parent();
        var parent = new Parent();
        Expression<Func<Parent, int>> lambda = isInABranch
            ? one => one.Flag ? 1 / divisor.Divisor + one.Child.Value : 0
            : one => 1 / divisor.Divisor + one.Child.Value;
        using var observation = MakeObserver().Observe(lambda, parent);
        Assert.IsInstanceOfType<DivideByZeroException>(observation.Evaluation.Fault);
        var first = parent.Child;
        Assert.AreEqual(1, first.Listeners, "as it was observed");
        var second = new Child();
        parent.Child = second;
        Assert.AreEqual((0, 1), (first.Listeners, second.Listeners), "once the link was replaced");
    }

    [TestMethod]
    public void AnObservationFollowsWhatALinkSettledInAnOperandReachesWhileAnEarlierOperandFaults()
    {
        var divisor = new Parent();
        var before = new Parent();
        var parent = new Parent { Left = before };
        Expression<Func<Parent, int>> lambda = one => 1 / divisor.Divisor + (one.Flag ? one.Left!.Child : one.Child).Value;
        using var observation = MakeObserver().Observe(lambda, parent);
        Assert.IsInstanceOfType<DivideByZeroException>(observation.Evaluation.Fault);
        Assert.AreEqual(1, before.Child.Listeners, "as it was observed");
        var after = new Parent();
        parent.Left = after;
        Assert.AreEqual((0, 1), (before.Child.Listeners, after.Child.Listeners), "once what the operand reads was replaced");
        var child = after.Child;
        after.Child = new Child();
        Assert.AreEqual((0, 1), (child.Listeners, after.Child.Listeners), "once what the operand reads through that was replaced");
    }

#if IS_NET_10_0_OR_GREATER
    [TestMethod]
    [DoNotParallelize]
    public void ALambdaKeepsNothingOfHowItsBranchesWereMarkedOnceItIsCompiled()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("the bytes held are not the same from one run to the next on this platform");
        static Expression<Func<Item, int>>[] Observed(ExpressionObserver observer, bool branches, int count)
        {
            var lambdas = new Expression<Func<Item, int>>[count];
            for (var i = 0; i < count; ++i)
            {
                var maker = new Maker();
                var other = new Maker();
                lambdas[i] = branches ? one => one.Flag ? maker.Make(one).Value : other.Make(one).Value : one => maker.Make(one).Value + other.Make(one).Value;
                observer.Observe(lambdas[i], new Item { Flag = true }).Dispose();
            }
            return lambdas;
        }
        static long Settled()
        {
            for (var i = 0; i < 3; ++i)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            GC.Collect();
            return GC.GetTotalMemory(false);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static long HeldByEach(bool branches, int count)
        {
            var observer = MakeObserver();
            Observed(observer, branches, 1);
            var before = Settled();
            var lambdas = Observed(observer, branches, count);
            var held = (Settled() - before) / count;
            GC.KeepAlive(lambdas);
            GC.KeepAlive(observer);
            return held;
        }
        static long Median(bool branches)
        {
            HeldByEach(branches, 50);
            var each = new long[5];
            for (var i = 0; i < each.Length; ++i)
                each[i] = HeldByEach(branches, 200);
            Array.Sort(each);
            return each[each.Length / 2];
        }
        var branching = Median(true);
        var making = Median(false);
        const long allowed = 5_000;
        Assert.IsTrue(branching - making <= allowed, $"each lambda observed holds {branching} B where it makes its values in branches, which is over {allowed} B more than the {making} B it holds where it does not");
    }
#endif
}
