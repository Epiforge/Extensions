namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Where a test may act as made values are disposed of, or see them read, which nothing but a test sets
/// </summary>
static class MadeValuesSeams
{
    /// <summary>
    /// Done by the thread which found no thread counted, before it makes sure of it
    /// </summary>
    internal static Action? FoundNoneCounted = null;

    /// <summary>
    /// Done by the thread which found a thread counted by an observer which reads the values, before it leaves a note with that one
    /// </summary>
    internal static Action? FoundReaderCounted = null;

    /// <summary>
    /// Done by the thread which leaves a note with a reader, once what leaves it lists the note and before the reader does
    /// </summary>
    internal static Action? ListedNote = null;

    /// <summary>
    /// Done by a thread which looks for one counting a thread, each time it has found a reader which counts none
    /// </summary>
    internal static Action? LookedAtReader = null;

    /// <summary>
    /// Done by a thread which reads something of an observer, with whether any observer counts the thread
    /// </summary>
    internal static Action<bool>? Read = null;
}

/// <summary>
/// Disposes of the values an engine's observations and queries made once nothing can hold them any longer: at an instant, after a value was let go of, at which no thread is inside a call into the library which has touched the engine or any which reads it, itself or through another
/// </summary>
/// <remarks>
/// <para>A query holds a value its source no longer does only while the change which takes it away is on its way, which is while a thread delivers or takes it or while it is in a query's inbox. Each such thread is counted until its outermost call ends, and a change is in an inbox only while a thread has that query's turn or is being given it, which touched the engine as it entered and lets the turn go only once it has found the inbox empty, so that the count is never zero while a change is on its way. No query is asked what reads it, so that this holds whatever the operators between and whether or not they had anything to announce.</para>
/// <para>Each engine counts only its own threads, and how many ever came, in one word. One becomes a reader of another as a thread it counts reads a query or an observation of the other, before what is read is yielded, and stays one, weakly, so that neither keeps the other. Since a query of a reader can hold what the maker let go of for as long as a thread the reader counts is on its way with the change, a value is disposed of only once the maker and every reader, and every reader of those, are seen with no thread counted at one instant, for which each word is read twice: where none has moved between the last of the first readings and the first of the second, none counted a thread then.</para>
/// <para>No thread waits for another: a value is put aside, and the thread which brings the count to zero disposes of it, holding no lock of the library. Where a reader still counts a thread, a note is left with it, and the thread which brings that reader's count to zero looks again; the note is taken back once nothing waits. A handler which does not return therefore keeps what its own observer let go of, and what every observer its own observer reads let go of, from being disposed of until it does.</para>
/// <para>Every call is counted, from when it first touches the engine, whether or not anything the engine observes makes values yet, since what does may come to be observed as the call goes on.</para>
/// <para>The counts have to come to zero together: while several threads are inside calls which touch the maker or those which read it, one always beginning before the last of the others ends, what the maker let go of waits, and nothing bounds how much of it there comes to be.</para>
/// <para>A query which applies its changes later, on a context, is counted only until it has been given them, and so holds what it shows itself (see <see cref="Query.ShownValues{T}"/>). A consumer's own collection or object which hands on what it took of a query before is not seen to, so that a query of another observer reading it can hold a value the maker disposes of.</para>
/// </remarks>
sealed class MadeValues(ExpressionObserver? observer)
{
    /// <summary>
    /// What interrupts kept the observations whose made values these are from doing, which names itself here as it is made
    /// </summary>
    internal OwedWork? Owed;

    sealed class LetGo(object value, IHousekeepingReporter reporter, bool sparesAdopted, bool isCounted)
    {
        internal LetGo? Next;
        internal long Number;

        internal void Dispose(ExpressionObserver observer)
        {
            try
            {
                var isLeft = !DirectRemake.Retired(value) && sparesAdopted;
                if (HeldValues.IsHeldNoLonger(value, isCounted) && !isLeft)
                    observer.DisposeIfPossible(value);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                var (kind, subject) = HousekeepingFaults.RoleOf(ex, ObserverFaultKind.LibraryDefect);
                reporter.ReportHousekeeping(ex, kind, subject);
            }
        }
    }

    /// <summary>
    /// What a maker leaves with a reader which counts a thread, so that the maker looks again as that reader counts none
    /// </summary>
    sealed class Note(MadeValues maker, MadeValues reader)
    {
        internal readonly MadeValues Maker = maker;
        internal readonly MadeValues Reader = reader;
        internal bool IsTakenBack;
    }

    /// <summary>
    /// What a thread looks through the readers with, kept from one time to the next
    /// </summary>
    sealed class Looking
    {
        internal readonly List<(MadeValues Values, long State)> Reached = [];
        internal readonly HashSet<MadeValues> Seen = [];
    }

    /// <summary>
    /// What a thread which begins to be counted adds to the word: one thread counted, and one more which ever was
    /// </summary>
    const long arrival = (1L << 32) + 1;

    [ThreadStatic]
    static Looking? looking;

#if IS_NET_9_0_OR_GREATER
    readonly Lock access = new();
#else
    readonly object access = new();
#endif
    /// <summary>
    /// The values let go of and not yet disposed of, in the order they were, which each thread only looks at until it has found that nothing can hold them; only changed under the lock
    /// </summary>
    LetGo? first, last;
    long lastNumber;
    /// <summary>
    /// The notes this has left with readers, at most one with each; only touched under the lock
    /// </summary>
    List<Note>? notes;
    /// <summary>
    /// Those which read this, replaced whole as one is added
    /// </summary>
    WeakReference<MadeValues>[] readers = [];
    WeakReference<MadeValues>? self;
    /// <summary>
    /// How many threads are counted, in the low half, and how many ever were, in the high one
    /// </summary>
    long state;
    /// <summary>
    /// The notes left with this by those it reads; only changed under the lock
    /// </summary>
    List<Note>? waiting;

    WeakReference<MadeValues> Self =>
        Volatile.Read(ref self) is { } made ? made : Interlocked.CompareExchange(ref self, new(this), null) ?? self!;

    static bool CountsAny(long state) =>
        (state & uint.MaxValue) != 0;

    /// <summary>
    /// Gets whether values let go of here are disposed of, which they are not for an expression observer other than this library's, having no policy to dispose of them by
    /// </summary>
    internal bool Disposes =>
        observer is not null;

    /// <summary>
    /// Has the values of this disposed of only while the one specified counts no thread either, from before anything of this is yielded to a thread which that one counts
    /// </summary>
    internal void AddReader(MadeValues reader)
    {
        if (ReferenceEquals(reader, this))
            return;
        var added = reader.Self;
        while (Volatile.Read(ref readers) is var had && Array.IndexOf(had, added) < 0)
            if (ReferenceEquals(Interlocked.CompareExchange(ref readers, [.. had.Where(each => each.TryGetTarget(out _)), added], had), had))
                return;
    }

    /// <summary>
    /// Counts the calling thread until its outermost call into the library ends, where it is inside one and not counted yet
    /// </summary>
    internal void Touch()
    {
        if (ObserverReports.IsInside)
            TouchInside();
    }

    /// <summary>
    /// Counts the calling thread as <see cref="Touch"/> does, where it is known to be inside a call into the library
    /// </summary>
    internal void TouchInside()
    {
        if (ObserverReports.IsFirstTouchOf(this))
            Interlocked.Add(ref state, arrival);
    }

    /// <summary>
    /// Disposes of a value something of the engine made and holds no longer, once nothing else can hold it, what that throws being reported through the reporter specified; a value marked as retiring which a consumer took over meanwhile is left to the consumer where <paramref name="sparesAdopted"/> is set
    /// </summary>
    internal void LetGoOf(object? value, IHousekeepingReporter reporter, bool sparesAdopted = false)
    {
        if (observer is null || value is not (IDisposable or IAsyncDisposable))
        {
            DirectRemake.Retired(value);
            return;
        }
        using var reports = new ObserverReports(this);
        var put = new LetGo(value, reporter, sparesAdopted, HeldValues.LetGo(value));
        using (OwedInterrupts.EnterLeaf(access))
        {
            put.Number = ++lastNumber;
            if (last is null)
                first = put;
            else
                last.Next = put;
            Volatile.Write(ref last, put);
        }
    }

    /// <summary>
    /// Counts the calling thread no longer, its outermost call into the library having ended, and, where no thread is counted any more, disposes of what was let go of, here and by whoever left a note, none of which throws here
    /// </summary>
    internal void Leave()
    {
        if (CountsAny(Interlocked.Decrement(ref state)))
            return;
        if (Volatile.Read(ref last) is not null)
            DisposeOfUnheld(null);
        if (Volatile.Read(ref waiting) is null)
            return;
        List<Note>? left;
        using (OwedInterrupts.EnterLeaf(access))
        {
            left = waiting;
            Volatile.Write(ref waiting, null);
        }
        for (var i = 0; i < (left?.Count ?? 0); ++i)
            left![i].Maker.DisposeOfUnheld(left[i]);
    }

    /// <summary>
    /// Disposes of every value let go of so far where nothing can hold them, once the note which had this look, where one did, is no longer one left
    /// </summary>
    /// <remarks>
    /// Every way out leaves what is still listed to another thread. One this counts, or counted as it looked, finds the values as it leaves, since they were listed before. One a reader counts, or counted as this looked, finds the note as it leaves, where the note was left before; where it was not, this leaves it and looks once more, so that it looks no more often than there are readers, however many threads come and go
    /// </remarks>
    void DisposeOfUnheld(Note? answered)
    {
        try
        {
            if (answered is not null)
                using (OwedInterrupts.EnterLeaf(access))
                    notes?.Remove(answered);
            while (true)
            {
                if (Volatile.Read(ref last) is not { Number: var number })
                {
                    if (TakeNotesBack())
                        return;
                    continue;
                }
                if (FindCounting() is not { } counting)
                    DisposeOf(Take(number));
                else if (ReferenceEquals(counting, this) || !LeaveNoteWith(counting))
                    return;
            }
        }
        catch (Exception ex) when (ex is not ThreadAbortException)
        {
            ObserverReports.Unclaimed(ex);
        }
    }

    /// <summary>
    /// Finds one of this and those which read it, themselves or through another, which counts a thread, or came to count one as they were looked at, or none where there was an instant at which none did
    /// </summary>
    MadeValues? FindCounting()
    {
        var own = Volatile.Read(ref state);
        if (CountsAny(own))
            return this;
        if (Volatile.Read(ref readers).Length == 0)
        {
            MadeValuesSeams.FoundNoneCounted?.Invoke();
            if (Volatile.Read(ref readers).Length == 0)
                return null;
        }
        var taken = looking ?? new();
        looking = null;
        var (reached, seen) = (taken.Reached, taken.Seen);
        try
        {
            reached.Add((this, own));
            seen.Add(this);
            for (var known = 0; known != reached.Count;)
            {
                known = reached.Count;
                for (var i = 0; i < reached.Count; ++i)
                {
                    var isAnyGone = false;
                    foreach (var each in Volatile.Read(ref reached[i].Values.readers))
                        if (!each.TryGetTarget(out var reader))
                            isAnyGone = true;
                        else if (seen.Add(reader))
                        {
                            var counted = Volatile.Read(ref reader.state);
                            if (CountsAny(counted))
                                return reader;
                            reached.Add((reader, counted));
                            MadeValuesSeams.LookedAtReader?.Invoke();
                        }
                    if (isAnyGone)
                        reached[i].Values.ForgetReadersGone();
                }
            }
            MadeValuesSeams.FoundNoneCounted?.Invoke();
            foreach (var (values, counted) in reached)
                if (Volatile.Read(ref values.state) != counted)
                    return values;
            return null;
        }
        finally
        {
            reached.Clear();
            seen.Clear();
            looking = taken;
        }
    }

    /// <summary>
    /// Determines whether something of the one specified has read something of this, itself or through another
    /// </summary>
    internal bool IsReadBy(MadeValues reader)
    {
        if (Volatile.Read(ref readers).Length == 0)
            return false;
        var reached = new List<MadeValues> { this };
        var seen = new HashSet<MadeValues> { this };
        for (var i = 0; i < reached.Count; ++i)
            foreach (var each in Volatile.Read(ref reached[i].readers))
                if (each.TryGetTarget(out var next) && seen.Add(next))
                {
                    if (ReferenceEquals(next, reader))
                        return true;
                    reached.Add(next);
                }
        return false;
    }

    void ForgetReadersGone()
    {
        var had = Volatile.Read(ref readers);
        Interlocked.CompareExchange(ref readers, [.. had.Where(each => each.TryGetTarget(out _))], had);
    }

    /// <summary>
    /// Leaves a note with a reader, yielding whether there was none yet
    /// </summary>
    bool LeaveNoteWith(MadeValues reader)
    {
        MadeValuesSeams.FoundReaderCounted?.Invoke();
        var note = new Note(this, reader);
        using (OwedInterrupts.EnterLeaf(access))
        {
            if (notes?.Exists(each => ReferenceEquals(each.Reader, reader)) ?? false)
                return false;
            (notes ??= []).Add(note);
        }
        MadeValuesSeams.ListedNote?.Invoke();
        using (OwedInterrupts.EnterLeaf(reader.access))
        {
            var left = reader.waiting ?? [];
            left.Add(note);
            Volatile.Write(ref reader.waiting, left);
        }
        Interlocked.MemoryBarrier();
        if (Volatile.Read(ref note.IsTakenBack))
            reader.GiveBack(note);
        return true;
    }

    /// <summary>
    /// Takes back every note this left, so that no reader keeps this for it, where no value is listed, yielding whether none is
    /// </summary>
    bool TakeNotesBack()
    {
        List<Note>? left;
        using (OwedInterrupts.EnterLeaf(access))
        {
            if (last is not null)
                return false;
            left = notes;
            notes = null;
        }
        for (var i = 0; i < (left?.Count ?? 0); ++i)
        {
            Volatile.Write(ref left![i].IsTakenBack, true);
            Interlocked.MemoryBarrier();
            left[i].Reader.GiveBack(left[i]);
        }
        return true;
    }

    void GiveBack(Note note)
    {
        using (OwedInterrupts.EnterLeaf(access))
            if (waiting is { } left && left.Remove(note) && left.Count == 0)
                Volatile.Write(ref waiting, null);
    }

    /// <summary>
    /// Takes out of the list every value up to the one of the number specified which another thread has not taken out
    /// </summary>
    LetGo? Take(long number)
    {
        using (OwedInterrupts.EnterLeaf(access))
        {
            if (first is not { } taken || taken.Number > number)
                return null;
            var end = taken;
            if (last!.Number <= number)
                end = last;
            else
                while (end.Next!.Number <= number)
                    end = end.Next;
            first = end.Next;
            end.Next = null;
            if (first is null)
                Volatile.Write(ref last, null);
            return taken;
        }
    }

    void DisposeOf(LetGo? taken)
    {
        if (taken is null)
            return;
        using var reports = new ObserverReports(this);
        for (var each = taken; each is not null; each = each.Next)
            try
            {
                each.Dispose(observer!);
            }
            catch (Exception ex) when (ex is not ThreadAbortException)
            {
                ObserverReports.Unclaimed(ex);
            }
    }
}
