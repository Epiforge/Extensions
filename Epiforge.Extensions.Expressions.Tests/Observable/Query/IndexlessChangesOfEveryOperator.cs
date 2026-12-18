namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Every operator over a source which announces a change with no index, an addition, a removal, a replacement or a move, holds what the same operator holds over a source announcing the same change with its indices, is not faulted, and throws nothing
/// </summary>
[TestClass]
public class IndexlessChangesOfEveryOperator
{
    /// <summary>
    /// A collection which announces its changes of one kind with no index, through the event's constructors taking none, or for a move one with an old index of -1
    /// </summary>
    sealed class Indexless(IEnumerable<int> items, NotifyCollectionChangedAction kind) :
        ObservableRangeCollection<int>(items)
    {
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == kind)
                e = kind switch
                {
                    NotifyCollectionChangedAction.Add => new NotifyCollectionChangedEventArgs(kind, e.NewItems),
                    NotifyCollectionChangedAction.Remove => new NotifyCollectionChangedEventArgs(kind, e.OldItems),
                    NotifyCollectionChangedAction.Replace => new NotifyCollectionChangedEventArgs(kind, e.NewItems!, e.OldItems!),
                    _ => new NotifyCollectionChangedEventArgs(kind, e.NewItems, e.NewStartingIndex, -1)
                };
            base.OnCollectionChanged(e);
        }
    }

    /// <summary>
    /// A synchronization context which runs what is sent or posted to it at once, on the calling thread
    /// </summary>
    sealed class Inline :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    static object Build(string @operator, IObservableCollectionQuery<int> source, CollectionObserver observer, List<IDisposable> made, object? gate = null)
    {
        switch (@operator)
        {
            case "Aggregate": return source.ObserveAggregate(() => 0, (sum, x) => sum + x, sum => sum);
            case "All": return source.ObserveAll(x => x > 2);
            case "Any": return source.ObserveAny(x => x == 4);
            case "Append": return source.ObserveAppend(9);
            case "Average": return source.ObserveAverage();
            case "Cast": return source.ObserveCast<object>();
            case "Max": return source.ObserveMax();
            case "Min": return source.ObserveMin();
            case "Concat":
                var second = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([7]));
                made.Add(second);
                return source.ObserveConcat(second);
            case "Count": return source.ObserveCount();
            case "Distinct": return source.ObserveDistinct();
            case "GroupBy": return source.ObserveGroupBy(x => x % 2);
            case "ElementAt": return source.ObserveElementAt(1);
            case "FirstOrDefault": return source.ObserveFirstOrDefault(x => x > 2);
            case "LastOrDefault": return source.ObserveLastOrDefault(x => x > 2);
            case "IndividualChanges": return source.ObserveIndividualChanges();
            case "ToLookup": return source.ObserveToLookup(x => x % 2);
            case "OfType": return source.ObserveOfType<int>();
            case "Prepend": return source.ObservePrepend(9);
            case "Rank": return source.ObserveRank(3, x => x, false);
            case "SelectMany": return source.ObserveSelectMany(x => new[] { x, x + 10 });
            case "Slice": return source.ObserveSlice(1..3);
            case "Sum": return source.ObserveSum();
            case "ToDictionary": return source.ObserveToDictionary(x => x, x => x * 2);
            case "UsingSyncRoot": return source.ObserveUsingSyncRoot(new object());
            case "UsingSyncRootEventually": return source.ObserveUsingSyncRootEventually(gate ?? new object());
            case "UsingSynchronizationCallback": return source.ObserveUsingSynchronizationCallback(new object(), (_, _, access, _) => access());
            case "UsingSynchronizationCallbackEventually": return gate is null ? source.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, access, _) => access()) : source.ObserveUsingSynchronizationCallbackEventually(new object(), (_, _, access, _) =>
            {
                lock (gate)
                    access();
            });
            case "UsingSynchronizationContext": return source.ObserveUsingSynchronizationContext(new Inline());
            default: return source.ObserveUsingSynchronizationContextEventually(new Inline());
        }
    }

    static string Show(object? item) =>
        item switch
        {
            null => "null",
            System.Collections.IEnumerable inner and not string when item.GetType().GetProperty("Key") is { } key => $"{key.GetValue(item)}:[{string.Join(",", inner.Cast<object?>().Select(Show))}]",
            _ => item.ToString() ?? "null"
        };

    /// <summary>
    /// Describes what a query holds and its fault: a scalar query's result, or a collection's items in order, a dictionary's or a lookup's in the order of their descriptions, since theirs is not specified
    /// </summary>
    static string Held(object query)
    {
        if (query.GetType().GetProperty("Evaluation") is { } evaluation)
        {
            var tuple = (System.Runtime.CompilerServices.ITuple)evaluation.GetValue(query)!;
            return $"{Show(tuple[1])} fault {(tuple[0] as Exception)?.GetType().Name ?? "none"}";
        }
        var items = ((System.Collections.IEnumerable)query).Cast<object?>().Select(Show);
        if (query is not System.Collections.IList && query.GetType().GetInterfaces().Any(type => type.IsGenericType && type.GetGenericTypeDefinition() is var definition && (definition == typeof(IReadOnlyDictionary<,>) || definition == typeof(ILookup<,>))))
            items = items.OrderBy(item => item, StringComparer.Ordinal);
        var fault = (Exception?)query.GetType().GetProperty("OperationFault")?.GetValue(query);
        return $"[{string.Join(",", items)}] fault {fault?.GetType().Name ?? "none"}";
    }

    static void Change(ObservableRangeCollection<int> items, NotifyCollectionChangedAction kind)
    {
        switch (kind)
        {
            case NotifyCollectionChangedAction.Add:
                items.Insert(1, 4);
                break;
            case NotifyCollectionChangedAction.Remove:
                items.RemoveAt(1);
                break;
            case NotifyCollectionChangedAction.Replace:
                items[1] = 4;
                break;
            default:
                items.Move(0, 2);
                break;
        }
    }

    [TestMethod]
    [DataRow("Aggregate", NotifyCollectionChangedAction.Add)]
    [DataRow("Aggregate", NotifyCollectionChangedAction.Remove)]
    [DataRow("Aggregate", NotifyCollectionChangedAction.Replace)]
    [DataRow("Aggregate", NotifyCollectionChangedAction.Move)]
    [DataRow("All", NotifyCollectionChangedAction.Add)]
    [DataRow("All", NotifyCollectionChangedAction.Remove)]
    [DataRow("All", NotifyCollectionChangedAction.Replace)]
    [DataRow("All", NotifyCollectionChangedAction.Move)]
    [DataRow("Any", NotifyCollectionChangedAction.Add)]
    [DataRow("Any", NotifyCollectionChangedAction.Remove)]
    [DataRow("Any", NotifyCollectionChangedAction.Replace)]
    [DataRow("Any", NotifyCollectionChangedAction.Move)]
    [DataRow("Append", NotifyCollectionChangedAction.Add)]
    [DataRow("Append", NotifyCollectionChangedAction.Remove)]
    [DataRow("Append", NotifyCollectionChangedAction.Replace)]
    [DataRow("Append", NotifyCollectionChangedAction.Move)]
    [DataRow("Average", NotifyCollectionChangedAction.Add)]
    [DataRow("Average", NotifyCollectionChangedAction.Remove)]
    [DataRow("Average", NotifyCollectionChangedAction.Replace)]
    [DataRow("Average", NotifyCollectionChangedAction.Move)]
    [DataRow("Cast", NotifyCollectionChangedAction.Add)]
    [DataRow("Cast", NotifyCollectionChangedAction.Remove)]
    [DataRow("Cast", NotifyCollectionChangedAction.Replace)]
    [DataRow("Cast", NotifyCollectionChangedAction.Move)]
    [DataRow("Max", NotifyCollectionChangedAction.Add)]
    [DataRow("Max", NotifyCollectionChangedAction.Remove)]
    [DataRow("Max", NotifyCollectionChangedAction.Replace)]
    [DataRow("Max", NotifyCollectionChangedAction.Move)]
    [DataRow("Min", NotifyCollectionChangedAction.Add)]
    [DataRow("Min", NotifyCollectionChangedAction.Remove)]
    [DataRow("Min", NotifyCollectionChangedAction.Replace)]
    [DataRow("Min", NotifyCollectionChangedAction.Move)]
    [DataRow("Concat", NotifyCollectionChangedAction.Add)]
    [DataRow("Concat", NotifyCollectionChangedAction.Remove)]
    [DataRow("Concat", NotifyCollectionChangedAction.Replace)]
    [DataRow("Concat", NotifyCollectionChangedAction.Move)]
    [DataRow("Count", NotifyCollectionChangedAction.Add)]
    [DataRow("Count", NotifyCollectionChangedAction.Remove)]
    [DataRow("Count", NotifyCollectionChangedAction.Replace)]
    [DataRow("Count", NotifyCollectionChangedAction.Move)]
    [DataRow("Distinct", NotifyCollectionChangedAction.Add)]
    [DataRow("Distinct", NotifyCollectionChangedAction.Remove)]
    [DataRow("Distinct", NotifyCollectionChangedAction.Replace)]
    [DataRow("Distinct", NotifyCollectionChangedAction.Move)]
    [DataRow("GroupBy", NotifyCollectionChangedAction.Add)]
    [DataRow("GroupBy", NotifyCollectionChangedAction.Remove)]
    [DataRow("GroupBy", NotifyCollectionChangedAction.Replace)]
    [DataRow("GroupBy", NotifyCollectionChangedAction.Move)]
    [DataRow("ElementAt", NotifyCollectionChangedAction.Add)]
    [DataRow("ElementAt", NotifyCollectionChangedAction.Remove)]
    [DataRow("ElementAt", NotifyCollectionChangedAction.Replace)]
    [DataRow("ElementAt", NotifyCollectionChangedAction.Move)]
    [DataRow("FirstOrDefault", NotifyCollectionChangedAction.Add)]
    [DataRow("FirstOrDefault", NotifyCollectionChangedAction.Remove)]
    [DataRow("FirstOrDefault", NotifyCollectionChangedAction.Replace)]
    [DataRow("FirstOrDefault", NotifyCollectionChangedAction.Move)]
    [DataRow("LastOrDefault", NotifyCollectionChangedAction.Add)]
    [DataRow("LastOrDefault", NotifyCollectionChangedAction.Remove)]
    [DataRow("LastOrDefault", NotifyCollectionChangedAction.Replace)]
    [DataRow("LastOrDefault", NotifyCollectionChangedAction.Move)]
    [DataRow("IndividualChanges", NotifyCollectionChangedAction.Add)]
    [DataRow("IndividualChanges", NotifyCollectionChangedAction.Remove)]
    [DataRow("IndividualChanges", NotifyCollectionChangedAction.Replace)]
    [DataRow("IndividualChanges", NotifyCollectionChangedAction.Move)]
    [DataRow("ToLookup", NotifyCollectionChangedAction.Add)]
    [DataRow("ToLookup", NotifyCollectionChangedAction.Remove)]
    [DataRow("ToLookup", NotifyCollectionChangedAction.Replace)]
    [DataRow("ToLookup", NotifyCollectionChangedAction.Move)]
    [DataRow("OfType", NotifyCollectionChangedAction.Add)]
    [DataRow("OfType", NotifyCollectionChangedAction.Remove)]
    [DataRow("OfType", NotifyCollectionChangedAction.Replace)]
    [DataRow("OfType", NotifyCollectionChangedAction.Move)]
    [DataRow("Prepend", NotifyCollectionChangedAction.Add)]
    [DataRow("Prepend", NotifyCollectionChangedAction.Remove)]
    [DataRow("Prepend", NotifyCollectionChangedAction.Replace)]
    [DataRow("Prepend", NotifyCollectionChangedAction.Move)]
    [DataRow("Rank", NotifyCollectionChangedAction.Add)]
    [DataRow("Rank", NotifyCollectionChangedAction.Remove)]
    [DataRow("Rank", NotifyCollectionChangedAction.Replace)]
    [DataRow("Rank", NotifyCollectionChangedAction.Move)]
    [DataRow("SelectMany", NotifyCollectionChangedAction.Add)]
    [DataRow("SelectMany", NotifyCollectionChangedAction.Remove)]
    [DataRow("SelectMany", NotifyCollectionChangedAction.Replace)]
    [DataRow("SelectMany", NotifyCollectionChangedAction.Move)]
    [DataRow("Slice", NotifyCollectionChangedAction.Add)]
    [DataRow("Slice", NotifyCollectionChangedAction.Remove)]
    [DataRow("Slice", NotifyCollectionChangedAction.Replace)]
    [DataRow("Slice", NotifyCollectionChangedAction.Move)]
    [DataRow("Sum", NotifyCollectionChangedAction.Add)]
    [DataRow("Sum", NotifyCollectionChangedAction.Remove)]
    [DataRow("Sum", NotifyCollectionChangedAction.Replace)]
    [DataRow("Sum", NotifyCollectionChangedAction.Move)]
    [DataRow("ToDictionary", NotifyCollectionChangedAction.Add)]
    [DataRow("ToDictionary", NotifyCollectionChangedAction.Remove)]
    [DataRow("ToDictionary", NotifyCollectionChangedAction.Replace)]
    [DataRow("ToDictionary", NotifyCollectionChangedAction.Move)]
    [DataRow("UsingSyncRoot", NotifyCollectionChangedAction.Add)]
    [DataRow("UsingSyncRoot", NotifyCollectionChangedAction.Remove)]
    [DataRow("UsingSyncRoot", NotifyCollectionChangedAction.Replace)]
    [DataRow("UsingSyncRoot", NotifyCollectionChangedAction.Move)]
    [DataRow("UsingSyncRootEventually", NotifyCollectionChangedAction.Add)]
    [DataRow("UsingSyncRootEventually", NotifyCollectionChangedAction.Remove)]
    [DataRow("UsingSyncRootEventually", NotifyCollectionChangedAction.Replace)]
    [DataRow("UsingSyncRootEventually", NotifyCollectionChangedAction.Move)]
    [DataRow("UsingSynchronizationCallback", NotifyCollectionChangedAction.Add)]
    [DataRow("UsingSynchronizationCallback", NotifyCollectionChangedAction.Remove)]
    [DataRow("UsingSynchronizationCallback", NotifyCollectionChangedAction.Replace)]
    [DataRow("UsingSynchronizationCallback", NotifyCollectionChangedAction.Move)]
    [DataRow("UsingSynchronizationCallbackEventually", NotifyCollectionChangedAction.Add)]
    [DataRow("UsingSynchronizationCallbackEventually", NotifyCollectionChangedAction.Remove)]
    [DataRow("UsingSynchronizationCallbackEventually", NotifyCollectionChangedAction.Replace)]
    [DataRow("UsingSynchronizationCallbackEventually", NotifyCollectionChangedAction.Move)]
    [DataRow("UsingSynchronizationContext", NotifyCollectionChangedAction.Add)]
    [DataRow("UsingSynchronizationContext", NotifyCollectionChangedAction.Remove)]
    [DataRow("UsingSynchronizationContext", NotifyCollectionChangedAction.Replace)]
    [DataRow("UsingSynchronizationContext", NotifyCollectionChangedAction.Move)]
    [DataRow("UsingSynchronizationContextEventually", NotifyCollectionChangedAction.Add)]
    [DataRow("UsingSynchronizationContextEventually", NotifyCollectionChangedAction.Remove)]
    [DataRow("UsingSynchronizationContextEventually", NotifyCollectionChangedAction.Replace)]
    [DataRow("UsingSynchronizationContextEventually", NotifyCollectionChangedAction.Move)]
    public void AChangeWithNoIndexIsTakenAsAReset(string @operator, NotifyCollectionChangedAction kind)
    {
        var observer = ElementObservation.Observer(true);
        var made = new List<IDisposable>();
        var items = new Indexless([5, 1, 3], kind);
        try
        {
            var source = observer.ObserveReadOnlyList(items);
            made.Add(source);
            var gate = new object();
            var query = Build(@operator, source, observer, made, gate);
            made.Add((IDisposable)query);
            var indexed = new ObservableRangeCollection<int>([5, 1, 3]);
            var twinSource = observer.ObserveReadOnlyList(indexed);
            made.Add(twinSource);
            var twin = Build(@operator.Replace("Eventually", "", StringComparison.Ordinal), twinSource, observer, made);
            made.Add((IDisposable)twin);
            Change(items, kind);
            Change(indexed, kind);
            var owed = Held(twin);
            string held()
            {
                lock (gate)
                    return Held(query);
            }
            SpinWait.SpinUntil(() => held() == owed, TimeSpan.FromSeconds(5));
            Assert.AreEqual(owed, held(), $"after a {kind} with no index, the {@operator} query does not hold what it holds after the same change with its indices");
        }
        finally
        {
            for (var i = made.Count - 1; i >= 0; --i)
                made[i].Dispose();
        }
    }
}
