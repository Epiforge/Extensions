namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries which announce a source change in more than one part, which must go on to hold what their source does, and to announce the rest, though a handler throws as the first part is announced
/// </summary>
[TestClass]
public class HandlersWhichThrowDuringASourceChange
{
    static string[] Held(IEnumerable query, bool keyed)
    {
        var held = query.Cast<object>().Select(item => $"{item}");
        return keyed ? [.. held.OrderBy(item => item, StringComparer.Ordinal)] : [.. held];
    }

    [TestMethod]
    [DataRow("distinct")]
    [DataRow("individual changes")]
    [DataRow("slice")]
    [DataRow("to dictionary")]
    [DataRow("dictionary cast")]
    [DataRow("dictionary select")]
    [DataRow("dictionary where")]
    public void AQueryHoldsWhatItsSourceDoesThoughAHandlerThrowsAsTheFirstPartOfASourceChangeIsAnnounced(string kind)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var collectionObserver = ElementObservation.Observer(true);
        var list = new ObservableRangeCollection<int>(new[] { 1, 2, 3, 4 });
        var dictionary = new ObservableDictionary<int, int>(new Dictionary<int, int> { { 1, 10 }, { 2, 20 } });
        using var listQuery = collectionObserver.ObserveReadOnlyList(list);
        using var dictionaryQuery = collectionObserver.ObserveReadOnlyDictionary(dictionary);
        var keyed = kind is "to dictionary" or "dictionary cast" or "dictionary select" or "dictionary where";
        IEnumerable query = kind switch
        {
            "distinct" => listQuery.ObserveDistinct(EqualityComparer<int>.Default),
            "individual changes" => listQuery.ObserveIndividualChanges(),
            "slice" => listQuery.ObserveSlice(1..3),
            "to dictionary" => listQuery.ObserveToDictionary(element => element, element => element * 10),
            "dictionary cast" => dictionaryQuery.ObserveCast<object>(),
            "dictionary select" => dictionaryQuery.ObserveSelect((key, value) => key, (key, value) => value + 1, EqualityComparer<int>.Default),
            _ => dictionaryQuery.ObserveWhere((key, value) => value > 0)
        };
        using ((IDisposable)query)
        {
            string[] expected() =>
                kind switch
                {
                    "distinct" => [.. list.Distinct().Select(element => $"{element}")],
                    "individual changes" => [.. list.Select(element => $"{element}")],
                    "slice" => [.. list.Skip(1).Take(2).Select(element => $"{element}")],
                    "to dictionary" => [.. list.Select(element => $"{new KeyValuePair<int, int>(element, element * 10)}").OrderBy(item => item, StringComparer.Ordinal)],
                    "dictionary cast" => [.. dictionary.Select(pair => $"{new KeyValuePair<int, object>(pair.Key, pair.Value)}").OrderBy(item => item, StringComparer.Ordinal)],
                    "dictionary select" => [.. dictionary.Select(pair => $"{new KeyValuePair<int, int>(pair.Key, pair.Value + 1)}").OrderBy(item => item, StringComparer.Ordinal)],
                    _ => [.. dictionary.Select(pair => $"{pair}").OrderBy(item => item, StringComparer.Ordinal)]
                };
            var announcedInOrder = Held(query, false).ToList();
            var announcedByKey = new Dictionary<object, string>();
            foreach (var item in query)
                if (keyed)
                    announcedByKey[((dynamic)item!).Key] = $"{item}";
            var announcements = 0;
            void collectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
            {
                switch (e.Action)
                {
                    case NotifyCollectionChangedAction.Add:
                        announcedInOrder.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<object>().Select(item => $"{item}"));
                        break;
                    case NotifyCollectionChangedAction.Remove:
                        announcedInOrder.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                        break;
                    case NotifyCollectionChangedAction.Replace:
                        for (var i = 0; i < e.NewItems!.Count; ++i)
                            announcedInOrder[e.NewStartingIndex + i] = $"{e.NewItems[i]}";
                        break;
                    case NotifyCollectionChangedAction.Move:
                        announcedInOrder.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                        announcedInOrder.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<object>().Select(item => $"{item}"));
                        break;
                    default:
                        announcedInOrder.Clear();
                        announcedInOrder.AddRange(Held(query, false));
                        break;
                }
                if (++announcements == 1)
                    throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            }
            void dictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e)
            {
                if (e.Action == NotifyDictionaryChangedAction.Reset)
                {
                    announcedByKey.Clear();
                    foreach (var item in query)
                        announcedByKey[((dynamic)item!).Key] = $"{item}";
                }
                else
                {
                    if (e.OldItems is { } oldItems)
                        foreach (var pair in oldItems)
                            announcedByKey.Remove(pair.Key!);
                    if (e.NewItems is { } newItems)
                        foreach (var pair in newItems)
                            announcedByKey[pair.Key!] = $"[{pair.Key}, {pair.Value}]";
                }
                if (++announcements == 1)
                    throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            }
            if (keyed)
                ((INotifyDictionaryChanged)query).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>>(dictionaryChanged);
            else
                ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(collectionChanged);
            try
            {
                if (kind == "slice")
                    list.Insert(0, 0);
                else if (kind is "distinct" or "individual changes" or "to dictionary")
                    list.AddRange(new[] { 5, 6, 7 });
                else
                    dictionary.AddRange(new Dictionary<int, int> { { 3, 30 }, { 4, 40 }, { 5, 50 } });
            }
            catch (InvalidOperationException)
            {
            }
            if (keyed)
                ((INotifyDictionaryChanged)query).DictionaryChanged -= dictionaryChanged;
            else
                ((INotifyCollectionChanged)query).CollectionChanged -= collectionChanged;
            CollectionAssert.AreEqual(expected(), Held(query, keyed), "a query did not hold what its source does, a handler having thrown as the first part of a source change was announced");
            CollectionAssert.AreEqual(expected(), keyed ? [.. announcedByKey.Values.OrderBy(item => item, StringComparer.Ordinal)] : announcedInOrder.ToArray(), "what a query announced, taken in order, did not make what its source holds, a handler having thrown as the first part of a source change was announced");
            Assert.IsTrue(announcements > 1, $"the source change was announced in {announcements} part, so this row did not try what it is for");
        }
    }

    [TestMethod]
    public void AQueryBuiltOverAnotherHoldsWhatItsSourceDoesThoughAHandlerOfAQueryBuiltOverItBeforeThrows()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>(new[] { 1, 2 });
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var first = listQuery.ObserveSelect(element => element + 1);
        using var second = listQuery.ObserveSelect(element => element * 10);
        var announcedBySource = 0;
        listQuery.CollectionChanged += (sender, e) => ++announcedBySource;
        void throwing(object? sender, NotifyCollectionChangedEventArgs e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler of the first query's announcements threw"));
        first.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
        try
        {
            list.Add(3);
        }
        catch (InvalidOperationException)
        {
        }
        first.CollectionChanged -= throwing;
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, first.ToArray(), "the query whose handler threw did not hold what its source does");
        CollectionAssert.AreEqual(new[] { 10, 20, 30 }, second.ToArray(), "a query did not hold what its source does, a handler of a query built over that source before it having thrown");
        Assert.AreEqual(1, announcedBySource, "the source did not announce its own change to its own handlers, a handler of a query built over it having thrown");
    }

    [TestMethod]
    public void AQueryAnnouncesAChangeThoughAHandlerOfItsCountChangingThrows()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>(new[] { 1, 2 });
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var query = listQuery.ObserveSelect(element => element + 1);
        using var over = query.ObserveSelect(element => element * 10);
        var announced = query.ToList();
        query.CollectionChanged += (sender, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add)
                announced.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<int>());
        };
        void throwing(object? sender, PropertyChangingEventArgs e)
        {
            if (e.PropertyName == nameof(query.Count))
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's count changing threw"));
        }
        ((INotifyPropertyChanging)query).PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>(throwing);
        try
        {
            list.Add(3);
        }
        catch (InvalidOperationException)
        {
        }
        ((INotifyPropertyChanging)query).PropertyChanging -= throwing;
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, query.ToArray(), "the query did not hold what its source does");
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, announced, "the query did not announce a change, a handler of its count changing having thrown");
        CollectionAssert.AreEqual(new[] { 20, 30, 40 }, over.ToArray(), "a query built over another did not hold what it does, a handler of its count changing having thrown");
    }

    [TestMethod]
    public void AQueryBuiltOverAnotherAfterAHandlerWasAddedToItHoldsWhatItDoesThoughThatHandlerThrows()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>(new[] { 1, 2 });
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var query = listQuery.ObserveSelect(element => element + 1);
        void throwing(object? sender, NotifyCollectionChangedEventArgs e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
        query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
        using var count = query.ObserveCount();
        using var any = query.ObserveAny(element => element > 3);
        try
        {
            list.Add(3);
        }
        catch (InvalidOperationException)
        {
        }
        query.CollectionChanged -= throwing;
        Assert.AreEqual(3, count.Evaluation.Result, "a count built over a query did not hold what the query does, a handler added to the query before it having thrown");
        Assert.IsTrue(any.Evaluation.Result, "a query built over another did not hold what it does, a handler added to that other before it having thrown");
    }

    [TestMethod]
    public void ADictionaryQueryBuiltOverAnotherAfterAHandlerWasAddedToItHoldsWhatItDoesThoughThatHandlerThrows()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var dictionary = new ObservableDictionary<int, int>(new Dictionary<int, int> { { 1, 10 }, { 2, 20 } });
        using var dictionaryQuery = ElementObservation.Observer(true).ObserveReadOnlyDictionary(dictionary);
        using var query = dictionaryQuery.ObserveSelect((key, value) => key, (key, value) => value + 1, EqualityComparer<int>.Default);
        void throwing(object? sender, NotifyDictionaryChangedEventArgs<int, int> e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
        ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged += onPurpose.Handler<EventHandler<NotifyDictionaryChangedEventArgs<int, int>>>(throwing);
        using var over = query.ObserveWhere((key, value) => value > 0);
        try
        {
            dictionary.Add(3, 30);
        }
        catch (InvalidOperationException)
        {
        }
        ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged -= throwing;
        Assert.AreEqual(3, query.Count, "the query whose handler threw did not hold what its source does");
        Assert.AreEqual(3, over.Count, "a dictionary query built over another did not hold what it does, a handler added to that other before it having thrown");
    }

    /// <summary>
    /// What a handler of a query throws is reported, not thrown to whoever changed the source, so the source's own event goes on to whatever subscribed to it after the observer, another observer included, which is told of the change; the limit by which an event stopped at the first of its handlers which threw is lifted
    /// </summary>
    [TestMethod]
    public void AnObserverSubscribedToASourceAfterAnotherIsNotToldOfAChangeAHandlerOfTheFirstThrewIn()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>(new[] { 1, 2 });
        using var firstQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var first = firstQuery.ObserveSelect(element => element + 1);
        using var beside = firstQuery.ObserveSelect(element => element * 10);
        using var secondQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var second = secondQuery.ObserveSelect(element => element + 1);
        void throwing(object? sender, NotifyCollectionChangedEventArgs e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler of the first observer's query threw"));
        first.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
        Exception? thrown = null;
        try
        {
            list.Add(3);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }
        first.CollectionChanged -= throwing;
        onPurpose.AssertReported(reported, thrown, "the change", 1);
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, first.ToArray(), "the query whose handler threw did not hold what its source does");
        CollectionAssert.AreEqual(new[] { 10, 20, 30 }, beside.ToArray(), "a query of the same observer did not hold what its source does, a handler of another of its queries having thrown");
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, second.ToArray(), "an observer subscribed to the source after the one whose handler threw was not told of the change");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryTakesAChangeOfAnElementBackToWhatItWasThoughAHandlerThrewAsTheChangeBeforeItWasAnnounced(string kind, bool observesElementsDirectly)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var element = new WatchedMember("element", 2);
        var other = new WatchedMember("other", 4);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank % 2 == 0),
            "select" => sourceQuery.ObserveSelect(member => member.Rank),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)member.Rank)
        };
        using ((IDisposable)query)
        {
            var announcements = 0;
            void throwing(object? sender, NotifyCollectionChangedEventArgs e)
            {
                if (++announcements == 1)
                    throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            }
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
            try
            {
                element.Rank = 7;
            }
            catch (InvalidOperationException)
            {
            }
            element.Rank = 2;
            ((INotifyCollectionChanged)query).CollectionChanged -= throwing;
            var held = string.Join(", ", query.Cast<object>().Select(item => item is WatchedMember member ? member.Name : $"{item}"));
            var expected = kind switch
            {
                "where" => "element, other",
                "select" => "2, 4",
                _ => "element, other"
            };
            Assert.AreEqual(expected, held, "a query did not take a change of an element back to what it had been, a handler having thrown as the change before it was announced");
        }
    }

    [TestMethod]
    public void AnObservationAnnouncesAChangeBackToWhatItWasThoughAHandlerThrewAsTheChangeBeforeItWasAnnounced()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var element = new WatchedMember("element", 2);
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var observation = observer.Observe(member => member.Rank, element);
        var announced = new List<int>();
        var calls = 0;
        observation.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((sender, e) =>
        {
            if (e.PropertyName != nameof(observation.Evaluation))
                return;
            announced.Add(observation.Evaluation.Result);
            if (++calls == 1)
                throw onPurpose.Keep(new InvalidOperationException("a handler of the observation's announcements threw"));
        });
        try
        {
            element.Rank = 7;
        }
        catch (InvalidOperationException)
        {
        }
        element.Rank = 2;
        CollectionAssert.AreEqual(new[] { 7, 2 }, announced, "an observation did not announce a change back to what it had held, a handler having thrown as the change before it was announced");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryTakesAChangeAnotherThreadMakesOfAnElementWhileAHandlerOfTheChangeBeforeItIsAboutToThrow(string kind, bool observesElementsDirectly)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var element = new WatchedMember("element", 978);
        var other = new WatchedMember("other", 700);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { element, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank % 2 == 0),
            "select" => sourceQuery.ObserveSelect(member => member.Rank),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)member.Rank)
        };
        using ((IDisposable)query)
        {
            var gate = 0;
            var returned = false;
            Task? changingBack = null;
            void throwing(object? sender, NotifyCollectionChangedEventArgs e)
            {
                if (Interlocked.Exchange(ref gate, 1) != 0)
                    return;
                changingBack = Task.Run(() => element.Rank = 978);
                try
                {
                    returned = changingBack.Wait(TimeSpan.FromSeconds(2));
                }
                catch (AggregateException)
                {
                    returned = true;
                }
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            }
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
            try
            {
                element.Rank = 605;
            }
            catch (InvalidOperationException)
            {
            }
            Assert.IsNotNull(changingBack, "the handler was never called, so this row did not try what it is for");
            try
            {
                Assert.IsTrue(changingBack.Wait(TimeSpan.FromSeconds(10)), "the change another thread made never finished");
            }
            catch (AggregateException)
            {
            }
            ((INotifyCollectionChanged)query).CollectionChanged -= throwing;
            var held = string.Join(", ", query.Cast<object>().Select(item => item is WatchedMember member ? member.Name : $"{item}"));
            var expected = kind switch
            {
                "where" => "element, other",
                "select" => "978, 700",
                _ => "other, element"
            };
            Assert.AreEqual(expected, held, $"a query did not take a change another thread made of an element while a handler of the change before it was about to throw (the other thread's change had {(returned ? "returned" : "not returned")} when the handler threw)");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObservationHoldsAChangeAHandlerOfItsChangingMadeBeforeThrowing(bool isThreadSafe)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var element = new WatchedMember("element", 1);
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { IsThreadSafe = isThreadSafe });
        using var observation = observer.Observe(member => member.Rank, element);
        var changed = 0;
        void changing(object? sender, PropertyChangingEventArgs e)
        {
            if (e.PropertyName != nameof(observation.Evaluation) || Interlocked.Exchange(ref changed, 1) != 0)
                return;
            element.Rank = 3;
            throw onPurpose.Keep(new InvalidOperationException("a handler of the observation's changing threw"));
        }
        ((INotifyPropertyChanging)observation).PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>(changing);
        try
        {
            element.Rank = 2;
        }
        catch (InvalidOperationException)
        {
        }
        ((INotifyPropertyChanging)observation).PropertyChanging -= changing;
        Assert.AreEqual(1, changed, "the handler was never called, so this row did not try what it is for");
        Assert.AreEqual(3, observation.Evaluation.Result, "an observation did not hold a change a handler of its changing made before throwing");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHandlerOfAnObservationsChangeIsToldThoughAHandlerOfItsChangingThrows(bool isThreadSafe)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var element = new WatchedMember("element", 1);
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { IsThreadSafe = isThreadSafe });
        using var observation = observer.Observe(member => member.Rank, element);
        var told = new List<int>();
        observation.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(observation.Evaluation))
                told.Add(observation.Evaluation.Result);
        };
        void changing(object? sender, PropertyChangingEventArgs e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler of the observation's changing threw"));
        ((INotifyPropertyChanging)observation).PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>(changing);
        try
        {
            element.Rank = 2;
        }
        catch (InvalidOperationException)
        {
        }
        ((INotifyPropertyChanging)observation).PropertyChanging -= changing;
        Assert.AreEqual(2, observation.Evaluation.Result, "an observation did not hold what its member held, a handler of its changing having thrown");
        CollectionAssert.AreEqual(new[] { 2 }, told, "a handler of an observation's change was not told of it, a handler of its changing having thrown");
        element.Rank = 5;
        Assert.AreEqual(5, observation.Evaluation.Result, "an observation did not take a later change, a handler of its changing having thrown at an earlier one");
        CollectionAssert.AreEqual(new[] { 2, 5 }, told, "a handler of an observation's change was not told of a later change, a handler of its changing having thrown at an earlier one");
    }

    [TestMethod]
    public void WhatFollowsAScalarQueryIsToldThoughAHandlerOfItsChangingThrows()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>(new[] { 1, 2 });
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var count = listQuery.ObserveCount();
        using var transform = count.ObserveTransform(counted => counted * 10);
        var told = new List<int>();
        count.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(count.Evaluation))
                told.Add(count.Evaluation.Result);
        };
        void changing(object? sender, PropertyChangingEventArgs e) =>
            throw onPurpose.Keep(new InvalidOperationException("a handler of the scalar query's changing threw"));
        count.PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>(changing);
        try
        {
            list.Add(3);
        }
        catch (InvalidOperationException)
        {
        }
        count.PropertyChanging -= changing;
        Assert.AreEqual(3, count.Evaluation.Result, "a scalar query did not hold what its source does, a handler of its changing having thrown");
        Assert.AreEqual(30, transform.Evaluation.Result, "a query built over a scalar query did not hold what it does, a handler of the scalar query's changing having thrown");
        CollectionAssert.AreEqual(new[] { 3 }, told, "a handler of a scalar query's change was not told of it, a handler of its changing having thrown");
    }

    [TestMethod]
    public void WhatAHandlerOfAScalarQuerysChangingThrowsIsThrownForThatChangeThoughTheValueCameOutTheSame()
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var list = new ObservableRangeCollection<int>(new[] { 1 });
        using var listQuery = ElementObservation.Observer(true).ObserveReadOnlyList(list);
        using var count = listQuery.ObserveCount();
        using var parity = count.ObserveTransform(counted => counted % 2);
        var throwing = true;
        void changing(object? sender, PropertyChangingEventArgs e)
        {
            if (throwing)
                throw onPurpose.Keep(new InvalidOperationException("a handler of the scalar query's changing threw"));
        }
        parity.PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>(changing);
        Exception? first = null;
        try
        {
            list.AddRange(new[] { 2, 3 });
        }
        catch (InvalidOperationException ex)
        {
            first = ex;
        }
        throwing = false;
        Exception? later = null;
        try
        {
            list.Add(4);
        }
        catch (Exception ex)
        {
            later = ex;
        }
        parity.PropertyChanging -= changing;
        onPurpose.AssertReported(reported, first, "the change", 1);
        Assert.IsNull(later, "what a handler of a scalar query's changing threw at an earlier change was thrown at a later one");
        Assert.AreEqual(0, parity.Evaluation.Result, "a scalar query did not hold what its source does");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObservationHoldsWhatItsMemberHoldsThoughAHandlerOfItsChangingMovesItAwayAndBack(bool throws)
    {
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var shared = new object();
        var element = new Pointing { Target = shared };
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { IsThreadSafe = false });
        using var observation = observer.Observe(pointing => pointing.Target, element);
        var moved = 0;
        void changing(object? sender, PropertyChangingEventArgs e)
        {
            if (e.PropertyName != nameof(observation.Evaluation) || Interlocked.Exchange(ref moved, 1) != 0)
                return;
            element.Target = new object();
            element.Target = shared;
            if (throws)
                throw onPurpose.Keep(new InvalidOperationException("a handler of the observation's changing threw"));
        }
        ((INotifyPropertyChanging)observation).PropertyChanging += onPurpose.Handler<PropertyChangingEventHandler>(changing);
        try
        {
            element.Target = new object();
        }
        catch (InvalidOperationException)
        {
        }
        ((INotifyPropertyChanging)observation).PropertyChanging -= changing;
        Assert.AreEqual(1, moved, "the handler was never called, so this row did not try what it is for");
        Assert.AreSame(element.Target, observation.Evaluation.Result, "an observation did not hold what its member held, a handler of its changing having moved it away and back to the same object");
    }

    public sealed class Pointing :
        INotifyPropertyChanged
    {
        object? target;

        public object? Target
        {
            get => target;
            set
            {
                target = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Target)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    public void AnObservationWhoseResultIsNotEqualToItselfAnnouncesAChangeOnce()
    {
        var element = new Measuring { Reading = new Reading(double.NaN) };
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { IsThreadSafe = false });
        using var observation = observer.Observe(measuring => measuring.Reading, element);
        var told = 0;
        void changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(observation.Evaluation))
                ++told;
        }
        observation.PropertyChanged += changed;
        Reading.Compared = 0;
        element.Reading = new Reading(double.NaN);
        observation.PropertyChanged -= changed;
        Assert.AreEqual(1, told, "an observation whose result is not equal to itself did not announce a change once");
    }

    public readonly struct Reading(double value) :
        IEquatable<Reading>
    {
        public static int Compared;

        public double Value { get; } = value;

        public bool Equals(Reading other)
        {
            if (++Compared > 1000)
                throw new InvalidOperationException("the announcer compared without end");
            return Value == other.Value;
        }

        public override bool Equals(object? obj) =>
            obj is Reading other && Equals(other);

        public override int GetHashCode() =>
            0;
    }

    public sealed class Measuring :
        INotifyPropertyChanged
    {
        Reading reading;

        public Reading Reading
        {
            get => reading;
            set
            {
                reading = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Reading)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
