namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class ChangesMadeWhileAChangeIsTold
{
    [TestMethod]
    public void ByAHandlerWhichChangesTheList()
    {
        var race = new Race(50, 70, 40);
        var enough = 6;
        race.Fast.CollectionChanged += (_, e) =>
        {
            if (race.Runners.Count < enough)
                race.Runners.Insert(0, new("another", 30 + race.Runners.Count));
        };
        race.Runners[1].Minutes = 55;
        Assert.AreEqual(6, race.Runners.Count);
        race.AssertIsRight("an element changed");
        enough = 10;
        race.Runners.Add(new("late", 35));
        Assert.AreEqual(10, race.Runners.Count);
        race.AssertIsRight("the list changed");
        Assert.AreEqual(0, race.Resets);
    }

    /// <summary>
    /// A query never shows more than it has told, since a bound control looks at it while it is being told
    /// </summary>
    [TestMethod]
    public void AreNotShownBeforeTheyAreTold()
    {
        void Check(string what, Func<IObservableCollectionQuery<Runner>, IObservableCollectionQuery<Runner>> make)
        {
            var race = new Race(50, 70, 40, 55);
            var query = make(race.All);
            var hasEdited = false;
            query.CollectionChanged += (_, _) =>
            {
                if (hasEdited)
                    return;
                hasEdited = true;
                race.Runners[2].Minutes = 90;
                race.Runners.RemoveAt(0);
                race.Runners[0].Minutes = 20;
                race.Runners.Insert(0, new("another", 10));
            };
            var shown = new List<Runner>(query);
            var told = 0;
            query.CollectionChanged += (_, e) =>
            {
                ++told;
                if (e.Action == NotifyCollectionChangedAction.Reset)
                    shown = [.. query];
                if (e.OldItems is { } old)
                    shown.RemoveRange(e.OldStartingIndex, old.Count);
                if (e.NewItems is { } @new)
                    shown.InsertRange(e.NewStartingIndex, @new.Cast<Runner>());
                for (var i = 0; i < (e.NewItems?.Count ?? 0); ++i)
                    Assert.AreSame(e.NewItems![i], query[e.NewStartingIndex + i], $"{what}, change {told}");
                CollectionAssert.AreEqual(shown, query.ToList(), $"{what}, change {told}");
            };
            race.Runners.Add(new("late", 30));
            Assert.IsTrue(told > 2, $"{what}, {told} told");
            race.AssertIsRight(what);
        }
        Check("the list", all => all);
        Check("a filter", all => all.ObserveWhere(runner => runner.Minutes < 60));
        Check("an ordering", all => all.ObserveOrderBy(runner => runner.Minutes));
        Check("an ordering over a filter", all => all.ObserveWhere(runner => runner.Minutes < 60).ObserveOrderBy(runner => runner.Minutes));
        Check("a projection", all => all.ObserveSelect(runner => runner.Minutes < 60 ? runner : null!));
        Check("a slice", all => all.ObserveOrderBy(runner => runner.Minutes).ObserveTake(3));
        Check("two in a row", all => all.ObserveWhere(runner => runner.Minutes < 60).ObserveConcat(all.ObserveWhere(runner => runner.Minutes >= 60)));
        Check("a flattening", all => all.ObserveSelectMany(runner => runner.Minutes < 60 ? new[] { runner } : new Runner[0]));
        Check("no two alike", all => all.ObserveWhere(runner => runner.Minutes < 60).ObserveDistinct());
        Check("one at a time", all => all.ObserveWhere(runner => runner.Minutes < 60).ObserveIndividualChanges());
    }

    [TestMethod]
    public void ByAHandlerWhichHasAnElementComeAndGoBelow()
    {
        var race = new Race(50, 55);
        var hasEdited = false;
        race.Ranked.CollectionChanged += (_, _) =>
        {
            if (hasEdited)
                return;
            hasEdited = true;
            race.Runners.Insert(1, new("brief", 42));
            race.Runners.RemoveAt(1);
        };
        race.Runners[0].Minutes = 58;
        Assert.IsTrue(hasEdited);
        race.AssertIsRight();
    }

    [TestMethod]
    public void ByAHandlerWhichChangesAnElementAndTakesItOut()
    {
        var race = new Race(50, 70, 40);
        var hasEdited = false;
        race.Fast.CollectionChanged += (_, _) =>
        {
            if (hasEdited)
                return;
            hasEdited = true;
            var runner = race.Runners[1];
            runner.Minutes = 30;
            race.Runners.Remove(runner);
        };
        race.Runners[0].Minutes = 65;
        race.AssertIsRight();
        Assert.AreEqual(1, race.Fast.Count);
    }

    [TestMethod]
    public void ByAHandlerWhichTakesTheChangedElementOut()
    {
        var race = new Race(50, 70, 40);
        var slow = race.All.ObserveWhere(runner => runner.Minutes >= 60);
        slow.CollectionChanged += (_, e) =>
        {
            if (e.NewItems is [Runner late])
                race.Runners.Remove(late);
        };
        race.Runners[0].Minutes = 75;
        Assert.AreEqual("runner 1 70", string.Join(", ", slow));
        race.AssertIsRight();
    }

    [TestMethod]
    public void ByAHandlerWhichDisposesOfItsQuery()
    {
        var race = new Race(50, 70, 40);
        var slow = race.All.ObserveWhere(runner => runner.Minutes >= 60);
        slow.CollectionChanged += (_, _) => slow.Dispose();
        race.Runners[0].Minutes = 75;
        race.AssertIsRight();
    }

    [TestMethod]
    public void ByAGetterWhichChangesAnotherElement()
    {
        var race = new Race(50, 70, 40);
        race.Runners[0].Asked = () => race.Runners[2].Minutes = 80;
        race.Runners[1].Asked = () => ++race.Runners[1].TimesAsked;
        race.Runners[0].Minutes = 45;
        race.Runners[1].Minutes = 58;
        foreach (var runner in race.Runners)
            runner.Asked = null;
        Assert.AreEqual("runner 0 45, runner 1 58", string.Join(", ", race.Fast));
        race.AssertIsRight();
    }

    [TestMethod]
    public void ByGettersEachOfWhichChangesTheNext()
    {
        var runners = new ObservableCollection<Runner>(Enumerable.Range(0, 40).Select(i => new Runner($"runner {i}", 50)));
        var fast = Race.Observe(runners).ObserveWhere(runner => runner.Minutes < 60);
        for (var i = 1; i < runners.Count; ++i)
        {
            var next = runners[i];
            runners[i - 1].Asked = () => next.Minutes = 70;
        }
        runners[0].Minutes = 70;
        Assert.AreEqual(0, fast.Count);
    }

    [TestMethod]
    public void ByALoopOverTheQuery()
    {
        var race = new Race(50, 70, 40, 55);
        foreach (var runner in race.Fast)
            runner.Minutes += 15;
        Assert.AreEqual("runner 2 55", string.Join(", ", race.Fast));
        race.AssertIsRight();
    }

    [TestMethod]
    public void AreSeenByWhoeverBeginsToFollowMeanwhile()
    {
        var race = new Race(50, 70, 40);
        Follower<Runner>? latecomer = null;
        race.Fast.PropertyChanged += (_, _) => latecomer ??= new(race.Fast);
        race.Runners[1].Minutes = 55;
        race.Runners[2].Minutes = 90;
        CollectionAssert.AreEqual(race.Fast.ToList(), latecomer!.Copy);
    }

    [TestMethod]
    public void AreSeenByWhoeverAsksForTheListAgainMeanwhile()
    {
        var race = new Race(50, 70);
        var observer = race.All.CollectionObserver;
        Follower<Runner>? latecomer = null;
        IObservableCollectionQuery<Runner>? many = null;
        race.All.CollectionChanged += (_, _) =>
        {
            latecomer ??= new(observer.ObserveReadOnlyList(race.Runners));
            many ??= race.All.ObserveWhere(runner => observer.ObserveReadOnlyList(race.Runners).Count > 3);
        };
        race.Runners.Add(new("late", 40));
        Assert.AreEqual(0, many!.Count);
        race.Runners.Add(new("later", 30));
        CollectionAssert.AreEqual(race.Runners, latecomer!.Copy);
        Assert.AreEqual(4, many.Count);
        IObservableCollectionQuery<Runner>? again = null;
        var told = 0;
        race.Fast.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName != nameof(race.Fast.OperationFault) || again is not null)
                return;
            again = race.Fast.ObserveOrderBy(runner => runner.Name!);
            observer.ObserveReadOnlyList(race.Fast).PropertyChanged += (_, e) => told += e.PropertyName == nameof(race.Fast.OperationFault) ? 1 : 0;
        };
        race.Runners[0].Asked = () => throw new InvalidOperationException("no");
        race.Runners[0].Minutes = 45;
        Assert.IsNotNull(again!.OperationFault);
        Assert.AreEqual(race.Fast.OperationFault, again.OperationFault);
        Assert.AreEqual(1, told);
    }

    [TestMethod]
    public void AreKnownToEveryQueryOnceTheListTellsAnybodyElse()
    {
        var runners = new ObservableCollection<Runner> { new("Ada", 50) };
        var all = Race.Observe(runners);
        var seen = 0;
        IObservableCollectionQuery<Runner>? fast = null;
        runners.CollectionChanged += (_, _) => seen = fast!.Count;
        fast = all.ObserveWhere(runner => runner.Minutes < 60);
        runners.Add(new("Bo", 40));
        Assert.AreEqual(2, seen);
    }

    [TestMethod]
    public void AreFollowedThoughTheyArriveInTheWrongOrder()
    {
        var numbers = new ObservableRangeCollection<int> { 1, 2, 3 };
        var runners = new ObservableRangeCollection<Runner> { new("a", 1), new("b", 2), new("c", 3) };
        var hasEdited = false;
        var newest = new Runner("newest", 5);
        ((INotifyPropertyChanged)numbers).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "Item[]" && numbers[0] > 5)
                numbers[0] = 5;
        };
        ((INotifyPropertyChanged)runners).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != "Item[]" || hasEdited)
                return;
            hasEdited = true;
            runners[1] = newest;
        };
        var (all, those) = (Race.Observe(numbers), Race.Observe(runners));
        numbers[0] = 9;
        CollectionAssert.AreEqual(numbers, all.ToList());
        runners.ReplaceRange(0, 3, [runners[0], new("new", 4), runners[2]]);
        CollectionAssert.AreEqual(runners, those.ToList());
        hasEdited = false;
        runners.ReplaceRange(0, 3, [runners[0], new("new", 4), runners[2]]);
        CollectionAssert.AreEqual(runners, those.ToList());
    }
}
