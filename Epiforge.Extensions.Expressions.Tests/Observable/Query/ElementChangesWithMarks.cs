namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter whose predicate reads a member of its element only within an operand not always evaluated, given changes of its elements on one thread or several, whether it observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ElementChangesWithMarks
{
    /// <summary>
    /// An element which announces every change, whose read of its rank can be held part way or can first do something else once
    /// </summary>
    public sealed class Marked(int rank, int other) :
        INotifyPropertyChanged
    {
        int armed;
        PropertyChangedEventHandler? handlers;
        Action? onRankRead;
        int other = other;
        int rank = rank;

        public int Other
        {
            get => other;
            set
            {
                other = value;
                Raise(nameof(Other));
            }
        }

        public int Rank
        {
            get
            {
                var value = rank;
                if (Interlocked.Exchange(ref onRankRead, null) is { } reading)
                    reading();
                if (Interlocked.Exchange(ref armed, 0) == 1)
                {
                    ReadingRank.Set();
                    ReleasedRank.Wait(patience);
                }
                return value;
            }
            set
            {
                rank = value;
                Raise(nameof(Rank));
            }
        }

        public ManualResetEventSlim ReadingRank { get; } = new();

        public ManualResetEventSlim ReleasedRank { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                    handlers -= value;
            }
        }

        /// <summary>
        /// Has the next read of <see cref="Rank"/> take its value and then wait to be released before yielding it
        /// </summary>
        public void ArmRank() =>
            Volatile.Write(ref armed, 1);

        /// <summary>
        /// Has the next read of <see cref="Rank"/> take its value and then do the specified thing before yielding it
        /// </summary>
        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        void Raise(string propertyName)
        {
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public override string ToString() =>
            $"({rank}, {other})";
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);
    const int rounds = 200;

    static void AssertHolds(ObservableRangeCollection<Marked> source, IObservableCollectionQuery<Marked> query, string message)
    {
        CollectionAssert.AreEqual(source.Where(marked => marked.Other >= 0 && marked.Rank > 4).ToList(), query.ToList(), message);
        Assert.IsNull(query.OperationFault, message);
    }

    static IObservableCollectionQuery<Marked> Filtered(IObservableCollectionQuery<Marked> sourceQuery) =>
        sourceQuery.ObserveWhere(marked => marked.Other >= 0 && marked.Rank > 4);

    static bool NamesNeverSettling(Exception? fault)
    {
        for (var current = fault; current is not null; current = current.InnerException)
            if (current.Message.Contains("never settled", StringComparison.Ordinal))
                return true;
        return false;
    }

    static Task OnAnotherThread(Action action) =>
        Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// Sets the rank of an element on another thread, holding the evaluation that change starts at its read of the rank until the caller releases it
    /// </summary>
    static Task SetRankHeld(Marked element, int rank)
    {
        element.ArmRank();
        var setting = OnAnotherThread(() => element.Rank = rank);
        Assert.IsTrue(element.ReadingRank.Wait(patience), "the change of the element's rank was never evaluated");
        return setting;
    }

    /// <summary>
    /// Runs one step on another thread and one on this one, each beginning as the other does, and waits for both
    /// </summary>
    static void Together(Action there, Action here)
    {
        using var ready = new Barrier(2);
        var other = OnAnotherThread(() =>
        {
            if (ready.SignalAndWait(patience))
                there();
        });
        Assert.IsTrue(ready.SignalAndWait(patience), "the other thread never came to begin its step");
        here();
        Assert.IsTrue(other.Wait(patience), "the step on the other thread never finished");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeOfAMemberReadOnlyInAnOperandNotEnteredIsTakenOnceTheOperandIsEntered(bool observesElementsDirectly)
    {
        var element = new Marked(5, -1);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        element.Rank = 1;
        AssertHolds(source, query, "a change of a member read only in an operand not entered changed what the filter holds");
        element.Other = 0;
        AssertHolds(source, query, "the filter did not take the change of a member made while the operand reading it was not entered, once the operand was entered");
        element.Rank = 9;
        AssertHolds(source, query, "the filter did not take a change of a member read in an operand entered");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeNotHeededWhileAnotherThreadEntersTheOperandReadingItIsTaken(bool observesElementsDirectly)
    {
        var element = new Marked(5, -1);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var rank = element.Rank > 4 ? 1 : 9;
            var other = element.Other >= 0 ? -1 : 0;
            Together(() => element.Rank = rank, () => element.Other = other);
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once a member read in an operand not entered changed as another thread entered or left the operand");
        }
    }

    [TestMethod]
    [DataRow(7, false)]
    [DataRow(8, true)]
    public void AnElementAnnouncingItselfWithinAnOperandOnSevenReadsInARowSettlesAndOnEightFaults(int echoes, bool faults)
    {
        var element = new SelfAnnouncingElements.Echoing(5);
        var source = new ObservableRangeCollection<SelfAnnouncingElements.Echoing>(new[] { element });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(echoing => echoing.Other >= 0 && echoing.Rank + echoing.Other > 3);
        ElementObservation.AssertObserves(query, true);
        element.Echo(echoes);
        Assert.IsTrue(OnAnotherThread(() => element.Rank = 6).Wait(patience), "the change never finished");
        element.Echo(0);
        Assert.AreEqual(faults, NamesNeverSettling(query.OperationFault), $"the fault was {query.OperationFault?.ToString() ?? "none"}");
        if (!faults)
            Assert.AreEqual(1, query.Count, "the filter does not hold the element which settled");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeOfAnotherElementMadeWithinAnEvaluationIsTaken(bool observesElementsDirectly)
    {
        var evaluated = new Marked(5, 0);
        var changed = new Marked(5, 0);
        var source = new ObservableRangeCollection<Marked>(new[] { evaluated, changed });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        evaluated.OnNextRankRead(() => changed.Other = -1);
        evaluated.Rank = 6;
        AssertHolds(source, query, "the filter did not take a change of one element made within an evaluation for another");
        evaluated.Rank = 1;
        AssertHolds(source, query, "the filter did not take a later change of the element evaluated as another changed within its evaluation");
        changed.Other = 0;
        AssertHolds(source, query, "the filter did not take a later change of the element changed within an evaluation for another");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnotherOccurrenceArrivingWhileAChangeOfItsElementIsEvaluatedIsKeptRight(bool observesElementsDirectly)
    {
        var element = new Marked(5, 0);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0), new Marked(2, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        var holding = SetRankHeld(element, 1);
        try
        {
            source.Add(element);
        }
        finally
        {
            element.ReleasedRank.Set();
            Assert.IsTrue(holding.Wait(patience), "the held change never finished");
        }
        AssertHolds(source, query, "the filter does not hold what its source does once the change of an element made as another occurrence of it arrived was taken");
        element.Rank = 6;
        AssertHolds(source, query, "the filter did not take a change of an element with two occurrences");
        source.RemoveAt(0);
        element.Rank = 2;
        AssertHolds(source, query, "the filter did not take a change of an element whose other occurrence left");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsItsElementArrivesIsTaken(bool observesElementsDirectly)
    {
        var source = new ObservableRangeCollection<Marked>(new[] { new Marked(7, 0), new Marked(2, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var arriving = new Marked(round % 2 == 0 ? 5 : 1, 0);
            var changed = round % 2 == 0 ? 1 : 7;
            Together(() => arriving.Rank = changed, () => source.Add(arriving));
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once an element arrived as another thread changed it");
            source.Remove(arriving);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsAnotherOccurrenceOfItsElementArrivesIsTaken(bool observesElementsDirectly)
    {
        var element = new Marked(5, 0);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0), new Marked(2, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var changed = element.Rank > 4 ? 1 : 7;
            Together(() => element.Rank = changed, () => source.Add(element));
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once another occurrence of an element arrived as another thread changed it");
            source.RemoveAt(source.Count - 1);
            element.Rank = changed > 4 ? 1 : 7;
            AssertHolds(source, query, $"in round {round} the filter did not take a change of an element whose other occurrence left");
        }
    }

    [TestMethod]
    [DataRow(true, "grow")]
    [DataRow(true, "reset")]
    [DataRow(false, "grow")]
    [DataRow(false, "reset")]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsElementsArriveInNumbersIsTaken(bool observesElementsDirectly, string change)
    {
        var element = new Marked(5, 0);
        var others = new[] { new Marked(7, 0), new Marked(2, 0) };
        var source = new ObservableRangeCollection<Marked>(new[] { element }.Concat(others));
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var arriving = Enumerable.Range(0, 12).Select(i => new Marked(i % 10, i % 3 - 1)).ToList();
            var changed = element.Rank > 4 ? 1 : 7;
            Together(() => element.Rank = changed, () =>
            {
                if (change == "grow")
                    source.AddRange(arriving);
                else
                    source.Reset(new[] { element }.Concat(others).Concat(arriving));
            });
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once elements arrived in numbers as another thread changed one");
            source.RemoveRange(3, arriving.Count);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(30000)]
    public void AChangeOnAnotherThreadAsItsElementLeavesAndComesBackIsTaken(bool observesElementsDirectly)
    {
        var element = new Marked(5, 0);
        var source = new ObservableRangeCollection<Marked>(new[] { element, new Marked(7, 0), new Marked(2, 0) });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = Filtered(sourceQuery);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        for (var round = 0; round < rounds; ++round)
        {
            var changed = element.Rank > 4 ? 1 : 7;
            Together(() => element.Rank = changed, () =>
            {
                source.Remove(element);
                source.Add(element);
            });
            AssertHolds(source, query, $"in round {round} the filter does not hold what its source does once an element left and came back as another thread changed it");
        }
    }

    [TestMethod]
    [DataRow(true, "arrival")]
    [DataRow(true, "change")]
    [DataRow(false, "arrival")]
    [DataRow(false, "change")]
    public void AnElementWhoseFilterStopsThrowingWithinAnOperandLosesItsFault(bool observesElementsDirectly, string faultedBy)
    {
        var element = new Marked(faultedBy == "arrival" ? 0 : 20, 0);
        var other = new Marked(1, -1);
        var source = new ObservableRangeCollection<Marked>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(marked => marked.Other >= 0 && 10 / marked.Rank > 1);
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        if (faultedBy == "change")
            element.Rank = 0;
        Assert.IsNotNull(query.OperationFault, "the filter held no fault for an element its predicate threw for");
        element.Rank = 20;
        Assert.IsNull(query.OperationFault, "the filter held a fault for an element its predicate no longer threw for, the element's membership being as it was");
        Assert.AreEqual(0, query.Count, "the filter does not hold what its predicate yields");
    }

    /// <summary>
    /// An element with as many members as a predicate needs to enter more operands not always evaluated than a word has room for, each read in an operand of its own
    /// </summary>
    public sealed class Wide :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        readonly int[] values = new int[61];

        public int V0
        {
            get => values[0];
            set => Set(0, value);
        }

        public int V1
        {
            get => values[1];
            set => Set(1, value);
        }

        public int V2
        {
            get => values[2];
            set => Set(2, value);
        }

        public int V3
        {
            get => values[3];
            set => Set(3, value);
        }

        public int V4
        {
            get => values[4];
            set => Set(4, value);
        }

        public int V5
        {
            get => values[5];
            set => Set(5, value);
        }

        public int V6
        {
            get => values[6];
            set => Set(6, value);
        }

        public int V7
        {
            get => values[7];
            set => Set(7, value);
        }

        public int V8
        {
            get => values[8];
            set => Set(8, value);
        }

        public int V9
        {
            get => values[9];
            set => Set(9, value);
        }

        public int V10
        {
            get => values[10];
            set => Set(10, value);
        }

        public int V11
        {
            get => values[11];
            set => Set(11, value);
        }

        public int V12
        {
            get => values[12];
            set => Set(12, value);
        }

        public int V13
        {
            get => values[13];
            set => Set(13, value);
        }

        public int V14
        {
            get => values[14];
            set => Set(14, value);
        }

        public int V15
        {
            get => values[15];
            set => Set(15, value);
        }

        public int V16
        {
            get => values[16];
            set => Set(16, value);
        }

        public int V17
        {
            get => values[17];
            set => Set(17, value);
        }

        public int V18
        {
            get => values[18];
            set => Set(18, value);
        }

        public int V19
        {
            get => values[19];
            set => Set(19, value);
        }

        public int V20
        {
            get => values[20];
            set => Set(20, value);
        }

        public int V21
        {
            get => values[21];
            set => Set(21, value);
        }

        public int V22
        {
            get => values[22];
            set => Set(22, value);
        }

        public int V23
        {
            get => values[23];
            set => Set(23, value);
        }

        public int V24
        {
            get => values[24];
            set => Set(24, value);
        }

        public int V25
        {
            get => values[25];
            set => Set(25, value);
        }

        public int V26
        {
            get => values[26];
            set => Set(26, value);
        }

        public int V27
        {
            get => values[27];
            set => Set(27, value);
        }

        public int V28
        {
            get => values[28];
            set => Set(28, value);
        }

        public int V29
        {
            get => values[29];
            set => Set(29, value);
        }

        public int V30
        {
            get => values[30];
            set => Set(30, value);
        }

        public int V31
        {
            get => values[31];
            set => Set(31, value);
        }

        public int V32
        {
            get => values[32];
            set => Set(32, value);
        }

        public int V33
        {
            get => values[33];
            set => Set(33, value);
        }

        public int V34
        {
            get => values[34];
            set => Set(34, value);
        }

        public int V35
        {
            get => values[35];
            set => Set(35, value);
        }

        public int V36
        {
            get => values[36];
            set => Set(36, value);
        }

        public int V37
        {
            get => values[37];
            set => Set(37, value);
        }

        public int V38
        {
            get => values[38];
            set => Set(38, value);
        }

        public int V39
        {
            get => values[39];
            set => Set(39, value);
        }

        public int V40
        {
            get => values[40];
            set => Set(40, value);
        }

        public int V41
        {
            get => values[41];
            set => Set(41, value);
        }

        public int V42
        {
            get => values[42];
            set => Set(42, value);
        }

        public int V43
        {
            get => values[43];
            set => Set(43, value);
        }

        public int V44
        {
            get => values[44];
            set => Set(44, value);
        }

        public int V45
        {
            get => values[45];
            set => Set(45, value);
        }

        public int V46
        {
            get => values[46];
            set => Set(46, value);
        }

        public int V47
        {
            get => values[47];
            set => Set(47, value);
        }

        public int V48
        {
            get => values[48];
            set => Set(48, value);
        }

        public int V49
        {
            get => values[49];
            set => Set(49, value);
        }

        public int V50
        {
            get => values[50];
            set => Set(50, value);
        }

        public int V51
        {
            get => values[51];
            set => Set(51, value);
        }

        public int V52
        {
            get => values[52];
            set => Set(52, value);
        }

        public int V53
        {
            get => values[53];
            set => Set(53, value);
        }

        public int V54
        {
            get => values[54];
            set => Set(54, value);
        }

        public int V55
        {
            get => values[55];
            set => Set(55, value);
        }

        public int V56
        {
            get => values[56];
            set => Set(56, value);
        }

        public int V57
        {
            get => values[57];
            set => Set(57, value);
        }

        public int V58
        {
            get => values[58];
            set => Set(58, value);
        }

        public int V59
        {
            get => values[59];
            set => Set(59, value);
        }

        public int V60
        {
            get => values[60];
            set => Set(60, value);
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                    handlers -= value;
            }
        }

        void Set(int index, int value)
        {
            values[index] = value;
            Interlocked.MemoryBarrier();
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs($"V{index}"));
        }
    }

    /// <summary>
    /// Builds a predicate which enters the specified number of operands not always evaluated, each reading a member of its own, the last dividing by its member
    /// </summary>
    static Expression<Func<Wide, bool>> ManyOperands(int groups)
    {
        var wide = Expression.Parameter(typeof(Wide), "wide");
        Expression body = Expression.GreaterThanOrEqual(Expression.Property(wide, "V0"), Expression.Constant(0));
        for (var i = 1; i < groups; ++i)
            body = Expression.AndAlso(body, Expression.GreaterThanOrEqual(Expression.Property(wide, $"V{i}"), Expression.Constant(0)));
        body = Expression.AndAlso(body, Expression.GreaterThan(Expression.Divide(Expression.Constant(10), Expression.Property(wide, $"V{groups}")), Expression.Constant(1)));
        return Expression.Lambda<Func<Wide, bool>>(body, wide);
    }

    [TestMethod]
    [DataRow(58)]
    [DataRow(59)]
    [DataRow(60)]
    public void AFilterWithAsManyOperandsAsAWordHoldsKeepsItsFaultAndMembershipRight(int groups)
    {
        var element = new Wide();
        var other = new Wide { V0 = -1 };
        var source = new ObservableRangeCollection<Wide>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(ManyOperands(groups));
        ElementObservation.AssertObserves(query, true);
        Assert.IsNotNull(query.OperationFault, "the filter held no fault for an element its predicate threw for");
        element.V0 = 0;
        Assert.IsNotNull(query.OperationFault, "the filter let go of a fault for an element its predicate still threw for");
        SetLast(element, groups, 20);
        Assert.IsNull(query.OperationFault, "the filter held a fault for an element its predicate no longer threw for");
        SetLast(element, groups, 2);
        CollectionAssert.AreEqual(new[] { element }, query.ToList(), "the filter did not take a change of a member read in its last operand");
        element.V0 = -1;
        Assert.AreEqual(0, query.Count, "the filter did not take a change of a member read in its first operand");
        SetLast(element, groups, 0);
        Assert.IsNull(query.OperationFault, "the filter took a fault for a member read only in an operand not entered");
        element.V0 = 0;
        Assert.IsNotNull(query.OperationFault, "the filter held no fault once the operand which throws was entered");
    }

    static void SetLast(Wide element, int groups, int value) =>
        typeof(Wide).GetProperty($"V{groups}")!.SetValue(element, value);
}
