namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A delegate held by a property and invoked in a lambda, which shows a fault while the property holds none, as calling its Invoke method does and as the lambda compiled throws
/// </summary>
[TestClass]
public class InvocationsOfNullDelegates
{
    public sealed class Holder<TResult> :
        INotifyPropertyChanged
    {
        Func<int, TResult>? function;
        bool isUnreadable;

        public Func<int, TResult>? Function
        {
            get => isUnreadable ? throw new InvalidOperationException("the delegate cannot be read") : function;
            set
            {
                function = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Function)));
            }
        }

        public bool IsUnreadable
        {
            get => isUnreadable;
            set
            {
                isUnreadable = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Function)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Lease(int rank) :
        IDisposable
    {
        public int Disposals { get; private set; }

        public int Rank { get; } = rank;

        public void Dispose() =>
            ++Disposals;
    }

    public readonly record struct Point(int X, int Y);

    public sealed class Reading :
        INotifyPropertyChanged
    {
        int argument;
        Func<int, int>? function;

        public int Argument
        {
            get => argument < 0 ? throw new InvalidOperationException("the argument cannot be read") : argument;
            set
            {
                argument = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Argument)));
            }
        }

        public Func<int, int>? Function
        {
            get => function;
            set
            {
                function = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Function)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly List<Lease> leases = [];

    static ExpressionObserver Observer(string setting) =>
        ExpressionObserverHelpers.Create(setting switch
        {
#pragma warning disable CS0618 // Type or member is obsolete
            "without direct subscription" => new() { UseDirectSubscription = false },
#pragma warning restore CS0618 // Type or member is obsolete
            "without acceleration" => new() { UseObservationAcceleration = false },
            "elements directly" => new() { ObservesElementsDirectly = true },
            _ => new()
        });

    static Lease Leased(int rank)
    {
        var lease = new Lease(rank);
        leases.Add(lease);
        return lease;
    }

    static string Due<TResult>(Holder<TResult> holder)
    {
        try
        {
            return Shown(null, holder.Function!(3));
        }
        catch (Exception ex)
        {
            return Shown(ex, default(TResult));
        }
    }

    static string Shown(Exception? fault, object? result) =>
        fault is not null ? fault.GetType().Name : result is null ? "null" : result.ToString()!;

    static (IDisposable Observation, Func<string> Shown) Observe<TResult>(ExpressionObserver observer, string form, Holder<TResult> holder, List<string> told)
    {
        switch (form)
        {
            case "no argument":
                var ofNone = observer.Observe(() => holder.Function!(3));
                ofNone.PropertyChanged += (sender, e) => told.Add(Shown(ofNone.Evaluation.Fault, ofNone.Evaluation.Result));
                return (ofNone, () => Shown(ofNone.Evaluation.Fault, ofNone.Evaluation.Result));
            case "one argument":
                var ofOne = observer.Observe(x => x.Function!(3), holder);
                ofOne.PropertyChanged += (sender, e) => told.Add(Shown(ofOne.Evaluation.Fault, ofOne.Evaluation.Result));
                return (ofOne, () => Shown(ofOne.Evaluation.Fault, ofOne.Evaluation.Result));
            case "two arguments":
                var ofTwo = observer.Observe((x, argument) => x.Function!(argument), holder, 3);
                ofTwo.PropertyChanged += (sender, e) => told.Add(Shown(ofTwo.Evaluation.Fault, ofTwo.Evaluation.Result));
                return (ofTwo, () => Shown(ofTwo.Evaluation.Fault, ofTwo.Evaluation.Result));
            default:
                var collectionObserver = new CollectionObserver(observer);
                collectionObserver.UnhandledException += (sender, e) =>
                {
                    told.Add($"a report of {e.Exception.GetType().Name}");
                    e.Handled = true;
                };
                var source = collectionObserver.ObserveReadOnlyList(new ObservableCollection<Holder<TResult>> { holder });
                var query = source.ObserveSelect(x => x.Function!(3));
                string shownByTheQuery() => Shown(query.OperationFault is { } operationFault ? operationFault is AggregateException aggregate ? aggregate.InnerExceptions[0].InnerException : operationFault.InnerException : null, query[0]);
                ((INotifyCollectionChanged)query).CollectionChanged += (sender, e) => told.Add(shownByTheQuery());
                return (query, shownByTheQuery);
        }
    }

    static (IDisposable Observation, Func<string> Shown) ObserveReading(ExpressionObserver observer, string form, Reading reading, bool caught, List<string> told)
    {
        var x = Expression.Parameter(typeof(Reading), "x");
        var y = Expression.Parameter(typeof(Reading), "y");
        Expression BodyOver(Expression holdingFunction, Expression holdingArgument)
        {
            var function = Expression.Property(holdingFunction, nameof(Reading.Function));
            var argument = Expression.Property(holdingArgument, nameof(Reading.Argument));
            var body = Expression.Invoke(function, argument);
            return caught ? Expression.TryCatch(body, Expression.Catch(typeof(NullReferenceException), Expression.Constant(-1)), Expression.Catch(typeof(InvalidOperationException), Expression.Constant(-2))) : body;
        }
        switch (form)
        {
            case "no argument":
                var ofNone = observer.ObserveWithoutOptimization(Expression.Lambda<Func<int>>(BodyOver(Expression.Constant(reading), Expression.Constant(reading))));
                ofNone.PropertyChanged += (sender, e) => told.Add(Shown(ofNone.Evaluation.Fault, ofNone.Evaluation.Result));
                return (ofNone, () => Shown(ofNone.Evaluation.Fault, ofNone.Evaluation.Result));
            case "one argument":
                var ofOne = observer.Observe(Expression.Lambda<Func<Reading, int>>(BodyOver(x, x), x), reading);
                ofOne.PropertyChanged += (sender, e) => told.Add(Shown(ofOne.Evaluation.Fault, ofOne.Evaluation.Result));
                return (ofOne, () => Shown(ofOne.Evaluation.Fault, ofOne.Evaluation.Result));
            case "two arguments":
                var ofTwo = observer.Observe(Expression.Lambda<Func<Reading, Reading, int>>(BodyOver(x, y), x, y), reading, reading);
                ofTwo.PropertyChanged += (sender, e) => told.Add(Shown(ofTwo.Evaluation.Fault, ofTwo.Evaluation.Result));
                return (ofTwo, () => Shown(ofTwo.Evaluation.Fault, ofTwo.Evaluation.Result));
            default:
                var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableCollection<Reading> { reading });
                var query = source.ObserveSelect(Expression.Lambda<Func<Reading, int>>(BodyOver(x, x), x));
                string shownByTheQuery() => Shown(query.OperationFault is { } operationFault ? operationFault is AggregateException aggregate ? aggregate.InnerExceptions[0].InnerException : operationFault.InnerException : null, query[0]);
                ((INotifyCollectionChanged)query).CollectionChanged += (sender, e) => told.Add(shownByTheQuery());
                return (query, shownByTheQuery);
        }
    }

    static void Play<TResult>(string setting, string form, bool heldAtFirst, Func<int, TResult> first, Func<int, TResult> second)
    {
        var observer = Observer(setting);
        var told = new List<string>();
        observer.UnhandledException += (sender, e) =>
        {
            told.Add($"a report of {e.Exception.GetType().Name}");
            e.Handled = true;
        };
        var holder = new Holder<TResult> { Function = heldAtFirst ? first : null };
        var (observation, shown) = Observe(observer, form, holder, told);
        using (observation)
        {
            Assert.AreEqual(Due(holder), shown(), "at first");
            Func<int, TResult>?[] changes = [null, first, second, null, second, first];
            for (var i = heldAtFirst ? 0 : 1; i < changes.Length; ++i)
            {
                told.Clear();
                holder.Function = changes[i];
                Assert.AreEqual(Due(holder), shown(), $"after change {i}");
                Assert.AreEqual(Due(holder), string.Join(", ", told), $"what consumers were told of change {i}");
            }
        }
        if (form != "query")
            Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    public static IEnumerable<object[]> Observations =>
        from setting in new[] { "default", "without direct subscription", "without acceleration", "elements directly" }
        from form in new[] { "no argument", "one argument", "two arguments", "query" }
        select new object[] { setting, form };

    public static IEnumerable<object[]> Plays =>
        from observation in Observations
        from result in new[] { "string", "object", "number", "nullable number", "structure" }
        from heldAtFirst in new[] { true, false }
        select new object[] { observation[0], observation[1], result, heldAtFirst };

    public static IEnumerable<object[]> ReadingsOfArguments =>
        from observation in Observations
        from caught in new[] { false, true }
        select new object[] { observation[0], observation[1], caught };

    [TestMethod]
    [DynamicData(nameof(Plays))]
    public void ShowsWhatTheLambdaCompiledDoes(string setting, string form, string result, bool heldAtFirst)
    {
        switch (result)
        {
            case "string":
                Play(setting, form, heldAtFirst, i => $"first {i}", i => $"second {i}");
                break;
            case "object":
                Play(setting, form, heldAtFirst, i => new Version(1, i), i => new Version(2, i));
                break;
            case "number":
                Play(setting, form, heldAtFirst, i => i * 2, i => i * 3);
                break;
            case "nullable number":
                Play<int?>(setting, form, heldAtFirst, i => i * 2, i => i * 3);
                break;
            default:
                Play(setting, form, heldAtFirst, i => new Point(i, 1), i => new Point(i, 2));
                break;
        }
    }

    [TestMethod]
    [DynamicData(nameof(ReadingsOfArguments))]
    public void EvaluatesTheArgumentBeforeItFindsNoDelegate(string setting, string form, bool caught)
    {
        static string due(Reading reading, bool caught)
        {
            try
            {
                return Shown(null, reading.Function!(reading.Argument));
            }
            catch (Exception ex)
            {
                return caught ? ex is NullReferenceException ? "-1" : "-2" : ex.GetType().Name;
            }
        }
        foreach (var argumentAtFirst in new[] { -1, 1 })
        {
            var observer = Observer(setting);
            var reading = new Reading { Argument = argumentAtFirst };
            var told = new List<string>();
            var (observation, shown) = ObserveReading(observer, form, reading, caught, told);
            using (observation)
            {
                var dueBefore = due(reading, caught);
                Assert.AreEqual(dueBefore, shown(), $"at first, over {argumentAtFirst}");
                Action[] changes =
                [
                    () => reading.Argument = 2,
                    () => reading.Argument = -1,
                    () => reading.Argument = -2,
                    () => reading.Function = i => i * 2,
                    () => reading.Argument = 3,
                    () => reading.Function = null,
                    () => reading.Argument = 4,
                    () => reading.Argument = -1,
                    () => reading.Argument = 5,
                    () => reading.Function = i => i * 3
                ];
                for (var i = 0; i < changes.Length; ++i)
                {
                    told.Clear();
                    changes[i]();
                    var dueNow = due(reading, caught);
                    Assert.AreEqual(dueNow, shown(), $"after change {i}, over {argumentAtFirst}");
                    if (dueNow != dueBefore && form != "query" || told.Count > 0)
                        Assert.AreEqual(dueNow, string.Join(", ", told), $"what consumers were told of change {i}, over {argumentAtFirst}");
                    dueBefore = dueNow;
                }
            }
            if (form != "query")
                Assert.AreEqual(0, observer.CachedObservableExpressions);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Observations))]
    public void FollowsOneDelegateReplacedByAnother(string setting, string form)
    {
        leases.Clear();
        var observer = Observer(setting);
        var holder = new Holder<Lease> { Function = Leased };
        var told = new List<string>();
        var (observation, _) = Observe(observer, form, holder, told);
        using (observation)
        {
            holder.Function = i => Leased(i + 1);
            CollectionAssert.AreEqual(new[] { 3, 4 }, leases.Select(lease => lease.Rank).ToArray());
            Assert.AreEqual(1, leases[0].Disposals);
            Assert.AreEqual(1, told.Count);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Observations))]
    public void ShowsTheFaultOfReadingTheDelegate(string setting, string form)
    {
        var observer = Observer(setting);
        var holder = new Holder<string> { Function = i => $"first {i}" };
        var told = new List<string>();
        var (observation, shown) = Observe(observer, form, holder, told);
        using (observation)
        {
            Assert.AreEqual("first 3", shown());
            holder.IsUnreadable = true;
            Assert.AreEqual(nameof(InvalidOperationException), shown());
            holder.IsUnreadable = false;
            Assert.AreEqual("first 3", shown());
        }
        Assert.AreEqual($"{nameof(InvalidOperationException)}, first 3", string.Join(", ", told));
    }

    [TestMethod]
    [DynamicData(nameof(Observations))]
    public void DisposesOnceOfWhatADelegateGave(string setting, string form)
    {
        leases.Clear();
        var observer = Observer(setting);
        var holder = new Holder<Lease> { Function = Leased };
        var (observation, shown) = Observe(observer, form, holder, []);
        using (observation)
        {
            CollectionAssert.AreEqual(new[] { 0 }, leases.Select(lease => lease.Disposals).ToArray(), "at first");
            holder.Function = null;
            CollectionAssert.AreEqual(new[] { 1 }, leases.Select(lease => lease.Disposals).ToArray(), "once there is no delegate");
            Assert.AreEqual(nameof(NullReferenceException), shown());
            holder.Function = Leased;
            CollectionAssert.AreEqual(new[] { 1, 0 }, leases.Select(lease => lease.Disposals).ToArray(), "once there is a delegate again");
            holder.Function = i => Leased(i + 1);
            CollectionAssert.AreEqual(new[] { 1, 1, 0 }, leases.Select(lease => lease.Disposals).ToArray(), "once another delegate replaced it");
        }
    }
}
