namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Observes collections
/// </summary>
public sealed class CollectionObserver :
    ICollectionObserver
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionObserver"/> class
    /// </summary>
    public CollectionObserver() :
        this(new ExpressionObserverOptions())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionObserver"/> class with options
    /// </summary>
    /// <param name="options">The options, which are copied</param>
    public CollectionObserver(ExpressionObserverOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Hearings = new(this);
        Options = new(options);
        Twins = new(Options.UseObservationAcceleration);
        Plans = new(Options, this);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CollectionObserver"/> class with the options of an observer of expressions
    /// </summary>
    /// <param name="expressionObserver">The observer of expressions, which must be an <see cref="Observable.ExpressionObserver"/>, since the options of any other aren't known</param>
    public CollectionObserver(IExpressionObserver expressionObserver) :
        this(OptionsOf(expressionObserver)) =>
        this.expressionObserver = expressionObserver;

    /// <summary>
    /// The copies which hear of changes later, and may still show what a lambda made and no longer needs, by their number
    /// </summary>
    readonly SortedSet<(int Number, ICopy? Copy)> copies = new(Comparer<(int Number, ICopy? Copy)>.Create(static (one, other) => one.Number.CompareTo(other.Number)));

    int copiesLeft;
    int copiesMade;
    IExpressionObserver? expressionObserver;
    int queriesHeld;

    readonly Dictionary<object, object> sources = new(ReferenceEqualityComparer.Instance);

    /// <inheritdoc/>
    public event EventHandler<ObserverUnhandledExceptionEventArgs>? UnhandledException;

    /// <inheritdoc/>
    public IExpressionObserver ExpressionObserver =>
        LazyInitializer.EnsureInitialized(ref expressionObserver, () => new ExpressionObserver(Options));

    /// <summary>
    /// That of all which isn't changed where a consumer wants it to be
    /// </summary>
    internal Gate Gate { get; } = new();

    internal Hearings Hearings { get; }

    /// <summary>
    /// The observers of which a query was ever read here, each of which hears of a change by a way of its own
    /// </summary>
    internal ImmutableArray<WeakReference<CollectionObserver>> OthersRead { get; private set; } = [];

    internal void NoteReading(CollectionObserver other)
    {
        if (other == this || IsRead(other))
            return;
        lock (Hearings)
            if (!IsRead(other))
                OthersRead = [.. OthersRead.Where(static one => one.TryGetTarget(out _)), new(other)];
    }

    bool IsRead(CollectionObserver other)
    {
        foreach (var one in OthersRead)
            if (one.TryGetTarget(out var known) && known == other)
                return true;
        return false;
    }

    internal ExpressionObserverOptions Options { get; }

    internal Plans Plans { get; }

    /// <summary>
    /// The queries which may stand for equal ones
    /// </summary>
    internal Twins Twins { get; }

    /// <inheritdoc/>
    public int QueriesHeld =>
        Volatile.Read(ref queriesHeld);

    internal void Add(ICopy copy)
    {
        lock (copies)
            copies.Add((copy.Number, copy));
    }

    /// <summary>
    /// Counts what consumers hold, on whichever threads they take it and let go of it
    /// </summary>
    internal void CountHeld(int more) =>
        Interlocked.Add(ref queriesHeld, more);

    /// <summary>
    /// Yields a sequence as a list if it announces its changes
    /// </summary>
    internal static IReadOnlyList<TElement>? Announcing<TElement>(IEnumerable<TElement> sequence) =>
        sequence is INotifyCollectionChanged notifier ? sequence as IReadOnlyList<TElement> ?? new Announced<TElement>(sequence, notifier) : null;

    /// <summary>
    /// Calls each handler there is, whether or not those before it threw
    /// </summary>
    internal void Call<THandler, TArgs>(THandler handlers, object sender, TArgs e, Action<THandler, object, TArgs> call)
        where THandler : Delegate
    {
#if NET9_0_OR_GREATER
        if (!handlers.HasSingleTarget)
        {
            foreach (var handler in Delegate.EnumerateInvocationList(handlers))
                CallOne(handler, sender, e, call);
            return;
        }
        CallOne(handlers, sender, e, call);
#else
        foreach (var handler in handlers.GetInvocationList())
            CallOne((THandler)handler, sender, e, call);
#endif
    }

    void CallOne<THandler, TArgs>(THandler handler, object sender, TArgs e, Action<THandler, object, TArgs> call)
        where THandler : Delegate
    {
        try
        {
            call(handler, sender, e);
        }
        catch (Exception ex)
        {
            Report(ex, ObserverFaultKind.ConsumerHandler, handler.Target);
        }
    }

    /// <summary>
    /// Finds the oldest copy which is younger than that of a number, and which didn't leave before something else did
    /// </summary>
    internal ICopy? CopyAfter(int number, int left)
    {
        lock (copies)
            foreach (var (_, copy) in copies.GetViewBetween((number + 1, null), (int.MaxValue, null)))
                if (copy!.Left == 0 || copy.Left > left)
                    return copy;
        return null;
    }

    /// <summary>
    /// Disposes of something a lambda made and no longer needs: at once if it is a query which belongs where the list is changed, and otherwise once no copy shows it any more
    /// </summary>
    internal void Discard(object value)
    {
        if (value is Kept kept)
        {
            kept.GoOn();
            return;
        }
        var left = 0;
        if (value is IMade made)
        {
            if (made.Discard() is not { } leaving)
                return;
            left = leaving;
        }
        new Kept(this, value, left).GoOn();
    }

    internal void DisposeOf(object value)
    {
        try
        {
            if (value is not IAsyncDisposable slow || value is IDisposable && !Options.PreferAsyncDisposal)
                ((IDisposable)value).Dispose();
            else if (!Options.BlockOnAsyncDisposal)
                _ = DisposeOfAsync(slow);
            else if (SynchronizationContext.Current is null && TaskScheduler.Current == TaskScheduler.Default)
                DisposeOfAsync(slow).Wait();
            else
                Task.Run(() => DisposeOfAsync(slow)).Wait();
        }
        catch (Exception ex)
        {
            Report(ex, ObserverFaultKind.ValueDisposal, value);
        }
    }

    async Task DisposeOfAsync(IAsyncDisposable value)
    {
        try
        {
            await value.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Report(ex, ObserverFaultKind.ValueDisposal, value);
        }
    }

    internal void Forget(ICopy copy)
    {
        lock (copies)
            copies.Remove((copy.Number, copy));
    }

    /// <summary>
    /// Forgets a source which was let go of, unless another took its place already
    /// </summary>
    internal void Forget(object list, object source)
    {
        lock (sources)
            if (sources.TryGetValue(list, out var known) && known == source)
                sources.Remove(list);
    }

    internal int NumberLeft() =>
        Interlocked.Increment(ref copiesLeft);

    internal int NumberCopy() =>
        Interlocked.Increment(ref copiesMade);

    /// <summary>
    /// Reports an exception, and ends the program if nobody takes charge of it
    /// </summary>
    internal void Report(Exception exception, ObserverFaultKind kind, object? subject)
    {
        var e = new ObserverUnhandledExceptionEventArgs(exception, kind, subject);
        try
        {
            UnhandledException?.Invoke(this, e);
        }
        catch (Exception ex)
        {
            exception = new AggregateException(exception, ex);
            e.Handled = false;
        }
        if (!e.Handled)
            ThreadPool.QueueUserWorkItem(_ => ExceptionDispatchInfo.Capture(exception).Throw());
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<object?> ObserveEnumerable(IEnumerable enumerable)
    {
        ArgumentNullException.ThrowIfNull(enumerable);
        return enumerable is not IEnumerable<object?> && enumerable is INotifyCollectionChanged notifier ? ObserveReadOnlyList(new Announced<object?>(enumerable.Cast<object?>(), notifier)) : ObserveEnumerable(enumerable.Cast<object?>());
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveList<TElement>(IList<TElement> list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return ObserveEnumerable(list);
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveEnumerable<TElement>(IEnumerable<TElement> enumerable)
    {
        ArgumentNullException.ThrowIfNull(enumerable);
        if (Announcing(enumerable) is { } announcing)
            return ObserveReadOnlyList(announcing);
        if (enumerable is IReadOnlyList<TElement> list and not IMade { IsDiscarded: true })
            return ObserveReadOnlyList(list);
        var source = SourceOf<IEnumerable<TElement>, TElement, Source<TElement>>(enumerable, false, static (observer, enumerable) => new(observer, [.. enumerable], enumerable));
        try
        {
            return Handle<TElement>.For(source);
        }
        finally
        {
            source.LetGo();
        }
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableDictionaryQuery<TKey, TValue> ObserveReadOnlyDictionary<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> dictionary)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        if (dictionary is DictionaryHandle<TKey, TValue> handle)
            return handle.Another();
        var source = SourceOf<IReadOnlyDictionary<TKey, TValue>, KeyValuePair<TKey, TValue>, DictionarySource<TKey, TValue>>(dictionary, dictionary is INotifyDictionaryChanged<TKey, TValue> or INotifyDictionaryChanged or INotifyCollectionChanged, static (observer, dictionary) => new(observer, dictionary));
        try
        {
            return DictionaryHandle<TKey, TValue>.For(source, source);
        }
        finally
        {
            source.LetGo();
        }
    }

    /// <inheritdoc/>
    [return: DisposeWhenDiscarded]
    public IObservableCollectionQuery<TElement> ObserveReadOnlyList<TElement>(IReadOnlyList<TElement> readOnlyList)
    {
        ArgumentNullException.ThrowIfNull(readOnlyList);
        return Using(readOnlyList, Handle<TElement>.For);
    }

    static ExpressionObserverOptions OptionsOf(IExpressionObserver expressionObserver)
    {
        ArgumentNullException.ThrowIfNull(expressionObserver);
        return expressionObserver is ExpressionObserver known ? known.Options : throw new ArgumentException($"The options of {expressionObserver.GetType()} aren't known; make a {nameof(CollectionObserver)} with options in its place", nameof(expressionObserver));
    }

    /// <summary>
    /// Yields the source for a list or dictionary, which the caller lets go of once done with it
    /// </summary>
    /// <remarks>
    /// One which announces nothing is read anew each time, since what an earlier source holds of it may be out of date. If it holds the same values of .NET itself, that is the one which is used, whereas an object of the app's may say something else by now.
    /// Reading a list runs the app's code, so it happens under no lock. Threads which meet at a new list each read it, and the first source is kept.
    /// </remarks>
    TSource SourceOf<TList, TElement, TSource>(TList list, bool announces, Func<CollectionObserver, TList, TSource> read)
        where TList : class
        where TSource : Query<TElement>
    {
        if (announces && Known<TElement, TSource>(list, out _) is { } known)
            return known;
        var source = read(this, list);
        source.TryUse();
        if (!announces)
        {
            object? earlier;
            lock (sources)
                sources.TryGetValue(list, out earlier);
            if (earlier is TSource same && same.TryUse())
            {
                var isTheSame = same.Count == source.Count && (source.Count == 0 || Same<TElement>.Are is not null);
                for (var i = 0; isTheSame && i < source.Count; ++i)
                    isTheSame = Same<TElement>.Are!(same[i], source[i]);
                (isTheSame ? source : same).LetGo();
                if (isTheSame)
                    return same;
            }
            lock (sources)
                sources[list] = source;
            return source;
        }
        while (true)
        {
            if (Known<TElement, TSource>(list, out var unfit) is { } first)
            {
                source.LetGo();
                return first;
            }
            lock (sources)
                if (sources.GetValueOrDefault(list) == unfit)
                {
                    sources[list] = source;
                    return source;
                }
        }
    }

    /// <summary>
    /// Yields what is known for a list as a source of the type which is wanted, and uses it, or null if what is known can't be that
    /// </summary>
    TSource? Known<TElement, TSource>(object list, out object? known)
        where TSource : Query<TElement>
    {
        lock (sources)
            sources.TryGetValue(list, out known);
        return known is TSource source ? source.TryUse() ? source : null : (known as ISource)?.As<TElement>() as TSource;
    }

    /// <summary>
    /// Makes something over the query a list stands for: its own if it is a consumer's handle, what is left in it if a lambda made that and no longer needs it, or else the one source there is for the list
    /// </summary>
    internal TResult Using<TElement, TResult>(IReadOnlyList<TElement> list, Func<Query<TElement>, TResult> make)
    {
        if (list is IMade { IsDiscarded: true })
            list = [.. list];
        if (list is Handle<TElement> handle)
            return make(handle.Usable);
        var source = SourceOf<IReadOnlyList<TElement>, TElement, Query<TElement>>(list, list is INotifyCollectionChanged, static (observer, list) => new Source<TElement>(observer, list, list));
        try
        {
            return make(source);
        }
        finally
        {
            source.LetGo();
        }
    }
}
