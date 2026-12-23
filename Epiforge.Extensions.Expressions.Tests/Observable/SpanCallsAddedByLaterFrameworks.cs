namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// The calls of <see cref="MemoryExtensions"/> over arrays which .NET 11 added, observed with the answers its own methods give: through those methods where the running framework has them, and through the calls put in their place where it does not
/// </summary>
[TestClass]
public class SpanCallsAddedByLaterFrameworks
{
    /// <summary>
    /// The methods as .NET 11 declares them
    /// </summary>
    static class Added
    {
        public static bool ContainsAnyWhiteSpace(ReadOnlySpan<char> span) =>
            throw new NotSupportedException();

        public static int IndexOfAnyExceptWhiteSpace(ReadOnlySpan<char> span) =>
            throw new NotSupportedException();

        public static int IndexOfAnyWhiteSpace(ReadOnlySpan<char> span) =>
            throw new NotSupportedException();

        public static int LastIndexOfAnyExceptWhiteSpace(ReadOnlySpan<char> span) =>
            throw new NotSupportedException();

        public static int LastIndexOfAnyWhiteSpace(ReadOnlySpan<char> span) =>
            throw new NotSupportedException();

        public static T? Max<T>(ReadOnlySpan<T> span) =>
            throw new NotSupportedException();

        public static T? Max<T>(ReadOnlySpan<T> span, IComparer<T>? comparer) =>
            throw new NotSupportedException();

        public static T? Min<T>(ReadOnlySpan<T> span) =>
            throw new NotSupportedException();

        public static T? Min<T>(ReadOnlySpan<T> span, IComparer<T>? comparer) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// A value ordered by its rank alone, so that which of several tied values is given shows
    /// </summary>
    public readonly record struct Ranked(int Rank, int Number) :
        IComparable<Ranked>
    {
        public int CompareTo(Ranked other) =>
            Rank.CompareTo(other.Rank);
    }

    delegate TResult Of<T, TResult>(ReadOnlySpan<T> array);
    delegate TResult Of<T, TArgument, TResult>(ReadOnlySpan<T> array, TArgument argument);

    static readonly Func<MethodInfo, MethodInfo?> findOverArrays = (Func<MethodInfo, MethodInfo?>)typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.SpanCallsOverArrays")!.GetMethod("FindOverArrays", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate(typeof(Func<MethodInfo, MethodInfo?>));

    static MethodInfo AddedMethod(string name, bool compares) =>
        typeof(Added).GetMethods(BindingFlags.Public | BindingFlags.Static).Single(method => method.Name == name && method.GetParameters().Length == (compares ? 2 : 1));

    /// <summary>
    /// The method of the running framework, or <c>null</c> where it has none
    /// </summary>
    static MethodInfo? OfTheFramework(MethodInfo added) =>
        typeof(MemoryExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static).SingleOrDefault(method => method.ToString() == added.ToString());

    static MethodInfo Closed<T>(MethodInfo method) =>
        method.IsGenericMethodDefinition ? method.MakeGenericMethod(typeof(T)) : method;

    static MethodInfo PutInPlaceOf(MethodInfo added)
    {
        var putInPlace = findOverArrays(added);
        Assert.IsNotNull(putInPlace, $"no call is put in the place of {added}");
        return putInPlace;
    }

    /// <summary>
    /// A call over an array, of the running framework's own method where it has it
    /// </summary>
    static Expression Call<T>(MethodInfo added, Expression array, IComparer<T>? comparer)
    {
        var ofTheFramework = OfTheFramework(added);
        var over = ofTheFramework is null ? array : Expression.Call(typeof(ReadOnlySpan<T>).GetMethod("op_Implicit", [typeof(T[])])!, array);
        var method = Closed<T>(ofTheFramework ?? PutInPlaceOf(added));
        return added.GetParameters().Length == 2 ? Expression.Call(method, over, Expression.Constant(comparer, typeof(IComparer<T>))) : Expression.Call(method, over);
    }

    /// <summary>
    /// What a value is, down to which of several equal ones: the bits of a number, the instance of an object
    /// </summary>
    static object? Identity(object? value) =>
        value is double number ? BitConverter.DoubleToInt64Bits(number) : value;

    static void AssertIs(object? expected, object? actual, string where)
    {
        if (expected is string or null || expected.GetType() == typeof(object))
            Assert.AreSame(expected, actual, where);
        else
            Assert.AreEqual(Identity(expected), Identity(actual), where);
    }

    /// <summary>
    /// Asserts what an evaluation gave: a value, or a fault of the type expected in its place, with the message the framework's own method gives it where there is one
    /// </summary>
    static void AssertGave(object? expected, string? message, Exception? fault, object? result, string where)
    {
        if (expected is Type type)
        {
            Assert.AreEqual(type, fault?.GetType(), $"{where}: {fault}");
            if (message is not null)
                Assert.AreEqual(message, fault!.Message, where);
            return;
        }
        Assert.IsNull(fault, $"{where}: {fault}");
        AssertIs(expected, result, where);
    }

    static (Exception? Fault, object? Result) OutcomeOf<TResult>(Func<TResult> call)
    {
        try
        {
            return (null, call());
        }
        catch (Exception ex)
        {
            return (ex, null);
        }
    }

    static (Exception? Fault, object? Result) CallItself<T, TResult>(MethodInfo ofTheFramework, T[]? array, IComparer<T>? comparer) =>
        OutcomeOf(() => ofTheFramework.GetParameters().Length == 2
            ? ((Of<T, IComparer<T>?, TResult>)Closed<T>(ofTheFramework).CreateDelegate(typeof(Of<T, IComparer<T>?, TResult>)))(array, comparer)
            : ((Of<T, TResult>)Closed<T>(ofTheFramework).CreateDelegate(typeof(Of<T, TResult>)))(array));

    /// <summary>
    /// Asserts that a method gives what is expected for each array, a type standing for an exception of it, as called itself where the framework has it, and as observed by a lambda of no argument, of one, of two and by a query, each new and as the array changes, whichever way it is observed
    /// </summary>
    static void AssertObserved<T, TResult>(string name, bool compares, IComparer<T>? comparer, params (T[]? Array, object? Expected)[] steps)
    {
        var added = AddedMethod(name, compares);
        var holder = Expression.Parameter(typeof(SpanCallsOverArrays.Holder<T>), "holder");
        var isCalled = Expression.Parameter(typeof(bool), "isCalled");
        var call = Call(added, Expression.Property(holder, nameof(SpanCallsOverArrays.Holder<T>.Array)), comparer);
        var ofOne = Expression.Lambda<Func<SpanCallsOverArrays.Holder<T>, TResult>>(call, holder);
        var ofTwo = Expression.Lambda<Func<SpanCallsOverArrays.Holder<T>, bool, TResult>>(Expression.Condition(isCalled, call, Expression.Default(typeof(TResult))), holder, isCalled);
        var messages = new string?[steps.Length];
        if (OfTheFramework(added) is { } ofTheFramework)
            for (var i = 0; i < steps.Length; ++i)
            {
                var (fault, result) = CallItself<T, TResult>(ofTheFramework, steps[i].Array, comparer);
                messages[i] = fault?.Message;
                AssertGave(steps[i].Expected, null, fault, result, $"{added} itself, step {i}");
            }
        foreach (var accelerated in new[] { true, false })
            foreach (var observesElementsDirectly in new[] { false, true })
                for (var first = 0; first < steps.Length; ++first)
                {
                    var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = accelerated, ObservesElementsDirectly = observesElementsDirectly });
                    var subject = new SpanCallsOverArrays.Holder<T> { Array = steps[first].Array };
                    var ofItself = Expression.Lambda<Func<TResult>>(Call(added, Expression.Property(Expression.Constant(subject), nameof(SpanCallsOverArrays.Holder<T>.Array)), comparer));
                    using var none = observer.Observe(ofItself);
                    using var one = observer.Observe(ofOne, subject);
                    using var two = observer.Observe(ofTwo, subject, true);
                    using var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<SpanCallsOverArrays.Holder<T>>([subject]));
                    using var selected = source.ObserveSelect(ofOne);
                    void AssertEach(int step)
                    {
                        var (_, expected) = steps[step];
                        var where = $"{added}, accelerated {accelerated}, elements directly {observesElementsDirectly}, first {first}, step {step}";
                        AssertGave(expected, messages[step], none.Evaluation.Fault, none.Evaluation.Result, $"no argument, {where}");
                        AssertGave(expected, messages[step], one.Evaluation.Fault, one.Evaluation.Result, $"one argument, {where}");
                        AssertGave(expected, messages[step], two.Evaluation.Fault, two.Evaluation.Result, $"two arguments, {where}");
                        Assert.AreEqual(expected is Type, selected.OperationFault is not null, $"query, {where}: {selected.OperationFault}");
                        if (expected is not Type)
                            AssertIs(expected, selected[0], $"query, {where}");
                    }
                    AssertEach(first);
                    var next = (first + 1) % steps.Length;
                    if (steps[first].Expected is Type || !Equals(steps[first].Expected, steps[next].Expected))
                    {
                        subject.Array = steps[next].Array;
                        AssertEach(next);
                    }
                }
    }

    /// <summary>
    /// Asserts what the methods for the greatest and the least give, with no comparer, with none given to those which take one, and with the default one given
    /// </summary>
    static void AssertExtremes<T>(params (T[]? Array, object? Greatest, object? Least)[] steps)
    {
        foreach (var (compares, comparer) in new (bool, IComparer<T>?)[] { (false, null), (true, null), (true, Comparer<T>.Default) })
            AssertExtremesBy(compares, comparer, steps);
    }

    static void AssertExtremesBy<T>(bool compares, IComparer<T>? comparer, params (T[]? Array, object? Greatest, object? Least)[] steps)
    {
        AssertObserved<T, T>("Max", compares, comparer, [.. steps.Select(step => (step.Array, step.Greatest))]);
        AssertObserved<T, T>("Min", compares, comparer, [.. steps.Select(step => (step.Array, step.Least))]);
    }

    static readonly Type noElements = typeof(InvalidOperationException);

    static IEnumerable<object[]> Signatures() =>
        typeof(Added).GetMethods(BindingFlags.Public | BindingFlags.Static).Select(method => new object[] { method.Name, method.GetParameters().Length == 2 });

    /// <summary>
    /// A call is found for each of the methods, which are as the running framework has them where it has any of them
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Signatures))]
    public void EachHasACallPutInItsPlace(string name, bool compares)
    {
        var added = AddedMethod(name, compares);
        var putInPlace = PutInPlaceOf(added);
        Assert.AreEqual(name, putInPlace.Name);
        Assert.AreEqual(added.ReturnType.Name, putInPlace.ReturnType.Name);
        Assert.IsTrue(putInPlace.GetParameters()[0].ParameterType.IsArray);
        Assert.AreEqual(Environment.Version.Major >= 11, OfTheFramework(added) is not null);
    }

    /// <summary>
    /// Methods a later framework could add beside those, whose other parameters no call put in place has
    /// </summary>
    static class AddedLater
    {
        public static T? Max<T>(ReadOnlySpan<T> span, params T[] others) =>
            throw new NotSupportedException();

        public static T? Max<T>(ReadOnlySpan<T> span, params IComparer<T>[] comparers) =>
            throw new NotSupportedException();

        public static T? Min<T>(ReadOnlySpan<T> span, out T greatest) =>
            throw new NotSupportedException();

        public static bool Contains<T>(ReadOnlySpan<T> span, T value, params T[] others)
            where T : IEquatable<T> =>
            throw new NotSupportedException();
    }

    static IEnumerable<object[]> LaterSignatures() =>
        typeof(AddedLater).GetMethods(BindingFlags.Public | BindingFlags.Static).Select(method => new object[] { method.ToString()! });

    /// <summary>
    /// A method no call put in place takes the parameters of has none, whatever its parameters are, rather than a fault
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(LaterSignatures))]
    public void AMethodWithOtherParametersHasNone(string signature) =>
        Assert.IsNull(findOverArrays(typeof(AddedLater).GetMethods(BindingFlags.Public | BindingFlags.Static).Single(method => method.ToString() == signature)));

    /// <summary>
    /// Whole numbers, of arrays short and long enough to be compared many at once, and for which no array and an empty one are a fault
    /// </summary>
    [TestMethod]
    public void TheExtremesOfWholeNumbersAreObserved()
    {
        AssertExtremes<int>(([3, 9, 5], 9, 3), (null, noElements, noElements), ([-7], -7, -7), ([], noElements, noElements), ([.. Enumerable.Range(1, 100), -1, 200], 200, -1), ([200, -1, .. Enumerable.Range(1, 100)], 200, -1), ([int.MinValue, int.MaxValue], int.MaxValue, int.MinValue));
        AssertExtremes<char>((['b', '\uffff', 'a'], '\uffff', 'a'), (null, noElements, noElements));
        AssertExtremes<DayOfWeek>(([DayOfWeek.Monday, DayOfWeek.Friday, DayOfWeek.Sunday], DayOfWeek.Friday, DayOfWeek.Sunday), ([], noElements, noElements));
    }

    /// <summary>
    /// NaN is less than every other number and the first of several is given
    /// </summary>
    [TestMethod]
    public void TheExtremesOfFloatingNumbersAreObserved()
    {
        var nan = BitConverter.Int64BitsToDouble(0x7ff8000000000001);
        var otherNaN = BitConverter.Int64BitsToDouble(0x7ff8000000000002);
        AssertExtremes<double>(([1.5, -2.5, 0.5], 1.5, -2.5), ([nan, 2, otherNaN, 3], 3.0, nan), ([2, otherNaN, nan, 1], 2.0, otherNaN), ([nan, otherNaN], nan, nan), ([], noElements, noElements), (null, noElements, noElements), ([double.NegativeInfinity, double.PositiveInfinity], double.PositiveInfinity, double.NegativeInfinity));
    }

    /// <summary>
    /// Of a zero with a sign and one without the first is given by the call put in place, as by the framework's own, called rather than observed since an observation tells no such zeros apart
    /// </summary>
    [TestMethod]
    [DataRow("Max")]
    [DataRow("Min")]
    public void TheFirstOfTwoZerosIsGiven(string name)
    {
        foreach (var array in new double[][] { [0.0, -0.0], [-0.0, 0.0] })
        {
            var added = AddedMethod(name, false);
            var addedByComparer = AddedMethod(name, true);
            AssertIs(array[0], ((Func<double[]?, double>)Closed<double>(PutInPlaceOf(added)).CreateDelegate(typeof(Func<double[]?, double>)))(array), name);
            foreach (var comparer in new[] { null, Comparer<double>.Default })
            {
                AssertIs(array[0], ((Func<double[]?, IComparer<double>?, double>)Closed<double>(PutInPlaceOf(addedByComparer)).CreateDelegate(typeof(Func<double[]?, IComparer<double>?, double>)))(array, comparer), name);
                if (OfTheFramework(addedByComparer) is { } ofTheFramework)
                    AssertGave(array[0], null, null, CallItself<double, double>(ofTheFramework, array, comparer).Result, $"{name} itself");
            }
        }
    }

    /// <summary>
    /// Elements which are null are passed over, and where there are no others, or no array, the answer is null
    /// </summary>
    [TestMethod]
    public void TheExtremesAmongNullElementsAreObserved()
    {
        AssertExtremes<string>(([null!, "b", null!, "c", "a", null!], "c", "a"), (null, null, null), (["b"], "b", "b"), ([], null, null), ([null!, null!], null, null));
        AssertExtremes<int?>(([null, 3, null, 1], 3, 1), (null, null, null), ([2], 2, 2), ([], null, null), ([null, null], null, null));
    }

    /// <summary>
    /// The first of several tied elements is given
    /// </summary>
    [TestMethod]
    public void TheFirstOfTiedExtremesIsObserved()
    {
        AssertExtremes<Ranked>(([new(1, 0), new(2, 1), new(2, 2), new(1, 3)], new Ranked(2, 1), new Ranked(1, 0)), ([new(2, 4), new(1, 5), new(1, 6), new(2, 7)], new Ranked(2, 4), new Ranked(1, 5)), ([], noElements, noElements));
        var upper = new string('B', 1);
        var lower = new string('b', 1);
        AssertExtremesBy<string>(true, StringComparer.OrdinalIgnoreCase, (["a", upper, lower, "A"], upper, "a"), (["A", lower, upper, "a"], lower, "A"));
    }

    /// <summary>
    /// Elements which cannot be compared are a fault once there are two to compare, and an array of a more derived type than the one it is held as gives what it holds
    /// </summary>
    [TestMethod]
    public void TheExtremesOfObjectsAreObserved()
    {
        var only = new object();
        AssertExtremes<object>(([only], only, only), ([new object(), new object()], typeof(ArgumentException), typeof(ArgumentException)), ([null!, only], only, only), (new string[] { "b", null!, "a", "c" }, "c", "a"), (new string[] { }, null, null));
    }

    /// <summary>
    /// A comparer is given no element which is null and nothing where there is only one element, what it throws is the fault as it is, and any number it returns above or below zero counts
    /// </summary>
    [TestMethod]
    public void TheExtremesByAComparerAreObserved()
    {
        AssertExtremesBy<int>(true, Comparer<int>.Create(static (x, y) => y.CompareTo(x)), ([3, 9, 5], 3, 9), ([], noElements, noElements), (null, noElements, noElements), ([.. Enumerable.Range(1, 100)], 1, 100));
        AssertExtremesBy<int>(true, Comparer<int>.Create(static (x, y) => x < y ? int.MinValue : x > y ? int.MaxValue : 0), ([3, 9, 5], 9, 3));
        AssertExtremesBy<string>(true, Comparer<string>.Create(static (x, y) => x is null || y is null ? throw new FormatException("null") : StringComparer.Ordinal.Compare(y, x)), ([null!, "b", null!, "c", "a"], "a", "c"), ([null!, null!], null, null), (null, null, null));
        AssertExtremesBy<int>(true, Comparer<int>.Create(static (x, y) => throw new FormatException("compared")), ([7], 7, 7), ([1, 2], typeof(FormatException), typeof(FormatException)));
        AssertExtremesBy<double>(true, Comparer<double>.Create(static (x, y) => 0), ([double.NaN, 1.0], double.NaN, double.NaN), ([1.0, double.NaN], 1.0, 1.0));
    }

    static object Searched(string name, char[] array)
    {
        var first = -1;
        var last = -1;
        var seeksOthers = name.Contains("Except", StringComparison.Ordinal);
        for (var i = 0; i < array.Length; ++i)
            if (char.IsWhiteSpace(array[i]) != seeksOthers)
            {
                first = first < 0 ? i : first;
                last = i;
            }
        return name.StartsWith("Contains", StringComparison.Ordinal) ? first >= 0 : name.StartsWith("Last", StringComparison.Ordinal) ? last : first;
    }

    /// <summary>
    /// The searches for white space, and for anything else, give what looking at each character gives, nothing being found in no array or an empty one
    /// </summary>
    [TestMethod]
    [DataRow("ContainsAnyWhiteSpace")]
    [DataRow("IndexOfAnyExceptWhiteSpace")]
    [DataRow("IndexOfAnyWhiteSpace")]
    [DataRow("LastIndexOfAnyExceptWhiteSpace")]
    [DataRow("LastIndexOfAnyWhiteSpace")]
    public void TheSearchesForWhiteSpaceAreObserved(string name)
    {
        (char[]?, object?)[] steps = [.. new[] { null, "", "a", " ", "ab\t", " a b ", "\u2003\u3000\u0085", "\u200b\u180e\ufeff", new string('a', 100) + '\u00a0', new string(' ', 100) + "a " }.Select(text => (text?.ToCharArray(), (object?)Searched(name, text?.ToCharArray() ?? [])))];
        if (name.StartsWith("Contains", StringComparison.Ordinal))
            AssertObserved<char, bool>(name, false, null, steps);
        else
            AssertObserved<char, int>(name, false, null, steps);
    }

    /// <summary>
    /// The calls put in place take every character for white space which the framework does, and no other
    /// </summary>
    [TestMethod]
    public void EveryCharacterIsWhiteSpaceWhereTheFrameworkHasItSo()
    {
        var contains = (Func<char[]?, bool>)PutInPlaceOf(AddedMethod("ContainsAnyWhiteSpace", false)).CreateDelegate(typeof(Func<char[]?, bool>));
        var ofOthers = (Func<char[]?, int>)PutInPlaceOf(AddedMethod("IndexOfAnyExceptWhiteSpace", false)).CreateDelegate(typeof(Func<char[]?, int>));
        var ofTheFramework = OfTheFramework(AddedMethod("ContainsAnyWhiteSpace", false)) is { } method ? (Of<char, bool>)method.CreateDelegate(typeof(Of<char, bool>)) : null;
        for (var character = 0; character <= char.MaxValue; ++character)
        {
            var array = new[] { (char)character };
            var isWhiteSpace = char.IsWhiteSpace((char)character);
            Assert.AreEqual(isWhiteSpace, contains(array), $"U+{character:X4}");
            Assert.AreEqual(isWhiteSpace ? -1 : 0, ofOthers(array), $"U+{character:X4}");
            if (ofTheFramework is not null)
                Assert.AreEqual(isWhiteSpace, ofTheFramework(array), $"U+{character:X4}, the framework's own");
        }
    }
}
