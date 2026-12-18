namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
public class ObservationWithoutItsTypeArgument
{
    public sealed class Cell :
        INotifyPropertyChanged
    {
        int value;
        string? text;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public string? Text
        {
            get => text;
            set
            {
                text = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class CountingObservation :
        IObservableExpression<int>
    {
        public int EvaluationReads;

        IReadOnlyList<object?> IObservableExpression.Arguments =>
            [7];

        (Exception? Fault, int Result) IObservableExpression<int>.Evaluation
        {
            get
            {
                ++EvaluationReads;
                return (null, 42);
            }
        }

        public bool IsDisposed =>
            false;

        IExpressionObserver IObservableExpression.Observer =>
            throw new NotSupportedException();

        public event EventHandler? Disposed
        {
            add { }
            remove { }
        }

        public event EventHandler? Disposing
        {
            add { }
            remove { }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public event PropertyChangingEventHandler? PropertyChanging
        {
            add { }
            remove { }
        }

        public void Dispose()
        {
        }
    }

    [TestMethod]
    public void TheMembersWhichNeedNoTypeArgumentAreDeclaredWithoutOne()
    {
        var nonGeneric = typeof(IObservableExpression);
        Assert.IsTrue(nonGeneric.IsInterface);
        CollectionAssert.AreEquivalent(new[] { nameof(IObservableExpression.Arguments), nameof(IObservableExpression.Evaluation), nameof(IObservableExpression.Observer) }, nonGeneric.GetProperties().Select(property => property.Name).ToArray());
        CollectionAssert.AreEquivalent(new[] { typeof(IDisposable), typeof(IDisposalStatus), typeof(INotifyDisposed), typeof(INotifyDisposing), typeof(INotifyPropertyChanged), typeof(INotifyPropertyChanging) }, nonGeneric.GetInterfaces());
        Assert.AreEqual(typeof((Exception?, object?)), nonGeneric.GetProperty(nameof(IObservableExpression.Evaluation))!.PropertyType);
        var generic = typeof(IObservableExpression<>);
        CollectionAssert.AreEqual(new[] { nameof(IObservableExpression<int>.Evaluation) }, generic.GetProperties().Select(property => property.Name).ToArray());
        Assert.IsTrue(generic.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Any(method => method.Name.EndsWith("IObservableExpression.get_Evaluation", StringComparison.Ordinal) && !method.IsAbstract));
        foreach (var derived in new[] { typeof(IObservableExpression<,>), typeof(IObservableExpression<,,>), typeof(IObservableExpression<,,,>) })
            Assert.IsFalse(derived.GetProperties().Any(property => property.Name is nameof(IObservableExpression.Arguments) or nameof(IObservableExpression.Observer)), derived.Name);
        Assert.IsTrue(typeof(IObservableExpression).IsAssignableFrom(typeof(IObservableExpression<int>)));
        Assert.IsTrue(typeof(IObservableExpression).IsAssignableFrom(typeof(IObservableExpression<int, int>)));
        Assert.IsTrue(typeof(IObservableExpression).IsAssignableFrom(typeof(IObservableExpression<int, int, int>)));
        Assert.IsTrue(typeof(IObservableExpression).IsAssignableFrom(typeof(IObservableExpression<int, int, int, int>)));
    }

    [TestMethod]
    public void AnImplementationWrittenInTheNewFormReadsCorrectlyThroughEitherInterface()
    {
        var observation = new CountingObservation();
        IObservableExpression nonGeneric = observation;
        IObservableExpression<int> generic = observation;
        CollectionAssert.AreEqual(new object?[] { 7 }, nonGeneric.Arguments.ToArray());
        Assert.AreEqual((null, 42), generic.Evaluation);
        Assert.AreEqual((null, (object?)42), nonGeneric.Evaluation);
    }

    [TestMethod]
    public void TheEvaluationWithoutATypeArgumentReadsTheTypedOneOnce()
    {
        var observation = new CountingObservation();
        _ = ((IObservableExpression)observation).Evaluation;
        Assert.AreEqual(1, observation.EvaluationReads);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AValueTypeResultIsBoxedAndSeenToChangeAtTheSameStepThroughEither(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var cell = new Cell { Value = 3 };
        using var observation = observer.Observe(c => c.Value, cell);
        IObservableExpression nonGeneric = observation;
        Assert.AreEqual((null, (object?)3), nonGeneric.Evaluation);
        var seen = new List<(object?, object?)>();
        observation.PropertyChanged += (_, _) => seen.Add((observation.Evaluation.Result, nonGeneric.Evaluation.Result));
        cell.Value = 4;
        CollectionAssert.AreEqual(new[] { ((object?)4, (object?)4) }, seen);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AReferenceResultIsTheSameInstanceThroughEither(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var cell = new Cell { Text = new string('x', 3) };
        using var observation = observer.Observe(c => c.Text, cell);
        Assert.AreSame(observation.Evaluation.Result, ((IObservableExpression)observation).Evaluation.Result);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFaultIsTheSameInstanceThroughEitherWithTheResultsDefault(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var cell = new Cell();
        using var number = observer.Observe(c => 10 / c.Value, cell);
        using var text = observer.Observe(c => c.Text!.Substring(1), cell);
        var (numberFault, numberResult) = ((IObservableExpression)number).Evaluation;
        Assert.IsInstanceOfType<DivideByZeroException>(numberFault);
        Assert.AreSame(number.Evaluation.Fault, numberFault);
        Assert.AreEqual((object?)0, numberResult);
        var (textFault, textResult) = ((IObservableExpression)text).Evaluation;
        Assert.IsInstanceOfType<NullReferenceException>(textFault);
        Assert.AreSame(text.Evaluation.Fault, textFault);
        Assert.IsNull(textResult);
    }
}
