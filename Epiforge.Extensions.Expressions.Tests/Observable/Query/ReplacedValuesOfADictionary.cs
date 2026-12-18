namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The value of a key a dictionary holds already is replaced, with every query which yields a single value of the dictionary observing it
/// </summary>
[TestClass]
public class ReplacedValuesOfADictionary
{
    static (IObservableScalarQuery<string> Query, Func<string> Expected) Build(string kind, IObservableDictionaryQuery<int, int> pairs, ObservableDictionary<int, int> source, List<IDisposable> made)
    {
        IObservableScalarQuery<string> keep<T>(IObservableScalarQuery<T> query)
        {
            made.Add(query);
            var shown = query.ObserveTransform(value => $"{value}");
            made.Add(shown);
            return shown;
        }
        var ordered = source.OrderBy(pair => pair.Key);
        return kind switch
        {
            "aggregate" => (keep(pairs.ObserveAggregate(() => 0, (sum, key, value) => sum + value, sum => sum)), () => $"{source.Values.Sum()}"),
            "all" => (keep(pairs.ObserveAll((key, value) => value < 50)), () => $"{source.Values.All(value => value < 50)}"),
            "any" => (keep(pairs.ObserveAny((key, value) => value >= 50)), () => $"{source.Values.Any(value => value >= 50)}"),
            "average" => (keep(pairs.ObserveAverage((key, value) => (double)value)), () => $"{source.Values.Average(value => (double)value)}"),
            "count" => (keep(pairs.ObserveCount((key, value) => value >= 50)), () => $"{source.Values.Count(value => value >= 50)}"),
            "first" => (keep(pairs.ObserveFirst(Comparer<int>.Default)), () => $"{ordered.First()}"),
            "first or default" => (keep(pairs.ObserveFirstOrDefault(Comparer<int>.Default)), () => $"{ordered.First()}"),
            "first of some" => (keep(pairs.ObserveFirst((key, value) => value > 0, Comparer<int>.Default)), () => $"{ordered.First(pair => pair.Value > 0)}"),
            "last" => (keep(pairs.ObserveLast(Comparer<int>.Default)), () => $"{ordered.Last()}"),
            "last or default" => (keep(pairs.ObserveLastOrDefault(Comparer<int>.Default)), () => $"{ordered.Last()}"),
            "max" => (keep(pairs.ObserveMax()), () => $"{source.Values.Max()}"),
            "min" => (keep(pairs.ObserveMin()), () => $"{source.Values.Min()}"),
            "single" => (keep(pairs.ObserveSingle((key, value) => key == 3)), () => $"{ordered.Single(pair => pair.Key == 3)}"),
            "sum" => (keep(pairs.ObserveSum()), () => $"{source.Values.Sum()}"),
            _ => (keep(pairs.ObserveValueFor(3)), () => $"{source[3]}")
        };
    }

    /// <summary>
    /// The query yields what the dictionary holds after each replacement, of the key which comes first, of the one which comes last, of one between, and of several at once
    /// </summary>
    [TestMethod]
    [DataRow("aggregate")]
    [DataRow("all")]
    [DataRow("any")]
    [DataRow("average")]
    [DataRow("count")]
    [DataRow("first")]
    [DataRow("first or default")]
    [DataRow("first of some")]
    [DataRow("last")]
    [DataRow("last or default")]
    [DataRow("max")]
    [DataRow("min")]
    [DataRow("single")]
    [DataRow("sum")]
    [DataRow("value for")]
    public void AQueryYieldsWhatTheDictionaryHoldsOnceAValueIsReplaced(string kind)
    {
        var source = new ObservableDictionary<int, int> { [3] = 30, [1] = 10, [5] = 50, [2] = 20 };
        var made = new List<IDisposable>();
        var pairs = ElementObservation.Observer(true).ObserveReadOnlyDictionary(source);
        made.Add(pairs);
        var (query, expected) = Build(kind, pairs, source, made);
        Assert.AreEqual((null, expected()), query.Evaluation);
        foreach (var replacements in new[] { new[] { (1, 60) }, [(5, 70)], [(3, 4)], [(1, 1), (5, 90), (3, 80)], [(2, 2), (1, 100)] })
        {
            source.ReplaceRange(replacements.Select(each => KeyValuePair.Create(each.Item1, each.Item2)));
            Assert.AreEqual((null, expected()), query.Evaluation);
        }
        made.Reverse();
        made.ForEach(each => each.Dispose());
    }
}
