namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Whatever is built over a concatenation reports a fault exactly while one of its operands does, however the fault came and however it goes
/// </summary>
[TestClass]
public class FaultsOfAConcatenationsOperands
{
    sealed class ImmediateSynchronizationContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    sealed class Keyed(string tag, int key) :
        PropertyChangeNotifier
    {
        int key = key;

        public int Key
        {
            get => key;
            set => SetBackedProperty(ref key, in value);
        }

        public string Tag { get; } = tag;
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(30);

    static readonly Dictionary<string, Func<IObservableCollectionQuery<Keyed>, Keyed, (IDisposable Query, Func<Exception?> Fault)>> kinds = new()
    {
        ["aggregate"] = (source, _) => Of(source.ObserveAggregate(() => 0, (sum, element) => sum + 1, sum => sum)),
        ["all"] = (source, _) => Of(source.ObserveAll(element => element.Key >= 0)),
        ["any"] = (source, _) => Of(source.ObserveAny()),
        ["any matching"] = (source, _) => Of(source.ObserveAny(element => element.Key >= 0)),
        ["append"] = (source, _) => Of(source.ObserveAppend(new Keyed("appended", 9))),
        ["average"] = (source, _) => Of(source.ObserveAverage(element => element.Key)),
        ["cast"] = (source, _) => Of(source.ObserveCast<object>()),
        ["concatenation"] = (source, _) => Of(source),
        ["concatenation, first"] = (source, _) => Of(source.ObserveConcat(source.ObserveSkip(100))),
        ["concatenation, second"] = (source, _) => Of(source.ObserveSkip(100).ObserveConcat(source)),
        ["count"] = (source, _) => Of(source.ObserveCount()),
        ["count matching"] = (source, _) => Of(source.ObserveCount(element => element.Key >= 0)),
        ["dictionary"] = (source, _) => Of(source.ObserveToDictionary(element => element.Tag)),
        ["distinct"] = (source, _) => Of(source.ObserveDistinct()),
        ["element at"] = (source, _) => Of(source.ObserveElementAt(0)),
        ["element at a position computed from the count"] = (source, _) => Of(source.ObserveElementAt(count => count - 1)),
        ["element of the maximum key"] = (source, _) => Of(source.ObserveMaxBy(element => element.Key)),
        ["filter"] = (source, _) => Of(source.ObserveWhere(element => element.Key >= 0)),
        ["first"] = (source, _) => Of(source.ObserveFirst()),
        ["flattening"] = (source, _) => Of(source.ObserveSelectMany(element => new[] { element.Key })),
        ["grouping"] = (source, _) => Of(source.ObserveGroupBy(element => element.Key % 2)),
        ["individual changes"] = (source, _) => Of(source.ObserveIndividualChanges()),
        ["last"] = (source, _) => Of(source.ObserveLast()),
        ["lookup"] = (source, _) => Of(source.ObserveToLookup(element => element.Key % 2)),
        ["maximum"] = (source, _) => Of(source.ObserveMax(element => element.Key)),
        ["minimum"] = (source, _) => Of(source.ObserveMin(element => element.Key)),
        ["ordering"] = (source, _) => Of(source.ObserveOrderBy(element => element.Key)),
        ["prepend"] = (source, _) => Of(source.ObservePrepend(new Keyed("prepended", 9))),
        ["projection"] = (source, _) => Of(source.ObserveSelect(element => element.Key)),
        ["rank"] = (source, member) => Of(source.ObserveRank(member, element => element.Key, false)),
        ["single matching"] = (source, member) => Of(source.ObserveSingle(element => element == member)),
        ["skip"] = (source, _) => Of(source.ObserveSkip(1)),
        ["slice"] = (source, _) => Of(source.ObserveSlice(..^1)),
        ["sum"] = (source, _) => Of(source.ObserveSum(element => element.Key)),
        ["sync root"] = (source, _) => Of(source.ObserveUsingSyncRoot(new object())),
        ["sync root, eventually"] = (source, _) => Of(source.ObserveUsingSyncRootEventually(new object())),
        ["synchronization callback"] = (source, _) => Of(source.ObserveUsingSynchronizationCallback(new object(), (collection, context, accessMethod, writeAccess) => accessMethod())),
        ["synchronization callback, eventually"] = (source, _) => Of(source.ObserveUsingSynchronizationCallbackEventually(new object(), (collection, context, accessMethod, writeAccess) => accessMethod())),
        ["synchronization context"] = (source, _) => Of(source.ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext())),
        ["synchronization context, eventually"] = (source, _) => Of(source.ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext())),
        ["take"] = (source, _) => Of(source.ObserveTake(2)),
        ["type filter"] = (source, _) => Of(source.ObserveOfType<Keyed>())
    };

    static (IDisposable Query, Func<Exception?> Fault) Of<TElement>(IObservableCollectionQuery<TElement> query) =>
        (query, () => query.OperationFault);

    static (IDisposable Query, Func<Exception?> Fault) Of<TKey, TValue>(IObservableDictionaryQuery<TKey, TValue> query)
        where TKey : notnull =>
        (query, () => query.OperationFault);

    static (IDisposable Query, Func<Exception?> Fault) Of<TResult>(IObservableScalarQuery<TResult> query) =>
        (query, () => query.Evaluation.Fault);

    public static IEnumerable<object[]> Rows =>
        from kind in kinds.Keys from side in new[] { "first", "second", "both", "both, unlike", "second of another observer", "first, nested", "second, nested" } from isBuiltFaulted in new[] { false, true } from direct in new[] { false, true } select new object[] { kind, side, isBuiltFaulted, direct };

    /// <summary>
    /// The query agrees with the operand as it is built, as faults come and go, and as the operand's own source is changed
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void WhatIsBuiltOverAConcatenationReportsAFaultExactlyWhileAnOperandDoes(string kind, string side, bool isBuiltFaulted, bool direct)
    {
        var member = new Keyed("member", 2);
        var outsider = new Keyed("outsider", isBuiltFaulted ? 1 : 3);
        var outsiders = new ObservableRangeCollection<Keyed>([outsider]);
        var stranger = new Keyed("stranger", isBuiltFaulted ? 1 : 3);
        var observer = ElementObservation.Observer(direct);
        using var members = observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([member]));
        using var filter = (side is "second of another observer" ? ElementObservation.Observer(direct) : observer).ObserveReadOnlyList(outsiders).ObserveWhere(element => 10 / (element.Key - 1) > 100);
        using var unlike = observer.ObserveReadOnlyList(outsiders).ObserveWhere(element => 10 / (element.Key - 1) > 200);
        using var concatenated = side switch
        {
            "first" => filter.ObserveConcat(members),
            "second" or "second of another observer" => members.ObserveConcat(filter),
            "both" => filter.ObserveConcat(filter).ObserveConcat(members),
            "both, unlike" => filter.ObserveConcat(unlike).ObserveConcat(members),
            "first, nested" => filter.ObserveSkip(0).ObserveConcat(members).ObserveConcat(members.ObserveSkip(100)),
            "second, nested" => members.ObserveSkip(100).ObserveConcat(members.ObserveConcat(filter.ObserveTake(9))),
            _ => throw new ArgumentOutOfRangeException(nameof(side))
        };
        var (query, fault) = kinds[kind](concatenated, member);
        using (query)
        {
            Agree("being built");
            outsider.Key = isBuiltFaulted ? 3 : 1;
            Agree("the first change of an element");
            outsider.Key = 1;
            Agree("the fault came");
            outsider.Key = 3;
            Agree("the fault cleared");
            stranger.Key = 1;
            outsiders.Add(stranger);
            Agree("a faulting element was added");
            outsider.Key = 1;
            Agree("another element faulted");
            outsiders.RemoveAt(1);
            Agree("one of two was removed");
            outsiders.RemoveAt(0);
            Agree("the last faulting element was removed");
            outsiders.Reset([outsider, stranger]);
            Agree("a reset brought both");
            outsiders[0] = member;
            Agree("one was replaced");
            outsiders.ReplaceRange(0, 2, [member]);
            Agree("both were replaced");
            outsiders.Reset([stranger]);
            Agree("a reset brought one");
            outsiders.Clear();
            Agree("the source was cleared");
        }

        void Agree(string after)
        {
            var isFaulted = filter.OperationFault is not null;
            Assert.AreEqual(outsiders.Any(element => element.Key == 1), isFaulted, $"after {after}, the operand itself did not report as it should");
            Assert.IsTrue(SpinWait.SpinUntil(() => fault() is not null == isFaulted, kind.EndsWith("eventually") ? patience / 10 : TimeSpan.Zero), $"after {after}, the operand {(isFaulted ? "had" : "had no")} fault, and the query reported {fault()?.GetType().Name ?? "none"}");
        }
    }

    /// <summary>
    /// Two threads fault and clear the two operands at once while a third builds queries over the concatenation, after which each reports the faults its operands are left with
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsBuiltOverAConcatenationReportsTheFaultsLeftByTwoThreads(bool direct)
    {
        for (var round = 0; round < 60; ++round)
        {
            var observer = ElementObservation.Observer(direct);
            var elements = new[] { new Keyed("one", 3), new Keyed("two", 3) };
            var filters = elements.Select(element => observer.ObserveReadOnlyList(new ObservableRangeCollection<Keyed>([element])).ObserveWhere(held => 10 / (held.Key - 1) > 100)).ToArray();
            using var concatenated = filters[0].ObserveConcat(filters[1]);
            using var before = concatenated.ObserveSkip(0);
            var ends = new[] { (round & 1) != 0, (round & 2) != 0 };
            using var start = new ManualResetEventSlim();
            var toggling = Enumerable.Range(0, 2).Select(side => new Thread(() =>
            {
                start.Wait();
                for (var i = 0; i < 100; ++i)
                    elements[side].Key = i % 2 == 0 ? 1 : 3;
                elements[side].Key = ends[side] ? 1 : 3;
            }) { IsBackground = true }).ToArray();
            var built = new List<IObservableCollectionQuery<Keyed>>();
            var building = new Thread(() =>
            {
                start.Wait();
                for (var i = 0; i < 10; ++i)
                    built.Add(concatenated.ObserveSlice(..(i + 1)));
            }) { IsBackground = true };
            var threads = toggling.Append(building).ToArray();
            foreach (var thread in threads)
                thread.Start();
            start.Set();
            foreach (var thread in threads)
                Assert.IsTrue(thread.Join(patience), "a thread never finished");
            var expected = ends.Count(isFaulted => isFaulted);
            foreach (var query in built.Append(before).Append(concatenated))
                Assert.AreEqual(expected, query.OperationFault switch { null => 0, AggregateException aggregate => aggregate.InnerExceptions.Count, _ => 1 }, $"in round {round}, {query} reported {query.OperationFault}");
            foreach (var query in built)
                query.Dispose();
        }
    }
}
