namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// What a query made for its elements is disposed of from the same depth of calls, however many there are, since the stack would overflow otherwise
/// </summary>
[TestClass]
public class WhatManyElementsMadeEndsOneByOne
{
    readonly List<int> depths = [];
    readonly CollectionObserver observer = new();

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("select many")]
    [DataRow("group by")]
    [DataRow("order by")]
    [DataRow("lookup")]
    [DataRow("dictionary")]
    [DataRow("all")]
    [DataRow("sum")]
    public void WhereTheQueryIsDisposedOf(string kind)
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int>(Enumerable.Range(0, 20)));
        Over(all, kind).Dispose();
        IsLevel();
    }

    [TestMethod]
    public void WhereTheListIsCleared()
    {
        var numbers = new ObservableCollection<int>(Enumerable.Range(0, 20));
        using var all = observer.ObserveReadOnlyList(numbers);
        using var few = Over(all, "where");
        numbers.Clear();
        IsLevel();
    }

    /// <summary>
    /// What was made first ends first, and what that had made in turn ends after all of its kind
    /// </summary>
    [TestMethod]
    public void InTheOrderTheyWereMade()
    {
        var ends = new List<string>();
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2 });
        var owners = all.ObserveSelect(number => OwnerOf(number, observer, ends));
        _ = owners[0];
        owners.Dispose();
        Assert.AreEqual("owner 1, owner 2, part 1, part 2, part 1, part 2", string.Join(", ", ends));
    }

    /// <summary>
    /// One which throws keeps neither the others nor those of a later query from ending
    /// </summary>
    [TestMethod]
    public void AlsoAfterOneWhichThrows()
    {
        var ends = new List<string>();
        var faults = new List<Exception>();
        observer.UnhandledException += (_, e) =>
        {
            faults.Add(e.Exception);
            e.Handled = true;
        };
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 0, 2 });
        all.ObserveSelect(number => PartOf(number, ends)).Dispose();
        Assert.HasCount(1, faults);
        Assert.AreEqual("part 1, part 2", string.Join(", ", ends));
        all.ObserveSelect(number => PartOf(number + 3, ends)).Dispose();
        Assert.AreEqual("part 1, part 2, part 4, part 3, part 5", string.Join(", ", ends));
    }

    /// <summary>
    /// An interruption while something is waited for is reported, and what comes after it ends all the same
    /// </summary>
    [TestMethod]
    public void AlsoAfterAnInterruption()
    {
        var ends = new List<string>();
        var faults = new List<Type>();
        var blocking = new CollectionObserver(new ExpressionObserverOptions { BlockOnAsyncDisposal = true });
        blocking.UnhandledException += (_, e) =>
        {
            faults.Add(e.Exception.GetType());
            e.Handled = true;
        };
        using var all = blocking.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2 });
        all.ObserveSelect(number => SlowOf(number, ends)).Dispose();
        Assert.AreEqual("slow 1, slow 2", string.Join(", ", ends));
        Assert.AreEqual(typeof(ThreadInterruptedException), faults.Single());
    }

    /// <summary>
    /// A query which is disposed of as something else ends has let go of the app's list, and its groups have ended, by the time that returns
    /// </summary>
    [TestMethod]
    public void AndAQueryDisposedOfMeanwhileHasLetGoAtOnce()
    {
        var numbers = new HeardCollection { 1, 2 };
        var ends = new List<string>();
        var below = observer.ObserveReadOnlyList(numbers);
        var groups = below.ObserveGroupBy(number => number);
        foreach (var group in groups)
            group.Disposed += (_, _) => ends.Add("group");
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1 });
        var act = () =>
        {
            groups.Dispose();
            below.Dispose();
            ends.Add($"handlers {numbers.Handlers}");
        };
        Assert.AreEqual(1, numbers.Handlers);
        all.ObserveSelect(number => ActingOf(act)).Dispose();
        Assert.AreEqual("group, group, handlers 0", string.Join(", ", ends));
    }

    /// <summary>
    /// Queries over one list which leave together, on a stack too small for each to be let go of inside another
    /// </summary>
    /// <remarks>
    /// None of the app's code runs in there, so if this fails it ends the process with a stack overflow.
    /// </remarks>
    [TestMethod]
    public void AndQueriesOverOneList()
    {
        var number = 0;
        var numbers = new ObservableCollection<int>(Enumerable.Range(0, 4_000));
        var few = new ObservableCollection<int> { 1 };
        var thread = new Thread(() =>
        {
            using var all = observer.ObserveReadOnlyList(numbers);
            using var many = all.ObserveSelect(one => observer.ObserveReadOnlyList(few).ObserveCount(other => other > one).Evaluation.Result);
            numbers.Clear();
            number = many.Count + 1;
        }, 256 * 1024);
        thread.Start();
        thread.Join();
        Assert.AreEqual(1, number);
    }

    /// <summary>
    /// What a copy still kept ends like anything else, also where each ends the copy which keeps the next
    /// </summary>
    [TestMethod]
    public void AndWhatCopiesKept()
    {
        var copies = new List<IDisposable>();
        var queries = new List<IDisposable>();
        foreach (var number in Enumerable.Range(0, 20))
        {
            var numbers = new ObservableCollection<int> { number };
            var all = new CollectionObserver().ObserveReadOnlyList(numbers);
            var act = () =>
            {
                depths.Add(new StackTrace().FrameCount);
                if (number > 0)
                    copies[number - 1].Dispose();
            };
            var made = all.ObserveSelect(number => ActingOf(act));
            queries.AddRange([made, all]);
            copies.Add(made.ObserveUsingSynchronizationContextEventually(new IdleContext()));
            numbers.Clear();
        }
        copies[^1].Dispose();
        IsLevel();
        foreach (var query in queries)
            query.Dispose();
    }

    [return: DisposeWhenDiscarded]
    static Acting ActingOf(Action act) =>
        new(act);

    [return: DisposeWhenDiscarded]
    static Slow SlowOf(int number, List<string> ends) =>
        new(number, ends);

    [return: DisposeWhenDiscarded]
    static Part PartOf(int number, List<string> ends) =>
        new(number, ends);

    IDisposable Over(IObservableCollectionQuery<int> all, string kind) =>
        kind switch
        {
            "where" => all.ObserveWhere(number => PartsOf(number).Count > 0),
            "select" => all.ObserveSelect(number => PartsOf(number)),
            "select many" => all.ObserveSelectMany(number => PartsOf(number)),
            "group by" => all.ObserveGroupBy(number => PartsOf(number).Count),
            "order by" => all.ObserveOrderBy(number => PartsOf(number).Count),
            "lookup" => all.ObserveToLookup(number => PartsOf(number).Count),
            "dictionary" => all.ObserveToDictionary(number => number, number => PartsOf(number)),
            "all" => all.ObserveAll(number => PartsOf(number).Count > 0),
            _ => all.ObserveSum(number => PartsOf(number).Count)
        };

    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<int> PartsOf(int number)
    {
        var parts = observer.ObserveReadOnlyList(new ObservableCollection<int> { number });
        parts.Disposed += (_, _) => depths.Add(new StackTrace().FrameCount);
        return parts;
    }

    void IsLevel()
    {
        Assert.HasCount(20, depths);
        Assert.IsLessThan(depths.Count, depths[^1] - depths[1]);
    }

    [return: DisposeWhenDiscarded]
    static Owner OwnerOf(int number, CollectionObserver observer, List<string> ends) =>
        new(number, observer, ends);

    sealed class Owner(int number, CollectionObserver observer, List<string> ends) :
        IDisposable
    {
        readonly IObservableCollectionQuery<Part> parts = observer.ObserveReadOnlyList(new ObservableCollection<int> { 1, 2 }).ObserveSelect(part => PartOf(part, ends));

        public void Dispose()
        {
            parts.Dispose();
            ends.Add($"owner {number}");
        }

        [return: DisposeWhenDiscarded]
        static Part PartOf(int number, List<string> ends) =>
            new(number, ends);
    }

    sealed class Part(int number, List<string> ends) :
        IDisposable
    {
        public void Dispose() =>
            ends.Add(number == 0 ? throw new InvalidOperationException() : $"part {number}");
    }

    sealed class Acting(Action act) :
        IDisposable
    {
        public void Dispose() =>
            act();
    }

    /// <summary>
    /// Never runs what it is asked to
    /// </summary>
    sealed class IdleContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }

    sealed class HeardCollection :
        ObservableCollection<int>
    {
        public int Handlers { get; private set; }

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                ++Handlers;
                base.CollectionChanged += value;
            }
            remove
            {
                --Handlers;
                base.CollectionChanged -= value;
            }
        }
    }

    sealed class Slow(int number, List<string> ends) :
        IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            ends.Add($"slow {number}");
            if (number != 1)
                return default;
            Thread.CurrentThread.Interrupt();
            return new(new TaskCompletionSource().Task);
        }
    }
}
