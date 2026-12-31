namespace Epiforge.Extensions.Expressions.Observable;

sealed class ObservableConstantExpression(ExpressionObserver observer, ConstantExpression constantExpression) :
    ObservableExpression(observer, constantExpression)
{
    /// <summary>
    /// Determines whether something can change inside a constant's value
    /// </summary>
    internal static bool IsListenedTo(object? value) =>
        WhatChangesInside(value) is INotifyDictionaryChanged or INotifyCollectionChanged or INotifyPropertyChanged;

    internal readonly ConstantExpression ConstantExpression = constantExpression;

    internal override bool CanChange =>
        IsListenedTo(ConstantExpression.Value);

    private protected override bool IsWhereValuesComeFrom =>
        true;

    protected override bool DisposeCore() =>
        RetiredWhere(observer.ExpressionDisposed(this));

    private protected override void TearDown()
    {
    }

    protected override void OnInitialization() =>
        Evaluation = (null, ConstantExpression.Value);
}
