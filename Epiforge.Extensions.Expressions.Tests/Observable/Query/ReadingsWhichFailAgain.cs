namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a query observes fails as the query reads it again for a change, so that the change is heard of no more
/// </summary>
[TestClass]
public class ReadingsWhichFailAgain
{
    sealed class FailingList(params int[] items) :
        IReadOnlyList<int>,
        INotifyCollectionChanged
    {
        readonly List<int> items = [.. items];

        public int this[int index] =>
            items[index];

        public int Count =>
            items.Count;

        internal int FailuresLeft { get; set; }

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        internal void Add(int item)
        {
            items.Add(item);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, item, items.Count - 1));
        }

        internal void ResetTo(int index, int item)
        {
            items[index] = item;
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
        }

        public IEnumerator<int> GetEnumerator()
        {
            if (FailuresLeft > 0)
            {
                --FailuresLeft;
                throw new NotSupportedException();
            }
            return items.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    class FailingDictionary :
        IReadOnlyDictionary<int, int>,
        INotifyCollectionChanged
    {
        readonly Dictionary<int, int> pairs = new() { [1] = 1, [2] = 2 };

        public int this[int key] =>
            pairs[key];

        public int Count =>
            pairs.Count;

        internal bool IsToFail { get; set; }

        public IEnumerable<int> Keys =>
            pairs.Keys;

        public IEnumerable<int> Values =>
            pairs.Values;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        internal void Add(int key, int value)
        {
            pairs.Add(key, value);
            Announce(KeyValuePair.Create(key, value));
        }

        private protected virtual void Announce(KeyValuePair<int, int> added) =>
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, added));

        public bool ContainsKey(int key) =>
            pairs.ContainsKey(key);

        void FailOnce()
        {
            if (!IsToFail)
                return;
            IsToFail = false;
            throw new NotSupportedException();
        }

        public IEnumerator<KeyValuePair<int, int>> GetEnumerator()
        {
            FailOnce();
            return pairs.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        internal void ResetTo(int key, int value)
        {
            pairs[key] = value;
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
        }

        public bool TryGetValue(int key, out int value)
        {
            FailOnce();
            return pairs.TryGetValue(key, out value);
        }
    }

    /// <summary>
    /// One which announces what it adds as a dictionary does
    /// </summary>
    sealed class FailingObservableDictionary :
        FailingDictionary,
        INotifyDictionaryChanged<int, int>
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<int, int>>? DictionaryChanged;

        private protected override void Announce(KeyValuePair<int, int> added) =>
            DictionaryChanged?.Invoke(this, new(NotifyDictionaryChangedAction.Add, added.Key, added.Value));
    }

    static string Show(IEnumerable<int> items) =>
        string.Join(",", items);

    /// <summary>
    /// A list is read again for a reset and fails; the next change it announces brings the query, and one over it, to what the list holds
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AListIsReadAgainForTheNextChangeWhereReadingItFailed(bool direct)
    {
        var source = new FailingList(1, 2, 3);
        using var items = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
        using var over = items.ObserveWhere(item => item > 0);
        source.FailuresLeft = 1;
        Assert.Throws<NotSupportedException>(() => source.ResetTo(1, 9));
        source.Add(4);
        Assert.AreEqual("1,9,3,4", Show(items));
        Assert.AreEqual("1,9,3,4", Show(over));
    }

    sealed class Holder(IReadOnlyList<int> parts)
    {
        public IReadOnlyList<int> Parts { get; } = parts;
    }

    /// <summary>
    /// The same of a list whose elements a query flattens with those of others, however many times in a row reading it fails
    /// </summary>
    [TestMethod]
    [DataRow(1, true)]
    [DataRow(1, false)]
    [DataRow(2, true)]
    [DataRow(2, false)]
    [DataRow(3, true)]
    [DataRow(3, false)]
    public void AnInnerListIsReadAgainForTheNextChangeWhereReadingItFailed(int failures, bool direct)
    {
        var source = new FailingList(1, 2, 3);
        var outer = new ObservableCollection<Holder>([new(new[] { 7, 8 }), new(source)]);
        using var items = ElementObservation.Observer(direct).ObserveReadOnlyList(outer);
        using var query = items.ObserveSelectMany(holder => holder.Parts);
        using var over = query.ObserveWhere(item => item > 0);
        source.FailuresLeft = failures;
        try
        {
            source.ResetTo(1, 9);
        }
        catch (NotSupportedException)
        {
        }
        source.FailuresLeft = 0;
        source.Add(4);
        Assert.AreEqual("7,8,1,9,3,4", Show(query));
        Assert.AreEqual("7,8,1,9,3,4", Show(over));
    }

    /// <summary>
    /// The same of a dictionary, whether it fails as all of it is read for a reset or as a key is for an addition
    /// </summary>
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void ADictionaryIsReadAgainForTheNextChangeWhereReadingItFailed(bool isReset, bool announcesAsADictionary)
    {
        var source = announcesAsADictionary ? new FailingObservableDictionary() : new FailingDictionary();
        using var pairs = ElementObservation.Observer(true).ObserveReadOnlyDictionary(source);
        using var over = pairs.ObserveWhere((key, value) => value > 0);
        source.IsToFail = true;
        Assert.Throws<NotSupportedException>(() =>
        {
            if (isReset)
                source.ResetTo(1, 9);
            else
                source.Add(3, 9);
        });
        source.Add(4, 4);
        var wanted = isReset ? "2,4,9" : "1,2,4,9";
        Assert.AreEqual(wanted, Show(pairs.Values.OrderBy(value => value)));
        Assert.AreEqual(wanted, Show(over.Values.OrderBy(value => value)));
    }
}
