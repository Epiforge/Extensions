namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A list of elements and a grouping or a lookup of it by their ranks, whose handlers a row has change the list, and which is judged once at rest against one made afresh over the list as it stands
/// </summary>
public sealed class GroupingScene :
    IDisposable
{
    public sealed class Element(string name, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public string Name { get; } = name;

        public int Rank
        {
            get
            {
                Reading?.Invoke();
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        /// <summary>
        /// Done as the rank is read, before it is
        /// </summary>
        public Action? Reading { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => handlers -= value;
        }
    }

    /// <summary>
    /// Tells ranks apart as the default comparer does, doing something first the next time it is asked for a hash code where a row has it
    /// </summary>
    public sealed class Comparer :
        IEqualityComparer<int>
    {
        public Action? Next { get; set; }

        public bool Equals(int x, int y) =>
            x == y;

        public int GetHashCode(int obj)
        {
            if (Next is { } next)
            {
                Next = null;
                next();
            }
            return obj;
        }
    }

    public GroupingScene(string kind, bool direct, bool accelerated = true, params Element[] more)
    {
        this.kind = kind;
        A = new("a", 1);
        B = new("b", 1);
        C = new("c", 2);
        D = new("d", 2);
        Source = new([A, B, C, D, .. more]);
        Observer = MakeObserver(direct, accelerated, Reports);
        root = Observer.ObserveReadOnlyList(Source);
        Groups = Make(root);
    }

    readonly string kind;
    readonly IObservableCollectionQuery<Element> root;

    public Element A { get; }
    public Element B { get; }
    public Element C { get; }
    public Element D { get; }
    public IObservableCollectionQuery<IObservableGrouping<int, Element>> Groups { get; }
    public Comparer Keys { get; } = new();
    public CollectionObserver Observer { get; }
    public List<Exception> Reports { get; } = [];
    public ObservableRangeCollection<Element> Source { get; }

    /// <summary>
    /// Asserts that, at rest, the groups hold what those of a query made afresh do, and that nothing was reported but what a row expects
    /// </summary>
    public void AssertAsAfresh(string when, int reports = 0)
    {
        var held = Show(Groups);
        using var afresh = MakeObserver(false, true, []).ObserveReadOnlyList(Source);
        using var groups = Make(afresh);
        Assert.AreEqual(Show(groups), held, $"{when}, the {kind} does not hold what one made afresh does");
        Assert.AreEqual(Groups.Count(), Groups.Count, $"{when}, the {kind} counts other groups than it holds");
        Assert.AreEqual(reports, Reports.Count, $"{when}, there were other reports than expected: {string.Join(" ##### ", Reports)}");
    }

    /// <summary>
    /// Lets go of the queries and asserts that nothing of them is left
    /// </summary>
    public void AssertNothingIsLeft()
    {
        Groups.Dispose();
        root.Dispose();
        foreach (var element in Source.Concat([A, B, C, D]))
            Assert.AreEqual(0, element.Handlers, $"{element.Name} still has handlers of queries let go of");
        Assert.AreEqual(0, Observer.CachedObservableQueries, "the observer still holds queries let go of");
        Assert.AreEqual(0, Observer.ExpressionObserver.CachedObservableExpressions, "the observer still holds observations let go of");
    }

    public void Dispose()
    {
        Groups.Dispose();
        root.Dispose();
    }

    public IObservableGrouping<int, Element> Group(int rank) =>
        Groups.Single(group => group.Key == rank);

    IObservableCollectionQuery<IObservableGrouping<int, Element>> Make(IObservableCollectionQuery<Element> source) =>
        kind == "lookup" ? source.ObserveToLookup(element => element.Rank, Keys) : source.ObserveGroupBy(element => element.Rank, Keys);

    static CollectionObserver MakeObserver(bool direct, bool accelerated, List<Exception> reports)
    {
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = direct, UseObservationAcceleration = accelerated });
        var observer = new CollectionObserver(expressionObserver);
        expressionObserver.UnhandledException += (_, e) => keep(e);
        observer.UnhandledException += (_, e) => keep(e);
        return observer;

        void keep(ObserverUnhandledExceptionEventArgs e)
        {
            e.Handled = true;
            lock (reports)
                reports.Add(e.Exception);
        }
    }

    /// <summary>
    /// Has the first time a group announces a change of its elements do something
    /// </summary>
    public void Once(int rank, Action action)
    {
        var done = false;
        Group(rank).CollectionChanged += (_, _) =>
        {
            if (done)
                return;
            done = true;
            action();
        };
    }

    public static string Show(IEnumerable<IObservableGrouping<int, Element>> groups) =>
        string.Join(" ", groups.Where(group => group.Count > 0).OrderBy(group => group.Key).Select(group => $"{group.Key}:{Names(group)}"));

    public static string Names(IEnumerable<Element> elements) =>
        string.Concat(elements.Select(element => element.Name).OrderBy(name => name, StringComparer.Ordinal));
}
