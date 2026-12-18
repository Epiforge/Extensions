namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Holds a filter which observes its elements itself to taking nothing for a place which has left it, where the removal of several elements at once was cut short by a throw and the places taken out were never forgotten
/// </summary>
[TestClass]
public class ElementWhereRemovalCutShort
{
    /// <summary>
    /// An element whose flag can be made to throw when read, and which can be made to throw when compared, counting how often it is compared
    /// </summary>
    public sealed class Member(string name) :
        INotifyPropertyChanged
    {
        int equalsCalls;
        bool flag;

        /// <summary>
        /// Gets how many times the element was compared by its Equals
        /// </summary>
        public int EqualsCalls =>
            Volatile.Read(ref equalsCalls);

        public bool Flag
        {
            get => IsUnreadable ? throw new InvalidOperationException($"{name} cannot be read") : flag;
            set
            {
                flag = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public bool IsIncomparable { get; set; }

        public bool IsUnreadable { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override bool Equals(object? obj)
        {
            Interlocked.Increment(ref equalsCalls);
            return IsIncomparable ? throw new InvalidOperationException($"{name} cannot be compared") : ReferenceEquals(this, obj);
        }

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(this);

        public override string ToString() =>
            name;
    }

    [TestMethod]
    public void AChangeOfAnElementWhosePlaceLeftAsARemovalWasCutShortIsNotTaken()
    {
        var first = new Member("first");
        var faulted = new Member("faulted") { IsUnreadable = true };
        var staying = new Member("staying");
        var source = new ObservableRangeCollection<Member>(new[] { first, faulted, staying });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveWhere(member => member.Flag);
        var changes = new List<string>();
        query.CollectionChanged += (sender, e) => changes.Add($"{e.Action} new {e.NewStartingIndex} old {e.OldStartingIndex}");
        var equalsCalls = faulted.EqualsCalls;
        source.RemoveRange(0, 2);
        Assert.AreEqual(equalsCalls, faulted.EqualsCalls, "removing the faulted element compared it by its Equals");
        first.Flag = true;
        Assert.AreEqual(0, query.Count, "a change of an element whose place had left was taken");
        Assert.AreEqual(0, changes.Count, string.Join("; ", changes));
        staying.Flag = true;
        Assert.AreEqual(1, query.Count);
        Assert.AreSame(staying, query[0]);
    }
}
