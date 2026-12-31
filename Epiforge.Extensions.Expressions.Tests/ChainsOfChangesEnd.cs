namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ChainsOfChangesEnd
{
    const int Most = 1_000_000;

    [TestMethod]
    public void AfterAsManyRoundsAsTheyNeed()
    {
        var runner = new Runner("a", 0);
        var runners = new ObservableRangeCollection<Runner> { runner };
        var minutes = Race.Observe(runners).ObserveSelect(one => one.Minutes);
        minutes.CollectionChanged += (_, _) =>
        {
            if (runner.Minutes < Most)
                ++runner.Minutes;
        };
        ++runner.Minutes;
        Assert.AreEqual(Most, runner.Minutes);
        CollectionAssert.AreEqual(new[] { Most }, minutes.ToList());
    }

    [TestMethod]
    [DataRow("list")]
    [DataRow("dictionary")]
    [DataRow("concat")]
    [DataRow("joined")]
    [DataRow("query")]
    public void HoweverMuchAHandlerChangesInOneRound(string which)
    {
        const int many = 2 * Most + 10_000;
        var numbers = new ObservableRangeCollection<int>();
        var others = new ObservableRangeCollection<int>();
        var dictionary = new ObservableDictionary<int, int>();
        var runner = new Runner("a", 0);
        var runners = new ObservableRangeCollection<Runner> { runner };
        IObservableQuery query = which switch
        {
            "list" => Race.Observe(numbers),
            "dictionary" => new CollectionObserver().ObserveReadOnlyDictionary(dictionary),
            "query" => Race.Observe(runners).ObserveSelect(one => one.Minutes),
            "concat" => Race.Observe(numbers).ObserveConcat(Race.Observe(others)),
            _ => Race.Observe(new ObservableRangeCollection<ObservableRangeCollection<int>> { numbers, others }).ObserveSelectMany(one => one)
        };
        var isDone = false;
        void change()
        {
            if (isDone)
                return;
            isDone = true;
            for (var i = 0; i < many; ++i)
                if (which == "dictionary")
                    dictionary.Add(i, i);
                else if (which == "query")
                    runners.Add(runner);
                else
                    (which == "list" ? numbers : others).Add(i);
        }
        if (query is INotifyDictionaryChanged<int, int> announcer)
            announcer.DictionaryChanged += (_, _) => change();
        else
            ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => change();
        if (which == "dictionary")
            dictionary.Add(-1, -1);
        else if (which == "query")
            ++runner.Minutes;
        else
            numbers.Add(-1);
        Assert.IsTrue(isDone);
        Assert.AreEqual(many + 1, ((IEnumerable)query).Cast<object>().Count());
    }

    [NotByTheGraph("The graph ends such a chain as well, but may take so long that a run is cut off")]
    [TestMethod]
    [DataRow("an element")]
    [DataRow("the list")]
    [DataRow("both")]
    [DataRow("an expression")]
    [DataRow("two sums")]
    [DataRow("a dictionary")]
    [DataRow("a sum of the first")]
    public void WithAReportIfTheyNeverWould(string which)
    {
        var rounds = 0;
        bool isToGoOn() =>
            ++rounds < 5 * Most;
        var expressions = new ExpressionObserver();
        var observer = new CollectionObserver(expressions);
        var reports = new List<ObserverUnhandledExceptionEventArgs>();
        void report(object? sender, ObserverUnhandledExceptionEventArgs e)
        {
            reports.Add(e);
            e.Handled = true;
        }
        observer.UnhandledException += report;
        expressions.UnhandledException += report;
        var runner = new Runner("a", 0);
        var runners = new ObservableRangeCollection<Runner> { runner };
        var others = new ObservableRangeCollection<int> { 0 };
        var dictionary = new ObservableDictionary<int, int> { [0] = 0 };
        var made = new List<IDisposable>();
        IObservableCollectionQuery<T> all<T>(ObservableRangeCollection<T> list)
        {
            var query = observer.ObserveReadOnlyList(list);
            made.Add(query);
            return query;
        }
        void replace() =>
            runners[0] = new("another", rounds);
        void increase() =>
            ++runner.Minutes;
        void insert()
        {
            runners.Insert(0, new("before them", rounds + 1));
            if (runners.Count > 4)
                runners.RemoveAt(4);
        }
        Action change = which is "a sum of the first" ? insert : which is "the list" ? replace : which is "a dictionary" ? () => ++dictionary[0] : increase;
        switch (which)
        {
            case "an element" or "the list" or "both":
                if (which == "both")
                    runners.Add(new("one more", 1));
                var minutes = all(runners).ObserveSelect(one => one.Minutes);
                minutes.CollectionChanged += (_, _) =>
                {
                    if (!isToGoOn())
                        return;
                    change();
                    if (which == "both")
                        runners[^1] = new("one more", 1);
                };
                made.Add(minutes);
                break;
            case "an expression":
                var id = expressions.Observe(one => one.Minutes, runner);
                id.PropertyChanged += (_, _) =>
                {
                    if (isToGoOn())
                        change();
                };
                made.Add(id);
                break;
            case "two sums":
                var sum = all(runners).ObserveSum(one => one.Minutes);
                var otherSum = all(others).ObserveSum();
                sum.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(sum.Evaluation) && isToGoOn())
                        ++others[0];
                };
                otherSum.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(sum.Evaluation) && isToGoOn())
                        ++runner.Minutes;
                };
                made.AddRange([sum, otherSum]);
                break;
            case "a sum of the first":
                var firstTwo = all(runners).ObserveTake(2);
                var sumOfThem = firstTwo.ObserveSum(one => one.Minutes);
                sumOfThem.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(sumOfThem.Evaluation) && isToGoOn())
                        change();
                };
                made.AddRange([firstTwo, sumOfThem]);
                break;
            default:
                var those = observer.ObserveReadOnlyDictionary(dictionary);
                ((INotifyDictionaryChanged<int, int>)those).DictionaryChanged += (_, _) =>
                {
                    if (isToGoOn())
                        change();
                };
                made.Add(those);
                break;
        }
        change();
        var reported = reports.Single();
        Assert.AreEqual(ObserverFaultKind.HandlerLoop, reported.Kind);
        Assert.IsInstanceOfType<InvalidOperationException>(reported.Exception);
        StringAssert.Contains(reported.Exception.Message, "chain of changes");
        Assert.IsTrue(rounds is >= Most and < 4 * Most, $"{rounds}");
        foreach (var one in made)
            one.Dispose();
        rounds = 10 * Most;
        Assert.AreEqual(0, observer.QueriesHeld + expressions.ExpressionsHeld);
        Assert.IsFalse(runner.IsHeard);
        var again = all(runners).ObserveSelect(one => one.Minutes);
        runners[0].Minutes = 7;
        Assert.AreEqual(7, again[0]);
        var ofIt = observer.ObserveReadOnlyDictionary(dictionary);
        dictionary[0] = 8;
        Assert.AreEqual(8, ofIt[0]);
    }

    [TestMethod]
    public void WithOneReportAlsoIfAHandlerOfAnotherQueryBeganThem()
    {
        var observer = new CollectionObserver();
        var reports = new List<ObserverFaultKind>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Kind);
            e.Handled = true;
        };
        var numbers = new ObservableRangeCollection<int> { 0 };
        var others = new ObservableRangeCollection<int> { 0 };
        var rounds = 0;
        observer.ObserveReadOnlyList(others).CollectionChanged += (_, _) =>
        {
            if (++rounds < 5 * Most)
                ++others[0];
        };
        var query = observer.ObserveReadOnlyList(numbers);
        query.CollectionChanged += (_, _) => ++others[0];
        numbers[0] = 5;
        Assert.AreEqual(ObserverFaultKind.HandlerLoop, reports.Single());
        Assert.IsTrue(rounds is >= Most and < 4 * Most, $"{rounds}");
        numbers.Add(6);
        CollectionAssert.AreEqual(numbers, query.ToList());
    }
}
