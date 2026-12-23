namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A defect of the library's own among the tables a dictionary query keeps by key is reported as one, and not as what a consumer's comparison threw
/// </summary>
[TestClass]
public class DefectsAmongClaims
{
    public sealed class Holder(string key, int value) :
        INotifyPropertyChanged
    {
        int value = value;

        public string Key { get; } = key;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// The claimants of a key are lost from the query's table, which nothing a consumer does brings about, and the claim on it then changes
    /// </summary>
    [TestMethod]
    public void ClaimantsLostAreReportedAsADefect()
    {
        var reports = new List<ObserverFaultKind>();
        var observer = new CollectionObserver(new ExpressionObserver());
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e.Kind);
            e.Handled = true;
        };
        var holder = new Holder("a", 1);
        using var sourceQuery = observer.ObserveReadOnlyList(new ObservableRangeCollection<Holder>([holder]));
        using var query = sourceQuery.ObserveToDictionary(element => element.Key, element => element.Value);
        static object? Held(object holder, string name)
        {
            for (var type = holder.GetType(); type is not null; type = type.BaseType)
                if (type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) is { } field)
                    return field.GetValue(holder);
            throw new AssertFailedException($"nothing holds {name}, so this row cannot break what it is for");
        }

        var claimants = (IDictionary)Held(Held(query, "query")!, "claimantsByKey")!;
        claimants["a"] = Activator.CreateInstance(claimants.GetType().GetGenericArguments()[1]);
        holder.Value = 2;
        Assert.AreEqual(ObserverFaultKind.LibraryDefect, reports.Single());
    }
}