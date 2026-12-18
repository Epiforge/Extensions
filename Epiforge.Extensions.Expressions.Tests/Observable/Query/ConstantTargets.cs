namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself follows a constant collection its lambda reads the contents of, the listener being its reader for every unit, so that a change of the collection evaluates the units again
/// </summary>
/// <remarks>
/// The lambda is built with the collection as a constant, as an optimizer folding a capture makes it
/// </remarks>
[TestClass]
public class ConstantTargets
{
    public sealed class Ranked(string label, int rank) :
        INotifyPropertyChanged
    {
        bool flag = true;
        int rank = rank;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public string Label { get; } = label;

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

        public override string ToString() =>
            Label;
    }

    static readonly MethodInfo containsMethod = typeof(ObservableCollection<int>).GetMethod(nameof(ObservableCollection<int>.Contains), [typeof(int)])!;

    static Expression<Func<Ranked, bool>> Contained(ObservableCollection<int> watched, bool withinOperand)
    {
        var x = Expression.Parameter(typeof(Ranked), "x");
        Expression contains = Expression.Call(Expression.Constant(watched), containsMethod, Expression.Property(x, nameof(Ranked.Rank)));
        if (withinOperand)
            contains = Expression.AndAlso(Expression.Property(x, nameof(Ranked.Flag)), contains);
        return Expression.Lambda<Func<Ranked, bool>>(contains, x);
    }

    /// <summary>
    /// A change a constant collection announces evaluates every unit which read it again, whether the read is always made or made inside an operand not always evaluated
    /// </summary>
    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where", true)]
    [DataRow("select", false)]
    [DataRow("select", true)]
    [DataRow("order by", false)]
    [DataRow("order by", true)]
    public void AChangeAConstantCollectionAnnouncesEvaluatesItsUnitsAgain(string kind, bool withinOperand)
    {
        var watched = new ObservableCollection<int>([2]);
        var a = new Ranked("a", 1);
        var b = new Ranked("b", 2);
        var items = new ObservableRangeCollection<Ranked>([a, b]);
        using var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);
        var predicate = Contained(watched, withinOperand);
        IDisposable query;
        Func<string> held;
        switch (kind)
        {
            case "where":
                var filtered = source.ObserveWhere(predicate);
                (query, held) = (filtered, () => string.Join(",", filtered.Select(x => x.Label)));
                break;
            case "select":
                var projected = source.ObserveSelect(predicate);
                (query, held) = (projected, () => string.Join(",", projected));
                break;
            default:
                var ordered = source.ObserveOrderBy(Expression.Lambda<Func<Ranked, IComparable>>(Expression.Convert(Expression.Condition(predicate.Body, Expression.Property(predicate.Parameters[0], nameof(Ranked.Rank)), Expression.Negate(Expression.Property(predicate.Parameters[0], nameof(Ranked.Rank)))), typeof(IComparable)), predicate.Parameters));
                (query, held) = (ordered, () => string.Join(",", ordered.Select(x => x.Label)));
                break;
        }
        using (query)
        {
            if (kind == "order by")
                OrderingObservedDirectly.AssertObserves(query, true);
            else
                ElementObservation.AssertObserves(query, true);
            string Expected() =>
                kind switch
                {
                    "where" => string.Join(",", items.Where(x => x.Flag && watched.Contains(x.Rank)).Select(x => x.Label)),
                    "select" => string.Join(",", items.Select(x => x.Flag && watched.Contains(x.Rank))),
                    _ => string.Join(",", items.OrderBy(x => x.Flag && watched.Contains(x.Rank) ? x.Rank : -x.Rank).Select(x => x.Label))
                };
            Assert.AreEqual(Expected(), held(), "the query does not hold what its elements and the constant collection give as it is built");
            watched.Add(1);
            Assert.AreEqual(Expected(), held(), "the query did not hear the constant collection's change");
            watched.Remove(2);
            Assert.AreEqual(Expected(), held(), "the query did not hear the constant collection's second change");
        }
    }
}
