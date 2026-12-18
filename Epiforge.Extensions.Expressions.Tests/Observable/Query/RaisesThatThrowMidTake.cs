namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler which throws as a query raises one step of a change costs the query none of the steps after it, and none of what it lets go of once the change is taken: the query rests holding what its source does, and an element which has left keeps no handler of the query's
/// </summary>
[TestClass]
public class RaisesThatThrowMidTake
{
    public sealed class Keyed(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;

        public int HandlerCount =>
            handlers?.GetInvocationList().Length ?? 0;

        public int Key =>
            Rank < 0 ? throw new InvalidOperationException($"{Label}'s key") : Rank;

        public string Label { get; } = label;

        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => handlers -= value;
        }

        public override string ToString() =>
            Label;
    }

    static string Expected(IEnumerable<Keyed> source) =>
        string.Join(",", source.Where(keyed => keyed.Rank >= 0).OrderBy(keyed => keyed.Rank).Select(keyed => keyed.Label));

    static void ThrowOnceOnFault(IObservableCollectionQuery<Keyed> query, ThrownOnPurpose onPurpose, Action threw)
    {
        var thrown = false;
        ((INotifyPropertyChanged)query).PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((_, e) =>
        {
            if (e.PropertyName == nameof(IObservableCollectionQuery<Keyed>.OperationFault) && !thrown)
            {
                thrown = true;
                threw();
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's fault threw"));
            }
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOrderingWhoseFaultHandlerThrowsAsElementsArriveHoldsWhatItsSourceDoes(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Keyed>([new Keyed("a", 1), new Keyed("b", 3)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(keyed => (IComparable)keyed.Key);
        var threw = false;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        ThrowOnceOnFault(query, onPurpose, () => threw = true);
        try
        {
            source.AddRange([new Keyed("c", 2), new Keyed("bad", -1), new Keyed("d", 4)]);
        }
        catch (InvalidOperationException)
        {
        }
        Assert.IsTrue(threw, "no handler threw, so this row does not try what it is for");
        Assert.AreEqual(Expected(source), string.Join(",", query.Select(keyed => keyed.Label)), "the ordering does not hold what its source does");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOrderingWhoseFaultHandlerThrowsAsElementsLeaveHoldsWhatItsSourceDoes(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Keyed>([new Keyed("a", 1), new Keyed("bad", -1), new Keyed("b", 3), new Keyed("c", 5)]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(keyed => (IComparable)keyed.Key);
        var threw = false;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        ThrowOnceOnFault(query, onPurpose, () => threw = true);
        try
        {
            source.RemoveRange(1, 3);
        }
        catch (InvalidOperationException)
        {
        }
        Assert.IsTrue(threw, "no handler threw, so this row does not try what it is for");
        Assert.AreEqual(Expected(source), string.Join(",", query.Select(keyed => keyed.Label)), "the ordering does not hold what its source does");
    }

    [TestMethod]
    [DataRow("where", "remove")]
    [DataRow("where", "reset")]
    [DataRow("select", "remove")]
    [DataRow("select", "reset")]
    [DataRow("order by", "remove")]
    [DataRow("order by", "reset")]
    public void AnElementWhichLeavesAsAHandlerThrowsKeepsNoHandlerOfTheQuerys(string kind, string change)
    {
        var leaving = new Keyed("leaving", 1);
        var source = new ObservableRangeCollection<Keyed>([leaving, new Keyed("b", 3)]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        IDisposable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(keyed => keyed.Rank > 0),
            "select" => sourceQuery.ObserveSelect(keyed => keyed.Rank),
            _ => sourceQuery.ObserveOrderBy(keyed => (IComparable)keyed.Rank)
        };
        using (query)
        {
            Assert.AreEqual(1, leaving.HandlerCount, "the query does not listen to the element, so this row does not try what it is for");
            var threw = false;
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) =>
            {
                if (threw)
                    return;
                threw = true;
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's change threw"));
            });
            try
            {
                if (change == "remove")
                    source.RemoveAt(0);
                else
                    source.Reset([new Keyed("n", 2)]);
            }
            catch (InvalidOperationException)
            {
            }
            Assert.IsTrue(threw, "no handler threw, so this row does not try what it is for");
            Assert.AreEqual(0, leaving.HandlerCount, "an element which left the query as a handler threw kept the query's handler");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ARankFollowsAKeyChangeWhoseHandlerThrows(bool observesElementsDirectly)
    {
        var a = new Keyed("a", 1);
        var b = new Keyed("b", 3);
        var source = new ObservableRangeCollection<Keyed>([a, b]);
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy(keyed => (IComparable)keyed.Key);
        using var rank = sourceQuery.ObserveRank(b, keyed => (IComparable)keyed.Key, false);
        Assert.AreEqual((1, 1), rank.Evaluation.Result, "the rank is not what this row begins with");
        var threw = false;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) =>
        {
            if (threw)
                return;
            threw = true;
            throw onPurpose.Keep(new InvalidOperationException("a handler of the ordering's change threw"));
        });
        try
        {
            a.Rank = 5;
        }
        catch (InvalidOperationException)
        {
        }
        Assert.IsTrue(threw, "no handler threw, so this row does not try what it is for");
        Assert.AreEqual((0, 1), rank.Evaluation.Result, "the rank did not follow the key change whose handler threw");
    }
}
