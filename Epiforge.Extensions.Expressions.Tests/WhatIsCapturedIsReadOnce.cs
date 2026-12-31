namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class WhatIsCapturedIsReadOnce
{
    readonly Clock clock = new() { Now = 5 };
    readonly ObservableCollection<int> numbers = new(Enumerable.Range(0, 10));

    (int Built, int Ticked, int Added) Reads(Expression<Func<int, bool>> condition)
    {
        _ = clock.TakeReads();
        using var those = new CollectionObserver().ObserveReadOnlyList(numbers).ObserveWhere(condition);
        var built = clock.TakeReads();
        clock.Now = 7;
        var ticked = clock.TakeReads();
        CollectionAssert.AreEqual(numbers.Where(condition.Compile()).ToList(), those.ToList());
        _ = clock.TakeReads();
        numbers.Add(8);
        var added = clock.TakeReads();
        CollectionAssert.AreEqual(numbers.Where(condition.Compile()).ToList(), those.ToList());
        return (built, ticked, added);
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void ForAllElementsOfAPass()
    {
        Assert.AreEqual((1, 1, 1), Reads(number => number > clock.Now));
        Assert.AreEqual((1, 1, 1), Reads(number => number > clock.Now * 2 - 6 && number < 100));
        Assert.AreEqual((1, 1, 1), Reads(number => number > -clock.Now));
        Assert.AreEqual((1, 1, 1), Reads(number => Later(number, clock.Now)));
    }

    [TestMethod]
    public void AlsoThroughAnObjectItLeadsTo()
    {
        using var those = new CollectionObserver().ObserveReadOnlyList(numbers).ObserveWhere(number => number > clock.Zone.Offset + 1);
        Assert.AreEqual((3, 1), (those.Count, clock.TakeReads()));
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void AlsoInALambdaWhichIsInvoked()
    {
        var (number, now) = (Expression.Parameter(typeof(int)), Expression.Parameter(typeof(int)));
        var reading = Expression.Property(Expression.Constant(clock), nameof(Clock.Now));
        Assert.AreEqual((1, 1, 1), Reads(Expression.Lambda<Func<int, bool>>(Expression.Invoke(Expression.Lambda(Expression.GreaterThan(number, now), now), reading), number)));
        var next = Expression.Add(number, Expression.Constant(1));
        Assert.AreEqual((1, 1, 1), Reads(Expression.Lambda<Func<int, bool>>(Expression.Invoke(Expression.Lambda(Expression.GreaterThan(Expression.Subtract(now, reading), Expression.Constant(0)), now), next), number)));
        var inner = Expression.Parameter(typeof(int));
        Assert.AreEqual((1, 1, 1), Reads(Expression.Lambda<Func<int, bool>>(Expression.Invoke(Expression.Lambda(Expression.GreaterThan(inner, reading), inner), number), number)));
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void AndAgainWhereTheListIsReset()
    {
        var list = new ObservableRangeCollection<int>(Enumerable.Range(0, 10));
        using var those = new CollectionObserver().ObserveReadOnlyList(list).ObserveWhere(number => number > clock.Now);
        _ = clock.TakeReads();
        list.Reset(Enumerable.Range(0, 20));
        Assert.AreEqual((14, 1), (those.Count, clock.TakeReads()));
    }

    [TestMethod]
    public void ButNotWhereNoElementGetsToIt() =>
        Assert.AreEqual((0, 0, 0), Reads(number => number > 100 && number > clock.Now));

    /// <summary>
    /// What a getter, a method or an operator of the app's yields may be another object each time, and LINQ asks for one for each element
    /// </summary>
    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void NorWhereItYieldsMoreThanAValue()
    {
        using var all = new CollectionObserver().ObserveReadOnlyList(numbers);
        using var made = all.ObserveSelect(_ => clock.Fresh);
        Assert.AreEqual(10, made.Distinct().Count());
        using var moments = all.ObserveSelect(_ => clock.Next());
        Assert.AreEqual(10, moments.Distinct().Count());
        using var nested = all.ObserveSelect(_ => clock.Next().ToString().Length + clock.Now);
        Assert.AreEqual(20, clock.Count);
        using var texts = all.ObserveSelect(_ => (clock.Zone + clock.Zone).Offset);
        Assert.AreEqual(10, Zone.Sums);
        using var ofMade = all.ObserveSelect(_ => clock.Made.Length + clock.Now);
        Assert.AreEqual(10, Made.Count);
    }

    /// <summary>
    /// A handler which is called in the middle of a pass may change it
    /// </summary>
    [TestMethod]
    public void UntilItIsAnnouncedToBeAnother()
    {
        using var all = new CollectionObserver().ObserveReadOnlyList(numbers);
        using var later = all.ObserveSelect(number => number + clock.Now);
        var hasChanged = false;
        later.CollectionChanged += (_, _) =>
        {
            if (hasChanged)
                return;
            hasChanged = true;
            clock.Now = 100;
        };
        clock.Now = 50;
        CollectionAssert.AreEqual(numbers.Select(number => number + 100).ToList(), later.ToList());
        clock.Now = 1;
        CollectionAssert.AreEqual(numbers.Select(number => number + 1).ToList(), later.ToList());
    }

    /// <summary>
    /// What it returned was out of date once it had returned it
    /// </summary>
    [TestMethod]
    public void AndNotKeptWhereItsGetterAnnouncesIt()
    {
        using var all = new CollectionObserver().ObserveReadOnlyList(numbers);
        clock.IsMoving = true;
        using var later = all.ObserveSelect(number => number + clock.Now);
        clock.IsMoving = false;
        CollectionAssert.AreEqual(numbers.Select(number => number + clock.Now).ToList(), later.ToList());
    }

    [NotByTheGraph("The graph reads what announces nothing again only as something beside it changes")]
    [TestMethod]
    public void EvenWhereItIsNull()
    {
        clock.Name = null;
        using var all = new CollectionObserver().ObserveReadOnlyList(numbers);
        using var named = all.ObserveWhere(number => clock.Name == null);
        Assert.AreEqual((10, 1), (named.Count, clock.TakeReads()));
        using (var namedAlike = all.ObserveWhere(number => clock.Name == (number > 100 ? "noon" : null)))
            Assert.AreEqual((10, 1), (namedAlike.Count, clock.TakeReads()));
        clock.Name = "noon";
        Assert.AreEqual((0, 1), (named.Count, clock.TakeReads()));
    }

    [TestMethod]
    public void AndIsHeardAsLongAsSomeElementGetsToIt()
    {
        using var those = new CollectionObserver().ObserveReadOnlyList(numbers).ObserveWhere(number => clock.IsMoving || number > clock.Now);
        for (var now = 0; now < 4; ++now)
        {
            clock.Now = now;
            Assert.AreEqual(9 - now, those.Count);
        }
        those.Dispose();
        Assert.IsFalse(clock.IsHeard);
    }

    static bool Later(int number, int now) =>
        number > now;

    sealed class Zone(int offset)
    {
        internal static int Sums { get; private set; }

        public int Offset =>
            offset;

        public static Zone operator +(Zone one, Zone other)
        {
            ++Sums;
            return new(one.Offset + other.Offset);
        }
    }

    sealed class Made :
        IDisposable
    {
        public Made() =>
            ++Count;

        public static int Count { get; private set; }

        public int Length =>
            1;

        public void Dispose()
        {
        }
    }

    sealed class Clock :
        INotifyPropertyChanged
    {
        string? name;
        int now;
        int reads;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Count { get; private set; }

        public object Fresh =>
            new();

        public bool IsHeard =>
            PropertyChanged is not null;

        public bool IsMoving { get; set; }

        public Made Made
        {
            [return: DisposeWhenDiscarded]
            get => new();
        }

        public string? Name
        {
            get
            {
                ++reads;
                return name;
            }
            set
            {
                name = value;
                PropertyChanged?.Invoke(this, new(nameof(Name)));
            }
        }

        public int Now
        {
            get
            {
                ++reads;
                var read = now;
                if (IsMoving && now < 8)
                    Now = now + 1;
                return read;
            }
            set
            {
                now = value;
                PropertyChanged?.Invoke(this, new(nameof(Now)));
            }
        }

        public Zone Zone
        {
            get
            {
                ++reads;
                return new(now);
            }
        }

        public int Next() =>
            ++Count;

        public int TakeReads()
        {
            var taken = reads;
            reads = 0;
            return taken;
        }
    }
}
