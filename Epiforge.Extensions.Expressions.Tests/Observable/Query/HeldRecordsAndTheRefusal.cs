namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself is refused a lambda whose record holds something only where that record could be lost to an observation of its own after an evaluation, which is where the lambda reaches beyond its element or pins something; a lambda which holds what it reads of its element alone, and pins nothing, is observed directly, and either way the query holds what an observation of each element holds
/// </summary>
[TestClass]
public class HeldRecordsAndTheRefusal
{
    public sealed class Partner(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// An element with a member whose changes the observer is told to ignore, which it changes without announcing, a flag it announces, a partner, and a count of the tags made for it
    /// </summary>
    public sealed class Item(int ignored, Partner partner) :
        INotifyPropertyChanged
    {
        bool flag;
        int made;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public int Ignored { get; set; } = ignored;

        public int Made =>
            Volatile.Read(ref made);

        public Partner Partner { get; } = partner;

        public event PropertyChangedEventHandler? PropertyChanged;

        internal int Making() =>
            Interlocked.Increment(ref made);
    }

    /// <summary>
    /// What a lambda makes for an element, numbered by how many were made for it
    /// </summary>
    public sealed class Tag(Item item) :
        IDisposable
    {
        public int Serial { get; } = item.Making();

        public void Dispose()
        {
        }
    }

    static CollectionObserver Observer(bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddIgnoredPropertyChangeNotification(typeof(Item).GetProperty(nameof(Item.Ignored))!);
        options.AddConstructedTypeDisposal(typeof(Tag), typeof(Item));
        return new(ExpressionObserverHelpers.Create(options));
    }

    /// <summary>
    /// A read of a member whose changes are ignored, beside a link read only once a flag is set, is made again as the flag is set where the query observes its elements itself, which finds the member changed unannounced, and otherwise holds what it read as the element arrived, as an observation of the element holds it
    /// </summary>
    [TestMethod]
    [DataRow(true, 12)]
    [DataRow(false, 11)]
    public void AHeldReadBesideALinkIsReadAgainWhereTheQueryObservesItsElementsItself(bool observesElementsDirectly, int expected)
    {
        var item = new Item(1, new Partner(10));
        var items = new ObservableRangeCollection<Item>([item]);
        using var source = Observer(observesElementsDirectly).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => x.Ignored + (x.Flag ? x.Partner.Rank : 0));
        Assert.AreEqual(1, query[0], "the query does not hold what the element gives as it is built");
        item.Ignored = 2;
        item.Flag = true;
        Assert.AreEqual(expected, query[0], "the query does not hold what it is to once the flag is set");
    }

    /// <summary>
    /// A value made for an element, beside a link, is made once, as an observation of the element makes it once
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AValueMadeBesideALinkIsMadeOnce(bool observesElementsDirectly)
    {
        var item = new Item(1, new Partner(10));
        var items = new ObservableRangeCollection<Item>([item]);
        using (var source = Observer(observesElementsDirectly).ObserveReadOnlyList(items))
        using (var query = source.ObserveSelect(x => new Tag(x).Serial + x.Partner.Rank))
        {
            Assert.AreEqual(11, query[0], "the query does not hold what an observation of the element holds: the value was made more than once");
            Assert.AreEqual(1, item.Made, $"{item.Made} values were made for the element");
        }
    }

    /// <summary>
    /// A lambda which holds what it reads of its element alone, reaching nothing beyond it and pinning nothing, is observed directly, and holds what it read as the element arrived
    /// </summary>
    [TestMethod]
    public void AHeldReadOfTheElementAloneIsObservedDirectly()
    {
        var item = new Item(1, new Partner(10));
        var items = new ObservableRangeCollection<Item>([item]);
        using var source = Observer(true).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => x.Ignored);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual(1, query[0], "the query does not hold what the element gives as it is built");
        item.Ignored = 2;
        item.Flag = true;
        Assert.AreEqual(1, query[0], "the query read the held member again");
    }
}
