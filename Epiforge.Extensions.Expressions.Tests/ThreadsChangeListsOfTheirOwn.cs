namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Two threads of one observer each change a list of their own at once, and meanwhile make and let go of equal queries over a third list, which nobody changes
/// </summary>
[TestClass]
public class ThreadsChangeListsOfTheirOwn
{
    [ThreadStatic]
    static Action? asked;

    static int timesAsked;

    static readonly TimeSpan patience = TimeSpan.FromSeconds(20);

    readonly CollectionObserver observer = new();
    readonly ObservableCollection<int>[] own = [[], []];
    readonly IObservableCollectionQuery<int>[] ownQueries;
    readonly ObservableCollection<Person> people = [new() { Age = 30 }, new() { Age = 10 }, new() { Age = 50 }];
    readonly List<Exception> thrown = [];

    public ThreadsChangeListsOfTheirOwn()
    {
        ownQueries = Array.ConvertAll(own, list =>
        {
            using var all = observer.ObserveReadOnlyList(list);
            return all.ObserveWhere(number => number > 0);
        });
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (thrown)
                thrown.Add(e.Exception);
        };
    }

    IObservableCollectionQuery<Person> Adults()
    {
        using var all = observer.ObserveReadOnlyList(people);
        return all.ObserveWhere(person => IsAdult(person.Age));
    }

    /// <summary>
    /// Has the third list change when all is quiet, and yields how often each new age was looked at
    /// </summary>
    int AssertTheyFollow(params IObservableCollectionQuery<Person>[] those)
    {
        timesAsked = 0;
        people[1].Age += 20;
        var times = timesAsked;
        people.Add(new() { Age = 70 });
        people.RemoveAt(0);
        foreach (var query in those)
            Assert.AreEqual(string.Join(' ', people.Where(person => person.Age >= 18).Select(person => person.Age)), string.Join(' ', query.Select(person => person.Age)));
        return times;
    }

    void AssertNothingIsLeft()
    {
        foreach (var query in ownQueries)
            query.Dispose();
        Assert.IsEmpty(thrown);
        Assert.AreEqual(0, observer.QueriesHeld);
        Assert.IsTrue(people.All(person => !person.IsHeard));
    }

    static bool IsAdult(int age)
    {
        Interlocked.Increment(ref timesAsked);
        asked?.Invoke();
        return age >= 18;
    }

    /// <summary>
    /// Has two threads act at once, each in a handler of a change of its own list unless it is to be quiet
    /// </summary>
    void Together(bool isSecondQuiet, Action first, Action second)
    {
        var acts = new[] { first, second };
        var threads = Enumerable.Range(0, 2).Select(which => Task.Factory.StartNew(() =>
        {
            if (which == 1 && isSecondQuiet)
            {
                acts[1]();
                return;
            }
            Exception? failure = null;
            void Act(object? sender, NotifyCollectionChangedEventArgs e)
            {
                try
                {
                    acts[which]();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            }
            ownQueries[which].CollectionChanged += Act;
            own[which].Add(1);
            ownQueries[which].CollectionChanged -= Act;
            if (failure is not null)
                ExceptionDispatchInfo.Capture(failure).Throw();
            Assert.HasCount(own[which].Count, ownQueries[which]);
        }, TaskCreationOptions.LongRunning)).ToArray();
        Task.WaitAll(threads);
    }

    static void Wait(ManualResetEventSlim signal) =>
        Assert.IsTrue(signal.Wait(patience), "one kept the other waiting");

    /// <summary>
    /// Neither finds the query of the other, since both are being built once both changes are told, and one of the two is kept for both
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndMakeEqualQueriesAtOnce(bool isSecondQuiet)
    {
        using var met = new Barrier(2);
        var made = new IObservableCollectionQuery<Person>[2];
        void Make(int which)
        {
            Assert.IsTrue(met.SignalAndWait(patience), "one kept the other waiting");
            asked = () =>
            {
                asked = null;
                Assert.IsTrue(met.SignalAndWait(patience), "one kept the other waiting");
            };
            made[which] = Adults();
        }
        Together(isSecondQuiet, () => Make(0), () => Make(1));
        Assert.AreEqual(1, AssertTheyFollow(made));
        made[0].Dispose();
        Assert.AreEqual(1, AssertTheyFollow(made[1]));
        made[1].Dispose();
        AssertNothingIsLeft();
    }

    /// <summary>
    /// One lets go of the last while the other builds an equal one, or right before it asks; what was let go of is taken down when neither changes anything, whoever ends last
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
    public void AndOneMakesWhatTheOtherIsTheLastToLeave(bool isSecondQuiet, bool isFoundFirst, bool endsLast)
    {
        using ManualResetEventSlim hasFound = new(), hasLeft = new(), hasMade = new();
        var last = Adults();
        IObservableCollectionQuery<Person> made = null!;
        IObservableCollectionQuery<Person>? found = null;
        Together(isSecondQuiet, () =>
        {
            if (isFoundFirst)
                Wait(hasFound);
            last.Dispose();
            hasLeft.Set();
            if (endsLast)
                Wait(hasMade);
        }, () =>
        {
            if (isFoundFirst)
                found = Adults();
            hasFound.Set();
            Wait(hasLeft);
            made = Adults();
            hasMade.Set();
            found?.Dispose();
        });
        Assert.AreEqual(1, AssertTheyFollow(made));
        using (var another = Adults())
            Assert.AreEqual(1, AssertTheyFollow(made, another));
        made.Dispose();
        AssertNothingIsLeft();
    }

    /// <summary>
    /// One is made anew while an element of the third list is just being told that nobody hears it any more
    /// </summary>
    [NotByTheGraph("The graph has whoever makes a part wait while another thread lets go of it")]
    [TestMethod]
    public void AndOneMakesWhatTheOtherIsJustTakingDown()
    {
        using ManualResetEventSlim isLeaving = new(), hasMade = new();
        var last = Adults();
        IObservableCollectionQuery<Person> made = null!;
        Person.Leaving.Value = () =>
        {
            Person.Leaving.Value = null;
            isLeaving.Set();
            Wait(hasMade);
        };
        var making = Task.Factory.StartNew(() =>
        {
            Person.Leaving.Value = null;
            Wait(isLeaving);
            made = Adults();
            hasMade.Set();
        }, TaskCreationOptions.LongRunning);
        last.Dispose();
        making.Wait();
        Assert.AreEqual(1, AssertTheyFollow(made));
        made.Dispose();
        AssertNothingIsLeft();
    }

    sealed class Person :
        INotifyPropertyChanged
    {
        internal static readonly ThreadLocal<Action?> Leaving = new();

        PropertyChangedEventHandler? heard;

        internal bool IsHeard =>
            heard is not null;

        public int Age
        {
            get;
            set
            {
                field = value;
                heard?.Invoke(this, new(nameof(Age)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    heard += value;
            }
            remove
            {
                Leaving.Value?.Invoke();
                lock (this)
                    heard -= value;
            }
        }
    }
}
