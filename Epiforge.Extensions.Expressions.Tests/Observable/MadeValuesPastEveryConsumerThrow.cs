namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// Whichever call of the consumer's code throws as a value is made, initialized or compared, every value the observer made is disposed of exactly once by the time the observation is
/// </summary>
[TestClass]
public class MadeValuesPastEveryConsumerThrow
{
    public sealed class Source :
        INotifyPropertyChanged
    {
        int rank = 1;

        public int Calls { get; private set; }

        public bool IsChosen { get; } = true;

        public List<Made> Made { get; } = [];

        public int Rank
        {
            get
            {
                Call();
                return rank;
            }
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Fresh)));
            }
        }

        public Thing Fresh =>
            new(this, Rank);

        public int ThrowsAt { get; set; } = -1;

        public bool ThrowsOn { get; set; }

        public Thing this[int rank] =>
            new(this, rank);

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Call()
        {
            if (++Calls == ThrowsAt || ThrowsOn && ThrowsAt > 0 && Calls > ThrowsAt)
                throw new InvalidOperationException("thrown on purpose");
        }

        public Thing Make(int rank) =>
            new(this, rank);

        public static Thing MakeOf(Source source, int rank) =>
            new(source, rank);

        public static Thing operator +(Source source, int rank) =>
            new(source, rank);
    }

    /// <summary>
    /// What tells one made value from every other, whose disposals it counts
    /// </summary>
    public sealed class Made
    {
        public int Disposals { get; set; }
    }

    public sealed class Thing :
        IDisposable,
        IEquatable<Thing>
    {
        readonly Made made = new();
        int extra;
        readonly Source source;

        public Thing(Source source, int rank)
        {
            source.Call();
            this.source = source;
            Rank = rank;
            source.Made.Add(made);
        }

        public int Extra
        {
            get => extra;
            set
            {
                source.Call();
                extra = value;
            }
        }

        public int Rank { get; }

        public void Dispose() =>
            ++made.Disposals;

        public bool Equals(Thing? other)
        {
            source.Call();
            return other is not null && Rank == other.Rank && Extra == other.Extra;
        }

        public override bool Equals(object? obj) =>
            Equals(obj as Thing);

        public override int GetHashCode() =>
            Rank;

        public static Thing operator -(Thing thing) =>
            new(thing.source, thing.Rank);
    }

    public readonly struct Structure :
        IDisposable,
        IEquatable<Structure>
    {
        readonly Made made;
        readonly Source source;

        public Structure(Source source, int rank)
        {
            source.Call();
            made = new();
            this.source = source;
            Rank = rank;
            source.Made.Add(made);
        }

        public int Rank { get; }

        public void Dispose() =>
            ++made.Disposals;

        public bool Equals(Structure other)
        {
            source?.Call();
            return Rank == other.Rank;
        }

        public override bool Equals(object? obj) =>
            obj is Structure other && Equals(other);

        public override int GetHashCode() =>
            Rank;
    }

    static IEnumerable<object[]> Rows
    {
        get
        {
            foreach (var kind in new[] { "binary", "call", "coalesce", "conditional", "construction", "index", "initialization", "invocation", "property", "static call", "try", "unary" })
                foreach (var useDirectSubscription in new[] { false, true })
                    foreach (var throwsOn in new[] { false, true })
                        yield return [kind, useDirectSubscription, throwsOn];
        }
    }

    static Expression<Func<Source, Thing?>> LambdaOf(string kind)
    {
        switch (kind)
        {
            case "binary":
                return s => s + s.Rank;
            case "call":
                return s => s.Make(s.Rank);
            case "coalesce":
                return s => s.Make(s.Rank) ?? s.Make(0);
            case "conditional":
                return s => s.IsChosen ? new Thing(s, s.Rank) : null;
            case "construction":
                return s => new Thing(s, s.Rank);
            case "index":
                return s => s[s.Rank];
            case "initialization":
                return s => new Thing(s, s.Rank) { Extra = s.Rank };
            case "invocation":
                {
                    Expression<Func<Source, int, Thing>> body = (s, rank) => new Thing(s, rank);
                    var source = Expression.Parameter(typeof(Source));
                    return Expression.Lambda<Func<Source, Thing?>>(Expression.Invoke(body, source, Expression.Property(source, nameof(Source.Rank))), source);
                }
            case "property":
                return s => s.Fresh;
            case "static call":
                return s => Source.MakeOf(s, s.Rank);
            case "try":
                {
                    Expression<Func<Source, Thing>> body = s => new Thing(s, s.Rank);
                    return Expression.Lambda<Func<Source, Thing?>>(Expression.TryCatch(body.Body, Expression.Catch(typeof(FormatException), Expression.Constant(null, typeof(Thing)))), body.Parameters);
                }
            default:
                return s => -new Thing(s, s.Rank);
        }
    }

    static ExpressionObserver Observer(bool useDirectSubscription)
    {
        var options = new ExpressionObserverOptions();
        options.AddExpressionValueDisposal(() => default(Source)!.Make(0));
        options.AddExpressionValueDisposal(() => default(Source)!.Fresh);
        options.AddExpressionValueDisposal(() => default(Source)![0]);
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription, options);
        observer.UnhandledException += (_, e) => e.Handled = true;
        return observer;
    }

    /// <summary>
    /// Has one call after another of the consumer's code throw, over a first value, one unlike it, one equal to that and another unlike it, yielding what went wrong
    /// </summary>
    static string Sweep<TResult>(Expression<Func<Source, TResult>> lambda, bool useDirectSubscription, bool throwsOn)
    {
        var wrong = new List<string>();
        for (var throwsAt = 1; ; ++throwsAt)
        {
            var source = new Source { ThrowsAt = throwsAt, ThrowsOn = throwsOn };
            using (Observer(useDirectSubscription).Observe(lambda, source))
            {
                foreach (var rank in new[] { 2, 2, 3 })
                    try
                    {
                        source.Rank = rank;
                    }
                    catch (InvalidOperationException)
                    {
                    }
                source.ThrowsAt = source.Calls < throwsAt ? 0 : -1;
                source.Rank = 4;
            }
            if (source.Made.Count(made => made.Disposals != 1) is not 0 and var left)
                wrong.Add($"call {throwsAt}: {left} of {source.Made.Count} not disposed of once ({string.Join(", ", source.Made.Select(made => made.Disposals))})");
            if (source.ThrowsAt == 0)
            {
                Assert.IsTrue(throwsAt > 8, "too few calls of the consumer's code were met, so this row does not try what it is for");
                return string.Join("; ", wrong);
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void EveryMadeValueIsDisposedOfOnce(string kind, bool useDirectSubscription, bool throwsOn) =>
        Assert.AreEqual(string.Empty, Sweep(LambdaOf(kind), useDirectSubscription, throwsOn));

    [TestMethod]
    [DataRow("conditional", false, false)]
    [DataRow("conditional", false, true)]
    [DataRow("conditional", true, false)]
    [DataRow("conditional", true, true)]
    [DataRow("construction", false, false)]
    [DataRow("construction", false, true)]
    [DataRow("construction", true, false)]
    [DataRow("construction", true, true)]
    public void EveryMadeStructureIsDisposedOfOnce(string kind, bool useDirectSubscription, bool throwsOn) =>
        Assert.AreEqual(string.Empty, Sweep<Structure>(kind == "conditional" ? s => s.IsChosen ? new Structure(s, s.Rank) : default : s => new Structure(s, s.Rank), useDirectSubscription, throwsOn));
}
