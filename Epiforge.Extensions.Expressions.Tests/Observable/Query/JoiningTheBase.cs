namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Units reading the same values nothing announces join one base: a value a unit has not yet read does not keep it off the base, and a value of a type whose equality runs none of the consumer's code is told the same by that equality
/// </summary>
[TestClass]
public class JoiningTheBase
{
    public sealed class Item(Guid id, bool flag) :
        INotifyPropertyChanged
    {
        bool flag = flag;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public Guid Id { get; } = id;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// What a formula's parameters are read from, held in a field as a closure holds what it captured
    /// </summary>
    public sealed class Options
    {
        public ObservableDictionary<Guid, int> Values = new();
    }

    static IObservableCollectionQuery<Item> Source(ObservableRangeCollection<Item> items) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);

    static int ObservedApart(object query)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var holder = query;
        for (var type = holder.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetField("listener", flags) is { } listenerField && listenerField.GetValue(holder) is { } listener)
                return listener.GetType().GetField("apart", flags)!.GetValue(listener) is System.Collections.ICollection apart ? apart.Count : 0;
            if (type.GetField("query", flags) is { } queryField && queryField.GetValue(holder) is { } inner && !ReferenceEquals(inner, holder))
                return ObservedApart(inner);
        }
        Assert.Fail($"{query.GetType().Name} holds no listener, so this row does not try what it is for");
        return -1;
    }

    /// <summary>
    /// Units whose evaluation does not enter the operand reading a parameter, as a formula's If whose condition is false, join the base, and a unit which enters it later reads the parameter then
    /// </summary>
    [TestMethod]
    public void UnitsWhichHaveNotReadAValueInAnOperandJoinTheBase()
    {
        var id = Guid.NewGuid();
        var options = new Options();
        options.Values[id] = 3;
        var x = Expression.Parameter(typeof(Item), "x");
        var parameterId = Expression.Parameter(typeof(Guid), "parameterId");
        var read = Expression.Lambda<Func<Guid, int>>(Expression.Property(Expression.Field(Expression.Constant(options), nameof(Options.Values)), "Item", parameterId), parameterId);
        var lambda = Expression.Lambda<Func<Item, int>>(Expression.Condition(Expression.Property(x, nameof(Item.Flag)), Expression.Invoke(read, Expression.Constant(id)), Expression.Constant(0)), x);
        var a = new Item(Guid.NewGuid(), true);
        var b = new Item(Guid.NewGuid(), false);
        var c = new Item(Guid.NewGuid(), false);
        var items = new ObservableRangeCollection<Item>([a, b, c]);
        using var source = Source(items);
        using var query = source.ObserveSelect(lambda);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("3,0,0", string.Join(",", query));
        Assert.AreEqual(0, ObservedApart(query), "a unit which had not read the parameter was observed apart");
        b.Flag = true;
        Assert.AreEqual("3,3,0", string.Join(",", query), "the unit which entered the operand did not read the parameter");
        options.Values[id] = 7;
        Assert.AreEqual("7,7,0", string.Join(",", query), "the query did not hear the parameter's change");
    }

    /// <summary>
    /// Units reading a captured Guid, which the observer does not fold to a constant, join one base, the Guid being told the same by its own equality, which runs none of the consumer's code
    /// </summary>
    [TestMethod]
    public void UnitsReadingACapturedGuidJoinOneBase()
    {
        var wanted = Guid.NewGuid();
        var items = new ObservableRangeCollection<Item>([new Item(wanted, true), new Item(Guid.NewGuid(), true), new Item(wanted, true)]);
        using var source = Source(items);
        using var query = source.ObserveWhere(x => x.Id == wanted);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual(2, query.Count);
        Assert.AreEqual(0, ObservedApart(query), "a unit reading the same captured Guid was observed apart");
    }
}
