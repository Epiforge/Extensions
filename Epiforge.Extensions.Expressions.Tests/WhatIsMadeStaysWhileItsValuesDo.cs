namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class WhatIsMadeStaysWhileItsValuesDo
{
    static readonly ConditionalWeakTable<IEnumerable<int>, IEnumerable<int>> through = [];

    struct Gapped
    {
        public byte First;
        public long Second, Third, Fourth, Fifth;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct Overlaid
    {
        [FieldOffset(0)]
        public int Whole;
        [FieldOffset(0)]
        public short Half;
        [FieldOffset(0)]
        public byte Quarter;
        [FieldOffset(4)]
        public byte Rest;
    }

    [StructLayout(LayoutKind.Sequential, Size = 16)]
    struct Roomy
    {
        public int First;
    }

#if NET8_0_OR_GREATER
    [InlineArray(3)]
    struct Three
    {
        public int First;
    }

    [InlineArray(2)]
    struct Texts
    {
        public string First;
    }
#endif

    static readonly object shared = new();

    static string Announced<T>(T value, T next)
    {
        var carrier = new Carrier<T>(value);
        var query = new CollectionObserver().ObserveReadOnlyList(new[] { carrier }).ObserveSelect(carrier => new Wrapper<T>(carrier.Value));
        var times = 0;
        query.CollectionChanged += (_, _) => ++times;
        var made = query[0];
        carrier.Value = next;
        return (made.IsDisposed, times) switch
        {
            (false, 0) => "stays",
            (true, 1) => "made again",
            var other => $"{other}"
        };
    }

    delegate void Setter<T>(ref T value);

    static T Filled<T>(byte with, Setter<T> set)
    {
        var values = new T[1];
        MemoryMarshal.CreateSpan(ref Unsafe.As<T, byte>(ref values[0]), Unsafe.SizeOf<T>()).Fill(with);
        set(ref values[0]);
        return values[0];
    }

    static void Set(ref (int?, long, long, long, long) tuple)
    {
        Unsafe.As<int?, bool>(ref tuple.Item1) = false;
        (tuple.Item2, tuple.Item3, tuple.Item4, tuple.Item5) = (1, 2, 3, 4);
    }

    static void Set(ref Overlaid overlaid) =>
        (overlaid.Whole, overlaid.Rest) = (1 << 20, 1);

    static void Set(ref Gapped gapped) =>
        (gapped.First, gapped.Second, gapped.Third, gapped.Fourth, gapped.Fifth) = (1, 2, 0, 0, 0);

    static string Text(string text) =>
        new(text.ToCharArray());

    sealed class Lane(Runner runner, IEnumerable<int>? splits = null) :
        IDisposable
    {
        public bool IsDisposed { get; private set; }

        public int Splits { get; } = splits?.Count() ?? 0;

        public Runner Runner =>
            runner;

        public void Dispose() =>
            IsDisposed = true;
    }

    /// <summary>
    /// A collection which speaks for itself only through others
    /// </summary>
    sealed class Relay :
        IEnumerable<int>,
        INotifyCollectionChanged
    {
        readonly List<int> items = [];

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Add(int item)
        {
            items.Add(item);
            CollectionChanged?.Invoke(new(), new(NotifyCollectionChangedAction.Add, item, items.Count - 1));
        }

        public IEnumerator<int> GetEnumerator() =>
            items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// Shows what is in a collection, but isn't one and announces nothing
    /// </summary>
    sealed class Reel(IEnumerable<int> items)
    {
        static readonly ConditionalWeakTable<IEnumerable<int>, Reel> reels = [];

        public int Count =>
            items.Count();

        public static Reel Of(IEnumerable<int> items) =>
            reels.GetValue(items, static items => new(items));
    }

    sealed class Strip(Reel reel) :
        IDisposable
    {
        public int Count { get; } = reel.Count;

        public void Dispose()
        {
        }
    }

    sealed class Track(int count, Lane lane)
    {
        public int Count =>
            count;

        public Lane Lane =>
            lane;
    }

    /// <summary>
    /// Yields the same sequence each time, which shows what is in the collection and announces nothing
    /// </summary>
    static IEnumerable<int> Through(IEnumerable<int> splits) =>
        through.GetValue(splits, static splits => splits.Select(split => split));

    static IEnumerable<int> Unchanged(IEnumerable<int> splits) =>
        splits;

    /// <summary>
    /// Makes a lane as a method does, for which what is in the collection it is given counts
    /// </summary>
    [return: DisposeWhenDiscarded]
    static Lane LaneOf(Runner runner, IEnumerable<int>? splits) =>
        new(runner, splits);

    [return: DisposeWhenDiscarded]
    static Strip StripOf(Reel reel) =>
        new(reel);

    /// <summary>
    /// An element which announces its collection as a property, also when it is the same
    /// </summary>
    sealed class Page :
        INotifyPropertyChanged
    {
        int count = 1;
        string name = "page";
        ObservableCollection<int> rows = [1];

        public event PropertyChangedEventHandler? PropertyChanged;

        public readonly ObservableCollection<int> Field = [1];

        public int TimesAsked { get; set; }

        public object? Unset { get; }

        public void AnnounceAll() =>
            PropertyChanged?.Invoke(this, new(null));

        public int Count
        {
            get => count;
            set
            {
                count = value;
                PropertyChanged?.Invoke(this, new(nameof(Count)));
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

        public ObservableCollection<int> Rows
        {
            get => rows;
            set
            {
                rows = value;
                PropertyChanged?.Invoke(this, new(nameof(Rows)));
            }
        }
    }

    class Tab(Page? page = null, object? rows = null, bool isWide = false)
    {
        public bool IsOpen { get; set; }

        public bool IsWide =>
            isWide;

        public int Number { get; set; }

        public Page? Page { get; set; } = page;

        public object? Rows { get; set; } = rows;
    }

    sealed class DisposableTab(Page page, object? rows = null, bool isWide = false) :
        Tab(page, rows, isWide),
        IDisposable
    {
        public int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;
    }

    sealed class View(object name, object? tab)
    {
        public object Name =>
            name;

        public object? Tab =>
            tab;
    }

    /// <summary>
    /// A collection which announces something of its own
    /// </summary>
    sealed class Shelf :
        ObservableCollection<int>
    {
        bool isOpen = true;
        IObservableCollectionQuery<int>? more;

        public bool IsOpen
        {
            get => isOpen;
            set
            {
                isOpen = value;
                OnPropertyChanged(new(nameof(IsOpen)));
            }
        }

        public ObservableCollection<int>[] Many { get; } = [[1]];

        public IObservableCollectionQuery<int> More =>
            more ??= new CollectionObserver().ObserveReadOnlyList(Rows).ObserveWhere(row => row > 0);

        public ObservableCollection<int>? None =>
            null;

        public ObservableCollection<int> Rows { get; } = [1];

        public DisposableTab Tab
        {
            [return: DisposeWhenDiscarded]
            get => new(page);
        }

        public void Announce(string? name) =>
            OnPropertyChanged(new(name));
    }

    /// <summary>
    /// Can only be made from what isn't empty
    /// </summary>
    sealed class Full :
        IDisposable
    {
        public Full(ObservableCollection<int> rows) =>
            Assert.AreNotEqual(0, rows.Count);

        public void Dispose()
        {
        }
    }

    static readonly ObservableCollection<int> common = [1];
    static readonly Page page = new();

    /// <summary>
    /// What is to be disposed of stays as long as its constructor is given the same, and anything else until the lambda is read again. A captured collection is another when its contents change, and so is a query which the lambda makes, since nobody else can say so
    /// </summary>
    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndSoDoesWhatIsMadeByAConstructor(bool isAlone)
    {
        const string onlyDisposables = "stays if it is to be disposed of";
        var wrong = new List<string>();
        void Check(string what, string expected, Action<Page> change, params Expression<Func<Page, object?>>[] ways)
        {
            for (var i = 0; i < ways.Length; ++i)
            {
                var page = new Page();
                using var alone = isAlone ? new ExpressionObserver().Observe(ways[i], page) : null;
                using var queried = isAlone ? null : new CollectionObserver().ObserveReadOnlyList<Page>([page]).ObserveSelect(ways[i]);
                object? Shown() =>
                    (alone is null ? queried![0] : alone.Evaluation.Result) is var shown && shown is View view ? view.Tab : shown;
                var before = Shown();
                change(page);
                var after = Shown();
                var found = before is null ? "is nothing" : ReferenceEquals(before, after) ? "stays" : "is made anew";
                if (found != (expected == onlyDisposables ? before is DisposableTab ? "stays" : "is made anew" : expected) || before is DisposableTab { TimesDisposed: var times } && times != (found == "stays" ? 0 : 1))
                    wrong.Add($"{what}, way {i + 1}, {found}");
            }
        }
        void AddRow(Page page) =>
            page.Rows.Add(2);
        void Rename(Page page) =>
            page.Name = "other";
        void ExchangeRows(Page page) =>
            page.Rows = [1];
        void Recount(Page page) =>
            ++page.Count;
        var rows = new ObservableCollection<int> { 1 };
        object asAnything = rows;
        var another = new Page();
        var count = 1;
        using var all = new CollectionObserver().ObserveReadOnlyList(rows);
        static Expression<Func<Page, object?>> Invoked(Expression<Func<object?, object?>> lambda, Expression<Func<object?>> given) =>
            Expression.Lambda<Func<Page, object?>>(Expression.Invoke(lambda, given.Body), Expression.Parameter(typeof(Page)));
        Expression<Func<object?, object?>> itself = one => one;
        static Expression<Func<Page, object?>> From(object rows, Func<Expression, Expression> way)
        {
            var page = Expression.Parameter(typeof(Page));
            return Expression.Lambda<Func<Page, object?>>(Expression.New(typeof(DisposableTab).GetConstructors().Single(), page, way(Expression.Constant(rows)), Expression.Constant(false)), page);
        }
        static Expression<Func<Page, object?>> Either(object rows, Expression<Func<Page, object?>> other)
        {
            var conversion = Expression.Parameter(typeof(object));
            return Expression.Lambda<Func<Page, object?>>(Expression.New(typeof(DisposableTab).GetConstructors().Single(), other.Parameters[0], Expression.Coalesce(Expression.Constant(rows, typeof(object)), Expression.Convert(other.Body, typeof(object)), Expression.Lambda(conversion, conversion)), Expression.Constant(false)), other.Parameters);
        }
        Expression<Func<Page, object?>>[] given = [page => new Tab(page, page.Rows, false), page => new DisposableTab(page, page.Rows, false)];
        Expression<Func<Page, object?>>[] givenBeside = [page => new View(page.Name, new Tab(page, page.Rows, false)), page => new View(page.Name, new DisposableTab(page, page.Rows, false)), page => new View(page.Name, new Tab { Page = page, Rows = page.Rows })];
        Expression<Func<Page, object?>>[] inArrays = [page => new View(page.Name, new Tab(page, new[] { page.Rows }, false)), page => new View(page.Name, new DisposableTab(page, new[] { page.Rows }, false)), page => new View(page.Name, new Tab(page, new List<object> { page.Rows }, false))];
        Expression<Func<Page, object?>>[] inArraysAlone = [page => new Tab(page, new[] { page.Rows }, false), page => new DisposableTab(page, new[] { page.Rows }, false), page => new[] { page.Rows }, page => new List<object> { page.Rows }];
        Expression<Func<Page, object?>>[] copied = [page => new Tab(page, page.Rows.ToList(), false), page => new DisposableTab(page, page.Rows.ToList(), false)];
        Check("rows, one is added", "stays", AddRow, given);
        Check("rows, there are others", "is made anew", ExchangeRows, given);
        Check("rows beside a name, one is added", "stays", AddRow, givenBeside);
        Check("rows beside a name, that changes", onlyDisposables, Rename, givenBeside);
        Check("rows beside a name, there are others", "is made anew", ExchangeRows, givenBeside);
        Check("rows in an array, one is added", "stays", AddRow, [.. inArrays, .. inArraysAlone]);
        Check("rows in an array beside a name, that changes", onlyDisposables, Rename, inArrays);
        Check("rows in an array, there are others", "is made anew", ExchangeRows, [.. inArrays, .. inArraysAlone]);
        Check("copied rows, one is added", "is made anew", AddRow, copied);
        Expression<Func<Page, object?>>[] captured = [page => new Tab(page, rows, false), page => new DisposableTab(page, rows, false), page => new Tab(page, asAnything, false), page => new DisposableTab(page, asAnything, false), page => new Tab { Rows = rows }, page => new Tab(page, new[] { rows }, false), page => new DisposableTab(page, new[] { rows }, false), page => new List<object> { rows }, page => new DisposableTab(page, page.Count > 0 ? rows : null, false), page => new DisposableTab(page, new Tab(page, rows, false), false), page => new DisposableTab(page, new Tab { Rows = rows }, false), page => new Tab(page, all, false), page => new DisposableTab(page, all, false)];
        Expression<Func<Page, object?>>[] capturedBeside = [page => new View(page.Name, new Tab(page, rows, false)), page => new View(page.Name, new DisposableTab(page, rows, false)), page => new View(page.Name, new Tab { Rows = rows }), page => new View(page.Name, new Tab(page, new[] { rows }, false)), page => new View(page.Name, new Tab(page, page.Count > 0 ? rows : null, false)), page => new View(page.Name, new Tab(page, all, false))];
        Check("captured rows, one is added", "is made anew", _ => rows.Add(2), [.. captured, .. capturedBeside]);
        Check("captured rows in a structure, one is added", "is made anew", _ => rows.Add(2), page => new DisposableTab(page, new Sheet(rows), false), page => new DisposableTab(page, new Sheet { Rows = rows }, false), page => new DisposableTab(page, new Sheet(page) { Rows = rows }, false), page => new DisposableTab(page, new object[] { new Sheet { Rows = rows } }, false), page => new View(page.Name, new Tab(page, new Sheet { Rows = rows }, false)), page => new View(page.Name, new Tab { Rows = new Sheet { Rows = rows } }));
        Check("captured rows on one of several ways, one is added", "is made anew", _ => rows.Add(2), page => new DisposableTab(page, page.Count < 0 ? null : rows, false), page => new DisposableTab(page, page.Unset ?? rows, false), page => new DisposableTab(page, page.Count > 0 ? new Sheet(rows) : null, false), From(rows, one => Expression.Convert(one, typeof(object))), From(rows, one => Expression.TryCatch(one, Expression.Catch(typeof(Exception), Expression.Default(one.Type)))), From(rows, one => Expression.TryCatch(Expression.Throw(Expression.New(typeof(InvalidOperationException)), one.Type), Expression.Catch(typeof(InvalidOperationException), one))), From(rows, one => Expression.Invoke(itself, one)));
        Check("captured rows given to an invoked lambda, one is added", "is made anew", _ => rows.Add(2), Invoked(given => new DisposableTab(new Page(), given, false), () => rows), Invoked(given => new DisposableTab(new Page(), given, false), () => count > 0 ? rows : null), Invoked(given => new DisposableTab(new Page(), new Sheet { Rows = given }, false), () => rows ?? (object)count));
        Check("captured rows or something else, converted, one is added", "is made anew", _ => rows.Add(2), Either(rows, page => page.Rows), Either(rows, _ => null));
        Check("nothing by name, all is announced", "stays", page => page.AnnounceAll(), page => new Tab(page, null, false), page => new Tab(), page => new DisposableTab(page, null, false), page => new Tab(page, rows, false));
        Check("a method is asked, all is announced", onlyDisposables, page => page.AnnounceAll(), page => new View(Asked(page), new Tab(page, null, false)), page => new View(Asked(page), new DisposableTab(page, null, false)));
        Check("captured rows beside a name, that changes", onlyDisposables, Rename, capturedBeside);
        Check("captured rows, those of the page change", onlyDisposables, AddRow, page => new View(page.Rows.Count, new Tab(page, rows, false)), page => new View(page.Rows.Count, new DisposableTab(page, rows, false)));
        Check("the count of captured rows, that stays the same", "stays", _ => rows[0] = rows[0], page => new View(page.Name, new Tab(page, rows.Count, false)), page => new DisposableTab(page, rows.Count, false), page => new DisposableTab(page, Enumerable.Count(new[] { rows }), false));
        Check("rows of something captured, one is added", "stays", _ => another.Rows.Add(2), page => new Tab(page, another.Rows, false), page => new DisposableTab(page, another.Rows, false), page => new Tab { Rows = another.Rows });
        Check("rows of a field of something captured, one is added", "stays", _ => another.Field.Add(2), page => new Tab(page, another.Field, false), page => new DisposableTab(page, another.Field, false));
        Check("what is made for it in an array for a method, a row is added", "is made anew", AddRow, page => TabFor(page, new[] { new Tab(page, page.Rows, false) }));
        Check("rows of a static field, one is added", "stays", _ => common.Add(2), page => new Tab(page, common, false), page => new DisposableTab(page, common, false), page => new Tab { Rows = common });
        Check("rows beside their count, one is added", onlyDisposables, AddRow, page => new View(page.Rows.Count, new Tab(page, page.Rows, false)), page => new View(page.Rows.Count, new DisposableTab(page, page.Rows, false)), page => new View(page.Rows.Count, new DisposableTab(page, new[] { page.Rows }, false)));
        Check("rows of something captured beside their count, one is added", onlyDisposables, _ => another.Rows.Add(2), page => new View(another.Rows.Count, new Tab(page, another.Rows, false)), page => new View(another.Rows.Count, new DisposableTab(page, another.Rows, false)));
        Check("rows of a field of something captured beside their count, one is added", onlyDisposables, _ => another.Field.Add(2), page => new View(another.Field.Count, new Tab(page, another.Field, false)), page => new View(another.Field.Count, new DisposableTab(page, another.Field, false)));
        Check("rows of a static field beside their count, one is added", onlyDisposables, _ => common.Add(2), page => new View(common.Count, new Tab(page, common, false)), page => new View(common.Count, new DisposableTab(page, common, false)));
        Check("what is made for it in an array for a method beside a count, a row is added", "is made anew", AddRow, page => new View(page.Rows.Count, TabFor(page, new[] { new Tab(page, page.Rows, false) })));
        Check("the count of captured rows beside their first, that changes", onlyDisposables, _ => ++rows[0], page => new View(rows[0], new Tab(page, rows.Count, false)), page => new View(rows[0], new DisposableTab(page, rows.Count, false)), page => new View(rows[0], new DisposableTab(page, Enumerable.Count(new[] { rows }), false)));
        Check("a query made there, one is added", "is made anew", _ => rows.Add(2), page => new Tab(page, all.ObserveTake(1000), false), page => new DisposableTab(page, all.ObserveTake(1000), false), page => new View(page.Name, new Tab(page, all.ObserveTake(1000), false)));
        Check("nothing but the page beside a name", onlyDisposables, Rename, page => new View(page.Name, new Tab(page, null, false)), page => new View(page.Name, new DisposableTab(page, null, false)), page => new { page.Name, Tab = new Tab(page, null, false) }.Tab, page => new View(page.Name, new Tab()));
        Check("a condition which goes on being met", onlyDisposables, Recount, page => page.Count > 0 ? new Tab(page, null, false) : null, page => page.Count > 0 ? new DisposableTab(page, null, false) : null, page => new Tab(page, null, page.Count > 0), page => new DisposableTab(page, null, page.Count > 0), page => new Tab(page, new[] { page.Count > 0 }, false), page => new Tab { IsOpen = page.Count > 0 });
        Check("what is made for it", "stays", Rename, page => new View(page.Name, new DisposableTab(page, new Tab(page, page.Rows, false), false)), page => new View(page.Name, new DisposableTab(page, page.Count > 0 ? new Tab(page, page.Rows, false) : null, false)), page => new View(page.Name, new DisposableTab(page, page.Count > 0 ? new[] { page.Rows } : null, false)), page => new View(page.Name, TabFor(page, new Tab(page, page.Rows, false))), page => new View(page.Name, TabFor(page, new[] { page.Count })));
        Check("a structure with what is made for it", "stays", Rename, page => new View(page.Name, new DisposableTab(page, new Sheet(new Tab(page, null, false)), false)));
        Check("what is made for it from other rows", "is made anew", ExchangeRows, page => new View(page.Name, new DisposableTab(page, new Tab(page, page.Rows, false), false)), page => new View(page.Name, new DisposableTab(page, page.Count > 0 ? new Tab(page, page.Rows, false) : null, false)), page => new View(page.Name, new DisposableTab(page, new Sheet(new Tab(page, page.Rows, false)), false)), page => new View(page.Name, TabFor(page, new Tab(page, page.Rows, false))));
        Check("a number", "is made anew", Recount, page => new Tab(page, page.Count, false), page => new DisposableTab(page, page.Count, false), page => new View(page.Name, new Tab { Number = page.Count }), page => new View(page.Name, new Tab(page, new[] { page.Count }, false)), page => new View(page.Name, new DisposableTab(page, new[] { page.Count }, false)));
        Check("one in another", onlyDisposables, Rename, page => new View(page.Name, new DisposableTab(page, new Tab(page, new[] { page.Count }, false), false)), page => new View(page.Name, new Tab(page, new Tab { Rows = new[] { page.Rows } }, false)));
        Assert.AreEqual("", string.Join("; ", wrong));
    }

    /// <summary>
    /// A method is asked again each time, and may change what it is called on or given, so that is made again with it, and so is an array for a constructor
    /// </summary>
    [NotByTheGraph("The graph keeps an object a lambda made and gives it to a method again, though that changed it")]
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ButNotWhereAMethodMayHaveChangedIt(bool isAlone)
    {
        var wrong = new List<string>();
        void Check(Expression<Func<Page, object?>> way)
        {
            var page = new Page();
            using var alone = isAlone ? new ExpressionObserver().Observe(way, page) : null;
            using var queried = isAlone ? null : new CollectionObserver().ObserveReadOnlyList<Page>([page]).ObserveSelect(way);
            foreach (var name in (string[])["other", "third"])
            {
                page.Name = name;
                if ($"{(alone is null ? queried![0] : alone.Evaluation.Result)}" is var found && found != $"{way.Compile()(page)}")
                    wrong.Add($"{way.Body} yields {found}");
            }
        }
        Check(page => new StringBuilder().Append(page.Name));
        Check(page => Extended(new StringBuilder(), page.Name));
        Check(page => new Written(Extended(new StringBuilder(), page.Name)));
        Check(page => new Written(page.Count > 0 ? new StringBuilder().Append(page.Name) : null));
        Check(page => Extended(new Written(new StringBuilder()).Text, page.Name));
        Check(page => Written.Together(new List<string> { "a" }, page.Name));
        Check(page => Written.Together(new[] { "a" }, page.Name));
        Check(page => new Written(new[] { "a" }, page.Name));
        Check(page => new Written(new List<string> { "a" }, page.Name));
        Check(page => new Written(new string[1], page.Name));
        Check(page => new Written(new StringBuilder(), page.Name));
        Check(page => new DisposableWritten(new StringBuilder(), page.Name));
        Check(page => new DisposableWritten(Extended(new StringBuilder(), page.Name), ""));
        var (builder, page) = (Expression.Parameter(typeof(StringBuilder)), Expression.Parameter(typeof(Page)));
        Check(Expression.Lambda<Func<Page, object?>>(Expression.Invoke(Expression.Lambda(Expression.Call(((Func<StringBuilder, string, StringBuilder>)Extended).Method, builder, Expression.Property(page, nameof(Page.Name))), builder), Expression.New(typeof(StringBuilder))), page));
        Assert.AreEqual("", string.Join("; ", wrong));
    }

    static object Asked(Page page) =>
        page.Name;

    /// <summary>
    /// What is made for a text is asked for as seldom as anything else
    /// </summary>
    [TestMethod]
    public void AlsoWhereOnlyATextIsWorkedOutFromIt()
    {
        var page = new Page();
        using var texts = new CollectionObserver().ObserveReadOnlyList<Page>([page]).ObserveSelect(page => page.Name + TabFor(page, new Tab(page, null, false)).Number);
        page.Name = "other";
        page.Name = "third";
        Assert.AreEqual(("third0", 1), (texts[0], page.TimesAsked));
    }

    /// <summary>
    /// Lambdas which differ only in what gets a value, or in how many each of two arrays gets, share no code
    /// </summary>
    [TestMethod]
    public void AndIsWhatItsOwnLambdaMakes()
    {
        var (observer, page) = (new ExpressionObserver(), new Page());
        using var isPage = observer.Observe(page => new Tab { Page = page }, page);
        using var isRows = observer.Observe(page => new Tab { Rows = page }, page);
        Assert.AreEqual((page, null, null, page), (isPage.Evaluation.Result!.Page, isPage.Evaluation.Result.Rows, isRows.Evaluation.Result!.Page, isRows.Evaluation.Result.Rows));
        using var oneAndTwo = observer.Observe(page => new Tuple<string[], string[]>(new[] { page.Name }, new[] { page.Name, page.Name }), page);
        using var twoAndOne = observer.Observe(page => new Tuple<string[], string[]>(new[] { page.Name, page.Name }, new[] { page.Name }), page);
        Assert.AreEqual((1, 2), (oneAndTwo.Evaluation.Result!.Item1.Length, twoAndOne.Evaluation.Result!.Item1.Length));
    }

    static StringBuilder Extended(StringBuilder text, string by) =>
        text.Append(by);

    [return: DisposeWhenDiscarded]
    static DisposableTab TabFor(Page page, object? rows)
    {
        ++page.TimesAsked;
        return new(page, rows, false);
    }

    sealed class DisposableWritten(StringBuilder text, string by) :
        IDisposable
    {
        readonly string text = $"{Extended(text, by)}";

        public void Dispose()
        {
        }

        public override string ToString() =>
            text;
    }

    sealed class Written(StringBuilder? text)
    {
        public Written(StringBuilder text, string by) :
            this(Extended(text, by))
        {
        }

        public Written(IList<string> parts, string name) :
            this(new(Together(parts, name)))
        {
        }

        public StringBuilder Text =>
            text!;

        public static string Together(IList<string> parts, string name) =>
            string.Join(' ', parts[0] += name, parts.Count);

        public override string ToString() =>
            $"{text}";
    }

    struct Sheet(object? rows)
    {
        public object? Rows { readonly get; set; } = rows;
    }

    /// <summary>
    /// What copies a collection it is given goes on showing what was in it, but for the ways to say that this matters
    /// </summary>
    [TestMethod]
    public void AlsoWhereItCopiesACollection()
    {
        var page = new Page();
        var seen = new ExpressionObserver();
        using var copies = seen.Observe(page => new HashSet<int>(page.Rows).Contains(9), page);
        using var asks = seen.Observe(page => page.Rows.Contains(9), page);
        var captured = new ObservableCollection<int>();
        using var copiesWhatWasCaptured = seen.Observe(page => new HashSet<int>(captured).Contains(9), page);
        captured.Add(9);
        Assert.IsTrue(copiesWhatWasCaptured.Evaluation.Result);
        using var isGivenAList = seen.Observe(page => new HashSet<int>(page.Rows.ToList()).Contains(9), page);
        (bool, bool, bool) Read() =>
            (copies.Evaluation.Result, asks.Evaluation.Result, isGivenAList.Evaluation.Result);
        Assert.AreEqual((false, false, false), Read());
        page.Rows.Add(9);
        Assert.AreEqual((true, true, true), Read());
        page.Rows = [.. page.Rows];
        Assert.AreEqual((true, true, true), Read());
    }

    /// <summary>
    /// Nothing is held for an object which isn't to be disposed of, so there is another whenever anything the lambda reads is announced, though it is the same
    /// </summary>
    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void ButNotWhereAllThatIsReadIsAnnouncedAsItWas()
    {
        var page = new Page();
        using var pages = new CollectionObserver().ObserveReadOnlyList<Page>([page]);
        using var tabs = pages.ObserveSelect(page => new Tab(page, page.Rows, false));
        using var beside = pages.ObserveSelect(page => new View(page.Name, new Tab(page, page.Rows, false)));
        using var toBeDisposedOf = pages.ObserveSelect(page => new DisposableTab(page, page.Rows, false));
        var before = (tabs[0], beside[0].Tab, toBeDisposedOf[0]);
        page.Rows = page.Rows;
        Assert.AreEqual((false, false, true), (tabs[0] == before.Item1, beside[0].Tab == before.Item2, toBeDisposedOf[0] == before.Item3));
    }

    [TestMethod]
    public void WhereSomethingElseChangesWhichTheLambdaLooksInto()
    {
        var runner = new Runner("one", 1);
        var others = new ObservableCollection<Runner>();
        var all = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]);
        using var tracks = all.ObserveSelect(one => new Track(others.Count(), new Lane(one)));
        using var pairs = all.ObserveSelect(one => new KeyValuePair<Lane, int>(new Lane(one), one.Splits.Count()));
        using var numbered = all.ObserveSelect(one => new Track(one.Splits.Count(), new Lane(one.Splits.Count() > 5 ? one : one, null)));
        var (lane, paired, one) = (tracks[0].Lane, pairs[0].Key, numbered[0].Lane);
        others.Add(runner);
        runner.Splits.Add(3);
        Assert.AreEqual((1, 1, 1), (tracks[0].Count, pairs[0].Value, numbered[0].Count));
        Assert.AreSame(lane, tracks[0].Lane);
        Assert.AreSame(paired, pairs[0].Key);
        Assert.AreSame(one, numbered[0].Lane);
        Assert.IsFalse(lane.IsDisposed || paired.IsDisposed || one.IsDisposed);
    }

    [TestMethod]
    public void WhereAnotherCollectionOfTheElementChanges()
    {
        var runner = new Runner("one", 1) { Friend = new("two", 2) };
        var all = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]);
        using var beside = all.ObserveSelect(one => new KeyValuePair<Lane, Lane>(LaneOf(one, one.Splits), new Lane(one)));
        using var tracks = all.ObserveSelect(one => new Track(one.Friend!.Splits.Count(), LaneOf(one, one.Splits)));
        var (key, first, second) = (beside[0].Key, beside[0].Value, tracks[0].Lane);
        runner.Friend!.Splits.Add(1);
        Assert.AreEqual(1, tracks[0].Count);
        Assert.AreSame(second, tracks[0].Lane);
        runner.Splits.Add(1);
        Assert.AreNotSame(key, beside[0].Key);
        Assert.AreSame(first, beside[0].Value);
        Assert.AreNotSame(second, tracks[0].Lane);
    }

    [TestMethod]
    public void ButNotWhereNobodyKnowsWhoAnnouncedIt()
    {
        var (relay, runner) = (new Relay(), new Runner("one", 1));
        using var lanes = new CollectionObserver().ObserveReadOnlyList<Relay>([relay]).ObserveSelect(one => LaneOf(runner, Unchanged(one)));
        relay.Add(3);
        Assert.AreEqual(1, lanes[0].Splits);
    }

    [TestMethod]
    public void ButNotWhereItIsMadeFromSomethingWhichShowsTheCollection()
    {
        var runner = new Runner("one", 1);
        using var strips = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(one => StripOf(Reel.Of(one.Splits)));
        using var lanes = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]).ObserveSelect(one => LaneOf(one, Through(one.Splits)));
        runner.Splits.Add(3);
        Assert.AreEqual((1, 1), (strips[0].Count, lanes[0].Splits));
    }

    [TestMethod]
    public void ButNotWhereWhatItIsMadeFromChangesInside()
    {
        var runner = new Runner("one", 1);
        var captured = new ObservableCollection<int>();
        var all = new CollectionObserver().ObserveReadOnlyList<Runner>([runner]);
        using var lanes = all.ObserveSelect(one => LaneOf(one, one.Splits));
        using var further = all.ObserveSelect(one => LaneOf(one, Unchanged(one.Splits)));
        using var shared = all.ObserveSelect(one => LaneOf(one, captured));
        var (first, second, third) = (lanes[0], further[0], shared[0]);
        runner.Splits.Add(3);
        captured.Add(4);
        Assert.AreEqual((1, 1, 1), (lanes[0].Splits, further[0].Splits, shared[0].Splits));
        Assert.IsTrue(first.IsDisposed && second.IsDisposed && third.IsDisposed);
    }

    /// <summary>
    /// A collection which the lambda captured, or which is its argument, is another once its contents change, also if they do so in the meantime
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AlsoWhileTheLambdaTakesAnotherBranch(bool isAlone)
    {
        var rows = new ObservableCollection<int> { 1 };
        AfterAnotherBranch("captured", isAlone, shelf => shelf.IsOpen ? new DisposableTab(page, rows, false) : null, _ => rows.Add(2), true);
        AfterAnotherBranch("the argument", isAlone, shelf => shelf.IsOpen ? new DisposableTab(page, shelf, false) : null, shelf => shelf.Add(2), true);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndThoughACollectionOfTheElementChangesThen(bool isAlone) =>
        AfterAnotherBranch("of the argument", isAlone, shelf => shelf.IsOpen ? new DisposableTab(page, shelf.Rows, false) : null, shelf => shelf.Rows.Add(2), false);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndSoDoesWhatAGetterReturnedUnlessThatIsAnnouncedThen(bool isAlone)
    {
        var other = new Shelf();
        AfterAnotherBranch("of the argument", isAlone, shelf => shelf.IsOpen ? shelf.Tab : null, shelf => shelf.Announce(nameof(Shelf.Tab)), true);
        AfterAnotherBranch("of the argument, another announced", isAlone, shelf => shelf.IsOpen ? shelf.Tab : null, shelf => shelf.Announce(nameof(Shelf.Rows)), false);
        AfterAnotherBranch("captured", isAlone, shelf => shelf.IsOpen ? other.Tab : null, _ => other.Announce(nameof(Shelf.Tab)), true);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AndOnlyAnotherCollectionIsAnotherWhereAnObjectCanSaySo(bool isAlone)
    {
        var (rows, shelves, many, one) = (new ObservableCollection<int>(), new Shelf(), new[] { new ObservableCollection<int>() }, (Rows: new ObservableCollection<int>(), 1));
        var names = new ObservableDictionary<int, int>();
        var wrong = new List<string>();
        void Check(string what, bool isMadeAnew, Expression<Func<Shelf, object?>> way, Action<Shelf> change)
        {
            var shelf = new Shelf { 1 };
            using var alone = isAlone ? new ExpressionObserver().Observe(way, shelf) : null;
            using var queried = isAlone ? null : new CollectionObserver().ObserveReadOnlyList<Shelf>([shelf]).ObserveSelect(way);
            object? Shown() =>
                alone is null ? queried![0] : alone.Evaluation.Result;
            var before = (DisposableTab)Shown()!;
            change(shelf);
            if ((isMadeAnew, isMadeAnew ? 1 : 0) != (!ReferenceEquals(before, Shown()), before.TimesDisposed))
                wrong.Add(what);
        }
        Check("its own", false, shelf => new DisposableTab(page, shelf.Rows, false), shelf => shelf.Rows.Add(2));
        Check("its own as an object", false, shelf => new DisposableTab(page, (object)shelf.Rows, false), shelf => shelf.Rows.Add(2));
        Check("its own before a captured one", false, shelf => new DisposableTab(page, shelf.Rows ?? rows, false), shelf => shelf.Rows.Add(2));
        Check("a captured one for none", true, shelf => new DisposableTab(page, shelf.None ?? rows, false), _ => rows.Add(2));
        Check("one of two", false, shelf => new DisposableTab(page, shelf.IsOpen ? shelf.Rows : rows, false), shelf => shelf.Rows.Add(2));
        Check("the captured one of two", true, shelf => new DisposableTab(page, shelf.IsOpen ? rows : shelf.Rows, false), _ => rows.Add(2));
        Check("in its own array", false, shelf => new DisposableTab(page, shelf.Many[0], false), shelf => shelf.Many[0].Add(2));
        Check("the first of a query it hands out", false, shelf => new DisposableTab(page, shelf.More.ObserveFirstOrDefault(), false), shelf => shelf.Rows.Add(2));
        Check("the ones of a query it hands out", true, shelf => new DisposableTab(page, shelf.More.ObserveWhere(row => row > 1), false), shelf => shelf.Rows.Add(2));
        Check("a query it hands out", false, shelf => new DisposableTab(page, shelf.More, false), shelf => shelf.Rows.Add(2));
        Check("the argument, which announces all, handed back by a method to a marked one", false, shelf => MadeOf(HandedBack(shelf)), shelf => shelf.Announce(""));
        Check("in a captured array", true, shelf => new DisposableTab(page, many[0], false), _ => many[0].Add(2));
        Check("in an array of its own ones", false, shelf => new DisposableTab(page, new[] { shelf.Rows }[0], false), shelf => shelf.Rows.Add(2));
        Check("in an array of captured ones", true, shelf => new DisposableTab(page, new[] { rows }[0], false), _ => rows.Add(2));
        Check("in a captured tuple", true, shelf => new DisposableTab(page, one.Rows, false), _ => one.Rows.Add(2));
        Check("of a captured object", false, shelf => new DisposableTab(page, shelves.Rows, false), _ => shelves.Rows.Add(2));
        Check("handed back by a method", false, shelf => new DisposableTab(page, HandedBack(shelf.Rows), false), shelf => shelf.Rows.Add(2));
        Check("the keys of a captured dictionary", true, shelf => new DisposableTab(page, names.Keys, false), _ => names.Add(names.Count, 1));
        Check("its own, while the argument changes", false, shelf => new DisposableTab(page, shelf.Rows, false), shelf => shelf.Add(2));
        Check("the argument", true, shelf => new DisposableTab(page, shelf, false), shelf => shelf.Add(2));
        Check("the argument, which announces all", false, shelf => new DisposableTab(page, shelf, false), shelf => shelf.Announce(""));
        Check("a captured object which announces all", false, shelf => new DisposableTab(page, shelves, false), _ => shelves.Announce(""));
        Assert.AreEqual("", string.Join(", ", wrong));
    }

    static object HandedBack(object given) =>
        given;

    [return: DisposeWhenDiscarded]
    static DisposableTab MadeOf(object given) =>
        new(page, given);

    /// <summary>
    /// Announces everything of what it is given as it is made
    /// </summary>
    sealed class Noisy :
        IDisposable
    {
        public Noisy(Shelf shelf) =>
            shelf.Announce("");

        public void Dispose()
        {
        }
    }

    [TestMethod]
    public void AlsoWhereWhatIsMadeForAnotherAnnouncesSomethingMeanwhile()
    {
        var shelf = new Shelf();
        var observer = new ExpressionObserver();
        using var first = observer.Observe(other => new DisposableTab(page, new Noisy(shelf), other.IsOpen), new Shelf());
        using var second = observer.Observe(other => new DisposableTab(page, shelf, other.IsOpen), new Shelf());
        var before = second.Evaluation.Result;
        shelf.Add(1);
        Assert.AreNotSame(before, second.Evaluation.Result);
    }

    [TestMethod]
    public void ButWhatCouldNotBeMadeIsTriedAgain()
    {
        var shelf = new Shelf();
        shelf.Rows.Clear();
        using var observation = new ExpressionObserver().Observe(shelf => new Full(shelf.Rows), shelf);
        Assert.IsNotNull(observation.Evaluation.Fault);
        shelf.Rows.Add(1);
        shelf.Announce(nameof(Shelf.Rows));
        Assert.IsNull(observation.Evaluation.Fault);
    }

    static void AfterAnotherBranch(string what, bool isAlone, Expression<Func<Shelf, object?>> way, Action<Shelf> add, bool isMadeAnew)
    {
        var shelf = new Shelf { 1 };
        using var alone = isAlone ? new ExpressionObserver().Observe(way, shelf) : null;
        using var queried = isAlone ? null : new CollectionObserver().ObserveReadOnlyList<Shelf>([shelf]).ObserveSelect(way);
        object? Shown() =>
            alone is null ? queried![0] : alone.Evaluation.Result;
        object? Again(Action meanwhile)
        {
            shelf.IsOpen = false;
            Assert.IsNull(Shown());
            meanwhile();
            shelf.IsOpen = true;
            return Shown();
        }
        var before = (DisposableTab)Shown()!;
        for (var i = 0; i < 2; ++i)
            Assert.AreEqual((what, true, 0), (what, ReferenceEquals(before, Again(() => { })), before.TimesDisposed));
        var after = Again(() => add(shelf));
        Assert.AreEqual((what, isMadeAnew, isMadeAnew ? 1 : 0), (what, !ReferenceEquals(before, after), before.TimesDisposed));
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void WhateverKindTheyAre()
    {
        var last = new int[Vector<int>.Count];
        last[^1] = 1;
        var noon = new DateTime(2026, 12, 27, 12, 0, 0);
        var expected = new List<string>();
        var actual = new List<string>();
        void Check<T>(string kind, T value, T same, T other, string whenSame = "stays", string whenOther = "made again")
        {
            expected.Add($"{kind}: {whenSame}, {whenOther}");
            actual.Add($"{kind}: {Announced(value, same)}, {Announced(value, other)}");
        }
        Check("number", 1, 1, 2);
        Check("text", "a", Text("a"), "b");
        Check("object", shared, shared, new object());
        Check<object>("boxed number", 1, 1, 1L);
        Check<object>("boxed number of a kind", 1, 1, DayOfWeek.Monday);
        Check<object>("boxed tuple", (1, "a"), (1, Text("a")), (1, "b"));
        Check<int?>("nullable", 1, 1, 2);
        Check<int?>("nullable null", null, null, 0);
        Check<long?>("nullable long", 1, 1, null);
        Check<DateTime?>("nullable time", noon, noon, DateTime.SpecifyKind(noon, DateTimeKind.Utc), whenOther: "stays");
        Check<(int, string)?>("nullable tuple", (1, "a"), (1, Text("a")), (1, "b"));
        Check("tuple with text", (1, "a"), (1, Text("a")), (1, "b"));
        Check("tuple with an object", (1, shared), (1, shared), (1, new object()));
        Check<(int?, string)>("tuple with a nullable", (null, "a"), (null, Text("a")), (0, "a"));
        Check("tuple with what is left of a nullable", Filled<(int?, long, long, long, long)>(0, Set), Filled<(int?, long, long, long, long)>(255, Set), (0, 1, 2, 3, 4));
        Check("struct in a struct", (1, ('a', "b"), 2L), (1, ('a', Text("b")), 2L), (1, ('b', "b"), 2L));
        Check("padding", Filled<Gapped>(0, Set), Filled<Gapped>(255, Set), new() { First = 1, Second = 3 });
        Check("time with offset", new DateTimeOffset(noon, TimeSpan.Zero), new DateTimeOffset(noon, TimeSpan.Zero), new DateTimeOffset(noon.AddHours(1), TimeSpan.FromHours(1)), whenOther: "stays");
        Check("decimal", 1.0m, 1.0m, 1.00m, whenOther: "stays");
        Check("not a number", double.NaN, double.NaN, 0);
        Check("negative zero", -0.0, -0.0, 0.0, whenOther: "stays");
        Check("fields over fields", Filled<Overlaid>(0, Set), Filled<Overlaid>(255, Set), new() { Whole = 1 << 21, Rest = 1 });
        Check("room without a field", Filled(1, (ref Roomy _) => { }), Filled(1, (ref Roomy _) => { }), Filled(2, (ref Roomy roomy) => roomy.First = 0x01010101), whenOther: "stays");
        Check("vector", new Vector<int>(last), new Vector<int>(last), default);
#if NET8_0_OR_GREATER
        const string incomparable =
#if NET9_0_OR_GREATER
            "(False, 1)";
#else
            "stays";
#endif
        Check("array inside", Filled(1, (ref Three _) => { }), Filled(1, (ref Three _) => { }), Filled(2, (ref Three three) => three[0] = 0x01010101), incomparable, incomparable);
        Check<Texts>("array of texts inside", default, default, default, incomparable, incomparable);
#endif
        Check<ValueTuple>("nothing at all", default, default, default, whenOther: "stays");
        Assert.AreEqual(string.Join("\n", expected), string.Join("\n", actual));
    }
}
