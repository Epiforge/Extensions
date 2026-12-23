namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The key/value pairs of a dictionary in the order of their keys, keeping apart those whose keys the ordering ties, which are in the order they joined, and yielding the pair at one end
/// </summary>
/// <remarks>
/// Joining, leaving or having its value replaced costs a pair comparisons by the ordering logarithmic in the places held, and, where it is tied, a lookup among those tied with it by the equality of the dictionary's keys, which takes as long as they are many where that equality gives every key one hash code. Only tied pairs are kept in anything more than the ordering itself. A pair which a change names by a key the dictionary takes for the one held, but which the ordering does not tie with it, is searched for among all the pairs held
/// </remarks>
sealed class KeyOrderedPairs<TKey, TValue>(IComparer<TKey> ordering, IEqualityComparer<TKey> equality, bool isLastOfTied)
    where TKey : notnull
{
    /// <summary>
    /// A place in the ordering, held by the pair which is to be yielded of those tied for it
    /// </summary>
    readonly struct Place(TKey key, TValue value, TiedPairs? others)
    {
        internal readonly TKey Key = key;
        internal readonly TiedPairs? Others = others;
        internal readonly TValue Value = value;
    }

    sealed class PlaceComparer(IComparer<TKey> ordering) :
        IComparer<Place>
    {
        public int Compare(Place x, Place y) =>
            ordering.Compare(x.Key, y.Key);
    }

    /// <summary>
    /// The pairs tied for a place other than the one holding it, in the order they joined
    /// </summary>
    sealed class TiedPairs(IEqualityComparer<TKey> equality)
    {
        readonly Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>> nodes = new(equality);
        readonly LinkedList<KeyValuePair<TKey, TValue>> pairs = [];

        internal void Add(TKey key, TValue value) =>
            nodes.Add(key, pairs.AddLast(new KeyValuePair<TKey, TValue>(key, value)));

        internal bool Contains(TKey key) =>
            nodes.ContainsKey(key);

        internal void Remove(TKey key)
        {
            if (nodes.Remove(key, out var node))
                pairs.Remove(node);
        }

        internal void Replace(TKey key, TValue value)
        {
            var node = nodes[key];
            node.Value = new(node.Value.Key, value);
        }

        internal bool TryTake(bool isLast, out KeyValuePair<TKey, TValue> pair)
        {
            if ((isLast ? pairs.Last : pairs.First) is not { } node)
            {
                pair = default;
                return false;
            }
            pair = node.Value;
            nodes.Remove(pair.Key);
            pairs.Remove(node);
            return true;
        }
    }

    readonly SortedSet<Place> places = new(new PlaceComparer(ordering));

    /// <summary>
    /// Gets the pair which comes first in the ordering, being the first or, where the last of tied pairs is sought, the last to have joined of those tied for it
    /// </summary>
    internal KeyValuePair<TKey, TValue> Leading
    {
        get
        {
            var place = places.Min;
            return new(place.Key, place.Value);
        }
    }

    internal bool IsEmpty =>
        places.Count == 0;

    internal void Add(TKey key, TValue value)
    {
        if (places.Add(new(key, value, null)))
            return;
        places.TryGetValue(new(key, value, null), out var place);
        if (IsHeldAt(place, key))
        {
            ReplaceAt(place, key, value);
            return;
        }
        var others = place.Others ?? new(equality);
        if (isLastOfTied)
        {
            others.Add(place.Key, place.Value);
            Exchange(place, new(key, value, others));
            return;
        }
        others.Add(key, value);
        if (place.Others is null)
            Exchange(place, new(place.Key, place.Value, others));
    }

    void Exchange(Place place, Place newPlace)
    {
        places.Remove(place);
        places.Add(newPlace);
    }

    bool IsHeldAt(Place place, TKey key) =>
        equality.Equals(place.Key, key) || place.Others is { } others && others.Contains(key);

    internal void Remove(TKey key)
    {
        if (!TryFind(key, out var place))
            return;
        if (!equality.Equals(place.Key, key))
        {
            place.Others!.Remove(key);
            return;
        }
        places.Remove(place);
        if (place.Others is { } others && others.TryTake(isLastOfTied, out var successor))
            places.Add(new(successor.Key, successor.Value, others));
    }

    /// <summary>
    /// Replaces the value of a key, which keeps its place among those it is tied with, and is still the key which was held rather than the equal one given
    /// </summary>
    internal void Replace(TKey key, TValue value)
    {
        if (TryFind(key, out var place))
            ReplaceAt(place, key, value);
        else
            Add(key, value);
    }

    void ReplaceAt(Place place, TKey key, TValue value)
    {
        if (equality.Equals(place.Key, key))
            Exchange(place, new(place.Key, value, place.Others));
        else
            place.Others!.Replace(key, value);
    }

    bool TryFind(TKey key, out Place place)
    {
        if (places.TryGetValue(new(key, default!, null), out place) && IsHeldAt(place, key))
            return true;
        foreach (var otherPlace in places)
            if (IsHeldAt(otherPlace, key))
            {
                place = otherPlace;
                return true;
            }
        return false;
    }
}
