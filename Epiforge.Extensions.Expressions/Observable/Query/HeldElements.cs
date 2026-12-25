namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// What a query held as another began to read it, which stays as it was though what that read runs changes the query, to be enumerated once: in an array rented until the enumeration ends, or as an enumeration the query began, which reads it as it was
/// </summary>
readonly struct HeldElements<TElement>
{
    internal struct Enumerator :
        IDisposable
    {
        internal Enumerator(TElement[]? rented, int count, IEnumerator<TElement>? begun)
        {
            this.rented = rented;
            this.count = count;
            this.begun = begun;
            index = -1;
        }

        readonly IEnumerator<TElement>? begun;
        readonly int count;
        int index;
        readonly TElement[]? rented;

        public readonly TElement Current =>
            begun is null ? rented![index] : begun.Current;

        public readonly void Dispose()
        {
            if (begun is not null)
            {
                begun.Dispose();
                return;
            }
            Array.Clear(rented!, 0, count);
            ArrayPool<TElement>.Shared.Return(rented!);
        }

        public bool MoveNext() =>
            begun?.MoveNext() ?? ++index < count;
    }

    internal HeldElements(long number, TElement[] rented, int count)
    {
        Number = number;
        this.rented = rented;
        this.count = count;
    }

    internal HeldElements(long number, IEnumerator<TElement> begun)
    {
        Number = number;
        this.begun = begun;
    }

    readonly IEnumerator<TElement>? begun;
    readonly int count;
    readonly TElement[]? rented;

    /// <summary>
    /// Gets the number of the last change of the query's contents these hold (see <see cref="ObservableQuery.ContentsNumber"/>)
    /// </summary>
    internal long Number { get; }

    public Enumerator GetEnumerator() =>
        new(rented, count, begun);

    /// <summary>
    /// Reads the rest of the enumeration the query began into an array rented until the enumeration of what this yields ends, so that what is yielded reads nothing of the query
    /// </summary>
    internal HeldElements<TElement> ReadWhole(int expectedCount)
    {
        var read = 0;
        var whole = ArrayPool<TElement>.Shared.Rent(expectedCount);
        try
        {
            foreach (var element in this)
            {
                if (read == whole.Length)
                {
                    var larger = ArrayPool<TElement>.Shared.Rent(read * 2 + 1);
                    Array.Copy(whole, larger, read);
                    (whole, larger) = (larger, whole);
                    ArrayPool<TElement>.Shared.Return(larger, true);
                }
                whole[read++] = element;
            }
        }
        catch
        {
            ArrayPool<TElement>.Shared.Return(whole, true);
            throw;
        }
        return new(Number, whole, read);
    }
}
