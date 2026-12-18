namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query some of whose occurrences are observed apart, as where its lambda reaches an element through another, holds on both paths what its source does, and what its announcements say it holds; the order in which the paths announce a change reaching occurrences observed apart is not the same, which is a limit stated for observing elements directly, so each path's order is written out rather than compared
/// </summary>
[TestClass]
public class LinkedOccurrences
{
    public sealed class Linked(string name, int a) :
        INotifyPropertyChanged
    {
        int a = a;
        Linked? child;

        public int A
        {
            get => a;
            set
            {
                a = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(A)));
            }
        }

        public Linked? Child
        {
            get => child;
            set
            {
                child = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Child)));
            }
        }

        public string Name { get; } = name;

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            Name;
    }

    /// <summary>
    /// A value nothing announces a change to, which the lambda reads through what it captured
    /// </summary>
    public sealed class Plain
    {
        public int Value { get; set; }
    }

    sealed record Outcome(string Announced, string Held, string Mirrored, string? Divergence, string? Expected);

    static Outcome Follow(Linked[] elements, Action<ObservableRangeCollection<Linked>> afterBuilding, Action change, IDisposable? prior, Func<IObservableCollectionQuery<Linked>, IDisposable> build, Func<IEnumerable<Linked>, IEnumerable<object>>? expected, CollectionObserver observer)
    {
        var source = new ObservableRangeCollection<Linked>(elements);
        var sourceQuery = observer.ObserveReadOnlyList(source);
        var query = build(sourceQuery);
        IEnumerable<object> Current() =>
            ((IEnumerable)query).Cast<object>();
        var log = new List<string>();
        try
        {
            afterBuilding(source);
            var mirror = new AnnouncementMirror<object>(Current(), item => item.ToString()!);
            ((INotifyCollectionChanged)query).CollectionChanged += (_, args) =>
            {
                mirror.Apply(args, Current());
                log.Add($"{args.Action} {args.OldStartingIndex}>{args.NewStartingIndex} [{string.Join(",", args.OldItems?.Cast<object>() ?? [])}]>[{string.Join(",", args.NewItems?.Cast<object>() ?? [])}]");
            };
            change();
            return new(string.Join(" ", log), string.Join(",", Current()), mirror.Held, mirror.Divergence, expected is null ? null : string.Join(",", expected(source)));
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
            prior?.Dispose();
        }
    }

    static Func<IObservableCollectionQuery<Linked>, IDisposable> Reaching(string kind) =>
        kind switch
        {
            "where" => sourceQuery => (IDisposable)sourceQuery.ObserveWhere(x => x.Child != null ? x.Child.A > 1 : x.A > 1),
            "select" => sourceQuery => (IDisposable)sourceQuery.ObserveSelect(x => x.Child != null ? x.Child.A * 100 : x.A),
            _ => sourceQuery => (IDisposable)sourceQuery.ObserveOrderBy(x => (IComparable)(x.Child != null ? x.Child.A * 10 + 5 : x.A * 10))
        };

    static Func<IEnumerable<Linked>, IEnumerable<object>> ReachingExpected(string kind) =>
        kind switch
        {
            "where" => source => source.Where(x => x.Child != null ? x.Child.A > 1 : x.A > 1),
            "select" => source => source.Select(x => (object)(x.Child != null ? x.Child.A * 100 : x.A)),
            _ => source => source.OrderBy(x => x.Child != null ? x.Child.A * 10 + 5 : x.A * 10)
        };

    static void AssertHeldAlike(Outcome ordinary, Outcome direct) =>
        AssertHeldAlike(ordinary, direct, null);

    static void AssertHeldAlike(Outcome ordinary, Outcome direct, string? heldDirectly)
    {
        Console.WriteLine($"by an observation of each element: {ordinary.Announced} => held {ordinary.Held}, mirror {ordinary.Mirrored}");
        Console.WriteLine($"observing elements directly: {direct.Announced} => held {direct.Held}, mirror {direct.Mirrored}");
        foreach (var (path, outcome) in new[] { ("building an observation of each element", ordinary), ("observing elements directly", direct) })
        {
            Assert.IsNull(outcome.Divergence, $"{path}, the announcements disagreed with what a mirror of them held: {outcome.Divergence}; announced {outcome.Announced}");
            Assert.AreEqual(outcome.Held, outcome.Mirrored, $"{path}, a mirror of the announcements does not hold what the query does; announced {outcome.Announced}");
            if (outcome.Expected is { } expected)
                Assert.AreEqual(expected, outcome.Held, $"{path}, the query does not hold what its source does");
        }
        if (heldDirectly is null)
            Assert.AreEqual(ordinary.Held, direct.Held, "the paths do not hold the same");
        else
            Assert.AreEqual(heldDirectly, direct.Held, "observing elements directly, the query does not hold for each occurrence of an element what its unit committed");
    }

    /// <summary>
    /// A query whose lambda reaches an element through another, holding occurrences of the element and of others reaching it in several shapes of the source, holds what its source does on both paths as the element changes, and what its announcements say it holds
    /// </summary>
    [TestMethod]
    [DataRow("select", "e f e")]
    [DataRow("select", "f e e")]
    [DataRow("select", "e e f")]
    [DataRow("select", "f e g f")]
    [DataRow("select", "e f g f e")]
    [DataRow("where", "e f e")]
    [DataRow("where", "f e e")]
    [DataRow("where", "e e f")]
    [DataRow("where", "f e g f")]
    [DataRow("where", "e f g f e")]
    [DataRow("order by", "e f e")]
    [DataRow("order by", "f e e")]
    [DataRow("order by", "e e f")]
    [DataRow("order by", "f e g f")]
    [DataRow("order by", "e f g f e")]
    public void AMirrorOfAQueryReachingAnElementThroughAnotherHoldsWhatItDoesOnBothPaths(string kind, string shape)
    {
        Outcome Run(bool observesElementsDirectly)
        {
            var e = new Linked("e", 1);
            var f = new Linked("f", 3) { Child = e };
            var g = new Linked("g", 4);
            var byName = new Dictionary<string, Linked> { ["e"] = e, ["f"] = f, ["g"] = g };
            return Follow([.. shape.Split(' ').Select(name => byName[name])], _ => { }, () =>
            {
                e.A = 2;
                e.A = 0;
            }, null, Reaching(kind), ReachingExpected(kind), ElementObservation.Observer(observesElementsDirectly));
        }
        AssertHeldAlike(Run(false), Run(true));
    }

    /// <summary>
    /// A query whose lambda reaches an element through another holds what its source does on both paths as the element changes, and what its announcements say it holds, where something else observed the element before the query did, where the link was made once the query was built, alone or before another occurrence of the element arrived, and where the link was broken and made again
    /// </summary>
    [TestMethod]
    [DataRow("select", "another observes, e e f")]
    [DataRow("where", "another observes, e e f")]
    [DataRow("order by", "another observes, e f g h")]
    [DataRow("select", "linked once built, e f e")]
    [DataRow("where", "linked once built, e f e")]
    [DataRow("select", "linked once built and e added, e f")]
    [DataRow("where", "linked once built and e added, e f")]
    [DataRow("select", "unlinked and linked again, e f e")]
    [DataRow("where", "unlinked and linked again, e f e")]
    public void AMirrorOfAQueryReachingAnElementThroughAnotherHoldsWhatItDoesOnBothPathsAsTheLinkChangesOrAnotherObservesIt(string kind, string scenario)
    {
        Outcome Run(bool observesElementsDirectly)
        {
            var e = new Linked("e", 1);
            var f = new Linked("f", 3);
            var g = new Linked("g", 4);
            var h = new Linked("h", 3);
            var observer = ElementObservation.Observer(observesElementsDirectly);
            IDisposable? prior = null;
            Linked[] elements;
            if (scenario.StartsWith("another observes", StringComparison.Ordinal))
            {
                f.Child = e;
                prior = observer.ExpressionObserver.Observe<Linked, int>(x => x.A, e);
                elements = kind == "order by" ? [e, f, g, h] : [e, e, f];
            }
            else if (scenario.StartsWith("unlinked", StringComparison.Ordinal))
            {
                f.Child = e;
                elements = [e, f, e];
            }
            else
                elements = scenario.EndsWith("e f e", StringComparison.Ordinal) ? [e, f, e] : [e, f];
            return Follow(elements, source =>
            {
                if (scenario.StartsWith("linked once built", StringComparison.Ordinal))
                {
                    f.Child = e;
                    if (scenario.Contains("e added", StringComparison.Ordinal))
                        source.Add(e);
                }
                else if (scenario.StartsWith("unlinked", StringComparison.Ordinal))
                {
                    f.Child = null;
                    f.Child = e;
                }
            }, () => e.A = kind == "order by" ? 5 : 2, prior, Reaching(kind), ReachingExpected(kind), observer);
        }
        AssertHeldAlike(Run(false), Run(true));
    }

    /// <summary>
    /// A query holding occurrences of an element some of which are observed apart and some not, as occurrences arriving once a value nothing announces a change to was replaced are, holds the same on both paths as the element changes, with or without something else having observed the element before the query did, and what its announcements say it holds
    /// </summary>
    [TestMethod]
    [DataRow("select", "e f")]
    [DataRow("where", "e f")]
    [DataRow("order by", "e f")]
    [DataRow("select", "another observes, e f")]
    [DataRow("where", "another observes, e f")]
    [DataRow("order by", "another observes, e f")]
    [DataRow("select", "another observes, f e")]
    [DataRow("where", "another observes, f e")]
    [DataRow("order by", "another observes, f e")]
    public void AMirrorOfAQueryHoldingOccurrencesOfAnElementSomeObservedApartHoldsWhatItDoesOnBothPaths(string kind, string scenario)
    {
        Outcome Run(bool observesElementsDirectly)
        {
            var plain = new Plain { Value = 1 };
            var e = new Linked("e", 1);
            var f = new Linked("f", 3);
            var observer = ElementObservation.Observer(observesElementsDirectly);
            var prior = scenario.StartsWith("another observes", StringComparison.Ordinal) ? observer.ExpressionObserver.Observe<Linked, int>(x => x.A, e) : null;
            Func<IObservableCollectionQuery<Linked>, IDisposable> build = kind switch
            {
                "where" => sourceQuery => (IDisposable)sourceQuery.ObserveWhere(x => (x.A + plain.Value) % 2 == 0),
                "select" => sourceQuery => (IDisposable)sourceQuery.ObserveSelect(x => x.A * 100 + plain.Value),
                _ => sourceQuery => (IDisposable)sourceQuery.ObserveOrderBy(x => (IComparable)(x.A * 100 + plain.Value))
            };
            return Follow(scenario.EndsWith("f e", StringComparison.Ordinal) ? [f, e] : [e, f], source =>
            {
                plain = new Plain { Value = 10 };
                source.Add(e);
                source.Add(f);
                source.Add(e);
            }, () => e.A = kind == "where" ? 2 : 5, prior, build, null, observer);
        }
        AssertHeldAlike(Run(false), Run(true), (kind, scenario) switch
        {
            ("select", "e f") => "501,301,501,301,501",
            ("select", "another observes, e f") => "501,301,501,301,501",
            ("select", "another observes, f e") => "301,501,501,301,501",
            ("where", "e f") => "f,f",
            ("where", "another observes, e f") => "f,f",
            ("where", "another observes, f e") => "f,f",
            _ => null
        });
    }
}
