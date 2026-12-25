namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A change of an element of a filter or projection which reads nothing but its members, where a comparison throws, where it is announced by another sender or by no name, or where the query is disposed of as it is taken, leads to the contents, announcements, faults and reports any other change does
/// </summary>
[TestClass]
public class ChangesOfElementsReadingOnlyTheirMembers
{
    const int poison = 13;

    public sealed class ScoreException :
        Exception;

    public sealed class Score(int value)
    {
        public Action? OnCompared { get; set; }

        public int Value { get; } = value;

        public static bool operator >(Score score, int value) =>
            score.Value == poison ? throw new ScoreException() : score.Value > value;

        public static bool operator <(Score score, int value) =>
            score.Value == poison ? throw new ScoreException() : score.Value < value;

        public override bool Equals(object? obj)
        {
            if (obj is not Score other)
                return false;
            OnCompared?.Invoke();
            other.OnCompared?.Invoke();
            return Value == poison || other.Value == poison ? throw new ScoreException() : other.Value == Value;
        }

        public override int GetHashCode() =>
            Value;

        public override string ToString() =>
            $"{Value}";
    }

    public sealed class Scored(string name, int value) :
        INotifyPropertyChanged
    {
        public int Reads { get; set; }

        public Func<Score>? Reading { get; set; }

        public Score Score
        {
            get
            {
                ++Reads;
                return Reading?.Invoke() ?? new(Value);
            }
        }

        public int Value { get; set; } = value;

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Announce(object? sender, string? propertyName) =>
            PropertyChanged?.Invoke(sender, new(propertyName));

        public override string ToString() =>
            name;
    }

    static string FaultOf(Exception? fault) =>
        fault switch
        {
            null => "none",
            AggregateException aggregate => string.Join("+", aggregate.InnerExceptions.Select(FaultOf)),
            EvaluationFaultException evaluation => $"{evaluation.InnerException!.GetType().Name} of {evaluation.Element}",
            _ => fault.GetType().Name
        };

    /// <summary>
    /// Plays changes against a filter or a projection of two elements, and tells after each what the query holds, what it announced, its fault, what the observer reported and how often each element was read
    /// </summary>
    static string Play(bool projects, params Action<Scored, Scored>[] changes)
    {
        var (a, b) = (new Scored("a", 7), new Scored("b", 8));
        var observer = ElementObservation.Observer(true);
        var told = new List<string>();
        observer.UnhandledException += (_, e) =>
        {
            told.Add($"reported {e.Exception.GetType().Name}");
            e.Handled = true;
        };
        using var source = observer.ObserveReadOnlyList(new ObservableRangeCollection<Scored>([a, b]));
        using var scores = projects ? source.ObserveSelect(scored => scored.Score) : null;
        using var scored = projects ? null : source.ObserveWhere(scored => scored.Score > 5);
        ElementObservation.AssertObserves(projects ? scores! : scored!, true);
        ((INotifyCollectionChanged)(projects ? scores! : scored!)).CollectionChanged += (_, e) => told.Add(ElementObservation.Describe(e));
        var steps = new List<string>();
        foreach (var change in changes)
        {
            told.Clear();
            a.Reads = b.Reads = 0;
            change(a, b);
            var contents = projects ? string.Join(",", scores!.Select(score => score?.ToString() ?? "null")) : string.Join(",", scored!);
            steps.Add($"{contents}; {(told.Count == 0 ? "nothing" : string.Join(" and ", told))}; {FaultOf(projects ? scores!.OperationFault : scored!.OperationFault)}; {a.Reads}, {b.Reads}");
        }
        return string.Join(" | ", steps);
    }

    static Action<Scored, Scored> Of(int value, string? propertyName = nameof(Scored.Score)) =>
        (a, _) =>
        {
            a.Value = value;
            a.Announce(a, propertyName);
        };

    [TestMethod]
    [DataRow(false, "b; Remove new -1 [] old 0 [a]; ScoreException of a; 1, 0 | b; nothing; ScoreException of a; 1, 0 | a,b; Add new 0 [a] old -1 []; none; 1, 0 | a,b; nothing; none; 1, 0 | b; Remove new -1 [] old 0 [a]; none; 1, 0 | b; nothing; ScoreException of a; 1, 0")]
    [DataRow(true, "null,8; Replace new 0 [] old 0 [7]; ScoreException of a; 1, 0 | 13,8; Replace new 0 [13] old 0 []; none; 1, 0 | null,8; Replace new 0 [] old 0 [13]; ScoreException of a; 1, 0 | 7,8; Replace new 0 [7] old 0 []; none; 1, 0 | 1,8; Replace new 0 [1] old 0 [7]; none; 1, 0 | null,8; Replace new 0 [] old 0 [1]; ScoreException of a; 1, 0")]
    public void AComparisonWhichThrowsFaultsItsElementUntilItNoLongerDoes(bool projects, string expected) =>
        Assert.AreEqual(expected, Play(projects, Of(poison), Of(poison), Of(7), Of(7), Of(1), Of(poison)));

    [TestMethod]
    [DataRow(false, null, "a,b; nothing; none; 1, 0 | b; Remove new -1 [] old 0 [a]; none; 1, 0 | b; nothing; none; 0, 0")]
    [DataRow(false, "", "a,b; nothing; none; 1, 0 | b; Remove new -1 [] old 0 [a]; none; 1, 0 | b; nothing; none; 0, 0")]
    [DataRow(true, null, "7,8; nothing; none; 1, 0 | 1,8; Replace new 0 [1] old 0 [7]; none; 1, 0 | 1,8; nothing; none; 0, 0")]
    [DataRow(true, "", "7,8; nothing; none; 1, 0 | 1,8; Replace new 0 [1] old 0 [7]; none; 1, 0 | 1,8; nothing; none; 0, 0")]
    public void AChangeOfNoNameIsOfEveryMember(bool projects, string? propertyName, string expected) =>
        Assert.AreEqual(expected, Play(projects, Of(7, propertyName), Of(1, propertyName), Of(9, nameof(Scored.Value))));

    /// <summary>
    /// An element announces changes of both with the other as the sender, with an object which is not an element, and with none
    /// </summary>
    [TestMethod]
    [DataRow(false, "a,b; nothing; none; 0, 1 | a; Remove new -1 [] old 1 [b]; none; 0, 1 | a; nothing; none; 0, 0 | a; nothing; none; 0, 0 | ; Remove new -1 [] old 0 [a]; none; 1, 1")]
    [DataRow(true, "7,8; nothing; none; 0, 1 | 7,1; Replace new 1 [1] old 1 [8]; none; 0, 1 | 7,1; nothing; none; 0, 0 | 7,1; nothing; none; 0, 0 | 3,3; Replace new 0 [3] old 0 [7] and Replace new 1 [3] old 1 [1]; none; 1, 1")]
    public void AChangeIsOfTheElementWhichIsItsSender(bool projects, string expected)
    {
        static Action<Scored, Scored> From(Func<Scored, object?> sender, int value) =>
            (a, b) =>
            {
                a.Value = b.Value = value;
                a.Announce(sender(b), nameof(Scored.Score));
            };
        Assert.AreEqual(expected, Play(projects, From(b => b, 8), From(b => b, 1), From(_ => new(), 2), From(_ => new Scored("c", 9), 2), From(_ => null, 3)));
    }

    /// <summary>
    /// Has a query disposed of as it takes a change which moves its result, by the getter it reads or by the comparison of its result, and yields the query with what the evaluation came to
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (object Query, WeakReference Yielded) DisposedOfAsItTakesAChange(ObservableRangeCollection<Scored> elements, CollectionObserver observer, string what)
    {
        var element = elements[0];
        var source = observer.ObserveReadOnlyList(elements);
        var yielded = new WeakReference(null);
        IDisposable query = what == "a filter's getter" ? source.ObserveWhere(scored => scored.Score > 5) : source.ObserveSelect(scored => scored.Score);
        ElementObservation.AssertObserves(query, true);
        element.Reading = () =>
        {
            element.Reading = null;
            if (what == "a filter's getter")
            {
                query.Dispose();
                var thrown = new ScoreException();
                yielded.Target = thrown;
                throw thrown;
            }
            var score = new Score(9);
            yielded.Target = score;
            if (what == "a projection's getter")
                query.Dispose();
            else
                score.OnCompared = query.Dispose;
            return score;
        };
        element.Announce(element, nameof(Scored.Score));
        source.Dispose();
        return (query, yielded);
    }

    [TestMethod]
    [DataRow("a filter's getter")]
    [DataRow("a projection's getter")]
    [DataRow("a projection's comparison")]
    public void AQueryDisposedOfAsItTakesAChangeKeepsNothingOfIt(string what)
    {
        var elements = new ObservableRangeCollection<Scored>([new("a", 7)]);
        var observer = ElementObservation.Observer(true);
        var (query, yielded) = DisposedOfAsItTakesAChange(elements, observer, what);
        for (var i = 0; i < 3 && yielded.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(yielded.IsAlive, "the query kept what the evaluation came to though it was disposed of");
        elements[0].Reads = 0;
        elements[0].Announce(elements[0], nameof(Scored.Score));
        Assert.AreEqual(0, elements[0].Reads, "the query was not disposed of");
        GC.KeepAlive(query);
    }
}
