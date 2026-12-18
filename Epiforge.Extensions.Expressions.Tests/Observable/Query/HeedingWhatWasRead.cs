namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An observation, and a query whether it observes its elements itself or builds an observation of each, heeds an announced change of a member only where its last evaluation read that member
/// </summary>
[TestClass]
public class HeedingWhatWasRead
{
    /// <summary>
    /// An element which announces every change, holds a reference to another of its kind, and does what it is told to as a handler is removed from it
    /// </summary>
    public sealed class Chained :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Chained? next;
        int rank;

        public Chained? Next
        {
            get => next;
            set
            {
                next = value;
                Interlocked.MemoryBarrier();
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Next)));
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Interlocked.MemoryBarrier();
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public Action? Removing { get; set; }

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
                Removing?.Invoke();
            }
        }
    }

    /// <summary>
    /// An element which announces every change, counts the reads of one member, and can hold a read of another part way
    /// </summary>
    public sealed class Conditional :
        INotifyPropertyChanged
    {
        bool a;
        int aReads;
        int armed;
        bool b;
        string? label;

        public bool A
        {
            get
            {
                Interlocked.Increment(ref aReads);
                return a;
            }
            set
            {
                a = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(A)));
            }
        }

        public int AReads =>
            Volatile.Read(ref aReads);

        public bool B
        {
            get
            {
                var value = b;
                if (Interlocked.Exchange(ref armed, 0) == 1)
                {
                    ReadingB.Set();
                    ReleasedB.Wait(TimeSpan.FromSeconds(10));
                }
                return value;
            }
            set
            {
                b = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(B)));
            }
        }

        public string? Label
        {
            get => label;
            set
            {
                label = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
            }
        }

        public ManualResetEventSlim ReadingB { get; } = new();

        public ManualResetEventSlim ReleasedB { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Has the next read of <see cref="B"/> take its value and then wait to be released before yielding it
        /// </summary>
        public void ArmB() =>
            Volatile.Write(ref armed, 1);

        public void SetAWithoutAnnouncing(bool value) =>
            a = value;
    }

    /// <summary>
    /// An element which announces every change and tells a script of every read of a member, with how many reads of that member have been made since the script was set
    /// </summary>
    public sealed class Scripted :
        INotifyPropertyChanged
    {
        readonly Dictionary<string, int> reads = [];
        Action<string, int>? reading;
        readonly Dictionary<string, bool> values = new() { [nameof(B)] = false, [nameof(N)] = false, [nameof(N2)] = false, [nameof(T)] = false, [nameof(Z)] = false };

        public bool B
        {
            get => Get();
            set => Set(value);
        }

        public bool N
        {
            get => Get();
            set => Set(value);
        }

        public bool N2
        {
            get => Get();
            set => Set(value);
        }

        public Action<string, int>? Reading
        {
            get => reading;
            set
            {
                reads.Clear();
                reading = value;
            }
        }

        public bool T
        {
            get => Get();
            set => Set(value);
        }

        public bool Z
        {
            get => Get();
            set => Set(value);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        bool Get([CallerMemberName] string name = "")
        {
            var value = values[name];
            reads[name] = reads.GetValueOrDefault(name) + 1;
            reading?.Invoke(name, reads[name]);
            return value;
        }

        /// <summary>
        /// Yields what a member holds without that counting as a read
        /// </summary>
        public bool Holds(string name) =>
            values[name];

        void Set(bool value, [CallerMemberName] string name = "")
        {
            values[name] = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    static readonly TimeSpan patience = TimeSpan.FromSeconds(10);

    static IEnumerable Query(string kind, IObservableCollectionQuery<Conditional> sourceQuery) =>
        kind switch
        {
            "where" => sourceQuery.ObserveWhere(conditional => conditional.A && conditional.B),
            "select" => sourceQuery.ObserveSelect(conditional => conditional.A && conditional.B),
            _ => sourceQuery.ObserveOrderBy(conditional => (IComparable)(conditional.A && conditional.B))
        };

    [TestMethod]
    public void AnObservationDoesNotEvaluateForAMemberItsLastEvaluationDidNotRead()
    {
        var element = new Conditional { A = true };
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var observation = observer.Observe(conditional => conditional.A && conditional.B, element);
        var announced = 0;
        observation.PropertyChanged += (sender, e) => ++announced;
        element.A = false;
        var reads = element.AReads;
        announced = 0;
        element.B = true;
        Assert.AreEqual(reads, element.AReads, "an observation evaluated for a change of a member its last evaluation did not read");
        Assert.AreEqual(0, announced, "an observation announced something for a change of a member its last evaluation did not read");
        element.A = true;
        Assert.IsTrue(observation.Evaluation.Result, "an observation did not hold what its members held once it read them again");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryDoesNotEvaluateForAMemberTheLastEvaluationForItsElementDidNotRead(string kind, bool observesElementsDirectly)
    {
        var element = new Conditional { A = true };
        var source = new ObservableRangeCollection<Conditional>(new[] { element, new Conditional() });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        using ((IDisposable)query)
        {
            var announced = 0;
            void announcing(object? sender, NotifyCollectionChangedEventArgs e) =>
                ++announced;
            ((INotifyCollectionChanged)query).CollectionChanged += announcing;
            element.A = false;
            var reads = element.AReads;
            announced = 0;
            element.B = true;
            Assert.AreEqual(reads, element.AReads, "a query evaluated for a change of a member the last evaluation for its element did not read");
            Assert.AreEqual(0, announced, "a query announced something for a change of a member the last evaluation for its element did not read");
            element.A = true;
            ((INotifyCollectionChanged)query).CollectionChanged -= announcing;
            var held = kind switch
            {
                "where" => query.Cast<Conditional>().SequenceEqual(new[] { element }),
                "select" => query.Cast<bool>().SequenceEqual(new[] { true, false }),
                _ => query.Cast<Conditional>().Last() == element
            };
            Assert.IsTrue(held, "a query did not hold what its element held once its members were read again");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionWhichMakesItsResultsAnnouncesNothingForAMemberTheLastEvaluationDidNotRead(bool observesElementsDirectly)
    {
        var element = new Conditional { A = true, Label = "first" };
        var source = new ObservableRangeCollection<Conditional>(new[] { element });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(conditional => new ElementObservationAgreement.Tag(conditional.A ? conditional.Label : null));
        element.A = false;
        var made = query[0];
        var announced = 0;
        query.CollectionChanged += (sender, e) => ++announced;
        element.Label = "second";
        Assert.AreEqual(0, announced, "a projection announced something for a change of a member the last evaluation for its element did not read");
        Assert.AreSame(made, query[0], "a projection made a result again for a change of a member the last evaluation for its element did not read");
        element.A = true;
        Assert.AreEqual("second", query[0].Name, "a projection did not hold what its element held once its members were read again");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryHoldsWhatItWasToldOfThoughAMemberItDidNotReadChangedWithoutAnnouncing(string kind, bool observesElementsDirectly)
    {
        var element = new Conditional();
        var source = new ObservableRangeCollection<Conditional>(new[] { element, new Conditional() });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        using ((IDisposable)query)
        {
            var announced = 0;
            void announcing(object? sender, NotifyCollectionChangedEventArgs e) =>
                ++announced;
            ((INotifyCollectionChanged)query).CollectionChanged += announcing;
            element.SetAWithoutAnnouncing(true);
            element.B = true;
            ((INotifyCollectionChanged)query).CollectionChanged -= announcing;
            Assert.AreEqual(0, announced, "a query announced something though it was told of no change to a member it read");
        }
    }

    [TestMethod]
    public void AnObservationHoldsAChangeMadeToAMemberWhileItIsFirstReadingIt()
    {
        var element = new Conditional();
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var observation = observer.Observe(conditional => conditional.A && conditional.B, element);
        element.ArmB();
        var entering = Task.Run(() => element.A = true);
        Assert.IsTrue(element.ReadingB.Wait(patience), "the member behind the operand was never read");
        var changing = Task.Run(() => element.B = true);
        changing.Wait(TimeSpan.FromSeconds(1));
        element.ReleasedB.Set();
        Assert.IsTrue(entering.Wait(patience), "the change which had the operand entered never finished");
        Assert.IsTrue(changing.Wait(patience), "the change of the member behind the operand never finished");
        Assert.IsTrue(observation.Evaluation.Result, "an observation did not hold a change made to a member while it was reading that member for the first time");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryHoldsAChangeMadeToAMemberWhileItIsFirstReadingIt(string kind, bool observesElementsDirectly)
    {
        var element = new Conditional();
        var source = new ObservableRangeCollection<Conditional>(new[] { element, new Conditional() });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        using ((IDisposable)query)
        {
            element.ArmB();
            var entering = Task.Run(() => element.A = true);
            Assert.IsTrue(element.ReadingB.Wait(patience), "the member behind the operand was never read");
            var changing = Task.Run(() => element.B = true);
            changing.Wait(TimeSpan.FromSeconds(1));
            element.ReleasedB.Set();
            Assert.IsTrue(entering.Wait(patience), "the change which had the operand entered never finished");
            Assert.IsTrue(changing.Wait(patience), "the change of the member behind the operand never finished");
            var held = kind switch
            {
                "where" => query.Cast<Conditional>().SequenceEqual(new[] { element }),
                "select" => query.Cast<bool>().SequenceEqual(new[] { true, false }),
                _ => query.Cast<Conditional>().Last() == element
            };
            Assert.IsTrue(held, "a query did not hold a change made to a member of an element while it was reading that member for the first time");
        }
    }

    [TestMethod]
    [DataRow("observation", false)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void WhatReadsAMemberOnlyAtTimesHoldsWhatItsElementsHoldOnceThreadsHaveStoppedChangingThem(string kind, bool observesElementsDirectly)
    {
        var pool = new Conditional[8];
        for (var i = 0; i < pool.Length; ++i)
            pool[i] = new();
        var source = new ObservableRangeCollection<Conditional>(pool);
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        var observations = kind == "observation" ? pool.Select(conditional => collectionObserver.ExpressionObserver.Observe(element => element.A && element.B, conditional)).ToArray() : [];
        var query = kind == "observation" ? null : Query(kind, sourceQuery);
        try
        {
            bool isRight()
            {
                switch (kind)
                {
                    case "observation":
                        for (var i = 0; i < pool.Length; ++i)
                            if (observations[i].Evaluation.Result != (pool[i].A && pool[i].B))
                                return false;
                        return true;
                    case "where":
                        return query!.Cast<Conditional>().SequenceEqual(source.Where(conditional => conditional.A && conditional.B));
                    case "select":
                        return query!.Cast<bool>().SequenceEqual(source.Select(conditional => conditional.A && conditional.B));
                    default:
                        var ordered = query!.Cast<Conditional>().ToList();
                        if (ordered.Count != source.Count)
                            return false;
                        for (var i = 1; i < ordered.Count; ++i)
                            if (ordered[i - 1].A && ordered[i - 1].B && !(ordered[i].A && ordered[i].B))
                                return false;
                        return true;
                }
            }
            var wrong = ElementObservationUnderChange.Wrong(4, random =>
            {
                var conditional = pool[random.Next(pool.Length)];
                if (random.Next(2) == 0)
                    conditional.A = random.Next(2) == 0;
                else
                    conditional.B = random.Next(2) == 0;
            }, () => Thread.SpinWait(20000), isRight);
            Assert.AreEqual(0, wrong, "what reads a member only at times did not hold what its elements held once nothing was changing");
        }
        finally
        {
            (query as IDisposable)?.Dispose();
            foreach (var observation in observations)
                observation.Dispose();
        }
    }

    [TestMethod]
    public void AnObservationHoldsAChangeOfAMemberWithinAnOperandItLeftAndCameBackToWhileBeingEvaluated()
    {
        var element = new Scripted { N = true };
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var observation = observer.Observe(scripted => (scripted.T && (scripted.N || scripted.N2) && scripted.B) | scripted.Z, element);
        element.Reading = (name, count) =>
        {
            if (name != nameof(Scripted.Z))
                return;
            if (count == 1)
                element.N = false;
            else if (count == 2)
                element.N2 = true;
            else if (count == 3)
                element.B = true;
        };
        element.T = true;
        element.Reading = null;
        var held = (element.Holds(nameof(Scripted.T)) && (element.Holds(nameof(Scripted.N)) || element.Holds(nameof(Scripted.N2))) && element.Holds(nameof(Scripted.B))) | element.Holds(nameof(Scripted.Z));
        Assert.AreEqual(held, observation.Evaluation.Result, "an observation did not hold a change of a member within an operand it left and came back to while it was being evaluated");
    }

    [TestMethod]
    [DataRow("observation", false)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AChangeOfAMemberWithinAnOperandLeftAndComeBackToWithinOneChangeIsHeld(string kind, bool observesElementsDirectly)
    {
        var element = new Scripted();
        var source = new ObservableRangeCollection<Scripted>(new[] { element, new Scripted() });
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        var observation = kind == "observation" ? collectionObserver.ExpressionObserver.Observe(scripted => (scripted.T && scripted.B) | scripted.Z, element) : null;
        IEnumerable? query = kind switch
        {
            "observation" => null,
            "where" => sourceQuery.ObserveWhere(scripted => (scripted.T && scripted.B) | scripted.Z),
            "select" => sourceQuery.ObserveSelect(scripted => (scripted.T && scripted.B) | scripted.Z),
            _ => sourceQuery.ObserveOrderBy(scripted => (IComparable)((scripted.T && scripted.B) | scripted.Z))
        };
        try
        {
            element.Reading = (name, count) =>
            {
                if (name == nameof(Scripted.B) && count == 1)
                    element.T = false;
                else if (name == nameof(Scripted.Z) && count == 2)
                    element.T = true;
                else if (name == nameof(Scripted.Z) && count == 3)
                    element.B = true;
            };
            element.T = true;
            element.Reading = null;
            var held = (element.Holds(nameof(Scripted.T)) && element.Holds(nameof(Scripted.B))) | element.Holds(nameof(Scripted.Z));
            var holds = kind switch
            {
                "observation" => observation!.Evaluation.Result,
                "where" => query!.Cast<Scripted>().Contains(element),
                "select" => query!.Cast<bool>().First(),
                _ => query!.Cast<Scripted>().Last() == element
            };
            Assert.AreEqual(held, holds, "a change of a member within an operand left and come back to within one change was not held");
        }
        finally
        {
            (query as IDisposable)?.Dispose();
            observation?.Dispose();
        }
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AChangeAnArrivingElementMakesOfItselfIsHeldThoughAHandlerThrowsAsTheArrivalIsAnnounced(string kind, bool observesElementsDirectly)
    {
        var leaving = new Scripted { B = true };
        var arriving = new Scripted();
        var source = new ObservableRangeCollection<Scripted>(new[] { leaving, new Scripted() });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(scripted => scripted.B | scripted.Z),
            "select" => sourceQuery.ObserveSelect(scripted => scripted.B | scripted.Z),
            _ => sourceQuery.ObserveOrderBy(scripted => (IComparable)(scripted.B | scripted.Z))
        };
        using ((IDisposable)query)
        {
            arriving.Reading = (name, count) =>
            {
                if (name == nameof(Scripted.Z) && count == 1)
                    arriving.B = true;
            };
            var announcements = 0;
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            void throwing(object? sender, NotifyCollectionChangedEventArgs e)
            {
                if (++announcements == 1)
                    throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            }
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
            try
            {
                source[0] = arriving;
            }
            catch (InvalidOperationException)
            {
            }
            ((INotifyCollectionChanged)query).CollectionChanged -= throwing;
            arriving.Reading = null;
            var holds = kind switch
            {
                "where" => query.Cast<Scripted>().Contains(arriving),
                "select" => query.Cast<bool>().First(),
                _ => query.Cast<Scripted>().Last() == arriving
            };
            Assert.IsTrue(holds, "a query did not hold a change an arriving element made of itself as it was first read, a handler having thrown as the arrival was announced");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static Chained Chain() =>
        new() { Rank = 1, Next = new Chained { Rank = 1 } };

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ReplaceNext(Chained subject)
    {
        var replaced = new WeakReference(subject.Next);
        subject.Next = new Chained { Rank = 4 };
        return replaced;
    }

    [TestMethod]
    public void AnObjectAReferenceNoLongerHoldsIsLetGoThoughTheReferenceWasReplacedInsideABranchNotTaken()
    {
        var subject = Chain();
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var observation = observer.Observe(chained => chained.Rank > 0 ? chained.Next!.Rank : 0, subject);
        Assert.AreEqual(1, observation.Evaluation.Result);
        subject.Rank = 0;
        var replaced = ReplaceNext(subject);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(replaced.IsAlive, "an observation kept alive an object a reference no longer held, the reference having been replaced inside a branch its last evaluation did not take");
        subject.Rank = 1;
        Assert.AreEqual(4, observation.Evaluation.Result, "an observation did not hold what the reference held once the branch was taken again");
        subject.Next!.Rank = 6;
        Assert.AreEqual(6, observation.Evaluation.Result, "an observation did not follow the object the reference held once the branch was taken again");
    }

    [TestMethod]
    public void AnObservationFollowsWhatItReadsThroughThoughItsBranchIsTakenAgainWhileItLetsGoOfWhatItHeldThere()
    {
        var subject = new Chained { Rank = 1, Next = new Chained { Rank = 1 } };
        var next = subject.Next!;
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var observation = observer.Observe(chained => chained.Rank > 0 ? chained.Next!.Rank : 0, subject);
        subject.Rank = 0;
        var taken = 0;
        next.Removing = () =>
        {
            if (Interlocked.Exchange(ref taken, 1) == 0)
                subject.Rank = 1;
        };
        next.Rank = 2;
        next.Removing = null;
        Assert.AreEqual(1, taken, "the observation did not let go of what it was attached to within the branch not taken, so this row did not try what it is for");
        Assert.AreEqual(2, observation.Evaluation.Result, "an observation did not hold what its members held once its branch was taken again");
        next.Rank = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, "an observation did not follow what it read through, its branch having been taken again while it was letting go of what it held there");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObservationFollowsWhatItReadsThroughThoughRemovingItsHandlerThrewAsItLetGo(bool takesTheBranchAgainMeanwhile)
    {
        var subject = new Chained { Rank = 1, Next = new Chained { Rank = 1 } };
        var next = subject.Next!;
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var observation = observer.Observe(chained => chained.Rank > 0 ? chained.Next!.Rank : 0, subject);
        subject.Rank = 0;
        var thrown = 0;
        next.Removing = () =>
        {
            if (Interlocked.Exchange(ref thrown, 1) != 0)
                return;
            if (takesTheBranchAgainMeanwhile)
                subject.Rank = 1;
            throw new InvalidOperationException("removing a handler threw");
        };
        try
        {
            next.Rank = 2;
        }
        catch (InvalidOperationException)
        {
        }
        Assert.AreEqual(1, thrown, "the observation did not let go of what it was attached to within the branch not taken, so this row did not try what it is for");
        subject.Rank = 1;
        Assert.AreEqual(2, observation.Evaluation.Result, "an observation did not hold what its members held once its branch was taken again, the removal of its handler having thrown as it let go");
        next.Rank = 7;
        Assert.AreEqual(7, observation.Evaluation.Result, "an observation did not follow what it read through, the removal of its handler having thrown as it let go");
    }

    [TestMethod]
    public void NothingIsLeftWrongWhereASecondHandlerThrowsAsTheChangeAFirstThrewInFinishesBeingAnnounced()
    {
        var subject = new Chained { Rank = 1, Next = new Chained { Rank = 1 } };
        var next = subject.Next!;
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var following = observer.Observe(chained => chained.Rank > 0 ? chained.Next!.Rank : 0, subject);
        using var beside = observer.Observe(chained => chained.Rank + 100, subject);
        var followingAnnounced = 0;
        var besideAnnounced = 0;
        following.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(following.Evaluation))
                ++followingAnnounced;
        };
        beside.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(beside.Evaluation))
                ++besideAnnounced;
        };
        subject.Rank = 0;
        followingAnnounced = 0;
        besideAnnounced = 0;
        var removed = 0;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        void throwing(object? sender, PropertyChangedEventArgs e) =>
            throw onPurpose.Keep(new NotSupportedException("a handler of the observation threw"));
        next.Removing = () =>
        {
            if (Interlocked.Exchange(ref removed, 1) != 0)
                return;
            following.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>(throwing);
            subject.Rank = 1;
            throw new InvalidOperationException("removing a handler threw");
        };
        Exception? thrown = null;
        try
        {
            next.Rank = 2;
        }
        catch (Exception ex)
        {
            thrown = ex;
        }
        following.PropertyChanged -= throwing;
        Assert.AreEqual(1, removed, "the observation did not let go of what it was attached to within the branch not taken, so this row did not try what it is for");
        Assert.IsNotNull(thrown, "nothing was thrown though two handlers threw");
        Assert.AreEqual(2, following.Evaluation.Result, "an observation did not hold what its members held, two handlers having thrown as one change was announced");
        Assert.AreEqual(101, beside.Evaluation.Result, "an observation beside it did not hold what its members held, two handlers having thrown as one change was announced");
        Assert.AreEqual(1, followingAnnounced, "an observation did not announce what it came to hold, two handlers having thrown as one change was announced");
        Assert.AreEqual(1, besideAnnounced, "an observation beside it did not announce what it came to hold, two handlers having thrown as one change was announced");
        next.Rank = 7;
        subject.Rank = 3;
        Assert.AreEqual(7, following.Evaluation.Result, "an observation did not take a later change, two handlers having thrown as an earlier one was announced");
        Assert.AreEqual(103, beside.Evaluation.Result, "an observation beside it did not take a later change, two handlers having thrown as an earlier one was announced");
        Assert.AreEqual(2, followingAnnounced, "an observation did not announce a later change, two handlers having thrown as an earlier one was announced");
        Assert.AreEqual(2, besideAnnounced, "an observation beside it did not announce a later change, two handlers having thrown as an earlier one was announced");
    }

    [TestMethod]
    public void AGraphObservationDoesNotEvaluateForAMemberItsLastEvaluationDidNotRead()
    {
        var element = new Conditional { A = true };
        var observer = ExpressionObserverHelpers.Create(false);
        using var observation = observer.Observe(conditional => conditional.A && conditional.B, element);
        Assert.AreNotEqual(0, observer.CachedObservableExpressions, "the observation was not built by the graph, so this row does not try what it is for");
        var announced = 0;
        observation.PropertyChanged += (sender, e) => ++announced;
        element.A = false;
        var reads = element.AReads;
        announced = 0;
        element.B = true;
        Assert.AreEqual(reads, element.AReads, "a graph observation evaluated for a change of a member its last evaluation did not read");
        Assert.AreEqual(0, announced, "a graph observation announced something for a change of a member its last evaluation did not read");
        element.A = true;
        Assert.IsTrue(observation.Evaluation.Result, "a graph observation did not hold what its members held once it read them again");
    }

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryOverGraphObservationsDoesNotEvaluateForAMemberTheLastEvaluationForItsElementDidNotRead(string kind)
    {
        var element = new Conditional { A = true };
        var source = new ObservableRangeCollection<Conditional>(new[] { element, new Conditional() });
        var expressionObserver = ExpressionObserverHelpers.Create(false);
        using var sourceQuery = new CollectionObserver(expressionObserver).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        using ((IDisposable)query)
        {
            Assert.AreNotEqual(0, expressionObserver.CachedObservableExpressions, "the query's observations were not built by the graph, so this row does not try what it is for");
            var announced = 0;
            void announcing(object? sender, NotifyCollectionChangedEventArgs e) =>
                ++announced;
            ((INotifyCollectionChanged)query).CollectionChanged += announcing;
            element.A = false;
            var reads = element.AReads;
            announced = 0;
            element.B = true;
            Assert.AreEqual(reads, element.AReads, "a query over graph observations evaluated for a change of a member the last evaluation for its element did not read");
            Assert.AreEqual(0, announced, "a query over graph observations announced something for a change of a member the last evaluation for its element did not read");
            element.A = true;
            ((INotifyCollectionChanged)query).CollectionChanged -= announcing;
            var held = kind switch
            {
                "where" => query.Cast<Conditional>().SequenceEqual(new[] { element }),
                "select" => query.Cast<bool>().SequenceEqual(new[] { true, false }),
                _ => query.Cast<Conditional>().Last() == element
            };
            Assert.IsTrue(held, "a query over graph observations did not hold what its element held once its members were read again");
        }
    }

    [TestMethod]
    public void AGraphObservationHoldsAChangeMadeToAMemberWhileItIsFirstReadingIt()
    {
        var element = new Conditional();
        var observer = ExpressionObserverHelpers.Create(false);
        using var observation = observer.Observe(conditional => conditional.A && conditional.B, element);
        Assert.AreNotEqual(0, observer.CachedObservableExpressions, "the observation was not built by the graph, so this row does not try what it is for");
        element.ArmB();
        var entering = Task.Run(() => element.A = true);
        Assert.IsTrue(element.ReadingB.Wait(patience), "the member behind the operand was never read");
        var changing = Task.Run(() => element.B = true);
        changing.Wait(TimeSpan.FromSeconds(1));
        element.ReleasedB.Set();
        Assert.IsTrue(entering.Wait(patience), "the change which had the operand entered never finished");
        Assert.IsTrue(changing.Wait(patience), "the change of the member behind the operand never finished");
        Assert.IsTrue(observation.Evaluation.Result, "a graph observation did not hold a change made to a member while it was reading that member for the first time");
    }
}
