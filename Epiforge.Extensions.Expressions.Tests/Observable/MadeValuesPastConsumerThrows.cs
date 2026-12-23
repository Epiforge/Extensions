namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A value the observer makes and is to dispose of is disposed of even where consumer code it calls between making the value and holding it throws
/// </summary>
[TestClass]
public class MadeValuesPastConsumerThrows
{
    public sealed class Ledger :
        INotifyPropertyChanged
    {
        string? name = "a";
        int value = 1;

        public bool DisposeThrows { get; set; }

        public bool EqualsThrows { get; set; }

        /// <summary>
        /// Reads as one, throwing where the value is negative
        /// </summary>
        public int Guarded =>
            value < 0 ? throw new InvalidOperationException("the argument threw") : 1;

        public List<Made> Made { get; } = [];

        public string? Name
        {
            get => name;
            set
            {
                name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Made :
        IDisposable,
        IEquatable<Made>
    {
        string? label;

        public Made(Ledger ledger, int rank)
        {
            Ledger = ledger;
            Rank = rank;
            ledger.Made.Add(this);
        }

        public int Disposals { get; private set; }

        public string? Label
        {
            get => label;
            set => label = value ?? throw new ArgumentNullException(nameof(value));
        }

        public Ledger Ledger { get; }

        public int Rank { get; }

        public static Made From(Ledger ledger, int rank) =>
            new(ledger, rank);

        public static Made operator +(Ledger ledger, Made made) =>
            new(ledger, made.Rank);

        public static Made Pair(Made made, int rank) =>
            new(made.Ledger, made.Rank * rank);

        public void Dispose()
        {
            ++Disposals;
            if (Ledger.DisposeThrows)
                throw new InvalidOperationException("the disposal threw");
        }

        public bool Equals(Made? other) =>
            Ledger.EqualsThrows ? throw new InvalidOperationException("the comparison threw") : other is not null && Rank == other.Rank;

        public override bool Equals(object? obj) =>
            Equals(obj as Made);

        public override int GetHashCode() =>
            Rank;
    }

    static ExpressionObserver Observer(bool useDirectSubscription)
    {
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Ledger), typeof(int));
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription, options);
        observer.UnhandledException += (_, e) => e.Handled = true;
        return observer;
    }

    static string Undisposed(Ledger ledger) =>
        string.Join(", ", ledger.Made.Where(made => made.Disposals != 1).Select(made => $"rank {made.Rank} disposed {made.Disposals} time(s)"));

    /// <summary>
    /// A value made again whose comparison with the value it would replace throws is disposed of once the observation is
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AValueWhoseComparisonThrowsIsDisposedOf(bool useDirectSubscription)
    {
        var observer = Observer(useDirectSubscription);
        var ledger = new Ledger();
        using (var observation = observer.Observe(s => new Made(s, s.Value), ledger))
        {
            if (!useDirectSubscription)
                Assert.AreNotEqual(0, observer.CachedObservableExpressions, "the observation was not built by the graph, so this row does not try what it is for");
            Assert.AreEqual(1, observation.Evaluation.Result!.Rank);
            ledger.EqualsThrows = true;
            try
            {
                ledger.Value = 2;
            }
            catch (Exception)
            {
            }
            ledger.EqualsThrows = false;
            Assert.AreEqual(2, ledger.Made.Count, "the change did not make a value again, so this row does not try what it is for");
        }
        Assert.AreEqual(string.Empty, Undisposed(ledger), "a made value was not disposed of exactly once after the observation was");
    }

    /// <summary>
    /// A constructed value whose member setter throws is disposed of once the observation is
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AValueWhoseMemberSetterThrowsIsDisposedOf(bool useDirectSubscription)
    {
        var observer = Observer(useDirectSubscription);
        var ledger = new Ledger();
        using (var observation = observer.Observe(s => new Made(s, s.Value) { Label = s.Name }, ledger))
        {
            if (!useDirectSubscription)
                Assert.AreNotEqual(0, observer.CachedObservableExpressions, "the observation was not built by the graph, so this row does not try what it is for");
            Assert.AreEqual("a", observation.Evaluation.Result!.Label);
            try
            {
                ledger.Name = null;
            }
            catch (Exception)
            {
            }
            Assert.IsNotNull(observation.Evaluation.Fault, "the setter's throw did not fault the observation, so this row does not try what it is for");
            Assert.IsTrue(ledger.Made.Count >= 2, "the change did not make a value again, so this row does not try what it is for");
        }
        Assert.AreEqual(string.Empty, Undisposed(ledger), "a made value was not disposed of exactly once after the observation was");
    }

    /// <summary>
    /// A value of each kind of expression which makes one, made again, whose comparison with the value it would replace throws is disposed of once, and so are the values made after it
    /// </summary>
    [TestMethod]
    [DataRow("call", false)]
    [DataRow("call", true)]
    [DataRow("initialization", false)]
    [DataRow("initialization", true)]
    [DataRow("operator", false)]
    [DataRow("operator", true)]
    [DataRow("part", false)]
    [DataRow("part", true)]
    public void AValueOfAnyExpressionWhoseComparisonThrowsIsDisposedOf(string kind, bool useDirectSubscription)
    {
        var ledger = new Ledger();
        Expression<Func<Ledger, Made>> lambda = kind switch
        {
            "call" => s => Made.From(s, s.Value),
            "initialization" => s => new Made(s, s.Value) { Label = s.Name },
            "operator" => s => s + new Made(s, s.Value),
            _ => s => Made.Pair(new Made(s, s.Value), s.Guarded)
        };
        using (var observation = Observer(useDirectSubscription).Observe(lambda, ledger))
        {
            Assert.AreEqual(1, observation.Evaluation.Result!.Rank);
            var made = ledger.Made.Count;
            ledger.EqualsThrows = true;
            try
            {
                ledger.Value = 2;
            }
            catch (Exception)
            {
            }
            ledger.EqualsThrows = false;
            Assert.IsTrue(ledger.Made.Count > made, "the change did not make a value again, so this row does not try what it is for");
            ledger.Value = 3;
        }
        Assert.AreEqual(string.Empty, Undisposed(ledger), "a made value was not disposed of exactly once after the observation was");
    }

    /// <summary>
    /// A made value given to a call whose next argument throws is disposed of once the observation is
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AValueWhoseNextArgumentThrowsIsDisposedOf(bool useDirectSubscription)
    {
        var ledger = new Ledger { Value = -1 };
        using (var observation = Observer(useDirectSubscription).Observe(s => Made.Pair(new Made(s, s.Value), s.Guarded), ledger))
        {
            Assert.IsNotNull(observation.Evaluation.Fault, "the argument did not throw, so this row does not try what it is for");
            ledger.Value = 2;
            ledger.Value = -2;
        }
        Assert.AreNotEqual(0, ledger.Made.Count);
        Assert.AreEqual(string.Empty, Undisposed(ledger), "a made value was not disposed of exactly once after the observation was");
    }

    /// <summary>
    /// A value which is not taken since the consumer's code threw, and whose disposal throws in turn, leaves the consumer's exception the one the observation holds or throws, the disposal's being reported
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ADisposalWhichThrowsDoesNotReplaceTheConsumersException(bool comparing, bool useDirectSubscription)
    {
        var observer = Observer(useDirectSubscription);
        var reports = new List<string>();
        observer.UnhandledException += (_, e) => reports.Add(e.Exception.Message);
        var ledger = new Ledger();
        using (var observation = observer.Observe(s => new Made(s, s.Value) { Label = s.Name }, ledger))
        {
            ledger.DisposeThrows = true;
            ledger.EqualsThrows = comparing;
            Exception? thrown = null;
            try
            {
                if (comparing)
                    ledger.Value = 2;
                else
                    ledger.Name = null;
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            ledger.EqualsThrows = false;
            ledger.DisposeThrows = false;
            var seen = thrown ?? observation.Evaluation.Fault;
            if (comparing)
                Assert.AreEqual("the comparison threw", seen?.Message);
            else
                Assert.IsInstanceOfType<ArgumentNullException>(seen);
            CollectionAssert.Contains(reports, "the disposal threw");
        }
        Assert.AreEqual(string.Empty, Undisposed(ledger), "a made value was not disposed of exactly once after the observation was");
    }
}
