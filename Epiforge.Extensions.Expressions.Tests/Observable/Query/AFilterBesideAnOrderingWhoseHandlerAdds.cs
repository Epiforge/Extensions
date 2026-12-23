namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A filter over the source of an ordering whose handler adds to the source as it is told of an addition
/// </summary>
[TestClass]
public class AFilterBesideAnOrderingWhoseHandlerAdds
{
    static string Play(bool standsBefore, bool isDirect)
    {
        var reports = new List<string>();
        var expressionObserver = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = isDirect });
        expressionObserver.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            lock (reports)
                reports.Add($"{e.Kind}: {e.Exception.GetType().Name}");
        };
        var observer = new CollectionObserver(expressionObserver);
        var list = new ObservableCollection<PropertyValue>([new(1), new(2)]);
        using var source = observer.ObserveReadOnlyList(list);
        using var ordering = source.ObserveOrderBy(element => (IComparable)element.Value);
        var isAdded = false;
        ordering.CollectionChanged += (_, _) =>
        {
            if (isAdded)
                return;
            isAdded = true;
            list.Add(new(4));
        };
        using var isBuilding = new ManualResetEventSlim();
        using var isChanged = new ManualResetEventSlim();
        var waits = !standsBefore;
        Func<PropertyValue, bool> passes = element =>
        {
            if (Volatile.Read(ref waits))
            {
                Volatile.Write(ref waits, false);
                isBuilding.Set();
                isChanged.Wait(TimeSpan.FromSeconds(5));
            }
            return element.Value > 0;
        };
        IObservableCollectionQuery<PropertyValue>? filter = null;
        var thrown = "";
        void build()
        {
            try
            {
                filter = source.ObserveWhere(element => passes(element));
            }
            catch (Exception ex)
            {
                thrown = $"building threw {ex.GetType().Name}";
            }
        }
        var building = new Thread(build) { IsBackground = true };
        if (standsBefore)
            build();
        else
        {
            building.Start();
            isBuilding.Wait(TimeSpan.FromSeconds(5));
        }
        try
        {
            list.Add(new(3));
        }
        catch (Exception ex)
        {
            thrown += $"adding threw {ex.GetType().Name}";
        }
        isChanged.Set();
        if (!standsBefore)
            building.Join(TimeSpan.FromSeconds(10));
        var held = filter is null ? "nothing" : string.Join(",", filter.Select(element => element.Value));
        filter?.Dispose();
        return $"{held} {thrown}{string.Join("; ", reports)}".Trim();
    }

    sealed class PropertyValue(int value) :
        INotifyPropertyChanged
    {
        public int Value { get; } = value;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    [TestMethod]
    [Timeout(60000)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void HoldsWhatTheListDoes(bool standsBefore, bool isDirect) =>
        Assert.AreEqual("1,2,3,4", Play(standsBefore, isDirect));
}
