namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A dictionary tells its keys apart by a comparer of its own, which may hold apart keys their equality calls the same or take for one keys their equality tells apart, and every query over it tells them apart as the dictionary does, as it is built and through every kind of change; the queries for the value of a key are left out where equal keys are told apart other than by reference, since one is handed out for both
/// </summary>
[TestClass]
public class KeysToldApartByTheComparerOfTheirDictionary
{
    /// <summary>
    /// A key which equals every other of its number
    /// </summary>
    sealed class Key(int number, int serial) :
        IComparable<Key>
    {
        public int Number { get; } = number;

        public int Serial { get; } = serial;

        public int CompareTo(Key? other) =>
            Number.CompareTo(other?.Number);

        public override bool Equals(object? obj) =>
            obj is Key other && other.Number == Number;

        public override int GetHashCode() =>
            Number;

        public override string ToString() =>
            $"{Number}-{Serial}";
    }

    /// <summary>
    /// Tells keys of one number apart by their serials, throwing once told to
    /// </summary>
    sealed class BySerial :
        IEqualityComparer<Key>
    {
        public int? UntilItThrowsOnce { get; set; }

        public bool Equals(Key? x, Key? y)
        {
            ThrowIfDue();
            return x?.Number == y?.Number && x?.Serial == y?.Serial;
        }

        public int GetHashCode(Key obj)
        {
            ThrowIfDue();
            return obj.Number;
        }

        void ThrowIfDue()
        {
            if (UntilItThrowsOnce is not { } left)
                return;
            UntilItThrowsOnce = left > 0 ? left - 1 : null;
            if (left == 0)
                throw new NotSupportedException("these cannot be compared");
        }
    }

    sealed class ImmediateSynchronizationContext :
        SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) =>
            d(state);

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    /// <summary>
    /// A dictionary to observe, five keys to put in it, the same five as they are spelled the second time, and the comparers which tell them apart and order them
    /// </summary>
    sealed record Subject<TKey>(IDictionary<TKey, int> Source, Action<Dictionary<TKey, int>> Reset, TKey[] Keys, TKey[] Again, IEqualityComparer<TKey> Equality, IComparer<TKey> Order)
        where TKey : notnull;

    static readonly string[] sources = ["by reference", "by serial", "by serial, concurrent", "by serial, sorted", "by letter", "by letter, concurrent", "by letter, sorted", "by letter, sorted by a comparison"];

    static readonly string[] routes = ["itself", nameof(IObservableDictionaryQuery<,>.ObserveCast), nameof(IObservableDictionaryQuery<,>.ObserveConcurrently), nameof(IObservableDictionaryQuery<,>.ObserveOfType), nameof(IObservableDictionaryQuery<,>.ObserveSelect), nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContext), nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContextEventually), nameof(IObservableDictionaryQuery<,>.ObserveWhere)];

    public static IEnumerable<object[]> Chains =>
        from source in sources
        from route in routes
        from isThreadSafe in new[] { false, true }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { source, route, isThreadSafe, observesElementsDirectly };

    public static IEnumerable<object[]> Copies =>
        from source in sources
        from route in routes
        where route is nameof(IObservableDictionaryQuery<,>.ObserveConcurrently) or nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContext) or nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContextEventually)
        from isThreadSafe in new[] { false, true }
        select new object[] { source, route, isThreadSafe };

    static Subject<Key> Finer(string source)
    {
        Key[] keys = [new(7, 1), new(7, 2), new(8, 3), new(8, 4), new(9, 5)];
        var byNumber = Comparer<Key>.Default;
        IEqualityComparer<Key> equality = source == "by reference" ? ReferenceEqualityComparer.Instance : new BySerial();
        switch (source)
        {
            case "by serial, concurrent":
                var concurrent = new ObservableConcurrentDictionary<Key, int>(equality);
                return new(concurrent, concurrent.Reset, keys, keys, equality, byNumber);
            case "by serial, sorted":
                var sorted = new ObservableSortedDictionary<Key, int>(Comparer<Key>.Create((x, y) => x.Serial.CompareTo(y.Serial)));
                return new(sorted, sorted.Reset, keys, keys, equality, byNumber);
            default:
                var dictionary = new ObservableDictionary<Key, int>(equality);
                return new(dictionary, dictionary.Reset, keys, keys, equality, byNumber);
        }
    }

    static Subject<string> Coarser(string source)
    {
        string[] keys = ["alpha", "beta", "gamma", "delta", "epsilon"];
        string[] again = ["ALPHA", "BETA", "GAMMA", "DELTA", "EPSILON"];
        var equality = StringComparer.OrdinalIgnoreCase;
        switch (source)
        {
            case "by letter, concurrent":
                var concurrent = new ObservableConcurrentDictionary<string, int>(equality);
                return new(concurrent, concurrent.Reset, keys, again, equality, equality);
            case "by letter, sorted":
                var sorted = new ObservableSortedDictionary<string, int>(equality);
                return new(sorted, sorted.Reset, keys, again, equality, equality);
            case "by letter, sorted by a comparison":
                var sortedByComparison = new ObservableSortedDictionary<string, int>(Comparer<string>.Create((x, y) => string.Compare(x, y, StringComparison.OrdinalIgnoreCase)));
                return new(sortedByComparison, sortedByComparison.Reset, keys, again, equality, equality);
            default:
                var dictionary = new ObservableDictionary<string, int>(equality);
                return new(dictionary, dictionary.Reset, keys, again, equality, equality);
        }
    }

    /// <summary>
    /// Makes every kind of change to a subject, the pairs of a reset including two whose keys only the dictionary's comparer may tell apart, calling back once it holds its first pairs and after each change
    /// </summary>
    static void Play<TKey>(Subject<TKey> subject, Action<string> check)
        where TKey : notnull
    {
        var (source, reset, keys, again, equality, _) = subject;
        check("as built");
        source.Add(keys[3], 4);
        check("after an addition");
        source[again[1]] = 5;
        check("after a replacement");
        source.Remove(again[0]);
        check("after a removal");
        reset(new(equality) { [again[0]] = 6, [keys[1]] = 7, [keys[4]] = 8 });
        check("after a reset");
        source.Add(keys[2], 9);
        check("after an addition past the reset");
        source[keys[0]] = 10;
        check("after a replacement past the reset");
        source.Remove(again[1]);
        check("after a removal past the reset");
        reset(new(equality) { [keys[2]] = 11, [keys[3]] = 12 });
        check("after another reset");
    }

    static (CollectionObserver Observer, ConcurrentQueue<string> Reports) Observer(bool isThreadSafe, bool observesElementsDirectly)
    {
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { IsThreadSafe = isThreadSafe, ObservesElementsDirectly = observesElementsDirectly }));
        var reports = new ConcurrentQueue<string>();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reports.Enqueue($"{e.Kind}: {e.Exception.Message}");
        };
        return (observer, reports);
    }

    static IObservableDictionaryQuery<TKey, int> Follow<TKey>(IObservableDictionaryQuery<TKey, int> query, string route, IEqualityComparer<TKey> equality)
        where TKey : notnull =>
        route switch
        {
            nameof(query.ObserveCast) => query.ObserveCast<int>(),
            nameof(query.ObserveConcurrently) => query.ObserveConcurrently(),
            nameof(query.ObserveOfType) => query.ObserveOfType<int>(),
            nameof(query.ObserveSelect) => query.ObserveSelect((key, value) => key, (key, value) => value, equality),
            nameof(query.ObserveUsingSynchronizationContext) => query.ObserveUsingSynchronizationContext(new ImmediateSynchronizationContext()),
            nameof(query.ObserveUsingSynchronizationContextEventually) => query.ObserveUsingSynchronizationContextEventually(new ImmediateSynchronizationContext()),
            nameof(query.ObserveWhere) => query.ObserveWhere((key, value) => value > 0),
            _ => query
        };

    /// <summary>
    /// Asks for a query by a method of the interface, giving each parameter the one argument of its type
    /// </summary>
    static object Ask<TKey>(MethodInfo method, IObservableDictionaryQuery<TKey, int> query, Subject<TKey> subject, TKey key)
        where TKey : notnull
    {
        if (method.IsGenericMethodDefinition)
            method = method.MakeGenericMethod([.. method.GetGenericArguments().Select((argument, index) =>
                method.Name is nameof(query.ObserveCast) or nameof(query.ObserveOfType) ? typeof(object) : index == 0 && method.Name == nameof(query.ObserveSelect) && method.GetParameters().Length == 3 ? typeof(TKey) : typeof(int))]);
        var arguments = new Dictionary<Type, object>
        {
            [typeof(Expression<Func<TKey, int, bool>>)] = (Expression<Func<TKey, int, bool>>)((key, value) => value > 5),
            [typeof(Expression<Func<TKey, int, int>>)] = (Expression<Func<TKey, int, int>>)((key, value) => value * 2),
            [typeof(Expression<Func<TKey, int, TKey>>)] = (Expression<Func<TKey, int, TKey>>)((key, value) => key),
            [typeof(Func<int>)] = (Func<int>)(() => 0),
            [typeof(Func<int, TKey, int, int>)] = (Func<int, TKey, int, int>)((sum, key, value) => sum + value),
            [typeof(Func<int, int>)] = (Func<int, int>)(sum => sum),
            [typeof(IComparer<TKey>)] = subject.Order,
            [typeof(IEqualityComparer<TKey>)] = subject.Equality,
            [typeof(SynchronizationContext)] = new ImmediateSynchronizationContext(),
            [typeof(TKey)] = key
        };
        return method.Invoke(query, [.. method.GetParameters().Select(parameter => arguments[parameter.ParameterType])])!;
    }

    /// <summary>
    /// Yields what the pairs a source holds imply a method's query shows, in each of the ways it may be shown
    /// </summary>
    static string[] Implied<TKey>(MethodInfo method, Subject<TKey> subject, TKey key)
        where TKey : notnull
    {
        var parameters = method.GetParameters().Select(parameter => parameter.ParameterType).ToList();
        var pairs = subject.Source.Where(pair => !parameters.Contains(typeof(Expression<Func<TKey, int, bool>>)) || pair.Value > 5).ToList();
        var values = pairs.Select(pair => pair.Value).ToList();
        var scale = method.IsGenericMethodDefinition ? 2 : 1;
        string[] ends(bool isLast, bool isDefault) =>
            values.Count == 0 ? [isDefault ? "0" : "fault"] : [.. pairs.Where(pair => pairs.All(other => subject.Order.Compare(pair.Key, other.Key) * (isLast ? -1 : 1) <= 0)).Select(pair => $"{pair.Value}")];
        string valueFor(string missing) =>
            pairs.Where(pair => subject.Equality.Equals(pair.Key, key)).Select(pair => $"{pair.Value}").SingleOrDefault() ?? missing;
        return method.Name switch
        {
            nameof(IObservableDictionaryQuery<,>.ObserveAggregate) => [$"{values.Sum()}"],
            nameof(IObservableDictionaryQuery<,>.ObserveAll) => [$"{values.Count == subject.Source.Count}"],
            nameof(IObservableDictionaryQuery<,>.ObserveAny) => [$"{values.Count > 0}"],
            nameof(IObservableDictionaryQuery<,>.ObserveAverage) => [$"{values.Sum() * scale / values.Count}"],
            nameof(IObservableDictionaryQuery<,>.ObserveCount) => [$"{values.Count}"],
            nameof(IObservableDictionaryQuery<,>.ObserveFirst) => ends(false, false),
            nameof(IObservableDictionaryQuery<,>.ObserveFirstOrDefault) => ends(false, true),
            nameof(IObservableDictionaryQuery<,>.ObserveLast) => ends(true, false),
            nameof(IObservableDictionaryQuery<,>.ObserveLastOrDefault) => ends(true, true),
            nameof(IObservableDictionaryQuery<,>.ObserveMax) => [$"{values.Max() * scale}"],
            nameof(IObservableDictionaryQuery<,>.ObserveMin) => [$"{values.Min() * scale}"],
            nameof(IObservableDictionaryQuery<,>.ObserveSingle) => [values.Count == 1 ? $"{values[0]}" : "fault"],
            nameof(IObservableDictionaryQuery<,>.ObserveSingleOrDefault) => [values.Count == 0 ? "0" : values.Count == 1 ? $"{values[0]}" : "fault"],
            nameof(IObservableDictionaryQuery<,>.ObserveSum) => [$"{values.Sum() * scale}"],
            nameof(IObservableDictionaryQuery<,>.ObserveSelect) or nameof(IObservableDictionaryQuery<,>.ObserveToCollection) => [Joined(values.Select(value => value * scale))],
            nameof(IObservableDictionaryQuery<,>.ObserveValueFor) => [valueFor("fault")],
            nameof(IObservableDictionaryQuery<,>.ObserveValueForOrDefault) => [valueFor("0")],
            nameof(IObservableDictionaryQuery<,>.ObserveCast) or nameof(IObservableDictionaryQuery<,>.ObserveConcurrently) or nameof(IObservableDictionaryQuery<,>.ObserveOfType) or nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContext) or nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContextEventually) or nameof(IObservableDictionaryQuery<,>.ObserveWhere) => [Joined(values)],
            _ => throw new NotSupportedException($"what {method} shows is not worked out here")
        };
    }

    static string Joined(IEnumerable<int> values) =>
        string.Join(",", values.OrderBy(value => value));

    static string Shown<TKey, TValue>(IObservableDictionaryQuery<TKey, TValue> query)
        where TKey : notnull
    {
        var pairs = query.Select(pair => pair).ToList();
        return query.OperationFault is not null ? "fault" : pairs.Count != query.Count || pairs.Any(pair => !query.TryGetValue(pair.Key, out var value) || !Equals(value, pair.Value)) ? "pairs other than it counts or looks up" : Joined(pairs.Select(pair => Convert.ToInt32(pair.Value)));
    }

    static string Shown<TKey>(object query)
        where TKey : notnull =>
        query switch
        {
            IObservableScalarQuery<KeyValuePair<TKey, int>> pair => pair.Evaluation.Fault is not null ? "fault" : $"{pair.Evaluation.Result.Value}",
            IObservableScalarQuery<bool> flag => flag.Evaluation.Fault is not null ? "fault" : $"{flag.Evaluation.Result}",
            IObservableScalarQuery<int> number => number.Evaluation.Fault is not null ? "fault" : $"{number.Evaluation.Result}",
            IObservableCollectionQuery<int> collection => collection.OperationFault is not null ? "fault" : Joined(collection),
            IObservableDictionaryQuery<TKey, int> dictionary => Shown(dictionary),
            IObservableDictionaryQuery<TKey, object> boxed => Shown(boxed),
            IObservableDictionaryQuery<int, int> projected => Shown(projected),
            _ => throw new NotSupportedException($"what {query} shows is not read here")
        };

    [TestMethod]
    [DynamicData(nameof(Chains))]
    public void EveryQueryShowsWhatTheDictionaryImplies(string source, string route, bool isThreadSafe, bool observesElementsDirectly)
    {
        if (source.StartsWith("by letter"))
            EveryQueryShowsWhatTheDictionaryImplies(Coarser(source), route, isThreadSafe, observesElementsDirectly);
        else
            EveryQueryShowsWhatTheDictionaryImplies(Finer(source), route, isThreadSafe, observesElementsDirectly);
    }

    static void EveryQueryShowsWhatTheDictionaryImplies<TKey>(Subject<TKey> subject, string route, bool isThreadSafe, bool observesElementsDirectly)
        where TKey : notnull
    {
        for (var i = 0; i < 3; ++i)
            subject.Source.Add(subject.Keys[i], i + 1);
        var (observer, reports) = Observer(isThreadSafe, observesElementsDirectly);
        using var query = observer.ObserveReadOnlyDictionary((IReadOnlyDictionary<TKey, int>)subject.Source);
        var followed = Follow(query, route, subject.Equality);
        var wrong = new List<string>();
        var asked = new List<(MethodInfo Method, TKey Key, object Query)>();
        foreach (var method in typeof(IObservableDictionaryQuery<TKey, int>).GetMethods().Where(method => method.Name.StartsWith("Observe") && !(subject.Equality is BySerial && method.Name is nameof(query.ObserveValueFor) or nameof(query.ObserveValueForOrDefault))))
            foreach (var key in method.GetParameters() is [{ ParameterType: var type }] && type == typeof(TKey) ? subject.Keys.Concat(subject.Again) : [subject.Keys[0]])
                asked.Add((method, key, Ask(method, followed, subject, key)));
        Play(subject, at =>
        {
            foreach (var (method, key, answer) in asked)
                if (Shown<TKey>(answer) is var shown && Implied(method, subject, key) is var implied && !implied.Contains(shown))
                    wrong.Add($"{at}, {method.Name}({string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType == typeof(TKey) ? $"{key}" : parameter.Name))}) shows {shown} rather than {string.Join(" or ", implied)}");
        });
        foreach (var (_, _, answer) in asked)
            ((IDisposable)answer).Dispose();
        if (!ReferenceEquals(followed, query))
            followed.Dispose();
        Assert.AreEqual(0, wrong.Count, string.Join(Environment.NewLine, wrong));
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
        Assert.AreEqual(0, query.CachedObservableQueries);
    }

    [TestMethod]
    [DynamicData(nameof(Copies))]
    public void AQueryKeepingACopyAnnouncesAndHoldsWhatTheDictionaryDoes(string source, string route, bool isThreadSafe)
    {
        if (source.StartsWith("by letter"))
            AQueryKeepingACopyAnnouncesAndHoldsWhatTheDictionaryDoes(Coarser(source), route, isThreadSafe);
        else
            AQueryKeepingACopyAnnouncesAndHoldsWhatTheDictionaryDoes(Finer(source), route, isThreadSafe);
    }

    static void AQueryKeepingACopyAnnouncesAndHoldsWhatTheDictionaryDoes<TKey>(Subject<TKey> subject, string route, bool isThreadSafe)
        where TKey : notnull
    {
        for (var i = 0; i < 3; ++i)
            subject.Source.Add(subject.Keys[i], i + 1);
        var (observer, reports) = Observer(isThreadSafe, false);
        using var query = observer.ObserveReadOnlyDictionary((IReadOnlyDictionary<TKey, int>)subject.Source);
        using (var followed = Follow(query, route, subject.Equality))
        {
            var told = new Dictionary<TKey, int>(followed, subject.Equality);
            var listed = followed.ToList();
            ((INotifyDictionaryChanged<TKey, int>)followed).DictionaryChanged += (_, e) =>
            {
                if (e.Action is NotifyDictionaryChangedAction.Reset)
                {
                    told = new(followed, subject.Equality);
                    return;
                }
                foreach (var (key, value) in e.OldItems)
                    Assert.IsTrue(told.Remove(key, out var held) && held == value, $"{key} was announced as leaving with {value}");
                foreach (var (key, value) in e.NewItems)
                    told.Add(key, value);
            };
            ((INotifyCollectionChanged)followed).CollectionChanged += (_, e) =>
            {
                if (e.Action is NotifyCollectionChangedAction.Reset)
                {
                    listed = [.. followed];
                    return;
                }
                foreach (KeyValuePair<TKey, int> pair in e.OldItems ?? Array.Empty<object>())
                    Assert.AreEqual(1, listed.RemoveAll(held => subject.Equality.Equals(held.Key, pair.Key) && held.Value == pair.Value), $"{pair} was announced as leaving");
                foreach (KeyValuePair<TKey, int> pair in e.NewItems ?? Array.Empty<object>())
                    listed.Add(pair);
            };
            Play(subject, at =>
            {
                var expected = Joined(subject.Source.Values);
                Assert.IsNull(followed.OperationFault, at);
                Assert.AreEqual(expected, Joined(followed.Select(pair => pair.Value)), at);
                Assert.AreEqual(expected, Joined(told.Values), $"told of as a dictionary, {at}");
                Assert.AreEqual(expected, Joined(listed.Select(pair => pair.Value)), $"told of as a collection, {at}");
                foreach (var key in subject.Keys)
                    Assert.AreEqual(subject.Source.TryGetValue(key, out var value) ? value : null, followed.TryGetValue(key, out var held) ? held : (int?)null, $"looked up by {key}, {at}");
            });
        }
        Assert.AreEqual(0, reports.Count, string.Join(Environment.NewLine, reports));
    }

    [TestMethod]
    [DataRow(nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContext), false)]
    [DataRow(nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContext), true)]
    [DataRow(nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContextEventually), false)]
    [DataRow(nameof(IObservableDictionaryQuery<,>.ObserveUsingSynchronizationContextEventually), true)]
    public void AComparerWhichThrowsAsAResetIsAppliedLeavesTheQueryFaultedUntilTheNextChange(string route, bool isThreadSafe)
    {
        var timesFaulted = 0;
        for (var comparisons = 0; comparisons < 40; ++comparisons)
        {
            var subject = Finer("by serial");
            var comparer = (BySerial)subject.Equality;
            for (var i = 0; i < 3; ++i)
                subject.Source.Add(subject.Keys[i], i + 1);
            var (observer, reports) = Observer(isThreadSafe, false);
            using var query = observer.ObserveReadOnlyDictionary((IReadOnlyDictionary<Key, int>)subject.Source);
            using var followed = Follow(query, route, subject.Equality);
            var replacement = new Dictionary<Key, int>(comparer) { [subject.Keys[0]] = 6, [subject.Keys[1]] = 7, [subject.Keys[4]] = 8 };
            comparer.UntilItThrowsOnce = comparisons;
            try
            {
                subject.Reset(replacement);
            }
            catch (NotSupportedException)
            {
                continue;
            }
            var isThrown = comparer.UntilItThrowsOnce is null;
            comparer.UntilItThrowsOnce = null;
            Assert.AreEqual(isThrown, followed.OperationFault is not null, $"thrown after {comparisons} comparisons: {string.Join(Environment.NewLine, reports)}");
            Assert.IsTrue(Task.Run(() => subject.Source.Add(subject.Keys[2], 9)).Wait(TimeSpan.FromSeconds(30)), "a lock was still held");
            Assert.IsNull(followed.OperationFault, $"thrown after {comparisons} comparisons");
            Assert.AreEqual("6,7,8,9", Joined(followed.Select(pair => pair.Value)), $"thrown after {comparisons} comparisons");
            if (!isThrown)
                break;
            ++timesFaulted;
        }
        Assert.AreNotEqual(0, timesFaulted, "the comparer never threw as the reset was applied");
    }
}
