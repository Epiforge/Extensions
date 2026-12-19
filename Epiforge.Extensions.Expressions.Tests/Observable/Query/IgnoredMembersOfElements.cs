namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query which observes its elements itself reads a member whose changes are ignored again at each evaluation which reaches it, as ruled on 9 December, where a single observation keeps what it first read
/// </summary>
[TestClass]
public class IgnoredMembersOfElements
{
    public abstract class Notifier :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public sealed class Friend
    {
        public int Quiet { get; set; }
    }

    public sealed class Element(int rank) :
        Notifier
    {
        Friend friend = new();
        bool isEntering;
        int rank = rank;

        public bool Faults { get; set; }

        public Friend Friend
        {
            get => friend;
            set => Set(ref friend, value);
        }

        public bool IsEntering
        {
            get => isEntering;
            set => Set(ref isEntering, value);
        }

        public int Quiet
        {
            get => Faults ? throw new InvalidOperationException("the member cannot be read") : field;
            set;
        }

        public int Rank
        {
            get => rank;
            set => Set(ref rank, value);
        }
    }

    static CollectionObserver Observer()
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = true };
        Assert.IsTrue(options.AddIgnoredPropertyChangeNotification(typeof(Element).GetProperty(nameof(Element.Quiet))!));
        Assert.IsTrue(options.AddIgnoredPropertyChangeNotification(typeof(Friend).GetProperty(nameof(Friend.Quiet))!));
        return new(new ExpressionObserver(options));
    }

    static Expression<Func<Element, int>> Sum(string kind, int captured) =>
        kind switch
        {
            "of the element" => element => element.Quiet + element.Rank,
            "through a link" => element => element.Friend.Quiet + element.Rank,
            _ => element => element.Quiet + element.Rank + captured
        };

    /// <summary>
    /// A projection evaluated for an announced change gives what the member has come to be as well
    /// </summary>
    [TestMethod]
    [DataRow("of the element")]
    [DataRow("through a link")]
    [DataRow("beside a captured value")]
    public void AProjectionReadsAnIgnoredMemberAgainAtEachEvaluation(string kind)
    {
        var element = new Element(1);
        using var source = Observer().ObserveReadOnlyList(new ObservableRangeCollection<Element>([element]));
        using var query = source.ObserveSelect(Sum(kind, 0));
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual(1, query.Single());
        element.Quiet = element.Friend.Quiet = 10;
        Assert.AreEqual(1, query.Single(), "the query heard of a change which is ignored");
        element.Rank = 2;
        Assert.AreEqual(12, query.Single());
        element.Quiet = element.Friend.Quiet = 20;
        element.Rank = 3;
        Assert.AreEqual(23, query.Single());
    }

    [TestMethod]
    [DataRow("of the element")]
    [DataRow("through a link")]
    [DataRow("beside a captured value")]
    public void AFilterReadsAnIgnoredMemberAgainAtEachEvaluation(string kind)
    {
        var element = new Element(1);
        var sum = Sum(kind, 0);
        using var source = Observer().ObserveReadOnlyList(new ObservableRangeCollection<Element>([element]));
        using var query = source.ObserveWhere(Expression.Lambda<Func<Element, bool>>(Expression.GreaterThan(sum.Body, Expression.Constant(5)), sum.Parameters));
        ElementObservation.AssertObserves(query, true);
        element.Quiet = element.Friend.Quiet = 10;
        Assert.AreEqual(0, query.Count, "the query heard of a change which is ignored");
        element.Rank = 2;
        Assert.AreEqual(1, query.Count);
    }

    [TestMethod]
    [DataRow("of the element")]
    [DataRow("through a link")]
    [DataRow("beside a captured value")]
    public void AnOrderingReadsAnIgnoredMemberAgainAtEachEvaluation(string kind)
    {
        var element = new Element(1);
        var other = new Element(5);
        var sum = Sum(kind, 0);
        using var source = Observer().ObserveReadOnlyList(new ObservableRangeCollection<Element>([element, other]));
        using var query = source.ObserveOrderBy(Expression.Lambda<Func<Element, IComparable>>(Expression.Convert(sum.Body, typeof(IComparable)), sum.Parameters));
        OrderingObservedDirectly.AssertObserves(query, true);
        element.Quiet = element.Friend.Quiet = 10;
        Assert.AreSame(element, query[0], "the query heard of a change which is ignored");
        element.Rank = 2;
        Assert.AreSame(other, query[0]);
    }

    /// <summary>
    /// A fault of the member lasts until the next evaluation, which reads it again
    /// </summary>
    [TestMethod]
    public void AnIgnoredMemberWhichFaultedIsReadAgainAtTheNextEvaluation()
    {
        var element = new Element(1) { Faults = true };
        using var source = Observer().ObserveReadOnlyList(new ObservableRangeCollection<Element>([element]));
        using var query = source.ObserveSelect(Sum("of the element", 0));
        ElementObservation.AssertObserves(query, true);
        Assert.IsNotNull(query.OperationFault, "the member did not fault, so the row does not try what it is for");
        element.Faults = false;
        element.Rank = 2;
        Assert.IsNull(query.OperationFault);
        Assert.AreEqual(2, query.Single());
    }

    /// <summary>
    /// An operand not always evaluated which reads beyond the element has whichever element enters it observed apart, and what that element's observation keeps of the member is what its neighbors' do
    /// </summary>
    [TestMethod]
    public void AnElementWhichEntersAnOperandReadingBeyondItReadsAnIgnoredMemberAsItsNeighborsDo()
    {
        var numbers = new ObservableRangeCollection<int>([100]);
        var entering = new Element(1) { IsEntering = true };
        var neighbor = new Element(1);
        using var source = Observer().ObserveReadOnlyList(new ObservableRangeCollection<Element>([entering, neighbor]));
        using var query = source.ObserveSelect(element => element.Quiet + element.Rank + (element.IsEntering ? numbers[element.Rank * 0] : 0));
        Assert.AreEqual("101,1", string.Join(",", query));
        entering.Quiet = neighbor.Quiet = 10;
        entering.Rank = neighbor.Rank = 2;
        Assert.AreEqual(query[1] + 100, query[0]);
        neighbor.IsEntering = true;
        Assert.AreEqual(query[1], query[0]);
        neighbor.IsEntering = false;
        Assert.AreEqual(query[1] + 100, query[0]);
    }

    /// <summary>
    /// A single observation keeps what it first read
    /// </summary>
    [TestMethod]
    public void AnObservationKeepsAnIgnoredMemberAsItFirstReadIt()
    {
        var element = new Element(1);
        var observer = Observer();
        using var observation = observer.ExpressionObserver.Observe(Sum("of the element", 0), element);
        element.Quiet = 10;
        element.Rank = 2;
        Assert.AreEqual(2, observation.Evaluation.Result);
    }
}