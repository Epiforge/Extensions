namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a consumer lets go of, its observer, the queries and observations of it and their sources, is let go of by the library too, whatever its lambdas captured, so that all of it can be collected while the thread and the process go on
/// </summary>
/// <remarks>
/// What the lambdas capture here compares by value, as a key, a record or an entity often does, which is what lets two lambdas holding equal ones be taken for the same
/// </remarks>
[TestClass]
[DoNotParallelize]
public class WhatIsLetGoOfIsCollected
{
    public sealed class Captured(int value) :
        IEquatable<Captured>
    {
        public int Value { get; } = value;

        public bool Equals(Captured? other) =>
            other is not null && other.Value == Value;

        public override bool Equals(object? obj) =>
            Equals(obj as Captured);

        public override int GetHashCode() =>
            Value;

        public int Add(int other) =>
            Value + other;
    }

    /// <summary>
    /// What the library makes from an element, and makes again as the element's contents change, and is to dispose of
    /// </summary>
    public sealed class Made(Item item, Captured captured) :
        IDisposable
    {
        public Captured Captured { get; } = captured;

        public Item Item { get; } = item;

        public void Dispose()
        {
        }
    }

    public sealed class Item(int size) :
        IEnumerable<int>,
        INotifyCollectionChanged,
        INotifyPropertyChanged
    {
        int size = size;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public int Size
        {
            get => size;
            set
            {
                size = value;
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Size)));
            }
        }

        public int? Maybe => Size > 1 ? Size : null;

        public IEnumerator<int> GetEnumerator()
        {
            yield return size;
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// Puts what was captured in the place of a parameter as a constant of the lambda itself, as what rewrites a lambda does with a closure
    /// </summary>
    sealed class Binder(ParameterExpression parameter, Captured captured) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            ReferenceEquals(node, parameter) ? Expression.Constant(captured) : node;
    }

    static Expression<Func<T, TResult>> With<T, TResult>(Captured captured, Expression<Func<T, Captured, TResult>> lambda) =>
        Expression.Lambda<Func<T, TResult>>(new Binder(lambda.Parameters[1], captured).Visit(lambda.Body), lambda.Parameters[0]);

    static Expression<Func<TKey, TValue, TResult>> With<TKey, TValue, TResult>(Captured captured, Expression<Func<TKey, TValue, Captured, TResult>> lambda) =>
        Expression.Lambda<Func<TKey, TValue, TResult>>(new Binder(lambda.Parameters[2], captured).Visit(lambda.Body), lambda.Parameters[0], lambda.Parameters[1]);

    static int captures;
    /// <summary>
    /// Selectors kept for as long as the process, as one in a static field is, beside which each query has one of its own
    /// </summary>
    static readonly Expression<Func<Item, int>> keptKey = item => item.Size;
    static readonly Expression<Func<int, Item, int>> keptValue = (key, item) => item.Size;

    static readonly Dictionary<string, Func<IObservableCollectionQuery<Item>, Captured, object>> shapes = new()
    {
        ["All"] = (items, captured) => items.ObserveAll(With<Item, bool>(captured, (item, held) => held.Add(item.Size) > 0)),
        ["Any"] = (items, captured) => items.ObserveAny(With<Item, bool>(captured, (item, held) => held.Add(item.Size) > 0)),
        ["Append"] = (items, captured) => items.ObserveSelect(With<Item, int>(captured, (item, held) => held.Add(item.Size))).ObserveAppend(1),
        ["Average"] = (items, captured) => items.ObserveAverage(With<Item, int>(captured, (item, held) => held.Add(item.Size))),
        ["Concat"] = (items, captured) => items.ObserveSelect(With<Item, int>(captured, (item, held) => held.Add(item.Size))).ObserveConcat(items.ObserveSelect(item => item.Size)),
        ["Count"] = (items, captured) => items.ObserveCount(With<Item, bool>(captured, (item, held) => held.Add(item.Size) > 0)),
        ["Distinct"] = (items, captured) => items.ObserveSelect(With<Item, int>(captured, (item, held) => held.Add(item.Size))).ObserveDistinct(),
        ["First"] = (items, captured) => items.ObserveFirst(With<Item, bool>(captured, (item, held) => held.Add(item.Size) > 0)),
        ["GroupBy"] = (items, captured) => items.ObserveGroupBy(With<Item, int>(captured, (item, held) => held.Add(item.Size))),
        ["MaxBy"] = (items, captured) => items.ObserveMaxBy(With<Item, int>(captured, (item, held) => held.Add(item.Size))),
        ["OrderBy"] = (items, captured) => items.ObserveOrderBy(With<Item, IComparable>(captured, (item, held) => held.Add(item.Size))),
        ["OrderBy of values"] = (items, captured) => items.ObserveSelect(item => item.Size).ObserveOrderBy(With<int, IComparable>(captured, (size, held) => held.Add(size))),
        ["Select"] = (items, captured) => items.ObserveSelect(With<Item, int>(captured, (item, held) => held.Add(item.Size))),
        ["Select of what may be missing"] = (items, captured) => items.ObserveSelect(With<Item, int>(captured, (item, held) => item.Maybe ?? held.Value)),
        ["SelectMany"] = (items, captured) => items.ObserveSelectMany(With<Item, IEnumerable<int>>(captured, (item, held) => new[] { held.Add(item.Size) })),
        ["Select of made"] = (items, captured) => items.ObserveSelect(With<Item, Made>(captured, (item, held) => new Made(item, held))),
        ["Select of pairs of made"] = (items, captured) => items.ObserveSelect(With<Item, KeyValuePair<Made, int>>(captured, (item, held) => new KeyValuePair<Made, int>(new Made(item, held), item.Size))),
        ["Where over made"] = (items, captured) => items.ObserveSelect(With<Item, Made>(captured, (item, held) => new Made(item, held))).ObserveWhere(made => made.Item.Size > 0),
        ["Slice"] = (items, captured) => items.ObserveSelect(With<Item, int>(captured, (item, held) => held.Add(item.Size))).ObserveSkip(1),
        ["Sum"] = (items, captured) => items.ObserveSum(With<Item, int>(captured, (item, held) => held.Add(item.Size))),
        ["ToDictionary"] = (items, captured) => items.ObserveToDictionary(With<Item, int>(captured, (item, held) => held.Add(item.Size))),
        ["ToDictionary, any of it"] = (items, captured) => items.ObserveToDictionary(With<Item, int>(captured, (item, held) => held.Add(item.Size))).ObserveAny(With<int, Item, bool>(captured, (key, item, held) => held.Add(key) > 0)),
        ["ToDictionary, where"] = (items, captured) => items.ObserveToDictionary(With<Item, int>(captured, (item, held) => held.Add(item.Size))).ObserveWhere(With<int, Item, bool>(captured, (key, item, held) => held.Add(key) > 0)),
        ["ToDictionary by a key kept, of a value quoting"] = (items, captured) => items.ObserveToDictionary(keptKey, With<Item, int>(captured, (item, held) => new[] { item.Size }.AsQueryable().Select(size => held.Add(size)).First())),
        ["ToDictionary by a key quoting, of a value kept"] = (items, captured) => items.ObserveToDictionary(With<Item, int>(captured, (item, held) => new[] { item.Size }.AsQueryable().Select(size => held.Add(size)).First()), keptKey),
        ["ToDictionary, selected by a key kept, of a value quoting"] = (items, captured) => items.ObserveToDictionary(item => item.Size).ObserveSelect((Expression<Func<int, Item, int>>)keptValue, With<int, Item, int>(captured, (key, item, held) => new[] { item.Size }.AsQueryable().Select(size => held.Add(size)).First())),
        ["ToDictionary, selected by a key quoting, of a value kept"] = (items, captured) => items.ObserveToDictionary(item => item.Size).ObserveSelect(With<int, Item, int>(captured, (key, item, held) => new[] { item.Size }.AsQueryable().Select(size => held.Add(size)).First()), keptValue),
        ["ToDictionary, its values"] = (items, captured) => items.ObserveToDictionary(With<Item, int>(captured, (item, held) => held.Add(item.Size))).ObserveToCollection(With<int, Item, int>(captured, (key, item, held) => held.Add(key))),
        ["ToLookup"] = (items, captured) => items.ObserveToLookup(With<Item, int>(captured, (item, held) => held.Add(item.Size))),
        ["Transform"] = (items, captured) => items.ObserveCount().ObserveTransform(With<int, int>(captured, (count, held) => held.Add(count))),
        ["Where"] = (items, captured) => items.ObserveWhere(With<Item, bool>(captured, (item, held) => held.Add(item.Size) > 0)),
        ["an observation"] = (items, captured) => ((CollectionObserver)items.CollectionObserver).ExpressionObserver.Observe(With<Item, int>(captured, (item, held) => held.Add(item.Size)), new Item(3)),
        ["an observation which converts what may be missing"] = (items, captured) => ((CollectionObserver)items.CollectionObserver).ExpressionObserver.Observe(Coalescing(captured), new Item(3))
    };

    /// <summary>
    /// A coalescing expression whose conversion holds what was captured, as one of an operand whose type is converted by its own operator can
    /// </summary>
    static Expression<Func<Item, long>> Coalescing(Captured captured)
    {
        var item = Expression.Parameter(typeof(Item));
        return Expression.Lambda<Func<Item, long>>(Expression.Coalesce(Expression.Property(item, nameof(Item.Maybe)), Expression.Constant(1L), With<int, long>(captured, (size, held) => held.Add(size))), item);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ConvertedWith(ExpressionObserver observer)
    {
        var captured = new Captured(Interlocked.Increment(ref captures));
        using var observation = observer.Observe(Coalescing(captured), new Item(3));
        Assert.AreEqual(captured.Value + 3L, observation.Evaluation.Result);
        return new(captured);
    }

    /// <summary>
    /// What the conversion of a coalescing expression captured is let go of with the observation, though the observer goes on
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AConversionIsLetGoOfWithWhatObservesIt(bool isAccelerated)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = isAccelerated });
        var captured = ConvertedWith(observer);
        for (var i = 0; i < 4 && captured.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(captured.IsAlive);
        GC.KeepAlive(observer);
    }

    static IEnumerable<object[]> Rows =>
        from shape in shapes.Keys from mode in new[] { "direct", "accelerated", "graph" } from isDisposedOf in new[] { true, false } select new object[] { shape, mode, isDisposedOf };

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (string What, WeakReference Of)[] LetGoOf(string shape, string mode, bool isDisposedOf)
    {
        var captured = new Captured(Interlocked.Increment(ref captures));
        var item = new Item(2);
        var source = new ObservableRangeCollection<Item>([item, new(1)]);
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Item), typeof(Captured));
        var expressionObserver = new ExpressionObserver(options);
        var observer = new CollectionObserver(expressionObserver);
        var items = observer.ObserveReadOnlyList(source);
        var query = shapes[shape](items, captured);
        item.Size = 5;
        source.Add(new(7));
        source.RemoveAt(0);
        _ = query.ToString();
        if (isDisposedOf)
        {
            ((IDisposable)query).Dispose();
            items.Dispose();
        }
        return [("what the lambda captured", new(captured)), ("the source", new(source)), ("an element", new(item)), ("the query", new(query)), ("the collection observer", new(observer)), ("the expression observer", new(expressionObserver))];
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void NothingOutlivesItsObserver(string shape, string mode, bool isDisposedOf)
    {
        var letGoOf = LetGoOf(shape, mode, isDisposedOf);
        for (var i = 0; i < 4 && letGoOf.Any(each => each.Of.IsAlive); ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.AreEqual("", string.Join(", ", letGoOf.Where(each => each.Of.IsAlive).Select(each => each.What)), "outlived the observer");
    }
}
