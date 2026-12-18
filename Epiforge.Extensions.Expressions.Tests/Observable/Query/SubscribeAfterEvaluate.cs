namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself which comes to depend on a shared part only after a unit's evaluation took it evaluates the unit again, so that a change the part heard in between is not lost
/// </summary>
[TestClass]
public class SubscribeAfterEvaluate
{
    public sealed class Holder :
        INotifyPropertyChanged
    {
        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Item(Holder holder, bool flag) :
        INotifyPropertyChanged
    {
        bool flag = flag;
        bool poked;

        public bool Flag
        {
            get => flag;
            set
            {
                flag = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        /// <summary>
        /// Gets one, setting the holder's value to five the first time it is read
        /// </summary>
        public int Poke
        {
            get
            {
                if (!poked)
                {
                    poked = true;
                    holder.Value = 5;
                }
                return 1;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static IObservableCollectionQuery<Item> Source(ObservableRangeCollection<Item> items) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items);

    static Expression<Func<Item, int>> InsideAnOperand(Holder holder)
    {
        var x = Expression.Parameter(typeof(Item), "x");
        return Expression.Lambda<Func<Item, int>>(Expression.Condition(Expression.Property(x, nameof(Item.Flag)), Expression.Add(Expression.Property(Expression.Constant(holder), nameof(Holder.Value)), Expression.Property(x, nameof(Item.Poke))), Expression.Constant(0)), x);
    }

    /// <summary>
    /// A part inside an operand, which a getter of the arriving unit changes after the unit's evaluation took it and before the listener held it, is read again for the unit
    /// </summary>
    [TestMethod]
    public void AChangeOfADeferredPartAsTheFirstUnitEntersItIsNotLost()
    {
        var holder = new Holder();
        var items = new ObservableRangeCollection<Item>([new Item(holder, true)]);
        using var source = Source(items);
        using var query = source.ObserveSelect(InsideAnOperand(holder));
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("6", string.Join(",", query), "the unit kept what it read of the part before the part's change");
    }

    /// <summary>
    /// A part inside an operand, which a getter changes as a change of a unit first enters the operand, is read again for the unit
    /// </summary>
    [TestMethod]
    public void AChangeOfADeferredPartAsAChangeFirstEntersItIsNotLost()
    {
        var holder = new Holder();
        var item = new Item(holder, false);
        var items = new ObservableRangeCollection<Item>([item]);
        using var source = Source(items);
        using var query = source.ObserveSelect(InsideAnOperand(holder));
        ElementObservation.AssertObserves(query, true);
        item.Flag = true;
        Assert.AreEqual("6", string.Join(",", query), "the unit kept what it read of the part before the part's change");
    }

    /// <summary>
    /// An eager part of an arrival which makes the base, which a getter of the arriving unit changes during the evaluation, is read again for the unit
    /// </summary>
    [TestMethod]
    public void AChangeOfAnEagerPartAsAnArrivalMakesTheBaseIsNotLost()
    {
        var holder = new Holder();
        var items = new ObservableRangeCollection<Item>([new Item(holder, true)]);
        using var source = Source(items);
        using var query = source.ObserveSelect(x => holder.Value + x.Poke);
        ElementObservation.AssertObserves(query, true);
        Assert.AreEqual("6", string.Join(",", query), "the unit kept what it read of the part before the part's change");
    }
}
