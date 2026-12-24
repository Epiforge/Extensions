namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An element whose observation could not be built is found by its own equality, and what that throws is reported once as a comparison
/// </summary>
[TestClass]
[DoNotParallelize]
public class ElementsHeldUnheardWhoseComparisonsThrow
{
    /// <summary>
    /// An element which compares and hashes itself, and throws from one of them once
    /// </summary>
    readonly struct Place(int value) :
        IEquatable<Place>
    {
        public int Value =>
            value;

        public override bool Equals(object? obj) =>
            obj is Place other && Equals(other);

        public bool Equals(Place other)
        {
            ThrowIfArmed("Equals");
            return other.Value == value;
        }

        public override int GetHashCode()
        {
            ThrowIfArmed("GetHashCode");
            return value;
        }

        static void ThrowIfArmed(string comparison)
        {
            if (armed != comparison)
                return;
            armed = null;
            throw new InvalidOperationException(comparison);
        }
    }

    [ThreadStatic]
    static string? armed;

    static readonly FieldInfo attaching = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams", true)!.GetField("Attaching", BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// What such an element's equality or hashing throws as another occurrence of it arrives, or as it leaves, is reported once as the comparison, naming the query
    /// </summary>
    [TestMethod]
    [DataRow("where", "an addition", "Equals")]
    [DataRow("where", "an addition", "GetHashCode")]
    [DataRow("where", "a removal", "Equals")]
    [DataRow("where", "a removal", "GetHashCode")]
    [DataRow("select", "an addition", "Equals")]
    [DataRow("select", "an addition", "GetHashCode")]
    [DataRow("select", "a removal", "Equals")]
    [DataRow("select", "a removal", "GetHashCode")]
    public void AComparisonWhichThrowsIsReportedOnceAsOne(string query, string change, string throwing)
    {
        var reports = new List<string>();
        var observer = new CollectionObserver(new ExpressionObserver());
        observer.UnhandledException += (_, e) =>
        {
            reports.Add($"{e.Kind} by {e.Query}");
            e.Handled = true;
        };
        var source = new ObservableRangeCollection<Place>([new(1)]);
        using var sourceQuery = observer.ObserveReadOnlyList(source);
        using IDisposable made = query == "where" ? sourceQuery.ObserveWhere(place => place.Value > 0) : sourceQuery.ObserveSelect(place => place.Value);
        var building = Thread.CurrentThread;
        attaching.SetValue(null, (Action<object>)(_ =>
        {
            if (Thread.CurrentThread == building)
                throw new NotSupportedException();
        }));
        try
        {
            source.Add(new(2));
        }
        finally
        {
            attaching.SetValue(null, null);
        }
        reports.Clear();
        armed = throwing;
        if (change == "an addition")
            source.Add(new(2));
        else
            source.RemoveAt(1);
        Assert.IsNull(armed, "nothing was compared, so this row does not try what it is for");
        CollectionAssert.AreEqual(new[] { $"ConsumerComparison by {made}" }, reports);
    }
}