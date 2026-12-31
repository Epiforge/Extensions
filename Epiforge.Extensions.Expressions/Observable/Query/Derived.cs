namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A query over another query, which hears the elements of that one too
/// </summary>
abstract class Derived<T, TResult> :
    Query<TResult>,
    ICaller,
    IOwner<T>,
    IReader<T>
{
    protected Derived(Query<T> over, Plan<T> plan) :
        base(over.Observer, over.Gate)
    {
        Over = over;
        this.plan = plan;
        shared = plan.Shared.Length > 0 ? new(this, plan.Shared, plan.AreWithinOthers) : null;
    }

    /// <summary>
    /// How many readings of one element may call for others by changing what the lambda reads, before a chain of them is ended
    /// </summary>
    const int MostCalls = 10_000;

    /// <summary>
    /// How many readings of an element called for others in one chain
    /// </summary>
    Dictionary<Node, (int Calls, int Depth)>? callers;

    /// <summary>
    /// Which chain those are of
    /// </summary>
    object? chain;

    /// <summary>
    /// Which of its element's calls the reading under way is, or zero while it changes nothing the lambda reads
    /// </summary>
    int call;

    /// <summary>
    /// How deep in the chain under way what is to be read next stands
    /// </summary>
    int depth;

    /// <summary>
    /// From how many elements on it's worth reading one twice to spare the others
    /// </summary>
    const int FewestToSpare = 16;

    HashSet<Node>? disturbed;
    Dictionary<Node, Exception>? faults;
    /// <summary>
    /// How many changes the query below had told when it last told this one
    /// </summary>
    int heard;

    bool isAllDisturbed;

    bool isFaultChanged;
    bool isOutcomeChanged;
    bool isOutcomeTold;
    bool isStarting;

    Queue<Change<T>>? missed;

    protected override int Waiting =>
        missed?.Count ?? 0;

    readonly Plan<T> plan;

    /// <summary>
    /// What the lambda is being read for
    /// </summary>
    Node? reading;

    readonly SharedReach<T>? shared;

    /// <summary>
    /// What the expressions of this query and of those below it throw by now
    /// </summary>
    protected Exception? FaultNow { get; private set; }

    /// <summary>
    /// Whether the query below has changed in a way this hasn't followed yet, or, below a concat, that one of its queries
    /// </summary>
    protected bool IsBehind(int leaf) =>
        missed is { Count: > 0 } || heard != Over.ChangesTold || Over.IsAhead(leaf);

    protected bool MayEnd =>
        plan.MayEnd;

    protected Query<T> Over { get; }

    protected virtual Exception FaultFor(Node node, Exception exception) =>
        new EvaluationFaultException(node.Element, exception);

    /// <summary>
    /// Whether this yields one value, which is told only once all steps of a change are taken
    /// </summary>
    protected virtual bool IsValue =>
        false;

    /// <summary>
    /// Notes that what this reads of a node's element threw, until reading it succeeds or it leaves
    /// </summary>
    protected void NoteFault(Node node, Exception exception)
    {
        (faults ??= [])[node] = FaultFor(node, exception);
        node.IsFaulted = true;
        UnsettleFault();
    }

    /// <summary>
    /// Notes the fault of a query which an element brought along, or that there is none any more
    /// </summary>
    protected void NoteFaultBelow(Node node, Exception? fault)
    {
        if (fault is not null)
        {
            (faults ??= [])[node] = fault;
            node.IsFaulted = true;
            UnsettleFault();
        }
        else if (node.IsFaulted)
            Mend(node);
        else
            return;
        if (IsBusy)
            return;
        Begin();
        End();
    }

    void Follow(in Change<T> change)
    {
        switch (change.Action)
        {
            case NotifyCollectionChangedAction.Move:
                Shift(change);
                break;
            case NotifyCollectionChangedAction.Reset:
                missed?.Clear();
                UnsettleFault();
                Pass(static query => query.Refill(new(query.Over.Links())));
                break;
            default:
                Splice(change);
                break;
        }
        if (Over.Count == 0)
            shared?.LetGo();
    }

    public void Hear(in Change<T> change)
    {
        if (IsReleased)
            return;
        heard = Over.ChangesTold;
        var chain = Chain.Current;
        NoteDepth(chain);
        if (IsBusy)
        {
            (missed ??= []).Enqueue(change);
            Disturb();
            return;
        }
        Begin(chain);
        try
        {
            Follow(change);
        }
        finally
        {
            End(chain);
            depth = 0;
        }
    }

    void IOwner<T>.Hear(Placed<T> node) =>
        Hear((Node)node);

    void Hear(Node node)
    {
        if (IsReleased || node.HasLeft)
            return;
        var chain = Chain.Current;
        if (!chain.GoesOn() && HasCalled(node))
            return;
        NoteDepth(chain);
        if (IsBusy)
        {
            (disturbed ??= []).Add(node);
            Disturb();
            return;
        }
        var before = chain.Depth;
        chain.Depth = depth;
        Begin(chain);
        try
        {
            Reconsider(node);
        }
        finally
        {
            End(chain);
            (chain.Depth, depth) = (before, 0);
        }
    }

    /// <summary>
    /// Hears that something changed which every element is judged by
    /// </summary>
    public void HearAll()
    {
        if (IsReleased)
            return;
        var chain = Chain.Current;
        if (!chain.GoesOn() && HasCalled(null))
            DisturbAllButCallers();
        else
            isAllDisturbed = true;
        NoteDepth(chain);
        Disturb();
        if (IsBusy)
            return;
        Begin();
        End();
        depth = 0;
    }

    public void HearFault()
    {
        if (IsReleased)
            return;
        UnsettleFault();
        if (IsBusy)
            return;
        Begin();
        End();
    }

    /// <summary>
    /// Evaluates all elements, for which what they have in common is read once
    /// </summary>
    void Pass(Action<Derived<T, TResult>> evaluate)
    {
        shared?.BeginPass();
        var wereAllRead = false;
        try
        {
            evaluate(this);
            wereAllRead = true;
        }
        finally
        {
            shared?.EndPass(wereAllRead);
        }
    }

    /// <summary>
    /// Whether what all elements have in common comes out as before, by which none can have another outcome; asks only those elements which got to it
    /// </summary>
    /// <remarks>
    /// If something is made anew for such an element, that has another outcome.
    /// </remarks>
    bool IsAllAsBefore(bool isMoreChanged)
    {
        if (isMoreChanged || Over.Count < FewestToSpare || !shared!.MayBeAsBefore)
            return false;
        shared.BeginPass();
        try
        {
            var next = 0;
            while (shared.TryNextReader(ref next, out var reader))
                if (reader is not Node { HasLeft: false } node || !TryReadAgain(node) || shared.IsAnyOther)
                    return false;
            return shared.IsAsBefore;
        }
        finally
        {
            shared.EndPass(false);
        }
    }

    /// <summary>
    /// Reads an element without regard to what comes out, or yields <c>false</c> if that throws or can't be done
    /// </summary>
    protected virtual bool TryReadAgain(Node node) =>
        false;

    protected bool TryReadAgain<TValue>(Evaluator<T, TValue> evaluate, Node node)
    {
        var own = node.Reach;
        own?.Begin();
        var current = Chain.Current;
        var before = (current.Caller, reading, call, shared!.Reading);
        (current.Caller, reading, call, shared.Reading) = (this, node, 0, node);
        var hasThrown = true;
        try
        {
            evaluate(node.Element, own, shared);
            hasThrown = false;
        }
        catch
        {
        }
        finally
        {
            (current.Caller, reading, call, shared.Reading) = before;
            own?.End(hasThrown);
        }
        return !hasThrown && own is not { HasReplaced: true };
    }

    /// <summary>
    /// Finds the node if there is but one; which of several is meant only the order of the chain tells
    /// </summary>
    static Node? Only(in Few<Placed<T>> nodes, Link<T> link, int leaf)
    {
        Node? only = null;
        for (var i = 0; i < nodes.Count; ++i)
            if (nodes[i] is Node { HasLeft: false } own && own.IsFrom(link, leaf))
            {
                if (only is not null)
                    return null;
                only = own;
            }
        return only;
    }

    /// <summary>
    /// Finds this query's node for an element which leaves, and has it speak no more
    /// </summary>
    protected Node Leaving(Link<T> link, int leaf)
    {
        var node = NodeOf(link, leaf);
        node.HasLeft = true;
        return node;
    }

    /// <summary>
    /// Finds this query's node for an element, which a concat may have from several queries
    /// </summary>
    /// <remarks>
    /// It hangs behind the link it was taken from, unless that one had left before.
    /// </remarks>
    protected Node NodeOf(Link<T> link, int leaf) =>
        Behind(link, link, leaf) ?? Behind(link.Root, link, leaf)!;

    Node? Behind(Link<T> start, Link<T> link, int leaf)
    {
        var steps = 0;
        for (var node = start.Next; node is not null; node = node.Next)
            if (node is Node { HasLeft: false } own && own.IsOf(this) && own.IsFrom(link, leaf))
                return own;
            else if (++steps == Subject<T>.MostWalked && Only(link.Root.NodesOf(this), link, leaf) is { } only)
                return only;
        return null;
    }

    protected void Mend(Node node)
    {
        node.IsFaulted = false;
        faults!.Remove(node);
        UnsettleFault();
    }

    /// <summary>
    /// Reads an element again
    /// </summary>
    protected abstract void Reconsider(Node node);

    /// <summary>
    /// Reads every element again
    /// </summary>
    protected abstract void ReconsiderAll();

    /// <summary>
    /// Takes other elements in place of all it had
    /// </summary>
    protected abstract void Refill(in Few<Link<T>> elements);

    /// <summary>
    /// Follows a run of elements which moved
    /// </summary>
    protected virtual void Shift(in Change<T> change)
    {
    }

    /// <summary>
    /// Takes a run of elements in the place of another, either of which may be empty
    /// </summary>
    protected abstract void Splice(in Change<T> change);

    /// <summary>
    /// Joins the query below before reading it, so that no change comes between
    /// </summary>
    internal void Start()
    {
        BeginBuilding();
        isStarting = true;
        try
        {
            Over.Attach(this);
            TakeSteps(Over.Steps);
            heard = Over.ChangesTold;
            UnsettleFault();
            Unsettle();
            Pass(static query => query.Refill(new(query.Over.Links())));
        }
        finally
        {
            isStarting = false;
            Begin();
            End();
        }
    }

    protected sealed override bool TakeDisturbance()
    {
        if (depth == 0)
            return TakeNext();
        var chain = Chain.Current;
        var before = chain.Depth;
        chain.Depth = depth;
        try
        {
            return TakeNext();
        }
        finally
        {
            chain.Depth = before;
        }
    }

    /// <summary>
    /// Reads all elements again unless what they have in common comes out as before
    /// </summary>
    void ReconsiderAllUnlessAsBefore()
    {
        var isMoreChanged = shared?.TakeWhetherMoreThanPartsChanged(plan.AsksMethods) ?? true;
        shared?.Begin();
        if (IsAllAsBefore(isMoreChanged))
        {
            shared!.End(true);
            return;
        }
        disturbed = null;
        shared?.Begin();
        Pass(static query => query.ReconsiderAll());
        shared?.End(faults is { Count: > 0 });
    }

    bool TakeNext()
    {
        if (missed is { Count: > 0 })
        {
            Follow(missed.Dequeue());
            return true;
        }
        if (isAllDisturbed)
        {
            isAllDisturbed = false;
            if (plan.Makes)
                BeginTelling();
            try
            {
                ReconsiderAllUnlessAsBefore();
            }
            finally
            {
                if (plan.Makes)
                    Discards.EndTelling();
            }
            return true;
        }
        if (disturbed is { } nodes)
        {
            disturbed = null;
            foreach (var node in nodes)
                if (!node.HasLeft && !IsReleased)
                    Reconsider(node);
            return true;
        }
        if (TakeOtherDisturbance() || TakeEndsOfSteps())
            return true;
        if (!isFaultChanged && !isOutcomeChanged)
            return false;
        if (Steps > 0 && IsValue && isOutcomeTold)
            return false;
        if (isFaultChanged)
            FaultNow = Together(Over.Fault, faults?.Values);
        isFaultChanged = isOutcomeChanged = false;
        isOutcomeTold = true;
        TellOutcome();
        return true;
    }

    protected sealed override void StepsAreTaken()
    {
        if (!IsValue)
            return;
        Disturb();
        if (IsBusy)
            return;
        Begin();
        End();
    }

    /// <summary>
    /// Takes one thing noted while this was busy of those which only some queries know, or yields <c>false</c> if there is none
    /// </summary>
    protected virtual bool TakeOtherDisturbance() =>
        false;

    /// <summary>
    /// Tells what is left to tell once nothing else is
    /// </summary>
    protected virtual void TellOutcome() =>
        TellFault(FaultNow);

    void DisturbAllButCallers()
    {
        foreach (var link in Over.Links())
            for (var one = link.Root.Next; one is not null; one = one.Next)
                if (one is Node node && node.IsOf(this) && !HasCalled(node))
                    (disturbed ??= []).Add(node);
    }

    /// <summary>
    /// Has what is to be read next stand one deeper than the reading which called for it, or as deep as the change which it follows
    /// </summary>
    void NoteDepth(Chain chain)
    {
        var called = chain.Caller is null ? chain.Depth : chain.Depth + 1;
        if (called > depth)
            depth = called;
    }

    /// <summary>
    /// Whether a reading of an element, or of any, called for others in the chain under way
    /// </summary>
    bool HasCalled(Node? node) =>
        callers is { Count: > 0 } && ReferenceEquals(chain, Chain.Current.Mark) && (node is null || callers.ContainsKey(node));

    bool ICaller.MayCall()
    {
        if (call == 0)
        {
            var mark = Chain.Current.Mark;
            if (!ReferenceEquals(chain, mark))
                (callers, chain) = ([], mark);
            var depth = Chain.Current.Depth;
            callers!.TryGetValue(reading!, out var last);
            if (depth >= last.Depth)
                callers[reading!] = last = (last.Calls + 1, depth + 1);
            call = last.Calls;
        }
        return call <= MostCalls;
    }

    /// <summary>
    /// Has the outcome told once the change under way is over
    /// </summary>
    protected void Unsettle()
    {
        isOutcomeChanged = true;
        Disturb();
    }

    void UnsettleFault()
    {
        isFaultChanged = true;
        Disturb();
    }

    /// <summary>
    /// Evaluates what this reads of a node's element, or notes what it threw
    /// </summary>
    protected bool TryEvaluate<TValue>(Evaluator<T, TValue> evaluate, Node node, out TValue value)
    {
        var own = node.Reach;
        if (plan.Makes)
            BeginTelling();
        own?.Begin();
        var current = Chain.Current;
        var before = (current.Caller, reading, call);
        (current.Caller, reading, call) = (this, node, 0);
        var readBefore = shared?.Reading;
        if (shared is not null)
            shared.Reading = node;
        var hasThrown = true;
        try
        {
            value = evaluate(node.Element, own, shared);
            hasThrown = false;
            if (node.IsFaulted)
                Mend(node);
            return true;
        }
        catch (Exception ex)
        {
            NoteFault(node, ex);
            value = default!;
            return false;
        }
        finally
        {
            (current.Caller, reading, call) = before;
            if (shared is not null)
                shared.Reading = readBefore;
            own?.End(hasThrown);
            if (plan.Makes)
                Discards.EndTelling();
        }
    }

    /// <summary>
    /// Evaluates for the only element there is, and lets go of what it captured and doesn't get to any more
    /// </summary>
    protected bool TryEvaluateAlone<TValue>(Evaluator<T, TValue> evaluate, Node node, out TValue value)
    {
        shared?.Begin();
        var isRead = TryEvaluate(evaluate, node, out value);
        shared?.End(!isRead);
        return isRead;
    }

    protected sealed override void Unhook()
    {
        Over.Detach(this);
        if (shared is not null)
            Discards.LetGo(shared);
        UnhookNodes();
    }

    protected abstract void UnhookNodes();

    /// <summary>
    /// One element in one place of one query
    /// </summary>
    internal class Node :
        Placed<T>
    {
        internal Node(Derived<T, TResult> owner, Link<T> taken)
        {
            Root = taken.Root;
            isReaching = owner.plan.Own.Length > 0 && !(owner.plan.LooksIntoElementOnly && Root.Element is not (INotifyCollectionChanged or INotifyDictionaryChanged));
            keeper = isReaching ? new Reach<T>(owner, owner.plan.Own, this) : owner;
            Root.Add(this, taken, owner.Observer, owner.isStarting);
        }

        readonly bool isReaching;

        /// <summary>
        /// The query this is of, or, where the lambda gets to other objects from the element, what hears those and knows the query
        /// </summary>
        /// <remarks>
        /// It is made by what <see cref="isReaching" /> says, and neither is ever set again, so that says its type for certain, which isn't asked at every change.
        /// </remarks>
        readonly object keeper;

        internal T Element =>
            Root.Element;

        Derived<T, TResult> Owner =>
            Unsafe.As<Derived<T, TResult>>(Reach?.Owner ?? keeper);

        internal Reach<T>? Reach =>
            isReaching ? Unsafe.As<Reach<T>>(keeper) : null;

        internal override Gate Gate =>
            Owner.Gate;

        internal override object Keeper =>
            Owner;

        internal override bool Listens =>
            Owner.plan.Listens;

        internal override Subject<T> Root { get; }

        internal override void Hear(string? propertyName)
        {
            var owner = Owner;
            if (owner.plan.Reads(propertyName) && !Contents.AreAnnouncedWith(propertyName, Element))
                owner.Hear(this);
        }

        /// <summary>
        /// Whether this was taken from that link, of that query of a concat, where the same element may stand in several places
        /// </summary>
        internal virtual bool IsFrom(Link<T> link, int leaf) =>
            true;

        internal bool IsOf(Derived<T, TResult> owner) =>
            Owner == owner;

        internal void Leave(Derived<T, TResult> owner)
        {
            HasLeft = true;
            owner.callers?.Remove(this);
            if (IsFaulted)
                owner.Mend(this);
            Root.Remove(this, owner.Observer, owner.IsReleased);
            if (Reach is { } reach)
                Discards.LetGo(reach);
        }
    }
}
