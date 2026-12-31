namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A list of the app's, of which this keeps a copy, so that queries over it see each change as it is told
/// </summary>
sealed class Source<T> :
    Listed<T>,
    IHears,
    ISource
{
    /// <param name="observer">The observer</param>
    /// <param name="list">The list</param>
    /// <param name="given">What the observer knows this by, or null if it is for whoever made it alone</param>
    internal Source(CollectionObserver observer, IReadOnlyList<T> list, object? given) :
        base(observer, observer.Gate)
    {
        this.given = given;
        lent = (list as ILent)?.Another();
        this.list = list = lent as IReadOnlyList<T> ?? list;
        Begin();
        try
        {
            if (list is INotifyCollectionChanged)
                Observer.Hearings.Begin(this, list, HearingKind.Contents, true);
            try
            {
                held = Placed(list);
            }
            catch
            {
                StopListening();
                lent?.Dispose();
                throw;
            }
        }
        catch
        {
            Abandon();
            throw;
        }
        End();
    }

    readonly object? given;
    readonly IDisposable? lent;
    readonly IReadOnlyList<T> list;
    Queue<NotifyCollectionChangedEventArgs>? missed;

    protected override int Waiting =>
        missed?.Count ?? 0;

    /// <summary>
    /// Whether what an event says was there is what this holds, and, unless the list has changed again since, what it says is there now is what the list holds
    /// </summary>
    bool Fits(NotifyCollectionChangedEventArgs e)
    {
        var old = e.OldItems?.Count ?? 0;
        var @new = e.NewItems?.Count ?? 0;
        return e.Action != NotifyCollectionChangedAction.Reset
            && (old == 0 || e.OldStartingIndex >= 0 && e.OldStartingIndex + old <= held.Count && AreHeld(e.OldItems!, e.OldStartingIndex))
            && (@new == 0 || e.NewStartingIndex >= 0 && e.NewStartingIndex <= held.Count - old)
            && (missed is { Count: > 0 } || list.Count == held.Count - old + @new && (@new == 0 || AreListed(e.NewItems!, e.NewStartingIndex)));
    }

    /// <inheritdoc/>
    public Query<TElement>? As<TElement>()
    {
        if (typeof(T).IsValueType || typeof(TElement).IsValueType || given is not IReadOnlyList<T> whole || !IsOneList(whole) || !TryUse())
            return null;
        try
        {
            return Handle<T>.CastOf<TElement>(this);
        }
        finally
        {
            LetGo();
        }
    }

    /// <summary>
    /// Whether a list is one of a single type, and of others only as far as its elements are of those too
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "An interface which isn't there any more is one nobody can ask for")]
    static bool IsOneList(IReadOnlyList<T> list) =>
        list.GetType().GetInterfaces().Count(static one => one.IsGenericType && one.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)) == 1;

    void Follow(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Move && IsMoved(e))
            return;
        if (!TryRead(e, out var old, out var @new))
        {
            missed?.Clear();
            if (e.Action == NotifyCollectionChangedAction.Reset || !IsHeld())
                Reread();
            return;
        }
        Exchange(e.Action == NotifyCollectionChangedAction.Move
            ? Change<T>.Moved(@new, e.OldStartingIndex, e.NewStartingIndex)
            : Change<T>.Spliced(old.Count > 0 ? e.OldStartingIndex : e.NewStartingIndex, old, @new));
    }

    void IHears.Hear(object? sender, EventArgs args)
    {
        var e = (NotifyCollectionChangedEventArgs)args;
        using var change = Gate.Enter();
        if (IsReleased)
            return;
        if (IsBusy)
        {
            (missed ??= []).Enqueue(e);
            Disturb();
            return;
        }
        Begin();
        try
        {
            Follow(e);
        }
        finally
        {
            End();
        }
    }

    void Reread()
    {
        Places<T, Subject<T>> read;
        try
        {
            read = Placed(list);
        }
        catch (Exception ex)
        {
            Observer.Report(ex, ObserverFaultKind.OwnerOutOfStep, list);
            return;
        }
        Exchange(read);
    }

    protected override bool TakeDisturbance()
    {
        if (missed is not { Count: > 0 })
            return false;
        Follow(missed.Dequeue());
        return true;
    }

    /// <summary>
    /// Reads which elements an event says left and joined, unless it doesn't fit or says what can't be
    /// </summary>
    bool TryRead(NotifyCollectionChangedEventArgs e, out Few<Link<T>> old, out Few<Link<T>> @new)
    {
        old = @new = default;
        try
        {
            if (!Fits(e))
                return false;
            for (var i = 0; i < (e.OldItems?.Count ?? 0); ++i)
                old.Add(held[e.OldStartingIndex + i]);
            if (e.Action == NotifyCollectionChangedAction.Move)
                @new = old;
            else
                for (var i = 0; i < (e.NewItems?.Count ?? 0); ++i)
                    @new.Add(new Subject<T>((T)e.NewItems![i]!));
            return true;
        }
        catch
        {
            return false;
        }
    }

    void StopListening()
    {
        if (list is INotifyCollectionChanged)
            Observer.Hearings.End(this, list, HearingKind.Contents);
    }

    protected override void Unhook()
    {
        if (given is not null)
            Observer.Forget(given, this);
        StopListening();
        if (lent is not null)
            Discards.Run(lent.Dispose);
    }

    bool AreHeld(IList told, int at)
    {
        for (var i = 0; i < told.Count; ++i)
            if (!IsSame(told[i], held[at + i].Element))
                return false;
        return true;
    }

    bool AreListed(IList told, int at)
    {
        for (var i = 0; i < told.Count; ++i)
            if (!IsSame(told[i], list[at + i]))
                return false;
        return true;
    }

    /// <summary>
    /// Whether this shows already what a move brought about, as it may where this was made after the move and before it was told, or where something was moved among its equals
    /// </summary>
    /// <remarks>
    /// Where all between the two places is the same, a move changes nothing. Otherwise the whole list is compared, since one which is told of late may have been followed by other changes. Structures of the app's may be equal and still not be the same, so there the list is read again.
    /// </remarks>
    bool IsMoved(NotifyCollectionChangedEventArgs e)
    {
        if (missed is { Count: > 0 } || e.NewItems is not { Count: > 0 } moved)
            return false;
        var first = Math.Min(e.OldStartingIndex, e.NewStartingIndex);
        var end = Math.Max(e.OldStartingIndex, e.NewStartingIndex) + moved.Count;
        try
        {
            if (first < 0 || end > held.Count || list.Count != held.Count || !AreHeld(moved, e.NewStartingIndex))
                return false;
            var isAllTheSame = true;
            for (var i = first; i < end; ++i)
                if (!IsSame(list[i], held[i].Element))
                    return false;
                else
                    isAllTheSame = isAllTheSame && IsSame(moved[0], held[i].Element);
            if (!isAllTheSame && !IsHeld())
                return false;
            if (typeof(T).IsValueType && Same<T>.Are is null)
                for (var i = first; i < end; ++i)
                    if (!Alike.Are(list[i], held[i].Element))
                    {
                        Reread();
                        break;
                    }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Whether the list holds just what this does, as it may where this was made after the change and before it was told
    /// </summary>
    bool IsHeld()
    {
        try
        {
            if (list.Count != held.Count)
                return false;
            var i = 0;
            foreach (var one in list)
                if (i == held.Count || !IsSame(one, held[i++].Element))
                    return false;
            return i == held.Count;
        }
        catch
        {
            return false;
        }
    }

    static bool IsSame(object? told, T there) =>
        typeof(T).IsValueType ? (Same<T>.Are ?? EqualityComparer<T>.Default.Equals)((T)told!, there) : ReferenceEquals(told, there);
}
