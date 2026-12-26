namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
[DoNotParallelize]
public class ChangesWhileAnObservationIsReleased
{
    public sealed class Refusing :
        INotifyPropertyChanged
    {
        int refused;

        public int Refused =>
            Volatile.Read(ref refused);

        public int Value { get; init; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Interlocked.Increment(ref refused);
                throw new InvalidOperationException("the object refuses a handler");
            }
            remove { }
        }
    }

    public sealed class Linking :
        INotifyPropertyChanged
    {
        Refusing? next;

        public Refusing? Next
        {
            get => next;
            set
            {
                next = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Plain :
        INotifyPropertyChanged
    {
        public int Value { get; init; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    public sealed class Switching :
        INotifyPropertyChanged
    {
        Linking? current;

        public Linking? Current
        {
            get => current;
            set
            {
                current = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Current)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Settable
    {
        public int X { get; set; }
    }

    /// <summary>
    /// An object whose value, while armed, holds the thread reading it until let go, and whose handler's removal throws while armed to
    /// </summary>
    public sealed class Gate :
        INotifyPropertyChanged
    {
        int removalsRefused;

        public ManualResetEventSlim Inside { get; } = new();

        public ManualResetEventSlim Go { get; } = new();

        public bool HoldsReaders { get; set; }

        public bool RefusesRemoval { get; set; }

        public int RemovalsRefused =>
            Volatile.Read(ref removalsRefused);

        public int Value
        {
            get
            {
                if (HoldsReaders)
                {
                    HoldsReaders = false;
                    Inside.Set();
                    Go.Wait(TimeSpan.FromSeconds(30));
                }
                return 7;
            }
        }

        PropertyChangedEventHandler? handlers;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove
            {
                if (RefusesRemoval)
                {
                    Interlocked.Increment(ref removalsRefused);
                    throw new InvalidOperationException("the gate refuses to let go of a handler");
                }
                handlers -= value;
            }
        }
    }

    public sealed class Holder :
        INotifyPropertyChanged
    {
        Gate? next;

        public Gate? Next
        {
            get => next;
            set
            {
                next = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Flagged :
        INotifyPropertyChanged
    {
        bool flag;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Carrying :
        INotifyPropertyChanged
    {
        Holder? current;

        public Holder? Current
        {
            get => current;
            set
            {
                current = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Current)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly FieldInfo releasingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams")!.GetField("Releasing", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo releasingOperandSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams")!.GetField("ReleasingOperand", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup()
    {
        releasingSeam.SetValue(null, null);
        releasingOperandSeam.SetValue(null, null);
    }

    /// <summary>
    /// Holds open the moment between a node's two steps of letting go of an operand, the first time it comes for a conditional once armed, which is the only conditional of the rows using this, until the specified change has run on this thread, and yields what the change threw
    /// </summary>
    static Exception? ChangedWhileAConditionalIsLetGo(Action letting, Action changing, out Exception? lettingThrew)
    {
        using var holding = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        var armed = 1;
        releasingOperandSeam.SetValue(null, (Action<object>)(operand =>
        {
            if (!operand.GetType().Name.StartsWith("ObservableConditionalExpression", StringComparison.Ordinal) || Interlocked.Exchange(ref armed, 0) != 1)
                return;
            holding.Set();
            letGo.Wait(TimeSpan.FromSeconds(30));
        }));
        var letter = Task.Run(() => Caught(letting));
        Assert.IsTrue(holding.Wait(TimeSpan.FromSeconds(30)), "the node never reached the moment between its two steps of letting go of the conditional");
        var changed = Caught(changing);
        letGo.Set();
        Assert.IsTrue(letter.Wait(TimeSpan.FromSeconds(30)), "letting go of the conditional never finished");
        lettingThrew = letter.Result;
        return changed;
    }

    static ConcurrentQueue<ExpressionObserverUnhandledExceptionEventArgs> Reports(ExpressionObserver observer)
    {
        var reports = new ConcurrentQueue<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Enqueue(e);
            e.Handled = true;
        };
        return reports;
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
    /// A change another thread makes to what a consumer's observation reads while the observation is being disposed of throws nothing to that thread, and every refusal it meets is reported once on the observation's expression observer, naming the observation (R2-4, E2: the window between letting go of the node and unsubscribing from it)
    /// </summary>
    [TestMethod]
    public void AChangeWhileAnObservationIsReleasedThrowsNothingAndWhatItMeetsIsReported()
    {
        var observer = ExpressionObserverHelpers.Create(false);
        var reports = new ConcurrentQueue<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Enqueue(e);
            e.Handled = true;
        };
        var linking = new Linking();
        var observation = observer.Observe(l => l.Next == null ? 0 : l.Next.Value, linking);
        using var holding = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        releasingSeam.SetValue(null, (Action<object>)(releasing =>
        {
            if (!ReferenceEquals(releasing, observation))
                return;
            holding.Set();
            letGo.Wait(TimeSpan.FromSeconds(30));
        }));
        var disposing = Task.Run(() => Caught(observation.Dispose));
        Assert.IsTrue(holding.Wait(TimeSpan.FromSeconds(30)), "the disposal never reached the moment between its two steps");
        var refusing = new Refusing { Value = 7 };
        var changing = Caught(() => linking.Next = refusing);
        letGo.Set();
        Assert.IsTrue(disposing.Wait(TimeSpan.FromSeconds(30)), "the disposal never finished");
        Assert.IsNull(disposing.Result, $"disposing of the observation threw {disposing.Result}");
        Assert.IsNull(changing, $"the change threw {changing}");
        var refusals = reports.Where(report => ReferenceEquals(report.Subject, refusing)).ToList();
        Assert.AreEqual(refusing.Refused, refusals.Count, $"{refusing.Refused} refusals met, {refusals.Count} reported");
        Assert.IsTrue(refusals.All(report => report.Kind == ObserverFaultKind.EventAccessor && ReferenceEquals(report.Observation, observation)));
    }

    /// <summary>
    /// A change another thread makes to what an operand reads while a node whose build failed is letting go of the operand throws nothing to that thread, and every refusal it meets is reported, which the node meets by letting go of the operand before it unsubscribes from it, leaving no moment in which the operand still hears with no one to report through (R5a)
    /// </summary>
    [TestMethod]
    public void AChangeWhileAFailedBuildLetsGoOfAnOperandThrowsNothingAndWhatItMeetsIsReported()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var reports = Reports(observer);
        var l = Expression.Parameter(typeof(Linking), "l");
        var next = Expression.Property(l, nameof(Linking.Next));
        var left = Expression.Condition(Expression.Equal(next, Expression.Constant(null, typeof(Refusing))), Expression.Constant(0), Expression.Property(next, nameof(Refusing.Value)));
        var right = Expression.Assign(Expression.Property(Expression.Constant(new Settable()), nameof(Settable.X)), Expression.Constant(1));
        var lambda = Expression.Lambda<Func<Linking, int>>(Expression.Add(left, right), l);
        var linking = new Linking();
        var refusing = new Refusing { Value = 7 };
        var changing = ChangedWhileAConditionalIsLetGo(() => observer.Observe(lambda, linking), () => linking.Next = refusing, out var building);
        Assert.IsTrue(building is NotSupportedException && !building.Message.StartsWith("Cannot replace parameters", StringComparison.Ordinal), $"the build did not fail in the binary node as the row has it: {building}");
        Assert.IsNull(changing, $"the change threw {changing}");
        var refusals = reports.Where(report => ReferenceEquals(report.Subject, refusing)).ToList();
        Assert.AreEqual(refusing.Refused, refusals.Count, $"{refusing.Refused} refusals met, {refusals.Count} reported");
        Assert.IsTrue(refusals.All(report => report.Kind == ObserverFaultKind.EventAccessor));
    }

    /// <summary>
    /// A change another thread makes to what the body of an invocation reads while the invocation is letting go of that body, rebuilding it for a new argument, throws nothing to that thread, and every refusal it meets is reported, which the invocation meets by letting go of the body before it unsubscribes from it (R5a)
    /// </summary>
    [TestMethod]
    public void AChangeWhileAnInvocationLetsGoOfItsBodyThrowsNothingAndWhatItMeetsIsReported()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var reports = Reports(observer);
        var x = Expression.Parameter(typeof(Linking), "x");
        var xNext = Expression.Property(x, nameof(Linking.Next));
        var invoked = Expression.Lambda<Func<Linking, int>>(Expression.Condition(Expression.Equal(xNext, Expression.Constant(null, typeof(Refusing))), Expression.Constant(0), Expression.Property(xNext, nameof(Refusing.Value))), x);
        var s = Expression.Parameter(typeof(Switching), "s");
        var lambda = Expression.Lambda<Func<Switching, int>>(Expression.Invoke(invoked, Expression.Property(s, nameof(Switching.Current))), s);
        var first = new Linking();
        var switching = new Switching { Current = first };
        using var observation = observer.Observe(lambda, switching);
        Assert.IsTrue(observation.Evaluation.Fault is null && observation.Evaluation.Result == 0, $"the observation does not hold what the row expects before the change: {observation.Evaluation}");
        var refusing = new Refusing { Value = 7 };
        var changing = ChangedWhileAConditionalIsLetGo(() => switching.Current = new Linking(), () => first.Next = refusing, out var switched);
        Assert.IsNull(switched, $"the switch threw {switched}");
        Assert.IsNull(changing, $"the change threw {changing}");
        var refusals = reports.Where(report => ReferenceEquals(report.Subject, refusing)).ToList();
        Assert.AreEqual(refusing.Refused, refusals.Count, $"{refusing.Refused} refusals met, {refusals.Count} reported");
        Assert.IsTrue(refusals.All(report => report.Kind == ObserverFaultKind.EventAccessor));
        Assert.IsTrue(observation.Evaluation.Fault is null && observation.Evaluation.Result == 0, $"the observation does not hold what its argument reads: {observation.Evaluation}");
    }

    /// <summary>
    /// An invocation which lets go of its body, rebuilding it for a new argument, while another thread is evaluating the body leaves the body's teardown to that thread, and what the teardown meets is reported once on the observation's expression observer as the housekeeping it is, not thrown into the change that thread was making, since the invocation lets go of the body as what reports for it (R5b)
    /// </summary>
    [TestMethod]
    public void AnInvocationLettingGoOfABodyAnotherThreadEvaluatesThrowsNothingIntoThatThreadsChange()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var reports = Reports(observer);
        var x = Expression.Parameter(typeof(Holder), "x");
        var invoked = Expression.Lambda<Func<Holder, int>>(Expression.Property(Expression.Property(x, nameof(Holder.Next)), nameof(Gate.Value)), x);
        var c = Expression.Parameter(typeof(Carrying), "c");
        var lambda = Expression.Lambda<Func<Carrying, int>>(Expression.Invoke(invoked, Expression.Property(c, nameof(Carrying.Current))), c);
        var first = new Holder { Next = new Gate() };
        var carrying = new Carrying { Current = first };
        using var observation = observer.Observe(lambda, carrying);
        Assert.IsTrue(observation.Evaluation.Fault is null && observation.Evaluation.Result == 7, $"the observation does not hold what the row expects before the change: {observation.Evaluation}");
        var gate = new Gate { HoldsReaders = true };
        try
        {
            var changing = Task.Run(() => Caught(() => first.Next = gate));
            Assert.IsTrue(gate.Inside.Wait(TimeSpan.FromSeconds(30)), "the other thread never began evaluating the body, so the row does not try what it is for");
            gate.RefusesRemoval = true;
            var switching = Caught(() => carrying.Current = new Holder());
            gate.Go.Set();
            Assert.IsTrue(changing.Wait(TimeSpan.FromSeconds(30)), "the other thread's change never finished");
            Assert.IsNull(switching, $"the switch threw {switching}");
            Assert.IsNull(changing.Result, $"the other thread's change threw {changing.Result}");
            Assert.AreEqual(1, gate.RemovalsRefused, "the body's teardown did not meet the gate's refusal, so the row does not try what it is for");
            var refusals = reports.Where(report => ReferenceEquals(report.Subject, gate)).ToList();
            Assert.AreEqual(1, refusals.Count, $"{gate.RemovalsRefused} refusals met, {refusals.Count} reported");
            Assert.AreEqual(ObserverFaultKind.EventAccessor, refusals[0].Kind);
        }
        finally
        {
            gate.RefusesRemoval = false;
            gate.Go.Set();
        }
    }

    /// <summary>
    /// An observation subscribing directly which is let go of while another thread evaluates it, that evaluation having taken a shared subexpression for the first time inside an operand it defers, lets go of the shared subexpression once the evaluation returns, and what letting go of it meets is reported once on the observation's expression observer as the housekeeping it is, neither thrown into that thread's change nor lost as the fault of an observation no one holds (R5b's class at the observation's own release of what it shares)
    /// </summary>
    [TestMethod]
    public void AnObservationLetGoOfWhileItTakesASharedSubexpressionReportsWhatLettingGoOfItMeets()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        var reports = Reports(observer);
        var gate = new Gate();
        var holder = new Holder { Next = gate };
        var flagged = new Flagged();
        var observation = observer.Observe((Flagged f) => f.Flag && holder.Next!.Value > 0, flagged);
        Assert.IsTrue(observation.Evaluation.Fault is null && !observation.Evaluation.Result, $"the observation does not hold what the row expects before the change: {observation.Evaluation}");
        gate.HoldsReaders = true;
        try
        {
            var changing = Task.Run(() => Caught(() => flagged.Flag = true));
            Assert.IsTrue(gate.Inside.Wait(TimeSpan.FromSeconds(30)), "the other thread never read the shared subexpression, so the row does not try what it is for");
            gate.RefusesRemoval = true;
            var disposing = Caught(observation.Dispose);
            gate.Go.Set();
            Assert.IsTrue(changing.Wait(TimeSpan.FromSeconds(30)), "the other thread's change never finished");
            Assert.IsNull(disposing, $"letting go of the observation threw {disposing}");
            Assert.IsNull(changing.Result, $"the other thread's change threw {changing.Result}");
            Assert.AreEqual(1, gate.RemovalsRefused, "letting go of the shared subexpression did not meet the gate's refusal, so the row does not try what it is for");
            var refusals = reports.Where(report => ReferenceEquals(report.Subject, gate)).ToList();
            Assert.AreEqual(1, refusals.Count, $"{gate.RemovalsRefused} refusals met, {refusals.Count} reported");
            Assert.AreEqual(ObserverFaultKind.EventAccessor, refusals[0].Kind);
        }
        finally
        {
            gate.RefusesRemoval = false;
            gate.Go.Set();
        }
    }

    /// <summary>
    /// An invocation which lets go of its body, rebuilding it for a new argument, on the thread making the change, where tearing the body down meets something the consumer's code throws, reports that once on the observation's expression observer as the housekeeping it is, throws nothing into the change, and holds what its new body evaluates to rather than taking what was thrown as its fault
    /// </summary>
    [TestMethod]
    public void AnInvocationLettingGoOfABodyOnTheChangingThreadReportsWhatTearingItDownMeets()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var reports = Reports(observer);
        var x = Expression.Parameter(typeof(Holder), "x");
        var invoked = Expression.Lambda<Func<Holder, int>>(Expression.Property(Expression.Property(x, nameof(Holder.Next)), nameof(Gate.Value)), x);
        var c = Expression.Parameter(typeof(Carrying), "c");
        var lambda = Expression.Lambda<Func<Carrying, int>>(Expression.Invoke(invoked, Expression.Property(c, nameof(Carrying.Current))), c);
        var gate = new Gate();
        var carrying = new Carrying { Current = new Holder { Next = gate } };
        using var observation = observer.Observe(lambda, carrying);
        Assert.IsTrue(observation.Evaluation.Fault is null && observation.Evaluation.Result == 7, $"the observation does not hold what the row expects before the change: {observation.Evaluation}");
        gate.RefusesRemoval = true;
        try
        {
            var switching = Caught(() => carrying.Current = new Holder { Next = new Gate() });
            Assert.IsNull(switching, $"the switch threw {switching}");
            Assert.AreEqual(1, gate.RemovalsRefused, "tearing the body down did not meet the gate's refusal, so the row does not try what it is for");
            var refusals = reports.Where(report => ReferenceEquals(report.Subject, gate)).ToList();
            Assert.AreEqual(1, refusals.Count, $"{gate.RemovalsRefused} refusals met, {refusals.Count} reported");
            Assert.AreEqual(ObserverFaultKind.EventAccessor, refusals[0].Kind);
            Assert.IsTrue(observation.Evaluation.Fault is null && observation.Evaluation.Result == 7, $"the observation does not hold what its new body evaluates to: {observation.Evaluation}");
        }
        finally
        {
            gate.RefusesRemoval = false;
        }
    }
}
