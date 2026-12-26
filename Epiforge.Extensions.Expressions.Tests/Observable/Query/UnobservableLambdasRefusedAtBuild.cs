namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query given a lambda holding a part its expression observer refuses throws <see cref="NotSupportedException"/> as it is built, as a single observation of the lambda does, rather than taking elements whose observations cannot be built
/// </summary>
[TestClass]
public class UnobservableLambdasRefusedAtBuild
{
    /// <summary>
    /// An element announcing changes of its number
    /// </summary>
    public sealed class Holder :
        INotifyPropertyChanged
    {
        int number;

        public bool Flag { get; set; }

        public int Number
        {
            get => number;
            set
            {
                number = value;
                PropertyChanged?.Invoke(this, new(nameof(Number)));
            }
        }

        public double Ratio { get; set; }

        public string? Text { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// What a member initialization builds
    /// </summary>
    public sealed class Bag
    {
        public Bag? Inner { get; set; }

        public List<int> Items { get; } = [];

        public int Value { get; set; }
    }

    /// <summary>
    /// A value type a member initialization builds
    /// </summary>
    public struct Pair
    {
        public int Value { get; set; }
    }

    /// <summary>
    /// An element holding another, which announces nothing
    /// </summary>
    public sealed class Associated :
        INotifyPropertyChanged
    {
        public Holder Holder { get; set; } = new();

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    /// <summary>
    /// A key pairing another key with its element
    /// </summary>
    public sealed record Keyed(IComparable? Key, Holder Holder) :
        IComparable
    {
        public int CompareTo(object? obj) =>
            0;
    }

    /// <summary>
    /// A node of a kind of this library's own which can be neither reduced nor visited
    /// </summary>
    sealed class Opaque :
        Expression
    {
        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            typeof(int);
    }

    /// <summary>
    /// A binder no dynamic operation is ever bound by, as none is evaluated
    /// </summary>
    sealed class Unbound :
        CallSiteBinder
    {
        public override Expression Bind(object[] args, ReadOnlyCollection<ParameterExpression> parameters, LabelTarget returnLabel) =>
            throw new NotSupportedException("nothing is bound");
    }

    public static object? Quoted(Expression<Func<object?>> quoted) =>
        quoted;

    public static int Doubled(int value) =>
        value * 2;

    public static T Applied<T>(Func<T> applying) =>
        applying();

    static readonly ParameterExpression holder = Expression.Parameter(typeof(Holder), "holder");

    static Expression Number =>
        Expression.Property(holder, nameof(Holder.Number));

    static Expression<TDelegate> Refused<TDelegate>(Expression<TDelegate> lambda) =>
        Expression.Lambda<TDelegate>(Expression.TryFinally(lambda.Body, Expression.Empty()), lambda.Parameters);

    static Expression Refused(Expression expression) =>
        Expression.TryFinally(expression, Expression.Empty());

    /// <summary>
    /// Makes a value of a type yielded by applying a lambda passed as an argument, which the observer refuses only as it classifies each node it builds, not as it replaces the parameters of the lambda holding it
    /// </summary>
    static Expression Applying(Type type) =>
        Expression.Call(typeof(UnobservableLambdasRefusedAtBuild).GetMethod(nameof(Applied))!.MakeGenericMethod(type), Expression.Lambda(typeof(Func<>).MakeGenericType(type), Expression.Default(type)));

    static Expression<Func<Holder, object?>> Of(Expression body) =>
        Expression.Lambda<Func<Holder, object?>>(body.Type == typeof(object) ? body : Expression.Convert(body, typeof(object)), holder);

    public static IEnumerable<object[]> Operators =>
        new[]
        {
            "where", "select", "select many", "order by", "rank", "group by", "to lookup", "to dictionary key", "to dictionary value", "all", "any", "count", "first", "first or default", "last", "last or default", "single", "single or default", "average", "sum", "max", "min", "max by", "min by",
            "dictionary where", "dictionary select key", "dictionary select value", "dictionary to collection", "dictionary all", "dictionary any", "dictionary count", "dictionary first", "dictionary first or default", "dictionary last", "dictionary last or default", "dictionary single", "dictionary single or default", "dictionary average", "dictionary sum", "dictionary max", "dictionary min"
        }.SelectMany(@operator => new[] { false, true }.SelectMany(observesElementsDirectly => new[] { false, true }.Select(sourceIsEmpty => new object[] { @operator, observesElementsDirectly, sourceIsEmpty })));

    static IDisposable Build(string @operator, IObservableCollectionQuery<Holder> source, IObservableDictionaryQuery<int, Holder> dictionary, Holder element) =>
        @operator switch
        {
            "where" => source.ObserveWhere(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "select" => source.ObserveSelect(Refused<Func<Holder, int>>(h => h.Number)),
            "select many" => source.ObserveSelectMany(Refused<Func<Holder, IEnumerable<int>>>(h => new[] { h.Number })),
            "order by" => source.ObserveOrderBy(Refused<Func<Holder, IComparable>>(h => h.Number)),
            "rank" => source.ObserveRank(element, Refused<Func<Holder, IComparable>>(h => h.Number), false),
            "group by" => source.ObserveGroupBy(Refused<Func<Holder, int>>(h => h.Number)),
            "to lookup" => source.ObserveToLookup(Refused<Func<Holder, int>>(h => h.Number)),
            "to dictionary key" => source.ObserveToDictionary(Refused<Func<Holder, int>>(h => h.Number), h => h.Text),
            "to dictionary value" => source.ObserveToDictionary(h => h.Number, Refused<Func<Holder, string?>>(h => h.Text)),
            "all" => source.ObserveAll(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "any" => source.ObserveAny(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "count" => source.ObserveCount(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "first" => source.ObserveFirst(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "first or default" => source.ObserveFirstOrDefault(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "last" => source.ObserveLast(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "last or default" => source.ObserveLastOrDefault(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "single" => source.ObserveSingle(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "single or default" => source.ObserveSingleOrDefault(Refused<Func<Holder, bool>>(h => h.Number > 0)),
            "average" => source.ObserveAverage(Refused<Func<Holder, double>>(h => h.Ratio)),
            "sum" => source.ObserveSum(Refused<Func<Holder, int>>(h => h.Number)),
            "max" => source.ObserveMax(Refused<Func<Holder, int>>(h => h.Number)),
            "min" => source.ObserveMin(Refused<Func<Holder, int>>(h => h.Number)),
            "max by" => source.ObserveMaxBy(Refused<Func<Holder, int>>(h => h.Number)),
            "min by" => source.ObserveMinBy(Refused<Func<Holder, int>>(h => h.Number)),
            "dictionary where" => dictionary.ObserveWhere(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary select key" => dictionary.ObserveSelect(Refused<Func<int, Holder, int>>((k, h) => k), (k, h) => h.Number),
            "dictionary select value" => dictionary.ObserveSelect((k, h) => k, Refused<Func<int, Holder, int>>((k, h) => h.Number)),
            "dictionary to collection" => dictionary.ObserveToCollection(Refused<Func<int, Holder, int>>((k, h) => h.Number)),
            "dictionary all" => dictionary.ObserveAll(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary any" => dictionary.ObserveAny(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary count" => dictionary.ObserveCount(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary first" => dictionary.ObserveFirst(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary first or default" => dictionary.ObserveFirstOrDefault(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary last" => dictionary.ObserveLast(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary last or default" => dictionary.ObserveLastOrDefault(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary single" => dictionary.ObserveSingle(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary single or default" => dictionary.ObserveSingleOrDefault(Refused<Func<int, Holder, bool>>((k, h) => h.Number > 0)),
            "dictionary average" => dictionary.ObserveAverage(Refused<Func<int, Holder, double>>((k, h) => h.Ratio)),
            "dictionary sum" => dictionary.ObserveSum(Refused<Func<int, Holder, int>>((k, h) => h.Number)),
            "dictionary max" => dictionary.ObserveMax(Refused<Func<int, Holder, int>>((k, h) => h.Number)),
            "dictionary min" => dictionary.ObserveMin(Refused<Func<int, Holder, int>>((k, h) => h.Number)),
            _ => throw new ArgumentOutOfRangeException(nameof(@operator), @operator, "no such operator")
        };

    /// <summary>
    /// Every query operator given a lambda holding a try with a finally block, which the observer refuses, throws <see cref="NotSupportedException"/> as the query is built, over a source holding an element and over an empty one, on both paths
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Operators))]
    public void EveryOperatorRefusesALambdaHoldingAPartTheObserverRefusesAsItIsBuilt(string @operator, bool observesElementsDirectly, bool sourceIsEmpty)
    {
        var element = new Holder { Number = 1 };
        var source = new ObservableRangeCollection<Holder>(sourceIsEmpty ? [] : [element]);
        var dictionary = new ObservableDictionary<int, Holder>(sourceIsEmpty ? new Dictionary<int, Holder>() : new Dictionary<int, Holder> { [1] = element });
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        using var dictionaryQuery = collectionObserver.ObserveReadOnlyDictionary(dictionary);
        Assert.ThrowsExactly<NotSupportedException>(() => Build(@operator, sourceQuery, dictionaryQuery, element).Dispose(), $"{@operator} did not refuse the lambda as it was built");
    }

    /// <summary>
    /// A filter whose predicate holds a part the observer refuses, a lambda passed as an argument, only in the branch of a conditional which no element would take is refused as it is built, since the observer builds both branches of a conditional; the source holds no element yet, so that what refuses the predicate is the query's build rather than an element's
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALambdaRefusedOnlyInABranchNoElementTakesIsRefusedAsItIsBuilt(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Holder>();
        var predicate = Expression.Lambda<Func<Holder, bool>>(Expression.Condition(Expression.Property(holder, nameof(Holder.Flag)), Expression.GreaterThan(Number, Expression.Constant(0)), Applying(typeof(bool))), holder);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        Assert.ThrowsExactly<NotSupportedException>(() => sourceQuery.ObserveWhere(predicate).Dispose(), "the filter did not refuse a predicate refused only in a branch no element takes");
    }

    static Expression TryCatchOf(Expression body, Type type) =>
        Expression.TryCatch(body,
            Expression.Catch(typeof(OperationCanceledException), Expression.Rethrow(type)),
            Expression.Catch(typeof(ObjectDisposedException), Expression.Rethrow(type)),
            Expression.Catch(typeof(Exception), Expression.Default(type)));

    static Expression ThrowOf(Type type) =>
        Expression.Throw(Expression.New(typeof(InvalidOperationException).GetConstructor([typeof(string), typeof(Exception)])!, Expression.Constant("thrown"), Expression.Constant(new Exception("inner"), typeof(Exception))), type);

    static LambdaExpression Doubling()
    {
        var value = Expression.Parameter(typeof(int), "value");
        return Expression.Lambda(typeof(Func<int, int>), Expression.Multiply(value, Expression.Constant(2)), null, false, [value]);
    }

    /// <summary>
    /// Shapes built of trys whose catch blocks rethrow or yield a value, throws, and invocations of lambdas, which the observer observes
    /// </summary>
    static IEnumerable<(string Name, Expression<Func<Holder, object?>> Lambda)> ObservedShapes()
    {
        Expression<Func<IComparable?, Holder, IComparable>> keying = (key, element) => new Keyed(key, element);
        yield return ("a try with typed catch blocks rethrowing and a catch-all yielding a value", Of(TryCatchOf(Expression.Convert(Number, typeof(object)), typeof(object))));
        yield return ("a try of a number with typed catch blocks rethrowing and a catch-all yielding a number", Of(Expression.TryCatch(Number, Expression.Catch(typeof(OperationCanceledException), Expression.Rethrow(typeof(int))), Expression.Catch(typeof(ObjectDisposedException), Expression.Rethrow(typeof(int))), Expression.Catch(typeof(Exception), Expression.Constant(-1)))));
        yield return ("a throw of a constructed exception as the whole body", Of(ThrowOf(typeof(object))));
        yield return ("a throw in a branch of a conditional", Of(Expression.Condition(Expression.GreaterThan(Number, Expression.Constant(0)), Expression.Convert(Number, typeof(object)), ThrowOf(typeof(object)))));
        yield return ("an invocation of a lambda literal", Of(Expression.Invoke((Expression<Func<int, int>>)(value => Math.Abs(value)), Number)));
        yield return ("an invocation of a lambda built of its parts", Of(Expression.Invoke(Doubling(), Number)));
        yield return ("an invocation of a lambda pairing a try with the element", Of(Expression.Invoke(keying, TryCatchOf(Expression.Convert(Number, typeof(IComparable)), typeof(IComparable)), holder)));
    }

    /// <summary>
    /// Shapes built of trys, throws and invocations of lambdas, which the observer observes, are still built by a projection, an ordering by them and a filter invoking a predicate of what each element holds, on both paths, with the optimizer that rewrites trys
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ShapesOfTrysThrowsAndInvocationsTheObserverObservesAreStillBuilt(bool observesElementsDirectly)
    {
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        var source = new ObservableRangeCollection<Holder>([new() { Number = 1 }, new() { Number = 2 }]);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        foreach (var (name, lambda) in ObservedShapes())
        {
            using (var projection = sourceQuery.ObserveSelect(lambda))
            using (var ordering = sourceQuery.ObserveOrderBy(Expression.Lambda<Func<Holder, IComparable>>(Expression.Convert(lambda.Body, typeof(IComparable)), lambda.Parameters)))
            {
                source.Add(new Holder { Number = 3 });
                source[0].Number = 4;
                Assert.AreEqual(source.Count, projection.Count, $"the projection of {name} does not hold every element");
            }
            source.RemoveAt(source.Count - 1);
        }
        Expression<Func<Holder, bool>> predicate = element => element.Number > 0;
        var associated = Expression.Parameter(typeof(Associated), "associated");
        var invoking = Expression.Lambda<Func<Associated, bool>>(Expression.Invoke(predicate, Expression.Property(associated, nameof(Associated.Holder))), associated);
        var associations = new ObservableRangeCollection<Associated>([new() { Holder = new() { Number = 1 } }, new() { Holder = new() { Number = -1 } }]);
        using var associationsQuery = collectionObserver.ObserveReadOnlyList(associations);
        using var filter = associationsQuery.ObserveWhere(invoking);
        associations[1].Holder.Number = 2;
        Assert.IsTrue(filter.Count > 0, "the filter invoking a predicate of what each element holds holds nothing");
    }

    /// <summary>
    /// A lambda of a node of every kind there is, of the parts the observer refuses beyond a node's kind, of a refused part reached only through a conditional's branch, a catch block or an invoked lambda, of one a quote holds, and of the shapes the observer observes
    /// </summary>
    internal static IEnumerable<(string Name, Expression<Func<Holder, object?>> Lambda)> Corpus()
    {
        var label = Expression.Label(typeof(int), "label");
        var exception = Expression.Variable(typeof(Exception), "exception");
        var free = Expression.Parameter(typeof(int), "free");
        var argument = Expression.Parameter(typeof(int), "argument");
        var flag = Expression.Property(holder, nameof(Holder.Flag));
        var ratio = Expression.Property(holder, nameof(Holder.Ratio));
        var one = Expression.Constant(1);
        var two = Expression.Constant(2.0);
        var bagValue = typeof(Bag).GetProperty(nameof(Bag.Value))!;
        Expression Kind(ExpressionType kind) =>
            kind switch
            {
                ExpressionType.Add => Expression.Add(Number, one),
                ExpressionType.AddChecked => Expression.AddChecked(Number, one),
                ExpressionType.And => Expression.And(Number, one),
                ExpressionType.AndAlso => Expression.AndAlso(flag, Expression.Constant(true)),
                ExpressionType.ArrayLength => Expression.ArrayLength(Expression.Constant(new[] { 1, 2 })),
                ExpressionType.ArrayIndex => Expression.ArrayIndex(Expression.Constant(new[] { 1, 2 }), Expression.Constant(0)),
                ExpressionType.Call => Expression.Call(holder, typeof(object).GetMethod(nameof(ToString))!),
                ExpressionType.Coalesce => Expression.Coalesce(Expression.Property(holder, nameof(Holder.Text)), Expression.Constant("none")),
                ExpressionType.Conditional => Expression.Condition(flag, Number, one),
                ExpressionType.Constant => one,
                ExpressionType.Convert => Expression.Convert(Number, typeof(long)),
                ExpressionType.ConvertChecked => Expression.ConvertChecked(Number, typeof(short)),
                ExpressionType.Divide => Expression.Divide(Number, one),
                ExpressionType.Equal => Expression.Equal(Number, one),
                ExpressionType.ExclusiveOr => Expression.ExclusiveOr(Number, one),
                ExpressionType.GreaterThan => Expression.GreaterThan(Number, one),
                ExpressionType.GreaterThanOrEqual => Expression.GreaterThanOrEqual(Number, one),
                ExpressionType.Invoke => Expression.Invoke(Expression.Constant((Func<int, int>)Doubled), Number),
                ExpressionType.Lambda => Expression.Lambda<Func<int>>(Number),
                ExpressionType.LeftShift => Expression.LeftShift(Number, one),
                ExpressionType.LessThan => Expression.LessThan(Number, one),
                ExpressionType.LessThanOrEqual => Expression.LessThanOrEqual(Number, one),
                ExpressionType.ListInit => Expression.ListInit(Expression.New(typeof(List<int>)), Number),
                ExpressionType.MemberAccess => Number,
                ExpressionType.MemberInit => Expression.MemberInit(Expression.New(typeof(Bag)), Expression.Bind(bagValue, Number)),
                ExpressionType.Modulo => Expression.Modulo(Number, Expression.Constant(3)),
                ExpressionType.Multiply => Expression.Multiply(Number, one),
                ExpressionType.MultiplyChecked => Expression.MultiplyChecked(Number, one),
                ExpressionType.Negate => Expression.Negate(Number),
                ExpressionType.UnaryPlus => Expression.UnaryPlus(Number),
                ExpressionType.NegateChecked => Expression.NegateChecked(Number),
                ExpressionType.New => Expression.New(typeof(Tuple<int>).GetConstructor([typeof(int)])!, Number),
                ExpressionType.NewArrayInit => Expression.NewArrayInit(typeof(int), Number, one),
                ExpressionType.NewArrayBounds => Expression.NewArrayBounds(typeof(int), Number),
                ExpressionType.Not => Expression.Not(flag),
                ExpressionType.NotEqual => Expression.NotEqual(Number, one),
                ExpressionType.Or => Expression.Or(Number, one),
                ExpressionType.OrElse => Expression.OrElse(flag, Expression.Constant(false)),
                ExpressionType.Parameter => Expression.Add(Number, free),
                ExpressionType.Power => Expression.Power(ratio, two),
                ExpressionType.Quote => Expression.Call(typeof(UnobservableLambdasRefusedAtBuild).GetMethod(nameof(Quoted))!, Expression.Quote(Expression.Lambda<Func<object?>>(Expression.Constant(1, typeof(object))))),
                ExpressionType.RightShift => Expression.RightShift(Number, one),
                ExpressionType.Subtract => Expression.Subtract(Number, one),
                ExpressionType.SubtractChecked => Expression.SubtractChecked(Number, one),
                ExpressionType.TypeAs => Expression.TypeAs(Expression.Property(holder, nameof(Holder.Text)), typeof(object)),
                ExpressionType.TypeIs => Expression.TypeIs(Expression.Property(holder, nameof(Holder.Text)), typeof(string)),
                ExpressionType.Assign => Expression.Assign(Number, one),
                ExpressionType.Block => Expression.Block(Number),
                ExpressionType.DebugInfo => Expression.Block(Expression.DebugInfo(Expression.SymbolDocument("lambda"), 1, 1, 1, 2), Number),
                ExpressionType.Decrement => Expression.Decrement(Number),
                ExpressionType.Dynamic => Expression.Dynamic(new Unbound(), typeof(object), Number),
                ExpressionType.Default => Expression.Default(typeof(int)),
                ExpressionType.Extension => new Opaque(),
                ExpressionType.Goto => Expression.Goto(label, one, typeof(int)),
                ExpressionType.Increment => Expression.Increment(Number),
                ExpressionType.Index => Expression.MakeIndex(Expression.Constant(new List<int> { 1 }), typeof(List<int>).GetProperty("Item"), [Expression.Constant(0)]),
                ExpressionType.Label => Expression.Label(label, Number),
                ExpressionType.RuntimeVariables => Expression.RuntimeVariables(free),
                ExpressionType.Loop => Expression.Loop(Expression.Break(label, Number), label),
                ExpressionType.Switch => Expression.Switch(Number, one, Expression.SwitchCase(Expression.Constant(2), one)),
                ExpressionType.Throw => ThrowOf(typeof(int)),
                ExpressionType.Try => Expression.TryCatch(Number, Expression.Catch(typeof(Exception), one)),
                ExpressionType.Unbox => Expression.Unbox(Expression.Convert(Number, typeof(object)), typeof(int)),
                ExpressionType.AddAssign => Expression.AddAssign(Number, one),
                ExpressionType.AndAssign => Expression.AndAssign(Number, one),
                ExpressionType.DivideAssign => Expression.DivideAssign(Number, one),
                ExpressionType.ExclusiveOrAssign => Expression.ExclusiveOrAssign(Number, one),
                ExpressionType.LeftShiftAssign => Expression.LeftShiftAssign(Number, one),
                ExpressionType.ModuloAssign => Expression.ModuloAssign(Number, one),
                ExpressionType.MultiplyAssign => Expression.MultiplyAssign(Number, one),
                ExpressionType.OrAssign => Expression.OrAssign(Number, one),
                ExpressionType.PowerAssign => Expression.PowerAssign(ratio, two),
                ExpressionType.RightShiftAssign => Expression.RightShiftAssign(Number, one),
                ExpressionType.SubtractAssign => Expression.SubtractAssign(Number, one),
                ExpressionType.AddAssignChecked => Expression.AddAssignChecked(Number, one),
                ExpressionType.MultiplyAssignChecked => Expression.MultiplyAssignChecked(Number, one),
                ExpressionType.SubtractAssignChecked => Expression.SubtractAssignChecked(Number, one),
                ExpressionType.PreIncrementAssign => Expression.PreIncrementAssign(Number),
                ExpressionType.PreDecrementAssign => Expression.PreDecrementAssign(Number),
                ExpressionType.PostIncrementAssign => Expression.PostIncrementAssign(Number),
                ExpressionType.PostDecrementAssign => Expression.PostDecrementAssign(Number),
                ExpressionType.TypeEqual => Expression.TypeEqual(Expression.Property(holder, nameof(Holder.Text)), typeof(string)),
                ExpressionType.OnesComplement => Expression.OnesComplement(Number),
                ExpressionType.IsTrue => Expression.IsTrue(flag),
                ExpressionType.IsFalse => Expression.IsFalse(flag),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "the corpus has no node of this kind")
            };
        foreach (var kind in Enum.GetValues<ExpressionType>().Distinct())
            yield return ($"a node of kind {kind}", Of(Kind(kind)));
        yield return ("a try with a finally block", Of(Expression.TryFinally(Number, Expression.Empty())));
        yield return ("a try with a fault block", Of(Expression.TryFault(Number, Expression.Empty())));
        yield return ("a catch block with a variable", Of(Expression.TryCatch(Number, Expression.Catch(exception, one))));
        yield return ("a catch block with a filter", Of(Expression.TryCatch(Number, Expression.Catch(typeof(Exception), one, Expression.Constant(true)))));
        yield return ("a rethrow which is not the whole body of its catch block", Of(Expression.TryCatch(Number, Expression.Catch(typeof(Exception), Expression.Condition(flag, one, Expression.Rethrow(typeof(int)))))));
        yield return ("a rethrow outside a catch block", Of(Expression.Condition(flag, Number, Expression.Rethrow(typeof(int)))));
        yield return ("a member initialization of a value type", Of(Expression.MemberInit(Expression.New(typeof(Pair)), Expression.Bind(typeof(Pair).GetProperty(nameof(Pair.Value))!, Number))));
        yield return ("a member initialization adding to a list", Of(Expression.MemberInit(Expression.New(typeof(Bag)), Expression.ListBind(typeof(Bag).GetProperty(nameof(Bag.Items))!, Expression.ElementInit(typeof(List<int>).GetMethod(nameof(List<int>.Add))!, Number)))));
        yield return ("a member initialization of a member's members", Of(Expression.MemberInit(Expression.New(typeof(Bag)), Expression.MemberBind(typeof(Bag).GetProperty(nameof(Bag.Inner))!, Expression.Bind(bagValue, Number)))));
        yield return ("an invocation of a quoted lambda", Of(Expression.Invoke(Expression.Constant((Expression<Func<int, int>>)(value => value + 1)), Number)));
        yield return ("a refused part in the branch of a conditional", Of(Expression.Condition(flag, Number, Refused(one))));
        yield return ("a refused part in a catch block", Of(Expression.TryCatch(Number, Expression.Catch(typeof(Exception), Refused(one)))));
        yield return ("a refused part in the body of an invoked lambda", Of(Expression.Invoke(Expression.Lambda<Func<int, int>>(Refused(argument), argument), Number)));
        yield return ("a refused part in an argument of an invoked lambda", Of(Expression.Invoke(Doubling(), Refused(Number))));
        yield return ("a refused part in a quoted lambda", Expression.Lambda<Func<Holder, object?>>(Expression.Call(typeof(UnobservableLambdasRefusedAtBuild).GetMethod(nameof(Quoted))!, Expression.Quote(Expression.Lambda<Func<object?>>(Refused(Expression.Constant(1, typeof(object)))))), holder));
        yield return ("a refused part in an argument of a call", Of(Expression.Call(typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])!, Refused(Number))));
        yield return ("a refused part in a member initialization", Of(Expression.MemberInit(Expression.New(typeof(Bag)), Expression.Bind(bagValue, Refused(Number)))));
        var applied = Applying(typeof(int));
        yield return ("a lambda passed as an argument in the false branch of a conditional", Of(Expression.Condition(flag, Number, applied)));
        yield return ("a lambda passed as an argument in the true branch of a conditional", Of(Expression.Condition(flag, applied, Number)));
        yield return ("a lambda passed as an argument in the test of a conditional", Of(Expression.Condition(Expression.Equal(applied, one), Number, one)));
        yield return ("a lambda passed as an argument in the body of a try", Of(Expression.TryCatch(applied, Expression.Catch(typeof(Exception), one))));
        yield return ("a lambda passed as an argument in a catch block", Of(Expression.TryCatch(Number, Expression.Catch(typeof(Exception), applied))));
        yield return ("a lambda passed as an argument in the body of an invoked lambda", Of(Expression.Invoke(Expression.Lambda<Func<int, int>>(Expression.Add(applied, argument), argument), Number)));
        yield return ("a lambda passed as an argument in an argument of an invoked lambda", Of(Expression.Invoke(Doubling(), applied)));
        yield return ("a lambda passed as an argument in an argument of an invoked delegate", Of(Expression.Invoke(Expression.Constant((Func<int, int>)Doubled), applied)));
        yield return ("a lambda passed as an argument in an argument of a call", Of(Expression.Call(typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])!, applied)));
        yield return ("a lambda passed as an argument in the object of a call", Of(Expression.Call(applied, typeof(int).GetMethod(nameof(ToString), Type.EmptyTypes)!)));
        yield return ("a lambda passed as an argument in the object of a member read", Of(Expression.Property(Applying(typeof(Holder)), nameof(Holder.Number))));
        yield return ("a lambda passed as an argument in a member initialization", Of(Expression.MemberInit(Expression.New(typeof(Bag)), Expression.Bind(bagValue, applied))));
        yield return ("a lambda passed as an argument in an argument of a construction", Of(Expression.New(typeof(Tuple<int>).GetConstructor([typeof(int)])!, applied)));
        yield return ("a lambda passed as an argument in an element of an array", Of(Expression.NewArrayInit(typeof(int), Number, applied)));
        yield return ("a lambda passed as an argument in an index", Of(Expression.MakeIndex(Expression.Constant(new List<int> { 1 }), typeof(List<int>).GetProperty("Item"), [applied])));
        yield return ("a lambda passed as an argument in an operand of an operation", Of(Expression.Add(Number, applied)));
        yield return ("a lambda passed as an argument in the right of a conditional and", Of(Expression.AndAlso(flag, Expression.Equal(applied, one))));
        yield return ("a lambda passed as an argument in the right of a coalescing", Of(Expression.Coalesce(Expression.Property(holder, nameof(Holder.Text)), Applying(typeof(string)))));
        yield return ("a lambda passed as an argument in the operand of a negation", Of(Expression.Negate(applied)));
        yield return ("a lambda passed as an argument in the operand of a type test", Of(Expression.TypeIs(Expression.Convert(applied, typeof(object)), typeof(int))));
        yield return ("a lambda passed as an argument in a quoted lambda", Expression.Lambda<Func<Holder, object?>>(Expression.Call(typeof(UnobservableLambdasRefusedAtBuild).GetMethod(nameof(Quoted))!, Expression.Quote(Expression.Lambda<Func<object?>>(Expression.Convert(applied, typeof(object))))), holder));
        foreach (var shape in ObservedShapes())
            yield return shape;
    }

    /// <summary>
    /// Across a lambda of a node of every kind there is, of the parts the observer refuses beyond a node's kind, and of the shapes it observes, a query refuses a lambda as it is built over an empty source, building nothing for any element, exactly where building a single observation of it refuses it, and with what that throws
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AQueryRefusesALambdaAsItIsBuiltExactlyWhereAnObservationOfItIsRefused(bool observesElementsDirectly)
    {
        var corpus = Corpus().ToList();
        var kinds = Enum.GetValues<ExpressionType>().Distinct().Count();
        Assert.IsTrue(corpus.Count > kinds, "the corpus does not hold a node of every kind and the parts refused beyond kinds");
        var disagreements = new List<string>();
        var refusedByBoth = 0;
        var builtByBoth = 0;
        foreach (var (name, lambda) in corpus)
        {
            Exception? buildRefusal = null;
            try
            {
                new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false }).ObserveWithoutOptimization(lambda, new Holder { Flag = true, Number = 1 }).Dispose();
            }
            catch (Exception ex)
            {
                buildRefusal = ex;
            }
            Exception? queryRefusal = null;
            var collectionObserver = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
            using (var sourceQuery = collectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<Holder>()))
                try
                {
                    sourceQuery.ObserveSelect(lambda).Dispose();
                }
                catch (Exception ex)
                {
                    queryRefusal = ex;
                }
            if (buildRefusal?.GetType() != queryRefusal?.GetType())
                disagreements.Add($"{name}: an observation {(buildRefusal is null ? "was built" : $"was refused with {buildRefusal.GetType().Name}: {buildRefusal.Message}")}, while the query {(queryRefusal is null ? "was built" : $"was refused with {queryRefusal.GetType().Name}: {queryRefusal.Message}")}");
            else if (buildRefusal is null)
                ++builtByBoth;
            else
                ++refusedByBoth;
        }
        Assert.AreEqual(0, disagreements.Count, string.Join(Environment.NewLine, disagreements));
        Assert.IsTrue(refusedByBoth > 0 && builtByBoth > 0, $"the corpus does not hold both lambdas refused ({refusedByBoth}) and lambdas built ({builtByBoth}), so this row does not try what it is for");
    }
}
