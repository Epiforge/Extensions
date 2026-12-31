namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// A lambda makes one thing from another: once that is let go of, nobody goes on using it, and nothing goes which is still shown
/// </summary>
[TestClass]
public class WhatWasMadeFromSomethingGoneGoes
{
    public WhatWasMadeFromSomethingGoneGoes()
    {
        numbers = observer.ObserveReadOnlyList(source);
        (one, other) = (new(), new());
        those = observer.ObserveReadOnlyList(new ObservableCollection<Item> { one, other });
        Tag.UsedLate = 0;
    }

    readonly IObservableCollectionQuery<int> numbers;
    readonly CollectionObserver observer = new();
    readonly Item one;
    readonly Item other;
    readonly ObservableCollection<int> source = [1, 2, 3];
    readonly IObservableCollectionQuery<Item> those;

    /// <summary>
    /// The tag can't be made anew, or what else it is given to can't
    /// </summary>
    [TestMethod]
    [DataRow("itself")]
    [DataRow("in a pair")]
    [DataRow("in an array")]
    [DataRow("in what a method makes of it")]
    [DataRow("given to another which fails")]
    public void WhenALaterReadingThrows(string way)
    {
        Expression<Func<Item, Tag, int>> toTwo = (item, tag) => CountBy(numbers, tag).Evaluation.Result + (item.IsOpen ? 0 : Failing(tag, item.Limit).Name);
        using var shown = way switch
        {
            "itself" => those.ObserveSelect(item => CountBy(numbers, Tag.Of(item.Name)).Evaluation.Result),
            "in a pair" => those.ObserveSelect(item => CountByPair(numbers, new KeyValuePair<Tag, int>(Tag.Of(item.Name), 1)).Evaluation.Result),
            "in an array" => those.ObserveSelect(item => CountByAll(numbers, new[] { Tag.Of(item.Name) }).Evaluation.Result),
            "in what a method makes of it" => those.ObserveSelect(item => CountByAll(numbers, Wrapped(Tag.Of(item.Name))).Evaluation.Result),
            _ => those.ObserveSelect(With(toTwo, item => Tag.Of(item.Name)))
        };
        Assert.AreEqual(3, shown[0]);
        if (way == "given to another which fails")
        {
            one.Limit = -1;
            one.IsOpen = false;
        }
        else
            one.Name = -1;
        Assert.IsNotNull(shown.OperationFault);
        source.Add(4);
        Assert.AreEqual(0, Tag.UsedLate);
        (one.Name, one.Limit) = (2, 2);
        one.IsOpen = true;
        Assert.AreEqual(4, shown[0]);
        source.Add(5);
        Assert.AreEqual((5, 0), (shown[0], Tag.UsedLate));
    }

    /// <summary>
    /// The tag is made anew outside the branch which made something from it, and which isn't taken
    /// </summary>
    [TestMethod]
    [DataRow("itself")]
    [DataRow("in a pair")]
    [DataRow("in another it makes")]
    public void InABranchWhichIsNotTaken(string way)
    {
        using var shown = those.ObserveSelect(With(way switch
        {
            "itself" => (item, tag) => item.IsOpen ? CountBy(numbers, tag).Evaluation.Result : -1,
            "in a pair" => (item, tag) => item.IsOpen ? CountByPair(numbers, new KeyValuePair<Tag, int>(tag, 1)).Evaluation.Result : -1,
            _ => (item, tag) => item.IsOpen ? CountBy(numbers, Tag.Over(tag)).Evaluation.Result : -1
        }, item => Tag.Of(item.Name)));
        one.IsOpen = false;
        one.Name = 2;
        source.Add(4);
        Assert.AreEqual((-1, 0), (shown[0], Tag.UsedLate));
        one.IsOpen = true;
        Assert.AreEqual((4, 0), (shown[0], Tag.UsedLate));
    }

    /// <summary>
    /// A query for all elements is made anew while one of them doesn't take the branch where another query was made which reads it
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhenItIsForAll(bool isForEach)
    {
        var limits = new Item { Limit = 2 };
        var isUsedLate = false;
        Func<IObservableCollectionQuery<int>, int, bool> isThere = (first, _) =>
        {
            try
            {
                using var count = first.ObserveCount();
                return true;
            }
            catch (ObjectDisposedException)
            {
                isUsedLate = true;
                return false;
            }
        };
        Expression<Func<Item, IObservableCollectionQuery<int>, int>> count = isForEach
            ? (item, first) => item.IsOpen ? CountAmong(numbers, first, item.Name, isThere).Evaluation.Result : -1
            : (item, first) => item.IsOpen ? CountAmong(numbers, first, 1, isThere).Evaluation.Result : -1;
        using var shown = those.ObserveSelect(With(count, item => numbers.ObserveTake(limits.Limit)));
        one.IsOpen = false;
        limits.Limit = 3;
        source.Add(4);
        Assert.IsFalse(isUsedLate);
        one.IsOpen = true;
        source.Add(5);
        Assert.AreEqual((5, 5, false), (shown[0], shown[1], isUsedLate));
    }

    /// <summary>
    /// The query for all elements is the first thing a method of the app is given
    /// </summary>
    [TestMethod]
    public void WhenAMethodIsGivenItFirst()
    {
        var limits = new Item { Limit = 2 };
        var isUsedLate = false;
        Func<IObservableCollectionQuery<int>, int, bool> isThere = (first, _) =>
        {
            try
            {
                using var count = first.ObserveCount();
                return true;
            }
            catch (ObjectDisposedException)
            {
                isUsedLate = true;
                return false;
            }
        };
        using var shown = those.ObserveSelect(item => item.IsOpen ? CountBeside(numbers.ObserveTake(limits.Limit), numbers, item.Name, isThere).Evaluation.Result : -1);
        one.IsOpen = false;
        limits.Limit = 3;
        source.Add(4);
        Assert.IsFalse(isUsedLate);
        one.IsOpen = true;
        source.Add(5);
        Assert.AreEqual((5, 5, false), (shown[0], shown[1], isUsedLate));
    }

    /// <summary>
    /// Something fails which was given the tag or the query, and the lambda shows that itself instead
    /// </summary>
    [NotByTheGraph("The graph goes on hearing a branch which it has taken once")]
    [TestMethod]
    public void ButNotWhatWasGivenToOneWhichFailed()
    {
        Expression<Func<Item, Tag, Tag>> way = (item, tag) => Failing(tag, item.Limit);
        Expression<Func<Item, IObservableCollectionQuery<int>, IObservableCollectionQuery<int>>> wayOfQuery = (item, query) => FailingQuery(query, item.Limit);
        var limits = new Item { Limit = 2 };
        using var alone = observer.ObserveReadOnlyList(new ObservableCollection<Item> { one });
        using var shown = alone.ObserveSelect(OrWhatItWasGiven(way, item => Tag.Of(item.Name)));
        using var queries = alone.ObserveSelect(OrWhatItWasGiven(wayOfQuery, _ => numbers.ObserveTake(limits.Limit)));
        for (var i = 0; i < 3; ++i)
        {
            one.Limit = -1 - i;
            Assert.IsFalse(shown[0].IsGone);
            Assert.HasCount(2, queries[0]);
            using (var count = queries[0].ObserveCount())
                Assert.AreEqual(2, count.Evaluation.Result);
            one.Limit = i;
            Assert.IsFalse(shown[0].IsGone);
            one.Name = i + 1;
            Assert.IsFalse(((Tag)shown[0].Source!).IsGone);
        }
    }

    static Expression<Func<Item, TGiven>> OrWhatItWasGiven<TGiven>(Expression<Func<Item, TGiven, TGiven>> way, Expression<Func<Item, TGiven>> given) =>
        Expression.Lambda<Func<Item, TGiven>>(Expression.Invoke(way.Update(Expression.TryCatch(way.Body, Expression.Catch(typeof(Exception), way.Parameters[1])), way.Parameters), given.Parameters[0], given.Body), given.Parameters);

    /// <summary>
    /// The app hands out one list several times, and counts its uses: once one place gets another, what was made from it at the other place stays
    /// </summary>
    [TestMethod]
    public void ButNotWhatWasMadeFromTheSameObjectElsewhere()
    {
        using var shown = those.ObserveSelect(item => new KeyValuePair<Tag, Tag>(Tag.Over(Rows(item.Name)), Tag.Over(Rows(item.Limit))));
        var before = shown[0];
        one.Limit = 1;
        Assert.AreSame(before.Key, shown[0].Key);
        Assert.AreEqual((false, true, false), (shown[0].Key.IsGone, before.Value.IsGone, shown[0].Value.IsGone));
    }

    /// <summary>
    /// Another was to be made first, and failed, so the lambda made it from something else
    /// </summary>
    [NotByTheGraph("The graph goes on hearing a branch which it has taken once")]
    [TestMethod]
    public void ButNotWhatWasMadeFromTheOtherOne()
    {
        var item = Expression.Parameter(typeof(Item));
        Expression of(string name) =>
            Expression.Call(typeof(Tag).GetMethod(nameof(Tag.Of))!, Expression.Property(item, name));
        using var shown = those.ObserveSelect(Expression.Lambda<Func<Item, Tag>>(Expression.Call(typeof(Tag).GetMethod(nameof(Tag.Over))!, Expression.TryCatch(of(nameof(Item.Name)), Expression.Catch(typeof(Exception), of(nameof(Item.Limit))))), item));
        foreach (var (name, limit) in new[] { (-1, 1), (-2, 1), (3, 1), (-1, 2), (-1, 2) })
        {
            (one.Name, one.Limit) = (name, limit);
            Assert.IsFalse(shown[0].IsGone, $"{name} {limit}");
            Assert.IsFalse(((Tag)shown[0].Source!).IsGone, $"{name} {limit}");
        }
    }

    static bool AreOn(IEnumerable<Tag> tags, int number) =>
        tags.All(tag => tag.IsOn(number));

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> CountAmong(IObservableCollectionQuery<int> numbers, IObservableCollectionQuery<int> first, int more, Func<IObservableCollectionQuery<int>, int, bool> isThere) =>
        numbers.ObserveCount(number => isThere(first, number + more));

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> CountBeside(IObservableCollectionQuery<int> first, IObservableCollectionQuery<int> numbers, int more, Func<IObservableCollectionQuery<int>, int, bool> isThere) =>
        CountAmong(numbers, first, more, isThere);

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> CountBy(IObservableCollectionQuery<int> numbers, Tag tag) =>
        numbers.ObserveCount(number => tag.IsOn(number));

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> CountByAll(IObservableCollectionQuery<int> numbers, IEnumerable<Tag> tags) =>
        numbers.ObserveCount(number => AreOn(tags, number));

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> CountByPair(IObservableCollectionQuery<int> numbers, KeyValuePair<Tag, int> pair) =>
        numbers.ObserveCount(number => pair.Key.IsOn(number));

    [return: DisposeWhenDiscarded]
    static Tag Failing(Tag tag, int limit) =>
        limit < 0 ? throw new ArgumentOutOfRangeException(nameof(limit)) : Tag.Over(tag);

    [return: DisposeWhenDiscarded]
    static IObservableCollectionQuery<int> FailingQuery(IObservableCollectionQuery<int> query, int limit) =>
        limit < 0 ? throw new ArgumentOutOfRangeException(nameof(limit)) : query.ObserveWhere(number => number > 0);

    [return: DisposeWhenDiscarded]
    static IEnumerable<int> Rows(int number) =>
        number == 0 ? Array.Empty<int>() : [number];

    static Expression<Func<Item, int>> With<TGiven>(Expression<Func<Item, TGiven, int>> lambda, Expression<Func<Item, TGiven>> given) =>
        Expression.Lambda<Func<Item, int>>(Expression.Invoke(lambda, given.Parameters[0], given.Body), given.Parameters);

    static IEnumerable<Tag> Wrapped(Tag tag) =>
        [tag];

    sealed class Item :
        INotifyPropertyChanged
    {
        public bool IsOpen
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(IsOpen)));
            }
        } = true;

        public int Limit
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Limit)));
            }
        }

        public int Name
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Name)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Tag(object? source, int name) :
        IDisposable
    {
        [ThreadStatic]
        internal static int UsedLate;

        internal bool IsGone { get; private set; }

        public int Name { get; } = name;

        internal object? Source { get; } = source;

        public void Dispose() =>
            IsGone = true;

        public bool IsOn(int number)
        {
            if (IsGone || Source is Tag { IsGone: true })
                ++UsedLate;
            return number > 0;
        }

        [return: DisposeWhenDiscarded]
        public static Tag Of(int name) =>
            name < 0 ? throw new ArgumentOutOfRangeException(nameof(name)) : new(null, name);

        [return: DisposeWhenDiscarded]
        public static Tag Over(object source) =>
            new(source, 0);
    }
}
