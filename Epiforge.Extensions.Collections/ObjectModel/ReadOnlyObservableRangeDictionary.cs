namespace Epiforge.Extensions.Collections.ObjectModel;

/// <summary>
/// Read-only wrapper around an <see cref="IReadOnlyObservableRangeDictionary{TKey, TValue}"/>
/// </summary>
/// <typeparam name="TKey">The type of keys in the read-only dictionary</typeparam>
/// <typeparam name="TValue">The type of values in the read-only dictionary</typeparam>
public class ReadOnlyObservableRangeDictionary<TKey, TValue> :
    ReadOnlyRangeDictionary<TKey, TValue>,
    IDisposable,
    IReadOnlyObservableRangeDictionary<TKey, TValue>
    where TKey : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyObservableRangeDictionary{TKey, TValue}"/> class
    /// </summary>
    /// <param name="observableRangeDictionary">The <see cref="IReadOnlyObservableRangeDictionary{TKey, TValue}"/> around which to wrap</param>
    [SuppressMessage("Design", "CA1062: Validate arguments of public methods", Justification = "The base class constructor will.")]
    public ReadOnlyObservableRangeDictionary(IReadOnlyObservableRangeDictionary<TKey, TValue> observableRangeDictionary) :
        base(observableRangeDictionary)
    {
        this.observableRangeDictionary = observableRangeDictionary;
        this.observableRangeDictionary!.CollectionChanged += HandleCollectionChanged;
        ((INotifyDictionaryChanged)this.observableRangeDictionary).DictionaryChanged += HandleDictionaryChanged;
        ((INotifyDictionaryChanged<TKey, TValue>)this.observableRangeDictionary).DictionaryChanged += HandleDictionaryChanged;
        this.observableRangeDictionary.PropertyChanged += HandlePropertyChanged;
    }

    /// <summary>
    /// Finalizes this object
    /// </summary>
    ~ReadOnlyObservableRangeDictionary() =>
        Dispose(false);

    bool isDisposed;
    readonly IReadOnlyObservableRangeDictionary<TKey, TValue> observableRangeDictionary;

    /// <summary>
    /// Occurs when the dictionary changes
    /// </summary>
    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <summary>
    /// Occurs when the dictionary changes
    /// </summary>
    public event EventHandler<NotifyDictionaryChangedEventArgs<TKey, TValue>>? DictionaryChanged;

    /// <summary>
    /// Occurs when the dictionary changes
    /// </summary>
    protected event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? NonGenericDictionaryChanged;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    event EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>>? INotifyDictionaryChanged.DictionaryChanged
    {
        add => NonGenericDictionaryChanged += value;
        remove => NonGenericDictionaryChanged -= value;
    }

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Frees, releases, or resets unmanaged resources
    /// </summary>
    /// <param name="disposing">false if invoked by the finalizer because the object is being garbage collected; otherwise, true</param>
    protected virtual void Dispose(bool disposing)
    {
        if (isDisposed)
            return;
        if (disposing)
        {
            observableRangeDictionary!.CollectionChanged -= HandleCollectionChanged;
            ((INotifyDictionaryChanged)observableRangeDictionary).DictionaryChanged -= HandleDictionaryChanged;
            ((INotifyDictionaryChanged<TKey, TValue>)observableRangeDictionary).DictionaryChanged -= HandleDictionaryChanged;
            observableRangeDictionary.PropertyChanged -= HandlePropertyChanged;
        }
        isDisposed = true;
    }

    void HandleCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnCollectionChanged(e);

    void HandleDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        OnDictionaryChanged(e);

    void HandleDictionaryChanged(object? sender, NotifyDictionaryChangedEventArgs<TKey, TValue> e) =>
        OnDictionaryChanged(e);

    void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(e);

    /// <summary>
    /// Raises the <see cref="INotifyCollectionChanged.CollectionChanged"/> event
    /// </summary>
    /// <param name="e">The event arguments</param>
    protected virtual void OnCollectionChanged(NotifyCollectionChangedEventArgs e) =>
        CollectionChanged?.Invoke(this, e);

    /// <summary>
    /// Raises the <see cref="INotifyDictionaryChanged.DictionaryChanged"/> event
    /// </summary>
    /// <param name="e">The event arguments</param>
    protected virtual void OnDictionaryChanged(NotifyDictionaryChangedEventArgs<object?, object?> e) =>
        NonGenericDictionaryChanged?.Invoke(this, e);

    /// <summary>
    /// Raises the <see cref="INotifyDictionaryChanged{TKey, TValue}.DictionaryChanged"/> event
    /// </summary>
    /// <param name="e">The event arguments</param>
    protected virtual void OnDictionaryChanged(NotifyDictionaryChangedEventArgs<TKey, TValue> e) =>
        DictionaryChanged?.Invoke(this, e);

    /// <summary>
    /// Raises the <see cref="INotifyPropertyChanged.PropertyChanged"/> event
    /// </summary>
    /// <param name="e">The event data</param>
    protected virtual void OnPropertyChanged(PropertyChangedEventArgs e) =>
        PropertyChanged?.Invoke(this, e);
}
