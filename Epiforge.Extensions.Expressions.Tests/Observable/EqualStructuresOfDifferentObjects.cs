namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Structures of one type which are equal by their own equality and announce the changes of different objects are each heard, while copies of one structure share one handler
/// </summary>
[TestClass]
public class EqualStructuresOfDifferentObjects
{
    /// <summary>
    /// What a structure announces the changes of, which counts the handlers it was given and can refuse one
    /// </summary>
    public sealed class Publisher
    {
        PropertyChangedEventHandler? handlers;

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public ObservableRangeCollection<int> Items { get; } = [];

        public bool Refuses { get; set; }

        public int Value { get; private set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Refuses)
                    throw new InvalidOperationException("the handler is refused");
                handlers += value;
            }
            remove => handlers -= value;
        }

        public void Set(int value)
        {
            Value = value;
            handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    }

    /// <summary>
    /// A structure equal to another with its identifier, whatever it announces the changes of
    /// </summary>
    public readonly struct View(int id, Publisher publisher) :
        INotifyPropertyChanged,
        IEquatable<View>
    {
        readonly int id = id;
        readonly Publisher publisher = publisher;

        public int Value =>
            publisher.Value;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => publisher.PropertyChanged += value;
            remove => publisher.PropertyChanged -= value;
        }

        public bool Equals(View other) =>
            id == other.id;

        public override bool Equals(object? obj) =>
            obj is View other && Equals(other);

        public override int GetHashCode() =>
            id;
    }

    /// <summary>
    /// A structure which is a collection, equal to another with its identifier, whatever it announces the changes of
    /// </summary>
    public readonly struct Listing(int id, Publisher publisher) :
        INotifyCollectionChanged,
        IEquatable<Listing>
    {
        readonly int id = id;
        readonly Publisher publisher = publisher;

        public int this[int index] =>
            index < publisher.Items.Count ? publisher.Items[index] : 0;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => publisher.Items.CollectionChanged += value;
            remove => publisher.Items.CollectionChanged -= value;
        }

        public bool Equals(Listing other) =>
            id == other.id;

        public override bool Equals(object? obj) =>
            obj is Listing other && Equals(other);

        public override int GetHashCode() =>
            id;
    }

    static ExpressionObserver Observer(string route) =>
        new(new ExpressionObserverOptions { ObservesElementsDirectly = route is "query, elements directly", UseObservationAcceleration = route is not "graph" });

    static void Watch<TArgument, TResult>(string route, Expression<Func<TArgument, TResult>> lambda, IReadOnlyList<TArgument> arguments, Action<Func<int, TResult?>> play)
    {
        var observer = Observer(route);
        if (route is "default" or "graph")
        {
            var observations = arguments.Select(argument => observer.Observe(lambda, argument)).ToList();
            try
            {
                play(index => observations[index].Evaluation.Result);
            }
            finally
            {
                foreach (var observation in observations)
                    observation.Dispose();
            }
            return;
        }
        using var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<TArgument>(arguments));
        using var query = source.ObserveSelect(lambda);
        play(index => query[index]);
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("query")]
    [DataRow("query, elements directly")]
    public void EachIsHeardThroughTheObjectItHolds(string route)
    {
        var first = new Publisher();
        var second = new Publisher();
        Watch(route, view => view.Value, [new View(7, first), new View(7, second)], shown =>
        {
            second.Set(42);
            Assert.AreEqual((0, 42), (shown(0), shown(1)));
            first.Set(3);
            Assert.AreEqual((3, 42), (shown(0), shown(1)));
        });
        Assert.AreEqual((0, 0), (first.Handlers, second.Handlers), "a handler was left behind");
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("query")]
    [DataRow("query, elements directly")]
    public void EachCollectionIsHeardThroughTheObjectItHolds(string route)
    {
        var first = new Publisher();
        var second = new Publisher();
        Watch(route, listing => listing[0], [new Listing(7, first), new Listing(7, second)], shown =>
        {
            second.Items.Add(42);
            Assert.AreEqual((0, 42), (shown(0), shown(1)));
            first.Items.Add(3);
            Assert.AreEqual((3, 42), (shown(0), shown(1)));
        });
    }

    [TestMethod]
    [DataRow("default", 0)]
    [DataRow("default", 1)]
    [DataRow("graph", 0)]
    [DataRow("graph", 1)]
    public void LettingGoOfOneLeavesTheOtherHeard(string route, int released)
    {
        var publishers = new[] { new Publisher(), new Publisher() };
        var observer = Observer(route);
        var observations = publishers.Select(publisher => observer.Observe((View view) => view.Value, new View(7, publisher))).ToList();
        Assert.AreEqual((1, 1), (publishers[0].Handlers, publishers[1].Handlers));
        observations[released].Dispose();
        Assert.AreEqual((0, 1), (publishers[released].Handlers, publishers[1 - released].Handlers), "the handler taken off was not the one of the structure let go of");
        publishers[1 - released].Set(5);
        Assert.AreEqual(5, observations[1 - released].Evaluation.Result);
        observations[1 - released].Dispose();
        Assert.AreEqual((0, 0), (publishers[0].Handlers, publishers[1].Handlers), "a handler was left behind");
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("query")]
    [DataRow("query, elements directly")]
    public void CopiesShareOneHandler(string route)
    {
        var publisher = new Publisher();
        Watch(route, view => view.Value, [new View(7, publisher), new View(7, publisher)], shown =>
        {
            Assert.AreEqual(1, publisher.Handlers);
            publisher.Set(42);
            Assert.AreEqual((42, 42), (shown(0), shown(1)));
        });
        Assert.AreEqual(0, publisher.Handlers, "a handler was left behind");
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    public void ARefusalOfOneIsNotTakenForARefusalOfTheOther(string route)
    {
        var first = new Publisher { Refuses = true };
        var second = new Publisher();
        var observer = Observer(route);
        var reports = 0;
        observer.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        Expression<Func<View, int>> lambda = view => view.Value;
        using (var refused = observer.Observe(lambda, new View(7, first)))
        using (var heard = observer.Observe(lambda, new View(7, second)))
        {
            Assert.AreEqual(1, reports);
            Assert.AreEqual((0, 1), (first.Handlers, second.Handlers));
            second.Set(42);
            Assert.AreEqual(42, heard.Evaluation.Result);
            first.Refuses = false;
            first.Set(3);
            using var copy = observer.Observe((View view) => view.Value + 1, new View(7, first));
            Assert.AreEqual((1, 1), (first.Handlers, second.Handlers), "a copy of the structure refused did not add its handler");
            Assert.AreEqual((3, 42, 4), (refused.Evaluation.Result, heard.Evaluation.Result, copy.Evaluation.Result));
            first.Set(4);
            Assert.AreEqual((4, 42, 5), (refused.Evaluation.Result, heard.Evaluation.Result, copy.Evaluation.Result));
        }
        Assert.AreEqual((0, 0), (first.Handlers, second.Handlers), "a handler was left behind");
    }
}
