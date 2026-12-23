namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries tell equal tuples, pairs and disposable structures apart by what each holds, by fields which are kept where a program is compiled ahead of time; no row here is compiled so, so none shows what such a program would do without them, but the rows of what is kept fail without it
/// </summary>
[TestClass]
public class StructuresLookedInto
{
    /// <summary>
    /// Something disposable which is equal to every other of its kind
    /// </summary>
    public sealed class Resource :
        IDisposable
    {
        public int Disposals { get; private set; }

        public void Dispose() =>
            ++Disposals;

        public override bool Equals(object? obj) =>
            obj is Resource;

        public override int GetHashCode() =>
            0;
    }

    public sealed class Owner(Resource resource) :
        INotifyPropertyChanged
    {
        public Resource Resource
        {
            get => resource;
            set
            {
                resource = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Resource)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>
    /// A disposable structure holding a value of a type, equal to every other of its kind
    /// </summary>
    public readonly struct Holder<T>(T value) :
        IDisposable
    {
        public T Value { get; } = value;

        public void Dispose()
        {
        }

        public override bool Equals(object? obj) =>
            obj is Holder<T>;

        public override int GetHashCode() =>
            0;
    }

    static void AssertDistinctShowsTheOneLeft<T>(bool observesElementsDirectly, T first, T second, Func<T, T, bool> isSame)
    {
        var source = new ObservableRangeCollection<T>([first, second]);
        using var sourceQuery = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })).ObserveReadOnlyList(source);
        using var distinct = sourceQuery.ObserveDistinct();
        source.RemoveAt(0);
        Assert.AreEqual(1, distinct.Count);
        Assert.IsTrue(isSame(distinct[0], second), "the one which left the source is still shown");
    }

    static void AssertHolderIsToldApart<T>(T first, T second)
    {
        foreach (var observesElementsDirectly in new[] { false, true })
        {
            AssertDistinctShowsTheOneLeft(observesElementsDirectly, new Holder<T>(first), new Holder<T>(second), static (x, y) => EqualityComparer<T>.Default.Equals(x.Value, y.Value));
            AssertDistinctShowsTheOneLeft<Holder<T>?>(observesElementsDirectly, new Holder<T>(first), new Holder<T>(second), static (x, y) => EqualityComparer<T>.Default.Equals(x!.Value.Value, y!.Value.Value));
        }
    }

    static void AssertHolderIsShown<T>(bool observesElementsDirectly, Expression<Func<Owner, T>> hold, Func<T, Resource> within)
    {
        var holder = hold.Compile();
        AssertDistinctShowsTheOneLeft(observesElementsDirectly, holder(new Owner(new Resource())), holder(new Owner(new Resource())), (x, y) => ReferenceEquals(within(x), within(y)));
        var owner = new Owner(new Resource());
        using var sourceQuery = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly })).ObserveReadOnlyList(new ObservableRangeCollection<Owner>([owner]));
        using var select = sourceQuery.ObserveSelect(hold);
        var before = owner.Resource;
        var given = new Resource();
        owner.Resource = given;
        Assert.AreSame(observesElementsDirectly ? given : before, within(select[0]));
    }

    /// <summary>
    /// The fields of every tuple and of a pair are named among those trimming is to keep
    /// </summary>
    [TestMethod]
    [DataRow(typeof(KeyValuePair<,>), DynamicallyAccessedMemberTypes.NonPublicFields)]
    [DataRow(typeof(ValueTuple<>), DynamicallyAccessedMemberTypes.PublicFields)]
    [DataRow(typeof(ValueTuple<,>), DynamicallyAccessedMemberTypes.PublicFields)]
    [DataRow(typeof(ValueTuple<,,>), DynamicallyAccessedMemberTypes.PublicFields)]
    [DataRow(typeof(ValueTuple<,,,>), DynamicallyAccessedMemberTypes.PublicFields)]
    [DataRow(typeof(ValueTuple<,,,,>), DynamicallyAccessedMemberTypes.PublicFields)]
    [DataRow(typeof(ValueTuple<,,,,,>), DynamicallyAccessedMemberTypes.PublicFields)]
    [DataRow(typeof(ValueTuple<,,,,,,>), DynamicallyAccessedMemberTypes.PublicFields)]
    [DataRow(typeof(ValueTuple<,,,,,,,>), DynamicallyAccessedMemberTypes.PublicFields)]
    public void TheFieldsOfATupleOrAPairAreKept(Type type, DynamicallyAccessedMemberTypes fields)
    {
        Assert.AreEqual(fields == DynamicallyAccessedMemberTypes.PublicFields, type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Length == 0, "the fields are not of the kind the row is for");
        var kept = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.StructureFields")?.GetMethod("Of", BindingFlags.Static | BindingFlags.NonPublic)?.GetCustomAttributes<DynamicDependencyAttribute>() ?? [];
        Assert.IsTrue(kept.Any(dependency => dependency.Type == type && dependency.MemberTypes.HasFlag(fields)), $"the fields of {type} are not kept");
    }

    /// <summary>
    /// A distinct shows the tuple or pair left in the source and not the equal one which left; a projection observing its elements itself shows the one holding the object given, and any other keeps the equal one it held
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATupleOrAPairIsToldApartByTheObjectItHolds(bool observesElementsDirectly)
    {
        AssertHolderIsShown(observesElementsDirectly, owner => new ValueTuple<Resource>(owner.Resource), holder => holder.Item1);
        AssertHolderIsShown(observesElementsDirectly, owner => new ValueTuple<int, Resource>(1, owner.Resource), holder => holder.Item2);
        AssertHolderIsShown(observesElementsDirectly, owner => new ValueTuple<int, int, int, int, int, int, int, ValueTuple<Resource>>(1, 2, 3, 4, 5, 6, 7, new ValueTuple<Resource>(owner.Resource)), holder => holder.Rest.Item1);
        AssertHolderIsShown(observesElementsDirectly, owner => new KeyValuePair<int, Resource>(1, owner.Resource), holder => holder.Value);
        AssertHolderIsShown(observesElementsDirectly, owner => (KeyValuePair<int, Resource>?)new KeyValuePair<int, Resource>(1, owner.Resource), holder => holder!.Value.Value);
        AssertHolderIsShown(observesElementsDirectly, owner => new ValueTuple<int, KeyValuePair<int, Resource>>(1, new KeyValuePair<int, Resource>(1, owner.Resource)), holder => holder.Item2.Value);
        AssertHolderIsShown(observesElementsDirectly, owner => new KeyValuePair<int, ValueTuple<int, Resource>>(1, new ValueTuple<int, Resource>(1, owner.Resource)), holder => holder.Value.Item2);
    }

    /// <summary>
    /// Equal disposable structures are told apart by a value of any primitive type, of an enumeration, of a nullable one or by a reference
    /// </summary>
    [TestMethod]
    public void ADisposableStructureIsToldApartByAnyPrimitiveItHolds()
    {
        AssertHolderIsToldApart(false, true);
        AssertHolderIsToldApart((byte)1, (byte)2);
        AssertHolderIsToldApart('a', 'b');
        AssertHolderIsToldApart(1D, double.NaN);
        AssertHolderIsToldApart((short)1, (short)2);
        AssertHolderIsToldApart(1, 2);
        AssertHolderIsToldApart(1L, 2L);
        AssertHolderIsToldApart((sbyte)1, (sbyte)2);
        AssertHolderIsToldApart(1F, float.NaN);
        AssertHolderIsToldApart((ushort)1, (ushort)2);
        AssertHolderIsToldApart(1U, 2U);
        AssertHolderIsToldApart(1UL, 2UL);
        AssertHolderIsToldApart((nint)1, (nint)2);
        AssertHolderIsToldApart((nuint)1, (nuint)2);
        AssertHolderIsToldApart(DayOfWeek.Monday, DayOfWeek.Tuesday);
        AssertHolderIsToldApart<int?>(1, null);
        AssertHolderIsToldApart<int?>(1, 2);
        AssertHolderIsToldApart("a", "b");
    }
}
