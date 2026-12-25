namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What becomes of an exception each kind of the consumer's code throws as the library calls it, on a thread of the consumer's own and on one of the pool: whether it reaches the change, faults what was being evaluated, or is reported, by which kind, and that a report no handler takes is thrown on the pool, where it ends the process
/// </summary>
[TestClass]
[DoNotParallelize]
public class ThrowsOfEveryKindOfConsumersCode
{
    sealed class Thrown(string by) :
        Exception($"the consumer's {by} threw")
    {
    }

    sealed class Refusing(string? refuses) :
        SynchronizationContext
    {
        public bool IsRefusing;

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (IsRefusing && refuses == "post")
                throw new Thrown("context");
            d(state);
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (IsRefusing && refuses == "send")
                throw new Thrown("context");
            d(state);
        }
    }

    sealed class Element(int value) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int value = value;

        public string? Throws { get; set; }

        public int Value
        {
            get => Throws == "getter" ? throw new Thrown("getter") : value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += Throws == "add" ? throw new Thrown("accessor") : value;
            remove => handlers -= Throws == "remove" ? throw new Thrown("accessor") : value;
        }
    }

    sealed class Comparer :
        IComparer<int>,
        IEqualityComparer<int>
    {
        public bool IsThrowing;

        public int Compare(int x, int y) =>
            IsThrowing ? throw new Thrown("comparer") : x.CompareTo(y);

        public bool Equals(int x, int y) =>
            IsThrowing ? throw new Thrown("comparer") : x == y;

        public int GetHashCode(int obj) =>
            0;
    }

    public sealed class Made :
        IDisposable
    {
        public void Dispose() =>
            throw new Thrown("disposal");
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(20);
    static readonly FieldInfo unhandled = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReportSeams")!.GetField("Unhandled", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        UnhandledReports.Restore();

    static IEnumerable<object[]> Rows =>
        from row in new (string By, string Becomes)[]
        {
            ("a handler of a query", "reported as ConsumerHandler"),
            ("a handler of an observation", "reported as ConsumerHandler"),
            ("a getter read by a query's lambda", "a fault"),
            ("a getter read by an observation's lambda", "a fault"),
            ("an accessor adding a handler", "reported as EventAccessor"),
            ("an accessor removing a handler", "reported as EventAccessor"),
            ("a comparer as an element arrives", "a fault"),
            ("a comparer as an element leaves", "reported as ConsumerComparison, reported as ConsumerComparison"),
            ("a callback", "reported as ConsumerSynchronization"),
            ("a callback called later", "reported as ConsumerSynchronization"),
            ("a context's send", "reported as ConsumerSynchronization"),
            ("a context's post", "reported as ConsumerSynchronization"),
            ("a handler of a query delivered to later on the pool", "reported as ConsumerHandler"),
            ("a disposal of a made value", "reported as ValueDisposal")
        }
        from thread in new[] { KindsOfThread.ItsOwn, KindsOfThread.ThePools }
        select new object[] { row.By, thread, row.Becomes };

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AThrowIsShownOrReportedByItsKindAndOneNobodyTakesIsThrownOnThePool(string by, string thread, string becomes)
    {
        using var expected = UnhandledReports.Expect(_ => true);
        var onThePool = new ConcurrentQueue<Exception>();
        unhandled.SetValue(null, (Action<Exception>)(exception =>
        {
            if (Thread.CurrentThread.IsThreadPoolThread)
                onThePool.Enqueue(exception);
        }));
        var became = new List<string>();
        KindsOfThread.Run(thread, () =>
        {
            var options = new ExpressionObserverOptions();
            options.AddConstructedTypeDisposal(typeof(Made));
            var observer = new ExpressionObserver(options);
            var collections = new CollectionObserver(observer);
            var first = new Element(1);
            var elements = new ObservableRangeCollection<Element>([first, new(2)]);
            using var root = collections.ObserveReadOnlyList(elements);
            using var values = root.ObserveSelect(element => element.Value);
            var comparer = new Comparer();
            IDisposable? made = null;
            Func<Exception?> fault = () => null;
            Action act = () => elements.Add(new(3));
            switch (by)
            {
                case "a handler of a query":
                    values.CollectionChanged += (_, _) => throw new Thrown("handler");
                    break;
                case "a handler of an observation":
                    var observation = observer.Observe<Element, int>(element => element.Value, first);
                    observation.PropertyChanged += (_, _) => throw new Thrown("handler");
                    made = observation;
                    act = () => first.Value = 7;
                    break;
                case "a getter read by a query's lambda":
                    act = () => elements.Add(new(3) { Throws = "getter" });
                    fault = () => values.OperationFault;
                    break;
                case "a getter read by an observation's lambda":
                    var read = observer.Observe<Element, int>(element => element.Value, first);
                    made = read;
                    act = () =>
                    {
                        first.Throws = "getter";
                        first.Value = 7;
                        first.Throws = null;
                    };
                    fault = () => read.Evaluation.Fault;
                    break;
                case "an accessor adding a handler":
                    act = () => elements.Add(new(3) { Throws = "add" });
                    break;
                case "an accessor removing a handler":
                    act = () =>
                    {
                        first.Throws = "remove";
                        elements.RemoveAt(0);
                    };
                    break;
                case "a comparer as an element arrives":
                    var least = values.ObserveMin(comparer);
                    made = least;
                    comparer.IsThrowing = true;
                    fault = () => least.Evaluation.Fault;
                    break;
                case "a comparer as an element leaves":
                    var distinct = values.ObserveDistinct(comparer);
                    made = distinct;
                    act = () =>
                    {
                        comparer.IsThrowing = true;
                        elements.RemoveAt(0);
                    };
                    fault = () => distinct.OperationFault;
                    break;
                case "a callback":
                    made = values.ObserveUsingSynchronizationCallback(new object(), (_, _, _, _) => throw new Thrown("callback"));
                    break;
                case "a callback called later":
                    made = values.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, _, _) => throw new Thrown("callback"));
                    break;
                case "a context's send":
                    var sending = new Refusing("send");
                    made = values.ObserveUsingSynchronizationContext(sending);
                    sending.IsRefusing = true;
                    break;
                case "a context's post":
                    var posting = new Refusing("post");
                    made = values.ObserveUsingSynchronizationContextEventually(posting);
                    posting.IsRefusing = true;
                    break;
                case "a handler of a query delivered to later on the pool":
                    var later = values.ObserveUsingSyncRootEventually(new object());
                    later.CollectionChanged += (_, _) => throw new Thrown("handler");
                    made = later;
                    break;
                case "a disposal of a made value":
                    var disposable = observer.Observe<Element, Made>(element => new Made(), first);
                    act = disposable.Dispose;
                    break;
            }
            try
            {
                act();
            }
            catch (Exception ex)
            {
                became.Add($"left the call as {ex.GetType().Name}");
            }
            if (by.Contains("later", StringComparison.Ordinal))
                SpinWait.SpinUntil(() => !onThePool.IsEmpty, patience);
            if (fault()?.GetBaseException() is Thrown)
                became.Add("a fault");
            comparer.IsThrowing = false;
            made?.Dispose();
        });
        SpinWait.SpinUntil(() => onThePool.Count == expected.Reports.Count, patience);
        became.AddRange(expected.Reports.Select(report => $"reported as {report.Kind}"));
        Assert.AreEqual(becomes, string.Join(", ", became));
        CollectionAssert.AreEquivalent(expected.Reports.Select(report => report.Exception).ToArray(), onThePool.ToArray(), "what no handler took was not thrown on the pool");
        Assert.IsTrue(onThePool.All(exception => exception is Thrown), string.Join(Environment.NewLine, onThePool));
    }
}
