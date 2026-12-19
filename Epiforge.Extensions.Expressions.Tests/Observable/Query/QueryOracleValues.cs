namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element of a value type announcing nothing, as the oracle's plays of values make them: a number, an item and a label
/// </summary>
public interface IOracleSlot
{
    OracleItem Item { get; }

    string Label { get; }

    int N { get; }
}

/// <summary>
/// A slot equal to another where every part of it is
/// </summary>
public readonly record struct OracleSlot(int N, OracleItem Item, string Label) :
    IOracleSlot;

/// <summary>
/// A slot equal to another of the same item, whatever the rest of it holds
/// </summary>
public readonly record struct OraclePassingSlot(int N, OracleItem Item, string Label) :
    IOracleSlot
{
    public bool Equals(OraclePassingSlot other) =>
        ReferenceEquals(Item, other.Item);

    public override int GetHashCode() =>
        RuntimeHelpers.GetHashCode(Item);
}

/// <summary>
/// The shapes of lambda the plays of values are made over
/// </summary>
public enum OracleSlotShape
{
    Number,
    Label,
    Link,
    LinkThroughLink,
    Pin,
    StaticPin,
    Shared,
    LinkAndShared,
    SharedInABranch,
    Guarded,
    Faulting
}

/// <summary>
/// Plays random changes on filters and projections of values observing their elements themselves, checking what each holds, announces and faults against a model in which each occurrence is a unit of its own with its own reads of what nothing announces
/// </summary>
[TestClass]
public class QueryOracleValues
{
    /// <summary>
    /// An occurrence's value, and what nothing announces as the occurrence last read it
    /// </summary>
    sealed class Occurrence<TSlot>(TSlot slot, int pin)
    {
        public int Pin { get; set; } = pin;

        public TSlot Slot { get; } = slot;
    }

    sealed class Play<TSlot>
        where TSlot : struct, IOracleSlot
    {
        /// <summary>
        /// The kinds of step: those below <see cref="sourceKinds"/> change the source, the last moves what nothing announces, and the rest change what the lambdas read
        /// </summary>
        const int kinds = 14;

        const int sourceKinds = 7;

        public Play(int seed, OracleSlotShape shape, bool isFilter, Func<int, OracleItem, string, TSlot> make)
        {
            this.shape = shape;
            this.isFilter = isFilter;
            random = new(seed);
            targets = [.. Enumerable.Range(0, 3).Select(i => new OracleTarget($"t{i}", random.Next(8)))];
            items = [.. Enumerable.Range(0, 3).Select(i => new OracleItem($"i{i}") { Rank = random.Next(8), Team = targets[random.Next(3)], Use = random.Next(2) == 0 })];
            holder = new() { Pivot = items[0], Shared = targets[0], Threshold = random.Next(8) };
            OracleStatics.Threshold = random.Next(8);
            pool = [.. Enumerable.Range(0, 8).Select(_ => make(random.Next(8), items[random.Next(3)], random.Next(2) == 0 ? "a" : "bcd"))];
            source = new(Enumerable.Range(0, 4).Select(_ => Draw()).ToList(), true);
            occurrences = [.. source.Select(Arrive)];
        }

        readonly OracleHolder holder;
        readonly bool isFilter;
        readonly OracleItem[] items;
        readonly List<Occurrence<TSlot>> occurrences;
        readonly TSlot[] pool;
        readonly Random random;
        readonly OracleSlotShape shape;
        readonly OracleCollection<TSlot> source;
        readonly OracleTarget[] targets;
        readonly List<string> trail = [];

        /// <summary>
        /// How many steps changed what the query is owed
        /// </summary>
        public int Moved { get; private set; }

        /// <summary>
        /// What the shape reads which nothing announces, as it now is
        /// </summary>
        int Unannounced =>
            shape == OracleSlotShape.StaticPin ? OracleStatics.Threshold : holder.Threshold;

        Occurrence<TSlot> Arrive(TSlot slot) =>
            new(slot, Unannounced);

        TSlot Draw() =>
            pool[random.Next(pool.Length)];

        Expression<Func<TSlot, int>> Lambda()
        {
            static Expression Of(Expression target, string member) =>
                Expression.PropertyOrField(target, member);
            var slot = Expression.Parameter(typeof(TSlot), "slot");
            var n = Of(slot, nameof(IOracleSlot.N));
            var item = Of(slot, nameof(IOracleSlot.Item));
            var held = Expression.Constant(holder);
            return Expression.Lambda<Func<TSlot, int>>(shape switch
            {
                OracleSlotShape.Number => Expression.Multiply(n, Expression.Constant(2)),
                OracleSlotShape.Label => Expression.Add(Of(Of(slot, nameof(IOracleSlot.Label)), nameof(string.Length)), n),
                OracleSlotShape.Link => Expression.Add(Of(item, nameof(OracleItem.Rank)), n),
                OracleSlotShape.LinkThroughLink => Of(Of(item, nameof(OracleItem.Team)), nameof(OracleTarget.Rank)),
                OracleSlotShape.Pin => Expression.Subtract(n, Of(held, nameof(OracleHolder.Threshold))),
                OracleSlotShape.StaticPin => Expression.Add(n, Expression.Field(null, typeof(OracleStatics).GetField(nameof(OracleStatics.Threshold))!)),
                OracleSlotShape.Shared => Expression.Subtract(n, Of(Of(held, nameof(OracleHolder.Pivot)), nameof(OracleItem.Rank))),
                OracleSlotShape.LinkAndShared => Expression.Subtract(Of(item, nameof(OracleItem.Rank)), Of(Of(held, nameof(OracleHolder.Shared)), nameof(OracleTarget.Rank))),
                OracleSlotShape.SharedInABranch => Expression.Condition(Of(item, nameof(OracleItem.Use)), n, Of(Of(held, nameof(OracleHolder.Shared)), nameof(OracleTarget.Rank))),
                OracleSlotShape.Guarded => Expression.Condition(Of(item, nameof(OracleItem.Use)), Expression.Add(n, Of(held, nameof(OracleHolder.Threshold))), Expression.Constant(0)),
                _ => Expression.Divide(Expression.Constant(12), Expression.Subtract(Of(item, nameof(OracleItem.Rank)), Expression.Constant(3)))
            }, slot);
        }

        /// <summary>
        /// What an occurrence is owed, or nothing where the lambda throws for it
        /// </summary>
        int? Owed(Occurrence<TSlot> occurrence)
        {
            var slot = occurrence.Slot;
            return shape switch
            {
                OracleSlotShape.Number => slot.N * 2,
                OracleSlotShape.Label => slot.Label.Length + slot.N,
                OracleSlotShape.Link => slot.Item.Rank + slot.N,
                OracleSlotShape.LinkThroughLink => slot.Item.Team!.Rank,
                OracleSlotShape.Pin => slot.N - occurrence.Pin,
                OracleSlotShape.StaticPin => slot.N + occurrence.Pin,
                OracleSlotShape.Shared => slot.N - holder.Pivot!.Rank,
                OracleSlotShape.LinkAndShared => slot.Item.Rank - holder.Shared!.Rank,
                OracleSlotShape.SharedInABranch => slot.Item.Use ? slot.N : holder.Shared!.Rank,
                OracleSlotShape.Guarded => slot.Item.Use ? slot.N + occurrence.Pin : 0,
                _ => slot.Item.Rank == 3 ? null : 12 / (slot.Item.Rank - 3)
            };
        }

        /// <summary>
        /// Takes a change of the source as the arrivals and departures it is, and an item coming to be used as each of its occurrences reading afresh what nothing announces, where the shape reads it only then
        /// </summary>
        void Changing(object target, string member, NotifyCollectionChangedEventArgs? e)
        {
            if (shape == OracleSlotShape.Guarded && member == nameof(OracleItem.Use) && target is OracleItem { Use: true } used)
                foreach (var occurrence in occurrences)
                    if (ReferenceEquals(occurrence.Slot.Item, used))
                        occurrence.Pin = Unannounced;
            if (!ReferenceEquals(target, source) || e is null)
                return;
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Move:
                    var moved = occurrences.GetRange(e.OldStartingIndex, e.OldItems!.Count);
                    occurrences.RemoveRange(e.OldStartingIndex, moved.Count);
                    occurrences.InsertRange(e.NewStartingIndex, moved);
                    break;
                case NotifyCollectionChangedAction.Reset:
                    occurrences.Clear();
                    occurrences.AddRange(source.Select(Arrive));
                    break;
                default:
                    if (e.OldItems is { } oldItems)
                        occurrences.RemoveRange(e.OldStartingIndex, oldItems.Count);
                    if (e.NewItems is { } newItems)
                        occurrences.InsertRange(e.NewStartingIndex, newItems.Cast<TSlot>().Select(Arrive));
                    break;
            }
        }

        void Step(int kind)
        {
            switch (kind)
            {
                case 0:
                    source.Insert(random.Next(source.Count + 1), Draw());
                    break;
                case 1 when source.Count > 0:
                    source.RemoveAt(random.Next(source.Count));
                    break;
                case 2 when source.Count > 0:
                    source[random.Next(source.Count)] = Draw();
                    break;
                case 3 when source.Count > 0:
                    var same = random.Next(source.Count);
                    source[same] = source[same];
                    break;
                case 4 when source.Count > 1:
                    source.Move(random.Next(source.Count), random.Next(source.Count));
                    break;
                case 5 when random.Next(3) == 0:
                    source.Reset([.. Enumerable.Range(0, random.Next(5)).Select(_ => Draw())]);
                    break;
                case < sourceKinds:
                    source.AddRange([Draw(), Draw()]);
                    break;
                case 7:
                    items[random.Next(3)].Rank = random.Next(8);
                    break;
                case 8:
                    items[random.Next(3)].Team = targets[random.Next(3)];
                    break;
                case 9:
                    var flipped = items[random.Next(3)];
                    flipped.Use = !flipped.Use;
                    break;
                case 10:
                    targets[random.Next(3)].Rank = random.Next(8);
                    break;
                case 11:
                    holder.Pivot = items[random.Next(3)];
                    break;
                case 12:
                    holder.Shared = targets[random.Next(3)];
                    break;
                default:
                    holder.Threshold = random.Next(8);
                    OracleStatics.Threshold = random.Next(8);
                    break;
            }
        }

        /// <summary>
        /// Plays the steps, yielding what was wrong first, or nothing where nothing was
        /// </summary>
        public string? Run(int steps)
        {
            var previous = OracleWorld.Current;
            OracleWorld.Current = new OracleWorld { Changing = Changing };
            try
            {
                var lambda = Lambda();
                string? failure;
                using (var sourceQuery = OracleObservers.Create(true).ObserveReadOnlyList((IReadOnlyList<TSlot>)source))
                    failure = isFilter
                        ? Check(sourceQuery.ObserveWhere(Expression.Lambda<Func<TSlot, bool>>(Expression.GreaterThan(lambda.Body, Expression.Constant(3)), lambda.Parameters)), () => [.. occurrences.Where(occurrence => Owed(occurrence) > 3).Select(occurrence => occurrence.Slot)], steps, (x, y) => x.N == y.N && ReferenceEquals(x.Item, y.Item) && x.Label == y.Label)
                        : Check(sourceQuery.ObserveSelect(lambda), () => [.. occurrences.Select(occurrence => Owed(occurrence) ?? 0)], steps, (x, y) => x == y);
                failure ??= items.Concat<OracleNotifier>(targets).Append(holder).FirstOrDefault(notifier => notifier.Handlers != 0) is { } heard ? $"{heard} keeps {heard.Handlers} handlers once the query is disposed of" : null;
                return failure is null ? null : $"{failure}; after steps {string.Join(", ", trail)}";
            }
            finally
            {
                OracleWorld.Current = previous;
            }
        }

        string? Check<T>(IObservableCollectionQuery<T> query, Func<List<T>> expected, int steps, Func<T, T, bool> isSame)
        {
            using var disposing = query;
            ElementObservation.AssertObserves(query, true);
            var mirror = query.ToList();
            Action? armed = null;
            string? announcedWrongly = null;
            query.CollectionChanged += (_, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Reset)
                {
                    mirror.Clear();
                    mirror.AddRange(query);
                    return;
                }
                var old = e.OldItems?.Cast<T>().ToList() ?? [];
                var @new = e.NewItems?.Cast<T>().ToList() ?? [];
                if (old.Count > 0)
                {
                    if (!AreSame(mirror.Skip(e.OldStartingIndex).Take(old.Count).ToList(), old))
                        announcedWrongly ??= "an announcement took away what the query had not given";
                    mirror.RemoveRange(e.OldStartingIndex, old.Count);
                }
                if (!isFilter && e.Action == NotifyCollectionChangedAction.Replace && AreSame(old, @new))
                    announcedWrongly ??= "a replacement was announced which replaced nothing";
                if (@new.Count > 0)
                    mirror.InsertRange(e.NewStartingIndex, @new);
            };
            query.CollectionChanged += (_, _) =>
                Interlocked.Exchange(ref armed, null)?.Invoke();
            var last = expected();
            var failure = AtRest();
            for (var i = 0; i < steps && failure is null; ++i)
            {
                var kind = random.Next(kinds);
                if (random.Next(4) == 0)
                {
                    var armedKind = random.Next(kinds - 1);
                    trail.Add($"{kind} then {armedKind} within it");
                    armed = () => Step(armedKind);
                }
                else
                    trail.Add($"{kind}");
                Step(kind);
                armed = null;
                failure = AtRest();
            }
            return failure;

            bool AreSame(List<T> x, List<T> y) =>
                x.Count == y.Count && x.Zip(y, isSame).All(same => same);

            string? AtRest()
            {
                var owed = expected();
                if (!AreSame(owed, last))
                    ++Moved;
                last = owed;
                if (!AreSame(owed, query.ToList()))
                    return $"the query holds [{string.Join(", ", query)}] rather than [{string.Join(", ", owed)}]";
                if (!AreSame(owed, mirror))
                    return $"the query's announcements come to [{string.Join(", ", mirror)}] rather than [{string.Join(", ", owed)}]";
                if (announcedWrongly is not null)
                    return announcedWrongly;
                var faults = query.OperationFault is AggregateException aggregate ? aggregate.Flatten().InnerExceptions.Count : query.OperationFault is null ? 0 : 1;
                var owedFaults = occurrences.Count(occurrence => Owed(occurrence) is null);
                return faults == owedFaults ? null : $"the query has {faults} faults rather than {owedFaults}";
            }
        }
    }

    static void PlaySeeds<TSlot>(OracleSlotShape shape, bool isFilter, Func<int, OracleItem, string, TSlot> make)
        where TSlot : struct, IOracleSlot
    {
        var moved = 0;
        for (var seed = 1; seed <= 40; ++seed)
        {
            var play = new Play<TSlot>(seed, shape, isFilter, make);
            if (play.Run(40) is { } failure)
                Assert.Fail($"seed {seed}: {failure}");
            moved += play.Moved;
        }
        Assert.IsTrue(moved > 100, $"the plays changed what the query is owed {moved} times, too few to try it");
    }

    /// <summary>
    /// A filter or a projection of values observes them itself and is right at rest and in all it announces, whatever is done to its source and to what its lambda reads, by its own handlers as well
    /// </summary>
    [TestMethod]
    [DataRow(OracleSlotShape.Number, false, false)]
    [DataRow(OracleSlotShape.Number, false, true)]
    [DataRow(OracleSlotShape.Number, true, false)]
    [DataRow(OracleSlotShape.Number, true, true)]
    [DataRow(OracleSlotShape.Label, false, false)]
    [DataRow(OracleSlotShape.Label, false, true)]
    [DataRow(OracleSlotShape.Label, true, false)]
    [DataRow(OracleSlotShape.Label, true, true)]
    [DataRow(OracleSlotShape.Link, false, false)]
    [DataRow(OracleSlotShape.Link, false, true)]
    [DataRow(OracleSlotShape.Link, true, false)]
    [DataRow(OracleSlotShape.Link, true, true)]
    [DataRow(OracleSlotShape.LinkThroughLink, false, false)]
    [DataRow(OracleSlotShape.LinkThroughLink, false, true)]
    [DataRow(OracleSlotShape.LinkThroughLink, true, false)]
    [DataRow(OracleSlotShape.LinkThroughLink, true, true)]
    [DataRow(OracleSlotShape.Pin, false, false)]
    [DataRow(OracleSlotShape.Pin, false, true)]
    [DataRow(OracleSlotShape.Pin, true, false)]
    [DataRow(OracleSlotShape.Pin, true, true)]
    [DataRow(OracleSlotShape.StaticPin, false, false)]
    [DataRow(OracleSlotShape.StaticPin, false, true)]
    [DataRow(OracleSlotShape.StaticPin, true, false)]
    [DataRow(OracleSlotShape.StaticPin, true, true)]
    [DataRow(OracleSlotShape.Shared, false, false)]
    [DataRow(OracleSlotShape.Shared, false, true)]
    [DataRow(OracleSlotShape.Shared, true, false)]
    [DataRow(OracleSlotShape.Shared, true, true)]
    [DataRow(OracleSlotShape.LinkAndShared, false, false)]
    [DataRow(OracleSlotShape.LinkAndShared, false, true)]
    [DataRow(OracleSlotShape.LinkAndShared, true, false)]
    [DataRow(OracleSlotShape.LinkAndShared, true, true)]
    [DataRow(OracleSlotShape.SharedInABranch, false, false)]
    [DataRow(OracleSlotShape.SharedInABranch, false, true)]
    [DataRow(OracleSlotShape.SharedInABranch, true, false)]
    [DataRow(OracleSlotShape.SharedInABranch, true, true)]
    [DataRow(OracleSlotShape.Guarded, false, false)]
    [DataRow(OracleSlotShape.Guarded, false, true)]
    [DataRow(OracleSlotShape.Guarded, true, false)]
    [DataRow(OracleSlotShape.Guarded, true, true)]
    [DataRow(OracleSlotShape.Faulting, false, false)]
    [DataRow(OracleSlotShape.Faulting, false, true)]
    [DataRow(OracleSlotShape.Faulting, true, false)]
    [DataRow(OracleSlotShape.Faulting, true, true)]
    public void AQueryOfValuesIsWhatItsModelSays(OracleSlotShape shape, bool isFilter, bool equalityPassesOver)
    {
        if (equalityPassesOver)
            PlaySeeds<OraclePassingSlot>(shape, isFilter, (n, item, label) => new(n, item, label));
        else
            PlaySeeds<OracleSlot>(shape, isFilter, (n, item, label) => new(n, item, label));
    }
}
