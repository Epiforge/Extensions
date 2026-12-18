namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A dictionary of each kind a query can listen to, and an inner sequence of a flattening, is read only once its changes are heard, so that one it makes as it is taken up is not lost
/// </summary>
[TestClass]
[DoNotParallelize]
public class SourcesOfEveryKindTakenUpAsTheyChange
{
    static readonly FieldInfo takingUp = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField("TakingUp", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo read = takingUp.DeclaringType!.GetField("Read", BindingFlags.Static | BindingFlags.NonPublic)!;

    public class Watched :
        IReadOnlyDictionary<int, int>
    {
        protected readonly Dictionary<int, int> Contents = new() { [1] = 1, [2] = 2 };

        public int this[int key] =>
            Contents[key];

        public int Count =>
            Contents.Count;

        public IEnumerable<int> Keys =>
            Contents.Keys;

        public IEnumerable<int> Values =>
            Contents.Values;

        public bool ContainsKey(int key) =>
            Contents.ContainsKey(key);

        public IEnumerator<KeyValuePair<int, int>> GetEnumerator() =>
            Contents.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public virtual void Add(int key, int value) =>
            Contents.Add(key, value);

        public bool TryGetValue(int key, out int value) =>
            Contents.TryGetValue(key, out value);
    }

    public sealed class Boxed :
        Watched,
        INotifyDictionaryChanged
    {
        public event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? DictionaryChanged;

        public override void Add(int key, int value)
        {
            base.Add(key, value);
            DictionaryChanged?.Invoke(this, new NotifyDictionaryChangedEventArgs<object?, object?>(NotifyDictionaryChangedAction.Add, key, value));
        }
    }

    public sealed class Collected :
        Watched,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public override void Add(int key, int value)
        {
            base.Add(key, value);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new KeyValuePair<int, int>(key, value)));
        }
    }

    static CollectionObserver Observer() =>
        new(new ExpressionObserver());

    static T During<T>(FieldInfo seam, object source, Action change, Func<T> take)
    {
        var isChanged = false;
        seam.SetValue(null, (Action<object>)(taken =>
        {
            if (isChanged || !ReferenceEquals(taken, source))
                return;
            isChanged = true;
            change();
        }));
        try
        {
            return take();
        }
        finally
        {
            seam.SetValue(null, null);
            Assert.IsTrue(isChanged, "nothing was changed as the source was taken up, so the row does not try what it is for");
        }
    }

    static string Show(IEnumerable<KeyValuePair<int, int>> pairs) =>
        string.Join(",", pairs.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}"));

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AChangeAsADictionaryOfEachKindIsTakenUpIsNotLost(bool isBoxed, bool isRead)
    {
        var source = isBoxed ? (Watched)new Boxed() : new Collected();
        using var taking = During(isRead ? read : takingUp, source, () => source.Add(3, 3), () => Observer().ObserveReadOnlyDictionary(source));
        Assert.AreEqual("1:1,2:2,3:3", Show(taking));
        source.Add(4, 4);
        Assert.AreEqual("1:1,2:2,3:3,4:4", Show(taking));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeAsAnInnerQueryOfAnotherObserverIsTakenUpIsNotLost(bool isRead)
    {
        var numbers = new ObservableRangeCollection<int>([1, 2]);
        using var root = Observer().ObserveReadOnlyList(numbers);
        using var inner = root.ObserveWhere(number => number > 0);
        using var outer = Observer().ObserveReadOnlyList(new[] { inner });
        var changing = new Thread(() => numbers.Insert(0, 3)) { IsBackground = true };
        using var taking = During(isRead ? read : takingUp, inner, () =>
        {
            changing.Start();
            Assert.IsTrue(SpinWait.SpinUntil(() => inner.Count == 3, 20000), "the inner query did not change");
            Assert.IsTrue(SpinWait.SpinUntil(() => !changing.IsAlive || changing.ThreadState.HasFlag(ThreadState.WaitSleepJoin), 20000), "the change neither ended nor waited for the query");
        }, () => outer.ObserveSelectMany(item => item));
        Assert.IsTrue(changing.Join(20000), "the change did not end");
        Assert.AreEqual("3,1,2", string.Join(",", taking));
        numbers.Add(4);
        Assert.AreEqual("3,1,2,4", string.Join(",", taking));
    }
}