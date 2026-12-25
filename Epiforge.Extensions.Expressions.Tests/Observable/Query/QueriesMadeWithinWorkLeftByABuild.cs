namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query the consumer's own code makes in work a build left until its thread holds nothing, as what a context does with what it is sent or a callback with what it is told, is not refused for want of stack, whereas one made by nobody but the thread itself is
/// </summary>
[TestClass]
public class QueriesMadeWithinWorkLeftByABuild
{
    sealed class Element(int value) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int value = value;

        public Action? Read { get; set; }

        public int Value
        {
            get
            {
                Read?.Invoke();
                return value;
            }
            set
            {
                this.value = value;
                handlers?.Invoke(this, new(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => handlers -= value;
        }
    }

    sealed class Sending(Action sent) :
        SynchronizationContext
    {
        public override void Send(SendOrPostCallback d, object? state)
        {
            sent();
            d(state);
        }
    }

    const int starved = 192 * 1_024;

    static readonly string[] ways = ["accelerated", "on the graph"];

    static readonly SortedDictionary<string, Func<CollectionObserver, Action, Action>> places = new(StringComparer.Ordinal)
    {
        ["a context sent a change a getter makes as a query is built"] = static (collections, make) =>
        {
            var others = new ObservableCollection<int>([1]);
            collections.ObserveReadOnlyList(others).ObserveUsingSynchronizationContext(new Sending(make));
            var element = new Element(1);
            element.Read = () =>
            {
                element.Read = null;
                others.Add(2);
            };
            var root = collections.ObserveReadOnlyList(new ObservableCollection<Element>([element]));
            return () => root.ObserveSelect(each => each.Value);
        },
        ["a callback told of a change a getter makes as a query is built"] = static (collections, make) =>
        {
            var others = new ObservableCollection<int>([1]);
            collections.ObserveReadOnlyList(others).ObserveUsingSynchronizationCallback(new object(), (_, _, act, _) =>
            {
                make();
                act();
            });
            var element = new Element(1);
            element.Read = () =>
            {
                element.Read = null;
                others.Add(2);
            };
            var root = collections.ObserveReadOnlyList(new ObservableCollection<Element>([element]));
            return () => root.ObserveWhere(each => each.Value > 0);
        }
    };

    static IEnumerable<object[]> Rows =>
        from place in places.Keys
        from way in ways
        select new object[] { place, way };

    static Expression<Func<T, int>> Sum<T>(Func<ParameterExpression, Expression> read, int additions)
    {
        var parameter = Expression.Parameter(typeof(T));
        var body = read(parameter);
        for (var i = 0; i < additions; ++i)
            body = Expression.Add(body, read(parameter));
        return Expression.Lambda<Func<T, int>>(body, parameter);
    }

    static Exception? OnAThread(int stack, Action act)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                act();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }, stack);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(1)), "the thread never ended");
        return thrown;
    }

    /// <summary>
    /// Yields how many additions a lambda needs before a thread with a very small stack is refused it, which the size of the runtime's own frames decides, or <c>null</c> where it is refused none
    /// </summary>
    static int? RefusedAt(int step, Action<int> make)
    {
        for (var additions = 30; additions <= 8_000; additions += Math.Max(step, additions / 20))
            if (OnAThread(starved, () => make(additions)) is { } thrown)
                return thrown is InsufficientExecutionStackException ? additions : throw thrown;
        return null;
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AQueryMadeThereIsNotRefused(string place, string way)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions
        {
            UseObservationAcceleration = way == "accelerated"
        });
        var collections = new CollectionObserver(observer);
        var reported = new ConcurrentQueue<Exception>();
        void hear(object? sender, ObserverUnhandledExceptionEventArgs e)
        {
            reported.Enqueue(e.Exception);
            e.Handled = true;
        }
        collections.UnhandledException += hear;
        observer.UnhandledException += hear;
        int make(int additions)
        {
            using var elements = collections.ObserveReadOnlyList(new ObservableCollection<Element>([new(2)]));
            using var query = elements.ObserveSelect(Sum<Element>(element => Expression.Property(element, nameof(Element.Value)), additions));
            return query[0];
        }
        var refused = RefusedAt(20, additions => make(additions));
        Assert.IsNotNull(refused, "the thread itself was refused nothing, so the row tries nothing");
        var isMaking = false;
        var became = new ConcurrentQueue<string>();
        var act = places[place](collections, () =>
        {
            if (!isMaking)
                return;
            isMaking = false;
            try
            {
                became.Enqueue($"{make(refused.Value)}");
            }
            catch (Exception ex)
            {
                became.Enqueue(ex.GetType().Name);
            }
        });
        isMaking = true;
        Assert.IsNull(OnAThread(starved, act));
        Assert.AreEqual($"{2 * (refused + 1)}", string.Join(", ", became));
        Assert.AreEqual(0, reported.Count, string.Join(Environment.NewLine, reported));
    }
}
