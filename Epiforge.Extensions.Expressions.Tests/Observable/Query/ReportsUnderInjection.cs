namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter, a projection and an ordering, each on either engine, played through random changes with a throw injected at one seam or another before each, every invariant of what the library does with what is thrown checked as it goes and at rest against the state the play leaves
/// </summary>
[TestClass]
[DoNotParallelize]
public class ReportsUnderInjection
{
    /// <summary>
    /// What a seam throws when the play arms it
    /// </summary>
    public sealed class InjectedException(string seam) :
        Exception($"injected at {seam}")
    {
        public string Seam { get; } = seam;
    }

    /// <summary>
    /// The seams of the play, each armed for one call at most
    /// </summary>
    sealed class Injection
    {
        public Probe? AddRefusedBy;
        public Probe? RemoveRefusedBy;
        public bool Disposal;
        public bool Handler;
        public bool Defect;
        public bool IdentityForbidden;
        public readonly List<InjectedException> Thrown = [];
        public readonly HashSet<InjectedException> OnOwedUnits = [];

        public void Disarm()
        {
            AddRefusedBy = null;
            RemoveRefusedBy = null;
            Disposal = false;
            Handler = false;
            Defect = false;
            IdentityForbidden = false;
        }

        public InjectedException Throwing(string seam)
        {
            var exception = new InjectedException(seam);
            Thrown.Add(exception);
            return exception;
        }
    }

    [ThreadStatic]
    static Injection? injection;

    /// <summary>
    /// An element whose accessor can be armed to throw
    /// </summary>
    public sealed class Probe(string label, int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        public string Label { get; } = label;

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (injection is { } armed && ReferenceEquals(armed.AddRefusedBy, this))
                {
                    armed.AddRefusedBy = null;
                    throw armed.Throwing("add");
                }
                handlers += value;
            }
            remove
            {
                if (injection is { } armed && ReferenceEquals(armed.RemoveRefusedBy, this))
                {
                    armed.RemoveRefusedBy = null;
                    throw armed.Throwing("remove");
                }
                handlers -= value;
            }
        }

        public override string ToString() =>
            $"{Label}={rank}";
    }

    /// <summary>
    /// An element of a value type wrapping a probe, whose handlers are the probe's, so that what the probe refuses it refuses, and whose equality and hash code throw while the play forbids them, as a query lets go of elements, where no code of an element's may run
    /// </summary>
    public readonly struct Tag(Probe probe) :
        INotifyPropertyChanged,
        IEquatable<Tag>
    {
        public Probe Probe { get; } = probe;

        public int Rank =>
            Probe.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => Probe.PropertyChanged += value;
            remove => Probe.PropertyChanged -= value;
        }

        static void Asked(string seam)
        {
            if (injection is { IdentityForbidden: true } armed)
                throw armed.Throwing(seam);
        }

        public bool Equals(Tag other)
        {
            Asked("equals");
            return ReferenceEquals(Probe, other.Probe);
        }

        public override bool Equals(object? obj) =>
            obj is Tag other && Equals(other);

        public override int GetHashCode()
        {
            Asked("hash");
            return RuntimeHelpers.GetHashCode(Probe);
        }

        public override string ToString() =>
            Probe.ToString();
    }

    /// <summary>
    /// A value the projection makes, whose disposal can be armed to throw
    /// </summary>
    public sealed class Made(int value) :
        IDisposable
    {
        public int Value { get; } = value;

        public void Dispose()
        {
            if (injection is { Disposal: true } armed)
            {
                armed.Disposal = false;
                throw armed.Throwing("dispose");
            }
        }

        public override string ToString() =>
            Value.ToString();
    }

    static readonly Type reportsType = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObserverReports")!;
    static readonly FieldInfo depth = reportsType.GetField("depth", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo locksHeld = reportsType.GetField("locksHeld", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo evaluating = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("Evaluating", BindingFlags.Static | BindingFlags.NonPublic)!;

    static int Key(int rank) =>
        12 / (rank - 5);

    static (CollectionObserver CollectionObserver, ExpressionObserver ExpressionObserver) Observers(bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(int));
        var expressionObserver = new ExpressionObserver(options);
        return (new CollectionObserver(expressionObserver), expressionObserver);
    }

    static Boxed Build<T>(string kind, IObservableCollectionQuery<T> sourceQuery, bool observesElementsDirectly)
    {
        var element = Expression.Parameter(typeof(T), "element");
        var key = Expression.Divide(Expression.Constant(12), Expression.Subtract(Expression.Property(element, nameof(Probe.Rank)), Expression.Constant(5)));
        var built = kind switch
        {
            "where" => Boxed.Of(sourceQuery.ObserveWhere(Expression.Lambda<Func<T, bool>>(Expression.GreaterThan(key, Expression.Constant(1)), element))),
            "select" when observesElementsDirectly => Boxed.Of(sourceQuery.ObserveSelect(Expression.Lambda<Func<T, int>>(key, element))),
            "select" => Boxed.Of(sourceQuery.ObserveSelect(Expression.Lambda<Func<T, Made>>(Expression.New(typeof(Made).GetConstructor([typeof(int)])!, key), element))),
            "group by" => Boxed.Of(sourceQuery.ObserveGroupBy(Expression.Lambda<Func<T, int>>(key, element))),
            "distinct" => Boxed.Of(sourceQuery.ObserveDistinct()),
            _ => Boxed.Of(sourceQuery.ObserveOrderBy(Expression.Lambda<Func<T, IComparable>>(Expression.Convert(key, typeof(IComparable)), element)))
        };
        if (typeof(T) != typeof(Probe) || kind is "group by" or "distinct")
            return built;
        if (kind == "order by")
            OrderingObservedDirectly.AssertObserves(built.Query, observesElementsDirectly);
        else
            ElementObservation.AssertObserves(built.Query, observesElementsDirectly);
        return built;
    }

    /// <summary>
    /// A query of the play seen with its items as objects, so that one play serves every kind
    /// </summary>
    sealed class Boxed(IEnumerable query, Func<Exception?> operationFault, INotifyCollectionChanged notifier, IDisposable disposable) :
        IEnumerable<object?>,
        IDisposable
    {
        public object Query =>
            query;

        public static Boxed Of<T>(IObservableCollectionQuery<T> query) =>
            new(query, () => query.OperationFault, query, query);

        public Exception? OperationFault =>
            operationFault();

        public event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add => notifier.CollectionChanged += value;
            remove => notifier.CollectionChanged -= value;
        }

        public void Dispose() =>
            disposable.Dispose();

        public IEnumerator<object?> GetEnumerator() =>
            query.Cast<object?>().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    static IEnumerable<Exception> Flatten(Exception? fault) =>
        fault switch
        {
            null => [],
            AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Flatten),
            _ => [fault]
        };

    static string Describe(IEnumerable<object?> items) =>
        string.Join(",", items.Select(item => item switch
        {
            Probe probe => probe.Label,
            Made made => made.Value.ToString(),
            null => "null",
            _ => item.ToString()
        }));

    static object?[] Expected(string kind, IReadOnlyList<Probe> source, bool observesElementsDirectly) =>
        kind switch
        {
            "where" => source.Where(probe => probe.Rank != 5 && Key(probe.Rank) > 1).Cast<object?>().ToArray(),
            "select" => source.Select(probe => probe.Rank == 5 ? (observesElementsDirectly ? 0 : null) : (object?)Key(probe.Rank)).ToArray(),
            "group by" => Sorted(source.Where(probe => probe.Rank != 5).GroupBy(probe => Key(probe.Rank)).Select(group => $"{group.Key}:{string.Join(",", Sorted(group.Select(probe => probe.Label)))}")),
            "distinct" => Sorted(source.Distinct().Select(probe => probe.Label)),
            _ => source.Where(probe => probe.Rank != 5).OrderBy(probe => Key(probe.Rank)).Cast<object?>().ToArray()
        };

    static object?[] Sorted(IEnumerable<string> texts) =>
        [.. texts.OrderBy(text => text, StringComparer.Ordinal)];

    /// <summary>
    /// Describes a grouping of the play as its key and the labels of its elements, which a grouping keeps in no order the play pins
    /// </summary>
    static string GroupingText(object? grouping) =>
        grouping switch
        {
            IObservableGrouping<int, Probe> probes => $"{probes.Key}:{string.Join(",", Sorted(probes.Select(probe => probe.Label)))}",
            IObservableGrouping<int, Tag> tags => $"{tags.Key}:{string.Join(",", Sorted(tags.Select(tag => tag.Probe.Label)))}",
            _ => "?"
        };

    static object?[] Comparable(string kind, IEnumerable<object?> items) =>
        kind switch
        {
            "select" => items.Select(item => item switch { Made made => made.Value, int value => value, _ => (object?)null }).ToArray(),
            "group by" => Sorted(items.Select(GroupingText)),
            "distinct" => Sorted(items.Select(item => item switch { Tag tag => tag.Probe.Label, Probe probe => probe.Label, _ => "?" })),
            _ => items.Select(item => item is Tag tag ? tag.Probe : item).ToArray()
        };

    static bool SameItems(string kind, object?[] expected, object?[] actual)
    {
        if (kind != "order by")
            return expected.SequenceEqual(actual);
        if (expected.Length != actual.Length)
            return false;
        return expected.Select(item => Key(((Probe)item!).Rank)).SequenceEqual(actual.Select(item => Key(((Probe)item!).Rank)))
            && expected.GroupBy(item => item).All(group => actual.Count(item => ReferenceEquals(item, group.Key)) == group.Count());
    }

    /// <summary>
    /// Plays one seed and yields every breach of an invariant it meets, each led by the invariant's name
    /// </summary>
    static List<string> Play(int seed, string kind, bool observesElementsDirectly) =>
        Play(seed, kind, observesElementsDirectly, probe => probe, probe => probe);

    /// <summary>
    /// Plays one seed over elements of the type specified, each made from a probe and leading back to it, and yields every breach of an invariant it meets, each led by the invariant's name; over elements of a value type, the play forbids their equality and hash code while the query lets go of elements, as removals and the query's disposal, so that any such code the library runs there is a breach; an operator whose meaning is defined by element equality, as Distinct is, would be exempt, but none of the kinds played is
    /// </summary>
    static List<string> Play<T>(int seed, string kind, bool observesElementsDirectly, Func<Probe, T> make, Func<T, Probe> probeOf)
    {
        var random = new Random(seed);
        var failures = new List<string>();
        var armed = new Injection();
        injection = armed;
        var forbidsIdentity = typeof(T).IsValueType;
        var reports = new List<(Exception Exception, ObserverFaultKind Kind, bool OnCollectionObserver, bool HasSubject)>();
        var pool = Enumerable.Range(0, 8).Select(i => new Probe($"p{i}", random.Next(0, 10))).ToArray();
        var refused = new HashSet<Probe>();
        var source = new ObservableRangeCollection<T>(Enumerable.Range(0, 5).Select(_ => make(pool[random.Next(pool.Length)])).ToList());
        IReadOnlyList<Probe> Probes() =>
            source.Select(probeOf).ToList();
        int IndexOf(Probe probe)
        {
            for (int i = 0, ii = source.Count; i < ii; ++i)
                if (ReferenceEquals(probeOf(source[i]), probe))
                    return i;
            return -1;
        }
        var (collectionObserver, expressionObserver) = Observers(observesElementsDirectly);
        collectionObserver.UnhandledException += (_, e) =>
        {
            if ((int)depth.GetValue(null)! != 0 || (int)locksHeld.GetValue(null)! != 0)
                failures.Add($"I3: a report of {e.Exception.GetType().Name} ran inside the library (depth {depth.GetValue(null)}, locks {locksHeld.GetValue(null)})");
            reports.Add((e.Exception, e.Kind, true, e.Query is not null));
            e.Handled = true;
        };
        expressionObserver.UnhandledException += (_, e) =>
        {
            if ((int)depth.GetValue(null)! != 0 || (int)locksHeld.GetValue(null)! != 0)
                failures.Add($"I3: a report of {e.Exception.GetType().Name} ran inside the library (depth {depth.GetValue(null)}, locks {locksHeld.GetValue(null)})");
            reports.Add((e.Exception, e.Kind, false, e.Observation is not null));
            e.Handled = true;
        };
        var previousEvaluating = evaluating.GetValue(null);
        evaluating.SetValue(null, (Action<object?>)(_ =>
        {
            if (injection is { Defect: true } defect)
            {
                defect.Defect = false;
                throw defect.Throwing("defect");
            }
        }));
        var steps = new List<string>();
        try
        {
            using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
            var query = Build(kind, sourceQuery, observesElementsDirectly);
            var seenByThrowing = 0;
            var seenAfter = 0;
            query.CollectionChanged += (_, _) =>
            {
                ++seenByThrowing;
                if (injection is { Handler: true } handler)
                {
                    handler.Handler = false;
                    throw handler.Throwing("handler");
                }
            };
            query.CollectionChanged += (_, _) => ++seenAfter;
            for (var step = 0; step < 30; ++step)
            {
                armed.Disarm();
                var arm = random.Next(8);
                var change = random.Next(7);
                var held = Probes();
                var absent = pool.Where(probe => !held.Contains(probe)).ToArray();
                var single = held.Where(probe => held.Count(other => ReferenceEquals(other, probe)) == 1).ToArray();
                switch (arm)
                {
                    case 1:
                        armed.Handler = true;
                        break;
                    case 2 when kind == "select" && !observesElementsDirectly:
                        armed.Disposal = true;
                        break;
                    case 3 when observesElementsDirectly:
                        armed.Defect = true;
                        break;
                    case 4 when absent.Length > 0:
                        armed.AddRefusedBy = absent[random.Next(absent.Length)];
                        change = 7;
                        break;
                    case 5 when single.Length > 0:
                        armed.RemoveRefusedBy = single[random.Next(single.Length)];
                        change = 8;
                        break;
                }
                var changeable = pool.Where(probe => !refused.Contains(probe)).ToArray();
                Action act = change switch
                {
                    0 when changeable.Length > 0 => () => changeable[random.Next(changeable.Length)].Rank = random.Next(0, 10),
                    1 => () => source.Insert(random.Next(source.Count + 1), make(pool[random.Next(pool.Length)])),
                    2 when source.Count > 0 => () => source.RemoveAt(random.Next(source.Count)),
                    3 when source.Count > 0 => () => source[random.Next(source.Count)] = make(pool[random.Next(pool.Length)]),
                    4 when source.Count > 1 => () => source.Move(random.Next(source.Count), random.Next(source.Count)),
                    5 => () => source.AddRange([make(pool[random.Next(pool.Length)]), make(pool[random.Next(pool.Length)])]),
                    6 when random.Next(4) == 0 => () => source.ReplaceAll(Enumerable.Range(0, random.Next(2, 6)).Select(_ => make(pool[random.Next(pool.Length)])).ToList()),
                    7 => () => source.Insert(random.Next(source.Count + 1), make(armed.AddRefusedBy!)),
                    8 => () => source.RemoveAt(IndexOf(armed.RemoveRefusedBy!)),
                    _ when changeable.Length > 0 => () => changeable[random.Next(changeable.Length)].Rank = random.Next(0, 10),
                    _ => () => source.Insert(0, make(pool[0]))
                };
                if (forbidsIdentity && kind != "distinct" && change is 2 or 8)
                    armed.IdentityForbidden = true;
                var owedBefore = Flatten(query.OperationFault).Any(fault => fault is UnsettledUnitException);
                var thrownBefore = armed.Thrown.Count;
                var refusing = armed.AddRefusedBy;
                var addsBefore = armed.Thrown.Count(thrown => thrown.Seam == "add");
                steps.Add($"[{step}: arm {arm}, change {change}] ");
                try
                {
                    act();
                }
                catch (Exception ex)
                {
                    failures.Add($"I1: step {step} threw {ex.GetType().Name}: {ex.Message}");
                }
                armed.IdentityForbidden = false;
                if (owedBefore)
                    foreach (var thrown in armed.Thrown.Skip(thrownBefore).Where(thrown => thrown.Seam == "defect"))
                        armed.OnOwedUnits.Add(thrown);
                if (refusing is not null && armed.Thrown.Count(thrown => thrown.Seam == "add") > addsBefore)
                    refused.Add(refusing);
                if (seenAfter != seenByThrowing)
                    failures.Add($"I6: step {step}: the handler past the throwing one saw {seenAfter} announcements against {seenByThrowing}");
            }
            armed.Disarm();
            var settling = pool.Where(probe => !refused.Contains(probe) && IndexOf(probe) >= 0).ToArray();
            if (settling.Length > 0)
                settling[random.Next(settling.Length)].Rank = random.Next(0, 10);
            else
                source.Add(make(pool.First(probe => !refused.Contains(probe))));
            var expected = Expected(kind, Probes(), observesElementsDirectly);
            var actual = Comparable(kind, query);
            if (!SameItems(kind, expected, actual))
                failures.Add($"I4: at rest the query holds {Describe(actual)} where its state gives {Describe(expected)}");
            using (var freshSourceQuery = Observers(observesElementsDirectly).CollectionObserver.ObserveReadOnlyList(source))
            {
                using var fresh = Build(kind, freshSourceQuery, observesElementsDirectly);
                var freshItems = Comparable(kind, fresh);
                if (!SameItems(kind, freshItems, actual))
                    failures.Add($"I4: at rest the query holds {Describe(actual)} where a fresh one holds {Describe(freshItems)}");
            }
            var faulted = Flatten(query.OperationFault).ToList();
            if (faulted.OfType<UnsettledUnitException>().Any())
                failures.Add("I5: at rest the query still shows an owed unit");
            var faultedElements = faulted.OfType<EvaluationFaultException>().Select(fault => probeOf((T)fault.Element!)).Distinct().OrderBy(probe => probe.Label).ToArray();
            Probe[] expectedFaulted = kind == "distinct" ? [] : Probes().Where(probe => probe.Rank == 5).Distinct().OrderBy(probe => probe.Label).ToArray();
            if (!faultedElements.SequenceEqual(expectedFaulted))
                failures.Add($"I4: at rest the query's fault names {string.Join(",", faultedElements.Select(probe => probe.Label))} where its state faults {string.Join(",", expectedFaulted.Select(probe => probe.Label))}");
            if (kind == "select" && !observesElementsDirectly)
                armed.Disposal = true;
            var holding = Probes().Where(probe => !refused.Contains(probe)).ToArray();
            if (holding.Length > 0)
                armed.RemoveRefusedBy = holding[random.Next(holding.Length)];
            armed.IdentityForbidden = forbidsIdentity && kind != "distinct";
            try
            {
                query.Dispose();
            }
            catch (Exception ex)
            {
                failures.Add($"I8: disposing of the query threw {ex.GetType().Name}: {ex.Message}");
            }
            armed.Disarm();
        }
        catch (Exception ex)
        {
            failures.Add($"play: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            evaluating.SetValue(null, previousEvaluating);
            injection = null;
        }
        foreach (var thrown in armed.Thrown)
        {
            if (thrown.Seam is "equals" or "hash")
            {
                failures.Add($"I9: the element's {thrown.Seam} ran as the query let go of elements");
                continue;
            }
            if (thrown.Seam == "defect")
            {
                if (reports.Count(report => ReferenceEquals(report.Exception.InnerException, thrown)) is var defectReports && (defectReports > 1 || defectReports == 0 && !armed.OnOwedUnits.Contains(thrown)))
                    failures.Add($"I5: a defect was reported {defectReports} times");
                continue;
            }
            var reportsOf = reports.Where(report => ReferenceEquals(report.Exception, thrown)).ToList();
            var kindExpected = thrown.Seam switch
            {
                "handler" => ObserverFaultKind.ConsumerHandler,
                "dispose" => ObserverFaultKind.ValueDisposal,
                _ => ObserverFaultKind.EventAccessor
            };
            if (reportsOf.Count != 1)
                failures.Add($"I2: what was thrown at {thrown.Seam} was reported {reportsOf.Count} times");
            else if (!reportsOf[0].OnCollectionObserver || reportsOf[0].Kind != kindExpected || !reportsOf[0].HasSubject)
                failures.Add($"I2: what was thrown at {thrown.Seam} was reported on {(reportsOf[0].OnCollectionObserver ? "the collection observer" : "the expression observer")} as {reportsOf[0].Kind}{(reportsOf[0].HasSubject ? "" : " with no subject")}");
        }
        if (reports.Any(report => report.Exception is DivideByZeroException || report.Exception.InnerException is DivideByZeroException))
            failures.Add("I2: what the lambda threw was reported");
        foreach (var report in reports.Where(report => report.Exception is not InjectedException && report.Exception.InnerException is not InjectedException))
            failures.Add($"I2: a report of {report.Exception.GetType().Name} ({report.Kind}) that nothing injected: {report.Exception.Message}");
        if (failures.Count > 0)
            failures.Insert(0, $"seed {seed}, {kind}, {(observesElementsDirectly ? "direct" : "ordinary")}{(forbidsIdentity ? ", value type" : "")}: {string.Join("", steps)}");
        return failures;
    }

    [TestMethod]
    [Timeout(600000)]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void EveryInvariantOfWhatIsThrownHoldsUnderRandomInjection(string kind, bool observesElementsDirectly)
    {
        var breaches = new List<string>();
        for (var seed = 1; seed <= 200 && breaches.Count < 40; ++seed)
            breaches.AddRange(Play(seed, kind, observesElementsDirectly));
        var byInvariant = breaches.Where(breach => breach.Length > 1 && breach[0] == 'I' && char.IsDigit(breach[1])).GroupBy(breach => breach[..2]).Select(group => $"{group.Key} x{group.Count()}");
        Assert.AreEqual(0, breaches.Count, $"{string.Join(", ", byInvariant)}: {string.Join(" || ", breaches.Take(12))}");
    }

    /// <summary>
    /// The play of <see cref="EveryInvariantOfWhatIsThrownHoldsUnderRandomInjection"/> over elements of a value type, whose records the registries keep apart from those of other objects, with the elements' equality and hash code forbidden as the query lets go of elements, since letting go of one runs none of its code (R1, R4, R8, D1)
    /// </summary>
    [TestMethod]
    [Timeout(600000)]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void EveryInvariantOfWhatIsThrownHoldsUnderRandomInjectionOverValueTypeElements(string kind, bool observesElementsDirectly)
    {
        var breaches = new List<string>();
        for (var seed = 1; seed <= 200 && breaches.Count < 40; ++seed)
            breaches.AddRange(Play(seed, kind, observesElementsDirectly, probe => new Tag(probe), tag => tag.Probe));
        var byInvariant = breaches.Where(breach => breach.Length > 1 && breach[0] == 'I' && char.IsDigit(breach[1])).GroupBy(breach => breach[..2]).Select(group => $"{group.Key} x{group.Count()}");
        Assert.AreEqual(0, breaches.Count, $"{string.Join(", ", byInvariant)}: {string.Join(" || ", breaches.Take(12))}");
    }

    /// <summary>
    /// The play of <see cref="EveryInvariantOfWhatIsThrownHoldsUnderRandomInjection"/> over a grouping and a distinct query, over elements of a reference type and of a value type; over a value type, a grouping finds a leaving element's bookkeeping, which its meaning does not need, so the element's equality and hash code are forbidden there, while a distinct query's meaning is element equality, so they are not
    /// </summary>
    [TestMethod]
    [Timeout(600000)]
    [DataRow("group by", true, false)]
    [DataRow("group by", false, false)]
    [DataRow("group by", true, true, IgnoreMessage = "waits for the release which rebuilds groupings, lookups and queries of dictionaries to observe their elements themselves")]
    [DataRow("group by", false, true, IgnoreMessage = "waits for 10.0, which removes the queries observing each element, and for groupings, lookups and queries of dictionaries to be rebuilt to observe their elements themselves")]
    [DataRow("distinct", true, false)]
    [DataRow("distinct", false, false)]
    [DataRow("distinct", true, true)]
    [DataRow("distinct", false, true)]
    public void EveryInvariantOfWhatIsThrownHoldsUnderRandomInjectionInTables(string kind, bool observesElementsDirectly, bool overValueTypeElements)
    {
        var breaches = new List<string>();
        for (var seed = 1; seed <= 200 && breaches.Count < 40; ++seed)
            breaches.AddRange(overValueTypeElements ? Play(seed, kind, observesElementsDirectly, probe => new Tag(probe), tag => tag.Probe) : Play(seed, kind, observesElementsDirectly));
        var byInvariant = breaches.Where(breach => breach.Length > 1 && breach[0] == 'I' && char.IsDigit(breach[1])).GroupBy(breach => breach[..2]).Select(group => $"{group.Key} x{group.Count()}");
        Assert.AreEqual(0, breaches.Count, $"{string.Join(", ", byInvariant)}: {string.Join(" || ", breaches.Take(12))}");
    }
}
