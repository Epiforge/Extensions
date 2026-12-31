namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A list tells that something was moved: no more of it is looked at than lies between the two places
/// </summary>
[TestClass]
public class AMoveIsLookedAtWhereItWas
{
    [TestMethod]
    [DataRow(500, 500)]
    [DataRow(500, 502)]
    [DataRow(502, 500)]
    [DataRow(0, 1)]
    [DataRow(999, 998)]
    public void NoOtherElementIsRead(int from, int to)
    {
        var list = new Watched(Enumerable.Range(0, 1_000).Select(number => number / 10));
        using var query = new CollectionObserver().ObserveReadOnlyList<int>(list);
        using var even = query.ObserveWhere(number => number % 2 == 0);
        list.Reads = 0;
        list.Move(from, to);
        Assert.IsLessThanOrEqualTo(12, list.Reads);
        CollectionAssert.AreEqual(list.ToList(), query.ToList());
        CollectionAssert.AreEqual(list.Where(number => number % 2 == 0).ToList(), even.ToList());
    }

    /// <summary>
    /// A query made by a handler which hears first shows the move before the query is told of it
    /// </summary>
    [TestMethod]
    public void OneMadeAfterTheMoveIsRight()
    {
        foreach (var (from, to) in from one in Enumerable.Range(0, 6) from other in Enumerable.Range(0, 6) select (one, other))
        {
            var list = new ObservableCollection<int> { 1, 1, 2, 1, 2, 2 };
            IObservableCollectionQuery<int>? late = null;
            var observer = new CollectionObserver();
            list.CollectionChanged += (_, _) => late ??= observer.ObserveReadOnlyList(list);
            using var early = observer.ObserveReadOnlyList(new ObservableCollection<int>());
            list.Move(from, to);
            CollectionAssert.AreEqual(list.ToList(), late!.ToList(), $"{from} {to}");
            list.Add(3);
            CollectionAssert.AreEqual(list.ToList(), late!.ToList(), $"{from} {to}");
        }
    }

    /// <summary>
    /// A handler which hears of the move first adds something, so the query is told of that before the move
    /// </summary>
    [TestMethod]
    public void OneHeardAfterALaterChangeIsRight()
    {
        var list = new Unguarded { "b", "c" };
        list.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Move)
                list.InsertAtStart("a", "b");
        };
        using var query = new CollectionObserver().ObserveReadOnlyList<string>(list);
        list.MoveFirstToSecond();
        CollectionAssert.AreEqual(new[] { "a", "b", "c", "b" }, query.ToList());
    }

    /// <summary>
    /// A list which may be changed by one who is told of a change
    /// </summary>
    sealed class Unguarded :
        List<string>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        internal void InsertAtStart(params string[] those)
        {
            InsertRange(0, those);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, those, 0));
        }

        internal void MoveFirstToSecond()
        {
            var first = this[0];
            RemoveAt(0);
            Insert(1, first);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Move, first, 1, 0));
        }
    }

    sealed class Watched(IEnumerable<int> numbers) :
        ObservableCollection<int>(numbers),
        IReadOnlyList<int>
    {
        internal int Reads;

        int IReadOnlyList<int>.this[int index]
        {
            get
            {
                ++Reads;
                return this[index];
            }
        }

        IEnumerator<int> IEnumerable<int>.GetEnumerator()
        {
            foreach (var number in Items)
            {
                ++Reads;
                yield return number;
            }
        }
    }
}
