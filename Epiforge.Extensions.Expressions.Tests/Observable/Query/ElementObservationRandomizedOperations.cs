namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Random changes to a source, its elements, what its elements refer to and what its queries share, followed by a filter, a projection and an ordering which observe their elements themselves and by the same three building an observation of each element, which must announce and hold the same throughout
/// </summary>
[TestClass]
public class ElementObservationRandomizedOperations
{
    static readonly string?[] names = ["Bill", "A", "Erin", null, "Georgie", "Cliff", string.Empty, "Jo"];

    static string DescribeFault(Exception? fault) =>
        fault switch
        {
            null => "none",
            AggregateException aggregate => $"aggregate({string.Join("; ", aggregate.InnerExceptions.Select(DescribeFault).OrderBy(described => described, StringComparer.Ordinal))})",
            EvaluationFaultException evaluationFault => $"{evaluationFault.InnerException?.GetType().Name} at {evaluationFault.Element ?? "null"}",
            _ => fault.GetType().Name
        };

    sealed class Followed<TResult>
    {
        public Followed(IObservableCollectionQuery<TResult> query)
        {
            Query = query;
            query.CollectionChanged += (_, e) => Transcript.Add(ElementObservation.Describe(e));
            ((INotifyPropertyChanged)query).PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IObservableCollectionQuery<TResult>.OperationFault))
                    Transcript.Add($"fault {DescribeFault(query.OperationFault)}");
            };
        }

        public IObservableCollectionQuery<TResult> Query { get; }

        public List<string> Transcript { get; } = [];

        public string Held =>
            $"[{string.Join(", ", Query)}] fault {DescribeFault(Query.OperationFault)}";
    }

    static WatchedMember Make(Random random, List<WatchedMember> partners) =>
        new(names[random.Next(names.Length)], random.Next(10)) { Partner = random.Next(3) == 0 ? partners[random.Next(partners.Count)] : null };

    static string Mutate(Random random, ObservableRangeCollection<WatchedMember> source, WatchedMember gate, List<WatchedMember> partners)
    {
        var count = source.Count;
        var choice = random.Next(100);
        if (count == 0 || choice < 15)
        {
            var index = random.Next(count + 1);
            var added = Enumerable.Range(0, random.Next(1, 4)).Select(_ => count > 0 && random.Next(4) == 0 ? source[random.Next(count)] : Make(random, partners)).ToList();
            source.InsertRange(index, added);
            return $"insert {added.Count} at {index}";
        }
        if (choice < 27)
        {
            var removeCount = random.Next(1, Math.Min(4, count) + 1);
            var index = random.Next(count - removeCount + 1);
            source.RemoveRange(index, removeCount);
            return $"remove {removeCount} at {index}";
        }
        if (choice < 35)
        {
            var replaceCount = random.Next(1, Math.Min(3, count) + 1);
            var index = random.Next(count - replaceCount + 1);
            var replacements = Enumerable.Range(0, random.Next(1, 4)).Select(_ => Make(random, partners)).ToList();
            source.ReplaceRange(index, replaceCount, replacements);
            return $"replace {replaceCount} at {index} with {replacements.Count}";
        }
        if (choice < 42)
        {
            var moveCount = random.Next(1, Math.Min(4, count) + 1);
            var oldIndex = random.Next(count - moveCount + 1);
            var newIndex = random.Next(count - moveCount + 1);
            source.MoveRange(oldIndex, newIndex, moveCount);
            return $"move {moveCount} from {oldIndex} to {newIndex}";
        }
        if (choice < 45)
        {
            var replacement = Enumerable.Range(0, random.Next(0, 25)).Select(_ => Make(random, partners)).ToList();
            source.Reset(replacement);
            return $"reset to {replacement.Count}";
        }
        if (choice < 55)
        {
            gate.Rank = random.Next(-2, 8);
            return $"gate to {gate.Rank}";
        }
        if (choice < 65)
        {
            var partner = partners[random.Next(partners.Count)];
            partner.Rank = random.Next(10);
            return $"partner {partner.Name} to {partner.Rank}";
        }
        var target = source[random.Next(count)];
        switch (random.Next(3))
        {
            case 0:
                target.Name = names[random.Next(names.Length)];
                return $"rename to {target.Name ?? "null"}";
            case 1:
                target.Rank = random.Next(10);
                return $"rank to {target.Rank}";
            default:
                target.Partner = random.Next(2) == 0 ? null : partners[random.Next(partners.Count)];
                return $"partner to {target.Partner?.Name ?? "null"}";
        }
    }

    [TestMethod]
    [Timeout(300000)]
    public void RandomChangesAreAnnouncedAndHeldAlikeHoweverElementsAreObserved()
    {
        for (var seed = 0; seed < 25; ++seed)
            RunSeed(seed);
    }

    static void RunSeed(int seed)
    {
        var random = new Random(seed);
        var gate = new WatchedMember("gate", 3);
        var partners = Enumerable.Range(0, 4).Select(index => new WatchedMember($"partner {index}", index * 2)).ToList();
        var source = new ObservableRangeCollection<WatchedMember>(Enumerable.Range(0, 12).Select(_ => Make(random, partners)));
        var history = new List<string>();
        using var observedSource = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        using var directSource = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        (Followed<TResult> Observed, Followed<TResult> Direct) both<TResult>(Func<IObservableCollectionQuery<WatchedMember>, IObservableCollectionQuery<TResult>> build) =>
            (new(build(observedSource)), new(build(directSource)));
        var where = both(query => query.ObserveWhere(member => member.Rank > gate.Rank && member.Name!.Length > 0));
        var select = both(query => query.ObserveSelect(member => (member.Partner != null ? member.Partner.Rank : 0) + member.Rank + gate.Rank));
        var orderBy = both(query => query.ObserveOrderBy((member => (IComparable)(member.Rank * gate.Rank + member.Name!.Length), false), (member => (IComparable)(member.Partner != null ? member.Partner.Rank : -1), true)));
        void agree<TResult>(string kind, (Followed<TResult> Observed, Followed<TResult> Direct) pair)
        {
            var observed = string.Join(Environment.NewLine, pair.Observed.Transcript.Append(pair.Observed.Held));
            var direct = string.Join(Environment.NewLine, pair.Direct.Transcript.Append(pair.Direct.Held));
            if (observed != direct)
                Assert.Fail($"seed {seed}, after {history.Count} changes, the {kind} observing its elements itself differs from the one building an observation of each.{Environment.NewLine}Changes: {string.Join("; ", history.TakeLast(12))}{Environment.NewLine}Observed:{Environment.NewLine}{observed}{Environment.NewLine}Direct:{Environment.NewLine}{direct}");
            pair.Observed.Transcript.Clear();
            pair.Direct.Transcript.Clear();
        }
        try
        {
            agree("filter", where);
            agree("projection", select);
            agree("ordering", orderBy);
            for (var step = 0; step < 150; ++step)
            {
                history.Add(Mutate(random, source, gate, partners));
                agree("filter", where);
                agree("projection", select);
                agree("ordering", orderBy);
            }
        }
        finally
        {
            where.Observed.Query.Dispose();
            where.Direct.Query.Dispose();
            select.Observed.Query.Dispose();
            select.Direct.Query.Dispose();
            orderBy.Observed.Query.Dispose();
            orderBy.Direct.Query.Dispose();
        }
    }
}
