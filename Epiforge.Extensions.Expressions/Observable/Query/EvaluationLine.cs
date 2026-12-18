namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// One link of a line of descent: an evaluation of a unit, by the listener which keeps the unit, and its number along the line, before the links of the evaluations which led to it
/// </summary>
sealed class EvaluationLink(object listener, object unit, int number, EvaluationLink? earlier)
{
    internal readonly EvaluationLink? Earlier = earlier;
    internal readonly object Listener = listener;
    internal readonly int Number = number;
    internal readonly object Unit = unit;
}

/// <summary>
/// What a thread has noted of the line of descent of the change it is taking, and of the evaluation a step of that take is making, so that a change heard on the thread carries the line it was heard on, and a unit evaluated for a change is numbered along the line the change carries
/// </summary>
/// <remarks>
/// A unit's evaluations are numbered along a line of descent: one which no earlier evaluation of the same unit led to is the first, and one which such an evaluation led to, through any number of other units, takes and threads, has the next number; an evaluation whose number would pass <see cref="ObservableExpression.UnsettledEvaluationLimit"/> is not made, and its unit is held as faulted, so that the limit bounds a line and not a unit
/// </remarks>
sealed class EvaluationLine
{
    [ThreadStatic]
    static EvaluationLine? current;

    EvaluationLink? chain;
    object? listener;
    int number;
    object? unit;

    /// <summary>
    /// What a take noted on its thread had before it began, given back as it ends
    /// </summary>
    internal readonly struct Kept(EvaluationLink? chain, object? listener, object? unit, int number)
    {
        internal readonly EvaluationLink? Chain = chain;
        internal readonly object? Listener = listener;
        internal readonly int Number = number;
        internal readonly object? Unit = unit;
    }

    /// <summary>
    /// What an evaluation noted on its thread had before it began, given back as it ends
    /// </summary>
    internal readonly struct Noted(object? listener, object? unit, int number)
    {
        internal readonly object? Listener = listener;
        internal readonly int Number = number;
        internal readonly object? Unit = unit;
    }

    /// <summary>
    /// Begins a take of a change which carries the specified line on the calling thread, setting aside what the thread had noted
    /// </summary>
    internal static Kept BeginTake(EvaluationLink? carried)
    {
        var line = current;
        if (line is null)
        {
            if (carried is null)
                return default;
            current = line = new();
        }
        var kept = new Kept(line.chain, line.listener, line.unit, line.number);
        line.chain = carried;
        line.listener = null;
        line.unit = null;
        line.number = 0;
        return kept;
    }

    /// <summary>
    /// Ends a take on the calling thread, putting back what the thread had noted before it began
    /// </summary>
    internal static void EndTake(in Kept kept)
    {
        if (current is not { } line)
            return;
        line.chain = kept.Chain;
        line.listener = kept.Listener;
        line.unit = kept.Unit;
        line.number = kept.Number;
    }

    /// <summary>
    /// Gets the line a change heard on the calling thread now carries: the take's, with the evaluation under way before it where one is noted
    /// </summary>
    internal static EvaluationLink? Heard()
    {
        if (current is not { } line)
            return null;
        return line.unit is { } unit ? new EvaluationLink(line.listener!, unit, line.number, line.chain) : line.chain;
    }

    /// <summary>
    /// Notes on the calling thread that a step is making the specified evaluation of a unit, until <see cref="Unnote"/> puts back what was noted before
    /// </summary>
    internal static Noted Note(object listener, object unit, int number)
    {
        var line = current ??= new();
        var noted = new Noted(line.listener, line.unit, line.number);
        line.listener = listener;
        line.unit = unit;
        line.number = number;
        return noted;
    }

    /// <summary>
    /// Gets the number the next evaluation of a unit is to have along the line of the take under way on the calling thread: one more than the nearest link for the unit says, or one
    /// </summary>
    internal static int NumberFor(object listener, object unit)
    {
        if (current is not { } line)
            return 1;
        for (var link = line.chain; link is not null; link = link.Earlier)
            if (ReferenceEquals(link.Unit, unit) && ReferenceEquals(link.Listener, listener))
                return link.Number + 1;
        return 1;
    }

    /// <summary>
    /// Puts back what was noted on the calling thread before the evaluation <see cref="Note"/> noted
    /// </summary>
    internal static void Unnote(in Noted noted)
    {
        var line = current!;
        line.listener = noted.Listener;
        line.unit = noted.Unit;
        line.number = noted.Number;
    }
}
