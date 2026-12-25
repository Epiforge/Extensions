namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A logger which throws while an observation writes to it, which a consumer met when a logger formatted a list another thread was changing
/// </summary>
[TestClass]
public class TraceFailures
{
    sealed class ThrowingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            throw new InvalidOperationException("the logger failed");
    }

    /// <summary>
    /// What an observation evaluates to does not depend on whether its trace could be written
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALoggerWhichThrowsDoesNotFaultTheObservation(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription, new ExpressionObserverOptions { Logger = new ThrowingLogger() });
        var person = new TestPerson("Ben");
        using var observation = observer.Observe(p => p.Name!.Length, person);
        Assert.IsNull(observation.Evaluation.Fault, "the logger's failure became the observation's fault");
        Assert.AreEqual(3, observation.Evaluation.Result);
        person.Name = "Bridget";
        Assert.IsNull(observation.Evaluation.Fault, "the logger's failure became the observation's fault after a change");
        Assert.AreEqual(7, observation.Evaluation.Result);
    }

    /// <summary>
    /// A logger which writes everything it is given as a logger does, by formatting it
    /// </summary>
    sealed class FormattingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _ = formatter(state, exception);
    }

    /// <summary>
    /// What cannot say what it is
    /// </summary>
    public sealed class Nameless :
        INotifyPropertyChanged
    {
        int number = 2;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Number
        {
            get => number;
            set
            {
                number = value;
                PropertyChanged?.Invoke(this, new(nameof(Number)));
            }
        }

        public string Text =>
            "abc";

        public override string ToString() =>
            throw new InvalidOperationException("this has no name");
    }

    /// <summary>
    /// An optimizer which leaves of a block only what it yields
    /// </summary>
    sealed class Unwrapper :
        ExpressionVisitor
    {
        protected override Expression VisitBlock(BlockExpression node) =>
            Visit(node.Expressions[^1]);
    }

    public static IEnumerable<object?[]> Watched =>
        from kind in new[] { "an invocation beside a read", "an invocation alone", "a nameless constant", "nameless elements", "a part shared which cannot be named", "an optimized invocation", "a value which cannot be named", "what only an optimizer made observable", "elements which have to be observed one by one" }
        from way in new[] { "filter", "projection", "ordering", "grouping", "alone" }
        from observesElementsDirectly in new[] { false, true }
        from isAccelerated in new[] { false, true }
        select new object?[] { kind, way, observesElementsDirectly, isAccelerated };

    static string Seen(string kind, string way, bool observesElementsDirectly, bool isAccelerated, Microsoft.Extensions.Logging.ILogger? logger)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { Logger = logger, Optimizer = kind == "what only an optimizer made observable" ? new Unwrapper().Visit : null, ObservesElementsDirectly = observesElementsDirectly, UseObservationAcceleration = isAccelerated });
        var captured = new Nameless();
        var elements = new ObservableCollection<Nameless> { new() { Number = 5 }, new() { Number = 3 } };
        var element = Expression.Parameter(typeof(Nameless));
        var variable = Expression.Parameter(typeof(int));
        Expression Number(object of) =>
            Expression.Property(of as Expression ?? Expression.Constant(of), nameof(Nameless.Number));
        Expression Twice(Expression argument) =>
            Expression.Invoke(Expression.Lambda(Expression.Add(variable, variable), variable), argument);
        Expression body = kind switch
        {
            "an invocation beside a read" => Expression.Add(Twice(Number(captured)), Number(element)),
            "an invocation alone" => Twice(Number(captured)),
            "a nameless constant" => Expression.Add(Number(captured), Expression.Multiply(Number(captured), Number(element))),
            "nameless elements" => Number(element),
            "a part shared which cannot be named" => Expression.Add(Expression.Condition(Expression.GreaterThan(Number(captured), Expression.Constant(1)), Number(captured), Expression.Constant(7)), Number(element)),
            "an optimized invocation" => Expression.Condition(Expression.GreaterThan(Number(element), Expression.Constant(3)), Twice(Number(captured)), Twice(Number(element))),
            "a value which cannot be named" => Number(Expression.Coalesce(Expression.Constant(null, typeof(Nameless)), Expression.Constant(captured))),
            "what only an optimizer made observable" => Expression.Block(typeof(int), Expression.Add(Number(captured), Number(element))),
            _ => Expression.ArrayIndex(Expression.NewArrayInit(typeof(int), Expression.Add(Number(captured), Number(element))), Expression.Constant(0))
        };
        var measure = Expression.Lambda<Func<Nameless, int>>(body, element);
        var seen = new List<string>();
        try
        {
            using var source = new CollectionObserver(observer).ObserveReadOnlyList(elements);
            Func<string> look;
            IDisposable observation;
            string Of(System.Collections.IEnumerable all, Exception? fault) =>
                $"{string.Join(",", all.Cast<object>().Select(each => each is Nameless { } nameless ? nameless.Number : each is int number ? number : -1))} {fault?.GetType().Name} {(fault as AggregateException)?.InnerException?.InnerException?.GetType().Name}";
            switch (way)
            {
                case "filter":
                    var filter = source.ObserveWhere(Expression.Lambda<Func<Nameless, bool>>(Expression.GreaterThan(body, Expression.Constant(4)), element));
                    (observation, look) = (filter, () => Of(filter, filter.OperationFault));
                    break;
                case "projection":
                    var projection = source.ObserveSelect(measure);
                    (observation, look) = (projection, () => Of(projection, projection.OperationFault));
                    break;
                case "ordering":
                    var ordering = source.ObserveOrderBy(Expression.Lambda<Func<Nameless, IComparable>>(Expression.Convert(body, typeof(IComparable)), element));
                    (observation, look) = (ordering, () => Of(ordering, ordering.OperationFault));
                    break;
                case "grouping":
                    var grouping = source.ObserveGroupBy(measure);
                    (observation, look) = (grouping, () => Of(grouping.Select(group => group.Key).ToArray(), grouping.OperationFault));
                    break;
                default:
                    var alone = observer.Observe(measure, elements[0]);
                    (observation, look) = (alone, () => $"{alone.Evaluation.Result} {alone.Evaluation.Fault?.GetType().Name}");
                    break;
            }
            using (observation)
            {
                seen.Add(look());
                captured.Number = 4;
                seen.Add(look());
                elements[0].Number = 1;
                seen.Add(look());
                elements.Add(new() { Number = 9 });
                seen.Add(look());
            }
        }
        catch (Exception ex)
        {
            seen.Add($"threw {ex.GetType().Name} {ex.Message}");
        }
        return string.Join("; ", seen);
    }

    /// <summary>
    /// What is observed yields the same, and is refused the same, whether or not anything is written about it, though what is written about cannot say what it is
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Watched))]
    public void WritingALogChangesNothing(string kind, string way, bool observesElementsDirectly, bool isAccelerated)
    {
        var unwritten = Seen(kind, way, observesElementsDirectly, isAccelerated, null);
        Assert.IsFalse(unwritten.Contains("threw"), unwritten);
        Assert.AreEqual(unwritten, Seen(kind, way, observesElementsDirectly, isAccelerated, new FormattingLogger()));
        Assert.AreEqual(unwritten, Seen(kind, way, observesElementsDirectly, isAccelerated, new ThrowingLogger()));
    }

    /// <summary>
    /// An optimizer which leaves of an assignment only what it assigns
    /// </summary>
    sealed class Unassigner :
        ExpressionVisitor
    {
        protected override Expression VisitBinary(BinaryExpression node) =>
            node.NodeType is ExpressionType.Assign ? Visit(node.Right) : base.VisitBinary(node);
    }

    /// <summary>
    /// What only an optimizer made observable is observed whether or not anything is written of it, though its argument cannot stand where the lambda assigns its parameter
    /// </summary>
    [TestMethod]
    public void WritingALogChangesNothingWhereAnAssignmentIsOptimizedAway()
    {
        static string Seen(Microsoft.Extensions.Logging.ILogger? logger)
        {
            var observer = new ExpressionObserver(new ExpressionObserverOptions { Logger = logger, Optimizer = new Unassigner().Visit });
            var person = new TestPerson("Ben");
            var element = Expression.Parameter(typeof(TestPerson));
            using var observation = observer.Observe(Expression.Lambda<Func<TestPerson, string?>>(Expression.Property(Expression.Assign(element, Expression.Constant(person)), nameof(TestPerson.Name)), element), new TestPerson("Ann"));
            var before = observation.Evaluation.Result;
            person.Name = "Bridget";
            return $"{before} {observation.Evaluation.Result}";
        }
        Assert.AreEqual("Ben Bridget", Seen(null));
        Assert.AreEqual("Ben Bridget", Seen(new FormattingLogger()));
    }

    /// <summary>
    /// A sequence which can be read once
    /// </summary>
    public sealed class ReadOnce :
        IEnumerable<int>
    {
        int left = 3;

        public IEnumerator<int> GetEnumerator()
        {
            while (left > 0)
                yield return left--;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    public sealed class Holder
    {
        public ReadOnce Numbers { get; } = new();
    }

    /// <summary>
    /// A sequence which can be read once is left for whoever observes it, on every path, rather than used up by what is written of it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WritingALogReadsNoSequence(bool isAccelerated)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { Logger = new FormattingLogger(), UseObservationAcceleration = isAccelerated });
        using var observation = observer.Observe(holder => holder.Numbers, new Holder());
        Assert.AreEqual(3, observation.Evaluation.Result!.Count());
    }

    /// <summary>
    /// What a logger is given of a collection is the collection, as it was before sequences were written by their names, and of a sequence its name
    /// </summary>
    [TestMethod]
    public void WhatIsWrittenOfACollectionIsWhatItHolds()
    {
        static string Written<T>(T value)
        {
            var written = new List<string>();
            var logger = new CollectingLogger(written);
            using var observation = new ExpressionObserver(new ExpressionObserverOptions { Logger = logger }).Observe(box => box.Value, new StrongBoxed<T>(value));
            return written.Single(line => line.Contains("evaluated"));
        }
        StringAssert.EndsWith(Written(new[] { 1, 2, 3 }), "1, 2, 3");
        StringAssert.EndsWith(Written("text"), "text");
        StringAssert.EndsWith(Written(new ReadOnce()), typeof(ReadOnce).FullName);
    }

    public sealed record StrongBoxed<T>(T Value);

    sealed class CollectingLogger(List<string> written) :
        Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            written.Add(formatter(state, exception));
    }

    /// <summary>
    /// A query of a dictionary which writes its changes to a logger hears of each, though what the dictionary holds cannot say what it is
    /// </summary>
    [TestMethod]
    public void WritingALogOfADictionaryKeepsNoChangeFromItsQueries()
    {
        var dictionary = new ObservableDictionary<int, Nameless>(new FormattingLogger());
        using var query = new CollectionObserver(new ExpressionObserver()).ObserveReadOnlyDictionary(dictionary);
        using var where = query.ObserveWhere((key, value) => value.Number > 4);
        dictionary.Add(3, new() { Number = 9 });
        Assert.AreEqual(1, where.Count);
    }

    /// <summary>
    /// What announces a change each time it is read, and may be unable to say what it is
    /// </summary>
    public sealed class Restless(bool isNameless) :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public int Number
        {
            get
            {
                PropertyChanged?.Invoke(this, new(nameof(Number)));
                return 2;
            }
        }

        public override string ToString() =>
            isNameless ? throw new InvalidOperationException("this has no name") : "restless";
    }

    /// <summary>
    /// What never settles is held as faulted, though the element the fault is about cannot say what it is
    /// </summary>
    [TestMethod]
    [DataRow("alone", false, false)]
    [DataRow("alone", false, true)]
    [DataRow("filter", false, false)]
    [DataRow("filter", false, true)]
    [DataRow("filter", true, true)]
    [DataRow("projection", false, false)]
    [DataRow("projection", false, true)]
    [DataRow("projection", true, true)]
    [DataRow("ordering", false, false)]
    [DataRow("ordering", false, true)]
    [DataRow("ordering", true, true)]
    public void WhatNeverSettlesIsHeldAsFaultedThoughItCannotBeNamed(string way, bool observesElementsDirectly, bool isAccelerated)
    {
        string Seen(bool isNameless)
        {
            var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly, UseObservationAcceleration = isAccelerated });
            var elements = new ObservableCollection<Restless> { new(isNameless), new(isNameless) };
            if (way is "alone")
            {
                using var alone = observer.Observe(element => element.Number + 1, elements[0]);
                return $"{alone.Evaluation.Result} {alone.Evaluation.Fault!.GetType().Name}";
            }
            using var source = new CollectionObserver(observer).ObserveReadOnlyList(elements);
            if (way is "projection")
            {
                using var projection = source.ObserveSelect(element => element.Number + 1);
                return $"{projection.Count} {projection.OperationFault!.GetType().Name}";
            }
            using var query = way is "filter" ? source.ObserveWhere(element => element.Number > 0) : source.ObserveOrderBy(element => element.Number);
            return $"{query.Count} {query.OperationFault!.GetType().Name}";
        }
        Assert.AreEqual(Seen(false), Seen(true));
    }

    /// <summary>
    /// The exception which says that an element was left with no answer can be made of an element which cannot say what it is
    /// </summary>
    [TestMethod]
    public void AnElementLeftWithNoAnswerNeedsNoName()
    {
        var element = new Nameless();
        var exception = (UnsettledUnitException)Activator.CreateInstance(typeof(UnsettledUnitException), BindingFlags.Instance | BindingFlags.NonPublic, null, [element, new InvalidOperationException()], null)!;
        Assert.AreSame(element, exception.Element);
    }

    /// <summary>
    /// What no observation can hold is refused as not supported, though what it is read from cannot say what it is
    /// </summary>
    [TestMethod]
    public void WhatCannotBeHeldIsRefusedThoughItCannotBeNamed()
    {
        var span = Expression.Call(typeof(MemoryExtensions).GetMethod(nameof(MemoryExtensions.AsSpan), [typeof(string)])!, Expression.Property(Expression.Constant(new Nameless()), nameof(Nameless.Text)));
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        Assert.ThrowsExactly<NotSupportedException>(() => observer.Observe(Expression.Lambda<Func<int, int>>(Expression.Property(span, nameof(ReadOnlySpan<char>.Length)), Expression.Parameter(typeof(int))), 1));
    }
}
