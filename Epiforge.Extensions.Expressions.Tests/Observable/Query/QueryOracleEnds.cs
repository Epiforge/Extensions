namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The single-value queries built at the end of a play, over the query it checks: whether it holds anything, how many it holds, whether all it holds satisfy a predicate, the first and the last it holds, and the sum, the average, the least and the greatest of what each of two projections makes of them, of which one faults for some; each is judged at rest against what the query under it holds then, which for <c>All</c> is a filter by the predicate's negation and for the totals a projection, all judged likewise against what the checked query holds, so that what is wrong is named by the query which is wrong and by none built over it
/// </summary>
/// <remarks>
/// A query under an end which faults owes the end a fault, and its value is judged against nothing; an end which needs an element where there is none owes a fault as well
/// </remarks>
sealed class OracleEnds<T> :
    IDisposable
    where T : notnull
{
    /// <summary>
    /// A projection of what the checked query holds and the four totals of it
    /// </summary>
    sealed class Totals
    {
        public Totals(OracleEnds<T> ends, string suffix, Expression<Func<T, int>> selector)
        {
            this.ends = ends;
            this.suffix = suffix;
            compiled = selector.Compile();
            projection = ends.Keep(ends.query.ObserveSelect(selector));
            sum = ends.Keep(ends.query.ObserveSum(selector));
            average = ends.Keep(ends.query.ObserveAverage(selector));
            min = ends.Keep(ends.query.ObserveMin(selector));
            max = ends.Keep(ends.query.ObserveMax(selector));
        }

        readonly IObservableScalarQuery<int> average;
        readonly Func<T, int> compiled;
        readonly OracleEnds<T> ends;
        readonly IObservableScalarQuery<int> max;
        readonly IObservableScalarQuery<int> min;
        readonly IObservableCollectionQuery<int> projection;
        readonly string suffix;
        readonly IObservableScalarQuery<int> sum;

        public void Rest(int step, List<T> held, Exception? fault)
        {
            List<int> owed = [];
            foreach (var item in held)
                try
                {
                    owed.Add(compiled(item));
                }
                catch (DivideByZeroException ex)
                {
                    fault ??= ex;
                }
            ends.JudgeContents(step, $"Select{suffix}", projection, owed, fault);
            var projected = projection.ToList();
            var under = projection.OperationFault;
            ends.Judge(step, $"Sum{suffix}", sum, under, () => projected.Sum());
            ends.Judge(step, $"Average{suffix}", average, under, () => projected.Sum() / projected.Count, projected.Count == 0);
            ends.Judge(step, $"Min{suffix}", min, under, () => projected.Min(), projected.Count == 0);
            ends.Judge(step, $"Max{suffix}", max, under, () => projected.Max(), projected.Count == 0);
        }
    }

    static readonly Expression<Func<T, int>> weight = Weight();
    static readonly Expression<Func<T, int>> faultingWeight = Expression.Lambda<Func<T, int>>(Expression.Divide(Expression.Constant(12), Expression.Subtract(weight.Body, Expression.Constant(3))), weight.Parameters);
    static readonly Expression<Func<T, bool>> light = Expression.Lambda<Func<T, bool>>(Expression.LessThan(weight.Body, Expression.Constant(5)), weight.Parameters);
    static readonly Expression<Func<T, bool>> notLight = Expression.Lambda<Func<T, bool>>(Expression.Not(light.Body), light.Parameters);

    static Expression<Func<T, int>> Weight()
    {
        if (typeof(T) == typeof(OracleItem))
            return (Expression<Func<T, int>>)(LambdaExpression)(Expression<Func<OracleItem, int>>)(x => x.Rank);
        if (typeof(T) == typeof(OracleBag))
            return (Expression<Func<T, int>>)(LambdaExpression)(Expression<Func<OracleBag, int>>)(x => x.Rank);
        return x => OracleEndWeights.Of(x);
    }

    public OracleEnds(IObservableCollectionQuery<T> query)
    {
        this.query = query;
        count = Keep(query.ObserveCount());
        count.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(count.Evaluation))
                FirstAnnounced?.Invoke();
        };
        any = Keep(query.ObserveAny());
        filter = Keep(query.ObserveWhere(notLight));
        all = Keep(query.ObserveAll(light));
        first = Keep(query.ObserveFirst());
        last = Keep(query.ObserveLast());
        totals = [new(this, "", weight), new(this, " where some fault", faultingWeight)];
    }

    readonly IObservableScalarQuery<bool> all;
    readonly IObservableScalarQuery<bool> any;
    readonly Func<T, bool> compiledNotLight = notLight.Compile();
    readonly IObservableScalarQuery<int> count;
    readonly List<IDisposable> ends = [];
    readonly List<OracleWrongAtRest> failures = [];
    readonly IObservableCollectionQuery<T> filter;
    readonly IObservableScalarQuery<T> first;
    readonly IObservableScalarQuery<T> last;
    readonly IObservableCollectionQuery<T> query;
    readonly Totals[] totals;

    /// <summary>
    /// The ends found wrong so far, the first time of each only
    /// </summary>
    public IReadOnlyList<OracleWrongAtRest> Failures =>
        failures;

    /// <summary>
    /// Raised as the first end built over the query announces, before the ends built after it are told of the change, so that a handler's change made then reaches them first
    /// </summary>
    public event Action? FirstAnnounced;

    public void Dispose()
    {
        for (var i = ends.Count - 1; i >= 0; --i)
            ends[i].Dispose();
        ends.Clear();
    }

    TEnd Keep<TEnd>(TEnd end)
        where TEnd : IDisposable
    {
        ends.Add(end);
        return end;
    }

    /// <summary>
    /// Judges every end against what the query under it holds
    /// </summary>
    public void Rest(int step)
    {
        if (ends.Count == 0)
            return;
        var wasModelReading = OracleWorld.IsModelReading;
        OracleWorld.IsModelReading = true;
        try
        {
            var held = query.ToList();
            var filtered = filter.ToList();
            var fault = query.OperationFault;
            JudgeContents(step, "Where", filter, held.Where(compiledNotLight).ToList(), fault);
            Judge(step, "Any", any, fault, () => held.Count > 0);
            Judge(step, "Count", count, fault, () => held.Count);
            Judge(step, "All", all, filter.OperationFault, () => filtered.Count == 0);
            Judge(step, "First", first, fault, () => held[0], held.Count == 0);
            Judge(step, "Last", last, fault, () => held[^1], held.Count == 0);
            foreach (var total in totals)
                total.Rest(step, held, fault);
        }
        finally
        {
            OracleWorld.IsModelReading = wasModelReading;
        }
    }

    void Fail(int step, string end, string detail)
    {
        if (!failures.Exists(failure => failure.Query == end))
            failures.Add(new(end, $"rest: {end}", $"rest: {end}: step {step}: {detail}"));
    }

    void Judge<TResult>(int step, string name, IObservableScalarQuery<TResult> end, Exception? fault, Func<TResult> owed, bool needsAnElement = false)
    {
        if (OracleEndWeights.Wrong(end.Evaluation, fault, owed, needsAnElement) is { } wrong)
            Fail(step, name, wrong);
    }

    void JudgeContents<TItem>(int step, string name, IObservableCollectionQuery<TItem> end, List<TItem> owed, Exception? fault)
    {
        if (fault is not null)
        {
            if (end.OperationFault is null)
                Fail(step, name, $"holds no fault where the query under it holds {fault.GetType().Name}");
            return;
        }
        var held = end.ToList();
        if (!held.SequenceEqual(owed))
            Fail(step, name, $"holds [{string.Join(",", held)}], where what is under it makes [{string.Join(",", owed)}]");
        else if (end.OperationFault is { } unowed)
            Fail(step, name, $"holds a fault nothing owes it, {unowed.GetType().Name}: {unowed.Message}");
    }
}

/// <summary>
/// What the ends of a play weigh each item by where it is no element, and the judgment of one end
/// </summary>
static class OracleEndWeights
{
    public static int Of(object? item) =>
        item switch
        {
            null => 0,
            int number => number,
            string text => text.Length,
            OracleIdentified<int> identified => identified.Value,
            _ => 1
        };

    /// <summary>
    /// What is wrong with the evaluation of an end, given the fault and the value what is under it owes, or nothing
    /// </summary>
    public static string? Wrong<TResult>((Exception? Fault, TResult Result) evaluation, Exception? fault, Func<TResult> owed, bool needsAnElement)
    {
        if (fault is not null || needsAnElement)
            return evaluation.Fault is null ? $"is {evaluation.Result}, where it owes a fault, {(fault is null ? "nothing being under it" : $"what is under it holding {fault.GetType().Name}")}" : null;
        if (evaluation.Fault is { } unowed)
            return $"holds a fault nothing owes it, {unowed.GetType().Name}: {unowed.Message}";
        var value = owed();
        return EqualityComparer<TResult>.Default.Equals(evaluation.Result, value) ? null : $"is {evaluation.Result}, where what is under it makes {value}";
    }
}
