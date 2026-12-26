namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A value which an expression lets go of within one change is never what is shown once the change is over, though the value which came after it is equal to it, and nothing goes on being marked as let go of once it is disposed of
/// </summary>
[TestClass]
[DoNotParallelize]
public class EqualValuesReplacedWithinOneChange
{
    /// <summary>
    /// An object announcing each change of its value
    /// </summary>
    public sealed class Model :
        INotifyPropertyChanged
    {
        int current;

        public int Value
        {
            get => Volatile.Read(ref current);
            set
            {
                Volatile.Write(ref current, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A disposable equal to another of its number, which counts how many times it was disposed of
    /// </summary>
    public sealed class Bucket :
        IDisposable,
        IEquatable<Bucket>
    {
        public Bucket(int number)
        {
            if (number < 0)
                throw new ArgumentOutOfRangeException(nameof(number));
            Number = number;
            Made.Enqueue(this);
        }

        int disposed;

        public int Disposed =>
            Volatile.Read(ref disposed);

        public static ConcurrentQueue<Bucket> Made { get; private set; } = new();

        public int Number { get; }

        public void Dispose() =>
            Interlocked.Increment(ref disposed);

        public bool Equals(Bucket? other) =>
            other is not null && Number == other.Number;

        public override bool Equals(object? obj) =>
            Equals(obj as Bucket);

        public override int GetHashCode() =>
            Number;

        public static void Forget() =>
            Made = new();
    }

    /// <summary>
    /// A disposable whose being disposed of is part of its equality
    /// </summary>
    public sealed record Ticket(int Number) :
        IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() =>
            Disposed = true;
    }

    static readonly FieldInfo retiringCountField = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.DirectRemake")!.GetField("retiringCount", BindingFlags.Static | BindingFlags.NonPublic)!;

    static int Retiring =>
        (int)retiringCountField.GetValue(null)!;

    static ExpressionObserver Observer(string route) =>
        new(new ExpressionObserverOptions { ObservesElementsDirectly = route is "query, elements directly", UseObservationAcceleration = route is not "graph" });

    static void Watch<TResult>(string route, Expression<Func<Model, TResult>> lambda, Model model, Action<Func<(Exception? Fault, TResult? Result)>> play)
    {
        var observer = Observer(route);
        if (route is "default" or "graph")
        {
            using var observation = observer.Observe(lambda, model);
            play(() => observation.Evaluation);
            return;
        }
        using var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<Model>([model]));
        using var query = source.ObserveSelect(lambda);
        play(() => (query.OperationFault, query[0]));
    }

    static void AssertShowsWhatIsNotDisposedOf(string route, Expression<Func<Model, Bucket>> lambda, params int[] values)
    {
        Bucket.Forget();
        var retiring = Retiring;
        var model = new Model { Value = 10 };
        Watch(route, lambda, model, shown =>
        {
            foreach (var value in values)
            {
                model.Value = value;
                Assert.IsNull(shown().Fault);
                Assert.AreEqual(10, shown().Result!.Number);
                Assert.AreEqual(0, shown().Result!.Disposed, $"the value shown after {value} is disposed of");
                Assert.AreEqual(retiring, Retiring, $"a value is still marked as let go of after {value}");
                Assert.IsTrue(Bucket.Made.All(made => made.Disposed == (ReferenceEquals(made, shown().Result) ? 0 : 1)), $"a value not shown after {value} was not disposed of once");
            }
        });
        Assert.IsTrue(Bucket.Made.Count > values.Length + 1, "no value was replaced twice within one change, so this row does not try what it is for");
        Assert.IsTrue(Bucket.Made.All(made => made.Disposed == 1), "a value was not disposed of once");
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("query")]
    [DataRow("query, elements directly")]
    public void AValueEqualToTheOneShownBeforeIsShownInItsPlace(string route) =>
        AssertShowsWhatIsNotDisposedOf(route, model => new Bucket(model.Value - model.Value % 10), 11, 12, 19, 13);

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("query")]
    [DataRow("query, elements directly")]
    public void AValueEqualToTheOneShownBeforeIsShownInItsPlacePastAFault(string route) =>
        AssertShowsWhatIsNotDisposedOf(route, model => new Bucket(model.Value + (10 - model.Value)), 1, 30, 2);

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("query")]
    [DataRow("query, elements directly")]
    public void AValueABranchPassesOnIsShownInItsPlace(string route) =>
        AssertShowsWhatIsNotDisposedOf(route, model => model.Value > 0 ? new Bucket(model.Value - model.Value % 10) : null!, 11, 12, 19);

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    [DataRow("query")]
    [DataRow("query, elements directly")]
    public void AValueWhoseEqualityTellsThatItIsDisposedOfIsShownInItsPlace(string route)
    {
        var retiring = Retiring;
        var model = new Model();
        Watch(route, x => new Ticket(x.Value + (10 - x.Value)), model, shown =>
        {
            for (var value = 1; value < 4; ++value)
            {
                model.Value = value;
                Assert.IsNull(shown().Fault);
                Assert.AreEqual(10, shown().Result!.Number);
                Assert.IsFalse(shown().Result!.Disposed, "the value shown is disposed of");
            }
        });
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
    }

    [TestMethod]
    [DataRow("default")]
    [DataRow("graph")]
    public void WhatAHandlerThrowsLeavesNothingMarked(string route)
    {
        Bucket.Forget();
        var retiring = Retiring;
        var model = new Model { Value = 10 };
        var observer = Observer(route);
        var reports = 0;
        observer.UnhandledException += (_, e) =>
        {
            ++reports;
            e.Handled = true;
        };
        using (var observation = observer.Observe((Model x) => new Bucket(x.Value - x.Value % 10), model))
        {
            observation.PropertyChanged += (_, _) => throw new InvalidOperationException("the handler throws");
            model.Value = 11;
            Assert.AreEqual(0, observation.Evaluation.Result!.Disposed, "the value shown is disposed of");
            Assert.AreEqual(1, reports);
            Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
        }
        Assert.IsTrue(Bucket.Made.All(made => made.Disposed == 1), "a value was not disposed of once");
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
    }

    /// <summary>
    /// What throws in one of the ways a value can as the library compares it, hashes it or disposes of it, once it has counted that it was disposed of
    /// </summary>
    public abstract class Throwing
    {
        protected Throwing(int number, string member)
        {
            Member = member;
            Number = number;
            Made.Enqueue(this);
        }

        int disposed;

        public int Disposed =>
            Volatile.Read(ref disposed);

        public static ConcurrentQueue<Throwing> Made { get; private set; } = new();

        protected string Member { get; }

        public int Number { get; }

        protected void CountDisposal()
        {
            Interlocked.Increment(ref disposed);
            ThrowWhere(nameof(IDisposable.Dispose));
        }

        public override bool Equals(object? obj)
        {
            ThrowWhere(nameof(Equals));
            return obj is Throwing other && other.Number == Number;
        }

        public override int GetHashCode()
        {
            ThrowWhere(nameof(GetHashCode));
            return Number;
        }

        public static void Forget() =>
            Made = new();

        void ThrowWhere(string member)
        {
            if (Member == member)
                throw new InvalidOperationException($"{member} throws");
        }
    }

    public sealed class ThrowingAtOnce(int number, string member) :
        Throwing(number, member),
        IDisposable
    {
        public void Dispose() =>
            CountDisposal();
    }

    public sealed class ThrowingLater(int number, string member) :
        Throwing(number, member),
        IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            CountDisposal();
            return default;
        }
    }

    [TestMethod, Timeout(60000)]
    [DataRow("default", "Dispose", false, false)]
    [DataRow("default", "Dispose", false, true)]
    [DataRow("default", "Dispose", true, false)]
    [DataRow("default", "Equals", false, false)]
    [DataRow("default", "GetHashCode", false, false)]
    [DataRow("graph", "Dispose", false, false)]
    [DataRow("graph", "Dispose", false, true)]
    [DataRow("graph", "Dispose", true, false)]
    [DataRow("graph", "Equals", false, false)]
    [DataRow("graph", "GetHashCode", false, false)]
    [DataRow("query", "Dispose", false, false)]
    [DataRow("query", "Dispose", false, true)]
    [DataRow("query", "Dispose", true, false)]
    [DataRow("query", "Equals", false, false)]
    [DataRow("query", "GetHashCode", false, false)]
    [DataRow("query, elements directly", "Dispose", false, false)]
    [DataRow("query, elements directly", "Dispose", false, true)]
    [DataRow("query, elements directly", "Dispose", true, false)]
    [DataRow("query, elements directly", "Equals", false, false)]
    [DataRow("query, elements directly", "GetHashCode", false, false)]
    public void AValueWhichThrowsIsDisposedOfOnceAndLeftUnmarked(string route, string member, bool isAsynchronous, bool reportHandlerThrows)
    {
        Throwing.Forget();
        using var expected = UnhandledReports.Expect(_ => reportHandlerThrows);
        var retiring = Retiring;
        var model = new Model { Value = 10 };
        var observer = new ExpressionObserver(new ExpressionObserverOptions { BlockOnAsyncDisposal = true, ObservesElementsDirectly = route is "query, elements directly", UseObservationAcceleration = route is not "graph" });
        var collectionObserver = new CollectionObserver(observer);
        void Handle(ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            if (reportHandlerThrows)
                throw new InvalidOperationException("the handler of the report throws");
        }
        observer.UnhandledException += (_, e) => Handle(e);
        collectionObserver.UnhandledException += (_, e) => Handle(e);
        Expression<Func<Model, Throwing>> lambda = isAsynchronous ? x => new ThrowingLater(x.Value - x.Value % 10, member) : x => new ThrowingAtOnce(x.Value - x.Value % 10, member);
        using (var source = collectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<Model>([model])))
        using (route is "default" or "graph" ? observer.Observe(lambda, model) : (IDisposable)source.ObserveSelect(lambda))
            foreach (var value in new[] { 11, 12, 25, 26 })
            {
                try
                {
                    model.Value = value;
                }
                catch (InvalidOperationException)
                {
                }
                Assert.AreEqual(retiring, Retiring, $"a value is still marked as let go of after {value}");
            }
        Assert.IsTrue(Throwing.Made.Count > 5, "no value was replaced twice within one change, so this row does not try what it is for");
        Assert.AreEqual("", string.Join(", ", Throwing.Made.Where(made => made.Disposed != 1).Select(made => $"{made.Number} disposed of {made.Disposed} times")));
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
    }

    [TestMethod, Timeout(60000)]
    [DataRow("default")]
    [DataRow("graph")]
    public async Task ChangesOnSeveralThreadsLeaveNothingMarkedAndShowNothingDisposedOf(string route)
    {
        Bucket.Forget();
        var retiring = Retiring;
        var models = Enumerable.Range(0, 4).Select(_ => new Model { Value = 10 }).ToList();
        var observer = Observer(route);
        var observations = models.Select(model => observer.Observe((Model x) => new Bucket(x.Value - x.Value % 10), model)).ToList();
        await Task.WhenAll(models.Select(model => Task.Run(() =>
        {
            for (var i = 0; i < 2000; ++i)
                model.Value = 10 + i % 10;
        }))).ConfigureAwait(false);
        foreach (var observation in observations)
            Assert.AreEqual((10, 0), (observation.Evaluation.Result!.Number, observation.Evaluation.Result!.Disposed));
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
        foreach (var observation in observations)
            observation.Dispose();
        Assert.IsTrue(Bucket.Made.All(made => made.Disposed == 1), "a value was not disposed of once");
        Assert.AreEqual(retiring, Retiring, "a value is still marked as let go of");
    }
}
