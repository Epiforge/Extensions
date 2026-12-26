namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A value a lambda makes from what it is given and holds is made again when the contents of what it was made from announce a change: an equal value made again is disposed of at once and the held one stays, while a value not equal takes the slot and the one it replaced is disposed of once what it took part in has been announced
/// </summary>
[TestClass]
public class RemadeValues
{
    /// <summary>
    /// A collection whose contents a made value sums, which counts what is made from it and disposed of, and logs each announcement and disposal in order
    /// </summary>
    public sealed class Bag(string label, params int[] values) :
        ObservableCollection<int>(values)
    {
        int bonus;

        public int Bonus
        {
            get => bonus;
            set
            {
                bonus = value;
                OnPropertyChanged(new PropertyChangedEventArgs(nameof(Bonus)));
            }
        }

        public Action? ComparingOddObjects { get; set; }

        public int Disposed { get; set; }

        /// <summary>
        /// The number of times a value made from the bag was compared or hashed once disposed of
        /// </summary>
        public int TouchedOnceDisposed { get; set; }

        public bool EqualsThrows { get; set; }

        public string Label { get; } = label;

        public List<string> Log { get; } = [];

        public ManualResetEventSlim? GateReached { get; set; }

        public ManualResetEventSlim? GateRelease { get; set; }

        /// <summary>
        /// Reads as zero, first signaling that it was reached and waiting to be released where both are set, once
        /// </summary>
        public int Gate
        {
            get
            {
                if (GateReached is { } reached && GateRelease is { } release)
                {
                    GateReached = null;
                    reached.Set();
                    release.Wait(TimeSpan.FromSeconds(30));
                }
                return 0;
            }
        }

        public int Made { get; set; }

        /// <summary>
        /// Reads as zero, first adding ten to the bag where it is armed, once
        /// </summary>
        public int Poke
        {
            get
            {
                if (PokeArmed)
                {
                    PokeArmed = false;
                    Add(10);
                }
                return 0;
            }
        }

        public bool PokeArmed { get; set; }

        public override string ToString() =>
            Label;
    }

    /// <summary>
    /// What a lambda makes from a bag: the sum of its contents, equal to another by that sum, throwing as it is made where the sum is negative
    /// </summary>
    public sealed class Tally :
        IComparable,
        IDisposable,
        IEquatable<Tally>
    {
        public Tally(Bag bag)
        {
            Bag = bag;
            Total = bag.Sum();
            ++bag.Made;
            if (Total < 0)
                throw new InvalidOperationException($"{bag} sums to {Total}");
        }

        public Tally(Bag bag, int bonus)
        {
            Bag = bag;
            Total = bag.Sum() + bonus;
            ++bag.Made;
        }

        public Bag Bag { get; }

        public bool IsDisposed { get; private set; }

        public int Total { get; }

        public int CompareTo(object? obj) =>
            obj is Tally other ? Total.CompareTo(other.Total) : 1;

        public void Dispose()
        {
            if (IsDisposed)
                throw new InvalidOperationException($"a tally of {Bag} disposed of twice");
            IsDisposed = true;
            ++Bag.Disposed;
            lock (Bag.Log)
                Bag.Log.Add($"disposed {Total}");
        }

        public bool Equals(Tally? other)
        {
            Touch();
            other?.Touch();
            return Bag.EqualsThrows ? throw new InvalidOperationException("the comparison threw") : other is not null && Total == other.Total;
        }

        public override bool Equals(object? obj) =>
            Equals(obj as Tally);

        public override int GetHashCode()
        {
            Touch();
            return Total;
        }

        void Touch()
        {
            if (IsDisposed)
                ++Bag.TouchedOnceDisposed;
        }

        public override string ToString() =>
            $"{Bag}:{Total}";
    }

    /// <summary>
    /// What a lambda makes from a bag whose two equalities disagree: as itself it equals only itself, while as an object it equals any made from a bag of the same sum; comparing or disposing of it once disposed of throws, and comparing it as an object with another instance first tells its bag where the bag is told
    /// </summary>
    public sealed class Odd :
        IComparable,
        IDisposable,
        IEquatable<Odd>
    {
        public Odd(Bag bag)
        {
            Bag = bag;
            Total = bag.Sum();
            ++bag.Made;
        }

        public Bag Bag { get; }

        public bool IsDisposed { get; private set; }

        public int Total { get; }

        public int CompareTo(object? obj) =>
            IsDisposed || obj is Odd { IsDisposed: true } ? throw new ObjectDisposedException(ToString()) : obj is Odd other ? Total.CompareTo(other.Total) : 1;

        public void Dispose()
        {
            if (IsDisposed)
                throw new InvalidOperationException($"a value made from {Bag} disposed of twice");
            IsDisposed = true;
            ++Bag.Disposed;
        }

        public bool Equals(Odd? other) =>
            ReferenceEquals(this, other);

        public override bool Equals(object? obj)
        {
            if (obj is Odd && !ReferenceEquals(this, obj))
                Bag.ComparingOddObjects?.Invoke();
            return obj is Odd other && Total == other.Total;
        }

        public override int GetHashCode() =>
            Total;

        public override string ToString() =>
            $"{Bag}:{Total}";
    }

    /// <summary>
    /// What a lambda makes from a bag and passes through a call, whose two equalities disagree as an odd value's do, and which may be disposed of more than once, as a value two slots hold is
    /// </summary>
    public sealed class PassedOdd :
        IDisposable,
        IEquatable<PassedOdd>
    {
        public PassedOdd(Bag bag)
        {
            Bag = bag;
            Total = bag.Sum();
            ++bag.Made;
        }

        public Bag Bag { get; }

        public bool IsDisposed { get; private set; }

        public int Total { get; }

        public void Dispose() =>
            IsDisposed = true;

        public bool Equals(PassedOdd? other) =>
            ReferenceEquals(this, other);

        public override bool Equals(object? obj) =>
            obj is PassedOdd other && Total == other.Total;

        public override int GetHashCode() =>
            Total;

        public override string ToString() =>
            $"{Bag}:{Total}";
    }

    /// <summary>
    /// Holds tallies equal where their totals are both odd or both even, counting each time it is given one disposed of
    /// </summary>
    sealed class ByParity :
        IEqualityComparer<Tally>
    {
        public int DisposedTouches { get; private set; }

        public bool Equals(Tally? x, Tally? y)
        {
            if (x is { IsDisposed: true } || y is { IsDisposed: true })
                ++DisposedTouches;
            return x is null ? y is null : y is not null && x.Total % 2 == y.Total % 2;
        }

        public int GetHashCode(Tally obj)
        {
            if (obj.IsDisposed)
                ++DisposedTouches;
            return obj.Total % 2;
        }
    }

    static readonly FieldInfo evaluatedSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("Evaluated", BindingFlags.Static | BindingFlags.NonPublic)!;

    static ExpressionObserverOptions Options(bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddConstructedTypeDisposal(typeof(Tally), typeof(Bag));
        options.AddConstructedTypeDisposal(typeof(Tally), typeof(Bag), typeof(int));
        options.AddConstructedTypeDisposal(typeof(Odd), typeof(Bag));
        options.AddConstructedTypeDisposal(typeof(PassedOdd), typeof(Bag));
        return options;
    }

    static IObservableCollectionQuery<Bag> Source(ObservableRangeCollection<Bag> bags) =>
        new CollectionObserver(new ExpressionObserver(Options(true))).ObserveReadOnlyList(bags);

    static void LogAnnouncements<T>(IObservableCollectionQuery<T> query, Bag bag) =>
        query.CollectionChanged += (_, e) => bag.Log.Add($"announced {e.Action} {string.Join(",", e.NewItems?.Cast<object?>() ?? [])}");

    /// <summary>
    /// A made value the contents of its bag change is made again, its result announced, and the value it replaced disposed of after that announcement and not before, by a query observing its elements itself
    /// </summary>
    [TestMethod]
    public void AValueMadeAgainAsItsBagsContentsChangeReplacesTheHeldOneWhichIsDisposedOfOnceTheChangeIsAnnounced()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveSelect(x => new Tally(x).Total))
        {
            ElementObservation.AssertObserves(query, true);
            Assert.AreEqual(3, query[0]);
            LogAnnouncements(query, bag);
            bag.Add(5);
            Assert.AreEqual(8, query[0], "the value was not made again as its bag's contents changed");
            Assert.AreEqual("announced Replace 8; disposed 3", string.Join("; ", bag.Log), "the replaced value was not disposed of once, after the change was announced");
            Assert.AreEqual(2, bag.Made);
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A made value which is the query's result and which the contents of its bag make again equal stays published and live, the equal one made again being disposed of at once, with nothing announced
    /// </summary>
    [TestMethod]
    public void AnEqualValueMadeAgainIsDisposedOfAndTheHeldOneStaysPublished()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveSelect(x => new Tally(x)))
        {
            ElementObservation.AssertObserves(query, true);
            var held = query[0];
            LogAnnouncements(query, bag);
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
            Assert.AreSame(held, query[0], "the value made again equal replaced the held one");
            Assert.IsFalse(held.IsDisposed, "the held value still published was disposed of");
            Assert.AreEqual("disposed 3", string.Join("; ", bag.Log), "the equal value made again was not disposed of at once, with nothing announced");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A bag whose contents change while its unit's evaluation stops short of the made value, a fault coming before it, has the value made again when an evaluation next reaches it
    /// </summary>
    [TestMethod]
    public void AValueAnEvaluationDidNotReachAsItsBagChangedIsMadeAgainWhenOneNextDoes()
    {
        var bag = new Bag("a", 1, 2) { Bonus = 1 };
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveSelect(x => 12 / x.Bonus + new Tally(x).Total))
        {
            ElementObservation.AssertObserves(query, true);
            Assert.AreEqual(15, query[0]);
            bag.Bonus = 0;
            bag.Add(3);
            Assert.AreEqual(1, bag.Made, "a value was made by an evaluation which faulted before reaching it");
            bag.Bonus = 2;
            Assert.AreEqual(12, query[0], "the value was not made again once an evaluation reached it after its bag changed");
            Assert.AreEqual(2, bag.Made);
            Assert.AreEqual(1, bag.Disposed);
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A make which threw keeps its fault through a change of something else the lambda reads, and is made again once the contents of its bag change
    /// </summary>
    [TestMethod]
    public void AMakeWhichThrewKeepsItsFaultUntilItsBagChanges()
    {
        var bag = new Bag("a", -1);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveSelect(x => new Tally(x).Total + x.Bonus))
        {
            ElementObservation.AssertObserves(query, true);
            Assert.IsNotNull(query.OperationFault, "the make which threw did not fault the unit");
            bag.Bonus = 10;
            Assert.AreEqual(1, bag.Made, "a faulted value was made again for a change of something else the lambda reads");
            Assert.IsNotNull(query.OperationFault, "the fault was not kept through a change of something else");
            bag.Add(5);
            Assert.AreEqual(2, bag.Made, "the faulted value was not made again as its bag's contents changed");
            Assert.IsNull(query.OperationFault, "the value made again did not clear the fault");
            Assert.AreEqual(14, query[0]);
        }
        Assert.AreEqual(bag.Made - 1, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A comparison of a value made again with the held one which throws faults the unit, disposes of the value made again, and keeps the held one live, so that the next change of the bag makes it again
    /// </summary>
    [TestMethod]
    public void AComparisonOfAValueMadeAgainWhichThrowsFaultsTheUnitAndKeepsTheHeldOne()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveSelect(x => new Tally(x)))
        {
            ElementObservation.AssertObserves(query, true);
            var held = query[0];
            bag.EqualsThrows = true;
            bag.Add(0);
            Assert.AreEqual(2, bag.Made);
            Assert.IsNotNull(query.OperationFault, "the comparison which threw did not fault the unit");
            Assert.AreEqual(1, bag.Disposed, "the value made again was not disposed of");
            Assert.IsFalse(held.IsDisposed, "the held value was disposed of");
            bag.EqualsThrows = false;
            bag.Add(1);
            Assert.AreEqual(3, bag.Made, "the bag's next change did not make the value again");
            Assert.AreEqual(4, query[0].Total);
            Assert.IsTrue(held.IsDisposed, "the held value replaced by one not equal was not disposed of");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A made value the lambda only reads through, whose being made again changes nothing the filter publishes, is still disposed of once replaced
    /// </summary>
    [TestMethod]
    public void AValueOnlyReadThroughIsDisposedOfOnceReplacedThoughNothingIsAnnounced()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveWhere(x => new Tally(x).Total > 2))
        {
            ElementObservation.AssertObserves(query, true);
            Assert.AreEqual(1, query.Count);
            bag.Add(1);
            Assert.AreEqual(1, query.Count);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
            Assert.AreEqual(1, bag.Disposed, "the value replaced was not disposed of though nothing was announced");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A key made again as its bag's contents change moves the element, and the key it replaced is disposed of once the move has been announced
    /// </summary>
    [TestMethod]
    public void AKeyMadeAgainMovesItsElementAndTheReplacedKeyIsDisposedOfOnceTheMoveIsAnnounced()
    {
        var a = new Bag("a", 1);
        var b = new Bag("b", 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = Source(bags))
        using (var query = source.ObserveOrderBy(x => new Tally(x)))
        {
            OrderingObservedDirectly.AssertObserves(query, true);
            Assert.AreEqual("a,b", string.Join(",", query));
            query.CollectionChanged += (_, e) => a.Log.Add($"announced {e.Action}");
            a.Add(5);
            Assert.AreEqual("b,a", string.Join(",", query), "the key was not made again as its bag's contents changed");
            Assert.AreEqual("announced Move; disposed 1", string.Join("; ", a.Log), "the replaced key was not disposed of once, after the move was announced");
        }
        Assert.AreEqual(a.Made, a.Disposed, "a made key was not disposed of once the query was");
        Assert.AreEqual(b.Made, b.Disposed, "a made key was not disposed of once the query was");
    }

    /// <summary>
    /// A single observation of a lambda making a value from its argument makes it again as the argument's contents change, and disposes of the value it replaced once the new result has been announced
    /// </summary>
    [TestMethod]
    public void ASingleObservationMakesItsValueAgainAsItsArgumentsContentsChange()
    {
        var bag = new Bag("a", 1, 2);
        var observer = new ExpressionObserver(Options(false));
        using (var observation = observer.Observe<Bag, int>(x => new Tally(x).Total, bag))
        {
            Assert.AreEqual(3, observation.Evaluation.Result);
            observation.PropertyChanged += (_, e) => bag.Log.Add($"announced {e.PropertyName}");
            bag.Add(5);
            Assert.AreEqual(8, observation.Evaluation.Result, "the value was not made again as its argument's contents changed");
            Assert.AreEqual(2, bag.Made);
            Assert.IsFalse(bag.Log.IndexOf("disposed 3") is var disposed && disposed >= 0 && disposed < bag.Log.FindIndex(entry => entry.StartsWith("announced", StringComparison.Ordinal)), "the replaced value was disposed of before the new result was announced");
            Assert.AreEqual(1, bag.Disposed, "the replaced value was not disposed of");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the observation was");
    }

    /// <summary>
    /// A single observation's value made again equal is disposed of at once, the held one staying the result
    /// </summary>
    [TestMethod]
    public void ASingleObservationsEqualValueMadeAgainIsDisposedOfAndTheHeldOneStays()
    {
        var bag = new Bag("a", 1, 2);
        var observer = new ExpressionObserver(Options(false));
        using (var observation = observer.Observe<Bag, Tally>(x => new Tally(x), bag))
        {
            var held = observation.Evaluation.Result;
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its argument's contents changed");
            Assert.AreSame(held, observation.Evaluation.Result, "the value made again equal replaced the held one");
            Assert.IsFalse(held.IsDisposed, "the held value was disposed of");
            Assert.AreEqual(1, bag.Disposed, "the equal value made again was not disposed of");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the observation was");
    }

    /// <summary>
    /// A made value which is the query's result, alone or through a condition, made again not equal to the held one as itself though equal as an object, is published in place of the one it replaced, which is disposed of, so that the query never publishes a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeResultWhoseEqualitiesDisagreeIsNeverPublishedOnceDisposedOf(bool throughCondition)
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        Expression<Func<Bag, object>> selector = throughCondition ? x => x.Bonus >= 0 ? new Odd(x) : null! : x => new Odd(x);
        using (var source = Source(bags))
        using (var query = source.ObserveSelect(selector))
        {
            ElementObservation.AssertObserves(query, true);
            var held = (Odd)query[0];
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
            Assert.IsFalse(((Odd)query[0]).IsDisposed, "the query publishes a disposed value");
            Assert.IsTrue(held.IsDisposed, "the value replaced was not disposed of");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A made key whose two equalities disagree, alone or through a condition, made again, takes the place of the key it replaced, so that the ordering never compares a disposed key
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeKeyWhoseEqualitiesDisagreeIsNeverComparedOnceDisposedOf(bool throughCondition)
    {
        var a = new Bag("a", 1);
        var b = new Bag("b", 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        Expression<Func<Bag, IComparable?>> keySelector = throughCondition ? x => x.Bonus >= 0 ? new Odd(x) : null : x => new Odd(x);
        using (var source = Source(bags))
        using (var query = source.ObserveOrderBy(keySelector!))
        {
            OrderingObservedDirectly.AssertObserves(query, true);
            a.Add(0);
            Assert.AreEqual(2, a.Made, "the key was not made again as its bag's contents changed");
            bags.Add(new Bag("c", 0));
            Assert.IsNull(query.OperationFault, "the ordering compared a disposed key");
            Assert.AreEqual("c,a,b", string.Join(",", query));
        }
        Assert.AreEqual(a.Made, a.Disposed, "a made key was not disposed of once the query was");
    }

    /// <summary>
    /// A single observation whose result is a made value with disagreeing equalities, alone or through a condition, made again, takes it as its result and announces it, so that it never holds a disposed value as its result
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASingleObservationsMadeResultWhoseEqualitiesDisagreeIsNeverHeldOnceDisposedOf(bool throughCondition)
    {
        var bag = new Bag("a", 1, 2);
        var observer = new ExpressionObserver(Options(false));
        Expression<Func<Bag, object>> lambda = throughCondition ? x => x.Bonus >= 0 ? new Odd(x) : null! : x => new Odd(x);
        using (var observation = observer.Observe(lambda, bag))
        {
            var announced = 0;
            observation.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(observation.Evaluation))
                    ++announced;
            };
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its argument's contents changed");
            Assert.IsFalse(((Odd)observation.Evaluation.Result!).IsDisposed, "the observation holds a disposed value as its result");
            Assert.AreEqual(1, announced, "the observation did not announce the value made again");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the observation was");
    }

    /// <summary>
    /// A key a group query compares by its consumer's comparer is made again as its bag's contents change, the element moving to the group of the key made again
    /// </summary>
    [TestMethod]
    public void AKeyComparedByItsConsumersComparerIsMadeAgainAsItsBagsContentsChange()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveGroupBy(x => new Tally(x), new ByParity()))
        {
            bag.Add(5);
            Assert.AreEqual(2, bag.Made, "the key was not made again as its bag's contents changed");
            Assert.AreEqual(8, query.Single().Key.Total);
            Assert.IsFalse(query.Single().Key.IsDisposed, "the group's key is disposed of");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made key was not disposed of once the query was");
    }

    /// <summary>
    /// A value made again is disposed of though the query is let go of as it announces the change of the first of its element's occurrences
    /// </summary>
    [TestMethod]
    public void AValueMadeAgainIsDisposedOfThoughTheQueryIsLetGoOfAsItAnnouncesTheChange()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag, bag]);
        var source = Source(bags);
        var query = source.ObserveSelect(x => new Tally(x).Total);
        ElementObservation.AssertObserves(query, true);
        var raised = 0;
        query.CollectionChanged += (_, _) =>
        {
            if (++raised == 1)
                query.Dispose();
        };
        bag.Add(5);
        source.Dispose();
        Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was never disposed of");
    }

    /// <summary>
    /// A value made again is disposed of though the query is let go of right after the evaluation which made it
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    public void AValueMadeAgainIsDisposedOfThoughTheQueryIsLetGoOfRightAfterTheEvaluation()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        var source = Source(bags);
        var query = source.ObserveSelect(x => new Tally(x).Total);
        ElementObservation.AssertObserves(query, true);
        var armed = true;
        evaluatedSeam.SetValue(null, new Action<object?>(element =>
        {
            if (armed && ReferenceEquals(element, bag) && bag.Made == 2)
            {
                armed = false;
                query.Dispose();
            }
        }));
        try
        {
            bag.Add(5);
        }
        finally
        {
            evaluatedSeam.SetValue(null, null);
        }
        source.Dispose();
        Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was never disposed of");
    }

    /// <summary>
    /// A value whose bag's contents change within the evaluation which reads it, on the thread taking the change, is made again once the change is taken
    /// </summary>
    [TestMethod]
    public void AValueWhoseBagsContentsChangeWithinItsOwnEvaluationIsMadeAgain()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags))
        using (var query = source.ObserveSelect(x => x.Bonus + x.Poke + new Tally(x).Total))
        {
            ElementObservation.AssertObserves(query, true);
            bag.PokeArmed = true;
            bag.Bonus = 1;
            Assert.AreEqual(14, query[0], "the value was not made again once its bag's contents changed within its own evaluation");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// A value an evaluation on one thread replaced is disposed of only once that thread has announced the evaluation, though another thread is told of a change of the observation meanwhile
    /// </summary>
    [TestMethod]
    public void AValueReplacedOnOneThreadIsNotDisposedOfByAnotherToldOfAChangeMeanwhile()
    {
        var bag = new Bag("a", 1, 2);
        var observer = new ExpressionObserver(Options(false));
        using (var observation = observer.Observe<Bag, int>(x => new Tally(x).Total + x.Gate + x.Bonus, bag))
        {
            observation.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(observation.Evaluation))
                    lock (bag.Log)
                        bag.Log.Add($"announced {observation.Evaluation.Result}");
            };
            using var reached = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            bag.GateRelease = release;
            bag.GateReached = reached;
            Exception? threw = null;
            var adding = new Thread(() =>
            {
                try
                {
                    bag.Add(5);
                }
                catch (Exception ex)
                {
                    threw = ex;
                }
            });
            adding.Start();
            Assert.IsTrue(reached.Wait(TimeSpan.FromSeconds(30)), "the evaluation on the other thread never reached its gate");
            bag.Bonus = 1;
            string meanwhile;
            lock (bag.Log)
                meanwhile = string.Join("; ", bag.Log);
            release.Set();
            Assert.IsTrue(adding.Join(TimeSpan.FromSeconds(30)), "the other thread never finished");
            Assert.IsNull(threw, threw?.ToString());
            Assert.AreEqual("", meanwhile, "a value was disposed of before the evaluation which replaced it was announced");
            Assert.AreEqual(9, observation.Evaluation.Result);
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the observation was");
    }

    /// <summary>
    /// A single observation whose result is a made value with disagreeing equalities, chosen by a condition and converted after it, made again, takes it as its result and announces it, so that it never holds a disposed value as its result
    /// </summary>
    [TestMethod]
    public void ASingleObservationsMadeResultConvertedAfterAConditionIsNeverHeldOnceDisposedOf()
    {
        var bag = new Bag("a", 1, 2);
        var observer = new ExpressionObserver(Options(false));
        using (var observation = observer.Observe<Bag, object>(x => (object)(x.Bonus >= 0 ? new Odd(x) : null)!, bag))
        {
            var announced = 0;
            observation.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(observation.Evaluation))
                    ++announced;
            };
            var held = (Odd)observation.Evaluation.Result!;
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its argument's contents changed");
            Assert.IsFalse(((Odd)observation.Evaluation.Result!).IsDisposed, "the observation holds a disposed value as its result");
            Assert.IsTrue(held.IsDisposed, "the value replaced was not disposed of");
            Assert.AreEqual(1, announced, "the observation did not announce the value made again");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the observation was");
    }

    /// <summary>
    /// A query observing each element apart, whose result is a made value with disagreeing equalities, made again, publishes it in place of the one it replaced, so that the query never publishes a disposed value
    /// </summary>
    [TestMethod]
    public void AMadeResultOfAQueryObservingEachElementApartIsNeverPublishedOnceDisposedOf()
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = new CollectionObserver(new ExpressionObserver(Options(false))).ObserveReadOnlyList(bags))
        using (var query = source.ObserveSelect<object>(x => new Odd(x)))
        {
            var held = (Odd)query[0];
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
            Assert.IsFalse(((Odd)query[0]).IsDisposed, "the query publishes a disposed value");
            Assert.IsTrue(held.IsDisposed, "the value replaced was not disposed of");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    static IObservableCollectionQuery<Bag> Source(ObservableRangeCollection<Bag> bags, bool observesElementsDirectly) =>
        new CollectionObserver(new ExpressionObserver(Options(observesElementsDirectly))).ObserveReadOnlyList(bags);

    /// <summary>
    /// A dictionary built from a collection, whose value for an element is a made value with disagreeing equalities, made again, holds it in place of the one it replaced, so that the dictionary never holds a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueOfADictionaryBuiltFromACollectionIsNeverHeldOnceDisposedOf(bool observesElementsDirectly)
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var query = source.ObserveToDictionary<string, object>(x => x.Label, x => new Odd(x)))
        {
            var held = (Odd)query["a"];
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
            Assert.IsFalse(((Odd)query["a"]).IsDisposed, "the dictionary holds a disposed value");
            Assert.IsTrue(held.IsDisposed, "the value replaced was not disposed of");
        }
        Assert.AreEqual(bag.Made, bag.Disposed, "a made value was not disposed of once the query was");
    }

    /// <summary>
    /// The least of a query's results, a made value with disagreeing equalities standing for an equal one beside it, made again, gives way to a live one, so that the least published is never a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueStandingForEqualOnesAsTheLeastIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly)
    {
        var a = new Bag("a", 1, 2);
        var b = new Bag("b", 3);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var select = source.ObserveSelect<object>(x => new Odd(x)))
        using (var query = select.ObserveMin())
        {
            Assert.AreSame(select[0], query.Evaluation.Result);
            a.Add(0);
            Assert.AreEqual(2, a.Made, "the value was not made again as its bag's contents changed");
            Assert.IsNull(query.Evaluation.Fault, "the least was faulted");
            Assert.IsFalse(((Odd)query.Evaluation.Result!).IsDisposed, "the least published is disposed of");
        }
    }

    /// <summary>
    /// The least of a query's results, a made value standing for an equal one beside it, removed with its element, gives way to the one which stays, so that the least published is never a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueStandingForEqualOnesAsTheLeastGivesWayAsItsElementIsRemoved(bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var select = source.ObserveSelect(x => new Tally(x)))
        using (var query = select.ObserveMin())
        {
            Assert.AreSame(select[0], query.Evaluation.Result);
            bags.Remove(a);
            Assert.AreEqual(1, a.Disposed, "the removed element's value was not disposed of");
            Assert.IsFalse(query.Evaluation.Result!.IsDisposed, "the least published is disposed of");
            Assert.AreSame(select[0], query.Evaluation.Result);
        }
    }

    /// <summary>
    /// A distinct query's result, a made value with disagreeing equalities standing for an equal one beside it, made again, gives way to a live one, so that the query never publishes a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueStandingForEqualOnesAsDistinctIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly)
    {
        var a = new Bag("a", 1, 2);
        var b = new Bag("b", 3);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var select = source.ObserveSelect<object>(x => new Odd(x)))
        using (var query = select.ObserveDistinct())
        {
            Assert.AreSame(select[0], query.Single());
            a.Add(0);
            Assert.AreEqual(2, a.Made, "the value was not made again as its bag's contents changed");
            Assert.IsFalse(((Odd)query.Single()).IsDisposed, "the query publishes a disposed value");
        }
    }

    /// <summary>
    /// A distinct query's result, a made value standing for an equal one beside it, removed with its element, gives way to the one which stays, so that the query never publishes a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueStandingForEqualOnesAsDistinctGivesWayAsItsElementIsRemoved(bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var select = source.ObserveSelect(x => new Tally(x)))
        using (var query = select.ObserveDistinct())
        {
            Assert.AreSame(select[0], query.Single());
            bags.Remove(a);
            Assert.AreEqual(1, a.Disposed, "the removed element's value was not disposed of");
            Assert.IsFalse(query.Single().IsDisposed, "the query publishes a disposed value");
            Assert.AreSame(select[0], query.Single());
        }
    }

    /// <summary>
    /// Holds tallies alike where their totals are both odd or both even, ordering the even before the odd
    /// </summary>
    sealed class ByParityOrder :
        IComparer<Tally>
    {
        public int Compare(Tally? x, Tally? y) =>
            (x!.Total % 2).CompareTo(y!.Total % 2);
    }

    /// <summary>
    /// The least of a query's results by a comparer which cannot tell apart values which are not equal, a made value standing for an equal one beside it among those, promoted as the one reported leaves and removed with its element, gives way to the one which stays, so that the least published is never a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueStandingForEqualOnesAmongThoseTheComparerCannotTellApartGivesWayAsItsElementIsRemoved(bool observesElementsDirectly)
    {
        var a = new Bag("a", 5);
        var b = new Bag("b", 3);
        var c = new Bag("c", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b, c]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var select = source.ObserveSelect(x => new Tally(x)))
        using (var query = select.ObserveMin(x => x, new ByParityOrder()))
        {
            Assert.AreSame(select[0], query.Evaluation.Result);
            bags.Remove(a);
            Assert.AreSame(select[0], query.Evaluation.Result);
            bags.Remove(b);
            Assert.AreEqual(1, b.Disposed, "the removed element's value was not disposed of");
            Assert.IsFalse(query.Evaluation.Result!.IsDisposed, "the least published is disposed of");
            Assert.AreSame(select[0], query.Evaluation.Result);
        }
    }

    /// <summary>
    /// The element at an index of a query's results, a made value with disagreeing equalities, made again, is published in place of the one it replaced, so that the element published is never a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueAtAnIndexIsNeverPublishedOnceDisposedOf(bool observesElementsDirectly)
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var select = source.ObserveSelect<object>(x => new Odd(x)))
        using (var query = select.ObserveElementAt(0))
        {
            var held = (Odd)query.Evaluation.Result!;
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
            Assert.IsFalse(((Odd)query.Evaluation.Result!).IsDisposed, "the element published is disposed of");
            Assert.IsTrue(held.IsDisposed, "the value replaced was not disposed of");
        }
    }

    /// <summary>
    /// A distinct query's result, a made value standing for an equal one beside it, gone from what a reset of the query it is built over holds, gives way to the one which stays, so that the query never publishes a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMadeValueStandingForEqualOnesAsDistinctGivesWayAsAResetLeavesItOut(bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = Source(bags, observesElementsDirectly))
        using (var select = source.ObserveSelect(x => new Tally(x)))
        using (var query = select.ObserveDistinct())
        {
            Assert.AreSame(select[0], query.Single());
            bags.Reset([b]);
            Assert.AreEqual(1, a.Disposed, "the value of the element the reset left out was not disposed of");
            Assert.IsFalse(query.Single().IsDisposed, "the query publishes a disposed value");
            Assert.AreSame(select[0], query.Single());
        }
    }

    /// <summary>
    /// An ordering whose key is a made value its slot judges not equal to the one it held, made again, takes it without judging it by a second equality, so that a second equality which throws never turns the key made again into a fault
    /// </summary>
    [TestMethod]
    public void AnOrderingDoesNotJudgeAMadeKeyTwice()
    {
        var a = new Bag("a", 1);
        var b = new Bag("b", 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using (var source = Source(bags))
        using (var query = source.ObserveOrderBy(x => new Odd(x)))
        {
            OrderingObservedDirectly.AssertObserves(query, true);
            Assert.AreEqual(2, query.Count);
            var comparisons = 0;
            a.ComparingOddObjects = () =>
            {
                ++comparisons;
                throw new InvalidOperationException("second judgment");
            };
            a.Add(0);
            Assert.AreEqual(0, comparisons, "the ordering judged the made key a second time");
            Assert.AreEqual(2, query.Count);
        }
    }

    /// <summary>
    /// A value a held slot made again and judged not equal to the one it held is judged by no second equality, whatever consumes it, so that the slot's judgment alone decides it
    /// </summary>
    [TestMethod]
    [DataRow("an ordering")]
    [DataRow("a projection observing its elements itself")]
    [DataRow("a projection observing each element apart")]
    [DataRow("a single observation")]
    [DataRow("a dictionary")]
    [DataRow("the element at an index")]
    public void AValueMadeAgainIsJudgedByNoSecondEquality(string consumer)
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using var source = Source(bags, consumer != "a projection observing each element apart");
        using var projection = consumer == "the element at an index" ? source.ObserveSelect<object>(x => new Odd(x)) : null;
        using IDisposable query = consumer switch
        {
            "an ordering" => source.ObserveOrderBy(x => new Odd(x)),
            "a single observation" => new ExpressionObserver(Options(false)).Observe<Bag, object>(x => new Odd(x), bag),
            "a dictionary" => source.ObserveToDictionary<string, object>(x => x.Label, x => new Odd(x)),
            "the element at an index" => projection!.ObserveElementAt(0),
            _ => source.ObserveSelect<object>(x => new Odd(x))
        };
        var comparisons = 0;
        bag.ComparingOddObjects = () => ++comparisons;
        bag.Add(0);
        Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
        Assert.AreEqual(0, comparisons, "a second equality judged the value made again");
    }

    /// <summary>
    /// Returns what it is given, a static method whose return value the observer disposes of unless told otherwise
    /// </summary>
    public static object Pass(object value) =>
        value;

    /// <summary>
    /// A made value with disagreeing equalities passed through a call whose return value the observer also disposes of, made again, is taken by every slot holding the one it replaced, so that the value published is never a disposed one
    /// </summary>
    [TestMethod]
    [DataRow("a single observation")]
    [DataRow("a projection observing its elements itself")]
    [DataRow("a projection observing each element apart")]
    public void AMadeValuePassedThroughACallIsNeverPublishedOnceDisposedOf(string consumer)
    {
        var bag = new Bag("a", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([bag]);
        using var source = Source(bags, consumer != "a projection observing each element apart");
        var single = consumer == "a single observation" ? new ExpressionObserver(Options(false)).Observe<Bag, object>(x => Pass(new PassedOdd(x)), bag) : null;
        var select = single is null ? source.ObserveSelect<object>(x => Pass(new PassedOdd(x))) : null;
        using (single)
        using (select)
        {
            var held = (PassedOdd)(single is not null ? single.Evaluation.Result! : select![0]);
            bag.Add(0);
            Assert.AreEqual(2, bag.Made, "the value was not made again as its bag's contents changed");
            Assert.IsFalse(((PassedOdd)(single is not null ? single.Evaluation.Result! : select![0])).IsDisposed, "a disposed value is published");
            Assert.IsTrue(held.IsDisposed, "the value replaced was not disposed of");
        }
    }

    /// <summary>
    /// A group whose key is the made value of an element which stays, made again equal by the consumer's comparer, stands on a key no one has let go of, so that the group never holds a disposed key
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AGroupsKeyMadeAgainEqualByItsConsumersComparerIsNeverHeldOnceDisposedOf(bool lookup, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        var comparer = new ByParity();
        using var source = Source(bags, observesElementsDirectly);
        using IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = lookup ? source.ObserveToLookup(x => new Tally(x), comparer) : source.ObserveGroupBy(x => new Tally(x), comparer);
        a.Add(2);
        Assert.AreEqual(2, a.Made, "the key was not made again as its bag's contents changed");
        var group = query.Single();
        Assert.AreEqual(2, group.Count);
        Assert.IsFalse(group.Key.IsDisposed, "the group's key is disposed of");
        Assert.AreEqual(0, comparer.DisposedTouches, "the comparer was given a disposed key");
    }

    /// <summary>
    /// A key the consumer's comparer holds equal to the group's, made again twice, is never compared or hashed once disposed of
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AKeyMadeAgainEqualByItsConsumersComparerIsNeverComparedOnceDisposedOf(bool lookup, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        var comparer = new ByParity();
        using var source = Source(bags, observesElementsDirectly);
        using IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = lookup ? source.ObserveToLookup(x => new Tally(x), comparer) : source.ObserveGroupBy(x => new Tally(x), comparer);
        b.Add(2);
        b.Add(1);
        Assert.AreEqual(3, b.Made, "the key was not made again as its bag's contents changed");
        Assert.AreEqual(0, comparer.DisposedTouches, "the comparer was given a disposed key");
        Assert.AreEqual(2, query.Count);
        Assert.IsTrue(query.All(group => !group.Key.IsDisposed), "a group's key is disposed of");
    }

    /// <summary>
    /// A group whose key is the made value of an element which leaves while another stays stands on the key of one which stays, so that the group never holds a disposed key
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AGroupsKeyGivesWayAsItsElementLeaves(bool lookup, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        var comparer = new ByParity();
        using var source = Source(bags, observesElementsDirectly);
        using IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = lookup ? source.ObserveToLookup(x => new Tally(x), comparer) : source.ObserveGroupBy(x => new Tally(x), comparer);
        bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the leaving element's key was not disposed of");
        var group = query.Single();
        Assert.IsFalse(group.Key.IsDisposed, "the group's key is disposed of");
        Assert.AreSame(b, group.Key.Bag);
        Assert.AreEqual(0, comparer.DisposedTouches, "the comparer was given a disposed key");
    }

    /// <summary>
    /// A group which comes to stand on another instance of its key, the one it stood on made again or leaving with its element, announces its key once, changing while it stands on the one let go of and changed once it stands on the other, neither of them disposed of as it does
    /// </summary>
    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, false, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, false, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void AGroupAnnouncesItsKeyAsItComesToStandOnAnotherInstanceOfIt(bool lookup, bool leaves, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = lookup ? source.ObserveToLookup(x => new Tally(x), new ByParity()) : source.ObserveGroupBy(x => new Tally(x), new ByParity());
        var group = query.Single();
        var stoodOn = group.Key;
        Assert.AreSame(a, stoodOn.Bag);
        var announced = new List<(string Event, Tally Key, bool IsDisposed)>();
        group.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName == nameof(group.Key))
                announced.Add(("changing", group.Key, group.Key.IsDisposed));
        };
        group.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(group.Key))
                announced.Add(("changed", group.Key, group.Key.IsDisposed));
        };
        if (leaves)
            bags.Remove(a);
        else
            a.Add(2);
        Assert.AreSame(group, query.Single());
        Assert.AreNotSame(stoodOn, group.Key);
        Assert.IsTrue(stoodOn.IsDisposed, "the key the group stood on was not disposed of");
        CollectionAssert.AreEqual(new[] { ("changing", stoodOn, false), ("changed", group.Key, false) }, announced);
    }

    /// <summary>
    /// A query which reads the key of a group reads the instance the group comes to stand on as the one it stood on is made again or leaves with its element
    /// </summary>
    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, false, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, false, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void AQueryWhichReadsAGroupsKeyFollowsTheGroupToAnotherInstanceOfIt(bool lookup, bool leaves, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = lookup ? source.ObserveToLookup(x => new Tally(x), new ByParity()) : source.ObserveGroupBy(x => new Tally(x), new ByParity());
        using var keys = query.ObserveSelect(group => group.Key);
        Assert.AreSame(a, keys.Single().Bag);
        if (leaves)
            bags.Remove(a);
        else
            a.Add(2);
        Assert.AreSame(query.Single().Key, keys.Single());
        Assert.IsFalse(keys.Single().IsDisposed, "the key read is disposed of");
    }

    /// <summary>
    /// A dictionary whose key is the made value of its element, made again equal by the consumer's comparer, holds the key made again, so that the dictionary never holds a disposed key
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADictionarysKeyMadeAgainEqualByItsConsumersComparerIsNeverHeldOnceDisposedOf(bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var bags = new ObservableRangeCollection<Bag>([a]);
        var comparer = new ByParity();
        using var source = Source(bags, observesElementsDirectly);
        using var query = source.ObserveToDictionary(x => new Tally(x), x => x.Label, comparer);
        a.Add(2);
        Assert.AreEqual(2, a.Made, "the key was not made again as its bag's contents changed");
        var (key, value) = query.Single();
        Assert.IsFalse(key.IsDisposed, "the dictionary's key is disposed of");
        Assert.AreEqual(5, key.Total);
        Assert.AreEqual("a", value);
        Assert.AreEqual(0, comparer.DisposedTouches, "the comparer was given a disposed key");
    }

    /// <summary>
    /// A dictionary whose key is the made value of an element which leaves, or is replaced, while another element claims an equal key stands on the key of the one which stays, so that the dictionary never holds a disposed key
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ADictionarysKeyGivesWayAsItsClaimantLeaves(bool replaced, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var bags = new ObservableRangeCollection<Bag>(replaced ? [a] : [a, b]);
        var comparer = new ByParity();
        using var source = Source(bags, observesElementsDirectly);
        using var query = source.ObserveToDictionary(x => new Tally(x), x => x.Label, comparer);
        if (replaced)
            bags[0] = b;
        else
            bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the leaving element's key was not disposed of");
        var (key, value) = query.Single();
        Assert.IsFalse(key.IsDisposed, "the dictionary's key is disposed of");
        Assert.AreSame(b, key.Bag);
        Assert.AreEqual("b", value);
        bags.Add(new Bag("c", 7));
        Assert.AreEqual(0, comparer.DisposedTouches, "the comparer was given a disposed key");
    }

    /// <summary>
    /// A distinct query's result, a made value standing for an equal one beside it, removed with its element or made again unequal, gives way to the one which stays as the instance the query keeps it by too, so that a value arriving later is never compared with a disposed one
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AValueStandingForEqualOnesAsDistinctIsNeverComparedOnceDisposedOf(bool remade, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using var select = source.ObserveSelect(x => new Tally(x));
        using var query = select.ObserveDistinct();
        if (remade)
            a.Add(2);
        else
            bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the value the element let go of was not disposed of");
        var touchedAsItLeft = a.TouchedOnceDisposed;
        bags.Add(new Bag("c", 3));
        Assert.IsFalse(query.Any(tally => tally.IsDisposed), "the query publishes a disposed value");
        Assert.AreEqual(touchedAsItLeft, a.TouchedOnceDisposed, "a disposed value was compared with one arriving later");
    }

    /// <summary>
    /// The least of a query's results by a comparer which cannot tell apart values which are not equal, among which a made value standing for an equal one beside it is removed with its element, keeps the one which stays by its own instance, so that a value arriving later is never compared with a disposed one
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AValueStandingForEqualOnesAmongThoseTheComparerCannotTellApartIsNeverComparedOnceDisposedOf(bool observesElementsDirectly)
    {
        var x = new Bag("x", 1);
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([x, a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using var select = source.ObserveSelect(bag => new Tally(bag));
        using var query = select.ObserveMin(new ByParityOrder());
        bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the removed element's value was not disposed of");
        var touchedAsItLeft = a.TouchedOnceDisposed;
        bags.Add(new Bag("c", 3));
        Assert.AreSame(x, query.Evaluation.Result!.Bag);
        Assert.AreEqual(touchedAsItLeft, a.TouchedOnceDisposed, "a disposed value was compared with one arriving later");
    }

    /// <summary>
    /// Orders tuples of tallies by their tallies' totals
    /// </summary>
    sealed class ByTallyTotal :
        IComparer<(Tally Tally, int Tag)>
    {
        public int Compare((Tally Tally, int Tag) x, (Tally Tally, int Tag) y) =>
            x.Tally.Total.CompareTo(y.Tally.Total);
    }

    /// <summary>
    /// A distinct query's result, a tuple whose part is a made value, standing for an equal one beside it, removed with its element or made again unequal, gives way to the one which stays, so that the query never publishes a tuple holding a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ATupleHoldingAMadeValueAsDistinctGivesWayAsItsElementLetsGoOfIt(bool remade, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using var select = source.ObserveSelect(x => ValueTuple.Create(new Tally(x), 0));
        using var query = select.ObserveDistinct();
        Assert.AreSame(a, query.First().Item1.Bag);
        if (remade)
            a.Add(2);
        else
            bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the value the element let go of was not disposed of");
        var touchedAsItLeft = a.TouchedOnceDisposed;
        bags.Add(new Bag("c", 3));
        Assert.IsFalse(query.Any(tuple => tuple.Item1.IsDisposed), "the query publishes a tuple holding a disposed value");
        Assert.AreSame(b, query.First().Item1.Bag);
        Assert.AreEqual(touchedAsItLeft, a.TouchedOnceDisposed, "a disposed value was compared with one arriving later");
    }

    /// <summary>
    /// A structure which is not a tuple but whose field holds a made value
    /// </summary>
    public readonly struct Wrapped(Tally tally) :
        IEquatable<Wrapped>
    {
        public Tally Tally { get; } = tally;

        public bool Equals(Wrapped other) =>
            Equals(Tally, other.Tally);

        public override bool Equals(object? obj) =>
            obj is Wrapped other && Equals(other);

        public override int GetHashCode() =>
            Tally?.GetHashCode() ?? 0;
    }

    /// <summary>
    /// A distinct query's result, a structure which is not a tuple whose field holds a made value, standing for an equal one beside it, removed with its element or made again unequal, gives way to the one which stays, as a tuple's would, so that the query never publishes a structure holding a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AStructHoldingAMadeValueAsDistinctGivesWayAsItsElementLetsGoOfIt(bool remade, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using var select = source.ObserveSelect(x => new Wrapped(new Tally(x)));
        using var query = select.ObserveDistinct();
        Assert.AreSame(a, query.First().Tally.Bag);
        if (remade)
            a.Add(2);
        else
            bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the value the element let go of was not disposed of");
        var touchedAsItLeft = a.TouchedOnceDisposed;
        bags.Add(new Bag("c", 3));
        Assert.IsFalse(query.Any(wrapped => wrapped.Tally.IsDisposed), "the query publishes a structure holding a disposed value");
        Assert.AreSame(b, query.First().Tally.Bag);
        Assert.AreEqual(touchedAsItLeft, a.TouchedOnceDisposed, "a disposed value was compared with one arriving later");
    }

    /// <summary>
    /// The least of a query's results, a tuple whose part is a made value, standing for an equal one beside it, removed with its element, gives way to the one which stays, so that the least published never holds a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATupleHoldingAMadeValueAsTheLeastGivesWayAsItsElementIsRemoved(bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using var select = source.ObserveSelect(x => ValueTuple.Create(new Tally(x), 0));
        using var query = select.ObserveMin(new ByTallyTotal());
        Assert.AreSame(a, query.Evaluation.Result.Item1.Bag);
        bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the removed element's value was not disposed of");
        Assert.IsFalse(query.Evaluation.Result.Item1.IsDisposed, "the least published holds a disposed value");
        Assert.AreSame(b, query.Evaluation.Result.Item1.Bag);
    }

    /// <summary>
    /// A dictionary whose key is a tuple holding the made value of an element which leaves while another element claims an equal key stands on the key of the one which stays, so that the dictionary never holds a key holding a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADictionarysTupleKeyGivesWayAsItsClaimantLeaves(bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using var query = source.ObserveToDictionary(x => ValueTuple.Create(new Tally(x), 0), x => x.Label);
        bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the leaving element's key was not disposed of");
        var (key, value) = query.Single();
        Assert.IsFalse(key.Item1.IsDisposed, "the dictionary's key holds a disposed value");
        Assert.AreSame(b, key.Item1.Bag);
        Assert.AreEqual("b", value);
        Assert.AreEqual(0, a.TouchedOnceDisposed, "a disposed value was compared");
    }

    /// <summary>
    /// A group whose key is a tuple holding the made value of an element which leaves while another stays stands on the key of the one which stays, so that the group never holds a key holding a disposed value
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AGroupsTupleKeyGivesWayAsItsElementLeaves(bool lookup, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using IObservableCollectionQuery<IObservableGrouping<(Tally, int), Bag>> query = lookup ? source.ObserveToLookup(x => ValueTuple.Create(new Tally(x), 0)) : source.ObserveGroupBy(x => ValueTuple.Create(new Tally(x), 0));
        bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the leaving element's key was not disposed of");
        var group = query.Single();
        Assert.IsFalse(group.Key.Item1.IsDisposed, "the group's key holds a disposed value");
        Assert.AreSame(b, group.Key.Item1.Bag);
        Assert.AreEqual(0, a.TouchedOnceDisposed, "a disposed value was compared");
    }

    /// <summary>
    /// A lookup group whose last element leaves, one at a time, all at once or by a reset, stays and keeps the instance of its key that element made undisposed, until an element arriving with that key stands the group on its own instance, after which the kept one is disposed of once, and the arriving one with the query
    /// </summary>
    [TestMethod]
    [DataRow("remove")]
    [DataRow("clear")]
    [DataRow("reset")]
    public void AnEmptyLookupGroupKeepsItsKeyUntilAnArrivalStandsItOnAnother(string leaving)
    {
        var a = new Bag("a", 3);
        var c = new Bag("c", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a]);
        using var source = Source(bags, true);
        IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = source.ObserveToLookup(x => new Tally(x));
        try
        {
            var group = query.Single();
            if (leaving == "remove")
                bags.Remove(a);
            else if (leaving == "clear")
                bags.Clear();
            else
                bags.Reset([]);
            Assert.AreSame(group, query.Single(), "the empty group did not stay");
            Assert.AreEqual(0, a.Disposed, "the empty group's key was disposed of");
            Assert.AreSame(a, group.Key.Bag);
            bags.Add(c);
            Assert.AreSame(group, query.Single());
            Assert.AreSame(c, group.Key.Bag, "the group did not stand on the arriving element's key");
            Assert.AreEqual(1, a.Disposed, "the kept key was not disposed of once");
        }
        finally
        {
            query.Dispose();
        }
        Assert.AreEqual(1, a.Disposed);
        Assert.AreEqual(1, c.Disposed, "the arriving element's key was not disposed of with the query");
        Assert.AreEqual(0, a.TouchedOnceDisposed + c.TouchedOnceDisposed, "a disposed key was compared");
    }

    /// <summary>
    /// A lookup group standing on the key instance it kept, which a reset stands on the instance of an element it retains, is announced and kept under the new instance in the lookup's dictionary of groups, so that nothing compares or keeps the kept one once it is disposed of
    /// </summary>
    [TestMethod]
    public void ALookupGroupStoodOnANewInstanceByAResetIsKeptUnderItAsTheGroupChanges()
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var c = new Bag("c", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, true);
        using var lookup = source.ObserveToLookup(x => new Tally(x));
        bags.Reset([a, b]);
        Assert.AreEqual(1, a.Disposed, "the key instance the reset replaced was not disposed of once");
        bags.Add(c);
        Assert.AreEqual(0, a.TouchedOnceDisposed, "a disposed key was compared");
        Assert.IsFalse(((IEnumerable<KeyValuePair<Tally, IObservableGrouping<Tally, Bag>>>)lookup).Single(pair => pair.Key.Total == 3).Key.IsDisposed, "the lookup's dictionary of groups holds a disposed key");
    }

    /// <summary>
    /// A lookup group emptied by its last element's key changing keeps the instance of its key that element made before the change undisposed, until an element arriving with that key stands the group on its own instance, after which the kept one is disposed of once
    /// </summary>
    [TestMethod]
    public void ALookupGroupEmptiedByAKeyChangeKeepsTheKeyItStoodOn()
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 5);
        var c = new Bag("c", 1, 2);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, true);
        IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = source.ObserveToLookup(x => new Tally(x));
        try
        {
            var group = query.Single(grouping => grouping.Key.Total == 3);
            a.Add(1);
            Assert.AreEqual(0, group.Count);
            Assert.IsFalse(group.Key.IsDisposed, "the empty group's key was disposed of");
            Assert.AreEqual(0, a.Disposed, "the key instance the group stands on was disposed of");
            bags.Add(c);
            Assert.AreSame(c, group.Key.Bag, "the group did not stand on the arriving element's key");
            Assert.AreEqual(1, a.Disposed, "the kept key was not disposed of once");
        }
        finally
        {
            query.Dispose();
        }
        Assert.AreEqual(2, a.Disposed, "the key a holds now was not disposed of with the query");
        Assert.AreEqual(1, c.Disposed);
        Assert.AreEqual(0, a.TouchedOnceDisposed + c.TouchedOnceDisposed, "a disposed key was compared");
    }

    /// <summary>
    /// A lookup group which stands on the key instance of an element staying as the one it stood on leaves is kept under that instance in the lookup's dictionary of groups, so that nothing compares or keeps the one which left once it is disposed of
    /// </summary>
    [TestMethod]
    public void ALookupGroupStoodOnAStayingElementsKeyIsKeptUnderItAsTheGroupChanges()
    {
        var a = new Bag("a", 3);
        var d = new Bag("d", 1, 2);
        var b = new Bag("b", 5);
        var c = new Bag("c", 3, 0);
        var bags = new ObservableRangeCollection<Bag>([a, d, b]);
        using var source = Source(bags, true);
        using var lookup = source.ObserveToLookup(x => new Tally(x));
        bags.Remove(a);
        Assert.AreEqual(1, a.Disposed, "the leaving element's key was not disposed of once");
        bags.Add(c);
        Assert.AreEqual(0, a.TouchedOnceDisposed, "a disposed key was compared");
        Assert.IsFalse(((IEnumerable<KeyValuePair<Tally, IObservableGrouping<Tally, Bag>>>)lookup).Single(pair => pair.Key.Total == 3).Key.IsDisposed, "the lookup's dictionary of groups holds a disposed key");
    }

    /// <summary>
    /// The instance of its key an empty lookup group keeps is disposed of once, with the query
    /// </summary>
    [TestMethod]
    public void AnEmptyLookupGroupsKeptKeyIsDisposedOfOnceWithTheQuery()
    {
        var a = new Bag("a", 3);
        var bags = new ObservableRangeCollection<Bag>([a]);
        using var source = Source(bags, true);
        IObservableCollectionQuery<IObservableGrouping<Tally, Bag>> query = source.ObserveToLookup(x => new Tally(x));
        bags.Remove(a);
        Assert.AreEqual(0, a.Disposed, "the empty group's key was disposed of");
        query.Dispose();
        Assert.AreEqual(1, a.Disposed, "the kept key was not disposed of once with the query");
    }

    /// <summary>
    /// A consumer holding a lookup group by its key from before any element arrives with it, and still once the last has left, hears every element arriving with it later, through the group and through a query of it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AConsumerHoldingALookupGroupByItsKeyHearsEveryLaterArrival(bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var c = new Bag("c", 1, 2);
        var k = new Bag("k", 3);
        var bags = new ObservableRangeCollection<Bag>([new Bag("b", 5)]);
        using var source = Source(bags, observesElementsDirectly);
        using var lookup = source.ObserveToLookup(x => new Tally(x));
        var key = new Tally(k);
        var group = lookup[key];
        using var labels = group.ObserveSelect(x => x.Label);
        bags.Add(a);
        CollectionAssert.AreEqual(new[] { "a" }, labels.ToList());
        bags.Remove(a);
        Assert.AreSame(group, lookup[key], "the consumer's group was let go of once empty");
        Assert.AreEqual(0, labels.Count);
        bags.Add(c);
        CollectionAssert.AreEqual(new[] { "c" }, labels.ToList(), "the consumer did not hear a later arrival");
        CollectionAssert.AreEqual(new[] { c }, group.ToList());
        Assert.AreEqual(0, k.Disposed, "the consumer's key was disposed of");
    }

#if IS_NET_10_0_OR_GREATER
    public sealed class Stamped :
        INotifyPropertyChanged
    {
        DateTime when;

        public event PropertyChangedEventHandler? PropertyChanged;

        public DateTime When
        {
            get => when;
            set
            {
                when = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(When)));
            }
        }
    }

    sealed class AlwaysTie :
        IComparer<int>
    {
        public int Compare(int x, int y) =>
            0;
    }

    static readonly FieldInfo retiringCountField = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.DirectRemake")!.GetField("retiringCount", BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// A query of values of a type which can hold nothing that could be disposed of allocates no more for a change while a made value retires elsewhere than while none does, since such a value is never one a remake let go of
    /// </summary>
    [TestMethod]
    public void AValueOfATypeHoldingNothingDisposableIsComparedWithoutAllocatingWhileAnotherRetires()
    {
        const int changes = 4000;
        var stamped = Enumerable.Range(0, 4).Select(_ => new Stamped()).ToList();
        var stamps = new ObservableRangeCollection<Stamped>(stamped);
        var a = new Bag("a", 3);
        var bags = new ObservableRangeCollection<Bag>([a]);
        var observer = new CollectionObserver(new ExpressionObserver(Options(true)));
        using var stampSource = observer.ObserveReadOnlyList(stamps);
        using var whens = stampSource.ObserveSelect(stamp => stamp.When);
        using var bagSource = observer.ObserveReadOnlyList(bags);
        using var tallies = bagSource.ObserveSelect(bag => new Tally(bag));
        long Change(int round)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < changes; ++i)
                stamped[i % 4].When = new DateTime(2026, 1, 1).AddTicks(round * changes + i + 1);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Change(0);
        var quiet = Change(1);
        var retiring = 0;
        long whileRetiring = 0;
        tallies.CollectionChanged += (_, _) =>
        {
            retiring = (int)retiringCountField.GetValue(null)!;
            whileRetiring = Change(2);
        };
        a.Add(2);
        Assert.AreEqual(1, retiring, "no made value was retiring as the changes were made");
        Assert.IsTrue(whileRetiring <= quiet + changes * 8, $"the changes allocated {whileRetiring} bytes while a made value retired and {quiet} while none did");
    }

    public readonly struct Identity(object referent, DateTime when) :
        IEquatable<Identity>
    {
        public object Referent { get; } = referent;

        public DateTime When { get; } = when;

        public bool Equals(Identity other) =>
            ReferenceEquals(Referent, other.Referent) && When == other.When;

        public override bool Equals(object? obj) =>
            obj is Identity other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(Referent), When);
    }

    public readonly struct Plain(DateTime when, long padding) :
        IEquatable<Plain>
    {
        public long Padding { get; } = padding;

        public DateTime When { get; } = when;

        public bool Equals(Plain other) =>
            When == other.When;

        public override bool Equals(object? obj) =>
            obj is Plain other && Equals(other);

        public override int GetHashCode() =>
            When.GetHashCode();
    }

    /// <summary>
    /// A lookup keyed by a structure which wraps a reference, which it keeps apart by instance, allocates no more as its elements move between groups while nothing retires than one keyed by a structure holding no reference, since a structure is looked into without being boxed and nothing is looked up while nothing retires; where the runtime cannot generate code, looking into one is interpreted, which has a ceiling of its own
    /// </summary>
    [TestMethod]
    public void AStructWrappingAReferenceIsKeptApartWithoutAllocating()
    {
        const int changes = 4000;
        var referent = new object();
        long Measure<T>(Expression<Func<Stamped, T>> keySelector)
            where T : notnull
        {
            var stamped = Enumerable.Range(0, 4).Select(_ => new Stamped()).ToList();
            var stamps = new ObservableRangeCollection<Stamped>(stamped);
            var observer = new CollectionObserver(new ExpressionObserver(Options(true)));
            using var stampSource = observer.ObserveReadOnlyList(stamps);
            using var lookup = stampSource.ObserveToLookup(keySelector);
            long Change(int round)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < changes; ++i)
                    stamped[i % 4].When = new DateTime((round * changes + i + 1) % 3);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Change(0);
            return Change(1);
        }
        var plain = Measure(stamp => new Plain(stamp.When, 0));
        var identity = Measure(stamp => new Identity(referent, stamp.When));
        var allowed = RuntimeFeature.IsDynamicCodeSupported ? 8 : 440;
        Assert.IsTrue(identity <= plain + changes * allowed, $"the changes allocated {identity} bytes for a structure wrapping a reference and {plain} for one holding none");
    }

    /// <summary>
    /// The greatest of values of a type which can hold nothing that could be disposed of, by a comparer which cannot tell them apart, allocates within its ceiling for each value arriving, since such values are counted rather than kept apart
    /// </summary>
    [TestMethod]
    public void TheGreatestOfValuesTheComparerCannotTellApartAllocatesWithinItsCeiling()
    {
        const int arrivals = 2000;
        var values = new ObservableRangeCollection<int>([0]);
        using var source = new CollectionObserver(new ExpressionObserver(Options(true))).ObserveReadOnlyList(values);
        using var greatest = source.ObserveMax(new AlwaysTie());
        for (var i = 1; i <= 100; ++i)
            values.Add(-i);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 101; i <= 100 + arrivals; ++i)
            values.Add(-i);
        var perArrival = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)arrivals;
        Assert.IsTrue(perArrival <= 224, $"each arrival allocated {perArrival} bytes");
    }
#endif


    /// <summary>
    /// A select which replaces an element with one it already holds elsewhere, their made values equal, holds a made value of each element in the source's order, none of them disposed of, whether it took the replaced element in by a reset or by an addition
    /// </summary>
    [TestMethod]
    [DataRow("reset", "held", true)]
    [DataRow("reset", "held", false)]
    [DataRow("add", "held", true)]
    [DataRow("add", "held", false)]
    [DataRow("add", "fresh", true)]
    [DataRow("add", "fresh", false)]
    public void ASelectReplacingAnElementWithOneItHoldsHoldsWhatTheSourceHolds(string arriving, string replacing, bool observesElementsDirectly)
    {
        var a = new Bag("a", 3);
        var b = new Bag("b", 1, 2);
        var c = new Bag("c", 3);
        var bags = new ObservableRangeCollection<Bag>([a]);
        using var source = Source(bags, observesElementsDirectly);
        using var query = source.ObserveSelect(x => new Tally(x));
        if (arriving == "reset")
            bags.Reset([a, b]);
        else
            bags.Add(b);
        var replacement = replacing == "held" ? a : c;
        bags[1] = replacement;
        CollectionAssert.AreEqual(new[] { a, replacement }, query.Select(tally => tally.Bag).ToArray(), "the select does not hold what the source holds");
        Assert.IsFalse(query.Any(tally => tally.IsDisposed), "the select holds a disposed value");
    }

    /// <summary>
    /// A dictionary following a change of its source one key at a time, which hears from inside its announcement of one key that the key of another element was made again, announces the key it held for that element before it is disposed of, and holds the key made again, whether it raised the announcement inside it or the announcement ended its change
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ADictionaryAnnouncesAKeyMadeAgainFromInsideItsOwnAnnouncementBeforeItIsDisposedOf(bool observesElementsDirectly)
    {
        var a = new Bag("a", 1);
        var b = new Bag("b", 2);
        var c = new Bag("c", 3);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, observesElementsDirectly);
        using var query = source.ObserveToDictionary(x => new Tally(x), x => x.Label);
        var changed = false;
        var announcedDisposed = new List<string>();
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            foreach (var item in (e.OldItems?.Cast<KeyValuePair<Tally, string>>() ?? []).Concat(e.NewItems?.Cast<KeyValuePair<Tally, string>>() ?? []))
                if (item.Key.IsDisposed)
                    announcedDisposed.Add($"{e.Action} {item.Value}");
            if (changed)
                return;
            changed = true;
            b.Add(5);
        };
        bags[0] = c;
        Assert.IsTrue(changed);
        CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }.Where(label => label != "a").ToArray(), query.Values.ToArray());
        Assert.AreEqual(0, announcedDisposed.Count, $"the dictionary announced disposed keys: {string.Join(", ", announcedDisposed)}");
        Assert.IsFalse(query.Keys.Any(key => key.IsDisposed), "the dictionary holds a disposed key");
        Assert.AreEqual(0, a.TouchedOnceDisposed + b.TouchedOnceDisposed + c.TouchedOnceDisposed, "a disposed key was compared");
    }

    /// <summary>
    /// A select observing its elements itself, whose result for an element replacing another equals the one it held at that index, the observer having made neither, announces nothing and goes on holding the instance it held, though the result's type could hold something disposed of
    /// </summary>
    [TestMethod]
    public void ASelectReplacingAnElementWithAnEqualResultItDidNotMakeAnnouncesNothing()
    {
        var a = new Bag("a", 1);
        var b = new Bag(new string('b', 1), 2);
        var replacing = new Bag(new string('b', 1), 3);
        var bags = new ObservableRangeCollection<Bag>([a, b]);
        using var source = Source(bags, true);
        using var query = source.ObserveSelect(x => (object)x.Label);
        var held = query[1];
        var announced = new List<NotifyCollectionChangedAction>();
        query.CollectionChanged += (_, e) => announced.Add(e.Action);
        bags[1] = replacing;
        Assert.AreEqual(0, announced.Count, $"the select announced {string.Join(", ", announced)}");
        Assert.AreSame(held, query[1], "the select did not go on holding the instance it held");
    }

    /// <summary>
    /// A dictionary over two selects one after the other, following a change of the second one key at a time, whose handler changes the first from inside its announcement of one key, announces what it held of the first before the first disposes of it
    /// </summary>
    [TestMethod]
    [DataRow("remove", true)]
    [DataRow("remove", false)]
    [DataRow("replace", true)]
    [DataRow("replace", false)]
    [DataRow("clear", true)]
    [DataRow("clear", false)]
    [DataRow("make again", true)]
    [DataRow("make again", false)]
    [DataRow("make from another", true)]
    [DataRow("make from another", false)]
    public void ADictionaryAnnouncesWhatAQueryItReadsLetsGoOfFromInsideItsAnnouncementBeforeItIsDisposedOf(string change, bool observesElementsDirectly)
    {
        var a = new Bag("a", 1);
        var b = new Bag("b", 2);
        var c = new Bag("c", 3);
        var d = new Bag("d", 4);
        var e = new Bag("e", 5);
        var firstBags = new ObservableRangeCollection<Bag>([a, b]);
        var secondBags = new ObservableRangeCollection<Bag>([c]);
        using var firstSource = Source(firstBags, observesElementsDirectly);
        using var first = change == "make from another" ? firstSource.ObserveSelect(x => new Tally(x, x.Bonus)) : firstSource.ObserveSelect(x => new Tally(x));
        using var secondSource = Source(secondBags, observesElementsDirectly);
        using var second = secondSource.ObserveSelect(x => new Tally(x));
        using var both = first.ObserveConcat(second);
        using var query = both.ObserveToDictionary(x => x.Bag.Label, x => x);
        var changed = false;
        var announcedDisposed = new List<string>();
        ((INotifyCollectionChanged)query).CollectionChanged += (_, announced) =>
        {
            foreach (var item in (announced.OldItems?.Cast<KeyValuePair<string, Tally>>() ?? []).Concat(announced.NewItems?.Cast<KeyValuePair<string, Tally>>() ?? []))
                if (item.Value.IsDisposed)
                    announcedDisposed.Add($"{announced.Action} {item.Key}");
            if (changed)
                return;
            changed = true;
            switch (change)
            {
                case "remove":
                    firstBags.RemoveAt(1);
                    break;
                case "replace":
                    firstBags[1] = e;
                    break;
                case "clear":
                    firstBags.Clear();
                    break;
                case "make from another":
                    b.Bonus = 5;
                    break;
                default:
                    b.Add(5);
                    break;
            }
        };
        secondBags[0] = d;
        Assert.IsTrue(changed);
        CollectionAssert.AreEquivalent(firstBags.Concat(secondBags).Select(bag => bag.Label).ToArray(), query.Keys.ToArray());
        Assert.AreEqual(0, announcedDisposed.Count, $"the dictionary announced disposed values: {string.Join(", ", announcedDisposed)}");
        Assert.IsFalse(query.Values.Any(value => value.IsDisposed), "the dictionary holds a disposed value");
    }

    /// <summary>
    /// A query over a select, announcing one shared change a step at a time, whose handler changes the select from inside the announcement of the first step, announces what it held of the select before the select disposes of it
    /// </summary>
    [TestMethod]
    [DataRow("where", "remove", true)]
    [DataRow("where", "remove", false)]
    [DataRow("where", "make again", true)]
    [DataRow("where", "make again", false)]
    [DataRow("where", "make from another", true)]
    [DataRow("where", "make from another", false)]
    [DataRow("select", "remove", true)]
    [DataRow("select", "remove", false)]
    [DataRow("select", "make again", true)]
    [DataRow("select", "make again", false)]
    [DataRow("select", "make from another", true)]
    [DataRow("select", "make from another", false)]
    [DataRow("order by", "remove", true)]
    [DataRow("order by", "remove", false)]
    [DataRow("order by", "make again", true)]
    [DataRow("order by", "make again", false)]
    [DataRow("order by", "make from another", true)]
    [DataRow("order by", "make from another", false)]
    public void AQueryAnnouncesWhatASelectItReadsLetsGoOfFromInsideItsAnnouncementOfASharedChangeBeforeItIsDisposedOf(string consumer, string change, bool observesElementsDirectly)
    {
        var bags = new ObservableRangeCollection<Bag>([new Bag("a", 1), new Bag("b", 2), new Bag("c", 3), new Bag("d", 4)]);
        var gate = new Bag("gate");
        using var source = Source(bags, observesElementsDirectly);
        using var made = change == "make from another" ? source.ObserveSelect(x => new Tally(x, x.Bonus)) : source.ObserveSelect(x => new Tally(x));
        using var query = consumer switch
        {
            "where" => (IDisposable)made.ObserveWhere(x => x.Total > gate.Bonus),
            "select" => made.ObserveSelect(x => new KeyValuePair<int, Tally>(gate.Bonus, x)),
            _ => made.ObserveOrderBy(x => gate.Bonus == 0 ? x.Total : -x.Total)
        };
        var changed = false;
        var announced = new List<string>();
        static Tally Of(object item) =>
            item is KeyValuePair<int, Tally> pair ? pair.Value : (Tally)item;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            foreach (var item in (e.OldItems?.Cast<object>() ?? []).Concat(e.NewItems?.Cast<object>() ?? []))
                announced.Add($"{e.Action} {Of(item).Bag.Label}{(Of(item).IsDisposed ? " disposed" : "")}");
            if (changed)
                return;
            changed = true;
            for (var i = bags.Count - 1; i >= 0; --i)
                if (change == "remove")
                    bags.RemoveAt(i);
                else if (change == "make from another")
                    bags[i].Bonus = 5;
                else
                    bags[i].Add(5);
        };
        gate.Bonus = 10;
        Assert.IsTrue(changed);
        Assert.IsFalse(announced.Any(item => item.EndsWith(" disposed")), $"the query announced disposed values: {string.Join(", ", announced)}");
        Assert.IsFalse(((IEnumerable)query).Cast<object>().Any(item => Of(item).IsDisposed), "the query holds a disposed value");
    }
}
