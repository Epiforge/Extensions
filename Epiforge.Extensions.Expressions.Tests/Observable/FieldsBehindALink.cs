namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A field read through a link is read once for each target: an evaluation keeps what it read through the target it reached, and reads again only once the link reaches another
/// </summary>
[TestClass]
public class FieldsBehindALink
{
    public sealed class Partner(string tag)
    {
        public string Tag = tag;
    }

    public sealed class Item :
        INotifyPropertyChanged
    {
        Partner? partner;
        int rank;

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
    /// The field read through the link keeps its first read while the link reaches the same target, and the new target's field is read once the link moves
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFieldBehindALinkIsReadOnceForEachTarget(bool useDirectSubscription)
    {
        var first = new Partner("p");
        var item = new Item { Partner = first, Rank = 1 };
        using var observation = ExpressionObserverHelpers.Create(useDirectSubscription).Observe(x => x.Partner!.Tag + x.Rank, item);
        Assert.AreEqual("p1", observation.Evaluation.Result);
        first.Tag = "q";
        item.Rank = 2;
        Assert.AreEqual("p2", observation.Evaluation.Result, "the field was read again through the same target");
        item.Partner = new Partner("r");
        Assert.AreEqual("r2", observation.Evaluation.Result, "the new target's field was not read once the link moved");
    }

    /// <summary>
    /// A query observing its elements itself keeps, for each unit, the field it read through the target its link reached, and reads the new target's field once the link moves
    /// </summary>
    [TestMethod]
    public void AQueryKeepsForEachUnitTheFieldItReadThroughItsTarget()
    {
        var first = new Partner("p");
        var a = new Item { Partner = first, Rank = 1 };
        var b = new Item { Partner = new Partner("s"), Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a, b]);
        using var source = Query.ElementObservation.Observer(true).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => x.Partner!.Tag + x.Rank);
        Assert.AreEqual("p1,s1", string.Join(",", query));
        first.Tag = "q";
        a.Rank = 2;
        Assert.AreEqual("p2,s1", string.Join(",", query), "a unit read the field again through the same target");
        a.Partner = new Partner("r");
        Assert.AreEqual("r2,s1", string.Join(",", query), "a unit did not read the new target's field once its link moved");
    }

    /// <summary>
    /// An element arriving again after the field behind its link changed unannounced shares what its first occurrence read, as every occurrence of an element shares one unit and its pins, the field behind the same target being pinned when it was first read; an occurrence arriving after the first has left does too, since the unit stays while any occurrence of the element does
    /// </summary>
    [TestMethod]
    public void AnElementArrivingAgainSharesWhatItsFirstOccurrenceReadBehindItsLink()
    {
        var partner = new Partner("p");
        var a = new Item { Partner = partner, Rank = 1 };
        var items = new ObservableRangeCollection<Item>([a]);
        using var source = Query.ElementObservation.Observer(true).ObserveReadOnlyList(items);
        using var query = source.ObserveSelect(x => x.Partner!.Tag + x.Rank);
        Assert.AreEqual("p1", string.Join(",", query));
        partner.Tag = "q";
        items.Add(a);
        Assert.AreEqual("p1,p1", string.Join(",", query), "the element's second occurrence did not share what its first read");
        items.RemoveAt(0);
        items.Add(a);
        Assert.AreEqual("p1,p1", string.Join(",", query), "an occurrence arriving after the first left did not share what the element's unit read");
    }
}
