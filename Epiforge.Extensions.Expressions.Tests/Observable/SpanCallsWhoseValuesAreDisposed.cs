namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// The disposal of what a call over an array yields, which is an element of it, where the consumer registered the method C# made the call of, a method of <see cref="MemoryExtensions"/> where the running framework has it and of <see cref="Enumerable"/> where it does not
/// </summary>
[TestClass]
public class SpanCallsWhoseValuesAreDisposed
{
    public sealed class Made(int number) :
        IComparable<Made>,
        IDisposable
    {
        readonly int number = number;

        public int Disposals;

        public int CompareTo(Made? other) =>
            other is null ? 1 : number.CompareTo(other.number);

        public void Dispose() =>
            ++Disposals;
    }

    static MethodInfo MethodFor(string name, bool compares) =>
        (typeof(MemoryExtensions).GetMethods().SingleOrDefault(method => method.Name == name && method.GetParameters().Length == (compares ? 2 : 1))
            ?? typeof(Enumerable).GetMethods().Single(method => method.Name == name && method.ReturnType.IsGenericMethodParameter && method.GetGenericArguments().Length == 1 && method.GetParameters().Length == (compares ? 2 : 1))).MakeGenericMethod(typeof(Made));

    static Expression Call(MethodInfo method, Expression array)
    {
        var over = method.DeclaringType == typeof(MemoryExtensions) ? Expression.Call(typeof(ReadOnlySpan<Made>).GetMethod("op_Implicit", [typeof(Made[])])!, array) : array;
        return method.GetParameters().Length == 2 ? Expression.Call(method, over, Expression.Constant(null, typeof(IComparer<Made>))) : Expression.Call(method, over);
    }

    static IEnumerable<object[]> Rows() =>
        from name in new[] { "Max", "Min" }
        from compares in new[] { false, true }
        from registered in new[] { "closed", "definition", "twice", "closed and definition", "removed", "removed, then again", "none" }
        select new object[] { name, compares, registered };

    /// <summary>
    /// Registers a call for disposal, yielding whether what it yields is then to be disposed of
    /// </summary>
    static bool Register(ExpressionObserverOptions options, Expression<Func<Made>> example, string registered)
    {
        switch (registered)
        {
            case "closed":
                Assert.IsTrue(options.AddExpressionValueDisposal(example));
                return true;
            case "definition":
                Assert.IsTrue(options.AddExpressionValueDisposal(example, true));
                return true;
            case "twice":
                Assert.IsTrue(options.AddExpressionValueDisposal(example));
                Assert.IsFalse(options.AddExpressionValueDisposal(example));
                return true;
            case "closed and definition":
                Assert.IsTrue(options.AddExpressionValueDisposal(example));
                Assert.IsTrue(options.AddExpressionValueDisposal(example, true));
                return true;
            case "removed":
                Assert.IsTrue(options.AddExpressionValueDisposal(example));
                Assert.IsTrue(options.RemoveExpressionValueDisposal(example));
                Assert.IsFalse(options.RemoveExpressionValueDisposal(example));
                return false;
            case "removed, then again":
                Assert.IsTrue(options.AddExpressionValueDisposal(example));
                Assert.IsTrue(options.RemoveExpressionValueDisposal(example));
                Assert.IsTrue(options.AddExpressionValueDisposal(example));
                return true;
            case "none":
                return false;
            default:
                throw new ArgumentOutOfRangeException(nameof(registered));
        }
    }

    /// <summary>
    /// Each value the call yielded is disposed of once as it is replaced or let go of, and nothing else is, where the call is registered, as the options and the observer say, and nothing is where it is not or no longer is, however it is observed
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void WhatACallYieldsIsDisposedOfAsRegistered(string name, bool compares, string registered)
    {
        var method = MethodFor(name, compares);
        var example = Expression.Lambda<Func<Made>>(Call(method, Expression.Constant(Array.Empty<Made>())));
        var holder = Expression.Parameter(typeof(SpanCallsOverArrays.Holder<Made>), "holder");
        var isCalled = Expression.Parameter(typeof(bool), "isCalled");
        var call = Call(method, Expression.Property(holder, nameof(SpanCallsOverArrays.Holder<Made>.Array)));
        var ofOne = Expression.Lambda<Func<SpanCallsOverArrays.Holder<Made>, Made>>(call, holder);
        var ofTwo = Expression.Lambda<Func<SpanCallsOverArrays.Holder<Made>, bool, Made>>(Expression.Condition(isCalled, call, Expression.Default(typeof(Made))), holder, isCalled);
        var yielded = name is "Max" ? 2 : 0;
        foreach (var accelerated in new[] { true, false })
            foreach (var observesElementsDirectly in new[] { false, true })
                foreach (var shape in new[] { "no argument", "one argument", "two arguments", "query" })
                {
                    var where = $"{shape}, accelerated {accelerated}, elements directly {observesElementsDirectly}";
                    var options = new ExpressionObserverOptions { DisposeStaticMethodReturnValues = false, ObservesElementsDirectly = observesElementsDirectly, UseObservationAcceleration = accelerated };
                    var isDisposed = Register(options, example, registered);
                    var observer = new ExpressionObserver(options);
                    Assert.AreEqual(isDisposed, options.IsExpressionValueDisposed(example), where);
                    Assert.AreEqual(isDisposed, observer.IsExpressionValueDisposed(example), where);
                    var first = new[] { new Made(1), new Made(2), new Made(3) };
                    var second = new[] { new Made(4), new Made(5), new Made(6) };
                    var subject = new SpanCallsOverArrays.Holder<Made> { Array = first };
                    void AssertDisposals(Made[] made, bool isLetGoOf)
                    {
                        for (var i = 0; i < made.Length; ++i)
                            Assert.AreEqual(isDisposed && isLetGoOf && i == yielded ? 1 : 0, made[i].Disposals, $"{where}, element {i} of the {(ReferenceEquals(made, first) ? "first" : "second")}");
                    }
                    void Change(Func<Made> yields)
                    {
                        Assert.AreSame(first[yielded], yields(), where);
                        AssertDisposals(first, false);
                        subject.Array = second;
                        Assert.AreSame(second[yielded], yields(), where);
                        AssertDisposals(first, true);
                        AssertDisposals(second, false);
                    }
                    switch (shape)
                    {
                        case "no argument":
                            using (var observation = observer.Observe(Expression.Lambda<Func<Made>>(Call(method, Expression.Property(Expression.Constant(subject), nameof(SpanCallsOverArrays.Holder<Made>.Array))))))
                                Change(() => observation.Evaluation.Result);
                            break;
                        case "one argument":
                            using (var observation = observer.Observe(ofOne, subject))
                                Change(() => observation.Evaluation.Result);
                            break;
                        case "two arguments":
                            using (var observation = observer.Observe(ofTwo, subject, true))
                                Change(() => observation.Evaluation.Result);
                            break;
                        default:
                            using (var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableRangeCollection<SpanCallsOverArrays.Holder<Made>>([subject])))
                            using (var selected = source.ObserveSelect(ofOne))
                                Change(() => selected[0]);
                            break;
                    }
                    AssertDisposals(first, true);
                    AssertDisposals(second, true);
                }
    }
}
