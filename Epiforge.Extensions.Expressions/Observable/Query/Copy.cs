namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The elements of another query as they are told somewhere else, and later
/// </summary>
/// <remarks>
/// Two threads meet here. The one which changes the query below only writes down what it hears. Whoever is asked to by <see cref="Ask"/> makes those changes here, one after the other, and what is over this belongs to them.
/// The steps of one change are written down together, and told as such.
/// Either of them may let go of this. What the query below no longer needs goes the way its changes go, behind them.
/// </remarks>
abstract class Copy<T>(Query<T> over, object? context) :
    Listed<T>(over.Observer, Gate.Of(context)),
    ICopy,
    IReader<T>
{
    /// <summary>
    /// What was heard since steps began
    /// </summary>
    List<Note>? gathered;

    bool isAsked;
    bool isCatchingUp;
    bool isOver;
    bool isParted;

    /// <summary>
    /// What isn't made here yet, which guards all that both threads use
    /// </summary>
    readonly Queue<List<Note>> pending = new();

    int steps;

    public int Left { get; set; }

    public int Number { get; } = over.Observer.NumberCopy();

    /// <summary>
    /// Has somebody call <see cref="CatchUp"/>
    /// </summary>
    protected abstract void Ask();

    /// <summary>
    /// Makes all changes written down so far, unless somebody is at it already, who then makes those too
    /// </summary>
    protected void CatchUp()
    {
        lock (pending)
        {
            if (isCatchingUp || isOver)
                return;
            isCatchingUp = true;
        }
        while (Next() is { } notes)
            Make(notes);
    }

    /// <summary>
    /// Forgets all which isn't made here, once nobody is at it any more
    /// </summary>
    void Finish()
    {
        Observer.Forget(this);
        while (pending.TryDequeue(out var notes))
            GoOn(notes);
    }

    void Gather(in Note note)
    {
        lock (pending)
        {
            if (isOver)
                return;
            (gathered ??= []).Add(note);
            if (steps > 0 || !HandOver())
                return;
        }
        TryAsk();
    }

    void GoOn(List<Note> notes)
    {
        foreach (var note in notes)
            if (note.Kept is { } kept)
                Discards.Add(Observer, kept);
        Discards.Sweep();
    }

    /// <summary>
    /// Leaves what was gathered to whoever makes it, and yields whether somebody has to be asked
    /// </summary>
    bool HandOver()
    {
        pending.Enqueue(gathered!);
        gathered = null;
        return !isAsked && (isAsked = true);
    }

    void IReader<T>.Hear(in Change<T> change)
    {
        if (change.Action == NotifyCollectionChangedAction.Reset)
        {
            Gather(new(change.Action, 0, 0, 0, over.ToArray()));
            return;
        }
        var elements = new T[change.New.Count];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = change.New[i].Root.Element;
        Gather(new(change.Action, change.Old.Count, change.From, change.To, elements));
    }

    void IReader<T>.HearFault() =>
        Gather(new(over.Fault));

    void IReader<T>.HearSteps(int by)
    {
        lock (pending)
        {
            steps += by;
            if (steps > 0 || gathered is null || !HandOver())
                return;
        }
        TryAsk();
    }

    public bool Keep(Kept kept)
    {
        lock (pending)
        {
            if (isOver)
            {
                if (isCatchingUp)
                    pending.Enqueue([new(kept)]);
                return isCatchingUp;
            }
            (gathered ??= []).Add(new(kept));
            if (steps > 0 || !HandOver())
                return true;
        }
        TryAsk();
        return true;
    }

    /// <summary>
    /// Parts from the query below on whichever thread lets go of this last, and leaves the rest to who is at it
    /// </summary>
    internal override void LetGo()
    {
        if (!CountOut())
            return;
        bool isIdle;
        lock (pending)
        {
            isOver = true;
            if (gathered is not null)
                HandOver();
            isIdle = !isCatchingUp;
        }
        Part();
        if (isIdle)
            Discards.Run(Finish);
    }

    void Make(List<Note> notes)
    {
        var changes = notes.Count(note => note.Kept is null);
        if (changes > 0)
        {
            using var telling = Chain.Current.BeginTelling(null);
            using var change = Gate.Enter();
            Begin();
            try
            {
                if (changes > 1)
                    BeginSteps();
                foreach (var note in notes)
                    if (note.Kept is null)
                        Make(note);
                if (changes > 1)
                    EndSteps();
            }
            finally
            {
                End();
            }
        }
        GoOn(notes);
    }

    void Make(in Note note)
    {
        if (note.Elements is not { } elements)
        {
            TellFault(note.Fault);
            return;
        }
        if (note.Action == NotifyCollectionChangedAction.Reset)
        {
            Exchange(Placed(elements));
            return;
        }
        var old = default(Few<Link<T>>);
        for (var i = 0; i < note.Count; ++i)
            old.Add(held[note.From + i]);
        if (note.Action == NotifyCollectionChangedAction.Move)
        {
            Exchange(Change<T>.Moved(old, note.From, note.To));
            return;
        }
        var @new = default(Few<Link<T>>);
        foreach (var element in elements)
            @new.Add(new Subject<T>(element));
        Exchange(Change<T>.Spliced(note.Count > 0 ? note.From : note.To, old, @new));
    }

    List<Note>? Next()
    {
        lock (pending)
        {
            if (pending.Count > 0)
                return pending.Dequeue();
            isAsked = isCatchingUp = false;
            if (!isOver)
                return null;
        }
        Finish();
        return null;
    }

    /// <summary>
    /// Notes that whoever was asked is done, whether or not all was made here
    /// </summary>
    protected void NoteAnswered()
    {
        lock (pending)
            isAsked = false;
    }

    public void Part()
    {
        lock (pending)
        {
            if (isParted)
                return;
            isParted = true;
            steps = 0;
        }
        over.Detach(this);
    }

    /// <summary>
    /// Joins the query below and begins with what it holds now
    /// </summary>
    internal void Start()
    {
        over.Attach(this);
        steps = over.Steps;
        held = Placed(over.ToArray());
        Take(over.Fault);
        Observer.Add(this);
    }

    protected override bool TakeDisturbance() =>
        false;

    void TryAsk()
    {
        try
        {
            Ask();
        }
        catch (Exception ex)
        {
            NoteAnswered();
            Refused(ex);
        }
    }

    /// <summary>
    /// Reports that whoever was asked threw, which leaves what is written down for the next time
    /// </summary>
    protected abstract void Refused(Exception exception);

    protected override void Unhook()
    {
    }

    /// <summary>
    /// One thing heard: a change with all it takes to make it, another fault, or something to be kept until this comes up
    /// </summary>
    readonly record struct Note(NotifyCollectionChangedAction Action, int Count, int From, int To, T[]? Elements, Exception? Fault = null, Kept? Kept = null)
    {
        internal Note(Exception? fault) :
            this(default, 0, 0, 0, null, fault)
        {
        }

        internal Note(Kept kept) :
            this(default, 0, 0, 0, null, null, kept)
        {
        }
    }
}
