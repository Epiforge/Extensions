namespace Epiforge.Extensions.Expressions.Observable;

interface IObservableExpressionDependent
{
    /// <summary>
    /// Gets what an exception of housekeeping met for this dependent is reported through, as <see cref="ReportsHousekeeping"/> finds it now, for what is left to be done later to report through though nothing depends on this by then, or <see langword="null"/> where nothing takes reports
    /// </summary>
    IHousekeepingReporter? HousekeepingReporter =>
        null;

    /// <summary>
    /// Reports an exception of housekeeping met by work done for this dependent, through the first dependent in subscription order which takes reports: an observation handed to a consumer reports on its expression observer naming itself, and an observation built for a query, or the listener of one, reports through that query; yields whether it took the report
    /// </summary>
    bool ReportsHousekeeping(Exception exception, ObserverFaultKind kind, object? subject) =>
        false;

    void OnDependencyEvaluationChanged(ObservableExpression dependency);

    /// <summary>
    /// Called when the contents of a dependency's value have changed while the value itself has not, which a dependent comparing evaluations must announce anyway
    /// </summary>
    void OnDependencyValueContentsChanged(ObservableExpression dependency) =>
        OnDependencyEvaluationChanged(dependency);
}
