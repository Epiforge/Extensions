namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Observations made by subscribing directly, disposed of while an evaluation is about to attach a subscription it had not needed before
/// </summary>
/// <remarks>
/// The disposal comes either from another thread, while the evaluation is held part way through inside a read, or from that read itself. From another thread the observation leaves the tearing down to the thread evaluating, which does it once the subscription is attached. From the read itself the observation is torn down at once, and the subscription attached afterwards is one only the attaching can detach. A test which fails therefore fails every time.
/// These are of the fast path alone because the interleaving cannot be forced on the graph this way: its nodes evaluate one at a time, so the read which holds the evaluation is never part of the evaluation which attaches
/// </remarks>
[TestClass]
public class ReleaseDuringAttachment
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A link of a chain which counts the handlers on its event and the reads of its rank, and whose next read of its rank, once armed, signals that it has read and then waits to be released before returning what it read
    /// </summary>
    public sealed class Link :
        INotifyPropertyChanged
    {
        readonly object access = new();
        int armed;
        int handlers;
        Action? intercept;
        Link? next;
        PropertyChangedEventHandler? propertyChanged;
        int rank;
        int reads;

        /// <summary>
        /// Another link read through this one, which as a field is read once, when an observation is built, and so is followed by nothing
        /// </summary>
        public Link? Gate;

        public int Handlers =>
            Volatile.Read(ref handlers);

        public Link? Next
        {
            get => Volatile.Read(ref next);
            set
            {
                Volatile.Write(ref next, value);
                Volatile.Read(ref propertyChanged)?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
            }
        }

        public int Rank
        {
            get
            {
                Interlocked.Increment(ref reads);
                var read = Volatile.Read(ref rank);
                Interlocked.Exchange(ref intercept, null)?.Invoke();
                if (Interlocked.Exchange(ref armed, 0) == 1)
                {
                    Reading.Set();
                    if (!Released.Wait(patience))
                        throw new TimeoutException("the test never released a held read");
                }
                return read;
            }
            set
            {
                Volatile.Write(ref rank, value);
                Volatile.Read(ref propertyChanged)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public ManualResetEventSlim Reading { get; } = new();

        public int Reads =>
            Volatile.Read(ref reads);

        public ManualResetEventSlim Released { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (access)
                {
                    propertyChanged += value;
                    ++handlers;
                }
            }
            remove
            {
                lock (access)
                {
                    propertyChanged -= value;
                    --handlers;
                }
            }
        }

        public void Arm() =>
            Volatile.Write(ref armed, 1);

        /// <summary>
        /// Has the next read of the rank do something before it returns, on the thread reading
        /// </summary>
        public void Intercept(Action action) =>
            Volatile.Write(ref intercept, action);
    }

    static void AwaitSignal(ManualResetEventSlim signal, string what)
    {
        if (!signal.Wait(patience))
            Assert.Fail($"the {what} never began");
    }

    /// <summary>
    /// An observation disposed of while the evaluation which first reaches a deferred operand is under way leaves nothing subscribed to what that operand reads
    /// </summary>
    [TestMethod]
    public void DisposalBeforeADeferredOperandIsFirstAttachedLeavesNothingAttached()
    {
        var gate = new Link();
        var subject = new Link { Gate = gate, Rank = 1 };
        var observer = ExpressionObserverHelpers.Create(true);
        var observation = observer.Observe(s => s.Gate!.Rank > 0 && s.Rank > 0, subject);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the shape this test exists to hold part way through");
        Assert.IsFalse(observation.Evaluation.Result);
        var readsBefore = subject.Reads;
        gate.Arm();
        var changing = Task.Run(() => gate.Rank = 1);
        AwaitSignal(gate.Reading, "evaluation");
        var disposing = Task.Run(observation.Dispose);
        if (!disposing.Wait(patience))
            Assert.Fail("the disposal waited for the evaluation it met");
        gate.Released.Set();
        if (!changing.Wait(patience))
            Assert.Fail("the change never finished");
        Assert.IsTrue(subject.Reads > readsBefore, "the evaluation held never reached the deferred operand, so nothing was attached for the disposal to meet");
        Assert.AreEqual(0, subject.Handlers, "the deferred operand's source is still subscribed to");
        Assert.AreEqual(0, gate.Handlers, "the source read before the deferred operand is still subscribed to");
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the disposed observation left nodes cached");
    }

    /// <summary>
    /// An observation disposed of while the evaluation which finds a chain's intermediate replaced is under way leaves nothing subscribed to the intermediate it had followed or to the one it would have moved to
    /// </summary>
    [TestMethod]
    public void DisposalBeforeAChainsSubscriptionIsMovedLeavesNothingAttached()
    {
        var gate = new Link();
        var followed = new Link { Rank = 1 };
        var replacement = new Link { Rank = 2 };
        var subject = new Link { Gate = gate, Next = followed };
        var observer = ExpressionObserverHelpers.Create(true);
        var observation = observer.Observe(s => s.Next!.Rank + s.Gate!.Rank, subject);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the shape this test exists to hold part way through");
        Assert.AreEqual(1, observation.Evaluation.Result);
        Assert.AreEqual(1, followed.Handlers, "the chain's intermediate was not subscribed to, so there is no subscription to move");
        gate.Arm();
        var changing = Task.Run(() => subject.Next = replacement);
        AwaitSignal(gate.Reading, "evaluation");
        var disposing = Task.Run(observation.Dispose);
        if (!disposing.Wait(patience))
            Assert.Fail("the disposal waited for the evaluation it met");
        gate.Released.Set();
        if (!changing.Wait(patience))
            Assert.Fail("the change never finished");
        Assert.AreEqual(0, followed.Handlers, "the intermediate the chain had followed is still subscribed to");
        Assert.AreEqual(0, replacement.Handlers, "the intermediate the chain moved to is still subscribed to");
        Assert.AreEqual(0, subject.Handlers, "the start of the chain is still subscribed to");
        Assert.AreEqual(0, gate.Handlers, "the source read after the chain is still subscribed to");
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the disposed observation left nodes cached");
    }

    /// <summary>
    /// An observation disposed of by a read of the evaluation which then first reaches a deferred operand leaves nothing subscribed to what that operand reads, although it was torn down before the operand was attached
    /// </summary>
    [TestMethod]
    public void DisposalByTheEvaluationWhichFirstReachesADeferredOperandLeavesNothingAttached()
    {
        var gate = new Link();
        var subject = new Link { Gate = gate, Rank = 1 };
        var observer = ExpressionObserverHelpers.Create(true);
        var observation = observer.Observe(s => s.Gate!.Rank > 0 && s.Rank > 0, subject);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the shape this test exists to dispose of part way through");
        Assert.IsFalse(observation.Evaluation.Result);
        var readsBefore = subject.Reads;
        gate.Intercept(observation.Dispose);
        gate.Rank = 1;
        Assert.IsTrue(subject.Reads > readsBefore, "the evaluation which disposed of the observation never reached the deferred operand, so nothing was attached after the observation was torn down");
        Assert.AreEqual(0, subject.Handlers, "the deferred operand's source is still subscribed to");
        Assert.AreEqual(0, gate.Handlers, "the source read before the deferred operand is still subscribed to");
    }

    /// <summary>
    /// An observation disposed of by a read of the evaluation which finds a chain's intermediate replaced leaves nothing subscribed to the intermediate it would have moved to, although it was torn down before the subscription was moved
    /// </summary>
    [TestMethod]
    public void DisposalByTheEvaluationWhichMovesAChainsSubscriptionLeavesNothingAttached()
    {
        var gate = new Link();
        var followed = new Link { Rank = 1 };
        var replacement = new Link { Rank = 2 };
        var subject = new Link { Gate = gate, Next = followed };
        var observer = ExpressionObserverHelpers.Create(true);
        var observation = observer.Observe(s => s.Next!.Rank + s.Gate!.Rank, subject);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the shape this test exists to dispose of part way through");
        Assert.AreEqual(1, followed.Handlers, "the chain's intermediate was not subscribed to, so there is no subscription to move");
        var readsBefore = replacement.Reads;
        gate.Intercept(observation.Dispose);
        subject.Next = replacement;
        Assert.IsTrue(replacement.Reads > readsBefore, "the evaluation which disposed of the observation never read through the replacement, so it had nothing to move to");
        Assert.AreEqual(0, followed.Handlers, "the intermediate the chain had followed is still subscribed to");
        Assert.AreEqual(0, replacement.Handlers, "the intermediate the chain moved to is still subscribed to");
        Assert.AreEqual(0, subject.Handlers, "the start of the chain is still subscribed to");
        Assert.AreEqual(0, gate.Handlers, "the source read after the chain is still subscribed to");
    }

    /// <summary>
    /// What a method the observer disposes the return value of returns, which records as it is disposed of how many handlers the link it was opened over still had
    /// </summary>
    public sealed class Witness(Link watched) :
        IDisposable
    {
        public int HandlersAtDisposal { get; private set; } = -1;

        public int Value =>
            1;

        public void Dispose() =>
            HandlersAtDisposal = watched.Handlers;
    }

    public sealed class Opener
    {
        public Witness? Opened { get; private set; }

        [return: DisposeWhenDiscarded]
        public Witness Open(Link watched) =>
            Opened = new Witness(watched);
    }

    /// <summary>
    /// An observation being disposed of lets go of what a deferred operand reads before it disposes of a value it holds, as it lets go of what it reads outside every deferred operand
    /// </summary>
    [TestMethod]
    public void ADeferredOperandsSourceIsLetGoOfBeforeAHeldValueIsDisposedOf()
    {
        var gate = new Link { Rank = 1 };
        var opener = new Opener();
        var subject = new Link { Gate = gate, Rank = 1 };
        var observer = ExpressionObserverHelpers.Create(true);
        var observation = observer.Observe(s => s.Gate!.Rank > 0 && opener.Open(s).Value + s.Rank > 0, subject);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the shape this test exists to dispose of");
        Assert.IsTrue(observation.Evaluation.Result);
        Assert.AreEqual(1, subject.Handlers, "the deferred operand's source was not subscribed to, so there is nothing to let go of");
        observation.Dispose();
        Assert.IsNotNull(opener.Opened, "nothing was held for the observation to dispose of");
        Assert.AreEqual(0, opener.Opened.HandlersAtDisposal, "the held value was disposed of while the deferred operand's source was still subscribed to");
        Assert.AreEqual(0, subject.Handlers, "the deferred operand's source is still subscribed to");
    }

    /// <summary>
    /// A source which counts the handlers on its event and adds its name to what it shares with the others as one is removed
    /// </summary>
    public sealed class Recorded(string name, List<string> letGo) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;
        int rank;

        public int Handlers { get; private set; }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                propertyChanged += value;
                ++Handlers;
            }
            remove
            {
                propertyChanged -= value;
                --Handlers;
                letGo.Add(name);
            }
        }
    }

    /// <summary>
    /// Three sources, each read only where the gate beside it allows, all of which as fields are read once, when an observation is built, and so are followed by nothing
    /// </summary>
    public sealed class Gated
    {
        public Recorded? First;
        public Link? FirstGate;
        public Recorded? Second;
        public Link? SecondGate;
        public Recorded? Third;
        public Link? ThirdGate;
    }

    /// <summary>
    /// An observation being disposed of lets go of what its deferred operands read in the order of their places in the expression, whatever the order in which they were first reached
    /// </summary>
    [TestMethod]
    public void DeferredOperandsSourcesAreLetGoOfInTheOrderOfTheirPlacesInTheExpression()
    {
        var letGo = new List<string>();
        var subject = new Gated
        {
            First = new Recorded("first", letGo) { Rank = 1 },
            FirstGate = new Link(),
            Second = new Recorded("second", letGo) { Rank = 2 },
            SecondGate = new Link(),
            Third = new Recorded("third", letGo) { Rank = 4 },
            ThirdGate = new Link()
        };
        var observer = ExpressionObserverHelpers.Create(true);
        var observation = observer.Observe(s => (s.FirstGate!.Rank > 0 ? s.First!.Rank : 0) + (s.SecondGate!.Rank > 0 ? s.Second!.Rank : 0) + (s.ThirdGate!.Rank > 0 ? s.Third!.Rank : 0), subject);
        Assert.AreEqual(0, observer.CachedObservableExpressions, "the fast path declined the shape this test exists to dispose of");
        Assert.AreEqual(0, observation.Evaluation.Result);
        Assert.AreEqual(0, subject.First.Handlers + subject.Second.Handlers + subject.Third.Handlers, "an operand's source was subscribed to before the operand was reached, so the operands are not deferred");
        subject.ThirdGate.Rank = 1;
        Assert.AreEqual(4, observation.Evaluation.Result, "the third operand was not the first reached");
        Assert.AreEqual(1, subject.Third.Handlers, "the third operand's source was not subscribed to as it was reached");
        Assert.AreEqual(0, subject.First.Handlers + subject.Second.Handlers, "an operand's source was subscribed to before the operand was reached, so the operands are not deferred");
        subject.FirstGate.Rank = 1;
        Assert.AreEqual(5, observation.Evaluation.Result, "the first operand was not the second reached");
        Assert.AreEqual(1, subject.First.Handlers, "the first operand's source was not subscribed to as it was reached");
        Assert.AreEqual(0, subject.Second.Handlers, "the second operand's source was subscribed to before the operand was reached, so the operands are not deferred");
        subject.SecondGate.Rank = 1;
        Assert.AreEqual(7, observation.Evaluation.Result, "the second operand was not the last reached");
        Assert.AreEqual(1, subject.Second.Handlers, "the second operand's source was not subscribed to as it was reached");
        Assert.AreEqual(0, letGo.Count, "a deferred operand's source was let go of before the observation was disposed of");
        observation.Dispose();
        Assert.AreEqual("first,second,third", string.Join(",", letGo), "the deferred operands' sources were not let go of in the order of their places in the expression");
    }
}
