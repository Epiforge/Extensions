namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// The app's objects may throw when they are to be heard, and tell the app's own handlers before the engine's
/// </summary>
[TestClass]
public class ObjectsMayRefuseOrTellOthersFirst
{
    public ObjectsMayRefuseOrTellOthersFirst() =>
        observer.UnhandledException += (_, e) => e.Handled = true;

    readonly CollectionObserver observer = new();
    readonly ObservableCollection<Part> parts = [new() { Refusals = 1 }];

    /// <summary>
    /// Equal elements stand at both ends of the move, so that what the event says fits a list which was read after it
    /// </summary>
    [TestMethod]
    public void AListIsAskedForWhileItsMoveIsTold()
    {
        var numbers = new ObservableCollection<int> { 5, 5, 7 };
        IObservableCollectionQuery<int>? made = null;
        var told = 0;
        numbers.CollectionChanged += (_, _) =>
        {
            made = observer.ObserveReadOnlyList(numbers);
            made.CollectionChanged += (_, _) => ++told;
        };
        using var others = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 5 });
        using var known = Known(others, numbers);
        numbers.Move(0, 2);
        using (made)
        {
            CollectionAssert.AreEqual(numbers, made!.ToList());
            Assert.AreEqual(0, told);
        }
    }

    [TestMethod]
    public void AMoveBetweenEqualOnesIsFollowed()
    {
        var numbers = new ObservableCollection<int> { 5, 5, 7, 5, 6 };
        using var all = observer.ObserveReadOnlyList(numbers);
        numbers.Move(0, 3);
        CollectionAssert.AreEqual(numbers, all.ToList());
        numbers.Move(3, 1);
        CollectionAssert.AreEqual(numbers, all.ToList());
    }

    [NotByTheGraph("The graph asks an object again which refused only for a lambda it is yet to observe, which that of an equal query isn't")]
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnEqualQueryAsksAnObjectAgainWhichRefused(bool isWithinALambda)
    {
        var part = parts[0];
        using var ones = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        using var first = Ask();
        part.Number = 9;
        using var second = Ask();
        Assert.HasCount(1, second);
        Assert.HasCount(1, first);
        part.Number = 0;
        Assert.IsEmpty(second);
        Assert.IsEmpty(first);
        using var third = Ask();
        Assert.IsEmpty(third);

        IObservableCollectionQuery<int> Ask() =>
            isWithinALambda ? ones.ObserveWhere(one => Above(one).Count > 0) : Numbers();

        IObservableCollectionQuery<int> Numbers()
        {
            using var above = Above(1);
            return above.ObserveSelect(part => 1);
        }
    }

    [TestMethod]
    public void AListWhichAddsTheHandlerAndThrowsIsLeft()
    {
        var list = new AddsAndThrows();
        Assert.ThrowsExactly<InvalidOperationException>(() => observer.ObserveReadOnlyList(list));
        Assert.AreEqual(0, list.Handlers);
    }

    [TestMethod]
    public void ARepeatedFaultOfAPairIsToldOnce()
    {
        var part = new Part();
        using var pairs = observer.ObserveReadOnlyDictionary(new ObservableDictionary<string, Part> { ["one"] = part });
        using var tuples = observer.ObserveReadOnlyList(new ObservableCollection<(string, Part)> { ("one", part) });
        using var ofPairs = pairs.ObserveWhere((_, part) => 1 / (part.Number * 0) > 0);
        using var ofTuples = tuples.ObserveWhere(one => 1 / (one.Item2.Number * 0) > 0);
        Assert.IsNotNull(ofPairs.OperationFault);
        Assert.IsNotNull(ofTuples.OperationFault);
        var told = new List<string>();
        ofPairs.PropertyChanged += (_, e) => told.Add($"pairs {e.PropertyName}");
        ofTuples.PropertyChanged += (_, e) => told.Add($"tuples {e.PropertyName}");
        for (var i = 1; i <= 3; ++i)
            part.Number = i;
        Assert.AreEqual("", string.Join(", ", told));
    }

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<Part> Above(int number)
    {
        using var all = observer.ObserveReadOnlyList(parts);
        return number > 0 ? all.ObserveWhere(part => part.Number > 5) : throw new ArgumentOutOfRangeException(nameof(number));
    }

    static IObservableCollectionQuery<int> Known(IObservableCollectionQuery<int> others, ObservableCollection<int> numbers) =>
        others.ObserveWhere(other => numbers.Contains(other));

    sealed class AddsAndThrows :
        ObservableCollection<int>
    {
        NotifyCollectionChangedEventHandler? handlers;

        internal int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                handlers += value;
                throw new InvalidOperationException();
            }
            remove => handlers -= value;
        }
    }

    sealed class Part :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;

        public int Number
        {
            get;
            set
            {
                field = value;
                handlers?.Invoke(this, new(nameof(Number)));
            }
        }

        internal int Refusals { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Refusals-- > 0)
                    throw new InvalidOperationException();
                handlers += value;
            }
            remove => handlers -= value;
        }
    }
}
