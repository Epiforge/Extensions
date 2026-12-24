namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query whose elements another thread changes once the query has read what one evaluates to, and which holds every element either in its contents or in its fault, by that one reading, until the change is told, and what a query made afterward holds once it has been
/// </summary>
[TestClass]
public class EvaluationsReadOnceForEachChange
{
    /// <summary>
    /// An element whose value can be read or not
    /// </summary>
    sealed class Part(int id, bool isFaulted = false) :
        PropertyChangeNotifier
    {
        bool isFaulted = isFaulted;

        public int Id { get; } = id;

        public bool IsFaulted
        {
            get => Volatile.Read(ref isFaulted);
            set
            {
                Volatile.Write(ref isFaulted, value);
                OnPropertyChanged(nameof(Value));
            }
        }

        public int Value =>
            IsFaulted ? throw new InvalidOperationException("the value cannot be read") : Id * 10;

        public override string ToString() =>
            $"{Id}";
    }

    sealed record Shown(IDisposable Query, Func<IEnumerable<int>> Values, Func<Exception?> Fault)
    {
        internal IEnumerable<string> Contents =>
            Values().Where(value => value != 0).Select(value => $"{value / 10}").OrderBy(id => id, StringComparer.Ordinal);

        internal IEnumerable<string> Faulted =>
            Elements(Fault()).OrderBy(id => id, StringComparer.Ordinal);

        static IEnumerable<string> Elements(Exception? fault) =>
            fault switch
            {
                null => [],
                AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Elements),
                EvaluationFaultException elementFault => [$"{elementFault.Element}"],
                _ => [fault.Message]
            };

        public override string ToString() =>
            $"contents {string.Join(",", Contents)}; faulted {string.Join(",", Faulted)}";
    }

    static Shown Over(string kind, IObservableDictionaryQuery<int, Part> source)
    {
        switch (kind)
        {
            case "to collection":
                var collection = source.ObserveToCollection((key, part) => part.Value);
                return new(collection, () => collection, () => collection.OperationFault);
            case "where":
                var where = source.ObserveWhere((key, part) => part.Value > 0);
                return new(where, () => where.Keys.Select(key => key * 10), () => where.OperationFault);
            default:
                var select = source.ObserveSelect((key, part) => key, (key, part) => part.Value);
                return new(select, () => select.Values, () => select.OperationFault);
        }
    }

    static Shown Over(string kind, IObservableCollectionQuery<Part> source)
    {
        switch (kind)
        {
            case "where":
                var where = source.ObserveWhere(part => part.Value > 0);
                return new(where, () => where.Select(part => part.Id * 10), () => where.OperationFault);
            case "select":
                var select = source.ObserveSelect(part => part.Value);
                return new(select, () => select, () => select.OperationFault);
            case "order by":
                var ordering = source.ObserveOrderBy(part => part.Value);
                return new(ordering, () => ordering.Select(part => part.Id * 10), () => ordering.OperationFault);
            case "group by":
                var groupings = source.ObserveGroupBy(part => part.Value);
                return new(groupings, () => Enumerable.SelectMany<IEnumerable<Part>, int>(groupings, grouping => Enumerable.Select(grouping, part => part.Id * 10)), () => groupings.OperationFault);
            case "to lookup":
                var lookup = source.ObserveToLookup(part => part.Value);
                return new(lookup, () => Enumerable.SelectMany<IEnumerable<Part>, int>(lookup.Values, grouping => Enumerable.Select(grouping, part => part.Id * 10)), () => lookup.OperationFault);
            default:
                var dictionary = source.ObserveToDictionary(part => part.Id, part => part.Value);
                return new(dictionary, () => dictionary.Values, () => dictionary.OperationFault);
        }
    }

    static void AssertReadsOnce(Part part, string change, bool observesElementsDirectly, Func<CollectionObserver, IDisposable> observe, Func<IDisposable, Shown> over, bool isBuilt, Action act, bool isHeldOnce = true, bool changesBeforeReading = false)
    {
        var (observer, control) = LettingThrough.Create(observesElementsDirectly);
        using var source = observe(new(observer));
        control.Watches = argument => ReferenceEquals(argument, part) || argument is KeyValuePair<int, Part> { Value: { } value } && ReferenceEquals(value, part);
        var before = isBuilt ? null : over(source);
        Thread? other = null;
        Exception? thrown = null;
        control.KeepsWaiting = true;
        void Change()
        {
            other = new Thread(() =>
            {
                try
                {
                    part.IsFaulted = change == "faults";
                }
                catch (Exception ex)
                {
                    thrown = ex;
                }
            }) { IsBackground = true };
            other.Start();
            control.Waiting.Wait(TimeSpan.FromSeconds(10));
        }
        if (changesBeforeReading)
            control.BeforeReading = Change;
        else
            control.AfterReading = Change;
        Shown shown;
        string untold;
        bool isTorn;
        try
        {
            if (isBuilt)
                shown = over(source);
            else
            {
                act();
                shown = before!;
            }
            untold = $"{shown}";
            isTorn = !shown.Contents.Concat(shown.Faulted).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(["1", "2", "3"]);
        }
        finally
        {
            control.Told.Set();
        }
        Assert.IsNotNull(other, "the element was never read");
        Assert.IsTrue(other.Join(TimeSpan.FromSeconds(20)), "the other thread never ended");
        Assert.IsNull(thrown, $"the change of the element threw: {thrown}");
        using var freshSource = observe(new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })));
        var fresh = over(freshSource);
        Assert.AreEqual($"{fresh}", $"{shown}", $"at rest the query does not hold what one made afterward does ({untold} before the change was told)");
        if (isHeldOnce)
            Assert.IsFalse(isTorn, $"before the change was told, an element was both held and faulted, or neither: {untold}");
        fresh.Query.Dispose();
        shown.Query.Dispose();
    }

    public static IEnumerable<object[]> DictionaryCases =>
        from kind in new[] { "to collection", "where", "select" }
        from way in new[] { "build", "reset", "addition", "replacement" }
        from change in new[] { "faults", "is sound again" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { kind, way, change, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(DictionaryCases))]
    public void AQueryOverADictionaryReadsAnElementOnce(string kind, string way, string change, bool observesElementsDirectly)
    {
        var one = new Part(1);
        var two = new Part(2, change != "faults");
        var three = new Part(3);
        var whole = new Dictionary<int, Part> { [1] = one, [2] = two, [3] = three };
        var dictionary = new ObservableDictionary<int, Part>(way switch
        {
            "build" => whole,
            "replacement" => new Dictionary<int, Part> { [1] = one, [2] = new(2), [3] = three },
            _ => new Dictionary<int, Part> { [1] = one, [3] = three }
        });
        AssertReadsOnce(two, change, observesElementsDirectly, observer => observer.ObserveReadOnlyDictionary(dictionary), source => Over(kind, (IObservableDictionaryQuery<int, Part>)source), way == "build", way switch
        {
            "reset" => () => dictionary.Reset(whole),
            "addition" => () => dictionary.Add(2, two),
            _ => () => dictionary[2] = two
        });
    }

    public static IEnumerable<object[]> CollectionCases =>
        from kind in new[] { "where", "select", "order by", "group by", "to lookup", "to dictionary" }
        from way in new[] { "build", "reset", "addition", "additions" }
        from change in new[] { "faults", "is sound again" }
        from observesElementsDirectly in new[] { false, true }
        select new object[] { kind, way, change, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(CollectionCases))]
    public void AQueryOverACollectionReadsAnElementOnce(string kind, string way, string change, bool observesElementsDirectly)
    {
        var one = new Part(1);
        var two = new Part(2, change != "faults");
        var three = new Part(3);
        var collection = new ObservableRangeCollection<Part>(way switch
        {
            "build" => [one, two, three],
            "additions" => [one],
            _ => [one, three]
        });
        AssertReadsOnce(two, change, observesElementsDirectly, observer => observer.ObserveReadOnlyList(collection), source => Over(kind, (IObservableCollectionQuery<Part>)source), way == "build", way switch
        {
            "reset" => () => collection.Reset([one, two, three]),
            "addition" => () => collection.Insert(1, two),
            _ => () => collection.AddRange([two, three])
        });
    }

    [TestMethod]
    [DynamicData(nameof(CollectionCases))]
    public void AQueryOverACollectionWhichHoldsAnElementTwiceHoldsWhatOneMadeAfterwardDoes(string kind, string way, string change, bool observesElementsDirectly)
    {
        var one = new Part(1);
        var two = new Part(2, change != "faults");
        var collection = new ObservableRangeCollection<Part>(way switch
        {
            "build" => [one, two, two],
            _ => [one]
        });
        AssertReadsOnce(two, change, observesElementsDirectly, observer => observer.ObserveReadOnlyList(collection), source => Over(kind, (IObservableCollectionQuery<Part>)source), way == "build", way switch
        {
            "reset" => () => collection.Reset([one, two, two]),
            "addition" => () =>
            {
                collection.Add(two);
                collection.Add(two);
            },
            _ => () => collection.AddRange([two, two])
        }, false);
    }

    [TestMethod]
    [DynamicData(nameof(CollectionCases))]
    public void AQueryOverACollectionTakesAChangeMadeAsItIsAboutToReadAnElement(string kind, string way, string change, bool observesElementsDirectly)
    {
        var one = new Part(1);
        var two = new Part(2, change != "faults");
        var three = new Part(3);
        var collection = new ObservableRangeCollection<Part>(way switch
        {
            "build" => [one, two, three],
            "additions" => [one],
            _ => [one, three]
        });
        AssertReadsOnce(two, change, observesElementsDirectly, observer => observer.ObserveReadOnlyList(collection), source => Over(kind, (IObservableCollectionQuery<Part>)source), way == "build", way switch
        {
            "reset" => () => collection.Reset([one, two, three]),
            "addition" => () => collection.Insert(1, two),
            _ => () => collection.AddRange([two, three])
        }, true, true);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProjectionOfADictionaryShowsNoFaultItHasYetToBeToldOf(bool observesElementsDirectly)
    {
        var one = new Part(1);
        var two = new Part(2);
        var three = new Part(3);
        var dictionary = new ObservableDictionary<int, Part> { [1] = one, [2] = two, [3] = three };
        var (observer, control) = LettingThrough.Create(observesElementsDirectly);
        using var source = new CollectionObserver(observer).ObserveReadOnlyDictionary(dictionary);
        var select = Over("select", source);
        control.Watches = argument => argument is KeyValuePair<int, Part> { Key: 1 };
        control.KeepsWaiting = true;
        var other = new Thread(() => one.IsFaulted = true) { IsBackground = true };
        string untold;
        try
        {
            other.Start();
            Assert.IsTrue(control.Waiting.Wait(TimeSpan.FromSeconds(10)), "the change of the element was never announced");
            two.IsFaulted = true;
            untold = $"{select}";
            dictionary.Remove(1);
        }
        finally
        {
            control.Told.Set();
        }
        Assert.IsTrue(other.Join(TimeSpan.FromSeconds(20)), "the other thread never ended");
        Assert.AreEqual("contents 3; faulted 2", $"{select}", "at rest the query shows the fault of a key which is gone");
        Assert.AreEqual("contents 1,3; faulted 2", untold, "the query showed a fault it had yet to be told of");
        select.Query.Dispose();
    }
}
