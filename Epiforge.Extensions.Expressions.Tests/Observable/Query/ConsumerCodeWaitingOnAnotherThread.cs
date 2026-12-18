namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Code of the consumer's which a query runs, as it follows its source or an element, starts a read of the query on another thread and waits for it: the read is answered, since nothing of the consumer's runs while the query is held against reads
/// </summary>
/// <remarks>
/// The code waits for the read only so long, so a read held against it ends the wait rather than the row
/// </remarks>
[TestClass]
public class ConsumerCodeWaitingOnAnotherThread
{
    static readonly TimeSpan patience = TimeSpan.FromSeconds(2);
    static readonly TimeSpan joining = TimeSpan.FromSeconds(30);

    /// <summary>
    /// What the next read of a rank, addition of a handler, comparison of keys or comparison of results among one row's elements does before it goes on, each done once
    /// </summary>
    public sealed class Hooks
    {
        Action? onAdd;
        Action? onCompare;
        Action? onEquals;
        Action? onRead;

        public void OnNextAdd(Action action) =>
            Volatile.Write(ref onAdd, action);

        public void OnNextCompare(Action action) =>
            Volatile.Write(ref onCompare, action);

        public void OnNextEquals(Action action) =>
            Volatile.Write(ref onEquals, action);

        public void OnNextRead(Action action) =>
            Volatile.Write(ref onRead, action);

        public void Added() =>
            Interlocked.Exchange(ref onAdd, null)?.Invoke();

        public void Compared() =>
            Interlocked.Exchange(ref onCompare, null)?.Invoke();

        public void Equated() =>
            Interlocked.Exchange(ref onEquals, null)?.Invoke();

        public void Read() =>
            Interlocked.Exchange(ref onRead, null)?.Invoke();
    }

    /// <summary>
    /// A key which compares by rank, telling its row's hooks first
    /// </summary>
    public sealed class Key(int rank, Hooks hooks) :
        IComparable
    {
        public int Rank { get; } = rank;

        public int CompareTo(object? obj)
        {
            hooks.Compared();
            return obj is Key other ? Rank.CompareTo(other.Rank) : 1;
        }
    }

    /// <summary>
    /// A result which is equal to another of the same rank, telling its row's hooks first
    /// </summary>
    public sealed class Result(int rank, Hooks hooks) :
        IEquatable<Result>
    {
        public int Rank { get; } = rank;

        public bool Equals(Result? other)
        {
            hooks.Equated();
            return other is not null && other.Rank == Rank;
        }

        public override bool Equals(object? obj) =>
            Equals(obj as Result);

        public override int GetHashCode() =>
            Rank;
    }

    public sealed class Waiting(int rank, Hooks hooks) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        public Key Key =>
            new(Rank, hooks);

        public int Rank
        {
            get
            {
                hooks.Read();
                return Volatile.Read(ref rank);
            }
            set
            {
                Volatile.Write(ref rank, value);
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Key)));
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Result)));
            }
        }

        public Result Result =>
            new(Rank, hooks);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                hooks.Added();
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                    handlers -= value;
            }
        }
    }

    static IDisposable Query(string kind, IObservableCollectionQuery<Waiting> sourceQuery) =>
        kind switch
        {
            "where" => (IDisposable)sourceQuery.ObserveWhere(waiting => waiting.Rank > 0),
            "select" => (IDisposable)sourceQuery.ObserveSelect(waiting => waiting.Rank),
            "select results" => (IDisposable)sourceQuery.ObserveSelect(waiting => waiting.Result),
            "order by" => (IDisposable)sourceQuery.ObserveOrderBy(waiting => (IComparable)waiting.Rank),
            _ => (IDisposable)sourceQuery.ObserveOrderBy(waiting => (IComparable)waiting.Key)
        };

    [TestMethod]
    [DataRow("where", "a getter at an arrival")]
    [DataRow("select", "a getter at an arrival")]
    [DataRow("order by", "a getter at an arrival")]
    [DataRow("where", "a getter at a change")]
    [DataRow("select", "a getter at a change")]
    [DataRow("order by", "a getter at a change")]
    [DataRow("where", "an accessor")]
    [DataRow("select", "an accessor")]
    [DataRow("order by", "an accessor")]
    [DataRow("where", "a handler")]
    [DataRow("select", "a handler")]
    [DataRow("order by", "a handler")]
    [DataRow("select results", "a comparison of results")]
    [DataRow("order by keys", "a comparison of keys at a placement")]
    [DataRow("order by keys", "a comparison of keys at a change")]
    public void CodeOfTheConsumersWaitingForAReadOfTheQueryOnAnotherThreadHasItAnswered(string kind, string code)
    {
        var hooks = new Hooks();
        var source = new ObservableRangeCollection<Waiting>([new Waiting(5, hooks), new Waiting(3, hooks)]);
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = Query(kind, sourceQuery);
        var tried = false;
        var answered = false;
        Thread? reader = null;
        void ReadFromAnotherThread()
        {
            if (tried)
                return;
            tried = true;
            using var done = new ManualResetEventSlim();
            reader = new Thread(() =>
            {
                _ = ((IEnumerable)query).Cast<object>().Count();
                done.Set();
            })
            { IsBackground = true };
            reader.Start();
            answered = done.Wait(patience);
        }
        try
        {
            switch (code)
            {
                case "a getter at an arrival":
                    hooks.OnNextRead(ReadFromAnotherThread);
                    source.Add(new Waiting(7, hooks));
                    break;
                case "a getter at a change":
                case "a comparison of results":
                case "a comparison of keys at a change":
                    if (code == "a getter at a change")
                        hooks.OnNextRead(ReadFromAnotherThread);
                    else if (code == "a comparison of results")
                        hooks.OnNextEquals(ReadFromAnotherThread);
                    else
                        hooks.OnNextCompare(ReadFromAnotherThread);
                    source[1].Rank = 9;
                    break;
                case "an accessor":
                    hooks.OnNextAdd(ReadFromAnotherThread);
                    source.Add(new Waiting(7, hooks));
                    break;
                case "a handler":
                    ((INotifyCollectionChanged)query).CollectionChanged += (_, _) => ReadFromAnotherThread();
                    source.Add(new Waiting(7, hooks));
                    break;
                default:
                    hooks.OnNextCompare(ReadFromAnotherThread);
                    source.Add(new Waiting(7, hooks));
                    break;
            }
            Assert.IsTrue(tried, $"{code} never ran, so this row does not try what it is for");
            Assert.IsTrue(answered, $"{code} waited for a read of the query on another thread, which was not answered while it waited");
        }
        finally
        {
            query.Dispose();
            sourceQuery.Dispose();
            reader?.Join(joining);
        }
    }

    static bool Names(Exception? fault, string message)
    {
        for (var current = fault; current is not null; current = current.InnerException)
            if (current.Message == message)
                return true;
        return false;
    }

    [TestMethod]
    [DataRow("built")]
    [DataRow("raised")]
    public void ARanksSearchAmongLevelKeysWaitingForAReadOfTheOrderingOnAnotherThreadHasItAnswered(string when)
    {
        var hooks = new Hooks();
        var ranked = new Waiting(5, hooks);
        var source = new ObservableRangeCollection<Waiting>([new Waiting(5, hooks), ranked, new Waiting(5, hooks), new Waiting(3, hooks)]);
        var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var ordering = sourceQuery.ObserveOrderBy(waiting => (IComparable)waiting.Key);
        IObservableScalarQuery<(int Ahead, int Tied)>? rank = null;
        var tried = false;
        var answered = false;
        Thread? reader = null;
        void ReadFromAnotherThread()
        {
            if (tried)
                return;
            tried = true;
            using var done = new ManualResetEventSlim();
            reader = new Thread(() =>
            {
                _ = ordering.Count();
                done.Set();
            })
            { IsBackground = true };
            reader.Start();
            answered = done.Wait(patience);
        }
        try
        {
            if (when == "built")
            {
                hooks.OnNextCompare(ReadFromAnotherThread);
                rank = sourceQuery.ObserveRank(ranked, waiting => (IComparable)waiting.Key, false);
            }
            else
            {
                rank = sourceQuery.ObserveRank(ranked, waiting => (IComparable)waiting.Key, false);
                hooks.OnNextCompare(ReadFromAnotherThread);
                source.RemoveAt(3);
            }
            Assert.IsTrue(tried, "the rank's search among level keys never compared, so this row does not try what it is for");
            Assert.IsTrue(answered, "a comparison of keys in a rank's search among level keys waited for a read of the ordering on another thread, which was not answered while it waited");
            Assert.AreEqual(when == "built" ? (1, 3) : (0, 3), rank.Evaluation.Result);
        }
        finally
        {
            rank?.Dispose();
            ordering.Dispose();
            sourceQuery.Dispose();
            reader?.Join(joining);
        }
    }

    [TestMethod]
    [DataRow("built")]
    [DataRow("raised")]
    public void ARanksSearchAmongLevelKeysWhoseComparisonThrowsFaultsTheRank(string when)
    {
        const string message = "the comparison of keys threw";
        var hooks = new Hooks();
        var ranked = new Waiting(5, hooks);
        var source = new ObservableRangeCollection<Waiting>([new Waiting(5, hooks), ranked, new Waiting(5, hooks), new Waiting(3, hooks)]);
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var ordering = sourceQuery.ObserveOrderBy(waiting => (IComparable)waiting.Key);
        IObservableScalarQuery<(int Ahead, int Tied)>? rank = null;
        var thrown = false;
        try
        {
            if (when == "built")
            {
                hooks.OnNextCompare(() =>
                {
                    thrown = true;
                    throw new InvalidOperationException(message);
                });
                rank = sourceQuery.ObserveRank(ranked, waiting => (IComparable)waiting.Key, false);
            }
            else
            {
                rank = sourceQuery.ObserveRank(ranked, waiting => (IComparable)waiting.Key, false);
                hooks.OnNextCompare(() =>
                {
                    thrown = true;
                    throw new InvalidOperationException(message);
                });
                source.RemoveAt(3);
            }
            Assert.IsTrue(thrown, "the rank's search among level keys never compared, so this row does not try what it is for");
            Assert.IsTrue(Names(rank.Evaluation.Fault, message), $"the rank's fault was {rank.Evaluation.Fault?.ToString() ?? "none"} where its comparison of keys threw");
            source.Add(new Waiting(1, hooks));
            Assert.IsNull(rank.Evaluation.Fault, "the rank still held the fault of a comparison once a later change compared without throwing");
        }
        finally
        {
            rank?.Dispose();
        }
    }
}
