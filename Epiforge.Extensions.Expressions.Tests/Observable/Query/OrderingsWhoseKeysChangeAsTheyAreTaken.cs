namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An ordering built, or built again by a reset of its source, while another thread changes an element's key at a moment the row chooses, which once both threads have ended holds what an ordering made then holds
/// </summary>
[TestClass]
public class OrderingsWhoseKeysChangeAsTheyAreTaken
{
    /// <summary>
    /// A key which lets another thread through as it is compared
    /// </summary>
    sealed class Key(int rank) :
        IComparable
    {
        internal static Action? Comparing;

        public int CompareTo(object? obj)
        {
            Interlocked.Exchange(ref Comparing, null)?.Invoke();
            return Rank.CompareTo(((Key)obj!).Rank);
        }

        int Rank { get; } = rank;
    }

    /// <summary>
    /// An element which lets another thread through as its key is read, before or after its getter has taken what it is to yield
    /// </summary>
    sealed class Ranked(string name, int rank) :
        PropertyChangeNotifier
    {
        Key? key = new(rank);
        internal Action? Taken;
        internal Action? Taking;

        public Key SortedBy
        {
            get
            {
                Interlocked.Exchange(ref Taking, null)?.Invoke();
                var taken = Volatile.Read(ref key);
                Interlocked.Exchange(ref Taken, null)?.Invoke();
                return taken ?? throw new InvalidOperationException("the element has no key");
            }
        }

        internal void Take(int? newRank)
        {
            Volatile.Write(ref key, newRank is { } rank ? new(rank) : null);
            OnPropertyChanged(nameof(SortedBy));
        }

        public override string ToString() =>
            name;
    }

    static string Shown(IObservableCollectionQuery<Ranked> ordering) =>
        $"{string.Join(",", ordering)} | {string.Join(",", Faults(ordering.OperationFault).OrderBy(fault => fault, StringComparer.Ordinal))}";

    static IEnumerable<string> Faults(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Faults),
            EvaluationFaultException elementFault => [$"{elementFault.Element}: {elementFault.InnerException!.Message}"],
            _ => [fault.Message]
        };

    public static IEnumerable<object[]> Cases =>
        from isReset in new[] { false, true }
        from observesElementsDirectly in new[] { false, true }
        from moment in new[] { "before the key is read", "as the key read is yielded", "as keys are compared" }
        from change in new[] { "moves", "faults", "is sound again" }
        select new object[] { isReset, observesElementsDirectly, moment, change };

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void AnOrderingHoldsWhatOneMadeOnceNothingChangesHolds(bool isReset, bool observesElementsDirectly, string moment, string change)
    {
        var a = new Ranked("a", 1);
        var b = new Ranked("b", 2);
        var c = new Ranked("c", 3);
        var d = new Ranked("d", 4);
        if (change == "is sound again")
            a.Take(null);
        var source = new ObservableRangeCollection<Ranked>(isReset ? [d] : [a, b, c, d]);
        using var sourceQuery = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })).ObserveReadOnlyList(source);
        using var before = isReset ? sourceQuery.ObserveOrderBy(ranked => ranked.SortedBy) : null;
        Thread? other = null;
        var changed = new ManualResetEventSlim();
        void LetThrough()
        {
            other = new Thread(() =>
            {
                a.Take(change == "faults" ? null : 9);
                changed.Set();
            }) { IsBackground = true };
            other.Start();
            changed.Wait(TimeSpan.FromSeconds(1));
        }
        if (moment == "before the key is read")
            a.Taking = LetThrough;
        else if (moment == "as the key read is yielded")
            a.Taken = LetThrough;
        else
            Key.Comparing = LetThrough;
        if (isReset)
            source.Reset([a, b, c, d]);
        using var built = isReset ? null : sourceQuery.ObserveOrderBy(ranked => ranked.SortedBy);
        var ordering = before ?? built!;
        Assert.IsNotNull(other, "the other thread was never let through");
        Assert.IsTrue(other.Join(TimeSpan.FromSeconds(10)), "the other thread never ended");
        using var freshSource = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })).ObserveReadOnlyList(source);
        using var fresh = freshSource.ObserveOrderBy(ranked => ranked.SortedBy);
        Assert.AreEqual(change == "faults" ? "b,c,d | a: the element has no key" : "b,c,d,a | ", Shown(fresh), "an ordering made once nothing changes does not hold what this row expects of it");
        Assert.AreEqual(Shown(fresh), Shown(ordering));
        a.Take(0);
        Assert.AreEqual("a,b,c,d | ", Shown(ordering), "the ordering did not follow a later change");
    }
}
