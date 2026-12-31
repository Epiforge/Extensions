namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class WhatIsFollowedWhereItEnters
{
    interface IDoc
    {
        string Title { get; }
    }

    sealed class Doc :
        ObservableCollection<int>,
        IDoc
    {
        public string Title =>
            "doc";
    }

    sealed class Item :
        INotifyPropertyChanged
    {
        int a = 1;
        string name = "a";

        public event PropertyChangedEventHandler? PropertyChanged;

        public int A
        {
            get => a;
            set
            {
                a = value;
                PropertyChanged?.Invoke(this, new(nameof(A)));
            }
        }

        public string Name
        {
            get => name;
            set
            {
                name = value;
                PropertyChanged?.Invoke(this, new(nameof(Name)));
            }
        }

        public ObservableDictionary<int, string> Map { get; } = new() { [1] = "one" };

        public List<int>? NoList =>
            null;

        public ObservableCollection<int>? NoRows =>
            null;

        public ObservableCollection<int> OtherRows { get; } = [];

        public ObservableCollection<int> Rows { get; } = [1];
    }

    sealed class Wrap(object? of)
    {
        public object? Of =>
            of;
    }

    class Plain
    {
        public Plain(object? of) =>
            Text = Said(of);

        public string Text { get; }
    }

    sealed class View(object? of, object? beside = null) :
        IDisposable
    {
        public object? Of =>
            of;

        public string Text { get; } = Said(of) + (beside is null ? "" : $" {Said(beside)}");

        public int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;
    }

    static string Said(object? one) =>
        one switch
        {
            null => "null",
            string text => text,
            View view => $"view of {view.Text}",
            Plain plain => $"plain of {plain.Text}",
            Wrap wrap => $"wrap of {Said(wrap.Of)}",
            IEnumerable all => $"[{string.Join(" ", all.Cast<object?>().Select(Said))}]",
            _ => $"{one}"
        };

    static int Count(object? one) =>
        ((IEnumerable)one!).Cast<object?>().Count();

    static object Known(object? one) =>
        one is null ? "closed" : "open";

    static string Tell(object? one) =>
        Said(one);

    [return: DisposeWhenDiscarded]
    static View ViewOf(object? of) =>
        new(of);

    static Expression<Func<T, object?>> Invoked<T>(Expression<Func<object?, object?>> lambda, Expression<Func<T, object?>> given) =>
        Expression.Lambda<Func<T, object?>>(Expression.Invoke(lambda, given.Body), given.Parameters);

    static Expression<Func<T, object?>> Tried<T>(Func<Expression, Expression> user, Expression<Func<T, object?>> given) =>
        Expression.Lambda<Func<T, object?>>(user(Expression.TryCatch(given.Body, Expression.Catch(typeof(Exception), Expression.Constant(null, given.Body.Type)))), given.Parameters);

    static Expression NewPlain(Expression of) =>
        Expression.New(typeof(Plain).GetConstructors().Single(), of);

    static Expression NewView(Expression of) =>
        Expression.New(typeof(View).GetConstructors().Single(), of, Expression.Constant(null, typeof(object)));

    static Expression Called(string method, Expression given) =>
        Expression.Convert(Expression.Call(typeof(WhatIsFollowedWhereItEnters).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!, given), typeof(object));

    static void FollowsAs<T>(T one, Action change, params Expression<Func<T, object?>>[] ways)
    {
        var wrong = new List<string>();
        var shown = ways.Select(way => (Way: way, Query: new CollectionObserver().ObserveReadOnlyList<T>(new[] { one }).ObserveSelect(way), Alone: new ExpressionObserver().Observe(way, one), Before: Said(way.Compile()(one)))).ToArray();
        change();
        foreach (var (way, query, alone, before) in shown)
        {
            var plain = Said(way.Compile()(one));
            Assert.AreNotEqual(before, plain, $"{way} shows no change");
            if ((plain, plain) != (Said(query[0]), Said(alone.Evaluation.Result)))
                wrong.Add($"{way}: {plain}, but {Said(query[0])} and {Said(alone.Evaluation.Result)}");
        }
        Assert.AreEqual("", string.Join("\n", wrong));
    }

    static void Stays<T>(T one, Action change, Func<object?, object?> arrives, params Expression<Func<T, object?>>[] ways)
    {
        var wrong = new List<string>();
        static View viewIn(object? shown) =>
            (View)(shown is KeyValuePair<object, object> pair ? pair.Value : shown!);
        var shown = ways.Select(way => (Way: way, Query: new CollectionObserver().ObserveReadOnlyList<T>(new[] { one }).ObserveSelect(way))).Select(both => (both.Way, both.Query, Before: viewIn(both.Query[0]), Arrived: arrives(both.Query[0]))).ToArray();
        change();
        foreach (var (way, query, before, arrived) in shown)
        {
            if (Equals(arrived, arrives(query[0])))
                wrong.Add($"{way}: nothing arrives");
            if (viewIn(query[0]) != before || before.TimesDisposed > 0)
                wrong.Add($"{way}: made anew");
        }
        Assert.AreEqual("", string.Join("\n", wrong));
    }

    static object? Beside(object? shown) =>
        ((KeyValuePair<object, object>)shown!).Key;

    static KeyValuePair<object, object> Pair(object beside, object view) =>
        new(beside, view);

    [TestMethod]
    public void InAListWithAnInitializer()
    {
        var rows = new ObservableCollection<int> { 1 };
        var observer = new CollectionObserver();
        FollowsAs<Item>(new(), () => rows.Add(2),
            t => t.NoList ?? new List<int>(rows) { 3 },
            t => (t.NoList ?? new List<int>(rows) { 3 }).Count,
            t => new List<int>(rows) { 3 },
            t => new View(t.NoList ?? new List<int>(rows) { 3 }, null),
            t => observer.ObserveReadOnlyList(new List<int>(rows) { 3 }));
    }

    [TestMethod]
    public void NotForAnObjectWhichDidNotGetToIt()
    {
        var rows = new ObservableCollection<int> { 1 };
        var (a, b) = (new Item(), new Item { A = 0 });
        foreach (var items in new[] { new[] { a, b }, [b, a] })
        {
            using var views = new CollectionObserver().ObserveReadOnlyList<Item>(items).ObserveSelect(t => ViewOf(Known(t.A > 0 ? rows : null)));
            var of = Array.IndexOf(items, b);
            var before = views[of];
            Assert.IsNotNull(before);
            b.A = 0;
            rows.Add(2);
            Assert.AreSame(before, views[of]);
        }
    }

    [TestMethod]
    public void NotEvenIfTheLambdaGetsToItBesideThat()
    {
        var rows = new ObservableCollection<int> { 1 };
        var one = new Item { A = 0 };
        Stays(one, () => rows.Add(2), Beside, t => new KeyValuePair<object, object>(rows.Count, ViewOf(Known(t.A > 0 ? rows : null))), t => new KeyValuePair<object, object>(rows.Count, new View(t.A > 0 ? rows : null, null)));
        Stays(one, () => one.Rows.Add(2), Beside, t => new KeyValuePair<object, object>(t.Rows.Count(), ViewOf(Known(t.A > 0 ? t.Rows : null))));
    }

    [TestMethod]
    public void NorWhenAnotherWayGetsToTheSame()
    {
        var rows = new ObservableCollection<int> { 1 };
        void Check(Expression<Func<Item, object?>> way)
        {
            var one = new Item();
            using var views = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(way);
            rows.Add(2);
            var before = views[0];
            Assert.IsNotNull(before);
            foreach (var a in new[] { 3, 1, 3, 3, 0 })
            {
                one.A = a;
                Assert.AreSame(before, views[0], $"{way} at {a}");
            }
            rows.Add(3);
            Assert.AreNotSame(before, views[0]);
        }
        Check(t => ViewOf(t.A > 1 ? rows : rows));
        Check(t => new View(t.A > 1 ? rows : rows, null));
        Check(t => ViewOf(t.A > 1 ? rows ?? t.Rows : rows));
        Check(t => ViewOf(t.A > 1 ? rows ?? (IEnumerable<int>)t.Rows : rows));
        Check(t => ViewOf(t.A > 1 ? (object)rows ?? t.Rows : rows));
    }

    [TestMethod]
    public void WhateverTypeTheElementHas()
    {
        var doc = new Doc { 1 };
        FollowsAs<IDoc>(doc, () => doc.Add(2), d => new Plain(d), d => new View(d, null), d => Count(d), d => Count(d) + d.Title.Length, d => ViewOf(d));
        FollowsAs<object>(doc, () => doc.Add(3), d => new Plain(d), d => new View(d, null), d => Count(d), d => ViewOf(d));
    }

    [TestMethod]
    public void WithinATry()
    {
        var (rows, other, one) = (new ObservableCollection<int> { 1 }, new ObservableCollection<int>(), new Item());
        Expression<Func<Item, object?>>[] given = [t => rows, t => t.A > 0 ? rows : other, t => rows ?? other, t => new object[] { rows }];
        FollowsAs(one, () => rows.Add(2), [.. given.Select(way => Tried(NewPlain, way)), .. given.Select(way => Tried(NewView, way)), .. given.Select(way => Tried(all => Called(nameof(Tell), all), way))]);
        FollowsAs(one, () => one.Rows.Add(2), Tried<Item>(all => Called(nameof(Tell), all), t => new object[] { t.Rows }), Tried<Item>(all => Called(nameof(Tell), all), t => t.Rows));
    }

    [TestMethod]
    public void AsAnArgumentOfAnInvokedLambda()
    {
        var (rows, one) = (new ObservableCollection<int> { 1 }, new Item());
        FollowsAs(one, () => one.Rows.Add(2), Invoked<Item>(x => Count(x), t => t.A > 0 ? t.Rows : rows), Invoked<Item>(x => Count(x), t => t.Rows ?? rows), Invoked<Item>(x => Count(x), t => t.Rows), Invoked<Item>(x => ViewOf(x), t => t.Rows));
        one.A = 0;
        FollowsAs(one, () => rows.Add(2), Invoked<Item>(x => Count(x), t => t.A > 0 ? t.Rows : rows), Invoked<Item>(x => new View(x, null), t => t.A > 0 ? t.Rows : rows), Invoked<Item>(x => new Plain(x), t => rows));
    }

    [TestMethod]
    public void AsAnArgumentOfAnInvokedLambdaFurtherInside()
    {
        var (rows, one) = (new ObservableCollection<int> { 1 }, new Item());
        FollowsAs(one, () => one.Rows.Add(2), Invoked<Item>(x => Tell(x), t => new Wrap(t.Rows)), Invoked<Item>(x => Tell(x), t => new object[] { t.Rows, rows }));
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void AsAnArgumentOfAnInvokedLambdaForWhichAConstructorStays()
    {
        var one = new Item();
        var before = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(Invoked<Item>(x => new KeyValuePair<object, object>(Count(x), new View(x, null)), t => t.Rows));
        var view = ((KeyValuePair<object, object>)before[0]!).Value;
        one.Rows.Add(2);
        Assert.AreEqual((2, true), ((int)((KeyValuePair<object, object>)before[0]!).Key, ReferenceEquals(view, ((KeyValuePair<object, object>)before[0]!).Value)));
    }

    [TestMethod]
    public void ByAMarkedMethod()
    {
        var one = new Item();
        FollowsAs(one, () => one.Rows.Add(2), t => ViewOf(t.Rows), t => ViewOf(t.NoRows ?? t.Rows), t => ViewOf(new object[] { t.Rows }), t => Tell(ViewOf(t.Rows)), t => ViewOf(new Wrap(t.Rows)));
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void ByAMethodAndNotByTheConstructorWithinIt()
    {
        var one = new Item();
        var asked = 0;
        string describe(View view) => $"{++asked} {view.Text}";
        Func<View, string> described = describe;
        View? seen = null;
        Func<View, View> noted = view => seen = view;
        using var texts = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => described(noted(new View(t, t.Rows))) + Count(t.Rows));
        var (before, times) = (seen, asked);
        one.Rows.Add(2);
        Assert.AreEqual((true, true, true), (ReferenceEquals(before, seen), asked > times, texts[0].EndsWith('2')));
    }

    [TestMethod]
    public void AsTheEntryOfAnElementWhichIsAnArray()
    {
        ObservableCollection<int>[] one = [[1]];
        FollowsAs(one, () => one[0].Add(2), t => new Plain(t[0]), t => new View(t[0], null), t => new List<int>(t[0]), t => Count(t[0]));
    }

    [TestMethod]
    public void AndAnObjectStaysThoughWhatChoseItsArgumentChanged()
    {
        var (rows, one) = (new ObservableCollection<int> { 0 }, new Item());
        Stays(one, () => rows.Add(1), Beside,
            t => new KeyValuePair<object, object>(rows.Count, new View(rows.Contains(0) ? t.Rows : t.OtherRows, null)),
            t => new KeyValuePair<object, object>(rows.Count, new View(rows[0], null)),
            t => new KeyValuePair<object, object>(rows.Count, new View(rows.Any() ? t.A : 5, null)),
            t => new KeyValuePair<object, object>(rows.Count, ViewOf(rows.Contains(0) ? t.Rows : t.OtherRows)),
            t => new KeyValuePair<object, object>(rows.Count, ViewOf(rows[0])));
    }

    [TestMethod]
    public void AsTheKeysAndValuesOfADictionary()
    {
        var (map, one) = (new ObservableDictionary<int, string> { [1] = "one" }, new Item());
        FollowsAs(one, () => one.Map.Add(2, "two"), t => t.Map.Keys.Count, t => Count(t.Map.Keys), t => Tell(t.Map.Values), t => t.Map.Values.Count());
        FollowsAs(one, () => map.Add(2, "two"), t => map.Keys.Count, t => Count(map.Keys), t => Tell(map.Values));
    }

    [TestMethod]
    public void AndAQueryChosenByWhatIsReadOnceForAllIsShared()
    {
        var rows = new ObservableCollection<int> { 1 };
        var observer = new CollectionObserver();
        using var a = observer.ObserveReadOnlyList<int>(new[] { 1, 2 });
        using var b = observer.ObserveReadOnlyList<int>(new[] { 3 });
        using var shown = observer.ObserveReadOnlyList<Item>(new Item[] { new(), new(), new() }).ObserveSelect(t => (rows[0] > 0 ? a : b).ObserveWhere(x => x > 0));
        var before = shown[0];
        Assert.IsTrue(shown.All(one => one == before));
        rows[0] = 2;
        rows.Add(3);
        Assert.IsTrue(shown.All(one => one == before && !one.IsDisposed));
        rows[0] = 0;
        Assert.AreEqual("[[3] [3] [3]]", Said(shown));
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void AndAQueryOfAnArrayIsOneForAll()
    {
        var (a, b) = (new ObservableCollection<int> { 1 }, new ObservableCollection<int> { 2 });
        var observer = new CollectionObserver();
        Item[] items = [new(), new(), new()];
        var all = observer.ObserveReadOnlyList<Item>(items);
        foreach (var way in new Expression<Func<Item, object?>>[] { t => observer.ObserveReadOnlyList(new[] { a, b }), t => observer.ObserveReadOnlyList(new[] { new[] { a }, new[] { b } }), t => new KeyValuePair<string, object>(t.Name, observer.ObserveReadOnlyList(new[] { a, b })) })
        {
            using var queries = all.ObserveSelect(way);
            object? One(int index) =>
                queries[index] is KeyValuePair<string, object> pair ? pair.Value : queries[index];
            var one = One(0);
            Assert.IsNotNull(one, $"{way}");
            void AreAll()
            {
                for (var i = 0; i < items.Length; ++i)
                    Assert.AreSame(one, One(i), $"{way} at {i}");
            }
            AreAll();
            items[1].Name += "b";
            items[0].Name += "c";
            AreAll();
            a.Add(3);
            items[2].Name += "d";
            AreAll();
        }
        using var own = all.ObserveSelect(t => observer.ObserveReadOnlyList(new[] { t.Rows }));
        Assert.AreNotSame(own[0], own[1]);
    }

    [NotByTheGraph("The graph keeps an object a lambda made and gives it to a method again, though that changed it")]
    [TestMethod]
    public void AndOnlyWhatHoldsSomethingMadeIsReadTwice()
    {
        var one = new Item();
        var asked = new Counter();
        using var labels = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new Label(new StringBuilder(), asked.Next(t.Name)));
        Assert.AreEqual(1, asked.Count);
        one.Name = "b";
        Assert.AreEqual(("b", 2), (labels[0].Text, asked.Count));
    }

    sealed class Counter
    {
        public int Count { get; private set; }

        public string Next(string said)
        {
            ++Count;
            return said;
        }
    }

    [TestMethod]
    public void AndAQueryOfAnArgumentStays()
    {
        var (rows, one) = (new ObservableCollection<int> { 1 }, new Item());
        var observer = new CollectionObserver();
        var ofArgument = Expression.Parameter(typeof(IReadOnlyList<int>));
        Expression<Func<IReadOnlyList<int>, object?>> observed = x => observer.ObserveReadOnlyList(x);
        Expression<Func<Item, IReadOnlyList<int>>> given = t => t.A > 0 ? rows : null!;
        using var queries = observer.ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(Expression.Lambda<Func<Item, object?>>(Expression.Invoke(observed, given.Body), given.Parameters));
        var before = queries[0];
        Assert.IsNotNull(before);
        rows.Add(2);
        Assert.AreEqual("[1 2]", Said(before));
        Assert.AreSame(before, queries[0]);
    }

    [TestMethod]
    public void AndAQueryOfTheElementAndOfSomethingCapturedIsItsOwn()
    {
        var (captain, items) = (new Item(), new Item[] { new(), new() { A = 2 } });
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyList<int>(new[] { 1, 2, 3, 4, 5 });
        using var queries = observer.ObserveReadOnlyList<Item>(items).ObserveSelect(t => all.ObserveTake(t.A + captain.A));
        var (one, other) = (queries[0], queries[1]);
        items[0].Name = "b";
        items[0].A = 1;
        Assert.AreEqual((true, true), (ReferenceEquals(one, queries[0]), ReferenceEquals(other, queries[1])));
        captain.A = 2;
        Assert.AreEqual("[[1 2 3] [1 2 3 4]]", Said(queries));
    }

    sealed class Gate :
        IDisposable
    {
        public Gate(string name, int a)
        {
            if (a == 0)
                throw new InvalidOperationException(name);
        }

        public bool IsDisposed { get; private set; }

        public void Dispose() =>
            IsDisposed = true;
    }

    [TestMethod]
    public void AndWhatCannotBeMadeAnewIsDisposedOfAtOnce()
    {
        var one = new Item();
        using var gates = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new Gate(t.Name, t.A));
        var before = gates[0];
        one.A = 0;
        Assert.IsTrue(before.IsDisposed);
        one.A = 1;
        Assert.AreEqual((false, false), (ReferenceEquals(before, gates[0]), gates[0].IsDisposed));
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void AndInsideWhatIsKeptItselfForAMarkedMethod()
    {
        var (rows, one) = (new ObservableCollection<int> { 1 }, new Item());
        FollowsAs(one, () => one.Rows.Add(2), t => ViewOf(ViewOf(t.Rows)));
        FollowsAs(one, () => rows.Add(2), t => ViewOf(new View(rows, null)), t => new View(ViewOf(rows), null));
        foreach (var way in new Expression<Func<Item, View>>[] { t => ViewOf(new View(t.Rows, null)), t => ViewOf(new Wrap(new View(t.Rows, null))) })
        {
            using var views = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(way);
            object? Inside() =>
                views[0].Of is Wrap wrap ? wrap.Of : views[0].Of;
            var (before, inside) = (views[0], Inside());
            one.Rows.Add(3);
            Assert.AreNotSame(before, views[0]);
            Assert.AreSame(inside, Inside());
        }
    }

    [TestMethod]
    public void ButNotForWhatWasOnlyReadOnTheWay()
    {
        var (one, other) = (new Item(), new Item());
        var items = new ObservableCollection<Item> { other };
        var lists = new ObservableCollection<ObservableCollection<int>> { new() { 1 } };
        foreach (var way in new Expression<Func<Item, object?>>[] { t => new View(items[0].Rows, items.Count), t => new View(lists[0], lists.Count), t => ViewOf(lists[0]), t => ViewOf(items[0].Rows), t => new View(items[0].Rows, null), t => new View(lists[0], null) })
        {
            using var seen = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(way);
            var isBesideTheCount = $"{way}".Contains(".Count");
            var before = seen[0];
            Assert.IsNotNull(before);
            items.Add(new());
            lists.Add(new());
            Assert.AreEqual(isBesideTheCount, !ReferenceEquals(before, seen[0]), $"{way}");
            before = seen[0];
            lists[0] = new(lists[0]);
            Assert.AreEqual($"{way}".Contains("lists"), !ReferenceEquals(before, seen[0]), $"{way}");
        }
    }

    [TestMethod]
    public void NorWhenAnotherWayGetsToTheSameObject()
    {
        var (one, other) = (new Item(), new Item());
        foreach (var way in new Expression<Func<Item, object?>>[] { t => ViewOf(t.A > 1 ? other : t.NoList ?? (object)other), t => ViewOf(t.A > 1 ? (object)other : other) })
        {
            one.A = 1;
            using var views = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(way);
            var before = views[0];
            Assert.IsNotNull(before);
            foreach (var a in new[] { 3, 1, 3 })
            {
                one.A = a;
                Assert.AreSame(before, views[0], $"{way} at {a}");
            }
        }
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void ButNotWhereAMethodHandsOnAnArgument()
    {
        var (rows, one) = (new ObservableCollection<int> { 1 }, new Item());
        using var views = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(Invoked<Item>(x => new View(Same(x), null), t => t.A > 0 ? rows : t.Rows));
        var before = views[0];
        Assert.IsNotNull(before);
        rows.Add(2);
        Assert.AreSame(before, views[0]);
    }

    static object? Same(object? one) =>
        one;

    sealed class Counted
    {
        public Counted(Counter counter, int a) =>
            counter.Next($"{a}");
    }

    [NotByTheGraph("The graph has equal parts share one node, and so one object made")]
    [TestMethod]
    public void AndWhatIsMadeForAnObjectIsMadeOnce()
    {
        var (one, made) = (new Item(), new Counter());
        using var views = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new View(new Counted(made, t.A), t.Name));
        Assert.AreEqual(1, made.Count);
        one.A = 2;
        Assert.AreEqual(2, made.Count);
        one.Name = "b";
        Assert.AreEqual(3, made.Count);
        one.A = 3;
        Assert.AreEqual(4, made.Count);
    }

    [TestMethod]
    public void NorForWhatOnlyItsNeighborGotTo()
    {
        var (rows, other, one) = (new ObservableCollection<int> { 1 }, new ObservableCollection<int> { 1 }, new Item());
        using var pairs = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new KeyValuePair<View, View>(new View(other, null), ViewOf(t.A > 1 ? rows : null)));
        var (neighbor, view) = (pairs[0].Key, pairs[0].Value);
        other.Add(2);
        Assert.AreEqual((false, true), (ReferenceEquals(neighbor, pairs[0].Key), ReferenceEquals(view, pairs[0].Value)));
    }

    [TestMethod]
    public void NorWhenItIsGotToUnderAnotherName()
    {
        var (rows, one) = (new ObservableCollection<int> { 1 }, new Item());
        var (t, taken) = (Expression.Parameter(typeof(Item)), Expression.Parameter(rows.GetType()));
        var converted = Expression.Coalesce(Expression.Constant(rows), Expression.Constant(null, typeof(object)), Expression.Lambda(Expression.Convert(taken, typeof(object)), taken));
        var given = Expression.Condition(Expression.GreaterThan(Expression.Property(t, nameof(Item.A)), Expression.Constant(1)), converted, Expression.Convert(Expression.Constant(rows), typeof(object)));
        using var views = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(Expression.Lambda<Func<Item, object?>>(Called(nameof(ViewOf), given), t));
        rows.Add(2);
        var before = views[0];
        Assert.IsNotNull(before);
        one.A = 2;
        Assert.AreSame(before, views[0]);
        rows.Add(3);
        Assert.AreNotSame(before, views[0]);
        before = views[0];
        one.A = 1;
        Assert.AreSame(before, views[0]);
    }

    [TestMethod]
    public void NorForAnObjectWhichHoldsNothing()
    {
        var (other, one) = (new Item(), new Item());
        using var views = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => ViewOf(KindOf(t.A > 1 ? other : null)));
        var before = views[0];
        Assert.IsNotNull(before);
        one.A = 2;
        Assert.AreSame(before, views[0]);
    }

    static readonly object kind = new();

    static object KindOf(object? one) =>
        one is Doc ? "doc" : kind;

    [TestMethod]
    public void InACapturedStructure()
    {
        var rows = new ObservableCollection<int> { 1 };
        var box = (Rows: rows, 1);
        FollowsAs<Item>(new(), () => rows.Add(2), t => new Plain(box.Rows), t => new View(box.Rows, null), t => Count(box.Rows));
    }

    sealed class Options
    {
        public object? A { get; set; }
        public object? B { get; set; }
    }

    sealed class Label :
        IDisposable
    {
        public Label(StringBuilder builder, string name)
        {
            Text = $"{builder.Append(name)}";
            of = builder;
        }

        readonly StringBuilder of;

        public bool IsSame(StringBuilder other) =>
            of == other;

        public string Text { get; }

        public void Dispose()
        {
        }

        public override string ToString() =>
            Text;
    }

    sealed class Around(Label label, object? of) :
        IDisposable
    {
        public Label Label =>
            label;

        public object? Of =>
            of;

        public void Dispose()
        {
        }

        public override string ToString() =>
            $"{label} {Said(of)}";
    }

    [TestMethod]
    public void AndWhatIsMadeForAnObjectStaysWithIt()
    {
        var (rows, one) = (new ObservableCollection<int> { 1 }, new Item());
        var observer = new CollectionObserver();
        Stays(one, () => one.Name = "b", Beside,
            t => new KeyValuePair<object, object>(t.Name, new View(new Options { A = t.A, B = new Wrap(t.Rows) }, null)),
            t => new KeyValuePair<object, object>(t.Name, new View(new object[] { t.A, new object[] { t.A } }, null)),
            t => new KeyValuePair<object, object>(t.Name, new View(new List<int>(rows) { 3 }, null)),
            t => new KeyValuePair<object, object>(t.Name, new View(t.A > 0 ? new Wrap(t.A) : null, null)),
            t => new KeyValuePair<object, object>(t.Name, new View(t.NoList ?? new List<int>(rows), null)),
            t => new KeyValuePair<object, object>(t.Name, ViewOf(new Options { A = new List<object> { t.A } })),
            t => new KeyValuePair<object, object>(t.Name, ViewOf(t.A > 0 ? new[] { t.A } : null)));
        using var queries = observer.ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new KeyValuePair<object, object>(t.Name, observer.ObserveReadOnlyList(new List<int>(rows) { 3 })));
        var before = queries[0].Value;
        one.Name = "c";
        Assert.AreEqual(("c", true), (queries[0].Key, ReferenceEquals(before, queries[0].Value)));
        FollowsAs(one, () => rows.Add(2), t => new View(new[] { rows }[0], null), t => new View(new[] { new[] { rows } }[0][0], null), t => new View(new List<int>(rows) { 3 }, null), t => new View(new Wrap(new Wrap(rows)), null), t => ViewOf(new Wrap(new Wrap(rows))), t => new View(t.A > 0 ? new Wrap(rows) : null, null));
        FollowsAs(one, () => one.Rows.Add(2), t => ViewOf(new Wrap(new Wrap(t.Rows))));
        FollowsAs(one, () => one.A = 2, t => new View(new Wrap(new object[] { t.A }), null), t => new View(t.A > 1 ? new Wrap(t.A) : new Wrap(5), null));
    }

    [NotByTheGraph("The graph keeps an object a lambda made and gives it to a method again, though that changed it")]
    [TestMethod]
    public void ButIsMadeAnewWithIt()
    {
        var one = new Item();
        using var labels = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new Label(new StringBuilder(), t.Name));
        using var either = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new Label(t.A > 0 ? new StringBuilder("+") : new StringBuilder(), t.Name));
        using var around = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new Around(new Label(new StringBuilder(), t.Name), new Wrap(t.A)));
        using var plain = new CollectionObserver().ObserveReadOnlyList<Item>(new[] { one }).ObserveSelect(t => new View(new Wrap(new StringBuilder().Append(t.Name)), t.A));
        foreach (var name in new[] { "b", "c" })
        {
            one.Name = name;
            Assert.AreEqual($"{name} +{name} {name} wrap of 1 wrap of {name} 1", $"{labels[0]} {either[0]} {around[0]} {plain[0].Text}");
        }
        one.A = 0;
        var label = around[0].Label;
        Assert.AreEqual("c c c wrap of 0 wrap of c 0", $"{labels[0]} {either[0]} {around[0]} {plain[0].Text}");
        one.A = 2;
        Assert.AreSame(label, around[0].Label);
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void ButTheRowsOfTheElementNotForAConstructor()
    {
        var one = new Item();
        Stays(one, () => one.Rows.Add(2), Beside, t => new KeyValuePair<object, object>(t.Rows.Count, new View(t, t.Rows)), t => new KeyValuePair<object, object>(Count(t.Rows), new View(t.NoRows ?? t.Rows, null)), t => new KeyValuePair<object, object>(Count(t.Rows), new View(new object[] { t.Rows }, null)));
    }
}
