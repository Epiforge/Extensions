namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ListsOfEveryKindAreObserved
{
    [TestMethod]
    public void AndFollowedIfTheyAnnounce()
    {
        var observer = new CollectionObserver();
        var numbers = new ObservableCollection<int> { 1 };
        var names = new ObservableCollection<string> { "1" };
        var those = new List<IEnumerable>
        {
            observer.ObserveList((IList<int>)numbers),
            observer.ObserveList((IList)numbers),
            observer.ObserveEnumerable((IEnumerable)numbers),
            observer.ObserveList((IList)names),
            observer.ObserveEnumerable((IEnumerable)names),
            observer.ObserveList(new Shelf(numbers)),
            observer.ObserveEnumerable((IEnumerable)observer.ObserveReadOnlyList(numbers))
        };
        numbers.Add(2);
        names.Add("2");
        numbers.RemoveAt(0);
        names.RemoveAt(0);
        foreach (var one in those)
            Assert.AreEqual("2", string.Join(' ', one.Cast<object>()));
        foreach (var one in those)
            ((IDisposable)one).Dispose();
        Assert.AreEqual(1, observer.QueriesHeld);
    }

    [TestMethod]
    public void AndReadOnceIfNot()
    {
        var observer = new CollectionObserver();
        var numbers = new List<int> { 1 };
        var those = new List<IEnumerable> { observer.ObserveList((IList<int>)numbers), observer.ObserveList((IList)numbers), observer.ObserveEnumerable((IEnumerable)numbers) };
        numbers.Add(2);
        foreach (var one in those)
            Assert.AreEqual("1", string.Join(' ', one.Cast<object>()));
    }

    [TestMethod]
    public void ButNotNone()
    {
        var observer = new CollectionObserver();
        Assert.AreEqual("list", Assert.ThrowsExactly<ArgumentNullException>(() => observer.ObserveList(null!)).ParamName);
        Assert.AreEqual("list", Assert.ThrowsExactly<ArgumentNullException>(() => observer.ObserveList<int>(null!)).ParamName);
        Assert.AreEqual("enumerable", Assert.ThrowsExactly<ArgumentNullException>(() => observer.ObserveEnumerable((IEnumerable)null!)).ParamName);
    }

    /// <summary>
    /// A list which announces its changes, but isn't known as one which can be read
    /// </summary>
    sealed class Shelf(ObservableCollection<int> numbers) :
        IList<int>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => numbers.CollectionChanged += value;
            remove => numbers.CollectionChanged -= value;
        }

        public int Count =>
            numbers.Count;

        public bool IsReadOnly =>
            false;

        public int this[int index]
        {
            get => numbers[index];
            set => numbers[index] = value;
        }

        public void Add(int item) =>
            numbers.Add(item);

        public void Clear() =>
            numbers.Clear();

        public bool Contains(int item) =>
            numbers.Contains(item);

        public void CopyTo(int[] array, int arrayIndex) =>
            numbers.CopyTo(array, arrayIndex);

        public IEnumerator<int> GetEnumerator() =>
            numbers.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public int IndexOf(int item) =>
            numbers.IndexOf(item);

        public void Insert(int index, int item) =>
            numbers.Insert(index, item);

        public bool Remove(int item) =>
            numbers.Remove(item);

        public void RemoveAt(int index) =>
            numbers.RemoveAt(index);
    }
}
