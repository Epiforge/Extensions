namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a flattening allocates for its copy of a large sequence as elements arrive in it, measured from a sequence with room of its own for them, so that what is counted is the flattening's
/// </summary>
[TestClass]
public class FlattenedSequenceCopies
{
    const int large = 100_000;
    const long largeSize = large * 8L;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALargeSequenceWhichOutgrowsItsRoomDoesNotDouble(bool replaces)
    {
        var sequence = new ObservableRangeCollection<string>(Enumerable.Repeat("held", large - 1));
        sequence.Add("held");
        using var source = new CollectionObserver().ObserveReadOnlyList(new[] { sequence });
        using var query = source.ObserveSelectMany(inner => inner);
        var most = 0L;
        for (var i = 0; i < 10; ++i)
        {
            var arriving = Enumerable.Repeat("arriving", large / 100).ToList();
            var before = GC.GetAllocatedBytesForCurrentThread();
            if (replaces)
                sequence.ReplaceRange(sequence.Count - 1, 1, arriving);
            else
                sequence.AddRange(arriving);
            most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        CollectionAssert.AreEqual(sequence, query.ToList());
        Assert.IsTrue(most < largeSize * 8 / 5, $"a change allocated {most:N0} B");
    }
}
