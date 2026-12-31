namespace Epiforge.Extensions.Benchmarking;

using DynamicData;
using NMF.Expressions;
using NMF.Expressions.Linq;
using ObservableComputations;
using System.Reactive.Linq;

/// <summary>
/// Compares a filtered, a sorted and a grouped view which somebody listens to in four libraries: a change which leaves the view as it is, one which moves an element in it, and building it. Of a grouped view, somebody listens to each group
/// </summary>
/// <remarks>
/// Every view goes by a quarter of the rank, so that a rank can change without the view. Before anything is measured, each view is held against LINQ, also after a thousand changes
/// </remarks>
[MemoryDiagnoser]
public class ViewComparisonBenchmarks
{
    sealed class ByQuarter :
        IComparer<BenchmarkPerson>
    {
        internal static readonly ByQuarter Default = new();

        public int Compare(BenchmarkPerson? x, BenchmarkPerson? y) =>
            (x!.Rank / 4).CompareTo(y!.Rank / 4);
    }

    /// <summary>
    /// A view of any library, and what it shows
    /// </summary>
    sealed class Made(Action dispose, Func<IEnumerable<(int Key, IEnumerable<BenchmarkPerson> People)>> shown)
    {
        internal IEnumerable<(int Key, IEnumerable<BenchmarkPerson> People)> Shown =>
            shown();

        internal void Dispose() =>
            dispose();
    }

    const int groupCount = 16;
    const int plays = 4096;

    static readonly Expression<Func<BenchmarkPerson, int>> group = person => person.Rank / 4 % groupCount;
    static readonly NotifyCollectionChangedEventHandler handler = static (_, _) => ++told;
    static readonly Expression<Func<BenchmarkPerson, bool>> isIn = person => person.Rank / 4 % 2 == 0;
    static readonly Expression<Func<BenchmarkPerson, int>> quarter = person => person.Rank / 4;
    static readonly Expression<Func<BenchmarkPerson, IComparable>> quarterToCompare = person => person.Rank / 4;

    static long told;

    IObservableCollectionQuery<BenchmarkPerson> all = null!;
    int at;
    SourceCache<BenchmarkPerson, string> cache = null!;
    ObservableRangeCollection<BenchmarkPerson> people = null!;
    int[] ranks = null!;
    Made? standing;
    BenchmarkPerson[] whom = null!;

    [Params(1_000, 10_000, 100_000)]
    public int ElementCount { get; set; }

    [Params("Expressions", "DynamicData", "NMF", "ObservableComputations")]
    public string Library { get; set; } = null!;

    [Params("filtered", "sorted", "grouped")]
    public string View { get; set; } = null!;

    [Benchmark]
    public void Build() =>
        Make().Dispose();

    [Benchmark]
    public void ChangeNothing() =>
        whom[at++ & plays - 1].Rank ^= 2;

    [GlobalCleanup]
    public void Cleanup()
    {
        standing?.Dispose();
        cache?.Dispose();
        all?.Dispose();
    }

    Made Make() =>
        Library switch
        {
            "Expressions" => MakeWithExpressions(),
            "DynamicData" => MakeWithDynamicData(),
            "NMF" => MakeWithNmf(),
            _ => MakeWithObservableComputations()
        };

    Made MakeWithDynamicData()
    {
        var refreshed = cache.Connect().AutoRefresh(person => person.Rank);
        if (View is "grouped")
        {
            var groups = refreshed.Group(person => person.Rank / 4 % groupCount).AsObservableCache();
            var heard = groups.Items.Select(one => one.Cache.Connect().Subscribe(static _ => ++told)).ToList();
            return new(() =>
            {
                foreach (var one in heard)
                    one.Dispose();
                groups.Dispose();
            }, () => groups.Items.Select(one => (one.Key, one.Cache.Items.AsEnumerable())));
        }
        ReadOnlyObservableCollection<BenchmarkPerson> shown;
        var subscription = View is "filtered"
            ? refreshed.Filter(person => person.Rank / 4 % 2 == 0).Bind(out shown).Subscribe()
            : refreshed.SortAndBind(out shown, ByQuarter.Default).Subscribe();
        ((INotifyCollectionChanged)shown).CollectionChanged += handler;
        return new(subscription.Dispose, () => [(0, shown)]);
    }

    Made MakeWithExpressions()
    {
        if (View is "grouped")
        {
            var groups = all.ObserveGroupBy(group);
            foreach (var one in groups)
                one.CollectionChanged += handler;
            return new(groups.Dispose, () => groups.Select(one => (one.Key, one.AsEnumerable())));
        }
        var shown = View is "filtered" ? all.ObserveWhere(isIn) : all.ObserveOrderBy(quarterToCompare);
        shown.CollectionChanged += handler;
        return new(shown.Dispose, () => [(0, shown)]);
    }

    Made MakeWithNmf()
    {
        var updates = ((IEnumerable<BenchmarkPerson>)people).WithUpdates();
        if (View is "grouped")
        {
            var groups = updates.GroupBy(group);
            groups.Successors.SetDummy();
            foreach (var one in groups)
                one.CollectionChanged += handler;
            return new(groups.Dispose, () => Enumerable.Select(groups, one => (one.Key, one.AsEnumerable())));
        }
        INotifyEnumerable<BenchmarkPerson> shown = View is "filtered" ? updates.Where(isIn) : updates.OrderBy(quarter);
        shown.Successors.SetDummy();
        shown.CollectionChanged += handler;
        return new(shown.Dispose, () => [(0, shown)]);
    }

    Made MakeWithObservableComputations()
    {
        var consumer = new OcConsumer();
        if (View is "grouped")
        {
            var groups = people.Grouping(group).For(consumer);
            foreach (var one in groups)
                one.CollectionChanged += handler;
            return new(consumer.Dispose, () => groups.Select(one => (one.Key, one.AsEnumerable())));
        }
        ObservableCollection<BenchmarkPerson> shown = View is "filtered" ? people.Filtering(isIn).For(consumer) : people.Ordering(quarter).For(consumer);
        shown.CollectionChanged += handler;
        return new(consumer.Dispose, () => [(0, shown)]);
    }

    /// <summary>
    /// Has an element enter or leave the filter, go elsewhere in the order, or go to another group
    /// </summary>
    [Benchmark]
    public void Move()
    {
        var play = at++;
        var person = whom[play & plays - 1];
        person.Rank = View is "sorted" ? ranks[play + play / plays & plays - 1] : person.Rank ^ 4;
    }

    [GlobalSetup(Target = nameof(Build))]
    public void SetupSource()
    {
        var random = new Random(7);
        people = BenchmarkPerson.CreateCollection(ElementCount);
        foreach (var person in people)
            person.Rank = random.Next(ElementCount) * 4;
        whom = [.. Enumerable.Range(0, plays).Select(_ => people[random.Next(ElementCount)])];
        ranks = [.. Enumerable.Range(0, plays).Select(_ => random.Next(ElementCount) * 4)];
        if (Library is "DynamicData")
        {
            cache = new(person => person.Name);
            cache.AddOrUpdate(people);
        }
        else if (Library is "Expressions")
            all = new CollectionObserver().ObserveReadOnlyList(people);
        var made = Make();
        Verify(made);
        made.Dispose();
    }

    [GlobalSetup(Targets = [nameof(ChangeNothing), nameof(Move)])]
    public void SetupView()
    {
        SetupSource();
        standing = Make();
        var before = told;
        for (var i = 0; i < 200; ++i)
            ChangeNothing();
        Verify(standing);
        for (var i = 0; i < 1000; ++i)
            Move();
        Verify(standing);
        if (told == before)
            throw new InvalidOperationException($"Nobody hears of what moves in the {View} view of {Library}");
        at = 0;
    }

    void Verify(Made made)
    {
        var shown = made.Shown.Select(one => (one.Key, People: one.People.ToList())).Where(one => one.People.Count > 0).OrderBy(one => one.Key).ToList();
        var isRight = View switch
        {
            "filtered" => shown.Single().People.Select(person => person.Name).Order().SequenceEqual(people.Where(person => person.Rank / 4 % 2 == 0).Select(person => person.Name).Order()),
            "sorted" => shown.Single().People.Select(person => person.Rank / 4).SequenceEqual(people.Select(person => person.Rank / 4).Order()) && shown.Single().People.Distinct().Count() == ElementCount,
            _ => shown.SelectMany(one => one.People.Select(person => (one.Key, person.Name))).Order().SequenceEqual(people.Select(person => (Key: person.Rank / 4 % groupCount, person.Name)).Order())
        };
        if (!isRight)
            throw new InvalidOperationException($"The {View} view of {Library} isn't what LINQ yields");
    }
}
