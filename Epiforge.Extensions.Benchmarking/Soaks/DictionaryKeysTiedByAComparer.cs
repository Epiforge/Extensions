namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class DictionaryKeysTiedByAComparer
{
    /// <summary>
    /// Threads write one entry in different spellings at once, after which each answer is a pair the dictionary holds, whichever spelling of its key it has
    /// </summary>
    [Soak]
    public void WritersOfOneEntryInDifferentSpellingsLeaveAnswersTheDictionaryHolds()
    {
        string[] spellings = ["beta", "BETA", "Beta", "bETA"];
        const int writes = 500;
        for (var round = 0; round < 20; ++round)
        {
            var source = new ObservableConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            source["beta"] = -1;
            if (round % 2 is 1)
                source["Z"] = -2;
            using var sourceQuery = CollectionObserverHelpers.Create().ObserveReadOnlyDictionary(source);
            var queries = kinds.Select(kind => (Kind: kind, Query: Observe(sourceQuery, kind, StringComparer.Ordinal))).ToList();
            var thrown = new ConcurrentQueue<Exception>();
            using var start = new Barrier(spellings.Length);
            var writers = Enumerable.Range(0, spellings.Length).Select(writer => new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    for (var write = 0; write < writes; ++write)
                        source[spellings[(writer + write) % spellings.Length]] = writer * writes + write;
                }
                catch (Exception ex)
                {
                    thrown.Enqueue(ex);
                }
            })).ToList();
            writers.ForEach(writer => writer.Start());
            writers.ForEach(writer => writer.Join());
            Assert.IsTrue(thrown.IsEmpty, string.Join(Environment.NewLine, thrown));
            foreach (var (kind, query) in queries)
            {
                var (fault, (key, value)) = query.Evaluation;
                Assert.IsNull(fault, $"round {round}, {kind}");
                Assert.IsTrue(source.TryGetValue(key, out var held), $"round {round}, {kind} yields {key}");
                Assert.AreEqual(held, value, $"round {round}, {kind} yields {key}");
                query.Dispose();
            }
        }
    }
}
