namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query over one group of a lookup, picked by its key and built while the lookup is taking a change of its source, holds what the same query built once the change has ended holds, then and after a later change of each kind
/// </summary>
[TestClass]
public class QueriesOverOneGroupBuiltDuringAChange
{
    const string added = "added";
    const string changed = "changed";
    const string emptied = "emptied";
    const string untouched = "untouched";

    static readonly string[] laterChanges = ["none", "an arrival", "a departure", "a replacement", "a key taken up", "a key given up", "a value", "a reset"];

    public sealed class Element(string key, int value) :
        INotifyPropertyChanged
    {
        string key = key;
        int value = value;

        public string Key
        {
            get => key;
            set
            {
                key = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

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

    static ObservableRangeCollection<Element> MakeSource() =>
        [new(changed, 4), new(changed, 5), new(emptied, 6), new(emptied, 2), new(untouched, 7)];

    static void MakeChange(ObservableRangeCollection<Element> source, string change)
    {
        var arriving = new Element[] { new(changed, 8), new("added beside it", 10), new(added, 9), new(added, 1), new(changed, 3) };
        if (change == "a replacement of a range")
            source.ReplaceRange(1, 3, arriving);
        else
            source.Reset([source[0], .. arriving, source[4]]);
    }

    static void MakeLaterChange(ObservableRangeCollection<Element> source, string key, string change)
    {
        var held = source.FirstOrDefault(element => element.Key == key);
        switch (change)
        {
            case "an arrival":
                source.Add(new(key, 20));
                break;
            case "a departure" when held is not null:
                source.Remove(held);
                break;
            case "a replacement" when held is not null:
                source[source.IndexOf(held)] = new(key, 21);
                break;
            case "a key taken up":
                source.First(element => element.Key == untouched).Key = key;
                break;
            case "a key given up" when held is not null:
                held.Key = untouched;
                break;
            case "a value" when held is not null:
                held.Value = 22;
                break;
            case "a reset":
                source.Reset([new(key, 23), new(untouched, 24), new(key, 25)]);
                break;
        }
    }

    static (CollectionObserver Observer, List<string> Reports) MakeObserver(bool observesElementsDirectly)
    {
        var reports = new List<string>();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly });
        expressionObserver.UnhandledException += (_, e) =>
        {
            reports.Add($"{e.Kind}: {e.Exception}");
            e.Handled = true;
        };
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) =>
        {
            reports.Add($"{e.Kind}: {e.Exception}");
            e.Handled = true;
        };
        return (observer, reports);
    }

    static bool TryGetGroup(IObservableLookupQuery<string, Element> lookup, string key, [NotNullWhen(true)] out IObservableGrouping<string, Element>? group) =>
        ((IReadOnlyDictionary<string, IObservableGrouping<string, Element>>)lookup).TryGetValue(key, out group);

    static string Show(IEnumerable<Element> elements) =>
        string.Join(", ", elements.Select(element => element.Value).OrderBy(value => value));

    /// <summary>
    /// Shows what a filter and a sum over a group of a lookup built now by another observer hold, or what those over a group which has gone do
    /// </summary>
    static (string Filtered, int Sum) BuiltNow(ObservableRangeCollection<Element> source, string key, bool gone, bool observesElementsDirectly)
    {
        var (observer, _) = MakeObserver(observesElementsDirectly);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using var lookup = sourceQuery.ObserveToLookup(element => element.Key);
        if (gone || !TryGetGroup(lookup, key, out var group))
            return (string.Empty, 0);
        using var filter = group.ObserveWhere(element => element.Value > 3);
        using var sum = group.ObserveSum(element => element.Value);
        return (Show(filter), sum.Evaluation.Result);
    }

    [TestMethod]
    [DataRow(added, "a replacement of a range", false)]
    [DataRow(added, "a replacement of a range", true)]
    [DataRow(added, "a reset", false)]
    [DataRow(added, "a reset", true)]
    [DataRow(changed, "a replacement of a range", false)]
    [DataRow(changed, "a replacement of a range", true)]
    [DataRow(changed, "a reset", false)]
    [DataRow(changed, "a reset", true)]
    [DataRow(emptied, "a replacement of a range", false)]
    [DataRow(emptied, "a replacement of a range", true)]
    [DataRow(emptied, "a reset", false)]
    [DataRow(emptied, "a reset", true)]
    public void AQueryBuiltInAHandlerOfTheLookupHoldsWhatOneBuiltAfterTheChangeDoes(string key, string change, bool observesElementsDirectly)
    {
        var builtAt = new HashSet<int>();
        var notifications = 0;
        foreach (var laterChange in laterChanges)
            for (var at = 0; at == 0 || at < notifications; ++at)
            {
                var (observer, reports) = MakeObserver(observesElementsDirectly);
                var source = MakeSource();
                using var sourceQuery = observer.ObserveReadOnlyList(source);
                using var lookup = sourceQuery.ObserveToLookup(element => element.Key);
                IObservableGrouping<string, Element>? group = null;
                IObservableCollectionQuery<Element>? filter = null;
                IObservableScalarQuery<int>? sum = null;
                var told = 0;
                var changing = true;
                void hear()
                {
                    if (!changing || told++ != at || !TryGetGroup(lookup, key, out group))
                        return;
                    builtAt.Add(at);
                    filter = group.ObserveWhere(element => element.Value > 3);
                    sum = group.ObserveSum(element => element.Value);
                }
                ((INotifyCollectionChanged)lookup).CollectionChanged += (_, _) => hear();
                ((INotifyPropertyChanged)lookup).PropertyChanged += (_, _) => hear();
                ((INotifyDictionaryChanged<string, IObservableGrouping<string, Element>>)lookup).DictionaryChanged += (_, _) => hear();
                MakeChange(source, change);
                changing = false;
                notifications = told;
                if (group is not null)
                {
                    void assertHeld(string when)
                    {
                        var gone = !TryGetGroup(lookup, key, out var current) || !ReferenceEquals(current, group);
                        Assert.AreEqual(BuiltNow(source, key, gone, observesElementsDirectly), (Show(filter!), sum!.Evaluation.Result), $"built at notification {at} of {notifications}, {when}");
                    }
                    assertHeld("once the change had ended");
                    MakeLaterChange(source, key, laterChange);
                    assertHeld($"after {laterChange}");
                    filter!.Dispose();
                    sum!.Dispose();
                }
                Assert.AreEqual(string.Empty, string.Join("; ", reports));
            }
        Assert.IsTrue(notifications > 1, "the change was told of at once");
        Assert.IsTrue(builtAt.Any(at => at < notifications - 1), "nothing was built before the last notification of the change");
    }

    [TestMethod]
    [DataRow(added, "a replacement of a range", false)]
    [DataRow(added, "a replacement of a range", true)]
    [DataRow(added, "a reset", false)]
    [DataRow(added, "a reset", true)]
    [DataRow(changed, "a replacement of a range", false)]
    [DataRow(changed, "a replacement of a range", true)]
    [DataRow(changed, "a reset", false)]
    [DataRow(changed, "a reset", true)]
    [DataRow(emptied, "a replacement of a range", false)]
    [DataRow(emptied, "a replacement of a range", true)]
    [DataRow(emptied, "a reset", false)]
    [DataRow(emptied, "a reset", true)]
    public void AQueryBuiltByAnObservationTheChangeSatisfiesHoldsWhatOneBuiltAfterTheChangeDoes(string key, string change, bool observesElementsDirectly)
    {
        foreach (var laterChange in laterChanges)
        {
            var (observer, reports) = MakeObserver(observesElementsDirectly);
            var source = MakeSource();
            using var sourceQuery = observer.ObserveReadOnlyList(source);
            using var lookup = sourceQuery.ObserveToLookup(element => element.Key);
            using var sum = observer.ExpressionObserver.Observe(() => lookup.ContainsKey(added) && lookup.ContainsKey(key) ? lookup[key].ObserveSum(element => element.Value).Evaluation.Result : -1);
            using var filter = observer.ExpressionObserver.Observe(() => lookup.ContainsKey(added) && lookup.ContainsKey(key) ? lookup[key].ObserveWhere(element => element.Value > 3) : null);
            Assert.AreEqual(-1, sum.Evaluation.Result);
            Assert.IsNull(filter.Evaluation.Result);
            void assertHeld(string when)
            {
                Assert.IsNull(sum.Evaluation.Fault);
                Assert.IsNull(filter.Evaluation.Fault);
                var satisfied = lookup.ContainsKey(added) && lookup.ContainsKey(key);
                Assert.AreEqual(satisfied, filter.Evaluation.Result is not null, when);
                var (filtered, summed) = BuiltNow(source, key, !satisfied, observesElementsDirectly);
                Assert.AreEqual((filtered, satisfied ? summed : -1), (Show(filter.Evaluation.Result ?? Enumerable.Empty<Element>()), sum.Evaluation.Result), when);
            }
            MakeChange(source, change);
            assertHeld("once the change had ended");
            MakeLaterChange(source, key, laterChange);
            assertHeld($"after {laterChange}");
            Assert.AreEqual(string.Empty, string.Join("; ", reports));
        }
    }
}