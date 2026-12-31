namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class WhatStaysTheSameIsNotTold
{
    readonly CollectionObserver observer = new();
    readonly List<string> told = [];

    static int Fail(string message) =>
        throw new InvalidOperationException(message);

    INotifyPropertyChanged Make(string kind, Item item)
    {
        var all = observer.ObserveReadOnlyList(new ObservableCollection<Item> { item });
        return kind switch
        {
            "an observation" => observer.ExpressionObserver.Observe(() => Fail(item.Name)),
            "a filter" => all.ObserveWhere(one => Fail(one.Name) > 0),
            "a projection" => all.ObserveSelect(one => Fail(one.Name)),
            "a sum" => all.ObserveSum(one => Fail(one.Name)),
            "an ordering" => all.ObserveOrderBy(one => Fail(one.Name)),
            "a grouping" => all.ObserveGroupBy(one => Fail(one.Name)),
            _ => all.ObserveWhere(one => Fail(one.Name) > 0).ObserveSelect(one => one.Name)
        };
    }

    /// <summary>
    /// An expression throws another exception each time, but one of the same type and message is the same fault
    /// </summary>
    [TestMethod]
    [DataRow("an observation")]
    [DataRow("a filter")]
    [DataRow("a projection")]
    [DataRow("a sum")]
    [DataRow("an ordering")]
    [DataRow("a grouping")]
    [DataRow("a query over one with a fault")]
    public void AFaultIsToldOnce(string kind)
    {
        var item = new Item { Name = "no" };
        var query = Make(kind, item);
        query.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        item.Announce();
        item.Announce();
        Assert.AreEqual("", string.Join(' ', told));
        item.Name = "never";
        Assert.HasCount(1, told);
    }

    /// <summary>
    /// A query made after a list has changed and before that is told holds the change already
    /// </summary>
    [TestMethod]
    public void AChangeWhichAQueryHoldsAlreadyIsNot()
    {
        var list = new ObservableCollection<Item> { new(), new() };
        IObservableCollectionQuery<Made>? late = null;
        ((INotifyPropertyChanged)list).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not nameof(list.Count) || late is not null)
                return;
            late = observer.ObserveReadOnlyList(list).ObserveSelect(one => new Made(one));
            late.CollectionChanged += (_, c) => told.Add($"{c.Action}");
        };
        list.Add(new());
        var made = late!.ToArray();
        Assert.HasCount(3, made);
        Assert.AreEqual("", string.Join(' ', told));
        Assert.IsFalse(made.Any(static one => one.IsDisposed));
        list.RemoveAt(0);
        Assert.AreEqual("Remove", string.Join(' ', told));
        CollectionAssert.AreEqual(made[1..], late!.ToArray());
    }

    /// <summary>
    /// A reset says that everything may be different, so all is read again even where it looks the same
    /// </summary>
    [TestMethod]
    public void ButAResetIs()
    {
        var list = new Renewed { new(), new() };
        using var all = observer.ObserveReadOnlyList(list).ObserveSelect(one => one.Name);
        all.CollectionChanged += (_, e) => told.Add($"{e.Action}");
        list.Renew();
        Assert.AreEqual("Reset", string.Join(' ', told));
    }

    /// <summary>
    /// An element put in its own place never left an ordering, and is followed as before
    /// </summary>
    [TestMethod]
    public void AnElementPutInItsOwnPlaceIsNotByAnOrdering()
    {
        var list = new ObservableCollection<Item> { new() { Name = "b" }, new() { Name = "a" }, new() { Name = "c" } };
        using var ordered = observer.ObserveReadOnlyList(list).ObserveOrderBy(one => one.Name);
        using var names = ordered.ObserveSelect(one => one.Name);
        ordered.CollectionChanged += (_, e) => told.Add($"{e.Action}");
        list[0] = list[0];
        Assert.AreEqual("", string.Join(' ', told));
        list[0].Name = "d";
        Assert.AreEqual("a c d", string.Join(' ', names));
        Assert.AreEqual("Move", string.Join(' ', told));
        list.RemoveAt(0);
        Assert.AreEqual("a c", string.Join(' ', ordered.Select(static one => one.Name)));
        Assert.AreEqual("a c", string.Join(' ', names));
    }

    /// <summary>
    /// One whose key changed without a word moves as it is put there again
    /// </summary>
    [NotByTheGraph("The graph doesn't read a property again which changed without a word")]
    [TestMethod]
    public void UnlessItBelongsSomewhereElseByNow()
    {
        var list = new ObservableCollection<Item> { new() { Name = "a" }, new() { Name = "b" } };
        using var ordered = observer.ObserveReadOnlyList(list).ObserveOrderBy(one => one.Name);
        list[0].Rename("c");
        list[0] = list[0];
        Assert.AreEqual("b c", string.Join(' ', ordered.Select(static one => one.Name)));
    }

    public sealed class Item :
        INotifyPropertyChanged
    {
        string name = "";

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name
        {
            get => name;
            set
            {
                name = value;
                Announce();
            }
        }

        public void Announce() =>
            PropertyChanged?.Invoke(this, new(nameof(Name)));

        public void Rename(string to) =>
            name = to;
    }

    public sealed class Made(Item item) :
        IDisposable
    {
        public bool IsDisposed { get; private set; }

        public Item Item =>
            item;

        public void Dispose() =>
            IsDisposed = true;
    }

    public sealed class Renewed :
        ObservableCollection<Item>
    {
        public void Renew() =>
            OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
    }
}
