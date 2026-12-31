namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What one query tells another, and what its consumers hear of as event arguments: a run of elements which left, a run which joined, and where
/// </summary>
readonly struct Change<T>
{
    Change(NotifyCollectionChangedAction action, in Few<Link<T>> old, int from, in Few<Link<T>> @new, int to, int leaf = 0, int[]? leaves = null)
    {
        Action = action;
        Old = old;
        From = from;
        New = @new;
        To = to;
        Leaf = leaf;
        this.leaves = leaves;
    }

    internal readonly NotifyCollectionChangedAction Action;
    internal readonly int From;

    /// <summary>
    /// Which of the queries a concat is made of this comes from, however deep down
    /// </summary>
    internal readonly int Leaf;

    /// <summary>
    /// How many elements each of those had before all were replaced, unless there is but one
    /// </summary>
    readonly int[]? leaves;

    internal readonly Few<Link<T>> New;
    internal readonly Few<Link<T>> Old;
    internal readonly int To;

    /// <summary>
    /// Other elements in place of all there were, which only a query over this one needs to know
    /// </summary>
    internal static Change<T> Reset(in Few<Link<T>> old, int[]? leaves = null) =>
        new(NotifyCollectionChangedAction.Reset, old, -1, default, -1, 0, leaves);

    internal static Change<T> Moved(in Few<Link<T>> moved, int from, int to) =>
        new(NotifyCollectionChangedAction.Move, moved, from, moved, to);

    /// <summary>
    /// One run in the place of another, either of which may be empty
    /// </summary>
    internal static Change<T> Spliced(int at, in Few<Link<T>> old, in Few<Link<T>> @new) =>
        old.Count == 0
            ? new(NotifyCollectionChangedAction.Add, old, -1, @new, at)
            : @new.Count == 0
                ? new(NotifyCollectionChangedAction.Remove, old, at, @new, -1)
                : new(NotifyCollectionChangedAction.Replace, old, at, @new, at);

    /// <summary>
    /// Yields the same as told by a concat, which has other elements and other queries before it
    /// </summary>
    internal Change<T> Behind(int elements, int leaves) =>
        new(Action, Old, From < 0 ? From : From + elements, New, To < 0 ? To : To + elements, Leaf + leaves);

    /// <summary>
    /// Where one run takes the place of another
    /// </summary>
    internal int At =>
        Old.Count > 0 ? From : To;

    /// <summary>
    /// Yields how many elements there were before this, given how many there were after it
    /// </summary>
    internal int CountBefore(int countAfter) =>
        Action == NotifyCollectionChangedAction.Reset ? Old.Count : countAfter - New.Count + Old.Count;

    /// <summary>
    /// Finds what stood in a place before this: either it left or moved, or it is still there, and the place becomes the one it has now
    /// </summary>
    internal Link<T>? Before(ref int place)
    {
        if (Action == NotifyCollectionChangedAction.Reset)
            return Old[place];
        if (place >= At && place < At + Old.Count)
            return Old[place - At];
        if (place >= At)
            place -= Old.Count;
        if (place >= To && New.Count > 0)
            place += New.Count;
        return null;
    }

    /// <summary>
    /// Takes this back from what there was after it
    /// </summary>
    internal void Undo(List<Link<T>> links)
    {
        if (Action == NotifyCollectionChangedAction.Reset)
            links.Clear();
        else if (New.Count > 0)
            links.RemoveRange(To, New.Count);
        if (Old.Count > 0)
            links.InsertRange(Math.Max(From, 0), Old.ToArray());
    }

    /// <summary>
    /// Takes this back from how many elements each query of a concat had after it
    /// </summary>
    internal void Undo(List<int> counts)
    {
        if (Action == NotifyCollectionChangedAction.Reset)
        {
            counts.Clear();
            counts.AddRange(leaves ?? [Old.Count]);
        }
        else
            counts[Leaf] += Old.Count - New.Count;
    }

    static T[] Elements(in Few<Link<T>> links)
    {
        var elements = new T[links.Count];
        for (var i = 0; i < elements.Length; ++i)
            elements[i] = links[i].Root.Element;
        return elements;
    }

    internal NotifyCollectionChangedEventArgs ToEventArgs() =>
        Action switch
        {
            NotifyCollectionChangedAction.Add when New.Count == 1 => new(Action, (object?)New[0].Root.Element, To),
            NotifyCollectionChangedAction.Add => new(Action, Elements(New), To),
            NotifyCollectionChangedAction.Remove when Old.Count == 1 => new(Action, (object?)Old[0].Root.Element, From),
            NotifyCollectionChangedAction.Remove => new(Action, Elements(Old), From),
            NotifyCollectionChangedAction.Replace when Old.Count == 1 && New.Count == 1 => new(Action, (object?)New[0].Root.Element, (object?)Old[0].Root.Element, To),
            NotifyCollectionChangedAction.Replace => new(Action, Elements(New), Elements(Old), To),
            NotifyCollectionChangedAction.Move when Old.Count == 1 => new(Action, (object?)Old[0].Root.Element, To, From),
            NotifyCollectionChangedAction.Move => new(Action, Elements(Old), To, From),
            _ => new(NotifyCollectionChangedAction.Reset)
        };
}
