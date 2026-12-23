namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a query is checked through: only what a consumer of it sees
/// </summary>
interface IOracleSubject<T> :
    IEnumerable<T>,
    INotifyCollectionChanged,
    INotifyPropertyChanged
{
    int Count { get; }

    Exception? OperationFault { get; }
}

/// <summary>
/// One state of the source during a step, with what the query is owed in it: its contents, each unit's contribution, its faults as one entry for each faulting occurrence, where contents other than those may be right a test of them, the source's occurrences by number, how many occurrences each element unit has, and, for an ordering, where in the source each element first occurs
/// </summary>
sealed record OracleState<T>(IReadOnlyList<T> Contents, IReadOnlyDictionary<object, object?> Contributions, IReadOnlyList<object> FaultedElements, Func<IReadOnlyList<T>, bool>? Accepts = null, IReadOnlyList<int>? Occurrences = null, IReadOnlyDictionary<object, int>? Multiplicity = null, IReadOnlyDictionary<object, int>? FirstOccurrences = null);

/// <summary>
/// An expected fault: the element, the type and message of what its evaluation threw, and whether the element may as well not be faulted, because it faults under some values an ignored member has held since its last required evaluation and not under others
/// </summary>
sealed record OracleFault(object Element, string Kind, bool Optional = false)
{
    public static string KindOf(Exception fault) =>
        $"{fault.GetType().Name}: {fault.Message}";

    public override string ToString() =>
        $"{Element} ({Kind})";
}

/// <summary>
/// What a step may announce beyond what its states imply: how many resets the source raised in it, whether a consumer's code changed the source while the query was taking a source change, for a plain projection the occurrences arriving in its one structural change and the index of a source replacement among them, and the units of elements the source replaced or moved, whose change the query may pass on
/// </summary>
/// <remarks>
/// A source which replaces an element, or moves one where the query keeps source order, announces a change of its own, which a query may pass on once for each unit it names, whether or not the unit's contribution changed, and, for a replacement, as the very instance it replaces or an equal value
/// </remarks>
sealed record OracleStep(int SourceResets = 0, bool ReentrantSourceChange = false, IReadOnlyList<int>? Arriving = null, int ReplacedAt = -1, IReadOnlyList<object>? PassedOn = null, int IndexlessSourceChanges = 0);

/// <summary>
/// Checks a query against what it is owed with no second implementation: its announcements replayed onto a mirror which must be valid and must equal the query at each announcement and at rest, each unit touched no more often than its contribution changed and never for nothing, every announced state one the step's source states allow unit by unit and never going back, resets only where allowed, the published instance kept for an equal result, nothing disposed published or read, and faults counted for each occurrence
/// </summary>
/// <remarks>
/// The oracle subscribes to the subject before anything else does, so that its handlers are the first of the subject's to run for each announcement. Where a key order is given, contributions are <see cref="OracleKey"/>s and the subject is an ordering, whose ties are free; a Reset in a step where a consumer's code changed the source while the query took a source change is allowed only where the subject recovers with one, as a projection does
/// </remarks>
sealed class QueryOracle<T>
    where T : notnull
{
    /// <summary>
    /// Compares units: an occurrence's number by value, anything else by reference
    /// </summary>
    sealed class UnitComparer :
        IEqualityComparer<object>
    {
        public static readonly UnitComparer Instance = new();

        public new bool Equals(object? x, object? y) =>
            x is int left && y is int right ? left == right : ReferenceEquals(x, y);

        public int GetHashCode(object obj) =>
            obj is int number ? number : RuntimeHelpers.GetHashCode(obj);
    }

    public QueryOracle(IOracleSubject<T> subject, Func<T, object?>? unitOf, IEqualityComparer<T>? equality = null, Func<T, bool>? isDisposed = null, Func<bool>? anyReadAfterDisposal = null, IComparer<object?>? keyOrder = null, IReadOnlyList<int>? initialOccurrences = null, bool recoversWithReset = false)
    {
        this.recoversWithReset = recoversWithReset;
        this.subject = subject;
        this.unitOf = unitOf;
        this.equality = equality ?? EqualityComparer<T>.Default;
        this.isDisposed = isDisposed;
        this.anyReadAfterDisposal = anyReadAfterDisposal;
        this.keyOrder = keyOrder;
        mirror = [.. subject];
        occurrences = initialOccurrences is not null && initialOccurrences.Count == mirror.Count ? [.. initialOccurrences] : Enumerable.Range(0, mirror.Count).Select(index => -1 - index).ToList();
        lastCount = subject.Count;
        lastFault = subject.OperationFault;
        subject.PropertyChanged += SubjectPropertyChanged;
        subject.CollectionChanged += SubjectCollectionChanged;
    }

    readonly Func<bool>? anyReadAfterDisposal;
    int arrivingTaken;
    int countNotices;
    readonly IEqualityComparer<T> equality;
    readonly List<string> failures = [];
    int faultNotices;
    readonly Func<T, bool>? isDisposed;
    readonly IComparer<object?>? keyOrder;
    int lastCount;
    Exception? lastFault;
    readonly Dictionary<object, int> joined = new(UnitComparer.Instance);
    readonly List<T> mirror;
    readonly List<int> occurrences;
    readonly bool recoversWithReset;
    readonly Dictionary<object, int> reached = new(UnitComparer.Instance);
    bool replaceTaken;
    int reentrantSourceChanges;
    int resets;
    int stepNumber;
    readonly List<OracleState<T>> states = [];
    OracleStep step = new();
    List<T> stepStart = [];
    int stepStartCount;
    Exception? stepStartFault;
    readonly IOracleSubject<T> subject;
    readonly Dictionary<object, int> touches = new(UnitComparer.Instance);
    readonly Func<T, object?>? unitOf;

    /// <summary>
    /// The checks failed so far, each named, the first of each kind only
    /// </summary>
    public IReadOnlyList<string> Failures =>
        failures;

    /// <summary>
    /// How many units an ordering has announced as joining others already tied with them
    /// </summary>
    public int JoinedTies { get; private set; }

    /// <summary>
    /// How many pairs of units tied with one another an ordering held before and after a reset
    /// </summary>
    public int KeptTies { get; private set; }

    /// <summary>
    /// Whether a subject which recovers with a Reset is allowed, in a step where a consumer's code changed the source while the query was taking a source change, one Reset for each such change and no more
    /// </summary>
    public bool CountsRecoveryResets { get; init; }

    /// <summary>
    /// Whether a step whose source replaced an element, in which the subject announced nothing at the replaced index and holds as many items as at the step's start, gives that index the arriving element's occurrence, as an announced replacement does; a projection, whose indices are its source's, announces nothing where the new result is equal to the one it publishes (Daniel, 13 Dec)
    /// </summary>
    public bool TakesSilentEqualReplacements { get; init; }

    /// <summary>
    /// The announcements the subject has raised, as a log
    /// </summary>
    public System.Text.StringBuilder Log { get; } = new();

    public void BeginStep(OracleStep step, OracleState<T> initial)
    {
        this.step = step;
        ++stepNumber;
        states.Clear();
        states.Add(initial);
        touches.Clear();
        reached.Clear();
        joined.Clear();
        resets = 0;
        reentrantSourceChanges = 0;
        arrivingTaken = 0;
        replaceTaken = false;
        countNotices = 0;
        faultNotices = 0;
        stepStart = [.. mirror];
        stepStartCount = subject.Count;
        stepStartFault = subject.OperationFault;
    }

    /// <summary>
    /// Notes that a consumer's code changed the source while the query was taking a source change, which allows a projection's recovery Reset
    /// </summary>
    public void NoteReentrantSourceChange()
    {
        ++reentrantSourceChanges;
        step = step with { ReentrantSourceChange = true };
    }

    /// <summary>
    /// Notes that a consumer's code reset the source in the step, which a query answers with a Reset as it does one the step itself made
    /// </summary>
    public void NoteNestedReset() =>
        step = step with { SourceResets = step.SourceResets + 1 };

    /// <summary>
    /// Notes that a consumer's code replaced an element of the source in the step, which a filter or an ordering may pass on though neither element's contribution changes, as it may a replacement the step itself made
    /// </summary>
    public void NoteNestedReplacement(object replaced, object replacement) =>
        step = step with { PassedOn = [.. step.PassedOn ?? [], replaced, replacement] };

    /// <summary>
    /// Notes that the source announced an addition, a removal or a replacement with no index, which a query answers with a Reset, one for each such change (Daniel, 12 Dec; a replacement by S2-QR)
    /// </summary>
    public void NoteIndexlessSourceChange() =>
        step = step with { IndexlessSourceChanges = step.IndexlessSourceChanges + 1 };

    /// <summary>
    /// Records a source state the step has passed through, in the order the driver made it
    /// </summary>
    public void Record(OracleState<T> state) =>
        states.Add(state);

    public void EndStep()
    {
        if (TakesSilentEqualReplacements && !replaceTaken && step.ReplacedAt >= 0 && step.ReplacedAt < occurrences.Count && mirror.Count == stepStart.Count && step.Arriving is { } arriving && arrivingTaken < arriving.Count)
        {
            replaceTaken = true;
            occurrences[step.ReplacedAt] = arriving[arrivingTaken++];
        }
        var final = states[^1];
        if (!mirror.SequenceEqual(subject, equality))
            Fail("rest: mirror", $"mirror [{Show(mirror)}], query [{Show(subject)}]");
        if (!Matches(subject.ToList(), final))
            Fail("rest: state", $"query [{Show(subject)}], model [{Show(final.Contents)}]");
        if (subject.Count != subject.Count())
            Fail("rest: count", $"Count {subject.Count}, enumerated {subject.Count()}");
        CheckFaults("rest: faults", final);
        CheckFaultKinds("rest: fault kind", final);
        if (subject.Count != stepStartCount && (countNotices == 0 || lastCount != subject.Count))
            Fail("rest: count notice", $"Count went from {stepStartCount} to {subject.Count} with {countNotices} notices, the last reading {lastCount}");
        if (!DescribeTheSame(subject.OperationFault, stepStartFault) && (faultNotices == 0 || !DescribeTheSame(lastFault, subject.OperationFault)))
            Fail("rest: fault notice", "OperationFault changed without a notice reading it");
        CheckSilentJoins(final);
        CheckInstances("rest");
        CheckDisposal("rest");
    }

    void CheckDisposal(string when)
    {
        if (isDisposed is not null && subject.Concat(mirror).FirstOrDefault(isDisposed) is { } disposed)
            Fail($"{when}: disposed published", $"{disposed} is disposed and published");
        if (anyReadAfterDisposal?.Invoke() is true)
            Fail($"{when}: read after disposal", "a disposed value was read");
    }

    void CheckFaults(string check, OracleState<T> state)
    {
        var expected = Counts(state, false);
        var optional = Counts(state, true);
        var actual = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        foreach (var fault in Faults(subject.OperationFault))
            actual[fault] = actual.GetValueOrDefault(fault) + 1;
        if (actual.Keys.Concat(expected.Keys).Concat(optional.Keys).Distinct(ReferenceEqualityComparer.Instance).Any(element => actual.GetValueOrDefault(element!) is var held && held != expected.GetValueOrDefault(element!) && held != expected.GetValueOrDefault(element!) + optional.GetValueOrDefault(element!)))
            Fail(check, $"faults [{string.Join(",", actual.Select(pair => $"{pair.Key}x{pair.Value}"))}], model [{string.Join(",", expected.Select(pair => $"{pair.Key}x{pair.Value}"))}]");
    }

    /// <summary>
    /// What a query reports faulted must have thrown what the model's evaluation of the element threw, by type and message
    /// </summary>
    void CheckFaultKinds(string check, OracleState<T> state)
    {
        var owed = state.FaultedElements.OfType<OracleFault>().GroupBy(fault => fault.Element, ReferenceEqualityComparer.Instance).ToDictionary(group => group.Key!, group => group.Select(fault => fault.Kind).ToHashSet(StringComparer.Ordinal), ReferenceEqualityComparer.Instance);
        foreach (var fault in Flattened(subject.OperationFault))
            if (fault is EvaluationFaultException { Element: { } element, InnerException: { } thrown } && owed.TryGetValue(element, out var kinds) && !kinds.Contains(OracleFault.KindOf(thrown)))
            {
                Fail(check, $"{element} faulted with {OracleFault.KindOf(thrown)}, where the model's evaluation threw {string.Join(" or ", kinds)}");
                return;
            }
    }

    static object ElementOf(object entry) =>
        entry is OracleFault fault ? fault.Element : entry;

    /// <summary>
    /// How many faults a state owes each element, counting either the entries it must have or those it may have
    /// </summary>
    static Dictionary<object, int> Counts(OracleState<T> state, bool optional) =>
        state.FaultedElements.Where(entry => entry is OracleFault { Optional: true } == optional).GroupBy(ElementOf, ReferenceEqualityComparer.Instance).ToDictionary(group => group.Key!, group => group.Count(), ReferenceEqualityComparer.Instance);

    static IEnumerable<Exception> Flattened(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions,
            _ => [fault]
        };

    /// <summary>
    /// At an announcement, each element's faults must number no fewer than the fewest and no more than the most of the step's source states, since a query announcing one occurrence at a time counts each occurrence's fault as it announces it
    /// </summary>
    void CheckFaultsInStep()
    {
        var actual = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        foreach (var fault in Faults(subject.OperationFault))
            actual[fault] = actual.GetValueOrDefault(fault) + 1;
        var counts = states.Select(state => (Definite: Counts(state, false), Optional: Counts(state, true))).ToList();
        foreach (var element in actual.Keys.Concat(counts.SelectMany(count => count.Definite.Keys.Concat(count.Optional.Keys))).Distinct(ReferenceEqualityComparer.Instance))
        {
            var held = actual.GetValueOrDefault(element!);
            var fewest = counts.Min(count => count.Definite.GetValueOrDefault(element!));
            var most = counts.Max(count => count.Definite.GetValueOrDefault(element!) + count.Optional.GetValueOrDefault(element!));
            if (held < fewest || held > most)
            {
                Fail("handler: faults", $"{element} faulted {held} times, where the step's source states give {fewest} to {most}");
                return;
            }
        }
    }

    /// <summary>
    /// The query must hold the very instances its announcements gave, so that an equal result made again leaves the old one published
    /// </summary>
    void CheckInstances(string when)
    {
        if (typeof(T).IsValueType)
            return;
        var held = subject.ToList();
        if (held.Count != mirror.Count)
            return;
        for (var i = 0; i < held.Count; ++i)
            if (!ReferenceEquals(held[i], mirror[i]) && equality.Equals(held[i], mirror[i]))
            {
                Fail($"{when}: instance", $"at {i} the query holds an instance equal to but not the one announced, {held[i]}");
                return;
            }
    }

    static bool DescribeTheSame(Exception? fault, Exception? other) =>
        ReferenceEquals(fault, other) || fault is AggregateException aggregate && other is AggregateException otherAggregate && aggregate.InnerExceptions.SequenceEqual(otherAggregate.InnerExceptions);

    void Fail(string check, string detail)
    {
        if (!failures.Exists(failure => failure.StartsWith(check + ":", StringComparison.Ordinal)))
            failures.Add($"{check}: step {stepNumber}: {detail}");
    }

    static IEnumerable<object> Faults(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.Select(Element),
            _ => [Element(fault)]
        };

    static object Element(Exception fault) =>
        fault is EvaluationFaultException evaluationFault && evaluationFault.Element is { } element ? element : fault;

    void Replay(NotifyCollectionChangedEventArgs e)
    {
        var oldItems = e.OldItems?.Cast<T>().ToList() ?? [];
        var newItems = e.NewItems?.Cast<T>().ToList() ?? [];
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                if (Insertable(e.NewStartingIndex, newItems.Count, e.Action))
                {
                    var ids = newItems.Select(_ => step.Arriving is { } arriving && arrivingTaken < arriving.Count ? arriving[arrivingTaken++] : int.MinValue).ToList();
                    mirror.InsertRange(e.NewStartingIndex, newItems);
                    occurrences.InsertRange(e.NewStartingIndex, ids);
                    foreach (var (item, id) in newItems.Zip(ids))
                        Touch(item, id);
                }
                break;
            case NotifyCollectionChangedAction.Remove:
                if (Held(e.OldStartingIndex, oldItems, e.Action))
                {
                    for (var i = 0; i < oldItems.Count; ++i)
                        Touch(oldItems[i], occurrences[e.OldStartingIndex + i]);
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    occurrences.RemoveRange(e.OldStartingIndex, oldItems.Count);
                }
                break;
            case NotifyCollectionChangedAction.Replace:
                if (Held(e.OldStartingIndex, oldItems, e.Action))
                {
                    if (e.OldStartingIndex == e.NewStartingIndex && oldItems.SequenceEqual(newItems, equality) && !(oldItems.Count == 1 && (typeof(T).IsValueType || ReferenceEquals(oldItems[0], newItems[0])) && IsPassedOn(oldItems[0], occurrences[e.OldStartingIndex])))
                        Fail("announcement: nothing changed", $"a Replace of [{Show(oldItems)}] by equal items at {e.OldStartingIndex}");
                    for (var i = 0; i < oldItems.Count; ++i)
                    {
                        var index = e.OldStartingIndex + i;
                        if (!replaceTaken && index == step.ReplacedAt && step.Arriving is { } arriving && arrivingTaken < arriving.Count)
                        {
                            replaceTaken = true;
                            occurrences[index] = arriving[arrivingTaken++];
                        }
                        mirror[index] = newItems[i];
                        if (unitOf is not null && (newItems[i] is null || unitOf(newItems[i]) is null) && oldItems[i] is not null)
                            Touch(oldItems[i], occurrences[index]);
                        else
                            Touch(newItems[i], occurrences[index]);
                    }
                }
                break;
            case NotifyCollectionChangedAction.Move:
                if (Held(e.OldStartingIndex, oldItems, e.Action))
                {
                    if (e.OldStartingIndex == e.NewStartingIndex)
                        Fail("announcement: nothing changed", $"a Move of [{Show(oldItems)}] to its own index {e.OldStartingIndex}");
                    var ids = occurrences.GetRange(e.OldStartingIndex, oldItems.Count);
                    mirror.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    occurrences.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    mirror.InsertRange(e.NewStartingIndex, newItems);
                    occurrences.InsertRange(e.NewStartingIndex, ids);
                    foreach (var (item, id) in newItems.Zip(ids))
                        Touch(item, id);
                }
                break;
            case NotifyCollectionChangedAction.Reset:
                ++resets;
                if (resets > step.SourceResets + step.IndexlessSourceChanges && !(step.ReentrantSourceChange && recoversWithReset && (!CountsRecoveryResets || resets <= step.SourceResets + step.IndexlessSourceChanges + Math.Max(1, reentrantSourceChanges))))
                    Fail("announcement: reset", $"a Reset in a step whose source raised {step.SourceResets}");
                mirror.Clear();
                mirror.AddRange(subject);
                var matched = states.FindLast(state => Matches(mirror, state));
                occurrences.Clear();
                if ((matched ?? states[^1]).Occurrences is { } numbered && numbered.Count == mirror.Count)
                    occurrences.AddRange(numbered);
                else
                    occurrences.AddRange(Enumerable.Range(0, mirror.Count).Select(index => int.MinValue + index));
                if (matched is null)
                    Fail("announcement: reset state", $"after a Reset the query holds [{Show(mirror)}], model [{Show(states[^1].Contents)}]");
                break;
        }
    }

    bool Held(int index, List<T> items, NotifyCollectionChangedAction action)
    {
        if (index >= 0 && index + items.Count <= mirror.Count && mirror.Skip(index).Take(items.Count).SequenceEqual(items, equality))
            return true;
        Fail("announcement: valid", $"{action} says it takes [{Show(items)}] at {index}, the mirror holds [{Show(mirror)}]");
        return false;
    }

    bool Insertable(int index, int count, NotifyCollectionChangedAction action)
    {
        if (index >= 0 && index <= mirror.Count)
            return true;
        Fail("announcement: valid", $"{action} says it puts {count} items at {index}, the mirror holds {mirror.Count}");
        return false;
    }

    bool Matches(IReadOnlyList<T> actual, OracleState<T> state)
    {
        if (state.Accepts is { } accepts)
            return accepts(actual);
        if (actual.Count != state.Contents.Count)
            return false;
        for (var i = 0; i < actual.Count; ++i)
            if (!equality.Equals(actual[i], state.Contents[i]))
                return false;
        return true;
    }

    static string Show<TItem>(IEnumerable<TItem> items) =>
        string.Join(",", items);

    static string Announced(NotifyCollectionChangedEventArgs e) =>
        e.Action switch
        {
            NotifyCollectionChangedAction.Add => $"+{Show(e.NewItems!.Cast<object>())}@{e.NewStartingIndex}",
            NotifyCollectionChangedAction.Remove => $"-{Show(e.OldItems!.Cast<object>())}@{e.OldStartingIndex}",
            NotifyCollectionChangedAction.Replace => $"~{Show(e.OldItems!.Cast<object>())}>{Show(e.NewItems!.Cast<object>())}@{e.NewStartingIndex}",
            NotifyCollectionChangedAction.Move => $"^{Show(e.NewItems!.Cast<object>())}@{e.OldStartingIndex}>{e.NewStartingIndex}",
            _ => "reset"
        };

    void SubjectCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Log.Append(Announced(e)).Append(' ');
        var orderBefore = keyOrder is null ? null : mirror.Select(item => unitOf!(item)!).ToList();
        Replay(e);
        if (!mirror.SequenceEqual(subject, equality))
            Fail("handler: state", $"after {e.Action} the mirror holds [{Show(mirror)}] and the query [{Show(subject)}]");
        if (subject.Count != mirror.Count)
            Fail("handler: count", $"after {e.Action} Count is {subject.Count} and the mirror holds {mirror.Count}");
        CheckFaultsInStep();
        CheckGlitch(e.Action);
        if (orderBefore is not null)
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
                CheckTiesThroughReset(orderBefore);
            else
                CheckJoins(e, orderBefore.ToHashSet(UnitComparer.Instance));
        }
        CheckInstances("handler");
        CheckDisposal("handler");
    }

    /// <summary>
    /// Each unit's contribution in the mirror must be one a source state of the step gives it, and, where the unit shows one contribution, must not go back to an earlier state's; an ordering's mirror must be in an order the keys of those states allow; a unit whose occurrences the query has announced only some of shows more than one contribution, and each must be one a state gives
    /// </summary>
    void CheckGlitch(NotifyCollectionChangedAction action)
    {
        if (action is NotifyCollectionChangedAction.Reset)
            return;
        var held = new Dictionary<object, object?>(UnitComparer.Instance);
        var mixed = new HashSet<object>(UnitComparer.Instance);
        if (unitOf is null)
        {
            for (var i = 0; i < mirror.Count; ++i)
                if (occurrences[i] > int.MinValue + 1000000)
                    held[occurrences[i]] = mirror[i];
        }
        else
            foreach (var item in mirror)
                if (unitOf(item) is { } unit)
                {
                    if (held.TryGetValue(unit, out var other) && !equality.Equals((T)other!, item))
                        mixed.Add(unit);
                    held[unit] = item;
                }
        var units = new HashSet<object>(states.SelectMany(state => state.Contributions.Keys), UnitComparer.Instance);
        var candidates = keyOrder is null ? null : new Dictionary<object, List<object?>>(UnitComparer.Instance);
        foreach (var unit in units)
        {
            if (unitOf is null && !held.ContainsKey(unit))
                continue;
            if (mixed.Contains(unit))
            {
                foreach (var item in mirror)
                    if (unitOf!(item) is { } of && UnitComparer.Instance.Equals(of, unit) && !states.Any(state => Contributes(state.Contributions.GetValueOrDefault(unit), item)))
                        Fail("glitch: no source state", $"{unit} contributes {item} at one of its occurrences, which no source state of the step gives it");
                continue;
            }
            var contribution = held.GetValueOrDefault(unit);
            var first = -1;
            var from = reached.GetValueOrDefault(unit);
            for (var i = 0; i < states.Count; ++i)
                if (Contributes(states[i].Contributions.GetValueOrDefault(unit), contribution))
                {
                    if (first < 0 || first < from)
                        first = i;
                    if (candidates is not null && i >= from && contribution is not null)
                    {
                        if (!candidates.TryGetValue(unit, out var keys))
                            candidates[unit] = keys = [];
                        keys.AddRange(Keys(states[i].Contributions.GetValueOrDefault(unit)));
                    }
                }
            if (first < 0)
                Fail("glitch: no source state", $"{unit} contributes {contribution ?? "nothing"}, which no source state of the step gives it");
            else if (first < from)
                Fail("glitch: went back", $"{unit} went back to the contribution of an earlier source state");
            else
                reached[unit] = first;
        }
        if (candidates is not null && keyOrder is not null)
        {
            var sequence = new List<IReadOnlyList<object?>>();
            foreach (var item in mirror)
                if (unitOf?.Invoke(item) is { } unit && candidates.TryGetValue(unit, out var keys))
                    sequence.Add(keys);
            if (!OracleSorting.Feasible(sequence, keyOrder))
                Fail("glitch: order", $"the mirror [{Show(mirror)}] is in an order no key of the step's source states gives");
        }
    }

    /// <summary>
    /// An ordering as it was built must hold each unit's occurrences together and units tied with one another in the order they first occur in the source
    /// </summary>
    public void CheckBuilt(OracleState<T> state)
    {
        CheckTogether();
        var order = mirror.Select(item => unitOf!(item)!).ToList();
        if (!OracleSorting.Feasible(order.Select(unit => (IReadOnlyList<object?>)Keys(state.Contributions.GetValueOrDefault(unit)).ToList()).ToList(), keyOrder!, i => i > 0 && !IsFirst(state, order[i - 1], order[i])))
            Fail("build: ties", $"the ordering was built as [{Show(mirror)}], which does not hold units tied with one another in the order the source does");
    }

    /// <summary>
    /// Each unit an ordering announces as arriving or moving must stand after every unit tied with it, and units arriving in one addition which are tied with one another in the order they first occur in the source; a unit another occurrence of which was already held joins nothing, and must stand with it
    /// </summary>
    void CheckJoins(NotifyCollectionChangedEventArgs e, HashSet<object> heldBefore)
    {
        CheckTogether();
        var order = mirror.Select(item => unitOf!(item)!).ToList();
        var held = order.ToHashSet(UnitComparer.Instance);
        var named = (e.NewItems ?? e.OldItems)!.Cast<T>().Select(item => unitOf!(item)!).Distinct(UnitComparer.Instance);
        var placed = named.Where(unit => e.Action is NotifyCollectionChangedAction.Move || !heldBefore.Contains(unit) || !held.Contains(unit)).ToHashSet(UnitComparer.Instance);
        foreach (var unit in placed)
            joined[unit] = NextChangeOfKey(unit, joined.GetValueOrDefault(unit));
        if (e.Action is not (NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Move))
            return;
        bool mustFollow(int i) =>
            i > 0 && !UnitComparer.Instance.Equals(order[i - 1], order[i]) && placed.Contains(order[i - 1]) && !(e.Action is NotifyCollectionChangedAction.Add && placed.Contains(order[i]) && states.Any(state => IsFirst(state, order[i - 1], order[i])));
        if (!OracleSorting.Feasible(order.Select(KeysSinceJoined).ToList(), keyOrder!, mustFollow) && OracleSorting.Feasible(order.Select(KeysSinceJoined).ToList(), keyOrder!))
            Fail("announcement: ties", $"{Announced(e)} leaves [{Show(mirror)}], where a unit it names stands before one already tied with it");
        JoinedTies += Enumerable.Range(1, Math.Max(0, order.Count - 1)).Count(i => placed.Contains(order[i]) && !placed.Contains(order[i - 1]) && states[^1].Contributions.GetValueOrDefault(order[i - 1]) is OracleKey before && states[^1].Contributions.GetValueOrDefault(order[i]) is OracleKey after && keyOrder!.Compare(before, after) == 0);
    }

    /// <summary>
    /// As an ordering announces a reset, units tied with one another which it held, and whose keys stayed as they were, must stand as they stood, and those it did not hold after them and, among themselves, in the order they first occur in the source
    /// </summary>
    void CheckTiesThroughReset(List<object> orderBefore)
    {
        CheckTogether();
        var before = new Dictionary<object, int>(UnitComparer.Instance);
        for (var i = 0; i < orderBefore.Count; ++i)
            before.TryAdd(orderBefore[i], i);
        bool isCertain(object unit)
        {
            var contributions = states.Where(state => state.Contributions.ContainsKey(unit)).Select(state => state.Contributions[unit]).ToList();
            return contributions.Count > 0 && contributions.All(contribution => contribution is OracleKey && AreAlike(contributions[0], contribution)) && (!before.ContainsKey(unit) || contributions.Count == states.Count);
        }
        var order = mirror.Select(item => unitOf!(item)!).Distinct(UnitComparer.Instance).Where(isCertain).ToList();
        object? key(object unit) =>
            states.First(state => state.Contributions.ContainsKey(unit)).Contributions[unit];
        for (var i = 1; i < order.Count; ++i)
            for (var j = i - 1; j >= 0 && keyOrder!.Compare(key(order[j]), key(order[i])) == 0; --j)
            {
                var (isHeld, wasHeld) = (before.TryGetValue(order[i], out var at), before.TryGetValue(order[j], out var earlierAt));
                if (isHeld && wasHeld)
                    ++KeptTies;
                if (isHeld ? !wasHeld || earlierAt > at : !wasHeld && states.Any(state => IsFirst(state, order[i], order[j])) && !states.Any(state => IsFirst(state, order[j], order[i])))
                {
                    Fail("announcement: reset ties", $"the reset leaves [{Show(mirror)}], where {order[j]} stands before {order[i]}, which it held as [{string.Join(", ", orderBefore)}]");
                    return;
                }
            }
    }

    /// <summary>
    /// A unit whose key changed into a tie in a step which announced nothing of it must not stand before a unit which was in that tie throughout
    /// </summary>
    void CheckSilentJoins(OracleState<T> final)
    {
        if (keyOrder is null || resets != 0)
            return;
        var order = mirror.Select(item => unitOf!(item)!).Distinct(UnitComparer.Instance).ToList();
        var heldAtStart = stepStart.Select(item => unitOf!(item)!).ToHashSet(UnitComparer.Instance);
        var silent = order.Where(unit => heldAtStart.Contains(unit) && !touches.ContainsKey(unit) && states.All(state => state.Contributions.GetValueOrDefault(unit) is OracleKey)).ToList();
        for (var i = 0; i < silent.Count; ++i)
        {
            var key = final.Contributions[silent[i]];
            if (keyOrder.Compare(states[0].Contributions[silent[i]], key) == 0)
                continue;
            for (var j = i + 1; j < silent.Count; ++j)
                if (states.All(state => keyOrder.Compare(state.Contributions[silent[j]], key) == 0))
                {
                    Fail("rest: ties", $"{silent[i]} came to share the key of {silent[j]} and stands before it, with nothing announced");
                    return;
                }
        }
    }

    /// <summary>
    /// An ordering must hold the occurrences of one unit next to one another
    /// </summary>
    void CheckTogether()
    {
        var order = mirror.Select(item => unitOf!(item)!).ToList();
        var ended = new HashSet<object>(UnitComparer.Instance);
        for (var i = 1; i < order.Count; ++i)
            if (!UnitComparer.Instance.Equals(order[i - 1], order[i]))
            {
                ended.Add(order[i - 1]);
                if (ended.Contains(order[i]))
                {
                    Fail("handler: together", $"[{Show(mirror)}] holds the occurrences of {order[i]} apart");
                    return;
                }
            }
    }

    static bool IsFirst(OracleState<T> state, object unit, object other) =>
        UnitComparer.Instance.Equals(unit, other) || state.FirstOccurrences is { } first && first.TryGetValue(unit, out var at) && first.TryGetValue(other, out var otherAt) && at < otherAt;

    /// <summary>
    /// The keys a unit may stand by: those of the states from the earliest at which what was last announced of it can have been decided
    /// </summary>
    IReadOnlyList<object?> KeysSinceJoined(object unit) =>
        [.. states.Skip(Math.Max(joined.GetValueOrDefault(unit), reached.GetValueOrDefault(unit))).SelectMany(state => Keys(state.Contributions.GetValueOrDefault(unit))).Where(key => key is not null)];

    /// <summary>
    /// The first state after another in which a unit's key is not what it was, each announcement of a unit in an ordering coming of such a change, or the same state where its key may already be any of several or never changes
    /// </summary>
    int NextChangeOfKey(object unit, int from)
    {
        if (states[from].Contributions.GetValueOrDefault(unit) is OracleChoices)
            return from;
        for (var i = from + 1; i < states.Count; ++i)
            if (!AreAlike(states[i - 1].Contributions.GetValueOrDefault(unit), states[i].Contributions.GetValueOrDefault(unit)))
                return i;
        return from;
    }

    /// <summary>
    /// Whether two contributions are the same to the query, which for an ordering's keys is whether they compare equal
    /// </summary>
    bool AreAlike(object? contribution, object? other) =>
        contribution is not OracleChoices && other is not OracleChoices && (keyOrder is not null && contribution is OracleKey && other is OracleKey ? keyOrder.Compare(contribution, other) == 0 : Equals(contribution, other));

    static IEnumerable<object?> Keys(object? contribution) =>
        contribution is OracleChoices choices ? choices.Options.Where(option => option is not null) : [contribution];

    bool Contributes(object? expected, object? actual)
    {
        if (expected is OracleChoices choices)
            return choices.Options.Any(option => Contributes(option, actual));
        if (keyOrder is not null)
            return (expected is null) == (actual is null);
        return expected is null ? actual is null : actual is T held && expected is T owed && equality.Equals(held, owed);
    }

    void Touch(T item, int occurrence)
    {
        var unit = unitOf is not null ? unitOf(item) : occurrence;
        if (unit is null)
            return;
        var count = touches[unit] = touches.GetValueOrDefault(unit) + 1;
        var changes = 0;
        for (var i = 1; i < states.Count; ++i)
        {
            var before = Contribution(states[i - 1], unit, occurrence);
            var after = Contribution(states[i], unit, occurrence);
            var occurrencesBefore = states[i - 1].Multiplicity?.GetValueOrDefault(unit) ?? 1;
            var occurrencesAfter = states[i].Multiplicity?.GetValueOrDefault(unit) ?? 1;
            if (!AreAlike(before, after))
                changes += Math.Max(1, Math.Max(occurrencesBefore, occurrencesAfter));
            else if (before is not null)
                changes += Math.Abs(occurrencesAfter - occurrencesBefore);
        }
        if (step.PassedOn is { } passedOn && passedOn.Contains(unit, UnitComparer.Instance))
            ++changes;
        if (count > changes)
            Fail("announcement: touches", $"{(unitOf is not null ? unit : $"occurrence {occurrence}")} announced {count} times where what it contributes allows {changes}{(step.PassedOn is { } passed ? $", passed on [{Show(passed)}]" : "")}, contributing [{Show(states.Select(state => Contribution(state, unit, occurrence) ?? "nothing"))}]");
    }

    bool IsPassedOn(T item, int occurrence) =>
        step.PassedOn is { } passedOn && passedOn.Contains(unitOf is not null ? unitOf(item) ?? occurrence : occurrence, UnitComparer.Instance);

    static object? Contribution(OracleState<T> state, object unit, int occurrence) =>
        state.Contributions.GetValueOrDefault(unit is int ? occurrence : unit);

    void SubjectPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IOracleSubject<T>.Count))
        {
            ++countNotices;
            var count = subject.Count;
            if (count == lastCount)
                Fail("notice: nothing changed", $"Count notified at {count} unchanged");
            lastCount = count;
        }
        else if (e.PropertyName == nameof(IOracleSubject<T>.OperationFault))
        {
            ++faultNotices;
            var fault = subject.OperationFault;
            if (DescribeTheSame(fault, lastFault))
                Fail("notice: nothing changed", "OperationFault notified unchanged");
            lastFault = fault;
        }
    }
}
