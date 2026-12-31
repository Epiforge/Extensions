namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ManyMayShareOneList
{
    readonly CollectionObserver observer = new();
    readonly ObservableCollection<int> shared = [1, 2, 3];

    IDisposable Over(IObservableCollectionQuery<int> all, string kind) =>
        kind switch
        {
            "by a query each" => all.ObserveSelect(number => observer.ObserveReadOnlyList(shared).ObserveCount(other => other > number).Evaluation.Result),
            _ => all.ObserveSelectMany(number => ListFor(number))
        };

    ObservableCollection<int> ListFor(int number) =>
        number < 0 ? [] : shared;

    long BytesFor(string kind, int count)
    {
        var numbers = new ResettableCollection();
        numbers.Refill(count);
        using var all = observer.ObserveReadOnlyList(numbers);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var many = Over(all, kind);
        numbers.Refill(count);
        while (numbers.Count > count / 2)
            numbers.RemoveAt(numbers.Count - 1);
        many.Dispose();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// What is allocated for twice as many elements is about twice as much, and four times as much if each looks at all others
    /// </summary>
    [TestMethod]
    [DataRow("by a query each")]
    [DataRow("one after another")]
    public void WithoutEachCostingMoreForAllOthers(string kind)
    {
        BytesFor(kind, 100);
        var few = BytesFor(kind, 2_000);
        var many = BytesFor(kind, 4_000);
        Assert.IsLessThan(2.6, (double)many / few);
    }

    /// <summary>
    /// Elements join and leave in between, at either end and all at once, and the list changes after each
    /// </summary>
    [TestMethod]
    [DataRow("by a query each")]
    [DataRow("one after another")]
    public void AndEachHearsOfItForAsLongAsItIsThere(string kind)
    {
        var random = new Random(5);
        var numbers = new ResettableCollection();
        numbers.Refill(40);
        using var all = observer.ObserveReadOnlyList(numbers);
        using var many = (IObservableCollectionQuery<int>)Over(all, kind);
        for (var i = 0; i < 400; ++i)
        {
            switch (random.Next(7))
            {
                case 0 when numbers.Count > 0:
                    numbers.RemoveAt(random.Next(numbers.Count));
                    break;
                case 1 when numbers.Count > 0:
                    numbers.Move(random.Next(numbers.Count), random.Next(numbers.Count));
                    break;
                case 2 when i % 10 == 0:
                    numbers.Refill(random.Next(80));
                    break;
                case 3:
                    shared.Add(random.Next(50));
                    break;
                case 4 when shared.Count > 0:
                    shared.RemoveAt(random.Next(shared.Count));
                    break;
                default:
                    numbers.Insert(random.Next(numbers.Count + 1), random.Next(50));
                    break;
            }
            var expected = kind == "by a query each" ? numbers.Select(number => shared.Count(other => other > number)) : numbers.SelectMany(number => shared);
            Assert.AreEqual(string.Join(" ", expected), string.Join(" ", many));
        }
    }

    /// <summary>
    /// An element which a concat has from two queries leaves the one which let it go, however many others read it
    /// </summary>
    [TestMethod]
    public void AndWhatLeavesOneSideOfAConcatIsNotReadThereAgain()
    {
        var item = new Item { IsOn = true, Score = 50 };
        var all = observer.ObserveReadOnlyList(new ObservableCollection<Item> { item });
        var others = Enumerable.Range(0, 200).Select(number => all.ObserveWhere(other => other.Id > -number)).ToList();
        others[0].Dispose();
        var scored = all.ObserveWhere(other => other.Score != 0);
        var on = all.ObserveWhere(other => other.IsOn);
        using var greatest = scored.ObserveConcat(on).ObserveMax(other => 1000 / other.Score);
        others.AddRange(Enumerable.Range(0, 200).Select(number => on.ObserveWhere(other => other.Id > -number - 1)));
        var faults = 0;
        greatest.PropertyChanged += (_, _) => faults += greatest.Evaluation.Fault is DivideByZeroException or EvaluationFaultException { InnerException: DivideByZeroException } ? 1 : 0;
        item.IsOn = false;
        item.Score = 0;
        Assert.AreEqual(0, faults);
        foreach (var other in others)
            other.Dispose();
    }

    sealed class Item :
        INotifyPropertyChanged
    {
        public int Id { get; init; } = 1;

        public bool IsOn
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(IsOn)));
            }
        }

        public int Score
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Score)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class ResettableCollection :
        ObservableCollection<int>
    {
        public void Refill(int count)
        {
            Items.Clear();
            for (var i = 0; i < count; ++i)
                Items.Add(i);
            OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
        }
    }
}
