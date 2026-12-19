namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter, a projection or an ordering told to observe its elements itself does so where its lambda reads a value the observer makes and disposes of for an element, in every evaluation or only where an element takes one side of a condition, and each such value is made once for as long as its element reads it, never read once disposed of, and disposed of once, with no lock of the library held
/// </summary>
[TestClass]
[DoNotParallelize]
public class ElementsReadThroughWhatTheirLambdasMake
{
    public abstract class Announcing :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;

        public int Handlers =>
            Volatile.Read(ref handlers)?.GetInvocationList().Length ?? 0;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                PropertyChangedEventHandler? before;
                do
                    before = Volatile.Read(ref handlers);
                while (Interlocked.CompareExchange(ref handlers, before + value, before) != before);
            }
            remove
            {
                PropertyChangedEventHandler? before;
                do
                    before = Volatile.Read(ref handlers);
                while (Interlocked.CompareExchange(ref handlers, before - value, before) != before);
            }
        }

        private protected void Announce(string name) =>
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>
    /// An element which holds a number of its own, announces whether it is to be read by it, and has a trait it announces nothing of, which is read through what the lambda makes
    /// </summary>
    public class Subject(string name, int number) :
        Announcing
    {
        bool isOwner;
        int own = number;
        int trait = number;

        public bool IsOwner
        {
            get => Volatile.Read(ref isOwner);
            set
            {
                Volatile.Write(ref isOwner, value);
                Announce(nameof(IsOwner));
            }
        }

        public string Name { get; } = name;

        public int Own
        {
            get => Volatile.Read(ref own);
            set
            {
                Volatile.Write(ref own, value);
                Announce(nameof(Own));
            }
        }

        /// <summary>
        /// Gets what a value made for the element adds to its trait, which only an element holding it as its contents announces
        /// </summary>
        public virtual int Start { get; set; }

        /// <summary>
        /// Gets the trait, which whoever queries it is told of by <see cref="TraitChanged"/>
        /// </summary>
        public int Trait
        {
            get => Volatile.Read(ref trait);
            set
            {
                Volatile.Write(ref trait, value);
                TraitChanged?.Invoke();
            }
        }

        public event Action? TraitChanged;

        public override string ToString() =>
            Name;
    }

    /// <summary>
    /// An element which is always read by its own number
    /// </summary>
    public sealed class Owner(string name, int number) :
        Subject(name, number);

    /// <summary>
    /// An element which is a collection of the one number a value made for it adds to its trait
    /// </summary>
    public sealed class Collecting(string name, int number) :
        Subject(name, number),
        INotifyCollectionChanged,
        IReadOnlyList<int>
    {
        NotifyCollectionChangedEventHandler? contentsHandlers;
        int start;

        public int ContentsHandlers =>
            Volatile.Read(ref contentsHandlers)?.GetInvocationList().Length ?? 0;

        public int Count =>
            1;

        public override int Start
        {
            get => Volatile.Read(ref start);
            set
            {
                var before = Interlocked.Exchange(ref start, value);
                Volatile.Read(ref contentsHandlers)?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, (object)value, (object)before, 0));
            }
        }

        public int this[int index] =>
            Start;

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                NotifyCollectionChangedEventHandler? before;
                do
                    before = Volatile.Read(ref contentsHandlers);
                while (Interlocked.CompareExchange(ref contentsHandlers, before + value, before) != before);
            }
            remove
            {
                NotifyCollectionChangedEventHandler? before;
                do
                    before = Volatile.Read(ref contentsHandlers);
                while (Interlocked.CompareExchange(ref contentsHandlers, before - value, before) != before);
            }
        }

        public IEnumerator<int> GetEnumerator() =>
            ((IEnumerable<int>)[Start]).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// What a lambda makes to read an element's trait, which announces the trait's changes until it is disposed of
    /// </summary>
    public sealed class Reading :
        Announcing,
        IDisposable
    {
        internal Reading(Reckoner reckoner, Subject subject, int start)
        {
            this.reckoner = reckoner;
            this.start = start;
            Subject = subject;
            subject.TraitChanged += OnTraitChanged;
        }

        int disposals;
        readonly Reckoner reckoner;
        readonly int start;

        public int Disposals =>
            Volatile.Read(ref disposals);

        public Subject Subject { get; }

        public int Value
        {
            get
            {
                if (Disposals != 0)
                    Interlocked.Increment(ref reckoner.ReadOnceDisposedOf);
                return Subject.Trait + start;
            }
        }

        public void Dispose()
        {
            Interlocked.Increment(ref disposals);
            Subject.TraitChanged -= OnTraitChanged;
            if (holdsLock())
                Interlocked.Increment(ref reckoner.DisposedOfUnderALock);
            Interlocked.Exchange(ref reckoner.OnNextDisposal, null)?.Invoke();
        }

        void OnTraitChanged() =>
            Announce(nameof(Value));
    }

    /// <summary>
    /// What the lambdas make their values with, which keeps every one
    /// </summary>
    public sealed class Reckoner
    {
        internal int DisposedOfUnderALock;
        internal Action? OnNextDisposal;
        internal int ReadOnceDisposedOf;

        public ConcurrentQueue<Reading> Made { get; } = new();

        [return: DisposeWhenDiscarded]
        public Reading Read(Subject subject, int start)
        {
            var made = new Reading(this, subject, start);
            Made.Enqueue(made);
            return made;
        }

        [return: DisposeWhenDiscarded]
        public Reading ReadContentsOf(Collecting subject)
        {
            var made = new Reading(this, subject, subject[0]);
            Made.Enqueue(made);
            return made;
        }

        /// <summary>
        /// Asserts that what was made for every element is disposed of exactly once, no handler being left on any, where the elements given read through one and the rest through none
        /// </summary>
        public void AssertHeld(IEnumerable<Subject> reading, string when)
        {
            var held = Made.Where(made => made.Disposals == 0).Select(made => made.Subject.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
            Assert.AreEqual(string.Join(", ", reading.Select(subject => subject.Name).Distinct().OrderBy(name => name, StringComparer.Ordinal)), string.Join(", ", held), $"what is held is not one value for each element which reads one {when}");
            Assert.AreEqual(0, Made.Count(made => made.Disposals > 1), $"a value was disposed of more than once {when}");
            Assert.AreEqual(0, Made.Where(made => made.Disposals != 0).Sum(made => made.Handlers), $"a value disposed of is still heard {when}");
            Assert.AreEqual(0, Volatile.Read(ref ReadOnceDisposedOf), $"a value was read once it was disposed of {when}");
            Assert.AreEqual(0, Volatile.Read(ref DisposedOfUnderALock), $"a value was disposed of with a lock of the library held {when}");
        }
    }

    static readonly Func<bool> holdsLock = typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReports")!.GetProperty("HoldsLock", BindingFlags.Static | BindingFlags.NonPublic)!.GetMethod!.CreateDelegate<Func<bool>>();

    /// <summary>
    /// A query over elements read through what the shape's lambda makes, with what it is to hold and which of its elements read through a value
    /// </summary>
    sealed class Play :
        IDisposable
    {
        public Play(string kind, string shape, params Subject[] subjects)
        {
            this.kind = kind;
            this.shape = shape;
            Source = new(subjects);
            Observer = ElementObservation.Observer(true);
            Observer.UnhandledException += (_, e) =>
            {
                Reports.Enqueue(e.Exception);
                e.Handled = true;
            };
            SourceQuery = Observer.ObserveReadOnlyList(Source);
        }

        readonly string kind;
        readonly string shape;
        IDisposable? query;

        public CollectionObserver Observer { get; }

        public Reckoner Reckoner { get; } = new();

        public ConcurrentQueue<Exception> Reports { get; } = new();

        public ObservableRangeCollection<Subject> Source { get; }

        public IObservableCollectionQuery<Subject> SourceQuery { get; }

        public bool ReadsThroughAValue(Subject subject) =>
            shape switch
            {
                "owner by type" => subject is not Owner,
                "owner by flag" => !subject.IsOwner,
                _ => true
            };

        public int Owed(Subject subject) =>
            ReadsThroughAValue(subject) ? subject.Trait + (shape == "contents" ? subject.Start : 0) : subject.Own;

        /// <summary>
        /// The lambda's number for an element, read as a formula reads it: by its own where the element is an owner, and otherwise through a value queried for it
        /// </summary>
        Expression<Func<Subject, int>> Number()
        {
            var reckoner = Reckoner;
            return shape switch
            {
                "owner by type" => subject => subject is Owner ? subject.Own : reckoner.Read(subject, 0).Value,
                "owner by flag" => subject => subject.IsOwner ? subject.Own : reckoner.Read(subject, 0).Value,
                _ => subject => reckoner.ReadContentsOf((Collecting)subject).Value
            };
        }

        public void Build()
        {
            var number = Number();
            var bound = 50;
            Expression<Func<int, bool>> passes = value => value > bound;
            query = kind switch
            {
                "where" => SourceQuery.ObserveWhere(Expression.Lambda<Func<Subject, bool>>(new Substitution(passes.Parameters[0], number.Body).Visit(passes.Body), number.Parameters)),
                "select" => SourceQuery.ObserveSelect(number),
                _ => SourceQuery.ObserveOrderBy(Expression.Lambda<Func<Subject, IComparable>>(Expression.Convert(number.Body, typeof(IComparable)), number.Parameters))
            };
            if (kind == "order by")
                OrderingObservedDirectly.AssertObserves(query, true);
            else
                ElementObservation.AssertObserves(query, true);
        }

        public void AssertIsRight(string when)
        {
            switch (kind)
            {
                case "where":
                    Assert.AreEqual(string.Join(", ", Source.Where(subject => Owed(subject) > 50)), string.Join(", ", (IEnumerable<Subject>)query!), $"the filter does not hold what its source does {when}");
                    break;
                case "select":
                    Assert.AreEqual(string.Join(", ", Source.Select(Owed)), string.Join(", ", (IEnumerable<int>)query!), $"the projection does not hold what its source does {when}");
                    break;
                default:
                    var ordered = ((IEnumerable<Subject>)query!).ToList();
                    Assert.AreEqual(string.Join(", ", Source.Select(subject => subject.Name).OrderBy(name => name, StringComparer.Ordinal)), string.Join(", ", ordered.Select(subject => subject.Name).OrderBy(name => name, StringComparer.Ordinal)), $"the ordering does not hold what its source does {when}");
                    Assert.AreEqual(string.Join(", ", Source.Select(Owed).OrderBy(number => number)), string.Join(", ", ordered.Select(Owed)), $"the ordering is out of order {when}");
                    break;
            }
            Assert.IsNull(query is IObservableCollectionQuery<int> projection ? projection.OperationFault : ((IObservableCollectionQuery<Subject>)query!).OperationFault, $"the query is faulted {when}");
            Assert.AreEqual("", string.Join(" / ", Reports.Select(report => report.Message)), $"something was reported {when}");
            Reckoner.AssertHeld(Source.Where(ReadsThroughAValue), when);
        }

        public void DisposeOfQuery() =>
            query?.Dispose();

        public void Dispose()
        {
            query?.Dispose();
            SourceQuery.Dispose();
        }
    }

    /// <summary>
    /// Makes an element which the shape's lambda can be given
    /// </summary>
    static Subject Make(string shape, string name, int number) =>
        shape == "contents" ? new Collecting(name, number) : new Subject(name, number);

    static Subject MakeOwner(string shape, string name, int number) =>
        shape == "contents" ? new Collecting(name, number) { IsOwner = true } : new Owner(name, number) { IsOwner = true };

    sealed class Substitution(ParameterExpression parameter, Expression by) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == parameter ? by : node;
    }

    /// <summary>
    /// A query read through what its lambda makes follows its elements through changes of what each is read by, through elements leaving, coming back and occurring again, and through a reset, and holds one value for each element which reads one and none for any other
    /// </summary>
    [TestMethod]
    [DataRow("where", "owner by type")]
    [DataRow("select", "owner by type")]
    [DataRow("order by", "owner by type")]
    [DataRow("where", "owner by flag")]
    [DataRow("select", "owner by flag")]
    [DataRow("order by", "owner by flag")]
    [DataRow("where", "contents")]
    [DataRow("select", "contents")]
    [DataRow("order by", "contents")]
    public void AQueryFollowsItsElementsThroughWhatItsLambdaMakes(string kind, string shape)
    {
        var a = Make(shape, "a", 10);
        var b = Make(shape, "b", 60);
        var c = MakeOwner(shape, "c", 30);
        var d = MakeOwner(shape, "d", 70);
        using var play = new Play(kind, shape, a, b, c, d, a);
        play.Build();
        play.AssertIsRight("as it is built");
        a.Trait = 80;
        play.AssertIsRight("once a's trait changes");
        b.Trait = 5;
        c.Own = 90;
        play.AssertIsRight("once b's trait and c's own number change");
        a.IsOwner = true;
        play.AssertIsRight("once a comes to own itself");
        a.Own = 55;
        a.Trait = 20;
        play.AssertIsRight("once a's own number and trait change");
        a.IsOwner = false;
        play.AssertIsRight("once a owns itself no longer");
        a.Trait = 65;
        play.AssertIsRight("once a's trait changes again");
        b.Start = 100;
        play.AssertIsRight("once what b's value is made from changes");
        b.Start = 100;
        play.AssertIsRight("once what b's value is made from is announced and is equal");
        play.Source.RemoveAt(0);
        play.AssertIsRight("once one occurrence of a leaves");
        play.Source.Remove(a);
        play.AssertIsRight("once the last occurrence of a leaves");
        play.Source.Insert(1, a);
        a.Trait = 45;
        play.AssertIsRight("once a comes back");
        play.Source[0] = Make(shape, "e", 52);
        play.AssertIsRight("once b is replaced");
        play.Source.Move(0, 2);
        play.AssertIsRight("once e moves");
        play.Source.Reset([a, b, c]);
        play.AssertIsRight("once the source resets");
        play.Source.Clear();
        play.AssertIsRight("once the source is emptied");
        play.Source.AddRange([a, b, d]);
        play.AssertIsRight("once the source is filled again");
        play.Dispose();
        play.Reckoner.AssertHeld([], "once the query is disposed of");
        Assert.AreEqual(0, new Subject[] { a, b, c, d }.Sum(subject => subject.Handlers + (subject is Collecting collecting ? collecting.ContentsHandlers : 0)), "an element is still heard once the query is disposed of");
    }

    /// <summary>
    /// An element which takes the side of the condition which reads its own number makes no value at all
    /// </summary>
    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementReadByItsOwnNumberMakesNoValue(string kind)
    {
        var owners = Enumerable.Range(0, 20).Select(i => new Owner($"owner {i}", i * 5)).ToArray();
        using var play = new Play(kind, "owner by type", owners);
        play.Build();
        for (var i = 0; i < owners.Length; ++i)
            owners[i].Own = 100 - i * 5;
        play.AssertIsRight("once every owner's number changes");
        Assert.AreEqual(0, play.Reckoner.Made.Count, "values were made for elements which read none");
    }

    /// <summary>
    /// One thread changes the source while another changes the elements, the arms they take and their traits: at rest the query is right, and no value is read once disposed of, held for an element which reads none, or disposed of twice
    /// </summary>
    [TestMethod]
    [DataRow("where", "owner by type")]
    [DataRow("select", "owner by type")]
    [DataRow("order by", "owner by type")]
    [DataRow("where", "owner by flag")]
    [DataRow("select", "owner by flag")]
    [DataRow("order by", "owner by flag")]
    [DataRow("where", "contents")]
    [DataRow("select", "contents")]
    [DataRow("order by", "contents")]
    public void TwoThreadsLeaveAQueryReadThroughWhatItsLambdaMakesRight(string kind, string shape)
    {
        var changedWhileTheSourceWas = 0;
        for (var seed = 1; seed <= 25; ++seed)
        {
            var isSourceDone = false;
            var pool = Enumerable.Range(0, 8).Select(i => i % 4 == 3 ? MakeOwner(shape, $"s{i}", i * 10) : Make(shape, $"s{i}", i * 10)).ToArray();
            using var play = new Play(kind, shape, pool[..5]);
            play.Build();
            using var start = new Barrier(2);
            void ChangeSource()
            {
                var random = new Random(seed);
                start.SignalAndWait();
                for (var i = 0; i < 300; ++i)
                    switch (random.Next(8))
                    {
                        case 0 or 1 or 2 when play.Source.Count < 12:
                            play.Source.Insert(random.Next(play.Source.Count + 1), pool[random.Next(pool.Length)]);
                            break;
                        case 3 or 4 when play.Source.Count > 0:
                            play.Source.RemoveAt(random.Next(play.Source.Count));
                            break;
                        case 5 when play.Source.Count > 0:
                            play.Source[random.Next(play.Source.Count)] = pool[random.Next(pool.Length)];
                            break;
                        case 6 when play.Source.Count > 1:
                            play.Source.Move(random.Next(play.Source.Count), random.Next(play.Source.Count));
                            break;
                        case 7 when random.Next(5) == 0:
                            play.Source.Reset([.. Enumerable.Range(0, random.Next(6)).Select(_ => pool[random.Next(pool.Length)])]);
                            break;
                    }
            }
            void ChangeElements()
            {
                var random = new Random(~seed);
                start.SignalAndWait();
                for (var after = 0; after < 50;)
                {
                    if (Volatile.Read(ref isSourceDone))
                        ++after;
                    else
                        ++changedWhileTheSourceWas;
                    var subject = pool[random.Next(pool.Length)];
                    switch (random.Next(4))
                    {
                        case 0:
                            subject.IsOwner = !subject.IsOwner;
                            break;
                        case 1:
                            subject.Own = random.Next(100);
                            break;
                        case 2:
                            subject.Start = random.Next(3);
                            break;
                        default:
                            subject.Trait = random.Next(100);
                            break;
                    }
                }
            }
            var changing = Task.Factory.StartNew(ChangeElements, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            try
            {
                ChangeSource();
            }
            finally
            {
                Volatile.Write(ref isSourceDone, true);
            }
            Assert.IsTrue(changing.Wait(TimeSpan.FromSeconds(60)), $"seed {seed}: the elements' thread never finished");
            play.AssertIsRight($"at rest, seed {seed}");
            play.Dispose();
            play.Reckoner.AssertHeld([], $"once the query is disposed of, seed {seed}");
        }
        Assert.IsTrue(changedWhileTheSourceWas > 25 * 20, $"the elements were changed only {changedWhileTheSourceWas} times while the source was, so this row does not try what it is for");
    }

    /// <summary>
    /// A value whose disposal waits for another thread, which is changing the source or an element as it is waited for, is disposed of: however it is let go of, nothing the other thread needs is held
    /// </summary>
    [TestMethod]
    [DataRow("where", "replacement", "source")]
    [DataRow("where", "replacement", "element")]
    [DataRow("where", "arm left", "source")]
    [DataRow("where", "arm left", "element")]
    [DataRow("where", "element leaving", "source")]
    [DataRow("where", "element leaving", "element")]
    [DataRow("where", "reset", "source")]
    [DataRow("where", "reset", "element")]
    [DataRow("where", "disposal", "source")]
    [DataRow("where", "disposal", "element")]
    [DataRow("select", "replacement", "source")]
    [DataRow("select", "replacement", "element")]
    [DataRow("select", "arm left", "source")]
    [DataRow("select", "arm left", "element")]
    [DataRow("select", "element leaving", "source")]
    [DataRow("select", "element leaving", "element")]
    [DataRow("select", "reset", "source")]
    [DataRow("select", "reset", "element")]
    [DataRow("select", "disposal", "source")]
    [DataRow("select", "disposal", "element")]
    [DataRow("order by", "replacement", "source")]
    [DataRow("order by", "replacement", "element")]
    [DataRow("order by", "arm left", "source")]
    [DataRow("order by", "arm left", "element")]
    [DataRow("order by", "element leaving", "source")]
    [DataRow("order by", "element leaving", "element")]
    [DataRow("order by", "reset", "source")]
    [DataRow("order by", "reset", "element")]
    [DataRow("order by", "disposal", "source")]
    [DataRow("order by", "disposal", "element")]
    public void AValueWhoseDisposalWaitsForAnotherThreadIsDisposedOf(string kind, string letGoBy, string otherChanges)
    {
        var shape = letGoBy == "replacement" ? "contents" : "owner by flag";
        var a = Make(shape, "a", 60);
        var b = Make(shape, "b", 10);
        using var play = new Play(kind, shape, a, b);
        play.Build();
        play.AssertIsRight("as it is built");
        bool? finished = null;
        Task? other = null;
        play.Reckoner.OnNextDisposal = () =>
        {
            other = Task.Factory.StartNew(() =>
            {
                if (otherChanges == "source")
                    play.Source.Add(Make(shape, "arriving", 70));
                else
                    b.Trait = 80;
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            finished = other.Wait(TimeSpan.FromSeconds(5));
        };
        switch (letGoBy)
        {
            case "replacement":
                a.Start = 5;
                break;
            case "arm left":
                a.IsOwner = true;
                break;
            case "element leaving":
                play.Source.RemoveAt(0);
                break;
            case "reset":
                play.Source.Reset([b]);
                break;
            default:
                play.DisposeOfQuery();
                break;
        }
        Assert.IsNotNull(finished, "nothing was disposed of, so this row does not try what it is for");
        Assert.IsTrue(other!.Wait(TimeSpan.FromSeconds(10)), "the other thread never finished");
        Assert.IsTrue(finished.Value, "the other thread could not finish while the disposal waited for it");
        if (letGoBy == "disposal")
            play.Reckoner.AssertHeld([], "once nothing reads through a value");
        else
            play.AssertIsRight("once the value is disposed of");
    }
}
