namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An observation which was disposed of keeps nothing for being the first of several to listen to an object: neither the value it last held nor what its lambda captured is reached through what the others still listen to
/// </summary>
/// <remarks>
/// What is asked about is made in methods which are not inlined, so that nothing of it is referenced from the test's frame, and the object listened to and the other observation are kept alive throughout
/// </remarks>
[TestClass]
[DoNotParallelize]
public class DisposedObservationsAreNotKeptByOthers
{
    public sealed class Model :
        INotifyPropertyChanged
    {
        object? big = new();
        Model? link;
        int size;

        public object? Big
        {
            get => big;
            set
            {
                big = value;
                Raise(nameof(Big));
            }
        }

        public ObservableCollection<object?> Contents { get; } = [new(), new()];

        public Model? Link
        {
            get => link;
            set
            {
                link = value;
                Raise(nameof(Link));
            }
        }

        public int Size
        {
            get => size;
            set
            {
                size = value;
                Raise(nameof(Size));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        void Raise(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class Captured
    {
        public int Zero { get; }
    }

    /// <summary>
    /// An object which refuses a handler for as long as it is told to
    /// </summary>
    public sealed class Refusing :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int value;

        public bool Refuses { get; set; } = true;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Refuses)
                    throw new InvalidOperationException("the object refuses a handler");
                handlers += value;
            }
            remove => handlers -= value;
        }
    }

    public sealed class InjectedDefect() :
        Exception("a defect injected as an observation was told of a change");

    static readonly FieldInfo notifyingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams")!.GetField("Notifying", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        notifyingSeam.SetValue(null, null);

    static void AssertCollected(params WeakReference[] references)
    {
        for (var i = 0; i < 3; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.AreEqual("", string.Join(", ", references.Where(static reference => reference.IsAlive).Select(static reference => reference.Target!.GetType().Name)), "something of what was disposed of is kept");
    }

    static IDisposable ObserveBig(ExpressionObserver observer, string form, Model model) =>
        form switch
        {
            "no arguments" => observer.Observe(() => model.Big),
            "an argument" => observer.Observe(x => x.Big, model),
            "through a link" => observer.Observe(x => x.Link!.Big, new Model { Link = model }),
            _ => observer.Observe(x => x.Contents[0], model)
        };

    static IDisposable ObserveSmall(ExpressionObserver observer, string form, Model model) =>
        form switch
        {
            "no arguments" => observer.Observe(() => model.Size),
            "an argument" or "through a link" => observer.Observe(x => x.Size, model),
            _ => observer.Observe(x => x.Contents[1], model)
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference Value, IDisposable Kept) DisposeOfTheObservationOfAValue(ExpressionObserver observer, string form, Model model, bool isFirst)
    {
        var value = new WeakReference(form is "contents" ? model.Contents[0] : model.Big);
        var before = isFirst ? null : ObserveSmall(observer, form, model);
        var observation = ObserveBig(observer, form, model);
        var kept = before ?? ObserveSmall(observer, form, model);
        observation.Dispose();
        model.Big = null;
        model.Contents[0] = null;
        return (value, kept);
    }

    [TestMethod, Timeout(60000)]
    [DataRow(false, "no arguments", true)]
    [DataRow(false, "an argument", true)]
    [DataRow(false, "through a link", true)]
    [DataRow(false, "contents", true)]
    [DataRow(false, "no arguments", false)]
    [DataRow(false, "an argument", false)]
    [DataRow(false, "through a link", false)]
    [DataRow(false, "contents", false)]
    [DataRow(true, "no arguments", true)]
    [DataRow(true, "an argument", true)]
    [DataRow(true, "through a link", true)]
    [DataRow(true, "contents", true)]
    public void TheValueLastHeldIsNotKept(bool useDirectSubscription, string form, bool isFirst)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var model = new Model();
        var (value, kept) = DisposeOfTheObservationOfAValue(observer, form, model, isFirst);
        AssertCollected(value);
        GC.KeepAlive(model);
        GC.KeepAlive(observer);
        kept.Dispose();
    }

    static IDisposable ObserveCapturing(ExpressionObserver observer, bool takesArgument, Model model, Captured captured) =>
        takesArgument ? observer.Observe(x => x.Size + captured.Zero, model) : observer.Observe(() => model.Size + captured.Zero);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference Captured, IDisposable Kept) DisposeOfTheObservationWhichCaptured(ExpressionObserver observer, bool takesArgument, Model model, bool isFirst)
    {
        var captured = new Captured();
        var before = isFirst ? null : ObserveSmall(observer, "an argument", model);
        var observation = ObserveCapturing(observer, takesArgument, model, captured);
        var kept = before ?? ObserveSmall(observer, "an argument", model);
        model.Size = 1;
        observation.Dispose();
        return (new(captured), kept);
    }

    [TestMethod, Timeout(60000)]
    [DataRow(false, false, true)]
    [DataRow(false, true, true)]
    [DataRow(false, false, false)]
    [DataRow(false, true, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, true)]
    public void WhatOnlyTheLambdaCapturedIsNotKept(bool useDirectSubscription, bool takesArgument, bool isFirst)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var model = new Model();
        var (captured, kept) = DisposeOfTheObservationWhichCaptured(observer, takesArgument, model, isFirst);
        AssertCollected(captured);
        GC.KeepAlive(model);
        GC.KeepAlive(observer);
        kept.Dispose();
    }

    static IObservableCollectionQuery<object?> SelectBig(IObservableCollectionQuery<Model> source, Captured captured) =>
        source.ObserveSelect(x => captured.Zero == 0 ? x.Big : null);

    /// <summary>
    /// Has an element come to a query and go from it several times, its value changing meanwhile, while the query of another list listens to it too
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference[] Values, WeakReference Captured, IDisposable Kept, IDisposable? Query) HaveAnElementComeAndGo(CollectionObserver observer, Model model, bool disposesQuery)
    {
        var captured = new Captured();
        var elements = new ObservableCollection<Model> { new() };
        var source = observer.ObserveReadOnlyList(elements);
        var query = SelectBig(source, captured);
        IDisposable? kept = null;
        var values = new List<WeakReference>();
        for (var i = 0; i < 3; ++i)
        {
            values.Add(new(model.Big));
            elements.Add(model);
            kept ??= observer.ObserveReadOnlyList(new ObservableCollection<Model> { model }).ObserveSelect(x => x.Size);
            model.Big = new();
            values.Add(new(model.Big));
            elements.Remove(model);
            model.Big = new();
        }
        if (disposesQuery)
        {
            query.Dispose();
            source.Dispose();
        }
        return ([.. values], new(captured), kept!, disposesQuery ? null : query);
    }

    [TestMethod, Timeout(60000)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AnElementWhichLeftAQueryLeavesNothingBehind(bool useDirectSubscription, bool disposesQuery)
    {
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        var model = new Model();
        var (values, captured, kept, query) = HaveAnElementComeAndGo(observer, model, disposesQuery);
        AssertCollected(disposesQuery ? [.. values, captured] : values);
        GC.KeepAlive(model);
        GC.KeepAlive(query);
        GC.KeepAlive(observer);
        kept.Dispose();
    }

    [TestMethod, Timeout(60000)]
    public void TheOthersAreToldOfChangesOnceTheFirstIsDisposedOf()
    {
        var observer = ExpressionObserverHelpers.Create(false);
        var model = new Model();
        var first = observer.Observe(x => x.Size, model);
        using var second = observer.Observe(x => x.Size + 1, model);
        using var third = observer.Observe(x => x.Size + x.Contents.Count, model);
        first.Dispose();
        model.Size = 5;
        Assert.AreEqual((6, 7), (second.Evaluation.Result, third.Evaluation.Result));
        using var fourth = observer.Observe(x => x.Size * 2, model);
        model.Size = 7;
        Assert.AreEqual((8, 9, 14), (second.Evaluation.Result, third.Evaluation.Result, fourth.Evaluation.Result));
    }

    /// <summary>
    /// What telling an observation of a change throws is reported naming it, though being told had it leave the object which told it, whether or not it was the first to listen to that object
    /// </summary>
    [TestMethod, Timeout(60000)]
    [DataRow(true)]
    [DataRow(false)]
    public void WhatIsThrownByOneLeavingAsItIsToldIsReported(bool isFirst)
    {
        var observer = ExpressionObserverHelpers.Create(false);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var left = new Model { Size = 1 };
        var root = new Model { Link = left };
        var before = isFirst ? null : observer.Observe(x => x.Size + 1, left);
        using var leaving = observer.Observe(x => x.Link!.Size, root);
        using var other = before ?? observer.Observe(x => x.Size + 1, left);
        var defect = new InjectedDefect();
        var told = 0;
        notifyingSeam.SetValue(null, (Action<object>)(node =>
        {
            Assert.IsNotNull(node);
            if (++told != (isFirst ? 1 : 2))
                return;
            root.Link = new Model { Size = 10 };
            throw defect;
        }));
        left.Size = 2;
        notifyingSeam.SetValue(null, null);
        Assert.AreEqual((10, 3), (leaving.Evaluation.Result, other.Evaluation.Result));
        Assert.AreEqual(1, reports.Count);
        Assert.AreSame(defect, reports[0].Exception);
        Assert.AreSame(leaving, reports[0].Observation);
    }

    /// <summary>
    /// A refused handler is tried again as an element arrives, what refuses it again is reported, and it is heard once it is taken, though the first observation to have been refused is disposed of
    /// </summary>
    [TestMethod, Timeout(60000)]
    public void ARefusedHandlerIsTriedAgainOnceTheFirstRefusedIsDisposedOf()
    {
        var expressionObserver = ExpressionObserverHelpers.Create(false);
        var refusals = 0;
        expressionObserver.UnhandledException += (_, e) =>
        {
            ++refusals;
            e.Handled = true;
        };
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            ++refusals;
            e.Handled = true;
        };
        var refusing = new Refusing();
        var first = expressionObserver.Observe(x => x.Value + 1, refusing);
        var elements = new ObservableCollection<Refusing> { refusing };
        using var source = observer.ObserveReadOnlyList(elements);
        using var query = source.ObserveSelect(x => x.Value);
        first.Dispose();
        var before = refusals;
        elements.Add(refusing);
        Assert.IsTrue(refusals > before, "what refused the handler again was not reported");
        refusing.Refuses = false;
        elements.Add(refusing);
        refusing.Value = 4;
        CollectionAssert.AreEqual(new[] { 4, 4, 4 }, query.ToArray());
    }

    /// <summary>
    /// Observations come to an object and leave it on several threads while others change it, the first to listen among those leaving, and every one told is there to be told, nothing is thrown or reported, and one which stays holds the last change
    /// </summary>
    [TestMethod, Timeout(120000)]
    public void ObservationsLeaveAnObjectWhileOtherThreadsChangeIt()
    {
        var observer = ExpressionObserverHelpers.Create(false, new ExpressionObserverOptions { IsThreadSafe = true });
        var faults = new ConcurrentQueue<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            faults.Enqueue(e.Exception);
            e.Handled = true;
        };
        var toldOfNothing = 0;
        notifyingSeam.SetValue(null, (Action<object>)(node =>
        {
            if (node is null)
                Interlocked.Increment(ref toldOfNothing);
        }));
        for (var round = 0; round < 300; ++round)
        {
            var model = new Model();
            var first = observer.Observe(x => x.Size, model);
            using var staying = observer.Observe(x => x.Size + 1, model);
            using var beginning = new Barrier(4);
            void Play(Action<int> act)
            {
                beginning.SignalAndWait();
                try
                {
                    for (var i = 1; i <= 40; ++i)
                        act(i);
                }
                catch (Exception ex)
                {
                    faults.Enqueue(ex);
                }
            }
            var threads = new[]
            {
                new Thread(() => Play(i => model.Size = i)),
                new Thread(() => Play(_ => model.Big = null)),
                new Thread(() => Play(i =>
                {
                    if (i == 3)
                        first.Dispose();
                    observer.Observe(x => x.Size + 2, model).Dispose();
                })),
                new Thread(() => Play(_ => observer.Observe(x => x.Size + 3, model).Dispose()))
            };
            foreach (var thread in threads)
                thread.Start();
            foreach (var thread in threads)
                thread.Join();
            Assert.AreEqual(41, staying.Evaluation.Result);
        }
        Assert.AreEqual("", string.Join(Environment.NewLine, faults));
        Assert.AreEqual(0, toldOfNothing);
    }
}
