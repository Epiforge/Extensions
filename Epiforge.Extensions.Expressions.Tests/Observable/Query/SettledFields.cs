namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself keeps for each element a field set only as its object was constructed, since no occurrence of the element could read it otherwise
/// </summary>
[TestClass]
public class SettledFields
{
    public sealed class Partner(string tag)
    {
        public readonly string Tag = tag;
    }

    public sealed class Item(int weight) :
        INotifyPropertyChanged
    {
        Partner? partner;
        int rank;

        public readonly int Weight = weight;

        public Partner? Partner
        {
            get => partner;
            set
            {
                partner = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Partner)));
            }
        }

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
    /// A field set only as its object was constructed, read through a link, is observed by the query itself, and a moved link reads the new target's field
    /// </summary>
    [TestMethod]
    public void ASettledFieldBehindALinkIsObservedByTheQueryItself()
    {
        var a = new Item(0) { Partner = new Partner("p"), Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => x.Partner!.Tag + x.Rank);
        ElementObservation.AssertObserves(query, true);
        items.Add(a);
        Assert.AreEqual("p1,p1", string.Join(",", query));
        a.Rank = 2;
        Assert.AreEqual("p2,p2", string.Join(",", query), "the query did not hear its element's change");
        a.Partner = new Partner("r");
        Assert.AreEqual("r2,r2", string.Join(",", query), "the query did not read the new target's field once the link moved");
    }

    /// <summary>
    /// A field of the element set only as it was constructed is observed by the query itself
    /// </summary>
    [TestMethod]
    public void ASettledFieldOfTheElementIsObservedByTheQueryItself()
    {
        var a = new Item(10) { Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a, new Item(20) { Rank = 2 }]);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => x.Weight + x.Rank);
        ElementObservation.AssertObserves(query, true);
        items.Add(a);
        Assert.AreEqual("11,22,11", string.Join(",", query));
        a.Rank = 5;
        Assert.AreEqual("15,22,15", string.Join(",", query), "the query did not hear its element's change");
    }
}
