namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableConstantExpression(ExpressionObserver observer, ConstantExpression constantExpression, bool deferEvaluation) :
    ObservableExpression(observer, constantExpression, deferEvaluation)
{
    /// <summary>
    /// Determines whether an observer listens to the contents of a constant's value
    /// </summary>
    internal static bool IsListenedTo(ExpressionObserver observer, object? value) =>
        observer.ConstantExpressionsListenForDictionaryChanged && value is INotifyDictionaryChanged || observer.ConstantExpressionsListenForCollectionChanged && value is INotifyCollectionChanged;

    bool valueNotifies;

    internal readonly ConstantExpression ConstantExpression = constantExpression;

    internal override bool CanChange =>
        valueNotifies;

    protected override bool DisposeCore()
    {
        var removedFromCache = observer.ExpressionDisposed(this);
        if (removedFromCache)
            Retire();
        return removedFromCache;
    }

    private protected override void TearDown()
    {
        try
        {
            if (valueNotifies)
                Unhear();
        }
        finally
        {
            RemovedFromCache();
        }
    }

    protected override void OnInitialization()
    {
        var value = ConstantExpression.Value;
        Evaluation = (null, value);
        if (!IsListenedTo(observer, value))
            return;
        Hear();
        valueNotifies = true;
        if (observer.IsThreadSafe)
            Interlocked.MemoryBarrier();
    }

    void Hear()
    {
        var value = ConstantExpression.Value;
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (observer.ConstantExpressionsListenForDictionaryChanged && value is INotifyDictionaryChanged dictionaryChanged)
                dictionaryChanged.DictionaryChanged += ValueChanged;
            else
                ((INotifyCollectionChanged)value!).CollectionChanged += ValueChanged;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, value, noted))
        {
            throw;
        }
    }

    void Unhear()
    {
        var value = ConstantExpression.Value;
        var noted = HousekeepingFaults.Noted;
        try
        {
            if (observer.ConstantExpressionsListenForDictionaryChanged && value is INotifyDictionaryChanged dictionaryChanged)
                dictionaryChanged.DictionaryChanged -= ValueChanged;
            else
                ((INotifyCollectionChanged)value!).CollectionChanged -= ValueChanged;
        }
        catch (Exception ex) when (HousekeepingFaults.Note(ex, ObserverFaultKind.EventAccessor, value, noted))
        {
            throw;
        }
    }

    void ValueChanged(object? sender, EventArgs e)
    {
        using var unrefused = StackRoom.RefuseNothing();
        using (new PropagationScope(Engine.Values))
            NotifyDependentsOfValueContentsChanged();
    }
}
