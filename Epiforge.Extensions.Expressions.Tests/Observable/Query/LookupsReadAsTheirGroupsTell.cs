namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler told by a group only reads, but reads a key the lookup lacks, which has the lookup make an empty group of that key while it is part way through its groups: the lookup finishes what it was doing to each of the others, and the group made is as one made by a read at any other moment
/// </summary>
[TestClass]
public class LookupsReadAsTheirGroupsTell
{
    /// <summary>
    /// A key which can be disposed of, the instances of which are told apart
    /// </summary>
    sealed class Key(int rank) :
        IDisposable
    {
        internal bool IsDisposed { get; private set; }

        public void Dispose() =>
            IsDisposed = true;

        public override bool Equals(object? obj) =>
            obj is Key other && other.Rank == Rank;

        public override int GetHashCode() =>
            Rank;

        internal int Rank { get; } = rank;
    }

    const string changed = nameof(INotifyCollectionChanged.CollectionChanged);
    const string disposed = nameof(INotifyDisposed.Disposed);
    const string disposing = nameof(INotifyDisposing.Disposing);
    const string propertyChanged = nameof(INotifyPropertyChanged.PropertyChanged);
    const string propertyChanging = nameof(INotifyPropertyChanging.PropertyChanging);

    static IObservableGrouping<int, GroupingScene.Element> Read(GroupingScene scene, int rank) =>
        ((IReadOnlyDictionary<int, IObservableGrouping<int, GroupingScene.Element>>)scene.Groups)[rank];

    /// <summary>
    /// Has the first time a group raises an event do something
    /// </summary>
    static void Once<TKey>(IObservableGrouping<TKey, GroupingScene.Element> group, string raised, Action action)
    {
        var done = false;
        void tell()
        {
            if (done)
                return;
            done = true;
            action();
        }
        switch (raised)
        {
            case changed:
                group.CollectionChanged += (_, _) => tell();
                break;
            case disposed:
                group.Disposed += (_, _) => tell();
                break;
            case disposing:
                group.Disposing += (_, _) => tell();
                break;
            case propertyChanged:
                group.PropertyChanged += (_, _) => tell();
                break;
            default:
                group.PropertyChanging += (_, _) => tell();
                break;
        }
    }

    [TestMethod]
    [DataRow(false, changed)]
    [DataRow(true, changed)]
    [DataRow(false, propertyChanged)]
    [DataRow(true, propertyChanged)]
    [DataRow(false, propertyChanging)]
    [DataRow(true, propertyChanging)]
    public void AKeyTheLookupLacksReadAsTheSourceIsEmptied(bool direct, string raised)
    {
        using var scene = new GroupingScene("lookup", direct);
        IObservableGrouping<int, GroupingScene.Element>? made = null;
        Once(scene.Group(1), raised, () => made = Read(scene, 9));
        scene.Source.RemoveRange(0, scene.Source.Count);
        Assert.IsNotNull(made);
        scene.AssertAsAfresh("once the source was emptied");
        Assert.AreEqual(0, made.Count);
        Assert.AreSame(made, Read(scene, 9));
        var told = 0;
        made.CollectionChanged += (_, _) => ++told;
        scene.Source.AddRange([scene.A, new("x", 9)]);
        Assert.AreEqual(1, told);
        Assert.AreEqual("x", GroupingScene.Names(made));
        scene.AssertAsAfresh("once an element came to the group the read made");
        scene.AssertNothingIsLeft();
    }

    /// <summary>
    /// The key read is one the reset brings, so that the empty group the read made is there by the time the lookup comes to the elements of that key
    /// </summary>
    [TestMethod]
    [DataRow(false, changed)]
    [DataRow(true, changed)]
    [DataRow(false, propertyChanged)]
    [DataRow(true, propertyChanged)]
    [DataRow(false, propertyChanging)]
    [DataRow(true, propertyChanging)]
    public void AKeyAboutToArriveReadAsTheSourceIsReset(bool direct, string raised)
    {
        using var scene = new GroupingScene("lookup", direct);
        IObservableGrouping<int, GroupingScene.Element>? made = null;
        var held = -1;
        Once(scene.Group(1), raised, () =>
        {
            made = Read(scene, 3);
            held = made.Count;
        });
        GroupingScene.Element x = new("x", 3), y = new("y", 3);
        scene.Source.Reset([scene.B, x, y, new("z", 4)]);
        Assert.IsNotNull(made);
        Assert.AreEqual(0, held);
        Assert.AreEqual("xy", GroupingScene.Names(made));
        scene.AssertAsAfresh("once the source was reset");
        scene.Source.Remove(x);
        y.Rank = 4;
        scene.AssertAsAfresh("once an element had left the group the read made and the key of the other had changed");
        scene.AssertNothingIsLeft();
    }

    /// <summary>
    /// The group a read made, once filled by a reset, stands on the key of an element rather than on the reader's, which the reader is free to dispose of
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AKeyOfTheReadersOwnReadAsTheSourceIsReset(bool direct)
    {
        GroupingScene.Element a = new("a", 1), b = new("b", 1), x = new("x", 3);
        ObservableRangeCollection<GroupingScene.Element> source = new([a, b]);
        using var query = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
        using var lookup = query.ObserveToLookup(element => new Key(element.Rank));
        IObservableGrouping<Key, GroupingScene.Element>? made = null;
        Once(lookup.Values.Single(group => group.Key.Rank == 1), changed, () =>
        {
            using var key = new Key(3);
            made = lookup[key];
        });
        source.Reset([b, x]);
        Assert.IsNotNull(made);
        Assert.AreEqual("x", GroupingScene.Names(made));
        Assert.IsFalse(made.Key.IsDisposed);
    }

    [TestMethod]
    [DataRow(false, disposed)]
    [DataRow(true, disposed)]
    [DataRow(false, disposing)]
    [DataRow(true, disposing)]
    public void AKeyTheLookupLacksReadAsItIsLetGoOf(bool direct, string raised)
    {
        using var scene = new GroupingScene("lookup", direct);
        var hasRead = false;
        var others = 0;
        Once(scene.Group(1), raised, () =>
        {
            _ = Read(scene, 9);
            hasRead = true;
        });
        scene.Group(2).Disposed += (_, _) => ++others;
        scene.Groups.Dispose();
        Assert.IsTrue(hasRead);
        Assert.AreEqual(1, others, "a later group was not let go of");
        Assert.AreEqual(0, scene.Reports.Count, string.Join(" ##### ", scene.Reports));
        foreach (var element in scene.Source)
            Assert.AreEqual(0, element.Handlers, $"{element.Name} still has handlers of the lookup let go of");
    }
}
