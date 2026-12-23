namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query for the greatest or least by the default comparer is refused as it is made where the type can never be compared, before anything is read or listened to; wherever a comparison could succeed, it is made
/// </summary>
[TestClass]
public class TypesWhichCanNeverBeCompared
{
    public sealed class Closed;

    public class Open;

    public interface IOpen;

    public struct Bare;

    public readonly record struct Recorded(int Number);

    public enum Choice
    {
        First,
        Second
    }

    public class Ancestor(int rank) :
        IComparable<Ancestor>
    {
        public int Rank { get; } = rank;

        public int CompareTo(Ancestor? other) =>
            Rank.CompareTo(other?.Rank);
    }

    public sealed class Descendant(int rank) :
        Ancestor(rank);

    public sealed class ComparedWithAnything(int rank) :
        IComparable<object>
    {
        public int Rank { get; } = rank;

        public int CompareTo(object? other) =>
            Rank.CompareTo((other as ComparedWithAnything)?.Rank);
    }

    public sealed class ComparedWithNumbers :
        IComparable<int>
    {
        public int CompareTo(int other) =>
            0;
    }

    public readonly struct StructureComparedWithNumbers :
        IComparable<int>
    {
        public int CompareTo(int other) =>
            0;
    }

    public readonly struct Generically(int rank) :
        IComparable<Generically>
    {
        public int Rank { get; } = rank;

        public int CompareTo(Generically other) =>
            Rank.CompareTo(other.Rank);
    }

    public readonly struct Loosely(int rank) :
        IComparable
    {
        public int Rank { get; } = rank;

        public int CompareTo(object? obj) =>
            Rank.CompareTo((obj as Loosely?)?.Rank);
    }

    [DynamicInterfaceCastableImplementation]
    interface IComparableByCast :
        IComparable
    {
        int IComparable.CompareTo(object? obj) =>
            ((ComparedByCast)(object)this).Rank.CompareTo((obj as ComparedByCast)?.Rank);
    }

    public sealed class ComparedByCast(int rank) :
        IDynamicInterfaceCastable
    {
        public int Rank { get; } = rank;

        public RuntimeTypeHandle GetInterfaceImplementation(RuntimeTypeHandle interfaceType) =>
            typeof(IComparableByCast).TypeHandle;

        public bool IsInterfaceImplemented(RuntimeTypeHandle interfaceType, bool throwIfNotImplemented) =>
            interfaceType.Equals(typeof(IComparable).TypeHandle);
    }

    public sealed class Element<T>(T key) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? propertyChanged;

        public T Key
        {
            get
            {
                ++Reads;
                return key;
            }
        }

        public int Reads { get; private set; }

        public int Subscriptions { get; private set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                ++Subscriptions;
                propertyChanged += value;
            }
            remove => propertyChanged -= value;
        }
    }

    sealed class Listened<T>(params T[] elements) :
        IReadOnlyList<T>,
        INotifyCollectionChanged
    {
        NotifyCollectionChangedEventHandler? collectionChanged;

        public int Count
        {
            get
            {
                ++Uses;
                return elements.Length;
            }
        }

        public int Uses { get; private set; }

        public T this[int index]
        {
            get
            {
                ++Uses;
                return elements[index];
            }
        }

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                ++Uses;
                collectionChanged += value;
            }
            remove => collectionChanged -= value;
        }

        public IEnumerator<T> GetEnumerator()
        {
            ++Uses;
            return ((IEnumerable<T>)elements).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static IDisposable Observe<T>(IObservableCollectionQuery<Element<T>> query, string kind) =>
        kind switch
        {
            "max of a selector" => query.ObserveMax(element => element.Key),
            "min of a selector" => query.ObserveMin(element => element.Key),
            "max by" => query.ObserveMaxBy(element => element.Key),
            "min by" => query.ObserveMinBy(element => element.Key),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    static void AssertRefused<T>(Func<IDisposable> observe, string of)
    {
        ArgumentException? refusal = null;
        try
        {
            using var query = observe();
        }
        catch (ArgumentException ex)
        {
            refusal = ex;
        }
        Assert.IsNotNull(refusal, $"{of} was made");
        Assert.AreEqual(typeof(ArgumentException), refusal.GetType(), of);
        StringAssert.Contains(refusal.Message, typeof(T).ToString(), of);
        StringAssert.Contains(refusal.Message, "comparer", of);
    }

    [TestMethod]
    [DataRow("max of a selector", 0, false)]
    [DataRow("max of a selector", 1, false)]
    [DataRow("max of a selector", 2, false)]
    [DataRow("max of a selector", 2, true)]
    [DataRow("min of a selector", 0, false)]
    [DataRow("min of a selector", 1, false)]
    [DataRow("min of a selector", 2, false)]
    [DataRow("min of a selector", 2, true)]
    [DataRow("max by", 0, false)]
    [DataRow("max by", 1, false)]
    [DataRow("max by", 2, false)]
    [DataRow("max by", 2, true)]
    [DataRow("min by", 0, false)]
    [DataRow("min by", 1, false)]
    [DataRow("min by", 2, false)]
    [DataRow("min by", 2, true)]
    public void AKeyIsRefusedBeforeAnythingIsReadOrListenedTo(string kind, int count, bool observesElementsDirectly)
    {
        var elements = Enumerable.Range(0, count).Select(_ => new Element<Closed>(new())).ToArray();
        var source = new Listened<Element<Closed>>(elements);
        using var query = Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var uses = source.Uses;
        var subscriptions = elements.Sum(element => element.Subscriptions);
        AssertRefused<Closed>(() => Observe(query, kind), kind);
        Assert.AreEqual(uses, source.Uses);
        Assert.AreEqual(subscriptions, elements.Sum(element => element.Subscriptions));
        Assert.AreEqual(0, elements.Sum(element => element.Reads));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void AnElementIsRefused(int count)
    {
        var source = new Listened<Closed>(Enumerable.Range(0, count).Select(_ => new Closed()).ToArray());
        using var query = Observer(false).ObserveReadOnlyList(source);
        var uses = source.Uses;
        AssertRefused<Closed>(query.ObserveMax, "max");
        AssertRefused<Closed>(query.ObserveMin, "min");
        Assert.AreEqual(uses, source.Uses);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void AValueOfADictionaryIsRefused(int count)
    {
        var elements = Enumerable.Range(0, count).Select(_ => new Element<Closed>(new())).ToArray();
        using var values = Observer(false).ObserveReadOnlyDictionary(new ObservableDictionary<int, Closed>(Enumerable.Range(0, count).ToDictionary(number => number, _ => new Closed())));
        using var holders = Observer(false).ObserveReadOnlyDictionary(new ObservableDictionary<int, Element<Closed>>(Enumerable.Range(0, count).ToDictionary(number => number, number => elements[number])));
        AssertRefused<Closed>(values.ObserveMax, "max");
        AssertRefused<Closed>(values.ObserveMin, "min");
        AssertRefused<Closed>(() => holders.ObserveMax((_, element) => element.Key), "max of a selector");
        AssertRefused<Closed>(() => holders.ObserveMin((_, element) => element.Key), "min of a selector");
        Assert.AreEqual(0, elements.Sum(element => element.Reads + element.Subscriptions));
    }

    static bool IsRefused<T>(params T[] elements)
    {
        using var query = Observer(false).ObserveReadOnlyList(new ObservableRangeCollection<T>(elements));
        try
        {
            using var max = query.ObserveMax();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    static bool IsCompared<T>(T first, T second)
    {
        try
        {
            Comparer<T>.Default.Compare(first, second);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    static void AssertRefusedAsTheFrameworkRefuses<T>(T first, T second)
    {
        Assert.IsFalse(IsCompared(first, second), $"the framework compares {typeof(T)}");
        Assert.IsTrue(IsRefused(first, second), $"{typeof(T)} was not refused");
        Assert.IsTrue(IsRefused<T>(), $"{typeof(T)} was not refused where there is none");
    }

    static void AssertMade<T>(T first, T second, bool compares)
    {
        Assert.AreEqual(compares, IsCompared(first, second), $"the framework on {typeof(T)}");
        Assert.IsFalse(IsRefused(first, second), $"{typeof(T)} was refused");
        using var query = Observer(false).ObserveReadOnlyList(new ObservableRangeCollection<T>([first, second]));
        using var max = query.ObserveMax();
        Assert.AreEqual(compares, max.Evaluation.Fault is null, $"the fault of {typeof(T)}");
    }

    [TestMethod]
    public void WhatTheFrameworkCanNeverCompareIsRefused()
    {
        AssertRefusedAsTheFrameworkRefuses(new Closed(), new Closed());
        AssertRefusedAsTheFrameworkRefuses(new Bare(), new Bare());
        AssertRefusedAsTheFrameworkRefuses<Bare?>(new Bare(), new Bare());
        AssertRefusedAsTheFrameworkRefuses(new Recorded(1), new Recorded(2));
        AssertRefusedAsTheFrameworkRefuses<Recorded?>(new(1), new(2));
        AssertRefusedAsTheFrameworkRefuses(new { Number = 1 }, new { Number = 2 });
        AssertRefusedAsTheFrameworkRefuses(new[] { 1 }, new[] { 2 });
        AssertRefusedAsTheFrameworkRefuses(new[] { "a" }, new[] { "b" });
        AssertRefusedAsTheFrameworkRefuses<object[]>(new[] { "a" }, new[] { "b" });
        AssertRefusedAsTheFrameworkRefuses<Action>(() => { }, () => throw new InvalidOperationException());
        AssertRefusedAsTheFrameworkRefuses(new ComparedWithNumbers(), new ComparedWithNumbers());
        AssertRefusedAsTheFrameworkRefuses(new StructureComparedWithNumbers(), new StructureComparedWithNumbers());
        AssertRefusedAsTheFrameworkRefuses<StructureComparedWithNumbers?>(new StructureComparedWithNumbers(), new StructureComparedWithNumbers());
        AssertRefusedAsTheFrameworkRefuses(new KeyValuePair<int, int>(1, 1), new KeyValuePair<int, int>(2, 2));
    }

    [TestMethod]
    public void WhatTheFrameworkComparesIsMade()
    {
        AssertMade(1, 2, true);
        AssertMade<int?>(1, 2, true);
        AssertMade("a", "b", true);
        AssertMade(Choice.First, Choice.Second, true);
        AssertMade<Choice?>(Choice.First, Choice.Second, true);
        AssertMade((1, 2), (2, 1), true);
        AssertMade<(int, int)?>((1, 2), (2, 1), true);
        AssertMade(new Descendant(1), new Descendant(2), true);
        AssertMade(new ComparedWithAnything(1), new ComparedWithAnything(2), true);
        AssertMade(new Generically(1), new Generically(2), true);
        AssertMade<Generically?>(new(1), new(2), true);
        AssertMade(new Loosely(1), new Loosely(2), true);
        AssertMade<Loosely?>(new(1), new(2), true);
        AssertMade(new ComparedByCast(1), new ComparedByCast(2), true);
        AssertMade<object>(1, 2, true);
        AssertMade<ValueType>(1, 2, true);
        AssertMade<Enum>(Choice.First, Choice.Second, true);
    }

    [TestMethod]
    public void WhatMightBeComparedIsMadeAndFaults()
    {
        AssertMade(new Open(), new Open(), false);
        AssertMade<object>(new Closed(), new Closed(), false);
        AssertMade<IOpen?>(new Implementation(), new Implementation(), false);
        AssertMade<Array>(new[] { 1 }, new[] { 2 }, false);
        AssertMade((new Closed(), 1), (new Closed(), 1), false);
    }

    sealed class Implementation :
        IOpen;

    [TestMethod]
    public void AComparerIsAskedWhateverTheType()
    {
        var elements = new[] { new Recorded(1), new Recorded(3), new Recorded(2) };
        using var query = Observer(false).ObserveReadOnlyList(new ObservableRangeCollection<Recorded>(elements));
        using var max = query.ObserveMax(Comparer<Recorded>.Create((x, y) => x.Number.CompareTo(y.Number)));
        Assert.AreEqual(new Recorded(3), max.Evaluation.Result);
        using var least = query.ObserveMinBy(element => element, Comparer<Recorded>.Create((x, y) => x.Number.CompareTo(y.Number)));
        Assert.AreEqual(new Recorded(1), least.Evaluation.Result);
        using var passed = query.ObserveMax(Comparer<Recorded>.Default);
        Assert.IsNotNull(passed.Evaluation.Fault);
    }
}