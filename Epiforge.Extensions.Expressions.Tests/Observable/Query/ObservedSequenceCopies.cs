namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a query keeps of a sequence it observes: that it is what the sequence holds after every kind of change, and what keeping it allocates as elements arrive, measured from a sequence with room of its own for them, so that what is counted is the copy's
/// </summary>
[TestClass]
public class ObservedSequenceCopies
{
    const int large = 100_000;
    const long largeSize = large * 8L;

    sealed class Announcer(IEnumerable<string?> elements) :
        INotifyCollectionChanged,
        IReadOnlyCollection<string?>
    {
        readonly List<string?> elements = [.. elements];

        public int Count =>
            elements.Count;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Add(string? element)
        {
            elements.Add(element);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, element, elements.Count - 1));
        }

        public IEnumerator<string?> GetEnumerator() =>
            elements.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// A list which another thread is as if to store into, or remove from, once its elements have been counted to be copied and before they are
    /// </summary>
    sealed class StoredIntoAsItIsCopied(IEnumerable<string?> elements, Action<IList<string?>> store) :
        ObservableCollection<string?>(elements),
        ICollection<string?>
    {
        bool isStored;

        void ICollection<string?>.CopyTo(string?[] array, int arrayIndex)
        {
            if (!isStored)
            {
                isStored = true;
                store(Items);
            }
            CopyTo(array, arrayIndex);
        }
    }

    static long Allocated(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    static ObservableRangeCollection<string?> LargeWithRoom()
    {
        var source = new ObservableRangeCollection<string?>(Enumerable.Repeat<string?>("held", large - 1));
        source.Add("held");
        return source;
    }

    static (IDisposable query, Func<IEnumerable<object?>> read) Observe(string kind, ObservableRangeCollection<string?> source)
    {
        var observer = new CollectionObserver();
        switch (kind)
        {
            case "read-only list":
                var readOnlyList = observer.ObserveReadOnlyList(source);
                return (readOnlyList, () => readOnlyList);
            case "generic list":
                var genericList = observer.ObserveList((IList<string?>)source);
                return (genericList, () => genericList);
            case "list":
                var list = observer.ObserveList((IList)source);
                return (list, () => list);
            case "generic enumerable":
                var genericEnumerable = observer.ObserveEnumerable((IEnumerable<string?>)source);
                return (genericEnumerable, () => genericEnumerable);
            case "enumerable":
                var enumerable = observer.ObserveEnumerable((IEnumerable)source);
                return (enumerable, () => enumerable);
            case "query":
                var query = observer.ObserveReadOnlyList((IReadOnlyList<string?>)new CollectionObserver().ObserveReadOnlyList(source).ObserveWhere(element => element != null));
                return (query, () => query);
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    static string Mutate(Random random, ObservableRangeCollection<string?> source, int size)
    {
        List<string?> Made(int most) =>
            [.. Enumerable.Range(0, random.Next(1, most + 1)).Select(_ => random.Next(12) == 0 ? null : random.Next(1000).ToString(CultureInfo.InvariantCulture))];
        var count = source.Count;
        var most = random.Next(6) == 0 ? size : 3;
        var choice = count == 0 ? 0 : count > size * 3 ? 50 : random.Next(100);
        if (choice < 25)
        {
            var index = random.Next(count + 1);
            var added = Made(1)[0];
            source.Insert(index, added);
            return $"insert at {index}";
        }
        if (choice < 45)
        {
            var index = random.Next(3) == 0 ? count : random.Next(count + 1);
            var added = Made(most);
            source.InsertRange(index, added);
            return $"insert {added.Count} at {index}";
        }
        var affected = random.Next(1, Math.Min(count > size * 3 ? count : most, count) + 1);
        var at = random.Next(count - affected + 1);
        if (choice < 63)
        {
            source.RemoveRange(at, affected);
            return $"remove {affected} at {at}";
        }
        if (choice < 78)
        {
            var replacements = Made(most);
            source.ReplaceRange(at, affected, replacements);
            return $"replace {affected} at {at} with {replacements.Count}";
        }
        if (choice < 84)
        {
            source[at] = Made(1)[0];
            return $"set at {at}";
        }
        if (choice < 96)
        {
            var to = random.Next(count - affected + 1);
            source.MoveRange(at, to, affected);
            return $"move {affected} from {at} to {to}";
        }
        if (choice < 98)
        {
            source.Clear();
            return "clear";
        }
        var reset = Made(size);
        source.Reset(reset);
        return $"reset to {reset.Count}";
    }

    [TestMethod]
    [Timeout(300000)]
    [DataRow("read-only list")]
    [DataRow("generic list")]
    [DataRow("list")]
    [DataRow("generic enumerable")]
    [DataRow("enumerable")]
    [DataRow("query")]
    public void WhatIsKeptIsWhatTheSequenceHoldsAfterEveryKindOfChange(string kind)
    {
        foreach (var size in new[] { 6, 1500 })
            for (var seed = 0; seed < 12; ++seed)
            {
                var random = new Random(seed);
                var source = new ObservableRangeCollection<string?>(Enumerable.Range(0, random.Next(size)).Select(number => (string?)number.ToString(CultureInfo.InvariantCulture)));
                List<object?> Expected() =>
                    [.. kind == "query" ? source.Where(element => element is not null) : source];
                var (query, read) = Observe(kind, source);
                using var disposal = query;
                var underWay = new List<(IEnumerator<object?> enumerator, List<object?> remaining)>();
                for (var operation = 0; operation < 150; ++operation)
                {
                    if (random.Next(4) == 0)
                    {
                        var began = Expected();
                        var enumerator = read().GetEnumerator();
                        var taken = random.Next(Math.Min(3, began.Count + 1));
                        for (var i = 0; i < taken; ++i)
                            Assert.IsTrue(enumerator.MoveNext());
                        underWay.Add((enumerator, began.GetRange(taken, began.Count - taken)));
                    }
                    var description = $"{kind}, size {size}, seed {seed}, operation {operation}: {Mutate(random, source, size)}";
                    CollectionAssert.AreEqual(Expected(), read().ToList(), description);
                    if (underWay.Count > 2 || underWay.Count > 0 && random.Next(3) == 0)
                    {
                        var (enumerator, remaining) = underWay[0];
                        underWay.RemoveAt(0);
                        var rest = new List<object?>();
                        while (enumerator.MoveNext())
                            rest.Add(enumerator.Current);
                        enumerator.Dispose();
                        CollectionAssert.AreEqual(remaining, rest, $"{description}: an enumeration begun before it");
                    }
                }
                foreach (var (enumerator, _) in underWay)
                    enumerator.Dispose();
            }
    }

    [TestMethod]
    [DataRow("read-only list")]
    [DataRow("generic list")]
    [DataRow("list")]
    [DataRow("generic enumerable")]
    [DataRow("enumerable")]
    public void TheFirstElementsToArriveAtALargeSequenceFindRoom(string kind)
    {
        var source = LargeWithRoom();
        var (query, _) = Observe(kind, source);
        using var disposal = query;
        var first = Allocated(() => source.Add("arriving"));
        Assert.IsTrue(first < largeSize / 4, $"the first element to arrive allocated {first:N0} B");
        var next = Allocated(() => source.AddRange(Enumerable.Repeat<string?>("arriving", large / 100).ToList()));
        Assert.IsTrue(next < largeSize / 4, $"the next hundredth to arrive allocated {next:N0} B");
    }

    [TestMethod]
    public void TheFirstElementToArriveAfterALargeSequenceIsResetFindsRoom()
    {
        var source = LargeWithRoom();
        var (query, _) = Observe("read-only list", source);
        using var disposal = query;
        source.Reset(Enumerable.Repeat<string?>("anew", large).ToList());
        source.Add("arriving");
        source.Reset(Enumerable.Repeat<string?>("anew", large).ToList());
        var first = Allocated(() => source.Add("arriving"));
        Assert.IsTrue(first < largeSize / 4, $"the first element to arrive allocated {first:N0} B");
    }

    [TestMethod]
    public void TheFirstElementToArriveAfterAnEmptySequenceIsFilledFindsRoom()
    {
        var source = LargeWithRoom();
        var filling = source.ToList();
        source.RemoveRange(0, large);
        var (query, _) = Observe("read-only list", source);
        using var disposal = query;
        source.AddRange(filling);
        var first = Allocated(() => source.Add("arriving"));
        Assert.IsTrue(first < largeSize / 4, $"the first element to arrive allocated {first:N0} B");
    }

    [TestMethod]
    public void AnElementArrivingWhileALargeSequenceIsEnumeratedCopiesItOnce()
    {
        var source = LargeWithRoom();
        var (query, read) = Observe("read-only list", source);
        using var disposal = query;
        using var enumerator = read().GetEnumerator();
        Assert.IsTrue(enumerator.MoveNext());
        var first = Allocated(() => source.Add("arriving"));
        Assert.IsTrue(first < largeSize * 3 / 2, $"the first element to arrive allocated {first:N0} B");
    }

    [TestMethod]
    public void ALargeSequenceWhichOutgrowsItsRoomDoesNotDouble()
    {
        var source = LargeWithRoom();
        var (query, _) = Observe("read-only list", source);
        using var disposal = query;
        var arriving = Enumerable.Repeat<string?>("arriving", large / 10).ToList();
        var most = 0L;
        foreach (var element in arriving)
            most = Math.Max(most, Allocated(() => source.Add(element)));
        Assert.IsTrue(most < largeSize * 8 / 5, $"the copy grew by allocating {most:N0} B");
    }

    [TestMethod]
    public void ACopyWhichGrowsFromNothingAllocatesInProportionToWhatItHolds()
    {
        var source = LargeWithRoom();
        source.RemoveRange(0, large);
        var (query, _) = Observe("read-only list", source);
        using var disposal = query;
        var bare = LargeWithRoom();
        bare.RemoveRange(0, large);
        void Fill(ObservableRangeCollection<string?> filled)
        {
            for (var i = 0; i < large; ++i)
                filled.Add("arriving");
        }
        var without = Allocated(() => Fill(bare));
        var grown = Allocated(() => Fill(source)) - without;
        Assert.IsTrue(grown < large * 100L, $"growing the copy to {large:N0} elements allocated {grown:N0} B");
    }

    [TestMethod]
    [DataRow("read-only list")]
    [DataRow("generic list")]
    [DataRow("list")]
    [DataRow("generic enumerable")]
    [DataRow("enumerable")]
    public void ObservingALargeSequenceAllocatesLittleMoreThanItsElements(string kind)
    {
        var source = LargeWithRoom();
        IDisposable? query = null;
        var allocated = Allocated(() => query = Observe(kind, source).query);
        query!.Dispose();
        Assert.IsTrue(allocated < largeSize * 5 / 4, $"observing it allocated {allocated:N0} B");
    }

    [TestMethod]
    public void ASequenceWhichIsNotACollectionOfItsElementsIsKeptAsItChanges()
    {
        var source = new Announcer(Enumerable.Range(0, 1500).Select(number => (string?)number.ToString(CultureInfo.InvariantCulture)));
        using var query = new CollectionObserver().ObserveEnumerable(source);
        for (var i = 0; i < 2000; ++i)
            source.Add("arriving");
        CollectionAssert.AreEqual(source.ToList(), query.ToList());
    }

    [TestMethod]
    [DataRow("insertion at the start", 8)]
    [DataRow("insertion at the start", 2000)]
    [DataRow("removal at the start", 8)]
    [DataRow("removal at the start", 2000)]
    [DataRow("addition at the end", 8)]
    [DataRow("addition at the end", 2000)]
    public void AStoreBetweenTheCountAndTheCopyThrows(string store, int count)
    {
        foreach (var kind in new[] { "read-only list", "generic list", "generic enumerable" })
        {
            var source = new StoredIntoAsItIsCopied(Enumerable.Range(0, count).Select(number => (string?)number.ToString(CultureInfo.InvariantCulture)), items =>
            {
                switch (store)
                {
                    case "insertion at the start":
                        items.Insert(0, "stored");
                        break;
                    case "removal at the start":
                        items.RemoveAt(0);
                        break;
                    default:
                        items.Add("stored");
                        break;
                }
            });
            var observer = new CollectionObserver();
            Assert.ThrowsExactly<InvalidOperationException>(() =>
            {
                using var query = kind switch
                {
                    "read-only list" => (IDisposable)observer.ObserveReadOnlyList(source),
                    "generic list" => observer.ObserveList((IList<string?>)source),
                    _ => observer.ObserveEnumerable((IEnumerable<string?>)source)
                };
            }, kind);
            using var again = observer.ObserveReadOnlyList(source);
            CollectionAssert.AreEqual(source.ToList(), again.ToList(), kind);
        }
    }
}
