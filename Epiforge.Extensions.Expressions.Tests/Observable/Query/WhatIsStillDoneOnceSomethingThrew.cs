namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a query or an observation goes on to do once something it was doing has thrown, without which a change is lost or a value is never disposed of
/// </summary>
[TestClass]
[DoNotParallelize]
public class WhatIsStillDoneOnceSomethingThrew
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static readonly FieldInfo applying = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Applying", BindingFlags.Static | BindingFlags.NonPublic)!;

    static Action? reading;

    sealed class Immediate :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    public sealed class Made(int number, ConcurrentQueue<int> disposed) :
        IDisposable
    {
        public int Number { get; } = number;

        public void Dispose() =>
            disposed.Enqueue(Number);
    }

    public sealed class Node(int value) :
        INotifyPropertyChanged
    {
        bool flag;
        Node? next;
        int value = value;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                Raise(nameof(Flag));
            }
        }

        public int Handlers =>
            PropertyChanged?.GetInvocationList().Length ?? 0;

        public Node? Next
        {
            get => next;
            set
            {
                next = value;
                Raise(nameof(Next));
            }
        }

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Raise(nameof(Value));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        void Raise(string name) =>
            PropertyChanged?.Invoke(this, new(name));
    }

    sealed class Modulo(int divisor) :
        IEqualityComparer<int>
    {
        public bool Equals(int x, int y) =>
            x % divisor == y % divisor;

        public int GetHashCode(int number) =>
            number % divisor;
    }

    [TestCleanup]
    public void Cleanup()
    {
        applying.SetValue(null, null);
        reading = null;
    }

    public static int Checked(int value)
    {
        Interlocked.Exchange(ref reading, null)?.Invoke();
        return value < 0 ? throw new InvalidOperationException("less than zero") : value;
    }

    static CollectionObserver Observer(ConcurrentQueue<ObserverFaultKind> reports, ExpressionObserverOptions? options = null)
    {
        var observer = new CollectionObserver(new ExpressionObserver(options ?? new()));
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue(e.Kind);
        };
        return observer;
    }

    static void Locking(IEnumerable collection, object? context, Action accessMethod, bool writeAccess)
    {
        lock (context!)
            accessMethod();
    }

    static void Until(Func<bool> isDone, string otherwise) =>
        Assert.IsTrue(SpinWait.SpinUntil(isDone, patience), otherwise);

    /// <summary>
    /// A value which arrived with a change a query applying its changes later failed to apply is disposed of once it leaves the source, as is one shown all along, each of them once, and none which is still shown
    /// </summary>
    [TestMethod]
    [DataRow("callback")]
    [DataRow("sync root")]
    [DataRow("context")]
    [DataRow("dictionary context")]
    public void AValueOfAChangeWhichFailedIsDisposedOfOnceItLeaves(string kind)
    {
        var disposed = new ConcurrentQueue<int>();
        var reports = new ConcurrentQueue<ObserverFaultKind>();
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Made).GetConstructors()[0]);
        var observer = Observer(reports, options);
        var list = new ObservableRangeCollection<int>([1, 2]);
        var dictionary = new ObservableDictionary<int, int> { { 1, 1 }, { 2, 2 } };
        var syncRoot = new object();
        IDisposable root;
        Func<int[]> shows;
        IDisposable view;
        if (kind == "dictionary context")
        {
            var pairs = observer.ObserveReadOnlyDictionary(dictionary);
            var synchronized = pairs.ObserveSelect((key, value) => key, (key, value) => new Made(value, disposed)).ObserveUsingSynchronizationContextEventually(new Immediate());
            (root, view, shows) = (pairs, synchronized, () => [.. synchronized.Values.Select(made => made.Number).OrderBy(number => number)]);
        }
        else
        {
            var elements = observer.ObserveReadOnlyList(list);
            var made = elements.ObserveSelect(number => new Made(number, disposed));
            var synchronized = kind switch
            {
                "callback" => made.ObserveUsingSynchronizationCallbackEventually(syncRoot, Locking),
                "sync root" => made.ObserveUsingSyncRootEventually(syncRoot),
                _ => made.ObserveUsingSynchronizationContextEventually(new Immediate())
            };
            (root, view, shows) = (elements, synchronized, () =>
            {
                lock (syncRoot)
                    return [.. synchronized.Select(shown => shown.Number)];
            });
        }
        void add(int number)
        {
            if (kind == "dictionary context")
                dictionary.Add(number, number);
            else
                list.Add(number);
        }
        void remove(int number)
        {
            if (kind == "dictionary context")
                dictionary.Remove(number);
            else
                list.Remove(number);
        }
        using (root)
        {
            using (view)
            {
                var failing = 1;
                applying.SetValue(null, (Action<object, object>)((_, _) =>
                {
                    if (Interlocked.Exchange(ref failing, 0) == 1)
                        throw new InvalidOperationException("a defect");
                }));
                add(3);
                Until(() => reports.Contains(ObserverFaultKind.OwnerOutOfStep), "the failure was never reported");
                add(4);
                Until(() => shows().SequenceEqual([1, 2, 3, 4]), "the query never held what its source does");
                Assert.IsEmpty(disposed);
                remove(3);
                Until(() => shows().SequenceEqual([1, 2, 4]) && !disposed.IsEmpty, "what left was never disposed of");
                remove(1);
                Until(() => shows().SequenceEqual([2, 4]) && disposed.Count > 1, "what left next was never disposed of");
                Assert.AreEqual("3, 1", string.Join(", ", disposed));
            }
        }
    }

    /// <summary>
    /// A member changed as an operand which has only just been reached reads it, and which then throws, is read again, so that the observation shows what the member is now rather than what was thrown for what it was
    /// </summary>
    [TestMethod]
    public void AnOperandWhichThrowsAsItIsFirstReachedIsEvaluatedAgain()
    {
        var node = new Node(-1);
        using var observation = new ExpressionObserver().Observe(element => element.Flag ? Checked(element.Value) : 0, node);
        reading = () => node.Value = 5;
        node.Flag = true;
        Assert.IsNull(observation.Evaluation.Fault);
        Assert.AreEqual(5, observation.Evaluation.Result);
    }

    /// <summary>
    /// The same holds of a key taken by the comparer of a grouping, and where an operand past the one which throws reads through a link, the link is followed while it throws
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AKeyWhichThrowsAsItIsFirstReachedIsTakenOnceItDoesNot(bool followsALink)
    {
        var reports = new ConcurrentQueue<ObserverFaultKind>();
        var observer = Observer(reports);
        var node = new Node(-1) { Next = new(1) };
        using var root = observer.ObserveReadOnlyList(new ObservableCollection<Node>([node]));
        Expression<Func<Node, int>> selector = followsALink ? element => element.Flag ? Checked(element.Value) + element.Next!.Value : 0 : element => element.Flag ? Checked(element.Value) : 0;
        using var groups = root.ObserveGroupBy(selector, new Modulo(10));
        if (!followsALink)
            reading = () => node.Value = 5;
        node.Flag = true;
        if (followsALink)
        {
            Assert.IsNotNull(groups.OperationFault);
            var next = new Node(2);
            node.Next = next;
            Assert.AreEqual(1, next.Handlers);
            node.Value = 5;
            node.Value = -1;
            Assert.IsNotNull(groups.OperationFault);
            var another = new Node(4);
            node.Next = another;
            Assert.AreEqual("0, 1", $"{next.Handlers}, {another.Handlers}");
            node.Value = 5;
        }
        Assert.IsNull(groups.OperationFault);
        Assert.AreEqual(followsALink ? 9 : 5, groups.Single().Key);
        Assert.IsEmpty(reports);
    }
}
