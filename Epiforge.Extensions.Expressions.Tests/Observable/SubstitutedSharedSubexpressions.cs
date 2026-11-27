namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// What a predicate shares once its methods have been substituted, which rebuilds its tree and adds casts around what its calls are made on and given
/// </summary>
/// <remarks>
/// A consumer substituting its interface methods for its own implementations before it observes a predicate must not lose what the predicate shared: a cast which invokes nothing neither changes what it casts nor whether that can change, so the analyzer decides about the cast what it decides about its operand
/// </remarks>
[TestClass]
public class SubstitutedSharedSubexpressions
{
    public sealed class Clock :
        INotifyPropertyChanged
    {
        DateTimeOffset now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

        public int Reads;

        public DateTimeOffset Now
        {
            get
            {
                ++Reads;
                return now;
            }
            set
            {
                now = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Now)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public interface ICore
    {
        [return: DisposeWhenDiscarded]
        ValueQuery Open(Item item);

        [return: DisposeWhenDiscarded]
        ValueQuery OpenFor(Item item, Perspective perspective);

        [return: DisposeWhenDiscarded]
        ValueQuery OpenWhere(Item item, Expression<Func<Item, bool>>? filter, Func<DateTimeOffset, DateTimeOffset>? transform);
    }

    public sealed class Item(DateTimeOffset value)
    {
        public DateTimeOffset Value { get; } = value;
    }

    public class Maker
    {
        public int Made;

        public Perspective Make()
        {
            ++Made;
            return new();
        }
    }

    /// <summary>
    /// Something captured and passed to a call, of a type which is not sealed, so that its contents are watched
    /// </summary>
    public class Perspective
    {
    }

    public sealed class SealedCore :
        ICore
    {
        public int Closed;
        public int Opened;

        [return: DisposeWhenDiscarded]
        public ValueQuery Open(Item item)
        {
            ++Opened;
            return new(this, item.Value);
        }

        [return: DisposeWhenDiscarded]
        public ValueQuery OpenFor(Item item, Perspective perspective)
        {
            ++Opened;
            return new(this, item.Value);
        }

        [return: DisposeWhenDiscarded]
        public ValueQuery OpenWhere(Item item, Expression<Func<Item, bool>>? filter, Func<DateTimeOffset, DateTimeOffset>? transform)
        {
            ++Opened;
            return new(this, item.Value);
        }
    }

    public sealed class ValueQuery(SealedCore core, DateTimeOffset value) :
        IDisposable,
        INotifyPropertyChanged
    {
        public DateTimeOffset Value { get; } = value;

#pragma warning disable CS0067 // The event is never used
        public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067

        public void Dispose() =>
            ++core.Closed;
    }

    sealed class RecordingLogger :
        Microsoft.Extensions.Logging.ILogger
    {
        internal readonly List<(Microsoft.Extensions.Logging.LogLevel Level, Microsoft.Extensions.Logging.EventId EventId, string Message)> Records = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Records.Add((logLevel, eventId, formatter(state, exception)));
    }

    static readonly MethodInfo interfaceOpen = typeof(ICore).GetMethod(nameof(ICore.Open))!;
    static readonly MethodInfo interfaceOpenFor = typeof(ICore).GetMethod(nameof(ICore.OpenFor))!;
    static readonly MethodInfo interfaceOpenWhere = typeof(ICore).GetMethod(nameof(ICore.OpenWhere))!;
    static readonly MethodInfo sealedOpen = typeof(SealedCore).GetMethod(nameof(SealedCore.Open))!;
    static readonly MethodInfo sealedOpenWhere = typeof(SealedCore).GetMethod(nameof(SealedCore.OpenWhere))!;

    /// <summary>
    /// A predicate composed as a formula compiler composes one: the element's value read by invoking a lambda over a call given typed nulls for what it leaves out, compared with the clock read by invoking a lambda over it
    /// </summary>
    static Expression<Func<Item, bool>> InvokedLambdasGivingTypedNulls(Clock clock, ICore core)
    {
        Expression<Func<Item, DateTimeOffset>> value = element => core.OpenWhere(element, null, null).Value;
        Expression<Func<DateTimeOffset>> now = () => clock.Now;
        var item = Expression.Parameter(typeof(Item), "item");
        return Expression.Lambda<Func<Item, bool>>(Expression.GreaterThan(Expression.Invoke(value, item), Expression.Invoke(now)), item);
    }

    static Expression<Func<Item, bool>> Lambda(Clock clock, ICore core) =>
        item => core.Open(item).Value > clock.Now;

    static Expression<Func<Item, bool>> LambdaFor(Clock clock, ICore core, Perspective perspective) =>
        item => core.OpenFor(item, perspective).Value > clock.Now;

    static Item[] Items(int count)
    {
        var items = new Item[count];
        for (var i = 0; i < count; ++i)
            items[i] = new(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero).AddHours(i % 24));
        return items;
    }

    static int ReadsPerTick(bool useDirectSubscription, int count, Func<Expression<Func<Item, bool>>, Expression<Func<Item, bool>>> prepare) =>
        ReadsPerTick(useDirectSubscription, count, (clock, core) => prepare(Lambda(clock, core)));

    static int ReadsPerTick(bool useDirectSubscription, int count, Func<Clock, ICore, Expression<Func<Item, bool>>> predicate)
    {
        var clock = new Clock();
        var core = new SealedCore();
        var collectionObserver = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        var items = Items(count);
        using var source = collectionObserver.ObserveReadOnlyList(items);
        using var filtered = source.ObserveWhere(predicate(clock, core)).ObserveCount();
        var next = clock.Now.AddSeconds(1);
        var before = clock.Reads;
        clock.Now = next;
        var reads = clock.Reads - before;
        var now = clock.Now;
        Assert.AreEqual(items.Count(item => item.Value > now), filtered.Evaluation.Result, "the query did not count what is later than the clock");
        return reads;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASubstitutedPredicateReadsTheClockAsOftenForManyElementsAsForOne(bool useDirectSubscription)
    {
        static Expression<Func<Item, bool>> substituted(Expression<Func<Item, bool>> lambda) =>
            (Expression<Func<Item, bool>>)lambda.SubstituteMethods((interfaceOpen, sealedOpen));

        var two = ReadsPerTick(useDirectSubscription, 2, substituted);
        var many = ReadsPerTick(useDirectSubscription, 82, substituted);
        Assert.AreEqual(two, many, "a tick read the clock again for each element once the predicate's methods were substituted");
        Assert.AreEqual(ReadsPerTick(useDirectSubscription, 2, lambda => lambda), two, "substituting the predicate's methods changed how often a tick reads the clock");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASubstitutedPredicateOfInvokedLambdasGivingTypedNullsReadsTheClockAsOftenForManyElementsAsForOne(bool useDirectSubscription)
    {
        static Expression<Func<Item, bool>> substituted(Clock clock, ICore core) =>
            (Expression<Func<Item, bool>>)InvokedLambdasGivingTypedNulls(clock, core).SubstituteMethods((interfaceOpenWhere, sealedOpenWhere));

        var two = ReadsPerTick(useDirectSubscription, 2, substituted);
        var many = ReadsPerTick(useDirectSubscription, 82, substituted);
        Assert.AreEqual(two, many, "a tick read the clock again for each element once the predicate's methods were substituted");
        Assert.AreEqual(ReadsPerTick(useDirectSubscription, 2, InvokedLambdasGivingTypedNulls), two, "substituting the predicate's methods changed how often a tick reads the clock");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMethodSubstitutedForItselfKeepsWhatThePredicateShared(bool useDirectSubscription)
    {
        var perspective = new Perspective();
        Expression<Func<Item, bool>> substituted(Clock clock, ICore core) =>
            (Expression<Func<Item, bool>>)LambdaFor(clock, core, perspective).SubstituteMethods((interfaceOpenFor, interfaceOpenFor));

        Assert.AreEqual(ReadsPerTick(useDirectSubscription, 2, substituted), ReadsPerTick(useDirectSubscription, 82, substituted), "a substitution which changes nothing made a tick read the clock again for each element");
    }

    [TestMethod]
    public void ASubstitutionCastsOnlyWhereTheCallCannotBeMadeWithoutACast()
    {
        var core = Expression.Parameter(typeof(ICore), "core");
        var item = Expression.Parameter(typeof(Item), "item");
        var substituted = (MethodCallExpression)Expression.Call(core, interfaceOpen, item).SubstituteMethods((interfaceOpen, sealedOpen));
        Assert.AreEqual(sealedOpen, substituted.Method);
        Assert.IsTrue(substituted.Object is UnaryExpression { NodeType: ExpressionType.Convert } cast && cast.Type == typeof(SealedCore) && ReferenceEquals(cast.Operand, core), "the call was not made on what it was made on, cast to the type declaring the substitution");
        Assert.AreSame(item, substituted.Arguments[0], "an argument the call could already take was cast");
        var sealedCore = Expression.Parameter(typeof(SealedCore), "sealedCore");
        var unsubstituted = (MethodCallExpression)Expression.Call(sealedCore, interfaceOpen, item).SubstituteMethods((interfaceOpen, interfaceOpen));
        Assert.AreSame(sealedCore, unsubstituted.Object, "what the call was made on was cast to an interface it already implements");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APartMadeOnceAndGivenToACallWhoseValueIsDisposedIsSharedWithTheRest(bool useDirectSubscription)
    {
        (int Reads, int Made) perTick(int count)
        {
            var maker = new Maker();
            var reads = ReadsPerTick(useDirectSubscription, count, (clock, core) => item => core.OpenFor(item, maker.Make()).Value > clock.Now);
            return (reads, maker.Made);
        }

        var two = perTick(2);
        var many = perTick(82);
        Assert.AreEqual(two.Reads, many.Reads, "a tick read the clock again for each element because something made once was given to a call whose value is disposed of");
        Assert.AreEqual(two.Made, many.Made, "something reading none of the element was made again for each element");
    }

    [TestMethod]
    public void WhatALambdaSharesIsReportedForDebugging()
    {
        var logger = new RecordingLogger();
        var collectionObserver = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { Logger = logger }));
        var clock = new Clock();
        var core = new SealedCore();
        using (var source = collectionObserver.ObserveReadOnlyList(Items(2)))
        using (source.ObserveWhere((Expression<Func<Item, bool>>)Lambda(clock, core).SubstituteMethods((interfaceOpen, sealedOpen))).ObserveCount())
        {
        }
        var records = $"records: [{string.Join("; ", logger.Records.Select(record => record.Message))}]";
        var shared = logger.Records.Where(record => record.EventId.Name == "Epiforge_Extensions_Expressions_SubexpressionsShared").ToList();
        Assert.AreEqual(1, shared.Count, $"two observations of one lambda should report what it shares once; {records}");
        Assert.AreEqual(Microsoft.Extensions.Logging.LogLevel.Debug, shared[0].Level);
        var message = shared[0].Message;
        var sharedParts = message[(message.IndexOf(" shares ", StringComparison.Ordinal) + 8)..message.LastIndexOf(", which read", StringComparison.Ordinal)];
        StringAssert.EndsWith(sharedParts, ".clock.Now", records);
        Assert.IsFalse(sharedParts.Contains("Convert(", StringComparison.Ordinal), $"a cast of something captured was shared; {records}");
        Assert.IsFalse(logger.Records.Any(record => record.EventId.Name == "Epiforge_Extensions_Expressions_SubexpressionsNotShared"), $"sharing was given up; {records}");
    }
}
