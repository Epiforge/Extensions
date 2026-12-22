namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler subscribed to a grouping, which a consumer holds itself rather than a reference to it, which throws silences no handler subscribed after it to the same event, keeps the change of the query the grouping is of from nothing, and has what it threw reported as a handler's, naming the grouping, however the change came to raise the event
/// </summary>
[TestClass]
public class GroupingHandlersPastThrows
{
    public sealed class HandlerException :
        Exception
    {
        public HandlerException() :
            base("a handler of a grouping throws")
        {
        }
    }

    sealed class Item(int key) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int key = key;

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public int Key
        {
            get => key;
            set
            {
                key = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => handlers -= value;
        }
    }

    sealed class MadeKey(int value) :
        IDisposable,
        IEquatable<MadeKey>
    {
        public void Dispose()
        {
        }

        public bool Equals(MadeKey? other) =>
            other is not null && Value == other.Value;

        public override bool Equals(object? obj) =>
            Equals(obj as MadeKey);

        public override int GetHashCode() =>
            Value;

        public int Value { get; } = value;
    }

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> Groupings<TKey, TElement>(string owner, IObservableCollectionQuery<TElement> sourceQuery, Expression<Func<TElement, TKey>> keySelector)
        where TKey : notnull =>
        owner == "lookup" ? sourceQuery.ObserveToLookup(keySelector) : sourceQuery.ObserveGroupBy(keySelector);

    /// <summary>
    /// Subscribes to the event named of a grouping a handler which throws and then one which is heard
    /// </summary>
    static void Subscribe(object grouping, string eventName, ThrownOnPurpose onPurpose, Action heard)
    {
        switch (eventName)
        {
            case "CollectionChanged":
                ((INotifyCollectionChanged)grouping).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>((_, _) => throw onPurpose.Keep(new HandlerException()));
                ((INotifyCollectionChanged)grouping).CollectionChanged += (_, _) => heard();
                break;
            case "DisposalOverridden":
                ((INotifyDisposalOverridden)grouping).DisposalOverridden += onPurpose.Handler<EventHandler>((_, _) => throw onPurpose.Keep(new HandlerException()));
                ((INotifyDisposalOverridden)grouping).DisposalOverridden += (_, _) => heard();
                break;
            case "Disposed":
                ((INotifyDisposed)grouping).Disposed += onPurpose.Handler<EventHandler>((_, _) => throw onPurpose.Keep(new HandlerException()));
                ((INotifyDisposed)grouping).Disposed += (_, _) => heard();
                break;
            case "Disposing":
                ((INotifyDisposing)grouping).Disposing += onPurpose.Handler<EventHandler>((_, _) => throw onPurpose.Keep(new HandlerException()));
                ((INotifyDisposing)grouping).Disposing += (_, _) => heard();
                break;
            case "PropertyChanged":
                ((INotifyPropertyChanged)grouping).PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((_, _) => throw onPurpose.Keep(new HandlerException()));
                ((INotifyPropertyChanged)grouping).PropertyChanged += (_, _) => heard();
                break;
            default:
                ((INotifyPropertyChanging)grouping).PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>((_, _) => throw onPurpose.Keep(new HandlerException()));
                ((INotifyPropertyChanging)grouping).PropertyChanging += (_, _) => heard();
                break;
        }
    }

    [TestMethod]
    [DataRow("grouping", "CollectionChanged")]
    [DataRow("grouping", "DisposalOverridden")]
    [DataRow("grouping", "Disposed")]
    [DataRow("grouping", "Disposing")]
    [DataRow("grouping", "Disposing, refused")]
    [DataRow("grouping", "PropertyChanged")]
    [DataRow("grouping", "PropertyChanging")]
    [DataRow("lookup", "CollectionChanged")]
    [DataRow("lookup", "DisposalOverridden")]
    [DataRow("lookup", "Disposed")]
    [DataRow("lookup", "Disposing")]
    [DataRow("lookup", "Disposing, refused")]
    [DataRow("lookup", "PropertyChanged")]
    [DataRow("lookup", "PropertyChanging")]
    public void AHandlerAfterOneWhichThrowsStillHears(string owner, string eventName)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var source = new ObservableRangeCollection<int>([1, 3, 2]);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var groupings = Groupings(owner, sourceQuery, value => value % 2);
        var grouping = groupings.Single(group => group.Key == 1);
        var heard = 0;
        Subscribe(grouping, eventName.Split(',')[0], onPurpose, () => ++heard);
        var reached = Caught(eventName switch
        {
            "DisposalOverridden" or "Disposing, refused" => grouping.Dispose,
            "Disposed" or "Disposing" => groupings.Dispose,
            _ => () => source.Add(5)
        });
        onPurpose.AssertReported(reported, reached, "the change");
        Assert.AreEqual(onPurpose.Thrown.Count, heard, "the handler subscribed after the one which threw was not called as often as it was");
        Assert.IsTrue(reported.Reports.All(report => ReferenceEquals(((CollectionObserverUnhandledExceptionEventArgs)report).Query, grouping)), "a report does not name the grouping whose handler threw");
        groupings.Dispose();
    }

    [TestMethod]
    [DataRow("a key", "Disposing")]
    [DataRow("a key", "Disposed")]
    [DataRow("a key", "PropertyChanging")]
    [DataRow("a key", "PropertyChanged")]
    [DataRow("a removal", "Disposing")]
    [DataRow("a removal", "Disposed")]
    [DataRow("a removal of everything", "Disposing")]
    [DataRow("a removal of everything", "Disposed")]
    [DataRow("a reset", "Disposing")]
    [DataRow("a reset", "Disposed")]
    [DataRow("a disposal", "Disposing")]
    [DataRow("a disposal", "Disposed")]
    public void AChangeWhichDisposesOfAGroupingIsMadeWholeThoughItsHandlerThrows(string change, string eventName)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var first = new Item(1);
        var second = new Item(2);
        var third = new Item(3);
        var source = new ObservableRangeCollection<Item>([first, second]);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        var groupings = sourceQuery.ObserveGroupBy(item => item.Key);
        var before = groupings.ToArray();
        Subscribe(groupings.Single(group => group.Key == 1), eventName, onPurpose, () => { });
        var reached = Caught(change switch
        {
            "a key" => () => first.Key = 2,
            "a removal" => () => source.Remove(first),
            "a removal of everything" => () => source.RemoveRange(0, 2),
            "a reset" => () => source.Reset([second, third]),
            _ => groupings.Dispose
        });
        onPurpose.AssertReported(reported, reached, change);
        if (change != "a disposal")
            CollectionAssert.AreEquivalent(source.GroupBy(item => item.Key).Select(group => (group.Key, group.Count())).ToArray(), groupings.Select(group => (group.Key, group.Count)).ToArray(), "the groups are not those of the elements the source holds");
        Assert.AreEqual(change is "a removal of everything" or "a disposal", before.All(group => group.IsDisposed), "the groups which are gone are not those disposed of");
        foreach (var item in new[] { first, second, third })
            Assert.AreEqual(change != "a disposal" && source.Contains(item) ? 1 : 0, item.Handlers, $"the element of key {item.Key} is not observed as it is to be");
        groupings.Dispose();
    }

    [TestMethod]
    [DataRow("grouping", "PropertyChanging")]
    [DataRow("grouping", "PropertyChanged")]
    [DataRow("lookup", "PropertyChanging")]
    [DataRow("lookup", "PropertyChanged")]
    public void AGroupingStandsOnTheKeyItsRemainingElementHasThoughItsHandlerThrows(string owner, string eventName)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var options = new ExpressionObserverOptions();
        options.AddConstructedTypeDisposal(typeof(MadeKey), typeof(int));
        var source = new ObservableRangeCollection<Item>([new Item(1), new Item(1)]);
        using var sourceQuery = new CollectionObserver(new ExpressionObserver(options)).ObserveReadOnlyList(source);
        using var groupings = Groupings(owner, sourceQuery, item => new MadeKey(item.Key));
        var grouping = groupings.Single();
        var stoodOn = grouping.Key;
        Subscribe(grouping, eventName, onPurpose, () => { });
        var reached = Caught(() => source.RemoveAt(0));
        onPurpose.AssertReported(reported, reached, "the removal");
        Assert.AreSame(grouping, groupings.Single());
        Assert.AreEqual(1, grouping.Count);
        Assert.AreNotSame(stoodOn, grouping.Key, "the grouping still stands on the key of the element removed");
    }

    [TestMethod]
    [DataRow("grouping", "PropertyChanging")]
    [DataRow("grouping", "PropertyChanged")]
    [DataRow("lookup", "PropertyChanging")]
    [DataRow("lookup", "PropertyChanged")]
    public void EveryGroupingShowsTheFaultOfItsQueryThoughAHandlerOfTheFirstThrows(string owner, string eventName)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var faulting = new Item(3);
        var source = new ObservableRangeCollection<Item>([new Item(1), new Item(2), faulting]);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyList(source);
        using var groupings = Groupings(owner, sourceQuery, item => 6 / item.Key);
        var kept = groupings.Take(2).ToArray();
        Subscribe(kept[0], eventName, onPurpose, () => { });
        var reached = Caught(() => faulting.Key = 0);
        onPurpose.AssertReported(reported, reached, "the change");
        Assert.IsNotNull(groupings.OperationFault, "the query did not fault, so this row does not try what it is for");
        Assert.IsTrue(kept.All(grouping => grouping.OperationFault is not null), "a grouping does not show the fault of its query");
    }
}
