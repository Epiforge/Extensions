namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ReportsOfAnExceptionThrownAgain
{
    public class ForeignQuery :
        DispatchProxy
    {
        public IObservableCollectionQuery<int>? Inner { get; set; }

        public Exception? Thrown { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == "remove_PropertyChanged" ? throw Thrown! : targetMethod.Invoke(Inner, args);
    }

    [TestMethod]
    public void QueriesConcatenatedWhoseAccessorsThrowItAreEachNamed()
    {
        var (observer, reports) = Observer(false);
        var thrown = new InvalidOperationException("kept and thrown again");
        using var firstQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([1]));
        using var secondQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([2]));
        var foreign = new List<IObservableCollectionQuery<int>>();
        for (var i = 0; i < 2; ++i)
        {
            var second = DispatchProxy.Create<IObservableCollectionQuery<int>, ForeignQuery>();
            ((ForeignQuery)second).Inner = secondQuery;
            ((ForeignQuery)second).Thrown = thrown;
            foreign.Add(second);
            Assert.IsNull(Caught(firstQuery.ObserveConcat(second).Dispose));
        }
        AssertReported([.. reports.Distinct()], thrown, [.. foreign.Select(second => (ObserverFaultKind.EventAccessor, (object?)second))]);
    }
}
