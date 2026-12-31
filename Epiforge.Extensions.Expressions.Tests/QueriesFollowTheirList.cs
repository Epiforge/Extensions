namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesFollowTheirList
{
    static Runner[] Late(params int[] minutes) =>
        Array.ConvertAll(minutes, minutes => new Runner("late", minutes));

    /// <summary>
    /// Numbers may be equal and yet not say the same
    /// </summary>
    [TestMethod]
    public void AlsoWhenEqualNumbersChangePlaces()
    {
        var numbers = new ObservableCollection<decimal> { 1M, 1.00M };
        using var all = new CollectionObserver().ObserveReadOnlyList(numbers);
        var tagged = new ObservableCollection<(string, decimal)> { ("a", 1M), ("a", 1.00M) };
        using var allTagged = new CollectionObserver().ObserveReadOnlyList(tagged);
        tagged.Move(0, 1);
        Assert.AreEqual("1.00", allTagged[0].Item2.ToString(CultureInfo.InvariantCulture));
        var pairs = new ObservableCollection<KeyValuePair<int, decimal>> { new(1, 1M), new(1, 1.00M) };
        using var allPairs = new CollectionObserver().ObserveReadOnlyList(pairs);
        pairs.Move(0, 1);
        Assert.AreEqual("1.00", allPairs[0].Value.ToString(CultureInfo.InvariantCulture));
        numbers.Move(0, 1);
        Assert.AreEqual("1.00, 1", string.Join(", ", all.Select(number => number.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>
    /// The first value a query finds is shown as it is, though it equals the default of its type
    /// </summary>
    [TestMethod]
    public void FromAFirstValueWhichEqualsNone()
    {
        using var badges = new CollectionObserver().ObserveReadOnlyList(new[] { new Badge(0, "a") });
        using var badge = badges.ObserveFirst();
        Assert.AreEqual("a", badge.Evaluation.Result.Name);
        using var number = badges.ObserveMax(badge => 0.00M);
        Assert.AreEqual("0.00", number.Evaluation.Result.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void AlsoWhenStructuresOfTheAppsWhichAreEqualChangePlaces()
    {
        var badges = new ObservableCollection<Badge> { new(1, "a"), new(1, "b") };
        using var allBadges = new CollectionObserver().ObserveReadOnlyList(badges);
        badges.Move(0, 1);
        Assert.AreEqual("b", allBadges[0].Name);
    }

    /// <summary>
    /// A list may make its elements as they are read, and each has bytes of its own which belong to no value
    /// </summary>
    [TestMethod]
    public void AlsoWhereEachElementIsMadeAsItIsRead()
    {
        var hours = new Hours();
        using var all = new CollectionObserver().ObserveReadOnlyList(hours);
        var told = new List<string>();
        all.CollectionChanged += (_, e) => told.Add($"{e.Action} {e.NewItems?.Count}");
        for (var i = 0; i < 100; ++i)
            hours.Add();
        Assert.HasCount(100, all);
        CollectionAssert.AreEqual(Enumerable.Repeat("Add 1", 100).ToList(), told);
    }

    readonly record struct Badge(int Id, string Name)
    {
        public bool Equals(Badge other) =>
            Id == other.Id;

        public override int GetHashCode() =>
            Id;
    }

    sealed class Hours :
        IReadOnlyList<DateTimeOffset?>,
        INotifyCollectionChanged
    {
        int reads;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public int Count { get; private set; }

        public DateTimeOffset? this[int index] =>
            Made(index);

        internal void Add() =>
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, this[Count++], Count - 1));

        public IEnumerator<DateTimeOffset?> GetEnumerator() =>
            Enumerable.Range(0, Count).Select(index => this[index]).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();

        DateTimeOffset? Made(int index)
        {
            DateTimeOffset? made = new DateTimeOffset(2026, 12, 30, index % 24, 0, 0, TimeSpan.Zero);
            var unused = Enumerable.Range(1, Unsafe.SizeOf<DateTimeOffset?>() - 1).Last(IsUnused);
            Unsafe.Add(ref Unsafe.As<DateTimeOffset?, byte>(ref made), unused) = (byte)++reads;
            return made;

            bool IsUnused(int at)
            {
                var one = made;
                Unsafe.Add(ref Unsafe.As<DateTimeOffset?, byte>(ref one), at) ^= 1;
                return one.GetValueOrDefault().EqualsExact(made.GetValueOrDefault()) && one.HasValue;
            }
        }
    }

    [TestMethod]
    public void ThroughEveryKindOfEdit()
    {
        var race = new Race(50, 70, 40, 65, 55, 45);
        var runners = race.Runners;
        foreach (var (edit, make) in new (string, Action)[]
        {
            ("one added", () => runners.Add(new("late", 48))),
            ("one inserted", () => runners.Insert(2, new("late", 52))),
            ("one removed", () => runners.RemoveAt(0)),
            ("one replaced", () => runners[1] = new("late", 58)),
            ("one moved", () => runners.Move(1, 4)),
            ("several inserted", () => runners.InsertRange(3, Late(41, 80, 57, 42))),
            ("several moved", () => runners.MoveRange(2, 5, 3)),
            ("several replaced by more", () => runners.ReplaceRange(1, 2, Late(59, 90, 30))),
            ("several removed", () => runners.RemoveRange(1, 4)),
            ("a slow one becomes fast", () => runners.First(runner => runner.Minutes >= 60).Minutes = 44),
            ("a fast one becomes slow", () => runners.First(runner => runner.Minutes < 60).Minutes = 75),
            ("the fastest falls to last", () => race.Ranked[0].Minutes = 59)
        })
        {
            make();
            race.AssertIsRight(edit);
        }
        Assert.AreEqual(0, race.Resets);
        runners.Reset(Late(33, 99, 22));
        race.AssertIsRight("reset");
        runners.Clear();
        race.AssertIsRight("clear");
    }

    [TestMethod]
    public void ThoughTheListIsLong()
    {
        var race = new Race([.. Enumerable.Range(0, 3000).Select(i => i * 7919 % 100)]);
        var runners = race.Runners;
        for (var i = 0; i < 600; ++i)
        {
            runners.Insert(1500, new("late", i % 100));
            runners[i * 37 % runners.Count].Minutes = i * 61 % 100;
        }
        race.AssertIsRight("many inserted at one place");
        runners.RemoveRange(700, 1800);
        runners.Move(0, 1700);
        race.AssertIsRight("a long run removed");
        for (var i = 0; i < runners.Count; i += 97)
            Assert.AreSame(race.Fast.ToList()[i / 3], race.Fast[i / 3]);
    }

    [TestMethod]
    public void WhichDoesNotSayWhereItChanged()
    {
        var bag = new Bag();
        var fast = Race.Observe(bag).ObserveWhere(runner => runner.Minutes < 60);
        var follower = new Follower<Runner>(fast);
        bag.PutFirst(new("late", 50));
        bag.PutFirst(new("later", 40));
        CollectionAssert.AreEqual(bag, fast.ToList());
        CollectionAssert.AreEqual(bag, follower.Copy);
    }

    [TestMethod]
    public void AndNothingElseOnceItLeft()
    {
        var race = new Race(50, 70, 40);
        var runners = race.Runners.ToList();
        race.Runners.RemoveAt(0);
        Assert.AreEqual("False, True, True", string.Join(", ", runners.Select(runner => runner.IsHeard)));
        race.Fast.Dispose();
        runners[1].Minutes = 30;
        Assert.AreEqual("runner 1 30, runner 2 40", string.Join(", ", race.Ranked));
        race.Ranked.Dispose();
        Assert.IsFalse(runners.Any(runner => runner.IsHeard));
        foreach (var make in new Func<object>[]
        {
            () => race.Fast.ObserveWhere(runner => true),
            () => race.Fast.ObserveOrderBy(runner => runner.Minutes),
            () => race.Fast.ObserveOrderBy((runner => runner.Minutes, true), (runner => runner.Name!, true)),
            () => race.Fast.ObserveSum(runner => runner.Minutes),
            () => race.Fast.ObserveConcat(race.All),
            () => race.All.ObserveConcat(race.Fast),
            () => race.All.CollectionObserver.ObserveReadOnlyList(race.Fast)
        })
            Assert.ThrowsExactly<ObjectDisposedException>(make);
    }

    [TestMethod]
    public void AndSayThatWhatAPlaceShowsMayHaveChanged()
    {
        var runners = new ObservableRangeCollection<Runner>([new("a", 1), new("b", 2)]);
        var all = Race.Observe(runners);
        var those = all.ObserveWhere(runner => runner.Minutes > 0);
        var byName = all.ObserveToDictionary(runner => runner.Name!);
        var told = new List<string?>();
        those.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        byName.PropertyChanged += (_, e) => told.Add($"by name {e.PropertyName}");
        runners[0] = new("c", 3);
        runners.Move(0, 1);
        runners.Add(new("d", 4));
        Assert.AreEqual("Item[], by name Item[], Item[], Count, Item[], by name Count, by name Item[]", string.Join(", ", told));
    }

    [TestMethod]
    public void AndReadOneWhichAnnouncesNothingAsItIsNow()
    {
        var observer = new CollectionObserver();
        var list = new List<int> { 1 };
        var before = observer.ObserveReadOnlyList(list);
        list.Add(2);
        var after = observer.ObserveReadOnlyList(list);
        CollectionAssert.AreEqual(list, after.ToList());
        Assert.AreEqual(1, before.Count);
        var dictionary = new Dictionary<string, int> { ["a"] = 1 };
        var byKey = observer.ObserveReadOnlyDictionary(dictionary);
        dictionary["b"] = 2;
        Assert.AreEqual(2, observer.ObserveReadOnlyDictionary(dictionary).Count);
        Assert.AreEqual(1, byKey.Count);
    }

    [TestMethod]
    public void OrAnythingElseWhichCanBeEnumerated()
    {
        var observer = new CollectionObserver();
        var runners = new ObservableCollection<Runner>(Late(50, 70, 40));
        var crowd = new Crowd(runners);
        foreach (var (what, sequence) in new (string, IEnumerable<Runner>)[] { ("a list which announces", runners), ("a sequence which announces", crowd), ("a query", observer.ObserveReadOnlyList(runners)) })
        {
            var fast = observer.ObserveEnumerable(sequence).ObserveWhere(runner => runner.Minutes < 60);
            var follower = new Follower<Runner>(fast);
            runners.Insert(1, new("late", 55));
            runners.Move(0, 2);
            runners[^1].Minutes += 1;
            runners.RemoveAt(1);
            Assert.AreEqual((0, 1), (follower.Resets, follower.Joined - 1), what);
            CollectionAssert.AreEqual(runners.Where(runner => runner.Minutes < 60).ToList(), fast.ToList(), what);
            CollectionAssert.AreEqual(fast.ToList(), follower.Copy, what);
            fast.Dispose();
        }
        var asked = 0;
        var silent = observer.ObserveEnumerable(runners.Where(_ => ++asked > 0));
        Assert.AreEqual((runners.Count, runners.Count), (silent.Count, asked));
        runners.Clear();
        Assert.AreEqual(asked, silent.Count);
        Assert.AreEqual(0, observer.ObserveEnumerable(Enumerable.Empty<Runner>()).Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => observer.ObserveEnumerable<Runner>(null!));
    }

    sealed class Crowd(ObservableCollection<Runner> runners) :
        IEnumerable<Runner>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => runners.CollectionChanged += value;
            remove => runners.CollectionChanged -= value;
        }

        public IEnumerator<Runner> GetEnumerator() =>
            runners.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    sealed class Bag :
        List<Runner>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void PutFirst(Runner runner)
        {
            Insert(0, runner);
            CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, runner));
        }
    }

    [TestMethod]
    public void WhichShowWhatThereWasToWhoeverHearsBeforeAChange()
    {
        var race = new Race(50, 70);
        var total = race.Fast.ObserveSum(runner => runner.Minutes);
        var seen = new List<string>();
        race.Fast.PropertyChanging += (_, e) => seen.Add($"{e.PropertyName} {race.Fast.Count}");
        total.PropertyChanging += (_, e) => seen.Add($"{e.PropertyName} {total.Evaluation.Result}");
        race.Runners[1].Minutes = 55;
        CollectionAssert.AreEqual(new[] { "Count 1", "Evaluation 50" }, seen);
    }

    [TestMethod]
    public void AndKeepNothingAliveWhichLeft()
    {
        var runners = Three();
        using var all = Race.Observe(runners);
        using var both = all.ObserveConcat(all);
        using var ordered = both.ObserveOrderBy(runner => runner.Minutes);
        using var lookup = all.ObserveToLookup(runner => runner.Minutes % 2);
        using var odd = lookup[1].ObserveWhere(runner => runner.Minutes > 0);
        using var sum = odd.ObserveSum(runner => runner.Minutes);
        var left = Leave(runners);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(left.IsAlive);
        Assert.AreEqual(3, sum.Evaluation.Result);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static ObservableCollection<Runner> Three() =>
        [new("a", 1), new("b", 2), new("c", 3)];

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Leave(ObservableCollection<Runner> runners)
    {
        var left = new WeakReference(runners[0]);
        runners.RemoveAt(0);
        return left;
    }

    /// <summary>
    /// A list which has only one handler may be changed by one, so an observer has to stay one however many types it is asked for
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ByOneHandlerWhateverTypeItsElementsAreTakenFor(bool isOwnTypeFirst)
    {
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var observer = new CollectionObserver();
        var wrong = 0;
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            ++wrong;
        };
        IObservableCollectionQuery<INotifyPropertyChanged>? others = isOwnTypeFirst ? null : observer.ObserveReadOnlyList<INotifyPropertyChanged>(runners);
        var own = observer.ObserveReadOnlyList(runners);
        others ??= observer.ObserveReadOnlyList<INotifyPropertyChanged>(runners);
        var objects = observer.ObserveReadOnlyList<object>(runners);
        var follower = new Follower<Runner>(own);
        var otherFollower = new Follower<INotifyPropertyChanged>(others);
        void answer(object? sender, EventArgs e)
        {
            if (runners.Count == 3)
                runners.Add(new("d", 4));
        }
        own.CollectionChanged += answer;
        others.CollectionChanged += answer;
        runners.Add(new("c", 3));
        void assertFollow()
        {
            CollectionAssert.AreEqual(runners, own.ToArray());
            CollectionAssert.AreEqual(runners, others.ToArray());
            CollectionAssert.AreEqual(runners, objects.ToArray());
            CollectionAssert.AreEqual(runners, follower.Copy);
            CollectionAssert.AreEqual(runners, otherFollower.Copy);
        }
        Assert.HasCount(4, runners);
        Assert.AreEqual(0, wrong);
        assertFollow();
        runners.Move(0, 2);
        runners.RemoveAt(1);
        assertFollow();
        var asked = 0;
        runners[0].Asked = () => ++asked;
        using (var again = observer.ObserveReadOnlyList(runners))
        {
            using var first = own.ObserveWhere(runner => runner.Minutes > 0);
            using var second = again.ObserveWhere(runner => runner.Minutes > 0);
            Assert.AreEqual(1, asked);
        }
        (isOwnTypeFirst ? own : (IDisposable)others).Dispose();
        runners.Insert(0, new("e", 5));
        CollectionAssert.AreEqual(runners, (isOwnTypeFirst ? others.Cast<object>() : own).ToArray());
        CollectionAssert.AreEqual(runners, objects.ToArray());
        foreach (var query in new IDisposable[] { own, others, objects })
            query.Dispose();
        Assert.AreEqual(0, observer.QueriesHeld);
        Assert.IsFalse(runners.Any(runner => runner.IsHeard));
    }

    sealed class TwoLists :
        ObservableCollection<Runner>,
        IReadOnlyList<string>
    {
        string IReadOnlyList<string>.this[int index] =>
            this[index].Name!;

        IEnumerator<string> IEnumerable<string>.GetEnumerator() =>
            ((IEnumerable<Runner>)this).Select(runner => runner.Name!).GetEnumerator();
    }

    [TestMethod]
    public void ThoughOneCollectionMayBeTwoLists()
    {
        var both = new TwoLists { new("a", 1) };
        var observer = new CollectionObserver();
        var runners = observer.ObserveReadOnlyList<Runner>(both);
        var names = observer.ObserveReadOnlyList<string>(both);
        both.Add(new("b", 2));
        CollectionAssert.AreEqual(both.ToArray<Runner>(), runners.ToArray());
        Assert.AreEqual("a b", string.Join(" ", names));
    }

    [TestMethod]
    [DataRow("list")]
    [DataRow("sequence")]
    [DataRow("dictionary")]
    public void SoThatAHandlerFindsWhatIsMadeOfAQueryAlsoAsAnotherType(string way)
    {
        var runners = new ObservableCollection<Runner> { new("a", 1), new("b", 2) };
        var observer = new CollectionObserver();
        var names = observer.ObserveReadOnlyList(runners).ObserveSelect(runner => runner.Name!);
        var minutes = observer.ObserveReadOnlyList(runners).ObserveToDictionary(runner => runner.Name!, runner => runner.Minutes);
        var heard = 0;
        observer.ObserveReadOnlyList(names).CollectionChanged += (_, _) => ++heard;
        var total = way switch
        {
            "list" => observer.ObserveReadOnlyList<object>(names).ObserveCount(),
            "sequence" => observer.ObserveEnumerable<object>(names).ObserveCount(),
            _ => observer.ObserveEnumerable(minutes).ObserveSum(one => one.Value)
        };
        var found = new List<int>();
        if (way is "dictionary")
            ((INotifyCollectionChanged)minutes).CollectionChanged += (_, _) => found.Add(total.Evaluation.Result);
        else
            names.CollectionChanged += (_, _) => found.Add(total.Evaluation.Result);
        runners.Add(new("c", 3));
        CollectionAssert.AreEqual(new[] { way is "dictionary" ? 6 : 3 }, found);
        Assert.AreEqual(1, heard);
    }
}
