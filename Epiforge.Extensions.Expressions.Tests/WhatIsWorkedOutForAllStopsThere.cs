namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A lambda works something out of what it captured, which is the same for all elements: once that comes out as before, no other element is read again
/// </summary>
[TestClass]
public class WhatIsWorkedOutForAllStopsThere
{
    public WhatIsWorkedOutForAllStopsThere()
    {
        clock = new();
        tasks = new(Enumerable.Range(0, 100).Select(due => new Work { Due = due, Id = due }));
        all = observer.ObserveReadOnlyList(tasks);
    }

    readonly IObservableCollectionQuery<Work> all;
    readonly Clock clock;
    readonly Desk desk = new();
    readonly CollectionObserver observer = new();
    readonly ObservableCollection<Work> tasks;

    object Ask(string kind, IObservableCollectionQuery<Work> all) =>
        kind switch
        {
            "a filter" => all.ObserveWhere(work => work.Due > clock.Hour / 24),
            "a projection" => all.ObserveSelect(work => work.Due - clock.Hour / 24),
            "an ordering" => all.ObserveOrderBy(work => work.Due % (clock.Hour / 24 + 7)),
            "a flattening" => all.ObserveSelectMany(work => work.PartsFrom(clock.Hour / 24)),
            "groups" => all.ObserveGroupBy(work => work.Due > clock.Hour / 24),
            "a sum" => all.ObserveSum(work => work.Due * (clock.Hour / 24)),
            "the greatest" => all.ObserveMax(work => work.Due % (clock.Hour / 24 + 7)),
            "a filter by a method" => all.ObserveWhere(work => work.Due > Clock.DayOf(clock.Hour)),
            "a filter by a method within others" => all.ObserveWhere(work => work.Due > Math.Abs(Clock.DayOf(clock.Hour) - Clock.DayOf(clock.Hour + 0))),
            "a filter by nested invocations" => all.ObserveWhere(ByNestedInvocations()),
            "a filter which reads something else for each" => all.ObserveWhere(work => work.Due > clock.Hour / 24 && work.Owner == desk.Owner),
            "a filter beside something it makes" => all.ObserveWhere(work => work.Due > clock.Hour / 24 && Made.Of(work.Id, 0).Id >= 0),
            "a projection of what it makes" => all.ObserveSelect(work => Made.Of(work.Due, clock.Hour / 24)),
            "a sum beside something it makes" => all.ObserveSum(work => work.Due * (clock.Hour / 24) + Made.Of(work.Id, 0).Id),
            "a flattening of what it makes" => all.ObserveSelectMany(work => Made.Of(work.Due, clock.Hour / 24)),
            "one of several parts" => all.ObserveWhere(work => work.Due > 90 && work.Due > clock.Hour / 24),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    [TestMethod]
    [DataRow("a filter")]
    [DataRow("a projection")]
    [DataRow("an ordering")]
    [DataRow("a flattening")]
    [DataRow("groups")]
    [DataRow("a sum")]
    [DataRow("the greatest")]
    [DataRow("a filter by a method")]
    [DataRow("a filter by a method within others")]
    [DataRow("a filter by nested invocations")]
    [DataRow("a filter which reads something else for each")]
    [DataRow("a filter beside something it makes")]
    [DataRow("a projection of what it makes")]
    [DataRow("a sum beside something it makes")]
    [DataRow("a flattening of what it makes")]
    [DataRow("one of several parts")]
    public void NoOtherElementIsRead(string kind)
    {
        foreach (var more in new[] { 0, 1_900 })
        {
            for (var i = 0; i < more; ++i)
                tasks.Add(new() { Due = i % 100 });
            using var asked = (IDisposable)Ask(kind, all);
            Work.Reads = 0;
            clock.Hour = 5;
            clock.Hour = 6;
            Assert.IsLessThanOrEqualTo(4, Work.Reads);
            tasks[95].Due = 1000;
            Work.Reads = 0;
            clock.Hour = 7;
            Assert.IsLessThanOrEqualTo(2, Work.Reads);
        }
    }

    /// <summary>
    /// Whether the day turns or not, each kind of query shows what a new one of another observer does
    /// </summary>
    [TestMethod]
    [DataRow("a filter")]
    [DataRow("a projection")]
    [DataRow("an ordering")]
    [DataRow("a flattening")]
    [DataRow("groups")]
    [DataRow("a sum")]
    [DataRow("the greatest")]
    [DataRow("a filter by a method")]
    [DataRow("a filter by a method within others")]
    [DataRow("a filter by nested invocations")]
    [DataRow("a filter which reads something else for each")]
    [DataRow("a filter beside something it makes")]
    [DataRow("a projection of what it makes")]
    [DataRow("a sum beside something it makes")]
    [DataRow("a flattening of what it makes")]
    [DataRow("one of several parts")]
    public void TheDayTurnsForEveryKind(string kind)
    {
        using var asked = (IDisposable)Ask(kind, all);
        var shown = new HashSet<string>();
        foreach (var hour in new[] { 5, 23, 24, 25, 24 * 40, 24 * 40 + 1, 24 * 95, 24 * 41, 3 })
        {
            clock.Hour = hour;
            tasks[hour % 100].Due = hour % 90;
            using var anew = (IDisposable)Ask(kind, new CollectionObserver().ObserveReadOnlyList(tasks));
            Assert.AreEqual(Shown(anew), Shown(asked), $"{hour}");
            shown.Add(Shown(asked));
        }
        Assert.IsGreaterThan(1, shown.Count);
    }

    /// <summary>
    /// What each element reads of the object is read again, though what they have in common reads that object too and is as before
    /// </summary>
    [TestMethod]
    public void WhatEachReadsOfTheSameObjectIsRead()
    {
        using var shown = all.ObserveWhere(work => work.Due > clock.Hour / 24 && work.Due != clock.Skipped);
        foreach (var skipped in new[] { 0, 7, 50, 99 })
        {
            clock.Hour = skipped % 24;
            clock.Skipped = skipped;
            CollectionAssert.AreEqual(tasks.Where(work => work.Due > 0 && work.Due != skipped).ToList(), shown.ToList());
        }
    }

    static string Shown(object? asked) =>
        asked switch
        {
            IObservableScalarQuery<int> number => $"{number.Evaluation.Result}",
            Work work => $"{work.Due}",
            Made made => $"{made.Id} on {made.Day}",
            System.Collections.IEnumerable those => $"[{string.Join(" ", those.Cast<object>().Select(Shown))}]",
            _ => $"{asked}"
        };

    /// <summary>
    /// work => work.Due > (day => day * 1)((hour => Clock.DayOf(hour))((() => clock.Hour)())), as a program writes it which puts lambdas together
    /// </summary>
    Expression<Func<Work, bool>> ByNestedInvocations()
    {
        Expression<Func<Work, int>> due = work => work.Due;
        Expression<Func<int>> hour = () => clock.Hour;
        Expression<Func<int, int>> dayOf = hour => Clock.DayOf(hour);
        Expression<Func<int, int>> same = day => Math.Abs(day);
        return Expression.Lambda<Func<Work, bool>>(Expression.GreaterThan(due.Body, Expression.Invoke(same, Expression.Invoke(dayOf, Expression.Invoke(hour)))), due.Parameters);
    }

    /// <summary>
    /// While a handler runs, an element changes, and the clock goes on within the day
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementWhichChangedAtTheSameTimeIsReadAgain(bool isClockFirst)
    {
        using var late = all.ObserveWhere(work => work.Due > clock.Hour / 24);
        var isToChange = true;
        late.CollectionChanged += (_, _) =>
        {
            if (!isToChange)
                return;
            isToChange = false;
            if (isClockFirst)
                clock.Hour = 2;
            tasks[50].Due = -1;
            if (!isClockFirst)
                clock.Hour = 2;
        };
        tasks[60].Due = -1;
        Assert.HasCount(97, late);
    }

    /// <summary>
    /// What an element didn't get to which was read to spare the others is heard all the same, also if it changes while the clock goes on
    /// </summary>
    [TestMethod]
    public void WhatIsReadForEachIsHeardAfterwards()
    {
        using var mine = all.ObserveWhere(work => work.Due > clock.Hour / 24 && work.Owner == desk.Owner);
        Assert.HasCount(99, mine);
        clock.Hour = 1;
        clock.Hour = 2;
        desk.Owner = new();
        Assert.IsEmpty(mine);
        clock.Hour = 3;
        desk.Owner = null;
        Assert.HasCount(99, mine);
        var isToChange = true;
        mine.CollectionChanged += (_, _) =>
        {
            if (!isToChange)
                return;
            isToChange = false;
            desk.Owner = new();
            clock.Hour = 4;
        };
        tasks[60].Due = -1;
        Assert.IsEmpty(mine);
    }

    [TestMethod]
    public void NestedInvocationsAreFollowed()
    {
        using var late = all.ObserveWhere(ByNestedInvocations());
        foreach (var hour in new[] { 5, 24, 30, 24 * 50, 24 * 50 + 1, 3 })
        {
            clock.Hour = hour;
            Assert.HasCount(Math.Max(0, 99 - hour / 24), late, $"{hour}");
        }
    }

    [TestMethod]
    public void AnotherDayIsFollowed()
    {
        using var late = all.ObserveWhere(work => work.Due > clock.Hour / 24);
        foreach (var hour in new[] { 5, 24, 30, 24 * 50, 24 * 50 + 1, 3 })
        {
            clock.Hour = hour;
            Assert.HasCount(Math.Max(0, 99 - hour / 24), late, $"{hour}");
        }
    }

    /// <summary>
    /// The clock doesn't say that it changed, one element is read by the new day, and then the clock goes back and says so
    /// </summary>
    [TestMethod]
    public void AnElementReadMeanwhileIsReadAgain()
    {
        using var late = all.ObserveWhere(work => work.Due > clock.Hour / 24);
        clock.SetSilently(24 * 90);
        tasks[60].Due = 61;
        clock.Hour = 0;
        CollectionAssert.AreEqual(tasks.Where(work => work.Due > 0).ToList(), late.ToList());
    }

    /// <summary>
    /// What is made for each day is made and disposed of in the order of the elements, and none is disposed of while it is shown or being told of
    /// </summary>
    [TestMethod]
    public void WhatIsMadeAnewIsDisposedOfInOrder()
    {
        using var shown = all.ObserveSelect(work => Made.Of(work.Due, clock.Hour / 24));
        var wasDisposedOfEarly = false;
        shown.CollectionChanged += (_, e) => wasDisposedOfEarly |= shown.Any(made => made.IsDisposedOf) || (e.OldItems?.Cast<Made>().Any(made => made.IsDisposedOf) ?? false);
        Made.Log.Clear();
        clock.Hour = 1;
        Assert.IsEmpty(Made.Log);
        clock.Hour = 24;
        CollectionAssert.AreEqual((string[])[.. Enumerable.Range(0, 100).Select(id => $"made {id} on 1"), .. Enumerable.Range(0, 100).Select(id => $"gone {id} on 0")], Made.Log);
        Assert.IsFalse(wasDisposedOfEarly);
    }

    /// <summary>
    /// The element which is read to spare the others changes itself at the same time
    /// </summary>
    [NotByTheGraph("The graph disposes of what a lambda made during the change")]
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhatIsMadeIsNotDisposedOfWhileItIsShown(bool isClockFirst)
    {
        using var shown = all.ObserveSelect(work => Made.Of(work.Due, clock.Hour / 24));
        var (isToChange, wasDisposedOfEarly) = (true, false);
        shown.CollectionChanged += (_, e) =>
        {
            wasDisposedOfEarly |= shown.Any(made => made.IsDisposedOf) || (e.OldItems?.Cast<Made>().Any(made => made.IsDisposedOf) ?? false);
            if (!isToChange)
                return;
            isToChange = false;
            if (isClockFirst)
                clock.Hour = 2;
            for (var i = 98; i >= 0; i -= 7)
                tasks[i].Due += 1000;
            if (!isClockFirst)
                clock.Hour = 2;
        };
        Made.Log.Clear();
        tasks[60].Due = 700;
        Assert.IsFalse(wasDisposedOfEarly);
        CollectionAssert.AreEqual(tasks.Select(work => work.Due).ToList(), shown.Select(made => made.Id).ToList());
        CollectionAssert.AreEqual((string[])["gone 60 on 0", .. Enumerable.Range(0, 100).Where(id => id % 7 == 0).Select(id => $"gone {id} on 0")], Made.Log.Where(line => line.StartsWith("gone")).ToList());
    }

    /// <summary>
    /// What the elements are made from is another each time, though the day is the same, so reading one to spare the others makes another for it
    /// </summary>
    [TestMethod]
    [DataRow("a projection")]
    [DataRow("a flattening")]
    [DataRow("groups")]
    [DataRow("a dictionary")]
    [DataRow("the greatest")]
    public void WhatIsMadeFromSomethingNewEachTimeIsNotDisposedOfWhileItIsShown(string kind)
    {
        using var others = kind == "a flattening" ? all.ObserveSelectMany(work => Made.From(Words(work), clock.Hour / 24)) : null;
        using var shown = kind == "a projection" ? all.ObserveSelect(work => Made.From(Words(work), clock.Hour / 24)) : null;
        using var groups = kind == "groups" ? all.ObserveGroupBy(work => Made.From(Words(work), clock.Hour / 24)) : null;
        using var days = kind == "a dictionary" ? all.ObserveToDictionary(work => work.Id + clock.Hour / 24, work => Made.From(Words(work), 0)) : null;
        using var greatest = kind == "the greatest" ? all.ObserveMaxBy(work => Made.From(Words(work), clock.Hour / 24).Id) : null;
        var wasDisposedOfEarly = false;
        int early() =>
            (shown?.Count(made => made.IsDisposedOf) ?? 0) + (groups?.Count(group => group.Key.IsDisposedOf) ?? 0) + (days?.Count(pair => pair.Value.IsDisposedOf) ?? 0);
        shown?.CollectionChanged += (_, _) => wasDisposedOfEarly |= early() > 0;
        foreach (var hour in new[] { 1, 2, 24, 25 })
        {
            Made.Log.Clear();
            clock.Hour = hour;
            Assert.AreEqual(0, early(), $"{hour}");
            Assert.AreEqual(Made.Log.Count(line => line.StartsWith("made")), Made.Log.Count(line => line.StartsWith("gone")), $"{hour}");
        }
        Assert.IsFalse(wasDisposedOfEarly);
        if (greatest is not null)
            Assert.AreSame(tasks[99], greatest.Evaluation.Result);
        if (others is not null)
            Assert.HasCount(200, others);
    }

    static int[] Words(Work work) =>
        [work.Id];

    /// <summary>
    /// A handler which hears an element before the engine does has the clock go on
    /// </summary>
    [TestMethod]
    [DataRow(7)]
    [DataRow(-1)]
    public void WhatAnElementShowsIsNotDisposedOfBeforeItIsHeard(int due)
    {
        Expression<Func<Work, Made>> way = work => Made.Late(work.Due, clock.Hour / 24);
        way = way.Update(Expression.TryCatch(way.Body, Expression.Catch(typeof(ArgumentOutOfRangeException), Expression.Call(typeof(Made).GetMethod(nameof(Made.Of))!, Expression.Constant(due), Expression.Constant(0)))), way.Parameters);
        IObservableCollectionQuery<Made>? shown = null;
        var early = 0;
        tasks[0].PropertyChanged += (_, _) =>
        {
            ++clock.Hour;
            early += shown?.Count(made => made.IsDisposedOf) ?? 0;
        };
        using var query = shown = new CollectionObserver().ObserveReadOnlyList(tasks).ObserveSelect(way);
        tasks[0].Due = due;
        Assert.AreEqual((0, due), (early, shown[0].Id));
    }

    /// <summary>
    /// A method is given an object by each element, which is also what all have in common, and that says all of it changed
    /// </summary>
    [TestMethod]
    public void AMethodIsAskedAgainWhenAllOfAnObjectChanged()
    {
        foreach (var task in tasks)
            task.Owner = clock;
        using var shown = all.ObserveSelect(work => Clock.HourOf(work.Owner) + clock.Divisor);
        clock.SetSilently(5);
        clock.TellAll();
        Assert.IsTrue(shown.All(hour => hour == 5));
    }

    /// <summary>
    /// The only element which got to the clock leaves, and others do from then on
    /// </summary>
    [TestMethod]
    public void WhoeverGotThereMayLeave()
    {
        using var late = all.ObserveWhere(work => work.IsOpen && work.Due > clock.Hour / 24);
        tasks[70].IsOpen = true;
        clock.Hour = 1;
        tasks[80].IsOpen = true;
        tasks.RemoveAt(70);
        clock.Hour = 2;
        clock.Hour = 24 * 90;
        Assert.IsEmpty(late);
        clock.Hour = 3;
        Assert.HasCount(1, late);
        clock.Hour = 24 * 90;
        Assert.IsEmpty(late);
    }

    [NotByTheGraph("The graph asks a method again only when something it is given changed")]
    [TestMethod]
    public void WhatIsReadForEachIsReadForEach()
    {
        using var late = all.ObserveWhere(work => work.Due > clock.Hour / 24 + 200 || clock.IsPast(work.Due));
        clock.Hour = 3;
        Assert.HasCount(3, late);
        clock.Hour = 5;
        Assert.HasCount(5, late);
    }

    [TestMethod]
    public void AFaultEndsWithTheDay()
    {
        using var late = all.ObserveWhere(work => work.Due / (clock.Hour / 24) > 1);
        Assert.IsNotNull(late.OperationFault);
        clock.Hour = 1;
        Assert.IsNotNull(late.OperationFault);
        clock.Hour = 24;
        Assert.IsNull(late.OperationFault);
        Assert.HasCount(98, late);
        clock.Hour = 2;
        Assert.IsNotNull(late.OperationFault);
    }

    /// <summary>
    /// One is as late as the other by <see cref="DateTimeOffset.Equals(DateTimeOffset)" />, but not by its hour
    /// </summary>
    [TestMethod]
    public void EqualOnesMayDiffer()
    {
        using var hours = all.ObserveWhere(work => work.IsAt(clock.Time));
        using var hoursByMethod = all.ObserveWhere(work => work.IsAt(clock.Time.ToOffset(clock.Offset)));
        foreach (var hour in new[] { 3, 5 })
        {
            clock.Offset = TimeSpan.FromHours(hour);
            Assert.AreEqual(hour, hours.Single().Due);
            Assert.AreEqual(hour, hoursByMethod.Single().Due);
        }
    }

    /// <summary>
    /// The first part comes out as before while the second threw, whether the lambda catches that or not
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APartWhichThrewIsReadAgain(bool isCaught)
    {
        Expression<Func<Work, bool>> condition = work => work.Due >= clock.Hour / 24 && (work.Due < 5 || work.Due > 98 / clock.Divisor);
        if (isCaught)
            condition = condition.Update(Expression.AndAlso(((BinaryExpression)condition.Body).Left, Expression.TryCatch(((BinaryExpression)condition.Body).Right, Expression.Catch(typeof(DivideByZeroException), Expression.Constant(false)))), condition.Parameters);
        using var chosen = all.ObserveWhere(condition);
        Assert.AreEqual(isCaught, chosen.OperationFault is null);
        clock.Divisor = 1;
        Assert.IsNull(chosen.OperationFault);
        Assert.HasCount(6, chosen);
    }

    /// <summary>
    /// A method is called for each element, and may yield another value each time
    /// </summary>
    [NotByTheGraph("The graph asks a method again only when something it is given changed")]
    [TestMethod]
    public void AMethodWhichCountsIsCalledForEach()
    {
        var calls = 0;
        Func<int, int> count = _ => ++calls;
        using var counted = all.ObserveSelect(work => count(clock.Hour / 24));
        CollectionAssert.AreEqual(Enumerable.Range(1, 100).ToList(), counted.ToList());
        clock.Hour = 1;
        Assert.AreEqual(100, counted.Distinct().Count());
        Assert.IsGreaterThan(100, counted.Min());
    }

    /// <summary>
    /// The method happens to yield for the first element what it yielded for it before
    /// </summary>
    [NotByTheGraph("The graph asks a method again only when something it is given changed")]
    [TestMethod]
    public void AMethodWhichYieldsAnotherForEachIsCalledForEach()
    {
        var calls = 0;
        Func<int, int> turn = _ => calls++ % 100;
        using var turns = all.ObserveSelect(work => turn(clock.Hour / 24));
        clock.Hour = 1;
        Assert.IsGreaterThanOrEqualTo(200, calls);
    }

    sealed class Clock :
        INotifyPropertyChanged
    {
        int hour;

        public int Hour
        {
            get => hour;
            set
            {
                hour = value;
                PropertyChanged?.Invoke(this, new(nameof(Hour)));
            }
        }

        public int Skipped
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Skipped)));
            }
        }

        public TimeSpan Offset
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Offset)));
                PropertyChanged?.Invoke(this, new(nameof(Time)));
            }
        }

        public DateTimeOffset Time =>
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).ToOffset(Offset);

        public int Divisor
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Divisor)));
            }
        }

        public static int DayOf(int hour) =>
            hour / 24;

        public static int HourOf(object? clock) =>
            ((Clock)clock!).hour;

        internal void TellAll() =>
            PropertyChanged?.Invoke(this, new(null));

        public bool IsPast(int due) =>
            due < hour;

        internal void SetSilently(int value) =>
            hour = value;

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Desk :
        INotifyPropertyChanged
    {
        public object? Owner
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Owner)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Made(int id, int day) :
        IDisposable,
        IEnumerable<int>
    {
        [ThreadStatic]
        static List<string>? log;

        internal static List<string> Log =>
            log ??= [];

        public int Day { get; } = day;

        public int Id { get; } = id;

        internal bool IsDisposedOf { get; private set; }

        public void Dispose()
        {
            IsDisposedOf = true;
            Log.Add($"gone {Id} on {Day}");
        }

        public IEnumerator<int> GetEnumerator()
        {
            yield return Id;
            yield return Day;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();

        [return: DisposeWhenDiscarded]
        public static Made Of(int id, int day)
        {
            Log.Add($"made {id} on {day}");
            return new(id, day);
        }

        [return: DisposeWhenDiscarded]
        public static Made Late(int id, int day) =>
            id < 0 ? throw new ArgumentOutOfRangeException(nameof(id)) : Of(id, day);

        [return: DisposeWhenDiscarded]
        public static Made From(int[] ids, int day) =>
            Of(ids[0], day);
    }

    sealed class Work :
        INotifyPropertyChanged
    {
        internal static int Reads;

        public int Due
        {
            get
            {
                ++Reads;
                return field;
            }
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Due)));
            }
        }

        public bool IsOpen
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(IsOpen)));
            }
        }

        public int Id { get; init; }

        public object? Owner { get; set; }

        public IEnumerable<int> PartsFrom(int day) =>
            Due > day ? [Due, day] : [];

        public bool IsAt(DateTimeOffset time) =>
            Due == time.Hour;

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
