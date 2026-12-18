namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query over a source whose earlier dependent changes the source from inside its announcement of a change, so that the query hears the second change before the first, holds what the same query built afresh, by an observer of its own, over the source as it stands holds
/// </summary>
[TestClass]
public class OutOfOrderDelivery
{
    /// <summary>
    /// A synchronization context which runs what is sent or posted to it at once, on the calling thread
    /// </summary>
    sealed class InlineContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    /// <summary>
    /// An element, told apart from another of the same value by its instance
    /// </summary>
    public sealed class Item(int value)
    {
        public int Value { get; } = value;

        public override string ToString() =>
            $"{Value}";
    }

    static readonly CollectionSynchronizationCallback runUnderGate = (collection, context, accessMethod, writeAccess) =>
    {
        lock (context!)
            accessMethod();
    };

    static readonly Item prepended = new(0);

    /// <summary>
    /// A select built over another query, which follows what that query announces, disposed of with it
    /// </summary>
    sealed class Chained(IObservableCollectionQuery<int> outer, IDisposable inner) :
        IEnumerable,
        IDisposable
    {
        public void Dispose()
        {
            outer.Dispose();
            inner.Dispose();
        }

        public IEnumerator GetEnumerator() =>
            outer.GetEnumerator();
    }

    static Chained Over(IObservableCollectionQuery<Item> inner) =>
        new(inner.ObserveSelect(x => x.Value + 100), inner);

    static readonly (string Name, Func<IObservableCollectionQuery<Item>, object, IDisposable> Build, bool Unordered)[] queries =
    [
        ("select", (source, gate) => source.ObserveSelect(x => x.Value * 2), false),
        ("where", (source, gate) => source.ObserveWhere(x => x.Value % 2 == 1), false),
        ("order by", (source, gate) => source.ObserveOrderBy(x => x.Value), false),
        ("cast", (source, gate) => source.ObserveCast<object>(), false),
        ("of type", (source, gate) => source.ObserveOfType<Item>(), false),
        ("concat", (source, gate) => source.ObserveConcat(source.CollectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<Item>([new(7), new(8)]))), false),
        ("concat with itself", (source, gate) => source.ObserveConcat(source), false),
        ("concat with a filter of itself", (source, gate) => source.ObserveConcat(source.ObserveWhere(x => x.Value % 2 == 1)), false),
        ("individual changes", (source, gate) => source.ObserveIndividualChanges(), false),
        ("prepend", (source, gate) => source.ObservePrepend(prepended), false),
        ("append", (source, gate) => source.ObserveAppend(prepended), false),
        ("select many", (source, gate) => source.ObserveSelectMany(x => new[] { x.Value, x.Value * 10 }), false),
        ("skip", (source, gate) => source.ObserveSkip(1), false),
        ("take", (source, gate) => source.ObserveTake(2), false),
        ("slice", (source, gate) => source.ObserveSlice(1..^1), false),
        ("dictionary", (source, gate) => source.ObserveToDictionary(x => x.Value, x => x.Value * 3), true),
        ("distinct", (source, gate) => source.ObserveDistinct(), true),
        ("group by", (source, gate) => source.ObserveGroupBy(x => x.Value % 2), true),
        ("lookup", (source, gate) => source.ObserveToLookup(x => x.Value % 2), true),
        ("sync root", (source, gate) => source.ObserveUsingSyncRoot(gate), false),
        ("sync root eventually", (source, gate) => source.ObserveUsingSyncRootEventually(gate), false),
        ("sync callback", (source, gate) => source.ObserveUsingSynchronizationCallback(gate, runUnderGate), false),
        ("sync callback eventually", (source, gate) => source.ObserveUsingSynchronizationCallbackEventually(gate, runUnderGate), false),
        ("sync context", (source, gate) => source.ObserveUsingSynchronizationContext(new InlineContext()), false),
        ("sync context eventually", (source, gate) => source.ObserveUsingSynchronizationContextEventually(new InlineContext()), false),
        ("select over where", (source, gate) => Over(source.ObserveWhere(x => x.Value % 2 == 1)), false),
        ("select over order by", (source, gate) => Over(source.ObserveOrderBy(x => x.Value)), false),
        ("select over cast", (source, gate) => Over(source.ObserveCast<object>().ObserveCast<Item>()), false),
        ("select over of type", (source, gate) => Over(source.ObserveOfType<Item>()), false),
        ("select over concat", (source, gate) => Over(source.ObserveConcat(source.CollectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<Item>([new(7), new(8)])))), false),
        ("select over concat with itself", (source, gate) => Over(source.ObserveConcat(source)), false),
        ("select over concat with a filter of itself", (source, gate) => Over(source.ObserveWhere(x => x.Value % 2 == 1).ObserveConcat(source)), false),
        ("select over individual changes", (source, gate) => Over(source.ObserveIndividualChanges()), false),
        ("select over prepend", (source, gate) => Over(source.ObservePrepend(prepended)), false),
        ("select over append", (source, gate) => Over(source.ObserveAppend(prepended)), false),
        ("select over skip", (source, gate) => Over(source.ObserveSkip(1)), false),
        ("select over take", (source, gate) => Over(source.ObserveTake(2)), false),
        ("select over distinct", (source, gate) => Over(source.ObserveDistinct()), true),
        ("select over sync root", (source, gate) => Over(source.ObserveUsingSyncRoot(gate)), false),
        ("select over sync context", (source, gate) => Over(source.ObserveUsingSynchronizationContext(new InlineContext())), false),
        ("count", (source, gate) => source.ObserveCount(), false),
        ("sum", (source, gate) => source.ObserveSum(x => x.Value), false),
        ("min", (source, gate) => source.ObserveMin(x => x.Value), false),
        ("max", (source, gate) => source.ObserveMax(x => x.Value), false),
        ("first", (source, gate) => source.ObserveFirstOrDefault(), false),
        ("last", (source, gate) => source.ObserveLastOrDefault(), false),
        ("element at", (source, gate) => source.ObserveElementAtOrDefault(1), false),
        ("aggregate", (source, gate) => source.ObserveAggregate(() => 0, (sum, x) => sum * 31 + x.Value, sum => sum), false)
    ];

    /// <summary>
    /// Renders what a query holds, with its gate held: a scalar query's evaluation, a grouping's key and elements, a pair, or a sequence, in its own order or sorted where its order is not what is compared
    /// </summary>
    static string Render(object? value, bool unordered)
    {
        switch (value)
        {
            case null:
                return "null";
            case string text:
                return text;
            case IObservableGrouping<int, Item> grouping:
                return $"{grouping.Key}:{Render(grouping.ToList(), false)}";
        }
        var type = value.GetType();
        if (type.GetProperty("Evaluation") is { } evaluation && evaluation.GetValue(value) is ITuple evaluated)
            return $"{Render(evaluated[1], false)} faulted by {evaluated[0]?.GetType().Name ?? "nothing"}";
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
            return $"{type.GetProperty("Key")!.GetValue(value)}={type.GetProperty("Value")!.GetValue(value)}";
        if (value is IEnumerable sequence)
        {
            var items = sequence.Cast<object?>().Select(item => Render(item, false));
            return $"[{string.Join(", ", unordered ? items.OrderBy(item => item, StringComparer.Ordinal) : items)}]";
        }
        return value.ToString() ?? "null";
    }

    /// <summary>
    /// Observes a collection by an observer of its own, so that a query built over it is never one cached for another source
    /// </summary>
    static IObservableCollectionQuery<Item> Source(ObservableRangeCollection<Item> values) =>
        new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(values);

    public static IEnumerable<object[]> Cells() =>
        from query in queries
        from change in new[] { "add, then remove it", "remove, then insert", "move, then replace", "replace, then remove" }
        select new object[] { query.Name, change };

    /// <summary>
    /// A query which hears a change its source made from inside an earlier dependent's announcement of another before that other holds what the same query built afresh over the source as it stands holds, once a query which synchronizes eventually has settled
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Cells), DynamicDataSourceType.Method)]
    public void AQueryHearingChangesOutOfOrderHoldsWhatItWouldBuiltAfresh(string queryName, string change)
    {
        var (_, build, unordered) = queries.Single(query => query.Name == queryName);
        var gate = new object();
        var values = new ObservableRangeCollection<Item>([new(1), new(2), new(3), new(4)]);
        using var source = Source(values);
        using var earlier = source.ObserveSelect(x => x);
        using var query = build(source, gate);
        var nested = false;
        earlier.CollectionChanged += (_, e) =>
        {
            if (nested)
                return;
            nested = true;
            switch (change)
            {
                case "add, then remove it":
                    values.RemoveAt(values.Count - 1);
                    break;
                case "remove, then insert":
                    values.Insert(0, new(9));
                    break;
                case "move, then replace":
                    values[3] = new(6);
                    break;
                default:
                    values.RemoveAt(0);
                    break;
            }
        };
        switch (change)
        {
            case "add, then remove it":
                values.Add(new(5));
                break;
            case "remove, then insert":
                values.RemoveAt(1);
                break;
            case "move, then replace":
                values.Move(0, 2);
                break;
            default:
                values[2] = new(5);
                break;
        }
        Assert.IsTrue(nested, "the earlier dependent made no change of its own");
        using var sourceAfresh = Source(values);
        using var afresh = build(sourceAfresh, gate);
        string Held(object held)
        {
            lock (gate)
                return Render(held, unordered);
        }
        var deadline = Environment.TickCount64 + 5000;
        while (Held(query) != Held(afresh) && Environment.TickCount64 < deadline)
            Thread.Sleep(10);
        Assert.AreEqual(Held(afresh), Held(query), $"the {queryName} query does not hold what it would built afresh over {Render(values, false)}");
    }
}
