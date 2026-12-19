namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The play an oracle's objects belong to on the thread playing it: what is told of each change after it is made and before it is announced, whether the model is the one reading, and whether a disposed lease was read
/// </summary>
sealed class OracleWorld
{
    [ThreadStatic]
    static OracleWorld? current;

    [ThreadStatic]
    static bool modelReading;

    int readAfterDisposal;

    /// <summary>
    /// Told of each change of an object of the play's after it is made and before it is announced, with the object and the member, or <see cref="OracleReads.Contents"/> and the announcement for a collection's contents
    /// </summary>
    public Action<object, string, NotifyCollectionChangedEventArgs?>? Changing { get; set; }

    public static OracleWorld? Current
    {
        get => current;
        set => current = value;
    }

    public static bool IsModelReading
    {
        get => modelReading;
        set => modelReading = value;
    }

    public bool ReadAfterDisposal =>
        Volatile.Read(ref readAfterDisposal) != 0;

    public static void Changed(object target, string member, NotifyCollectionChangedEventArgs? e = null)
    {
        if (!modelReading)
            current?.Changing?.Invoke(target, member, e);
    }

    public void NoteReadAfterDisposal() =>
        Volatile.Write(ref readAfterDisposal, 1);
}

/// <summary>
/// An object which tells its play of a change after making it and before announcing it, and which can refuse a handler being added
/// </summary>
public abstract class OracleNotifier :
    INotifyPropertyChanged
{
    readonly object gate = new();
    int handlerCount;
    PropertyChangedEventHandler? handlers;

    /// <summary>
    /// How many handlers have been added and not removed
    /// </summary>
    public int Handlers =>
        Volatile.Read(ref handlerCount);

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
            Adding();
            lock (gate)
            {
                handlers += value;
                ++handlerCount;
            }
        }
        remove
        {
            lock (gate)
            {
                handlers -= value;
                --handlerCount;
            }
        }
    }

    private protected virtual void Adding()
    {
    }

    /// <summary>
    /// What handlers are raised with as the sender
    /// </summary>
    private protected virtual object Sender =>
        this;

    private protected void Notify(string member)
    {
        OracleWorld.Changed(this, member);
        handlers?.Invoke(Sender, new PropertyChangedEventArgs(member));
    }

    /// <summary>
    /// Tells the play of a change of each of the members given, and announces it once with the name given, which may be empty or null, meaning every member
    /// </summary>
    private protected void NotifyUnnamed(string? name, params string[] members)
    {
        foreach (var member in members)
            OracleWorld.Changed(this, member);
        handlers?.Invoke(Sender, new PropertyChangedEventArgs(name));
    }

    private protected void Set<TValue>(ref TValue field, TValue value, [CallerMemberName] string member = "")
    {
        if (EqualityComparer<TValue>.Default.Equals(field, value))
            return;
        field = value;
        Notify(member);
    }
}

/// <summary>
/// A target an element links to, or one of an element's collection: an announced rank and a field
/// </summary>
public sealed class OracleTarget(string name, int rank) :
    OracleNotifier
{
    int rank = rank;

    public string Name { get; } = name;

    public int Rank
    {
        get => rank;
        set => Set(ref rank, value);
    }

    public int Weight;

    public override string ToString() =>
        Name;
}

/// <summary>
/// A value type whose members are read through it: an announced <see cref="X"/> and an ignored <see cref="Y"/>
/// </summary>
public readonly record struct OracleSpot(int X, int Y);

/// <summary>
/// What a <see cref="OracleGauge"/> reads and announces through
/// </summary>
public sealed class OracleGaugeCore :
    OracleNotifier
{
    int p;

    public int P
    {
        get => p;
        set => Set(ref p, value);
    }

    private protected override object Sender =>
        new OracleGauge(this);
}

/// <summary>
/// A value type which announces: copies of it share one core, which raises their handlers with the gauge as the sender
/// </summary>
public readonly struct OracleGauge(OracleGaugeCore core) :
    INotifyPropertyChanged,
    IEquatable<OracleGauge>
{
    public OracleGaugeCore Core { get; } = core;

    public int P =>
        Core.P;

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add => Core.PropertyChanged += value;
        remove => Core.PropertyChanged -= value;
    }

    public bool Equals(OracleGauge other) =>
        ReferenceEquals(Core, other.Core);

    public override bool Equals(object? obj) =>
        obj is OracleGauge other && Equals(other);

    public override int GetHashCode() =>
        RuntimeHelpers.GetHashCode(Core);
}

/// <summary>
/// A collection which tells its play of a change of its contents before announcing it, at the first of the notifications it raises for the change, which is a property's where its count or indexer changes; it refuses a change made while it announces to more than one handler, as <see cref="ObservableCollection{T}"/> does, unless made unguarded, when it raises its handlers itself and refuses nothing; made index-less, it announces each addition and removal with no index, as the event's constructors taking none make it, while telling its play the change with its index
/// </summary>
public class OracleCollection<T> :
    ObservableRangeCollection<T>
{
    readonly object gate = new();
    NotifyCollectionChangedEventHandler? unguardedHandlers;
    bool told;

    public OracleCollection()
    {
    }

    public OracleCollection(IEnumerable<T> items, bool unguarded = false, bool indexless = false, bool indexlessReplacements = false, bool indexlessMoves = false) :
        base(items)
    {
        Unguarded = unguarded;
        Indexless = indexless;
        IndexlessReplacements = indexlessReplacements;
        IndexlessMoves = indexlessMoves;
    }

    public bool Indexless { get; }

    /// <summary>
    /// Whether the collection announces its replacements, and only those, with no index
    /// </summary>
    public bool IndexlessReplacements { get; }

    public bool IndexlessMoves { get; }

    public bool Unguarded { get; }

    public override event NotifyCollectionChangedEventHandler? CollectionChanged
    {
        add
        {
            if (!Unguarded)
            {
                base.CollectionChanged += value;
                return;
            }
            lock (gate)
                unguardedHandlers += value;
        }
        remove
        {
            if (!Unguarded)
            {
                base.CollectionChanged -= value;
                return;
            }
            lock (gate)
                unguardedHandlers -= value;
        }
    }

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        told = false;
        OracleWorld.Changed(this, OracleReads.Contents, e);
        if (Indexless && e.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove)
            e = new NotifyCollectionChangedEventArgs(e.Action, e.Action == NotifyCollectionChangedAction.Add ? e.NewItems : e.OldItems);
        else if ((Indexless || IndexlessReplacements) && e.Action is NotifyCollectionChangedAction.Replace)
            e = new NotifyCollectionChangedEventArgs(e.Action, e.NewItems!, e.OldItems!);
        else if (IndexlessMoves && e.Action is NotifyCollectionChangedAction.Move)
            e = new NotifyCollectionChangedEventArgs(e.Action, e.NewItems!, e.NewStartingIndex, -1);
        if (Unguarded)
            unguardedHandlers?.Invoke(this, e);
        else
            base.OnCollectionChanged(e);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (!told && e.PropertyName is "Count" or OracleReads.Indexer)
        {
            told = true;
            OracleWorld.Changed(this, OracleReads.Contents);
        }
        base.OnPropertyChanged(e);
    }
}

/// <summary>
/// A disposable made value with value equality, recording its disposal and any read of it after its disposal by anything but the model
/// </summary>
public sealed class OracleLease :
    IDisposable,
    IEquatable<OracleLease>
{
    public OracleLease(int value) =>
        this.value = value;

    int disposed;
    readonly int value;

    public bool IsDisposed =>
        Volatile.Read(ref disposed) != 0;

    public int Value
    {
        get
        {
            if (IsDisposed && !OracleWorld.IsModelReading)
                OracleWorld.Current?.NoteReadAfterDisposal();
            return value;
        }
    }

    public void Dispose() =>
        Volatile.Write(ref disposed, 1);

    public bool Equals(OracleLease? other) =>
        other is not null && other.value == value;

    public override bool Equals(object? obj) =>
        Equals(obj as OracleLease);

    public override int GetHashCode() =>
        value;

    public static OracleLease Make(int value) =>
        new(value);

    public override string ToString() =>
        $"lease {value}";

    public static OracleLease operator +(OracleLease lease, int addend) =>
        new(lease.Value + addend);
}

/// <summary>
/// The element of most plans: announced members, two links, a field, an ignored member, a collection of targets, a value-type target, a notifying value type, made values from a property and an indexer, and a rank whose next read can do something once
/// </summary>
public class OracleItem(string name) :
    OracleNotifier
{
    OracleGauge gauge = new(new OracleGaugeCore());
    OracleCollection<OracleTarget> items = [];
    int? maybe;
    OracleTarget? mentor;
    Action? onRankRead;
    int quiet;
    int rank;
    int score;
    OracleSpot spot;
    string tag = "";
    OracleTarget? team;
    bool use;

    public OracleGauge Gauge
    {
        get => gauge;
        set => Set(ref gauge, value);
    }

    public OracleCollection<OracleTarget> Items
    {
        get => items;
        set => Set(ref items, value);
    }

    public OracleLease this[int addend] =>
        new(score + addend);

    public OracleLease Leased =>
        new(score);

    public int? Maybe
    {
        get => maybe;
        set => Set(ref maybe, value);
    }

    public OracleTarget? Mentor
    {
        get => mentor;
        set => Set(ref mentor, value);
    }

    public string Name { get; } = name;

    public int Quiet
    {
        get => quiet;
        set => Set(ref quiet, value);
    }

    public int Rank
    {
        get
        {
            var value = rank;
            if (!OracleWorld.IsModelReading && Interlocked.Exchange(ref onRankRead, null) is { } reading)
                reading();
            return value;
        }
        set => Set(ref rank, value);
    }

    public int Score
    {
        get => score;
        set
        {
            if (score == value)
                return;
            score = value;
            Notify(nameof(Score));
            Notify(nameof(Leased));
            Notify(OracleReads.Indexer);
        }
    }

    /// <summary>
    /// Sets <see cref="Score"/>, announcing the change once with the name given, which may be empty or null, meaning every member
    /// </summary>
    public void SetScoreUnnamed(int value, string? name)
    {
        if (score == value)
            return;
        score = value;
        NotifyUnnamed(name, nameof(Score), nameof(Leased), OracleReads.Indexer);
    }

    public OracleSpot Spot
    {
        get => spot;
        set => Set(ref spot, value);
    }

    public string Tag
    {
        get => tag;
        set => Set(ref tag, value);
    }

    public OracleTarget? Team
    {
        get => team;
        set => Set(ref team, value);
    }

    public bool Use
    {
        get => use;
        set => Set(ref use, value);
    }

    public int Weight;

    /// <summary>
    /// Has the next read of <see cref="Rank"/> by anything but the model do the specified thing before yielding the rank it read
    /// </summary>
    public void OnNextRankRead(Action? reading) =>
        Volatile.Write(ref onRankRead, reading);

    public override string ToString() =>
        Name;
}

/// <summary>
/// An element whose handlers are refused when added on the calls chosen, counted from one
/// </summary>
public sealed class OracleRefusing(string name, params int[] refused) :
    OracleItem(name)
{
    int adds;
    readonly List<InvalidOperationException> refusals = [];

    /// <summary>
    /// Gets how many times the element was asked to take a handler
    /// </summary>
    public int Asked =>
        Volatile.Read(ref adds);

    /// <summary>
    /// Gets what the element threw each time it refused a handler, in order
    /// </summary>
    public IReadOnlyList<InvalidOperationException> Refusals
    {
        get
        {
            lock (refusals)
                return [.. refusals];
        }
    }

    /// <summary>
    /// Whether the element refused the handler it was asked to take on a call
    /// </summary>
    public bool RefusedOn(int call) =>
        call <= Asked && Array.IndexOf(refused, call) >= 0;

    private protected override void Adding()
    {
        if (OracleWorld.IsModelReading)
            return;
        var call = Interlocked.Increment(ref adds);
        if (Array.IndexOf(refused, call) >= 0)
        {
            var refusal = new InvalidOperationException($"{Name} refuses handler {call}");
            lock (refusals)
                refusals.Add(refusal);
            throw refusal;
        }
    }
}

/// <summary>
/// An element equal to any other of the same identity, whatever else it holds
/// </summary>
public sealed class OracleValued(string name, int id) :
    OracleItem(name)
{
    public int Id { get; } = id;

    public override bool Equals(object? obj) =>
        obj is OracleValued other && other.Id == Id;

    public override int GetHashCode() =>
        Id;
}

/// <summary>
/// An element which is itself a collection its lambdas watch, with an announced rank
/// </summary>
public sealed class OracleBag(string name) :
    OracleCollection<int>
{
    int rank;

    public string Name { get; } = name;

    public int Rank
    {
        get => rank;
        set
        {
            if (rank == value)
                return;
            rank = value;
            OracleWorld.Changed(this, nameof(Rank));
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Rank)));
        }
    }

    public override string ToString() =>
        Name;
}

/// <summary>
/// What a plan's lambdas capture: a value nothing announces, and two announcing references
/// </summary>
public sealed class OracleHolder :
    OracleNotifier
{
    OracleItem? pivot;
    OracleTarget? shared;

    public OracleItem? Pivot
    {
        get => pivot;
        set => Set(ref pivot, value);
    }

    public OracleTarget? Shared
    {
        get => shared;
        set => Set(ref shared, value);
    }

    public int Threshold;
}

/// <summary>
/// What a plan of base pins reads its values nothing announces through: a value, two targets whose announced ranks are read through them, and a key of a type the runtime does not compare
/// </summary>
public sealed class OraclePinHolder
{
    public OraclePinKey Key;

    public OracleTarget? TargetA;

    public OracleTarget? TargetB;

    public int Threshold;
}

/// <summary>
/// A key of a type the runtime does not compare, whose equality counts the calls made on its thread while a listener decides
/// </summary>
public readonly struct OraclePinKey(int value) :
    IEquatable<OraclePinKey>
{
    [ThreadStatic]
    static int calledWhileDeciding;

    [ThreadStatic]
    static bool deciding;

    public static int CalledWhileDeciding
    {
        get => calledWhileDeciding;
        set => calledWhileDeciding = value;
    }

    public static bool Deciding
    {
        get => deciding;
        set => deciding = value;
    }

    public int Value { get; } = value;

    public bool Equals(OraclePinKey other)
    {
        if (deciding)
            ++calledWhileDeciding;
        return Value == other.Value;
    }

    public override bool Equals(object? obj) =>
        obj is OraclePinKey other && Equals(other);

    public override int GetHashCode() =>
        Value;

    public override string ToString() =>
        $"key {Value}";
}

/// <summary>
/// What a plan's lambdas capture which announces nothing at all: a value
/// </summary>
public sealed class OraclePlainHolder
{
    public int Threshold;
}

/// <summary>
/// Statics nothing announces, one for each thread so that plays on different threads do not share them: a field, and a property which can throw
/// </summary>
public static class OracleStatics
{
    [ThreadStatic]
    public static int Threshold;

    [ThreadStatic]
    static int limit;

    [ThreadStatic]
    static bool limitThrows;

    public static int Limit =>
        limitThrows ? throw new InvalidOperationException("the limit cannot be read") : limit;

    public static void SetLimit(int value, bool throws)
    {
        limit = value;
        limitThrows = throws;
    }
}

/// <summary>
/// A projection's result which names the element it was made for
/// </summary>
public sealed record OracleIdentified<TValue>(object Source, TValue Value)
{
    public static OracleIdentified<TValue> Of(object source, TValue value) =>
        new(source, value);

    public override string ToString() =>
        $"{Source}:{Value}";
}

/// <summary>
/// A value built by member initialization, read back through a property
/// </summary>
public sealed class OracleBox
{
    public int V { get; init; }
}
