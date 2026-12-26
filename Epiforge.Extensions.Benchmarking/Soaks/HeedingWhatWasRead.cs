namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class HeedingWhatWasRead
{
    [Soak]
    [DataRow("observation", false)]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void WhatReadsAMemberOnlyAtTimesHoldsWhatItsElementsHoldOnceThreadsHaveStoppedChangingThem(string kind, bool observesElementsDirectly)
    {
        var pool = new Conditional[8];
        for (var i = 0; i < pool.Length; ++i)
            pool[i] = new();
        var source = new ObservableRangeCollection<Conditional>(pool);
        var collectionObserver = ElementObservation.Observer(observesElementsDirectly);
        using var sourceQuery = collectionObserver.ObserveReadOnlyList(source);
        var observations = kind == "observation" ? pool.Select(conditional => collectionObserver.ExpressionObserver.Observe(element => element.A && element.B, conditional)).ToArray() : [];
        var query = kind == "observation" ? null : Query(kind, sourceQuery);
        try
        {
            bool isRight()
            {
                switch (kind)
                {
                    case "observation":
                        for (var i = 0; i < pool.Length; ++i)
                            if (observations[i].Evaluation.Result != (pool[i].A && pool[i].B))
                                return false;
                        return true;
                    case "where":
                        return query!.Cast<Conditional>().SequenceEqual(source.Where(conditional => conditional.A && conditional.B));
                    case "select":
                        return query!.Cast<bool>().SequenceEqual(source.Select(conditional => conditional.A && conditional.B));
                    default:
                        var ordered = query!.Cast<Conditional>().ToList();
                        if (ordered.Count != source.Count)
                            return false;
                        for (var i = 1; i < ordered.Count; ++i)
                            if (ordered[i - 1].A && ordered[i - 1].B && !(ordered[i].A && ordered[i].B))
                                return false;
                        return true;
                }
            }
            var wrong = ElementObservationUnderChange.Wrong(4, random =>
            {
                var conditional = pool[random.Next(pool.Length)];
                if (random.Next(2) == 0)
                    conditional.A = random.Next(2) == 0;
                else
                    conditional.B = random.Next(2) == 0;
            }, () => Thread.SpinWait(20000), isRight);
            Assert.AreEqual(0, wrong, "what reads a member only at times did not hold what its elements held once nothing was changing");
        }
        finally
        {
            (query as IDisposable)?.Dispose();
            foreach (var observation in observations)
                observation.Dispose();
        }
    }
}
