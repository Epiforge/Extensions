namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

[TestClass]
public class ComparisonsWhichThrowFaultTheirUnit
{
    public sealed class Touchy(int value) :
        IComparable
    {
        public const int Poison = 13;

        public int Value { get; } = value;

        public int CompareTo(object? obj)
        {
            var other = (Touchy)obj!;
            if (Value == Poison || other.Value == Poison)
                throw new TouchyException();
            return Value.CompareTo(other.Value);
        }

        public override string ToString() =>
            Value.ToString();
    }

    public sealed class TouchyException :
        Exception
    {
        public TouchyException() :
            base("comparing this key throws")
        {
        }
    }

    public sealed class Echo(int value) :
        IEquatable<Echo>
    {
        public int Value { get; } = value;

        public bool Equals(Echo? other) =>
            Value == Touchy.Poison ? throw new TouchyException() : other is not null && other.Value == Value;

        public override bool Equals(object? obj) =>
            Equals(obj as Echo);

        public override int GetHashCode() =>
            Value;
    }

    public sealed class Cell :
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
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Echoed)));
            }
        }

        public Touchy Key =>
            new(value);

        public Echo Echoed =>
            new(value);

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static int[] Values(IEnumerable<Cell> ordered) =>
        [.. ordered.Select(cell => cell.Value)];

    static int CountOf(Exception? fault, Cell cell) =>
        fault switch
        {
            null => 0,
            EvaluationFaultException { Element: var element } evaluation when ReferenceEquals(element, cell) && evaluation.InnerException is TouchyException => 1,
            AggregateException aggregate => aggregate.InnerExceptions.Sum(inner => CountOf(inner, cell)),
            _ => 0
        };

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseKeyThrowsAsItArrivesIsFaultedAndWithheldOncePerOccurrence(bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 5 }, new Cell { Value = 1 }, new Cell { Value = 9 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var ordering = sourceQuery.ObserveOrderBy(cell => cell.Key);
        var poisoned = new Cell { Value = Touchy.Poison };
        cells.AddRange([poisoned, poisoned]);
        CollectionAssert.AreEqual(new[] { 1, 5, 9 }, Values(ordering));
        Assert.AreEqual(2, CountOf(ordering.OperationFault, poisoned));
        cells.Add(new Cell { Value = 7 });
        CollectionAssert.AreEqual(new[] { 1, 5, 7, 9 }, Values(ordering));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseKeyThrowsAsItChangesIsFaultedAndWithheldUntilItChangesAgain(bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var moving = new Cell { Value = 3 };
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 5 }, moving, new Cell { Value = 1 }, new Cell { Value = 9 }, moving]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var ordering = sourceQuery.ObserveOrderBy(cell => cell.Key);
        CollectionAssert.AreEqual(new[] { 1, 3, 3, 5, 9 }, Values(ordering));
        moving.Value = Touchy.Poison;
        CollectionAssert.AreEqual(new[] { 1, 5, 9 }, Values(ordering));
        Assert.AreEqual(2, CountOf(ordering.OperationFault, moving));
        moving.Value = 6;
        CollectionAssert.AreEqual(new[] { 1, 5, 6, 6, 9 }, Values(ordering));
        Assert.AreEqual(0, CountOf(ordering.OperationFault, moving));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhoseKeyThrowsInTheFirstSortIsFaultedAndTheRestAreInOrder(bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var poisoned = new Cell { Value = Touchy.Poison };
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 5 }, poisoned, new Cell { Value = 1 }, new Cell { Value = 9 }, new Cell { Value = 4 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var ordering = sourceQuery.ObserveOrderBy(cell => cell.Key);
        CollectionAssert.AreEqual(new[] { 1, 4, 5, 9 }, Values(ordering));
        Assert.AreEqual(1, CountOf(ordering.OperationFault, poisoned));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AProjectionWhoseResultsThrowAsTheyAreComparedFaultsTheUnit(bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var reports = 0;
        collectionObserver.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        var changing = new Cell { Value = Touchy.Poison };
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 2 }, changing]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var projection = sourceQuery.ObserveSelect(cell => cell.Echoed);
        changing.Value = 14;
        Assert.IsNull(projection[1]);
        Assert.AreEqual(1, CountOf(projection.OperationFault, changing));
        changing.Value = 15;
        Assert.AreEqual(15, projection[1].Value);
        Assert.AreEqual(0, CountOf(projection.OperationFault, changing));
        Assert.AreEqual(0, reports);
    }

    [TestMethod]
    public void AReplacementWhoseResultsThrowAsTheyAreComparedFaultsEveryOccurrenceOfTheUnit()
    {
        var collectionObserver = ElementObservation.Observer(true);
        var shared = new Cell { Value = 2 };
        var cells = new ObservableRangeCollection<Cell>([shared, new Cell { Value = Touchy.Poison }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var projection = sourceQuery.ObserveSelect(cell => cell.Echoed);
        cells[1] = shared;
        Assert.IsNull(projection[0]);
        Assert.IsNull(projection[1]);
        Assert.AreEqual(2, CountOf(projection.OperationFault, shared));
        shared.Value = 3;
        Assert.AreEqual(3, projection[0].Value);
        Assert.AreEqual(3, projection[1].Value);
        Assert.AreEqual(0, CountOf(projection.OperationFault, shared));
    }

    /// <summary>
    /// A replacement bringing a unit the query does not hold yet as several of its elements, whose result throws as it is compared at one of their indices only, faults every occurrence of the unit, so that the unit does not split (R2-6)
    /// </summary>
    [TestMethod]
    public void AReplacementBringingANewUnitSeveralTimesWhoseResultThrowsAtOneIndexFaultsEveryOccurrence()
    {
        var collectionObserver = ElementObservation.Observer(true);
        var cells = new ObservableRangeCollection<Cell>([new Cell { Value = 2 }, new Cell { Value = Touchy.Poison }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(cells);
        using var projection = sourceQuery.ObserveSelect(cell => cell.Echoed);
        var arriving = new Cell { Value = 3 };
        cells.ReplaceRange(0, 2, [arriving, arriving]);
        Assert.AreEqual(2, CountOf(projection.OperationFault, arriving), $"the projection held [{string.Join(", ", projection.Select(echo => echo?.Value.ToString() ?? "null"))}] with {projection.OperationFault}");
        Assert.IsNull(projection[0]);
        Assert.IsNull(projection[1]);
        arriving.Value = 4;
        Assert.AreEqual(4, projection[0].Value);
        Assert.AreEqual(4, projection[1].Value);
        Assert.AreEqual(0, CountOf(projection.OperationFault, arriving));
    }
}
