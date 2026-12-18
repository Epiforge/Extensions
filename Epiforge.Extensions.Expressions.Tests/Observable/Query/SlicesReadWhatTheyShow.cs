namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A slice reads of its source only what it shows, however far into the source that lies, so that paging through a long query costs a page
/// </summary>
[TestClass]
public class SlicesReadWhatTheyShow
{
    const int elements = 20000;

    /// <summary>
    /// A list which announces nothing, so that a query over it keeps no copy, and which counts what is read of it
    /// </summary>
    sealed class Counting :
        IReadOnlyList<int>
    {
        public int this[int index]
        {
            get
            {
                ++Reads;
                return index;
            }
        }

        public int Count =>
            elements;

        public int Reads { get; set; }

        public IEnumerator<int> GetEnumerator()
        {
            for (var i = 0; i < elements; ++i)
                yield return this[i];
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    static readonly Dictionary<string, Func<IObservableCollectionQuery<int>, IObservableCollectionQuery<int>>> sources = new()
    {
        ["append"] = source => source.ObserveAppend(-1),
        ["cast"] = source => source.ObserveCast<int>(),
        ["concat"] = source => source.ObserveConcat(source),
        ["concat of filters"] = source => source.ObserveWhere(item => item >= 0).ObserveConcat(source.ObserveWhere(item => item > 1)),
        ["distinct"] = source => source.ObserveDistinct(),
        ["list"] = source => source,
        ["of type"] = source => source.ObserveOfType<int>(),
        ["order by"] = source => source.ObserveOrderBy(item => item),
        ["prepend"] = source => source.ObservePrepend(-1),
        ["select"] = source => source.ObserveSelect(item => item + 1),
        ["select many"] = source => source.ObserveSelectMany(item => new[] { item }),
        ["slice"] = source => source.ObserveSkip(1),
        ["where"] = source => source.ObserveWhere(item => item >= 0)
    };

    public static IEnumerable<object[]> SourceRows =>
        from source in sources.Keys from direct in new[] { true, false } select new object[] { source, direct };

    /// <summary>
    /// The last page of a list is read, and built over, by reading its elements and no others
    /// </summary>
    [TestMethod]
    [DataRow("append")]
    [DataRow("concat")]
    [DataRow("list")]
    [DataRow("prepend")]
    [DataRow("slice")]
    public void APageOfAListReadsItsElementsAlone(string source)
    {
        var counting = new Counting();
        using var list = ElementObservation.Observer(true).ObserveReadOnlyList(counting);
        using var over = sources[source](list);
        using var page = over.ObserveSlice((elements - 20)..(elements - 10));
        counting.Reads = 0;
        foreach (var _ in page)
        {
        }
        Assert.AreEqual(10, counting.Reads);
        using var built = page.ObserveSelect(item => item + 1);
        Assert.AreEqual(20, counting.Reads);
    }

    /// <summary>
    /// The last page of a query which keeps its contents is read without enumerating the query, which would have it keep a copy of them
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(SourceRows))]
    public void APageOfAQueryHasItCopyNothing(string source, bool direct)
    {
        using var list = ElementObservation.Observer(direct).ObserveReadOnlyList(new ObservableRangeCollection<int>(Enumerable.Range(0, elements)));
        using var over = sources[source](list);
        using var warm = over.ObserveSlice(1..3);
        Assert.AreEqual(2, warm.Count());
        using var page = over.ObserveSlice((elements - 20)..(elements - 10));
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var read = 0;
        foreach (var _ in page)
            ++read;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreEqual(10, read);
        Assert.IsTrue(allocated < 4096, $"reading a page allocated {allocated} bytes");
    }
}
