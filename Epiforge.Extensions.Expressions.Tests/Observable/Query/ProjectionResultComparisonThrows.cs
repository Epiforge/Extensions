namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A projection whose results throw as they are compared takes a change as the other path does, and follows the next change once they no longer throw
/// </summary>
[TestClass]
public class ProjectionResultComparisonThrows
{
    /// <summary>
    /// Whether the results made with it throw as they are compared
    /// </summary>
    public sealed class Switch
    {
        int on;

        public bool On
        {
            get => Volatile.Read(ref on) != 0;
            set => Volatile.Write(ref on, value ? 1 : 0);
        }
    }

    /// <summary>
    /// A result which throws <see cref="BrittleException"/> as it is compared while its switch is on
    /// </summary>
    public sealed class Brittle(int value, Switch throwing) :
        IEquatable<Brittle>
    {
        public int Value { get; } = value;

        public bool Equals(Brittle? other) =>
            throwing.On ? throw new BrittleException() : other is not null && other.Value == Value;

        public override bool Equals(object? obj) =>
            Equals(obj as Brittle);

        public override int GetHashCode() =>
            Value;

        public override string ToString() =>
            Value.ToString();
    }

    public sealed class BrittleException :
        Exception
    {
        public BrittleException() :
            base("comparing these results throws")
        {
        }
    }

    public sealed class Gate :
        INotifyPropertyChanged
    {
        int value;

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

    static string Caught(Action action)
    {
        try
        {
            action();
            return "nothing";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    static List<string> Take(bool observesElementsDirectly, string change)
    {
        var throwing = new Switch();
        var gate = new Gate();
        var a = new QueryConstructionPastThrows.Fragile(5);
        var b = new QueryConstructionPastThrows.Fragile(3);
        var source = new ObservableRangeCollection<QueryConstructionPastThrows.Fragile>(new[] { a, b, a });
        var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelect(fragile => new Brittle(fragile.Rank + gate.Value, throwing));
        var recorded = new List<string>();
        string Held() =>
            $"[{string.Join(",", query.Select(brittle => brittle?.Value.ToString() ?? "null"))}]";
        string Expected() =>
            $"[{string.Join(",", source.Select(fragile => fragile.Rank + gate.Value))}]";
        void Record(string step, string thrown) =>
            recorded.Add($"{step}: threw {thrown}, fault {query.OperationFault?.GetType().Name ?? "none"}, holds {Held()}, source evaluates to {Expected()}");
        var announced = 0;
        query.CollectionChanged += (_, _) => ++announced;
        try
        {
            throwing.On = true;
            var thrown = change switch
            {
                "element" => Caught(() => a.Rank = 7),
                "single" => Caught(() => b.Rank = 4),
                _ => Caught(() => gate.Value = 1)
            };
            throwing.On = false;
            Record("while comparing throws", thrown);
            recorded.Add($"announced {announced}");
            thrown = change switch
            {
                "element" => Caught(() => a.Rank = 8),
                "single" => Caught(() => b.Rank = 6),
                _ => Caught(() => gate.Value = 2)
            };
            Record("once comparing no longer throws", thrown);
            thrown = Caught(() => b.Rank = 9);
            Record("once another element changed", thrown);
        }
        finally
        {
            throwing.On = false;
            query.Dispose();
            sourceQuery.Dispose();
        }
        recorded.Add($"handlers left on the elements {a.HandlerCount},{b.HandlerCount}");
        return recorded;
    }

    /// <summary>
    /// A projection whose results throw as they are compared, as an element with two occurrences changes, as an element with one does, or as what the selector shares changes, throws to the setter or not, faults or not and holds what it holds as the other path does, and holds what its source does once the results compare again
    /// </summary>
    [TestMethod]
    [DataRow("element")]
    [DataRow("single")]
    [DataRow("shared")]
    public void AProjectionWhoseResultsThrowAsTheyAreComparedTakesAChangeAsTheOtherPathDoes(string change)
    {
        var ordinary = Take(false, change);
        var direct = Take(true, change);
        CollectionAssert.AreEqual(ordinary, direct, $"the paths differ; building an observation of each occurrence: {string.Join("; ", ordinary)} || observing elements itself: {string.Join("; ", direct)}");
    }
}
