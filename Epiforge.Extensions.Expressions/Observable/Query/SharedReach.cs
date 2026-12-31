namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a lambda captured and hears of, for all elements at once
/// </summary>
/// <remarks>
/// Some parts of a lambda depend on nothing else and carry nothing: a day worked out from a clock, say. Each is read once in a pass over all elements, and kept until the next.
/// What calls a method is read for each element all the same, and compared: the method may yield another value each time.
/// If all come out as before in that one, no element can have another outcome, so the pass may end there. An element which is read alone is compared with what was kept too, since the app may have changed something without a word.
/// </remarks>
sealed class SharedReach<T>(IOwner<T> owner, Step[] steps, bool[] areWithinOthers) :
    Reach<T>(owner, steps, null)
{
    static readonly object none = new();

    /// <summary>
    /// How many parts were begun and not yet read to their end; one which throws never is
    /// </summary>
    int begun;

    /// <summary>
    /// Whether some part came out another way in this pass, or was got to for the first time
    /// </summary>
    bool isAnyOther;

    /// <summary>
    /// Whether some element was read by another value than what is kept
    /// </summary>
    bool isMixed;

    /// <summary>
    /// Whether elements of the pass under way were given different values by the same part, as by a method which counts its calls
    /// </summary>
    bool isMixedInPass;

    bool isPassing;
    Part[] parts = [];

    /// <summary>
    /// Whether every part which any element got to was read in this pass, and came out as before
    /// </summary>
    internal bool IsAsBefore
    {
        get
        {
            if (isAnyOther || isMixed || isMixedInPass || begun != 0 || parts.Length == 0)
                return false;
            return !Array.Exists(parts, part => part is { Value: not null, IsFresh: false });
        }
    }

    internal bool MayBeAsBefore =>
        !isMixed && begun == 0 && parts.Length > 0;

    internal bool IsAnyOther =>
        isAnyOther;

    internal void BeginPass()
    {
        isPassing = true;
        isAnyOther = isMixedInPass = false;
        begun = 0;
        for (var i = 0; i < parts.Length; ++i)
            parts[i].IsFresh = false;
    }

    /// <summary>
    /// Ends a pass
    /// </summary>
    /// <param name="wereAllRead">Whether each element was read</param>
    internal void EndPass(bool wereAllRead)
    {
        isPassing = false;
        if (!wereAllRead)
        {
            isMixed |= isAnyOther || isMixedInPass;
            return;
        }
        isMixed = isMixedInPass;
        for (var i = 0; i < parts.Length; ++i)
            if (!parts[i].IsFresh)
                parts[i] = default;
    }

    /// <summary>
    /// Notes that a part is being read which calls something, and so is read for each element
    /// </summary>
    public int Begin(int index)
    {
        ++begun;
        return index;
    }

    /// <summary>
    /// Compares what such a part yielded with what it yielded for others
    /// </summary>
    public TValue Compare<TValue>(int index, TValue value)
    {
        --begun;
        if (index >= parts.Length)
            Array.Resize(ref parts, index + 1);
        ref var part = ref parts[index];
        var isAsBefore = part.Value is { } before && (value is null ? ReferenceEquals(before, none) : typeof(TValue) == typeof(object) ? Alike.Are(before, value) : before is TValue known && Alike.AreToTheBit(known, value));
        if (isPassing && !part.IsFresh)
        {
            part.IsFresh = true;
            isAnyOther |= !isAsBefore && !areWithinOthers[index];
        }
        else if (part.Value is not null)
        {
            if (areWithinOthers[index])
                return value;
            if (!isAsBefore && isPassing)
                isMixedInPass = true;
            else if (!isAsBefore)
                isMixed = true;
            return value;
        }
        if (!isAsBefore)
            part.Value = value is null ? none : value;
        NoteReader(ref part);
        return value;
    }

    /// <summary>
    /// Compares a value of any type, where there may be no code for its own
    /// </summary>
    public object? CompareAny(int index, object? value) =>
        Compare(index, value);

    public bool IsKept(int index)
    {
        if (isPassing && index < parts.Length && parts[index].IsFresh)
            return true;
        ++begun;
        return false;
    }

    public object? Keep(int index, object? value)
    {
        --begun;
        if (index >= parts.Length)
            Array.Resize(ref parts, index + 1);
        ref var part = ref parts[index];
        var isAsBefore = part.Value is { } before && Alike.Are(before, value ?? none);
        if (isPassing)
        {
            part.IsFresh = true;
            isAnyOther |= !isAsBefore && !areWithinOthers[index];
        }
        else if (part.Value is not null)
        {
            isMixed |= !isAsBefore && !areWithinOthers[index];
            return value;
        }
        if (!isAsBefore)
            part.Value = value ?? none;
        NoteReader(ref part);
        return value;
    }

    void NoteReader(ref Part part)
    {
        if (Reading is not { } reader)
            return;
        if (part.Reader is null)
            part.Reader = new(reader);
        else
            part.Reader.SetTarget(reader);
    }

    /// <summary>
    /// The element which is read now
    /// </summary>
    internal object? Reading { get; set; }

    /// <summary>
    /// Yields who got to a part when it was last kept, or <c>null</c> once all were yielded
    /// </summary>
    internal bool TryNextReader(ref int index, out object? reader)
    {
        reader = null;
        for (; index < parts.Length; ++index)
            if (parts[index] is { Value: not null, IsFresh: false, Reader: var known })
            {
                ++index;
                known?.TryGetTarget(out reader);
                return true;
            }
        return false;
    }

    public object? Value(int index) =>
        ReferenceEquals(parts[index].Value, none) ? null : parts[index].Value;

    struct Part
    {
        internal bool IsFresh;

        /// <summary>
        /// Who got to it, held weakly, since that may leave
        /// </summary>
        internal WeakReference<object>? Reader;

        internal object? Value;
    }
}
