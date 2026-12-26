namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A field read through a link which faulted shows what C# reads once the link leads somewhere again, though the field holds the null which is the default of its type, and is told of as a property is; the rows of <see cref="Arrangement.Direct"/> are guards, as a lambda observed directly showed this before the graph did
/// </summary>
[TestClass]
public class FieldsAfterAFault
{
    public enum Arrangement
    {
        Direct,
        DirectSubscriptionOff,
        NotObservedDirectly,
        TwoArguments
    }

    public sealed class Made :
        IDisposable
    {
        public void Dispose()
        {
        }
    }

    public sealed class Node(string? name)
    {
        public string? Name = name;
        public int? Number = name?.Length;

        public (int Rank, string? Name) Pair { get; } = (1, name);

        public Shape Shape { get; } = new(name);

        public string? NameRead =>
            Name;
    }

    public struct Shape(string? name)
    {
        public string? Name = name;

        public readonly string? NameRead =>
            Name;
    }

    public sealed class Item :
        INotifyPropertyChanged
    {
        Node? next;
        (int Rank, string? Name)? pair;
        Shape? shape;

        public int Handlers =>
            PropertyChanged?.GetInvocationList().Length ?? 0;

        public Made Made =>
            new();

        public Node? Next
        {
            get => next;
            set
            {
                next = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
            }
        }

        public (int Rank, string? Name)? Pair
        {
            get => pair;
            set
            {
                pair = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Pair)));
            }
        }

        public Shape? Shape
        {
            get => shape;
            set
            {
                shape = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Shape)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Next is { } led ? $"named {led.Name ?? "null"}" : "leading nowhere";
    }

    /// <summary>
    /// What a field of a type C# generates holds, whose name begins as those of closures do, as that of a type local to a file does, counting who listens to its contents
    /// </summary>
    sealed class Contents :
        INotifyCollectionChanged
    {
        public int Handlers =>
            CollectionChanged?.GetInvocationList().Length ?? 0;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Raise() =>
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>
    /// The names the links lead to in turn, <see cref="Empty"/> standing for a link leading nowhere: filled with a null, emptied and filled again, a value and then a null, and a null and then a fault
    /// </summary>
    static readonly string?[] steps = [null, null, Empty, null, "a", null, Empty, "b", Empty, Empty, null, Empty, "a", "a", Empty, null];

    const string Empty = "(empty)";

    static ExpressionObserver CreateObserver(Arrangement arrangement)
    {
        var options = new ExpressionObserverOptions();
        if (arrangement is Arrangement.DirectSubscriptionOff)
            options.UseObservationAcceleration = false;
        if (arrangement is Arrangement.NotObservedDirectly)
            options.AddExpressionValueDisposal(() => new Item().Made);
        return new(options);
    }

    static void Fill(Item item, string? name)
    {
        item.Next = name == Empty ? null : new Node(name);
        item.Shape = name == Empty ? null : new Shape(name);
        item.Pair = name == Empty ? null : (1, name);
    }

    static Expression<Func<Item, TResult>> For<TResult>(Arrangement arrangement, Expression<Func<Item, TResult>> selector) =>
        arrangement is Arrangement.NotObservedDirectly
        ? Expression.Lambda<Func<Item, TResult>>(Expression.Condition(Expression.Equal(Expression.Property(selector.Parameters[0], nameof(Item.Made)), Expression.Constant(null)), selector.Body, selector.Body), selector.Parameters)
        : selector;

    static string Show(Exception? fault, object? result) =>
        fault is null ? $"{result ?? "null"}" : fault.GetType().Name;

    static string Compiled<TResult>(Func<Item, TResult> compiled, Item item, Func<Exception?, object?, string> showing)
    {
        try
        {
            return showing(null, compiled(item));
        }
        catch (Exception ex)
        {
            return showing(ex, null);
        }
    }

    /// <summary>
    /// Observes a selector through every step beside the compiled lambda, yielding what was told of: one notice of each kind where what is shown changed, and none where it did not
    /// </summary>
    static List<string> AssertAgrees<TResult>(Arrangement arrangement, Expression<Func<Item, TResult>> selector) =>
        AssertAgrees(arrangement, selector, Show);

    static List<string> AssertAgrees<TResult>(Arrangement arrangement, Expression<Func<Item, TResult>> selector, Func<Exception?, object?, string> showing)
    {
        var compiled = selector.Compile();
        var item = new Item();
        var told = new List<string>();
        var observer = CreateObserver(arrangement);
        INotifyPropertyChanged observation;
        Func<string> show;
        if (arrangement is Arrangement.TwoArguments)
        {
            var observed = observer.Observe(Expression.Lambda<Func<Item, int, TResult>>(selector.Body, selector.Parameters[0], Expression.Parameter(typeof(int))), item, 0);
            observation = observed;
            show = () => showing(observed.Evaluation.Fault, observed.Evaluation.Result);
        }
        else
        {
            var observed = observer.Observe(For(arrangement, selector), item);
            observation = observed;
            show = () => showing(observed.Evaluation.Fault, observed.Evaluation.Result);
        }
        ((INotifyPropertyChanging)observation).PropertyChanging += (sender, e) => told.Add($"changing from {show()}");
        observation.PropertyChanged += (sender, e) => told.Add($"changed to {show()}");
        var before = Compiled(compiled, item, showing);
        Assert.AreEqual(before, show(), "before the first step");
        for (var i = 0; i < steps.Length; ++i)
        {
            var expected = new List<string>(told);
            Fill(item, steps[i]);
            var after = Compiled(compiled, item, showing);
            Assert.AreEqual(after, show(), $"step {i}, from {before}");
            if (after != before)
                expected.AddRange([$"changing from {before}", $"changed to {after}"]);
            CollectionAssert.AreEqual(expected, told, $"step {i}: expected {string.Join(", ", expected)}, told {string.Join(", ", told)}");
            before = after;
        }
        ((IDisposable)observation).Dispose();
        Assert.AreEqual(0, item.Handlers, "a handler is left once the observation is disposed of");
        return told;
    }

    [TestMethod]
    [DataRow(Arrangement.Direct)]
    [DataRow(Arrangement.DirectSubscriptionOff)]
    [DataRow(Arrangement.NotObservedDirectly)]
    [DataRow(Arrangement.TwoArguments)]
    public void AFieldOfAClassIsShownAndToldOfAsAPropertyIs(Arrangement arrangement) =>
        CollectionAssert.AreEqual(AssertAgrees(arrangement, x => x.Next!.NameRead), AssertAgrees(arrangement, x => x.Next!.Name));

    [TestMethod]
    [DataRow(Arrangement.Direct)]
    [DataRow(Arrangement.DirectSubscriptionOff)]
    [DataRow(Arrangement.NotObservedDirectly)]
    [DataRow(Arrangement.TwoArguments)]
    public void AFieldOfAStructureIsShownAndToldOfAsAPropertyIs(Arrangement arrangement) =>
        CollectionAssert.AreEqual(AssertAgrees(arrangement, x => x.Next!.Shape.NameRead), AssertAgrees(arrangement, x => x.Next!.Shape.Name));

    [TestMethod]
    [DataRow(Arrangement.Direct)]
    [DataRow(Arrangement.DirectSubscriptionOff)]
    [DataRow(Arrangement.NotObservedDirectly)]
    [DataRow(Arrangement.TwoArguments)]
    public void APartOfATupleIsShownAsCompiled(Arrangement arrangement) =>
        AssertAgrees(arrangement, x => x.Next!.Pair.Item2);

    /// <summary>
    /// A lambda with no arguments reads the item it captured, and is observed by the graph under default options
    /// </summary>
    [TestMethod]
    public void AFieldReadByALambdaWithNoArgumentsIsShownAndToldOfAsCompiled()
    {
        var item = new Item();
        Expression<Func<string?>> selector = () => item.Next!.Name;
        var compiled = selector.Compile();
        var told = new List<string>();
        using (var observation = new ExpressionObserver().Observe(selector))
        {
            string show() =>
                Show(observation.Evaluation.Fault, observation.Evaluation.Result);
            observation.PropertyChanging += (sender, e) => told.Add($"changing from {show()}");
            observation.PropertyChanged += (sender, e) => told.Add($"changed to {show()}");
            var before = Compiled(_ => compiled(), item, Show);
            Assert.AreEqual(before, show(), "before the first step");
            for (var i = 0; i < steps.Length; ++i)
            {
                told.Clear();
                Fill(item, steps[i]);
                var after = Compiled(_ => compiled(), item, Show);
                Assert.AreEqual(after, show(), $"step {i}, from {before}");
                string[] expected = after == before ? [] : [$"changing from {before}", $"changed to {after}"];
                CollectionAssert.AreEqual(expected, told, $"step {i}: told {string.Join(", ", told)}");
                before = after;
            }
        }
        Assert.AreEqual(0, item.Handlers, "a handler is left once the observation is disposed of");
    }

    /// <summary>
    /// What an empty nullable faults with is not what these rows are for, only that it faults and that the fault clears
    /// </summary>
    [TestMethod]
    [DataRow(Arrangement.Direct)]
    [DataRow(Arrangement.DirectSubscriptionOff)]
    [DataRow(Arrangement.NotObservedDirectly)]
    [DataRow(Arrangement.TwoArguments)]
    public void AFieldOfWhatANullableHoldsIsShownOnceItIsFilled(Arrangement arrangement)
    {
        static string show(Exception? fault, object? result) =>
            fault is null ? Show(fault, result) : "faulted";
        AssertAgrees(arrangement, x => x.Shape!.Value.Name, show);
        AssertAgrees(arrangement, x => x.Pair!.Value.Item2, show);
    }

    [TestMethod]
    [DataRow(Arrangement.Direct)]
    [DataRow(Arrangement.DirectSubscriptionOff)]
    [DataRow(Arrangement.NotObservedDirectly)]
    [DataRow(Arrangement.TwoArguments)]
    public void WhatReadsAFieldAfterAFaultIsShownAsCompiled(Arrangement arrangement)
    {
        AssertAgrees(arrangement, x => x.Next!.Number);
        AssertAgrees(arrangement, x => x.Next!.Number ?? 0);
        AssertAgrees(arrangement, x => x.Next!.Name ?? "none");
        AssertAgrees(arrangement, x => x.Next!.Name == null);
    }

    static string ShowQuery<TElement>(IObservableCollectionQuery<TElement> query) =>
        query.OperationFault is null ? $"[{string.Join(",", query.Select(element => element is null ? "null" : element.ToString()))}]" : "faulted";

    /// <summary>
    /// Runs a query made of a lambda over two elements through every step, yielding what it shows and what it tells of after each
    /// </summary>
    static List<string> Play<TElement>(Arrangement arrangement, bool observesElementsDirectly, Func<IObservableCollectionQuery<Item>, IObservableCollectionQuery<TElement>> observe, Func<IEnumerable<Item>, IEnumerable<TElement>> compiled)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        if (arrangement is Arrangement.DirectSubscriptionOff)
            options.UseObservationAcceleration = false;
        if (arrangement is Arrangement.NotObservedDirectly)
            options.AddExpressionValueDisposal(() => new Item().Made);
        Item[] items = [new(), new() { Next = new("m") }];
        var played = new List<string>();
        using (var source = new CollectionObserver(new ExpressionObserver(options)).ObserveReadOnlyList(new ObservableCollection<Item>(items)))
        using (var query = observe(source))
        {
            ((INotifyPropertyChanged)query).PropertyChanged += (sender, e) => played.Add($"{e.PropertyName} changed");
            ((INotifyCollectionChanged)query).CollectionChanged += (sender, e) => played.Add($"{e.Action} at {e.OldStartingIndex} and {e.NewStartingIndex}");
            for (var i = 0; i < steps.Length; ++i)
            {
                Fill(items[0], steps[i]);
                string expected;
                try
                {
                    expected = $"[{string.Join(",", compiled(items).Select(element => element is null ? "null" : element.ToString()))}]";
                }
                catch (NullReferenceException)
                {
                    expected = "faulted";
                }
                Assert.AreEqual(expected, ShowQuery(query), $"step {i}");
                played.Add(expected);
            }
        }
        Assert.AreEqual(0, items[0].Handlers + items[1].Handlers, "a handler is left once the query is disposed of");
        return played;
    }

    [TestMethod]
    [DataRow(Arrangement.Direct, false)]
    [DataRow(Arrangement.Direct, true)]
    [DataRow(Arrangement.DirectSubscriptionOff, false)]
    [DataRow(Arrangement.DirectSubscriptionOff, true)]
    [DataRow(Arrangement.NotObservedDirectly, false)]
    [DataRow(Arrangement.NotObservedDirectly, true)]
    public void AProjectionOfAFieldIsShownAndToldOfAsThatOfAPropertyIs(Arrangement arrangement, bool observesElementsDirectly) =>
        CollectionAssert.AreEqual
        (
            Play(arrangement, observesElementsDirectly, source => source.ObserveSelect(For(arrangement, x => x.Next!.NameRead)), items => items.Select(x => x.Next!.NameRead)),
            Play(arrangement, observesElementsDirectly, source => source.ObserveSelect(For(arrangement, x => x.Next!.Name)), items => items.Select(x => x.Next!.Name))
        );

    [TestMethod]
    [DataRow(Arrangement.Direct, false)]
    [DataRow(Arrangement.Direct, true)]
    [DataRow(Arrangement.DirectSubscriptionOff, false)]
    [DataRow(Arrangement.DirectSubscriptionOff, true)]
    [DataRow(Arrangement.NotObservedDirectly, false)]
    [DataRow(Arrangement.NotObservedDirectly, true)]
    public void AFilterByAFieldIsShownAndToldOfAsThatByAPropertyIs(Arrangement arrangement, bool observesElementsDirectly) =>
        CollectionAssert.AreEqual
        (
            Play(arrangement, observesElementsDirectly, source => source.ObserveWhere(For(arrangement, x => x.Next!.NameRead == null)), items => items.Where(x => x.Next!.NameRead == null)),
            Play(arrangement, observesElementsDirectly, source => source.ObserveWhere(For(arrangement, x => x.Next!.Name == null)), items => items.Where(x => x.Next!.Name == null))
        );

    [TestMethod]
    [DataRow(Arrangement.Direct, false)]
    [DataRow(Arrangement.Direct, true)]
    [DataRow(Arrangement.DirectSubscriptionOff, false)]
    [DataRow(Arrangement.DirectSubscriptionOff, true)]
    [DataRow(Arrangement.NotObservedDirectly, false)]
    [DataRow(Arrangement.NotObservedDirectly, true)]
    public void AnOrderingByAFieldIsShownAndToldOfAsThatByAPropertyIs(Arrangement arrangement, bool observesElementsDirectly) =>
        CollectionAssert.AreEqual
        (
            Play(arrangement, observesElementsDirectly, source => source.ObserveOrderBy(For<IComparable>(arrangement, x => x.Next!.NameRead!)), items => items.OrderBy(x => x.Next!.NameRead)),
            Play(arrangement, observesElementsDirectly, source => source.ObserveOrderBy(For<IComparable>(arrangement, x => x.Next!.Name!)), items => items.OrderBy(x => x.Next!.Name))
        );

    /// <summary>
    /// The contents of what a field holds are listened to from when a fault clears, and those of what it held before the fault no longer are, though the field now holds null
    /// </summary>
    [TestMethod]
    public void TheContentsOfWhatAFieldHoldsAreListenedToOnceAFaultClears()
    {
        var first = new Contents();
        var second = new Contents();
        var owner = new Owner();
        var told = 0;
        using (var observation = ExpressionObserverHelpers.Create(false).Observe(o => o.Held!.Contents, owner))
        {
            observation.PropertyChanged += (sender, e) => ++told;
            void assertListening(int toFirst, int toSecond, string when)
            {
                Assert.AreEqual((toFirst, toSecond), (first.Handlers, second.Handlers), when);
                told = 0;
                first.Raise();
                second.Raise();
                Assert.AreEqual(toFirst + toSecond, told, $"{when}: told of the contents");
            }
            Assert.IsInstanceOfType<NullReferenceException>(observation.Evaluation.Fault);
            owner.Held = new() { Contents = first };
            Assert.AreSame(first, observation.Evaluation.Result);
            assertListening(1, 0, "filled after a fault");
            owner.Held = null;
            Assert.IsInstanceOfType<NullReferenceException>(observation.Evaluation.Fault);
            owner.Held = new();
            Assert.AreEqual("null", Show(observation.Evaluation.Fault, observation.Evaluation.Result));
            assertListening(0, 0, "filled with a null after a fault");
            owner.Held = new() { Contents = first };
            owner.Held = null;
            owner.Held = new() { Contents = second };
            assertListening(0, 1, "filled with another after a fault");
            owner.Held = null;
            owner.Held = new() { Contents = second };
            assertListening(0, 1, "filled with the same after a fault");
            owner.Held = null;
        }
        Assert.AreEqual((0, 0), (first.Handlers, second.Handlers), "a handler is left once the observation is disposed of");
        Assert.AreEqual(0, owner.Handlers, "a handler is left once the observation is disposed of");
    }
}

file sealed class Holding
{
    public INotifyCollectionChanged? Contents;
}

file sealed class Owner :
    INotifyPropertyChanged
{
    Holding? held;

    public int Handlers =>
        PropertyChanged?.GetInvocationList().Length ?? 0;

    public Holding? Held
    {
        get => held;
        set
        {
            held = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Held)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
