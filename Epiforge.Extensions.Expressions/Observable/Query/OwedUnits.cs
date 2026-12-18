namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// The units of a query which a defect of the library left with no answer, each shown in the query's operation fault by an <see cref="UnsettledUnitException"/> until it is evaluated again with one, and the units that became so in the take under way, which one report covers; and the units whose evaluation an interrupt of the thread ended, each keeping what it held with nothing shown or reported for it, until it is evaluated again, for which the query owes its observer a turn
/// </summary>
sealed class OwedUnits
{
    readonly Dictionary<object, UnsettledUnitException?> owed = new(ReferenceEqualityComparer.Instance);
    Exception? firstOwedInTake;
    int owedInTake;
    int turnOwed;

    /// <summary>
    /// Gets how many units are owed an answer
    /// </summary>
    internal int Count =>
        owed.Count;

    /// <summary>
    /// Lets go of every unit, as where the query no longer holds any of them
    /// </summary>
    internal void Clear() =>
        owed.Clear();

    /// <summary>
    /// Determines whether a unit is owed an answer
    /// </summary>
    internal bool IsOwed(object unit) =>
        owed.ContainsKey(unit);

    /// <summary>
    /// Records that a defect ended a unit's evaluation with no answer, yielding the entry the operation fault is to show for it and the entry it showed before, where it was owed already; a unit owed already is not counted again for the take's report
    /// </summary>
    internal UnsettledUnitException Owe(object unit, object? element, Exception defect, out UnsettledUnitException? shown)
    {
        var made = new UnsettledUnitException(element, defect) { Occurrence = unit };
        owed.TryGetValue(unit, out shown);
        owed[unit] = made;
        if (shown is null)
        {
            firstOwedInTake ??= defect;
            ++owedInTake;
        }
        return made;
    }

    /// <summary>
    /// Records that an interrupt of the thread ended a unit's evaluation, or the comparison of what it yielded, leaving a defect the unit is owed for already as it is
    /// </summary>
    internal void OweInterrupted(object unit) =>
        owed.TryAdd(unit, null);

    /// <summary>
    /// Has whatever uses the observer next, as a read of any query of it does, first have the query take a turn, where an interrupt left a unit of it and no turn is owed for that yet, so that a read gives what the source does; called as each take ends, so that a unit interrupted again, or left by a thread owed an interrupt, is owed a turn again
    /// </summary>
    internal void OweTurn(OwedWork observers, IHousekeepingReporter reporter, Action takeTurn)
    {
        if (!owed.ContainsValue(null) || Interlocked.Exchange(ref turnOwed, 1) != 0)
            return;
        observers.Owe(reporter, () =>
        {
            Volatile.Write(ref turnOwed, 0);
            takeTurn();
        });
    }

    /// <summary>
    /// Determines whether the calling thread is to leave a unit for a later take: one an interrupt left, while the thread is owed an interrupt itself
    /// </summary>
    internal bool IsLeft(object unit) =>
        OwedInterrupts.IsOwed && owed.TryGetValue(unit, out var shown) && shown is null;

    /// <summary>
    /// Yields the entry the operation fault shows for a unit owed an answer, or nothing where it is not owed
    /// </summary>
    internal UnsettledUnitException? Shown(object unit) =>
        owed.TryGetValue(unit, out var shown) ? shown : null;

    /// <summary>
    /// Records that a unit owed an answer has one, or has left the query, yielding the entry the operation fault showed for it, or nothing where it was not owed
    /// </summary>
    internal UnsettledUnitException? Settle(object unit) =>
        owed.Remove(unit, out var shown) ? shown : null;

    /// <summary>
    /// Yields the units owed an answer, to be evaluated again before the query takes anything else
    /// </summary>
    internal object[] Units() =>
        [.. owed.Keys];

    /// <summary>
    /// Yields the report of the units the take under way left owed, where it left any, and begins counting afresh for the next take
    /// </summary>
    internal InvalidOperationException? TakeReport()
    {
        if (owedInTake == 0)
            return null;
        var report = new InvalidOperationException($"A defect of the library left {owedInTake} unit(s) of the query with no answer; each is shown in the query's operation fault until it is evaluated again with one", firstOwedInTake);
        firstOwedInTake = null;
        owedInTake = 0;
        return report;
    }
}
