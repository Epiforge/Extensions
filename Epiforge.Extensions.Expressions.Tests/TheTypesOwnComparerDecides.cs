namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class TheTypesOwnComparerDecides
{
    readonly List<Same> all = [];

    [TestMethod]
    public void AnEqualOneIsNotToldAndDiscardedAtOnce()
    {
        var runners = new ObservableCollection<Runner> { new("one", 1) };
        using var made = new CollectionObserver().ObserveReadOnlyList(runners).ObserveSelect(runner => AlwaysEqual(runner.Minutes));
        using var first = made.ObserveFirst();
        var told = 0;
        made.CollectionChanged += (_, _) => ++told;
        runners[0].Minutes = 2;
        runners[0].Minutes = 3;
        Assert.AreEqual((0, "0 1 1"), (told, Disposed()));
        Assert.AreSame(all[0], made[0]);
        Assert.AreSame(all[0], first.Evaluation.Result);
        runners.RemoveAt(0);
        Assert.AreEqual("1 1 1", Disposed());
    }

    [TestMethod]
    public void SoIsOneWhichTheLambdaMakes()
    {
        var runner = new Runner("one", 1);
        using (var made = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => new Same(all, runner.Minutes, 2)))
        {
            var told = 0;
            made.CollectionChanged += (_, _) => ++told;
            runner.Minutes = 3;
            Assert.AreSame(all[0], made[0]);
            Assert.AreEqual((0, "0 1"), (told, Disposed()));
            runner.Minutes = 4;
            Assert.AreSame(all[2], made[0]);
            Assert.AreEqual((1, "1 1 0"), (told, Disposed()));
        }
        Assert.AreEqual("1 1 1", Disposed());
    }

    [TestMethod]
    public void WhatIsAboveStaysWithTheOneWhichIsShown()
    {
        var (older, newer) = (new Friend(1) { Name = "older" }, new Friend(1) { Name = "newer" });
        var item = new Holding { Friend = older };
        using var friends = new CollectionObserver().ObserveReadOnlyList<Holding>([item]).ObserveSelect(item => item.Friend);
        using var names = friends.ObserveSelect(friend => friend.Name);
        item.Friend = newer;
        Assert.AreSame(older, friends[0]);
        newer.Name = "nobody hears this";
        Assert.AreEqual("older", names[0]);
        older.Name = "renamed";
        Assert.AreEqual("renamed", names[0]);
        item.Friend = new Friend(2) { Name = "another" };
        Assert.AreEqual("another", names[0]);
    }

    [TestMethod]
    public void WhatIsMadeFromAnEqualOneIsNotMadeAgain()
    {
        var item = new Holding { Friend = new(1), Amount = 1.0m };
        using var made = new CollectionObserver().ObserveReadOnlyList<Holding>([item]).ObserveSelect(item => new Tab(item.Friend, item.Amount));
        var tab = made[0];
        item.Friend = new(1);
        item.Amount = 1.00m;
        Assert.AreSame(tab, made[0]);
        Assert.IsFalse(tab.IsDisposed);
        item.Friend = new(2);
        Assert.AreNotSame(tab, made[0]);
        Assert.IsTrue(tab.IsDisposed);
    }

    [TestMethod]
    public void AlsoWhereOneSequenceIsReplacedByAnother()
    {
        var circle = new Circle { Friends = [new(1), new(2), new(3)], Numbers = [1, 2, 3] };
        using var all = new CollectionObserver().ObserveReadOnlyList<Circle>([circle]).ObserveSelectMany(circle => circle.Friends);
        using var numbers = new CollectionObserver().ObserveReadOnlyList<Circle>([circle]).ObserveSelectMany(circle => circle.Numbers);
        var (before, told, toldOfNumbers) = (all.ToList(), new List<string>(), new List<string>());
        all.CollectionChanged += (_, e) => told.Add($"{e.Action} of {e.OldItems!.Count} at {e.OldStartingIndex}");
        numbers.CollectionChanged += (_, e) => toldOfNumbers.Add($"{e.Action} of {e.OldItems!.Count} at {e.OldStartingIndex}");
        circle.Friends = [before[0], new(4), new(3)];
        circle.Numbers = [1, 4, 3];
        Assert.AreEqual("Replace of 2 at 1", string.Join(", ", told));
        Assert.AreEqual("Replace of 1 at 1", string.Join(", ", toldOfNumbers));
        Assert.AreSame(before[0], all[0]);
        Assert.AreSame(circle.Friends[2], all[2]);
    }

    [TestMethod]
    public void AlsoForNumbersWhichAreWrittenDifferently()
    {
        var item = new Holding { Amount = 1.0m };
        using var those = new CollectionObserver().ObserveReadOnlyList<Holding>([item]);
        using var amounts = those.ObserveSelect(item => item.Amount);
        using var texts = those.ObserveSelect(item => item.Amount.ToString(CultureInfo.InvariantCulture));
        item.Amount = 1.00m;
        Assert.AreEqual("1.0", amounts[0].ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual("1.00", texts[0]);
    }

    [TestMethod]
    public void OneWhichThrowsIsAFault()
    {
        var runner = new Runner("one", 1);
        using (var made = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => Handed(-runner.Minutes)))
        {
            runner.Minutes = 2;
            Assert.IsNotNull(made.OperationFault);
            Assert.IsNull(made[0]);
            Assert.AreEqual("1 1", Disposed());
        }
        Assert.AreEqual("1 1", Disposed());
        using var plain = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => new Incomparable(runner.Minutes));
        runner.Minutes = 3;
        Assert.IsNotNull(plain.OperationFault);
        Assert.IsNull(plain[0]);
        runner.Minutes = 4;
        Assert.AreEqual((null, 4), (plain.OperationFault, plain[0].Number));
    }

    string Disposed() =>
        string.Join(' ', all.Select(one => one.Disposed));

    [return: DisposeWhenDiscarded]
    Same Handed(int number) =>
        new(all, number);

    [return: DisposeWhenDiscarded]
    Same AlwaysEqual(int number) =>
        new(all, number, 1);

    sealed class Same :
        IDisposable
    {
        internal Same(List<Same> all, int number, int of = int.MaxValue)
        {
            this.number = number % of;
            all.Add(this);
        }

        readonly int number;

        internal int Disposed;

        public void Dispose() =>
            ++Disposed;

        public override bool Equals(object? obj) =>
            number < 0 ? throw new InvalidOperationException() : obj is Same same && same.number == number;

        public override int GetHashCode() =>
            number;
    }

    sealed class Incomparable(int number)
    {
        internal int Number =>
            number;

        public override bool Equals(object? obj) =>
            throw new InvalidOperationException();

        public override int GetHashCode() =>
            number;
    }

    sealed class Tab(Friend friend, decimal amount) :
        IDisposable
    {
        internal Friend Friend =>
            friend;

        internal decimal Amount =>
            amount;

        internal bool IsDisposed { get; private set; }

        public void Dispose() =>
            IsDisposed = true;
    }

    sealed class Friend(int id) :
        Announcing
    {
        internal string Name { get; set => Announce(ref field, value); } = "";

        internal int Id =>
            id;

        public override bool Equals(object? obj) =>
            obj is Friend friend && friend.Id == id;

        public override int GetHashCode() =>
            id;
    }

    sealed class Circle :
        Announcing
    {
        internal Friend[] Friends { get; set => Announce(ref field, value); } = [];

        internal int[] Numbers { get; set => Announce(ref field, value); } = [];
    }

    sealed class Holding :
        Announcing
    {
        internal decimal Amount { get; set => Announce(ref field, value); }

        internal Friend Friend { get; set => Announce(ref field, value); } = new(0);
    }

    abstract class Announcing :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Announce<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new(name));
        }
    }
}
