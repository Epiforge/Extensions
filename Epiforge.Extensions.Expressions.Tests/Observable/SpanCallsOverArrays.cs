namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Calls of <see cref="MemoryExtensions"/> over arrays, which C# 14 makes of an ordinary call such as <c>array.Contains(value)</c>, observed with the answer the call itself gives, by either mechanism, with dynamic code or without
/// </summary>
[TestClass]
public class SpanCallsOverArrays
{
    /// <summary>
    /// A value with an equality and an order of its own, by which 2 and 12 are equal, though not as objects, so that a call which compared them as objects would show
    /// </summary>
    public readonly struct Digit(int number) :
        IComparable<Digit>,
        IEquatable<Digit>
    {
        readonly int number = number;

        public int CompareTo(Digit other) =>
            (number % 10).CompareTo(other.number % 10);

        public bool Equals(Digit other) =>
            number % 10 == other.number % 10;

        public override bool Equals(object? obj) =>
            obj is Digit other && number == other.number;

        public override int GetHashCode() =>
            number % 10;
    }

    /// <summary>
    /// An object with an equality and an order of its own, by which letters differing in case are equal, though not as objects
    /// </summary>
    public sealed class Letter(char character) :
        IComparable<Letter>,
        IEquatable<Letter>
    {
        readonly char character = char.ToUpperInvariant(character);

        public int CompareTo(Letter? other) =>
            other is null ? 1 : character.CompareTo(other.character);

        public bool Equals(Letter? other) =>
            other is not null && character == other.character;

        public override bool Equals(object? obj) =>
            ReferenceEquals(this, obj);

        public override int GetHashCode() =>
            character;
    }

    /// <summary>
    /// A comparer by which no value equals another and every value is after another, so that a comparer dropped or replaced by the default one shows
    /// </summary>
    sealed class Contrary<T> :
        IComparer<T>,
        IEqualityComparer<T>
    {
        public int Compare(T? x, T? y) =>
            -Comparer<T>.Default.Compare(x, y);

        public bool Equals(T? x, T? y) =>
            Comparer<T>.Default.Compare(x, y) != 0;

        public int GetHashCode(T obj) =>
            0;
    }

    public sealed class Holder<T> :
        PropertyChangeNotifier
    {
        T[]? array;
        T[]? other;
        T value = default!;

        public T[]? Array
        {
            get => array;
            set => SetBackedProperty(ref array, in value);
        }

        public T[]? Other
        {
            get => other;
            set => SetBackedProperty(ref other, in value);
        }

        public T Value
        {
            get => value;
            set => SetBackedProperty(ref this.value, in value);
        }
    }

    public sealed class Captured<T>
    {
        public T[]? Array;
        public T[]? Other;
    }

    delegate TResult Of<T, TResult>(ReadOnlySpan<T> array);
    delegate TResult Of<T, T1, TResult>(ReadOnlySpan<T> array, T1 argument1);
    delegate TResult Of<T, T1, T2, TResult>(ReadOnlySpan<T> array, T1 argument1, T2 argument2);
    delegate TResult Of<T, T1, T2, T3, TResult>(ReadOnlySpan<T> array, T1 argument1, T2 argument2, T3 argument3);
    delegate TResult Of<T, T1, T2, T3, T4, TResult>(ReadOnlySpan<T> array, T1 argument1, T2 argument2, T3 argument3, T4 argument4);
    delegate TResult OfTwo<T, TResult>(ReadOnlySpan<T> array, ReadOnlySpan<T> other);
    delegate TResult OfTwo<T, T1, TResult>(ReadOnlySpan<T> array, ReadOnlySpan<T> other, T1 argument1);

    /// <summary>
    /// What a call gives, or the type of what it throws, as searching for no string among strings which are ordered does
    /// </summary>
    static (Type? Fault, TResult? Result) OutcomeOf<TResult>(Func<TResult> call)
    {
        try
        {
            return (null, call());
        }
        catch (Exception ex)
        {
            return (ex.GetType(), default);
        }
    }

    static (Type? Fault, TResult? Result) OutcomeOf<TResult>((Exception? Fault, TResult? Result) evaluation) =>
        (evaluation.Fault?.GetType(), evaluation.Fault is null ? evaluation.Result : default);

    /// <summary>
    /// Asserts that a query selecting what the calls give holds what the one for its only element gave, or has a fault where that threw
    /// </summary>
    static void AssertSelected<TResult>((Type? Fault, TResult? Result) expected, IObservableCollectionQuery<TResult> selected, string step)
    {
        Assert.AreEqual(expected.Fault is not null, selected.OperationFault is not null, $"query, {step}: {selected.OperationFault}");
        if (expected.Fault is null)
            Assert.AreEqual(expected.Result, selected[0], $"query, {step}");
    }

    /// <summary>
    /// Calls a method itself, by a delegate of its own signature, which needs no dynamic code
    /// </summary>
    static (Type? Fault, TResult? Result) Called<T, TResult>(MethodInfo method, T[]? array, T[]? other, object?[] rest)
    {
        var types = method.GetParameters().Select(parameter => parameter.ParameterType).Where(type => !type.IsByRefLike).ToArray();
        var ofTwo = method.GetParameters().Count(parameter => parameter.ParameterType.IsByRefLike) == 2;
        var caller = typeof(SpanCallsOverArrays).GetMethods(BindingFlags.NonPublic | BindingFlags.Static).Single(candidate => candidate.Name == (ofTwo ? nameof(CallOfTwo) : nameof(CallOf)) && candidate.GetGenericArguments().Length == types.Length + 2);
        return OutcomeOf(() => (TResult)caller.MakeGenericMethod([typeof(T), .. types, typeof(TResult)]).Invoke(null, BindingFlags.DoNotWrapExceptions, null, ofTwo ? [method, array, other, rest] : [method, array, rest], null)!);
    }

    static TResult CallOf<T, TResult>(MethodInfo method, T[]? array, object?[] rest) =>
        ((Of<T, TResult>)method.CreateDelegate(typeof(Of<T, TResult>)))(array);

    static TResult CallOf<T, T1, TResult>(MethodInfo method, T[]? array, object?[] rest) =>
        ((Of<T, T1, TResult>)method.CreateDelegate(typeof(Of<T, T1, TResult>)))(array, (T1)rest[0]!);

    static TResult CallOf<T, T1, T2, TResult>(MethodInfo method, T[]? array, object?[] rest) =>
        ((Of<T, T1, T2, TResult>)method.CreateDelegate(typeof(Of<T, T1, T2, TResult>)))(array, (T1)rest[0]!, (T2)rest[1]!);

    static TResult CallOf<T, T1, T2, T3, TResult>(MethodInfo method, T[]? array, object?[] rest) =>
        ((Of<T, T1, T2, T3, TResult>)method.CreateDelegate(typeof(Of<T, T1, T2, T3, TResult>)))(array, (T1)rest[0]!, (T2)rest[1]!, (T3)rest[2]!);

    static TResult CallOf<T, T1, T2, T3, T4, TResult>(MethodInfo method, T[]? array, object?[] rest) =>
        ((Of<T, T1, T2, T3, T4, TResult>)method.CreateDelegate(typeof(Of<T, T1, T2, T3, T4, TResult>)))(array, (T1)rest[0]!, (T2)rest[1]!, (T3)rest[2]!, (T4)rest[3]!);

    static TResult CallOfTwo<T, TResult>(MethodInfo method, T[]? array, T[]? other, object?[] rest) =>
        ((OfTwo<T, TResult>)method.CreateDelegate(typeof(OfTwo<T, TResult>)))(array, other);

    static TResult CallOfTwo<T, T1, TResult>(MethodInfo method, T[]? array, T[]? other, object?[] rest) =>
        ((OfTwo<T, T1, TResult>)method.CreateDelegate(typeof(OfTwo<T, T1, TResult>)))(array, other, (T1)rest[0]!);

    /// <summary>
    /// The methods of <see cref="MemoryExtensions"/> the running framework has which an ordinary call on an array can reach and which can be observed: those taking spans which are read, the first of them the array, and yielding a value which can be held
    /// </summary>
    static IEnumerable<MethodInfo> Replaceable() =>
        typeof(MemoryExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(method =>
            method.GetParameters() is [var first, ..] parameters
            && IsReadOnlySpan(first.ParameterType)
            && method.ReturnType != typeof(void)
            && !method.ReturnType.IsByRefLike
            && parameters.All(parameter => !parameter.ParameterType.IsByRef && (!parameter.ParameterType.IsByRefLike || IsReadOnlySpan(parameter.ParameterType))));

    static bool IsReadOnlySpan(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>);

    static Type[] ElementTypesFor(MethodInfo method) =>
        !method.IsGenericMethod ? [typeof(char)] : method.GetParameters().Any(parameter => parameter.ParameterType.Name.StartsWith("SearchValues", StringComparison.Ordinal)) ? [typeof(char), typeof(byte)] : method.GetGenericArguments()[0].GetGenericParameterConstraints().Length > 0 || method.Name is "BinarySearch" ? [typeof(int), typeof(string), typeof(Digit), typeof(Letter)] : [typeof(int), typeof(string), typeof(Digit), typeof(Letter), typeof(DayOfWeek), typeof(int?)];

    static IEnumerable<object[]> Rows() =>
        Replaceable().SelectMany(method => ElementTypesFor(method).Select(elementType => new object[] { method.ToString()!, elementType.Name }));

    static MethodInfo MethodFor(string signature) =>
        Replaceable().Single(method => method.ToString() == signature);

    static MethodInfo Closed(MethodInfo method, Type elementType) =>
        !method.IsGenericMethod ? method : method.MakeGenericMethod([.. method.GetGenericArguments().Select(argument => argument.Name switch
        {
            "TComparable" => elementType,
            "TComparer" => typeof(Contrary<>).MakeGenericType(elementType),
            _ => elementType
        })]);

    static T[] Values<T>() =>
        (T[])(object)(typeof(T) == typeof(int) ? new[] { 1, 2, 3, 0 }
            : typeof(T) == typeof(int?) ? new int?[] { 1, 2, null, 0 }
            : typeof(T) == typeof(string) ? new[] { "a", "b", "c", null! }
            : typeof(T) == typeof(char) ? new[] { 'a', 'B', 'b', ' ' }
            : typeof(T) == typeof(byte) ? new byte[] { 1, 2, 3, 0 }
            : typeof(T) == typeof(DayOfWeek) ? new[] { DayOfWeek.Monday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday }
            : typeof(T) == typeof(Digit) ? new[] { new Digit(1), new Digit(12), new Digit(3), new Digit(2) }
            : new[] { new Letter('a'), new Letter('B'), new Letter('c'), new Letter('b') });

    /// <summary>
    /// What a holder's arrays and value are, one after another
    /// </summary>
    static (T[]? Array, T[]? Other, T Value)[] Steps<T>()
    {
        var values = Values<T>();
        return
        [
            ([values[0], values[1], values[2]], [values[1], values[2]], values[1]),
            (null, [values[1], values[2]], values[1]),
            (null, null, values[1]),
            ([], null, values[1]),
            ([], [], values[0]),
            ([values[0], values[3], values[2]], [values[0], values[1]], values[3]),
            ([values[0], values[3], values[2]], [], values[1]),
            ([values[0], values[3], values[2]], null, values[2]),
            ([values[0], values[1]], [values[0], values[3]], values[0]),
            ([values[3], values[3]], [values[3], values[3]], values[3])
        ];
    }

    static object? Rest<T>(Type type, T fixedValue) =>
        type == typeof(StringComparison) ? StringComparison.OrdinalIgnoreCase
            : type.IsAssignableFrom(typeof(Contrary<T>)) ? new Contrary<T>()
#if IS_NET_9_0_OR_GREATER
            : type == typeof(System.Buffers.SearchValues<string>) ? System.Buffers.SearchValues.Create(["ab"], StringComparison.OrdinalIgnoreCase)
#endif
#if IS_NET_8_0_OR_GREATER
            : type == typeof(System.Buffers.SearchValues<char>) ? System.Buffers.SearchValues.Create("bB")
            : type == typeof(System.Buffers.SearchValues<byte>) ? System.Buffers.SearchValues.Create(new byte[] { 2 })
#endif
            : type.IsAssignableFrom(typeof(T)) ? fixedValue
            : throw new NotSupportedException($"no argument of type {type} was thought of");

    static readonly MethodInfo assertAgreesMethod = typeof(SpanCallsOverArrays).GetMethod(nameof(AssertAgrees), BindingFlags.NonPublic | BindingFlags.Static)!;

    static Expression ToSpan(Expression array) =>
        Expression.Call(typeof(ReadOnlySpan<>).MakeGenericType(array.Type.GetElementType()!).GetMethod("op_Implicit", [array.Type])!, array);

    static void AssertAgrees<T, TResult>(MethodInfo method)
    {
        var holder = Expression.Parameter(typeof(Holder<T>), "holder");
        var steps = Steps<T>();
        var fixedValue = Values<T>()[0];
        var parameters = method.GetParameters();
        var restTypes = parameters.Select(parameter => parameter.ParameterType).Where(type => !type.IsByRefLike).ToArray();
        object?[] RestFor(T value) =>
            [.. restTypes.Select((type, index) => index == 0 && type.IsAssignableFrom(typeof(T)) ? value : Rest(type, fixedValue))];
        Expression<Func<Holder<T>, TResult>> Over(Expression array, Expression other)
        {
            var spans = 0;
            var rest = 0;
            return Expression.Lambda<Func<Holder<T>, TResult>>(Expression.Call(method, parameters.Select(parameter =>
            {
                var type = parameter.ParameterType;
                if (type.IsByRefLike)
                    return ToSpan(spans++ == 0 ? array : other);
                Expression value = rest++ == 0 && type.IsAssignableFrom(typeof(T)) ? Expression.Property(holder, nameof(Holder<T>.Value)) : Expression.Constant(Rest(type, fixedValue), type);
                return value.Type == type ? value : Expression.Convert(value, type);
            })), holder);
        }
        var ofTheElement = Over(Expression.Property(holder, nameof(Holder<T>.Array)), Expression.Property(holder, nameof(Holder<T>.Other)));
        var compiled = RuntimeFeature.IsDynamicCodeSupported ? ofTheElement.Compile() : null;
        foreach (var accelerated in new[] { true, false })
            foreach (var observesElementsDirectly in new[] { false, true })
            {
                ExpressionObserver Observer() =>
                    new(new ExpressionObserverOptions { UseObservationAcceleration = accelerated, ObservesElementsDirectly = observesElementsDirectly });
                var subject = new Holder<T> { Array = steps[0].Array, Other = steps[0].Other, Value = steps[0].Value };
                using var one = Observer().Observe(ofTheElement, subject);
                using var none = Observer().Observe(Expression.Lambda<Func<TResult>>(new ParameterSubstitution(holder, Expression.Constant(subject)).Visit(ofTheElement.Body)));
                using var source = new CollectionObserver(Observer()).ObserveReadOnlyList(new ObservableRangeCollection<Holder<T>>([subject]));
                using var selected = source.ObserveSelect(ofTheElement);
                foreach (var (array, other, value) in steps)
                {
                    subject.Array = array;
                    subject.Other = other;
                    subject.Value = value;
                    var expected = Called<T, TResult>(method, array, other, RestFor(value));
                    if (compiled is not null)
                        Assert.AreEqual(expected, OutcomeOf(() => compiled(subject)), "the call and the compiled lambda differ");
                    var step = $"accelerated {accelerated}, elements directly {observesElementsDirectly}, array of {array?.Length.ToString() ?? "null"}, other of {other?.Length.ToString() ?? "null"}";
                    Assert.AreEqual(expected, OutcomeOf(one.Evaluation), $"one argument, {step}: {one.Evaluation.Fault}");
                    Assert.AreEqual(expected, OutcomeOf(none.Evaluation), $"no argument, {step}: {none.Evaluation.Fault}");
                    AssertSelected(expected, selected, step);
                }
                foreach (var (array, other, value) in steps[..5])
                {
                    var captured = Expression.Constant(new Captured<T> { Array = array, Other = other });
                    var ofCaptured = Over(Expression.Field(captured, nameof(Captured<T>.Array)), Expression.Field(captured, nameof(Captured<T>.Other)));
                    subject.Value = value;
                    var expected = Called<T, TResult>(method, array, other, RestFor(value));
                    using var ofCapturedOne = Observer().Observe(ofCaptured, subject);
                    Assert.AreEqual(expected, OutcomeOf(ofCapturedOne.Evaluation), $"captured, accelerated {accelerated}: {ofCapturedOne.Evaluation.Fault}");
                    using var ofCapturedSelected = source.ObserveSelect(ofCaptured);
                    AssertSelected(expected, ofCapturedSelected, $"captured, accelerated {accelerated}");
                }
            }
    }

    sealed class ParameterSubstitution(ParameterExpression parameter, Expression substitute) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == parameter ? substitute : base.VisitParameter(node);
    }

    /// <summary>
    /// Every such call gives, as it is observed and after each change, what the call itself gives, for arrays which are null, empty and neither, of types with an equality of their own among others
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void EveryCallOverArraysIsObservedAsItIsCalled(string signature, string elementType)
    {
        var method = MethodFor(signature);
        var closed = Closed(method, ElementTypesFor(method).Single(type => type.Name == elementType));
        assertAgreesMethod.MakeGenericMethod(closed.GetParameters()[0].ParameterType.GetGenericArguments()[0], closed.ReturnType).Invoke(null, BindingFlags.DoNotWrapExceptions, null, [closed], null);
    }

    static readonly int[] numbers = [1, 2, 3];

    /// <summary>
    /// The calls as C# is written, whatever the compiler makes of them
    /// </summary>
    static Expression<Func<Holder<int>, bool>> Written(string shape)
    {
        var captured = numbers;
        return shape switch
        {
            "captured contains" => holder => captured.Contains(holder.Value),
            "element's contains" => holder => holder.Array!.Contains(2),
            "element's equals captured" => holder => holder.Array!.SequenceEqual(captured),
            "with a comparer" => holder => captured.Contains(holder.Value, EqualityComparer<int>.Default),
            "beside other reads" => holder => holder.Value > 0 && captured.Contains(holder.Value) && holder.Array != null,
            "made in the lambda" => holder => new[] { 1, holder.Value }.Contains(2),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };
    }

    /// <summary>
    /// A filter by such a call, as C# is written, holds what it should as its element changes, and as does an observation of one element
    /// </summary>
    [TestMethod]
    [DataRow("captured contains", true, false)]
    [DataRow("element's contains", true, false)]
    [DataRow("element's equals captured", true, false)]
    [DataRow("with a comparer", true, false)]
    [DataRow("beside other reads", true, false)]
    [DataRow("made in the lambda", true, false)]
    public void ACallAsItIsWrittenIsObserved(string shape, bool made, bool changed)
    {
        foreach (var optimizes in new[] { false, true })
            foreach (var accelerated in new[] { true, false })
                foreach (var observesElementsDirectly in new[] { false, true })
                {
                    var options = new ExpressionObserverOptions { UseObservationAcceleration = accelerated, ObservesElementsDirectly = observesElementsDirectly };
                    var observer = optimizes ? ExpressionObserverHelpers.Create(options) : new ExpressionObserver(options);
                    var subject = new Holder<int> { Array = [1, 2, 3], Value = 2 };
                    using var one = observer.Observe(Written(shape), subject);
                    using var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<Holder<int>>([subject]));
                    using var filter = source.ObserveWhere(Written(shape));
                    Assert.IsNull(one.Evaluation.Fault);
                    Assert.AreEqual(made, one.Evaluation.Result);
                    Assert.IsNull(filter.OperationFault);
                    Assert.AreEqual(made ? 1 : 0, filter.Count);
                    subject.Array = [7];
                    subject.Value = 9;
                    Assert.IsNull(one.Evaluation.Fault);
                    Assert.AreEqual(changed, one.Evaluation.Result);
                    Assert.IsNull(filter.OperationFault);
                    Assert.AreEqual(changed ? 1 : 0, filter.Count);
                }
    }

    static readonly MethodInfo contains = typeof(MemoryExtensions).GetMethods().Single(method => method.Name == nameof(MemoryExtensions.Contains) && method.IsGenericMethod && method.GetParameters().Length == 2 && IsReadOnlySpan(method.GetParameters()[0].ParameterType));

    static readonly ParameterExpression element = Expression.Parameter(typeof(Holder<int>), "holder");

    static Expression ElementsArray =>
        Expression.Property(element, nameof(Holder<int>.Array));

    static Expression ContainsOf(Expression array, Expression value) =>
        Expression.Call(contains.MakeGenericMethod(array.Type.GetElementType()!), ToSpan(array), value);

    static Expression ContainsTwo =>
        ContainsOf(ElementsArray, Expression.Constant(2));

    public static bool Takes(Expression<Func<int[], bool>> quoted, bool value) =>
        value;

    static bool IsTrue(bool value) =>
        value;

    static readonly MethodInfo takes = typeof(SpanCallsOverArrays).GetMethod(nameof(Takes))!;
    static readonly MethodInfo isTrue = typeof(SpanCallsOverArrays).GetMethod(nameof(IsTrue), BindingFlags.NonPublic | BindingFlags.Static)!;

    static LambdaExpression Quoted()
    {
        var array = Expression.Parameter(typeof(int[]), "array");
        return Expression.Lambda<Func<int[], bool>>(ContainsOf(array, Expression.Constant(2)), array);
    }

    static Expression<Func<Holder<int>, bool>> Placed(string shape)
    {
        var bound = Expression.Parameter(typeof(int[]), "bound");
        var invoked = Expression.Lambda<Func<int[], bool>>(ContainsOf(bound, Expression.Constant(2)), bound);
        return Expression.Lambda<Func<Holder<int>, bool>>(shape switch
        {
            "whole" => ContainsTwo,
            "none" => Expression.GreaterThan(Expression.Property(element, nameof(Holder<int>.Value)), Expression.Constant(1)),
            "an operand" => Expression.AndAlso(Expression.Not(ContainsTwo), Expression.OrElse(ContainsTwo, ContainsTwo)),
            "a conditional" => Expression.Condition(ContainsTwo, ContainsTwo, Expression.Constant(false)),
            "an argument" => Expression.Call(isTrue, ContainsTwo),
            "within its own argument" => ContainsOf(Expression.NewArrayInit(typeof(int), Expression.Condition(ContainsTwo, Expression.Constant(2), Expression.Constant(3))), Expression.Constant(2)),
            "an invoked lambda" => Expression.Invoke(invoked, ElementsArray),
            "an invoked lambda within another" => Expression.Invoke(Expression.Lambda<Func<int[], bool>>(Expression.Invoke(invoked, bound), bound), ElementsArray),
            "a try" => Expression.TryCatch(ContainsTwo, Expression.Catch(typeof(Exception), ContainsTwo)),
            "a conversion" => Expression.Coalesce(Expression.Property(element, nameof(Holder<int>.Array)), Expression.Constant(false), invoked),
            "a quote" => Expression.Call(takes, Expression.Quote(Quoted()), Expression.Constant(true)),
            "a quote, then a call" => Expression.Call(takes, Expression.Quote(Quoted()), ContainsTwo),
            "a quote, then a call beyond it" => Expression.AndAlso(Expression.Call(takes, Expression.Quote(Quoted()), Expression.Constant(true)), ContainsTwo),
            "a quote within a quote" => Expression.AndAlso(Expression.Call(takes, Expression.Quote(Expression.Lambda<Func<int[], bool>>(Expression.AndAlso(Expression.Call(takes, Expression.Quote(Quoted()), Expression.Constant(true)), ContainsOf(bound, Expression.Constant(2))), bound)), Expression.Constant(true)), ContainsTwo),
            "a span of another kind" => Expression.Call(contains.MakeGenericMethod(typeof(int)), Expression.Call(typeof(MemoryMarshal).GetMethods().Single(method => method.Name == nameof(MemoryMarshal.Cast) && IsReadOnlySpan(method.ReturnType)).MakeGenericMethod(typeof(int), typeof(int)), ToSpan(ElementsArray)), Expression.Constant(2)),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        }, element);
    }

    sealed class CallCounter :
        ExpressionVisitor
    {
        internal int OfMemoryExtensions;
        internal int OverArrays;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(MemoryExtensions))
                ++OfMemoryExtensions;
            else if (node.Method.DeclaringType!.Assembly == typeof(ExpressionObserver).Assembly)
                ++OverArrays;
            return base.VisitMethodCall(node);
        }
    }

    static (int OfMemoryExtensions, int OverArrays) Count(Expression expression)
    {
        var counter = new CallCounter();
        counter.Visit(expression);
        return (counter.OfMemoryExtensions, counter.OverArrays);
    }

    static readonly Func<LambdaExpression, LambdaExpression> reduce = (Func<LambdaExpression, LambdaExpression>)typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.InvocationReducer")!.GetMethod("Reduce", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate(typeof(Func<LambdaExpression, LambdaExpression>));
    static readonly MethodInfo replaceParameters = typeof(ExpressionObserver).GetMethod("ReplaceParametersWithoutOptimization", BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// What the shortcut compiles and what the graph observes have the same calls replaced, wherever a call is, and neither has one replaced within a quote, which is a value for the method given it
    /// </summary>
    [TestMethod]
    [DataRow("whole", 0, 1)]
    [DataRow("none", 0, 0)]
    [DataRow("an operand", 0, 3)]
    [DataRow("a conditional", 0, 2)]
    [DataRow("an argument", 0, 1)]
    [DataRow("within its own argument", 0, 2)]
    [DataRow("an invoked lambda", 0, 1)]
    [DataRow("an invoked lambda within another", 0, 1)]
    [DataRow("a try", 0, 2)]
    [DataRow("a conversion", 0, 1)]
    [DataRow("a quote", 1, 0)]
    [DataRow("a quote, then a call", 1, 1)]
    [DataRow("a quote, then a call beyond it", 1, 1)]
    [DataRow("a quote within a quote", 2, 1)]
    [DataRow("a span of another kind", 1, 0)]
    public void BothMechanismsReplaceTheSameCalls(string shape, int left, int replaced)
    {
        var lambda = Placed(shape);
        Assert.AreEqual((left, replaced), Count(reduce(lambda).Body), "the shortcut");
        Assert.AreEqual((left, replaced), Count((Expression)replaceParameters.Invoke(null, [lambda, new object?[] { new Holder<int>() }])!), "the graph");
    }

    /// <summary>
    /// Such a call wherever it is gives what it should by either mechanism, a quote reaching the method given it with the calls it was written with
    /// </summary>
    [TestMethod]
    [DataRow("whole", true)]
    [DataRow("a conditional", true)]
    [DataRow("an argument", true)]
    [DataRow("within its own argument", true)]
    [DataRow("an invoked lambda", true)]
    [DataRow("an invoked lambda within another", true)]
    [DataRow("a try", true)]
    [DataRow("a conversion", true)]
    [DataRow("a quote, then a call", true)]
    [DataRow("a quote, then a call beyond it", true)]
    public void ACallIsObservedWhereverItIs(string shape, bool made)
    {
        foreach (var accelerated in new[] { true, false })
        {
            var subject = new Holder<int> { Array = [1, 2, 3] };
            using var observation = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = accelerated }).Observe(Placed(shape), subject);
            Assert.IsNull(observation.Evaluation.Fault, $"accelerated {accelerated}: {observation.Evaluation.Fault}");
            Assert.AreEqual(made, observation.Evaluation.Result, $"accelerated {accelerated}");
            subject.Array = [7];
            Assert.IsNull(observation.Evaluation.Fault, $"accelerated {accelerated}: {observation.Evaluation.Fault}");
            Assert.AreEqual(!made, observation.Evaluation.Result, $"accelerated {accelerated}");
        }
    }

    /// <summary>
    /// An array of a more derived type than the span it is converted to is compared as it is written
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnArrayOfAMoreDerivedTypeIsObserved(bool accelerated)
    {
        var sequenceEqual = typeof(MemoryExtensions).GetMethods().Single(method => method.Name == nameof(MemoryExtensions.SequenceEqual) && method.GetParameters().Length == 3 && IsReadOnlySpan(method.GetParameters()[0].ParameterType)).MakeGenericMethod(typeof(object));
        var holder = Expression.Parameter(typeof(Holder<string>), "holder");
        Expression array = Expression.Property(holder, nameof(Holder<string>.Array));
        var span = ToSpan(Expression.Convert(array, typeof(object[])));
        var lambda = Expression.Lambda<Func<Holder<string>, bool>>(Expression.Call(sequenceEqual, span, ToSpan(Expression.Constant(new object[] { "a" })), Expression.Constant(null, typeof(IEqualityComparer<object>))), holder);
        var subject = new Holder<string> { Array = ["a"] };
        using var observation = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = accelerated }).Observe(lambda, subject);
        Assert.IsNull(observation.Evaluation.Fault, $"{observation.Evaluation.Fault}");
        Assert.IsTrue(observation.Evaluation.Result);
        subject.Array = null;
        Assert.IsNull(observation.Evaluation.Fault, $"{observation.Evaluation.Fault}");
        Assert.IsFalse(observation.Evaluation.Result);
    }

    /// <summary>
    /// A string given to such a call over an array of characters, which the compiler converts by <see cref="MemoryExtensions.AsSpan(string)"/>, is read as it is written, on either side of the call and where there is no string
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AStringBesideAnArrayOfCharactersIsObserved(bool accelerated, bool stringFirst)
    {
        var sequenceEqual = typeof(MemoryExtensions).GetMethods().Single(method => method.Name == nameof(MemoryExtensions.SequenceEqual) && method.GetParameters().Length == 2 && IsReadOnlySpan(method.GetParameters()[0].ParameterType)).MakeGenericMethod(typeof(char));
        var asSpan = typeof(MemoryExtensions).GetMethod(nameof(MemoryExtensions.AsSpan), [typeof(string)])!;
        var holder = Expression.Parameter(typeof(Holder<char>), "holder");
        var array = ToSpan(Expression.Property(holder, nameof(Holder<char>.Array)));
        foreach (var (text, made, whenNull) in new[] { ("ab", true, false), ("", false, true), (null, false, true) })
        {
            var ofText = Expression.Call(asSpan, Expression.Constant(text, typeof(string)));
            var lambda = Expression.Lambda<Func<Holder<char>, bool>>(stringFirst ? Expression.Call(sequenceEqual, ofText, array) : Expression.Call(sequenceEqual, array, ofText), holder);
            var subject = new Holder<char> { Array = ['a', 'b'] };
            using var observation = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = accelerated }).Observe(lambda, subject);
            Assert.IsNull(observation.Evaluation.Fault, $"{observation.Evaluation.Fault}");
            Assert.AreEqual(made, observation.Evaluation.Result);
            subject.Array = null;
            Assert.IsNull(observation.Evaluation.Fault, $"{observation.Evaluation.Fault}");
            Assert.AreEqual(whenNull, observation.Evaluation.Result);
        }
    }

    /// <summary>
    /// Two lambdas equal in structure are observed as one after their calls are replaced as they were before
    /// </summary>
    [TestMethod]
    public void EqualLambdasAreObservedAsOne()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var subject = new Holder<int> { Array = [1, 2, 3] };
        using var first = observer.Observe(Placed("whole"), subject);
        var cached = observer.CachedObservableExpressions;
        using var second = observer.Observe(Placed("whole"), subject);
        Assert.AreEqual(cached, observer.CachedObservableExpressions);
        Assert.IsTrue(Epiforge.Extensions.Expressions.ExpressionEqualityComparer.Default.Equals(reduce(Placed("whole")), reduce(Placed("whole"))));
    }

    /// <summary>
    /// The consumer's optimizer is given the expression as it was written, before any call in it is replaced
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheOptimizerIsGivenTheExpressionAsItWasWritten(bool accelerated)
    {
        var given = new List<Expression>();
        var observer = new ExpressionObserver(new ExpressionObserverOptions
        {
            Optimizer = expression =>
            {
                given.Add(expression);
                return expression;
            },
            UseObservationAcceleration = accelerated
        });
        var lambda = Placed("whole");
        using var observation = observer.Observe(lambda, new Holder<int> { Array = [2] });
        Assert.IsTrue(observation.Evaluation.Result);
        Assert.AreEqual(1, given.Count);
        Assert.AreSame(lambda, given[0]);
    }

    /// <summary>
    /// A lambda with no such call is compiled as the instance it is, and looking for one in it allocates nothing
    /// </summary>
    [TestMethod]
    public void ALambdaWithoutSuchACallIsLeftAsItIs()
    {
        var lambda = Placed("none");
        Assert.AreSame(lambda, reduce(lambda));
        var overArrays = (Func<MethodCallExpression, MethodCallExpression?>)typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.SpanCallsOverArrays")!.GetMethod("OverArrays", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate(typeof(Func<MethodCallExpression, MethodCallExpression?>));
        var call = Expression.Call(isTrue, Expression.Constant(true));
        overArrays(call);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; ++i)
            overArrays(call);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        var called = Expression.Lambda<Func<Holder<int>, bool>>(call, element);
        Assert.AreSame(called, reduce(called));
    }

    /// <summary>
    /// A span made any other way than from an array is refused by the graph still, as it holds a span the author asked for
    /// </summary>
    [TestMethod]
    public void ASpanMadeAnotherWayIsRefusedByTheGraph() =>
        Assert.ThrowsExactly<NotSupportedException>(() => new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false }).Observe(Placed("a span of another kind"), new Holder<int>()).Dispose());

    /// <summary>
    /// A transform of a scalar query, which is compiled rather than observed, evaluates such a call over an array it captures and over the scalar itself, null or not
    /// </summary>
    [TestMethod]
    public void ATransformOfAScalarIsEvaluatedByACall()
    {
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions()));
        var numbered = new ObservableRangeCollection<int>(new[] { 7 });
        using var numberedQuery = observer.ObserveReadOnlyList(numbered);
        using var count = numberedQuery.ObserveCount();
        var counted = Expression.Parameter(typeof(int), "counted");
        using var overCaptured = count.ObserveTransform(Expression.Lambda<Func<int, bool>>(ContainsOf(Expression.Constant(new[] { 2 }), counted), counted));
        Assert.AreEqual((null, false), overCaptured.Evaluation);
        numbered.Add(7);
        Assert.AreEqual((null, true), overCaptured.Evaluation);
        var arrays = new ObservableRangeCollection<int[]?>(new int[]?[] { [1] });
        using var arraysQuery = observer.ObserveReadOnlyList(arrays);
        using var first = arraysQuery.ObserveFirst();
        var array = Expression.Parameter(typeof(int[]), "array");
        using var overScalar = first.ObserveTransform(Expression.Lambda<Func<int[]?, bool>>(ContainsOf(array, Expression.Constant(2)), array));
        Assert.AreEqual((null, false), overScalar.Evaluation);
        arrays[0] = [1, 2];
        Assert.AreEqual((null, true), overScalar.Evaluation);
        arrays[0] = null;
        Assert.AreEqual((null, false), overScalar.Evaluation);
    }

    /// <summary>
    /// A value which counts the visits made to it
    /// </summary>
    sealed class Visited :
        Expression
    {
        internal int Visits;

        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            typeof(int);

        protected override Expression VisitChildren(ExpressionVisitor visitor)
        {
            ++Visits;
            return this;
        }
    }

    /// <summary>
    /// The conversion of a coalescence is looked through for such calls once, however many observations are made of the lambda holding it, each of which is given the same conversion
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AConversionIsLookedThroughOnce(bool holdsACall)
    {
        var visited = new Visited();
        var converted = Expression.Parameter(typeof(int[]), "converted");
        var conversion = Expression.Lambda<Func<int[], bool>>(Expression.AndAlso(Expression.Equal(visited, Expression.Constant(2)), holdsACall ? ContainsOf(converted, Expression.Constant(2)) : Expression.Constant(true)), converted);
        var lambda = Expression.Lambda<Func<Holder<int>, bool>>(Expression.Coalesce(ElementsArray, Expression.Constant(false), conversion), element);
        LambdaExpression Replaced() =>
            ((BinaryExpression)replaceParameters.Invoke(null, [lambda, new object?[] { new Holder<int>() }])!).Conversion!;
        var first = Replaced();
        Assert.AreSame(first, Replaced());
        Assert.AreEqual(1, visited.Visits);
        Assert.AreEqual((0, holdsACall ? 1 : 0), Count(first.Body));
    }

    /// <summary>
    /// Putting a call in place of one which has been replaced before allocates the call and its arguments, and nothing to find its method again
    /// </summary>
    [TestMethod]
    public void TheMethodOfACallIsFoundOnce()
    {
        var overArrays = (Func<MethodCallExpression, MethodCallExpression?>)typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.SpanCallsOverArrays")!.GetMethod("OverArrays", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate(typeof(Func<MethodCallExpression, MethodCallExpression?>));
        var call = (MethodCallExpression)ContainsTwo;
        var method = overArrays(call)!.Method;
        MethodCallExpression Made()
        {
            var arguments = new Expression[2];
            arguments[0] = ElementsArray;
            arguments[1] = call.Arguments[1];
            return Expression.Call(method, arguments);
        }
        static long AllocatedBy(Func<Expression?> make)
        {
            make();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; ++i)
                make();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        var made = AllocatedBy(Made);
        var replaced = AllocatedBy(() => overArrays(call));
        Assert.IsTrue(replaced <= made, $"{replaced} bytes were allocated putting 100 calls in place, more than the {made} of making them");
    }
}
