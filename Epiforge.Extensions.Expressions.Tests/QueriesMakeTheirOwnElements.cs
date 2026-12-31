namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class QueriesMakeTheirOwnElements
{
    [TestMethod]
    public void WhichFollowTheirLambda()
    {
        var race = new Race(50, 70, 40);
        var minutes = race.All.ObserveSelect(runner => runner.Minutes / 10);
        var follower = new Follower<int>(minutes);
        var told = 0;
        minutes.CollectionChanged += (_, _) => ++told;
        void AssertIsRight(int times)
        {
            CollectionAssert.AreEqual(race.Runners.Select(runner => runner.Minutes / 10).ToList(), minutes.ToList());
            CollectionAssert.AreEqual(minutes.ToList(), follower.Copy);
            Assert.AreEqual(times, told);
        }
        race.Runners[1].Minutes = 30;
        AssertIsRight(1);
        race.Runners[1].Minutes = 35;
        AssertIsRight(1);
        race.Runners.InsertRange(1, [new("a", 90), new("b", 20)]);
        race.Runners.Move(0, 3);
        race.Runners[2] = new("c", 80);
        race.Runners.RemoveAt(0);
        AssertIsRight(5);
        Assert.AreEqual(0, follower.Resets);
        Assert.AreEqual(race.Runners[1].Minutes / 10, minutes[1]);
    }

    [TestMethod]
    public void WhichFollowWhatTheirLambdaCaptured()
    {
        var race = new Race(50, 70, 40, 60);
        var limit = new Runner("limit", 60);
        var beyond = race.All.ObserveSelect(runner => Math.Max(0, runner.Minutes - limit.Minutes));
        var follower = new Follower<int>(beyond);
        var told = 0;
        beyond.CollectionChanged += (_, _) => ++told;
        limit.Minutes = 45;
        Assert.AreEqual("5, 25, 0, 15", string.Join(", ", beyond));
        CollectionAssert.AreEqual(beyond.ToList(), follower.Copy);
        Assert.AreEqual(2, told, "neighbors are told of together, and who stays the same isn't told of");
    }

    [TestMethod]
    public void WhichFurtherQueriesHear()
    {
        var race = new Race(50, 70, 40);
        var (ann, bob) = (new Runner("ann", 10), new Runner("bob", 90));
        foreach (var runner in race.Runners)
            runner.Friend = ann;
        var friends = race.All.ObserveSelect(runner => runner.Friend!);
        var fast = friends.ObserveWhere(friend => friend.Minutes < 60);
        var ranked = friends.ObserveOrderBy(friend => friend.Minutes);
        var sum = friends.ObserveSum(friend => friend.Minutes);
        Assert.AreEqual((3, 30), (fast.Count, sum.Evaluation.Result));
        race.Runners[0].Friend = bob;
        Assert.AreEqual((2, 110), (fast.Count, sum.Evaluation.Result));
        Assert.AreSame(bob, ranked[2]);
        bob.Minutes = 5;
        Assert.AreEqual((3, 25), (fast.Count, sum.Evaluation.Result));
        Assert.AreSame(bob, ranked[0]);
        var left = race.Runners.ToList();
        race.Runners.Clear();
        Assert.AreEqual((0, 0), (fast.Count, sum.Evaluation.Result));
        Assert.IsFalse(left.Append(ann).Append(bob).Any(runner => runner.IsHeard));
    }

    [TestMethod]
    public void WhichAreHeardAlsoAfterAnEqualOneCame()
    {
        var race = new Race(50);
        var twins = new[] { new Twin(1), new Twin(1) };
        var which = new Runner("which", 0);
        var chosen = race.All.ObserveSelect(runner => twins[which.Minutes]);
        var large = chosen.ObserveWhere(twin => twin.Size > 5);
        which.Minutes = 1;
        Assert.AreSame(twins[0], chosen.Single());
        twins[1].Size = 9;
        Assert.AreEqual(0, large.Count);
        twins[0].Size = 9;
        Assert.AreSame(twins[0], large.Single());
    }

    [TestMethod]
    public void WhichStayWhereTheNextIsTheirEqual()
    {
        var race = new Race(50);
        var which = new Runner("which", 0);
        var hours = new[] { new DateTimeOffset(2026, 12, 27, 5, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 27, 7, 0, 0, TimeSpan.FromHours(2)) };
        var people = new[] { new Person(1, "old"), new Person(1, "new") };
        var twins = new[] { new Twin(1), new Twin(1) };
        var chosen = race.All.ObserveSelect(runner => people[which.Minutes]);
        var named = chosen.ObserveWhere(person => person.Name == "new");
        var inObjects = race.All.ObserveSelect(runner => new { Twin = twins[which.Minutes] }).ObserveWhere(one => one.Twin.Size > 5);
        var inValues = race.All.ObserveSelect(runner => new Holder(twins[which.Minutes])).ObserveWhere(one => one.Twin.Size > 5);
        var first = chosen.ObserveSelect(person => person.Name);
        var offsets = race.All.ObserveSelect(runner => hours[which.Minutes]).ObserveSelect(hour => hour.Offset.Hours);
        which.Minutes = 1;
        twins[1].Size = 9;
        Assert.AreEqual("same False, named 0, first old, in objects 0, in values 0, offset 0", $"same {ReferenceEquals(people[1], chosen.Single())}, named {named.Count}, first {first.Single()}, in objects {inObjects.Count}, in values {inValues.Count}, offset {offsets.Single()}");
    }

    [TestMethod]
    public void WhichHoldNothingDisposedOf()
    {
        var race = new Race(50);
        var holders = race.All.ObserveSelect(runner => new { Tag = new Tag(1, runner.Name) });
        race.Runners[0].Name = "another";
        Assert.AreEqual(("runner 0", 0), (holders.Single().Tag.Name, holders.Single().Tag.TimesDisposed));
    }

    [TestMethod]
    public void WhichAreNotMadeAnewOfWhatIsEqual()
    {
        var race = new Race(50);
        var which = new Runner("which", 0);
        var hours = new[] { new DateTimeOffset(2026, 12, 27, 5, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 27, 7, 0, 0, TimeSpan.FromHours(2)) };
        var holders = new[] { new Holder(new Twin(1)), new Holder(new Twin(1)) };
        var ofHours = race.All.ObserveSelect(runner => new Keeper<DateTimeOffset>(hours[which.Minutes]));
        var ofObjects = race.All.ObserveSelect(runner => new Keeper<object>(hours[which.Minutes]));
        var ofHolders = race.All.ObserveSelect(runner => new Keeper<Holder>(holders[which.Minutes]));
        var kept = race.All.ObserveSelect(runner => new Keeper<object>(runner.Minutes / 10));
        var before = kept.Single();
        which.Minutes = 1;
        var asked = 0;
        race.Runners[0].Asked = () => ++asked;
        race.Runners[0].Minutes = 55;
        Assert.AreNotEqual(0, asked);
        Assert.AreEqual((0, 0), (ofHours.Single().Value.Offset.Hours, ((DateTimeOffset)ofObjects.Single().Value).Offset.Hours));
        Assert.AreSame(holders[0].Twin, ofHolders.Single().Value.Twin);
        Assert.AreSame(before, kept.Single(), "it would be made of the same");
    }

    [TestMethod]
    public void WhichAreNotToldOfForBitsThatMeanNothing()
    {
        var race = new Race(50);
        var which = new Runner("which", 0);
        var padded = MemoryMarshal.Cast<byte, Padded>([1, 0, 0, 0, 7, 0, 0, 0, 1, 9, 9, 9, 7, 0, 0, 0]).ToArray();
        var chosen = race.All.ObserveSelect(runner => padded[which.Minutes]);
        var follower = new Follower<Padded>(chosen);
        var told = 0;
        chosen.CollectionChanged += (_, _) => ++told;
        var asked = 0;
        which.Asked = () => ++asked;
        which.Minutes = 1;
        Assert.AreNotEqual(0, asked);
        Assert.AreEqual((0, padded[0], padded[0], 0), (told, chosen.Single(), follower.Copy.Single(), follower.Resets));
    }

    [TestMethod]
    public void WhichAreNotToldOfWhenTheyAreTheSameText()
    {
        var race = new Race(50);
        var texts = race.All.ObserveSelect(runner => string.Concat("about ", (runner.Minutes / 10).ToString()));
        var told = 0;
        texts.CollectionChanged += (_, _) => ++told;
        race.Runners[0].Minutes = 55;
        Assert.AreEqual(0, told);
        race.Runners[0].Minutes = 60;
        Assert.AreEqual((1, "about 6"), (told, texts.Single()));
    }

    [TestMethod]
    public void WhichAreDisposedOfOnceNobodyHoldsThem()
    {
        var race = new Race(50, 70);
        var tags = race.All.ObserveSelect(runner => new Tag(runner.Minutes / 10, runner.Name));
        var isUsable = new List<bool>();
        tags.CollectionChanged += (_, e) => isUsable.Add((e.OldItems ?? e.NewItems)!.Cast<Tag>().All(tag => tag.TimesDisposed == 0));
        var (first, second) = (tags[0], tags[1]);
        race.Runners[0].Minutes = 20;
        Assert.AreEqual((1, 0), (first.TimesDisposed, tags[0].TimesDisposed));
        race.Runners[1].Name = "another";
        Assert.AreSame(second, tags[1]);
        Assert.AreEqual(0, second.TimesDisposed, "what is shown was never disposed of");
        (first, second) = (tags[0], tags[1]);
        race.Runners.RemoveAt(0);
        Assert.AreEqual((1, 0), (first.TimesDisposed, second.TimesDisposed));
        tags.Dispose();
        Assert.AreEqual((1, 1), (first.TimesDisposed, second.TimesDisposed));
        Assert.AreEqual("True, True", string.Join(", ", isUsable));
    }

    [TestMethod]
    public void WhenAnElementSaysThatAllOfItChanged()
    {
        var twin = new Twin(1);
        var sizes = Race.Observe([twin]).ObserveSelect(one => SizeOf(one));
        var read = Race.Observe([twin]).ObserveSelect(one => one.Size);
        twin.ChangeAll(7);
        Assert.AreEqual((7, 7), (sizes.Single(), read.Single()));
    }

    [TestMethod]
    public void WhichAreUsableUntilTheirReplacementIsToldThoughQueriesAreMadeMeanwhile()
    {
        var race = new Race(50, 60, 70);
        var (splits, observer) = (new ObservableCollection<int> { 5 }, race.All.CollectionObserver);
        var limit = new Runner("limit", 3);
        var disposedOf = new List<int>();
        IObservableCollectionQuery<Tag> Heard(IObservableCollectionQuery<Tag> tags)
        {
            tags.CollectionChanged += (_, e) => disposedOf.AddRange(e.OldItems!.Cast<Tag>().Select(tag => tag.TimesDisposed));
            return tags;
        }
        void AssertIsUsable(IObservableCollectionQuery<Tag> tags, Runner changing, string whenTold, string after)
        {
            disposedOf.Clear();
            var old = tags.ToList();
            ++changing.Minutes;
            Assert.AreEqual(whenTold, string.Join(", ", disposedOf));
            Assert.AreEqual(after, string.Join(", ", old.Select(tag => tag.TimesDisposed)));
        }
        using (var ofEach = Heard(race.All.ObserveSelect(runner => Beside(new Tag(limit.Minutes + runner.Minutes, null), observer.ObserveReadOnlyList(limit.Minutes + runner.Minutes > 0 ? NoSplits() : splits).ObserveWhere(split => split > 3)))))
        {
            AssertIsUsable(ofEach, race.Runners[0], "0", "1, 0, 0");
            AssertIsUsable(ofEach, limit, "0, 0, 0", "1, 1, 1");
        }
        using var ofAll = Heard(race.All.ObserveSelect(runner => Beside(new Tag(limit.Minutes, null), observer.ObserveReadOnlyList(limit.Minutes > 0 ? NoSplits() : splits).ObserveWhere(split => split > 3))));
        AssertIsUsable(ofAll, limit, "0, 0, 0", "1, 1, 1");
    }

    [TestMethod]
    public void WhoseLambdaMayUseAQueryInPassing()
    {
        var race = new Race(50, 60);
        var passing = new List<Tag>();
        using var tags = race.All.ObserveSelect(runner => Beside(new Tag(1, null), Passing(race.All, passing, runner.Minutes)));
        var told = 0;
        tags.CollectionChanged += (_, _) => ++told;
        race.Runners[0].Minutes = 55;
        Assert.AreEqual(0, told);
        Assert.AreEqual("1, 1, 1, 1, 1, 1", string.Join(", ", passing.Select(tag => tag.TimesDisposed)));
    }

    static IObservableCollectionQuery<int> Passing(IObservableCollectionQuery<Runner> runners, List<Tag> passing, int number)
    {
        using var tags = runners.ObserveSelect(runner => new Tag(number, null));
        passing.AddRange(tags);
        return Race.Observe(new ObservableCollection<int>());
    }

    static ObservableCollection<int> NoSplits() =>
        [];

    static Tag Beside(Tag tag, IObservableCollectionQuery<int> splits) =>
        splits.Count < 0 ? null! : tag;

    static int SizeOf(Twin twin) =>
        twin.Size;

    [TestMethod]
    public void WhoseLambdaMayThrow()
    {
        var race = new Race(50, 0, 40);
        var shares = race.All.ObserveSelect(runner => 100 / runner.Minutes);
        var follower = new Follower<int>(shares);
        Assert.AreEqual("2, 0, 2", string.Join(", ", shares));
        Assert.IsInstanceOfType<EvaluationFaultException>(shares.OperationFault);
        race.Runners[1].Minutes = 25;
        Assert.AreEqual("2, 4, 2", string.Join(", ", shares));
        Assert.IsNull(shares.OperationFault);
        race.Runners[0].Minutes = 0;
        Assert.IsNotNull(shares.OperationFault);
        CollectionAssert.AreEqual(shares.ToList(), follower.Copy);
        race.Runners.RemoveAt(0);
        Assert.IsNull(shares.OperationFault);
    }

    [TestMethod]
    public void OfAnotherType()
    {
        var runner = new Runner("one", 50);
        var things = new ObservableCollection<object> { 1, runner, "three" };
        var all = Race.Observe(things);
        var numbers = all.ObserveCast<int>();
        var runners = all.ObserveOfType<Runner>();
        var follower = new Follower<Runner>(runners);
        Assert.AreEqual("1, 0, 0", string.Join(", ", numbers));
        Assert.AreEqual(2, ((AggregateException)numbers.OperationFault!).InnerExceptions.Count);
        Assert.AreSame(runner, runners.Single());
        Assert.IsNull(runners.OperationFault);
#if !RELEASED_EXPRESSIONS
        things.Insert(1, new Runner("two", 40));
        Assert.IsFalse(((Runner)things[1]).IsHeard, "nothing it announces can change its type");
#endif
        var fast = runners.ObserveWhere(one => one.Minutes < 45);
        var slow = all.ObserveWhere(thing => thing is Runner && ((Runner)thing).Minutes > 45);
        Assert.AreEqual(1, slow.Count);
        runner.Minutes = 30;
        Assert.AreEqual((2, 0), (fast.Count, slow.Count));
        things.RemoveAt(3);
        things.RemoveAt(2);
        things.RemoveAt(1);
        Assert.AreEqual(1, numbers.Single());
        Assert.IsNull(numbers.OperationFault);
        Assert.AreEqual(0, runners.Count + follower.Copy.Count);
        Assert.IsFalse(runner.IsHeard);
    }

    /// <summary>
    /// Equal to every other of its number, whatever its name, of which it says nothing
    /// </summary>
    sealed class Person(int number, string name)
    {
        public string Name { get; } = name;

        public override bool Equals(object? obj) =>
            obj is Person other && other.GetHashCode() == number;

        public override int GetHashCode() =>
            number;
    }

    readonly record struct Holder(Twin Twin);

    sealed class Keeper<T>(T value) :
        IDisposable
    {
        public T Value { get; } = value;

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Has three bytes between its fields which belong to neither
    /// </summary>
    readonly record struct Padded(byte One, int Two);

    /// <summary>
    /// Equal to every other of its number, whatever its name
    /// </summary>
    sealed class Tag(int number, string? name) :
        IDisposable
    {
        public string? Name { get; } = name;

        public int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;

        public override bool Equals(object? obj) =>
            obj is Tag other && other.GetHashCode() == number;

        public override int GetHashCode() =>
            number;
    }

    /// <summary>
    /// Equal to every other of its number, but heard by itself
    /// </summary>
    sealed class Twin(int number) :
        INotifyPropertyChanged
    {
        int size;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Size
        {
            get => size;
            set
            {
                size = value;
                PropertyChanged?.Invoke(this, new(nameof(Size)));
            }
        }

        public void ChangeAll(int size)
        {
            this.size = size;
            PropertyChanged?.Invoke(this, new(null));
        }

        public override bool Equals(object? obj) =>
            obj is Twin other && other.GetHashCode() == number;

        public override int GetHashCode() =>
            number;
    }
}
