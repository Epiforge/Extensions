namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element occurring more than once which refused a query's handler, listened to again as a later occurrence of it arrives, whose occurrences come to be observed apart in an order other than the one they arrived in, whether the query observes its elements itself or builds an observation of each
/// </summary>
[TestClass]
public class ElementsHeardAgain
{
    /// <summary>
    /// An element whose rank is read with its partner's where <see cref="Other"/> is not zero, which can refuse the next handlers added to it
    /// </summary>
    public sealed class Refusing(int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Action? onRankRead;
        int other;
        int rank = rank;
        int refusals;

        public int Other
        {
            get => other;
            set
            {
                other = value;
                Raise(nameof(Other));
            }
        }

        public int HandlerCount
        {
            get
            {
                lock (this)
                    return handlers?.GetInvocationList().Length ?? 0;
            }
        }

        /// <summary>
        /// Gets or sets where what the element throws as it refuses a handler is kept
        /// </summary>
        internal ThrownOnPurpose? OnPurpose { get; set; }

        public Refusing? Partner { get; init; }

        public int Rank
        {
            get
            {
                Interlocked.Exchange(ref onRankRead, null)?.Invoke();
                return rank;
            }
            set
            {
                rank = value;
                Raise(nameof(Rank));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (Volatile.Read(ref refusals) > 0 && Interlocked.Decrement(ref refusals) >= 0)
                {
                    var refusal = new RefusedException();
                    OnPurpose?.Keep(refusal, this);
                    throw refusal;
                }
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                    handlers -= value;
            }
        }

        void Raise(string propertyName) =>
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        public void OnNextRankRead(Action reading) =>
            Volatile.Write(ref onRankRead, reading);

        public void Refuse(int count) =>
            Volatile.Write(ref refusals, count);
    }

    public sealed class RefusedException :
        Exception
    {
    }

    public sealed class Row(Refusing element, int value)
    {
        public Refusing Element { get; } = element;

        public int Value { get; } = value;
    }

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static string Describe(object? item, Dictionary<Refusing, string> labels) =>
        item switch
        {
            Refusing element => labels[element],
            Row row => $"{labels[row.Element]}:{row.Value}",
            _ => $"{item}"
        };

    /// <summary>
    /// What a filter or a projection announces for a change of an element occurring more than once, after a history in which listening to it threw and its occurrences came to be observed apart: in the first, its first occurrence reaches beyond itself as it arrives unheard; in the second, it comes to reach beyond itself while its first occurrence is unheard and direct, and a second arrives and is heard; in the third, listening throws at the second arrival as well, the element is changed back, and a third arrives and is heard
    /// </summary>
    static string Retried(bool direct, bool select, int history)
    {
        var partner = new Refusing(5);
        var a = new Refusing(9) { Partner = partner };
        var m = new Refusing(5) { Partner = partner };
        var labels = new Dictionary<Refusing, string> { [a] = "a", [m] = "m" };
        var source = new ObservableRangeCollection<Refusing>(new[] { a });
        using var sourceQuery = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
        using var query = select ? (IDisposable)sourceQuery.ObserveSelect(element => new Row(element, element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank))) : sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > 6);
        ElementObservation.AssertObserves(query, direct);
        var log = new List<string>();
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]");
        void Arrive()
        {
            try
            {
                source.Add(m);
            }
            catch (RefusedException)
            {
                log.Add("refused");
            }
        }
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(m);
        using var reported = onPurpose.Expect();
        m.OnPurpose = onPurpose;
        m.Refuse(history == 3 ? 2 : 1);
        if (history == 1)
            m.Other = 1;
        Arrive();
        if (history != 1)
            m.Other = 1;
        Arrive();
        if (history == 3)
        {
            m.Other = 0;
            Arrive();
        }
        log.Add("then");
        m.Rank = history == 3 ? 10 : 0;
        log.Add(string.Join(",", ((IEnumerable)query).Cast<object?>().Select(item => Describe(item, labels))));
        return string.Join(" ", log);
    }

    static string After(string log) =>
        log[(log.IndexOf(" then ", StringComparison.Ordinal) + 1)..];

    /// <summary>
    /// A filter or a projection observing its elements itself announces a change of an element heard again in the order its occurrences arrived, as an observation of each would; the query which builds an observation of each is not asked, since it does not meet a refused handler at the same addition
    /// </summary>
    [TestMethod]
    [DataRow(false, 1, "then Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] a")]
    [DataRow(true, 1, "then Replace 1>1 [m:10]>[m:5] Replace 2>2 [m:10]>[m:5] a:9,m:5,m:5")]
    [DataRow(false, 2, "then Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] a")]
    [DataRow(true, 2, "then Replace 1>1 [m:10]>[m:5] Replace 2>2 [m:10]>[m:5] a:9,m:5,m:5")]
    [DataRow(false, 3, "then Add -1>1 []>[m] Add -1>2 []>[m] Add -1>3 []>[m] a,m,m,m")]
    [DataRow(true, 3, "then Replace 1>1 [m:5]>[m:10] Replace 2>2 [m:5]>[m:10] Replace 3>3 [m:5]>[m:10] a:9,m:10,m:10,m:10")]
    public void AChangeOfAnElementHeardAgainIsAnnouncedInTheOrderItsOccurrencesArrived(bool select, int history, string expected)
    {
        var log = Retried(true, select, history);
        Assert.AreEqual(expected, After(log), log);
    }

    /// <summary>
    /// What a filter or a projection announces for a change of an element occurring three times, after the third history, in which the third occurrence arrives, and listening to the element succeeds, from within a change of what the query shares: by a handler of that change's first announcement, or by a getter read as the first occurrence is evaluated for it
    /// </summary>
    static string RetriedWithinSharedChange(bool select, bool byGetter)
    {
        var shared = new Refusing(0);
        var partner = new Refusing(5);
        var a = new Refusing(9) { Partner = partner };
        var b = new Refusing(1) { Partner = partner };
        var m = new Refusing(5) { Partner = partner };
        var labels = new Dictionary<Refusing, string> { [a] = "a", [b] = "b", [m] = "m" };
        var source = new ObservableRangeCollection<Refusing>(new[] { a, b });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = select ? (IDisposable)sourceQuery.ObserveSelect(element => new Row(element, element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank ? 1 : 0)) : sourceQuery.ObserveWhere(element => element.Rank + (element.Other == 0 ? 0 : element.Partner!.Rank) > shared.Rank);
        ElementObservation.AssertObserves(query, true);
        var log = new List<string>();
        var done = true;
        ((INotifyCollectionChanged)query).CollectionChanged += (_, e) =>
        {
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]");
            if (!done)
            {
                done = true;
                Arrive();
                log.Add("handled");
            }
        };
        void Arrive()
        {
            try
            {
                source.Add(m);
            }
            catch (RefusedException)
            {
                log.Add("refused");
            }
        }
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(m);
        using var reported = onPurpose.Expect();
        m.OnPurpose = onPurpose;
        m.Refuse(2);
        Arrive();
        m.Other = 1;
        Arrive();
        m.Other = 0;
        if (byGetter)
            m.OnNextRankRead(() =>
            {
                Arrive();
                log.Add("read");
            });
        done = byGetter;
        shared.Rank = 1;
        log.Add("then");
        m.Rank = 0;
        log.Add(string.Join(",", ((IEnumerable)query).Cast<object?>().Select(item => Describe(item, labels))));
        return string.Join(" ", log);
    }

    /// <summary>
    /// A filter or a projection observing its elements itself, whose element is heard again from within a change of what it shares, announces a later change of the element in the order its occurrences arrived
    /// </summary>
    [TestMethod]
    [DataRow(false, false, "then Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] a")]
    [DataRow(false, true, "then Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] a")]
    [DataRow(true, false, "then Replace 2>2 [m:1]>[m:0] Replace 3>3 [m:1]>[m:0] Replace 4>4 [m:1]>[m:0] a:1,b:0,m:0,m:0,m:0")]
    [DataRow(true, true, "then Replace 2>2 [m:1]>[m:0] Replace 3>3 [m:1]>[m:0] Replace 4>4 [m:1]>[m:0] a:1,b:0,m:0,m:0,m:0")]
    public void AChangeOfAnElementHeardAgainWithinASharedChangeIsAnnouncedInTheOrderItsOccurrencesArrived(bool select, bool byGetter, string expected)
    {
        var log = RetriedWithinSharedChange(select, byGetter);
        Assert.AreEqual(expected, After(log), log);
    }

    /// <summary>
    /// What a filter announces as an element which refused its handler as it arrived is changed while unheard, arrives again ahead of its first occurrence and is heard, and is then changed out of the filter and back into it; or, in a batch, arrives twice, refusing its handler at the first occurrence and heard at the second; or, in a batch, arrives twice, refusing its handler at the first occurrence and heard at the second
    /// </summary>
    static string HeardAgainAhead(bool direct, bool batch)
    {
        var y = new Refusing(10);
        var m = new Refusing(4);
        var labels = new Dictionary<Refusing, string> { [y] = "y", [m] = "m" };
        var source = new ObservableRangeCollection<Refusing>(new[] { y });
        using var sourceQuery = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(element => element.Rank > 5);
        ElementObservation.AssertObserves(query, direct);
        var log = new List<string>();
        query.CollectionChanged += (_, e) =>
            log.Add($"{e.Action} {e.OldStartingIndex}>{e.NewStartingIndex} [{string.Join(",", (e.OldItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]>[{string.Join(",", (e.NewItems?.Cast<object?>() ?? []).Select(item => Describe(item, labels)))}]");
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(m);
        using var reported = onPurpose.Expect();
        m.OnPurpose = onPurpose;
        m.Refuse(1);
        try
        {
            if (batch)
            {
                m.Rank = 7;
                source.AddRange(new[] { m, m });
            }
            else
                source.Add(m);
        }
        catch (RefusedException)
        {
            log.Add("refused");
        }
        if (!batch)
        {
            m.Rank = 7;
            source.Insert(0, m);
        }
        log.Add("then");
        m.Rank = 2;
        m.Rank = 8;
        log.Add(string.Join(",", query.Select(item => Describe(item, labels))));
        return string.Join(" ", log);
    }

    /// <summary>
    /// A filter announces a change of an element which refused its handler and was heard again at a later arrival in the order the element's occurrences arrived, whether it observes its elements itself or builds an observation of each
    /// </summary>
    [TestMethod]
    [DataRow(false, false, "then Remove 2>-1 [m]>[] Remove 0>-1 [m]>[] Add -1>1 []>[m] Add -1>0 []>[m] m,y,m")]
    [DataRow(true, false, "then Remove 2>-1 [m]>[] Remove 0>-1 [m]>[] Add -1>1 []>[m] Add -1>0 []>[m] m,y,m")]
    [DataRow(false, true, "then Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] Add -1>1 []>[m] Add -1>2 []>[m] y,m,m")]
    [DataRow(true, true, "then Remove 1>-1 [m]>[] Remove 1>-1 [m]>[] Add -1>1 []>[m] Add -1>2 []>[m] y,m,m")]
    public void AChangeOfAnElementHeardAgainIsAnnouncedInTheOrderItsOccurrencesArrivedOnEitherPath(bool direct, bool batch, string expected)
    {
        var log = HeardAgainAhead(direct, batch);
        Assert.AreEqual(expected, After(log), log);
    }

    /// <summary>
    /// A filter, whether it observes its elements itself or builds an observation of each, disposed of by a handler of its announcement of an element which refused its handler as it first arrived and is heard again as it arrives again, on the thread of the change or on another while the handler waits, keeps no handler on the element
    /// </summary>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AFilterDisposedOfAsItAnnouncesAnElementHeardAgainKeepsNoHandlerOnIt(bool direct, bool onAnotherThread)
    {
        var m = new Refusing(7);
        var source = new ObservableRangeCollection<Refusing>();
        using var sourceQuery = ElementObservation.Observer(direct).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveWhere(element => element.Rank > 5);
        ElementObservation.AssertObserves(query, direct);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.EventAccessor);
        onPurpose.About(m);
        using var reported = onPurpose.Expect();
        m.OnPurpose = onPurpose;
        m.Refuse(1);
        var thrown = Caught(() => source.Add(m));
        onPurpose.AssertReported(reported, thrown, "the element's first arrival", 1);
        var disposed = false;
        query.CollectionChanged += (_, e) =>
        {
            if (disposed)
                return;
            disposed = true;
            if (onAnotherThread)
                Assert.IsTrue(Task.Run(query.Dispose).Wait(TimeSpan.FromSeconds(30)), "the other thread did not dispose of the filter");
            else
                query.Dispose();
        };
        source.Add(m);
        query.Dispose();
        Assert.IsTrue(disposed, "no handler disposed of the filter as it announced the element's arrival, so this row does not try what it is for");
        Assert.AreEqual(0, m.HandlerCount, "the filter kept a handler on the element once it was disposed of");
    }
}
