namespace Epiforge.Extensions.Components;

/// <summary>
/// Provides a mechanism for notifying about property changes for a <see cref="DynamicObject"/>
/// </summary>
[RequiresDynamicCode("Dynamic objects are bound at run time by binders which generate code")]
public class DynamicPropertyChangeNotifier :
    DynamicObject,
    INotifyPropertyChanged,
    INotifyPropertyChanging
{
    ILogger? logger;

    /// <summary>
    /// Gets/sets the <see cref="ILogger"/> which will be used
    /// </summary>
    protected ILogger? Logger
    {
        get => logger;
        set
        {
            logger = value;
            LoggerSet();
        }
    }

    /// <summary>
    /// Occurs when a property value changes
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Occurs when a property value is changing
    /// </summary>
    public event PropertyChangingEventHandler? PropertyChanging;

    /// <summary>
    /// Called when the <see cref="Logger"/> property is set
    /// </summary>
    protected virtual void LoggerSet()
    {
    }

    /// <summary>
    /// Marks this object disposed, going past what a handler of the property's changing or changed throws, so that the object is marked disposed whatever its handlers do; the first exception is kept in the place specified
    /// </summary>
    private protected void MarkDisposed(ref bool isDisposed, ref ExceptionDispatchInfo? thrown)
    {
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_SetBackingFieldTriggered, "{PropertyName} property is changing from {OldValue} to {NewValue}", nameof(Disposable.IsDisposed), false, true);
        try
        {
            OnPropertyChanging(Disposable.IsDisposedPropertyChanging);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
        Volatile.Write(ref isDisposed, true);
        Interlocked.MemoryBarrier();
        try
        {
            OnPropertyChanged(Disposable.IsDisposedPropertyChanged);
        }
        catch (Exception ex)
        {
            thrown ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    /// <summary>
    /// Raises the <see cref="PropertyChanged"/> event
    /// </summary>
	/// <param name="e">The arguments of the event</param>
    /// <exception cref="ArgumentNullException"><paramref name="e"/> is null</exception>
    protected virtual void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisingPropertyChanged, "Raising PropertyChanged event for {PropertyName} property", e.PropertyName);
        PropertyChanged?.Invoke(this, e);
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisedPropertyChanged, "Raised PropertyChanged event for {PropertyName} property", e.PropertyName);
    }

    /// <summary>
    /// Notifies that a property changed
    /// </summary>
    /// <param name="propertyName">The name of the property that changed</param>
	/// <exception cref="ArgumentNullException"><paramref name="propertyName"/> is null</exception>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        OnPropertyChanged(new PropertyChangedEventArgs(propertyName));

    /// <summary>
    /// Raises the <see cref="PropertyChanging"/> event
    /// </summary>
	/// <param name="e">The arguments of the event</param>
    /// <exception cref="ArgumentNullException"><paramref name="e"/> is null</exception>
    protected virtual void OnPropertyChanging(PropertyChangingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisingPropertyChanging, "Raising PropertyChanging event for {PropertyName} property", e.PropertyName);
        PropertyChanging?.Invoke(this, e);
        Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_RaisedPropertyChanging, "Raised PropertyChanging event for {PropertyName} property", e.PropertyName);
    }

    /// <summary>
    /// Notifies that a property is changing
    /// </summary>
	/// <param name="propertyName">The name of the property that is changing</param>
    /// <exception cref="ArgumentNullException"><paramref name="propertyName"/> is null</exception>
    protected void OnPropertyChanging([CallerMemberName] string? propertyName = null) =>
        OnPropertyChanging(new PropertyChangingEventArgs(propertyName));

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="propertyName">The name of the property</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, TValue value, [CallerMemberName] string? propertyName = null) =>
        SetBackedProperty(ref backingField, value, EqualityComparer<TValue>.Default, propertyName);

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="equalityComparer"><see cref="IEqualityComparer{TValue}"/> to use when comparing <paramref name="backingField"/> and <paramref name="value"/></param>
    /// <param name="propertyName">The name of the property</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, TValue value, IEqualityComparer<TValue> equalityComparer, [CallerMemberName] string? propertyName = null)
    {
        ArgumentNullException.ThrowIfNull(equalityComparer);
        if (!equalityComparer.Equals(backingField, value))
        {
            Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_SetBackingFieldTriggered, "{PropertyName} property is changing from {OldValue} to {NewValue}", propertyName, backingField, value);
            OnPropertyChanging(propertyName);
            backingField = value;
            Interlocked.MemoryBarrier();
            OnPropertyChanged(propertyName);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="propertyChangingEventArgs">Arguments to use when raising the <see cref="PropertyChanging"/> event</param>
    /// <param name="propertyChangedEventArgs">Arguments to use when raising the <see cref="PropertyChanged"/> event</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, TValue value, PropertyChangingEventArgs propertyChangingEventArgs, PropertyChangedEventArgs propertyChangedEventArgs) =>
        SetBackedProperty(ref backingField, value, EqualityComparer<TValue>.Default, propertyChangingEventArgs, propertyChangedEventArgs);

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="equalityComparer"><see cref="IEqualityComparer{TValue}"/> to use when comparing <paramref name="backingField"/> and <paramref name="value"/></param>
    /// <param name="propertyChangingEventArgs">Arguments to use when raising the <see cref="PropertyChanging"/> event</param>
    /// <param name="propertyChangedEventArgs">Arguments to use when raising the <see cref="PropertyChanged"/> event</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, TValue value, IEqualityComparer<TValue> equalityComparer, PropertyChangingEventArgs propertyChangingEventArgs, PropertyChangedEventArgs propertyChangedEventArgs)
    {
        ArgumentNullException.ThrowIfNull(equalityComparer);
        ArgumentNullException.ThrowIfNull(propertyChangingEventArgs);
        ArgumentNullException.ThrowIfNull(propertyChangedEventArgs);
        if (!equalityComparer.Equals(backingField, value))
        {
            Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_SetBackingFieldTriggered, "{PropertyName} property is changing from {OldValue} to {NewValue}", propertyChangedEventArgs.PropertyName, backingField, value);
            OnPropertyChanging(propertyChangingEventArgs);
            backingField = value;
            Interlocked.MemoryBarrier();
            OnPropertyChanged(propertyChangedEventArgs);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="propertyName">The name of the property</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, in TValue value, [CallerMemberName] string? propertyName = null) =>
        SetBackedProperty(ref backingField, in value, EqualityComparer<TValue>.Default, propertyName);

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="equalityComparer"><see cref="IEqualityComparer{TValue}"/> to use when comparing <paramref name="backingField"/> and <paramref name="value"/></param>
    /// <param name="propertyName">The name of the property</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, in TValue value, IEqualityComparer<TValue> equalityComparer, [CallerMemberName] string? propertyName = null)
    {
        ArgumentNullException.ThrowIfNull(equalityComparer);
        if (!equalityComparer.Equals(backingField, value))
        {
            Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_SetBackingFieldTriggered, "{PropertyName} property is changing from {OldValue} to {NewValue}", propertyName, backingField, value);
            OnPropertyChanging(propertyName);
            backingField = value;
            Interlocked.MemoryBarrier();
            OnPropertyChanged(propertyName);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="propertyChangingEventArgs">Arguments to use when raising the <see cref="PropertyChanging"/> event</param>
    /// <param name="propertyChangedEventArgs">Arguments to use when raising the <see cref="PropertyChanged"/> event</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, in TValue value, PropertyChangingEventArgs propertyChangingEventArgs, PropertyChangedEventArgs propertyChangedEventArgs) =>
        SetBackedProperty(ref backingField, in value, EqualityComparer<TValue>.Default, propertyChangingEventArgs, propertyChangedEventArgs);

    /// <summary>
    /// Compares a property's backing field and a new value for inequality, and when they are unequal, raises the <see cref="PropertyChanging"/> event, sets the backing field to the new value, and then raises the <see cref="PropertyChanged"/> event
    /// </summary>
    /// <typeparam name="TValue">The type of the property</typeparam>
    /// <param name="backingField">A reference to the backing field of the property</param>
    /// <param name="value">The new value</param>
    /// <param name="equalityComparer"><see cref="IEqualityComparer{TValue}"/> to use when comparing <paramref name="backingField"/> and <paramref name="value"/></param>
    /// <param name="propertyChangingEventArgs">Arguments to use when raising the <see cref="PropertyChanging"/> event</param>
    /// <param name="propertyChangedEventArgs">Arguments to use when raising the <see cref="PropertyChanged"/> event</param>
    /// <returns>true if <paramref name="backingField"/> was unequal to <paramref name="value"/>; otherwise, false</returns>
    /// <remarks>The new value is made visible to every thread before the <see cref="PropertyChanged"/> event is raised, so that a handler added on another thread while the property is being set is either raised for the change or finds the new value when it reads the property</remarks>
    [SuppressMessage("Code Analysis", "CA1045: Do not pass types by reference", Justification = "To 'correct' this would defeat the purpose of the method")]
    protected bool SetBackedProperty<TValue>(ref TValue backingField, in TValue value, IEqualityComparer<TValue> equalityComparer, PropertyChangingEventArgs propertyChangingEventArgs, PropertyChangedEventArgs propertyChangedEventArgs)
    {
        ArgumentNullException.ThrowIfNull(equalityComparer);
        ArgumentNullException.ThrowIfNull(propertyChangingEventArgs);
        ArgumentNullException.ThrowIfNull(propertyChangedEventArgs);
        if (!equalityComparer.Equals(backingField, value))
        {
            Logger.WhenTracing()?.LogTrace(EventIds.Epiforge_Extensions_Components_SetBackingFieldTriggered, "{PropertyName} property is changing from {OldValue} to {NewValue}", propertyChangedEventArgs.PropertyName, backingField, value);
            OnPropertyChanging(propertyChangingEventArgs);
            backingField = value;
            Interlocked.MemoryBarrier();
            OnPropertyChanged(propertyChangedEventArgs);
            return true;
        }
        return false;
    }
}
