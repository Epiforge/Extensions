namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableConstantExpression(ExpressionObserver observer, ConstantExpression constantExpression, bool deferEvaluation) :
    ObservableExpression(observer, constantExpression, deferEvaluation)
{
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
                LetGo(LastingReporter);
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
        valueNotifies = observer.ConstantExpressionsListenForDictionaryChanged && value is INotifyDictionaryChanged || observer.ConstantExpressionsListenForCollectionChanged && value is INotifyCollectionChanged;
        if (!valueNotifies)
            return;
        try
        {
            Hear();
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            observer.Owed.Owe(this, HearAgain);
        }
        catch
        {
            valueNotifies = false;
            throw;
        }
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

    /// <summary>
    /// Listens to the value where an interrupt of the thread kept it from being listened to, taking the handler off first, since the value may have it all the same, and tells what reads it that it may have changed meanwhile
    /// </summary>
    void HearAgain()
    {
        try
        {
            Unhear();
            Hear();
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            observer.Owed.Owe(this, HearAgain);
            return;
        }
        if (IsRetired)
            LetGo(LastingReporter);
        else
            ValueChanged(this, EventArgs.Empty);
    }

    /// <summary>
    /// Stops listening to the value, which is done again later where an interrupt of the thread kept it from being done
    /// </summary>
    void LetGo(IHousekeepingReporter reporter)
    {
        try
        {
            Unhear();
        }
        catch (ThreadInterruptedException ex) when (OwedInterrupts.Owe(ex))
        {
            observer.Owed.Owe(reporter, () => LetGo(reporter));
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
        using var call = OwedInterrupts.ThrowFree(this, "a change of a source");
        using (new PropagationScope(Engine.Values))
            NotifyDependentsOfValueContentsChanged();
        call.Done();
    }
}
