namespace Epiforge.Extensions.Benchmarking;

/// <summary>
/// Prices a thousand standing observations which both follow a notifying value and defer an operand, by each of the three changes such an observation answers and by what building and disposing of them costs
/// </summary>
/// <remarks>
/// Each changing arm holds its own thousand observations over its own people, so that no arm's raises reach another's observations. Every change is undone by the next invocation and none moves an observation's value, so each arm is a thousand evaluations and no announcement: the deferred operand's source is a name exchanged for another as long, the followed member is a rank moved by one and back, and what is followed is a partner exchanged for another of the same rank, which moves a subscription as well as evaluating
/// </remarks>
[MemoryDiagnoser]
public class LinkingDeferredObservationBenchmarks
{
    const int observationCount = 1000;

    static readonly Expression<Func<BenchmarkPersonWithPartner, bool>> followingAndDeferring = person => person.Partner!.Rank > 0 && person.Name.Length > 1;

    BenchmarkPersonWithPartner[] builtPeople = null!;
    readonly IDisposable[] builtObservations = new IDisposable[observationCount];
    ExpressionObserver direct = null!;
    BenchmarkPersonWithPartner[] followedPartners = null!;
    BenchmarkPersonWithPartner[] namedPeople = null!;
    string[][] names = null!;
    readonly List<IDisposable> observations = [];
    BenchmarkPersonWithPartner[][] replacementPartners = null!;
    BenchmarkPersonWithPartner[] replacingPeople = null!;
    int step;
    int turn;

    static BenchmarkPersonWithPartner[] People()
    {
        var people = new BenchmarkPersonWithPartner[observationCount];
        for (var i = 0; i < observationCount; ++i)
            people[i] = new($"P{i}", i) { Partner = new($"Q{i}", i + 1) };
        return people;
    }

    [Benchmark]
    public void BuildAndDispose()
    {
        for (var i = 0; i < observationCount; ++i)
            builtObservations[i] = direct.Observe(followingAndDeferring, builtPeople[i]);
        for (var i = 0; i < observationCount; ++i)
            builtObservations[i].Dispose();
    }

    [Benchmark]
    public void ChangeTheDeferredOperandsSource()
    {
        var current = names[turn ^= 1];
        for (var i = 0; i < namedPeople.Length; ++i)
            namedPeople[i].Name = current[i];
    }

    [Benchmark]
    public void ChangeTheFollowedMember()
    {
        step = -step;
        for (var i = 0; i < followedPartners.Length; ++i)
            followedPartners[i].Rank += step;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var observation in observations)
            observation.Dispose();
        observations.Clear();
    }

    BenchmarkPersonWithPartner[] Observed()
    {
        var people = People();
        for (var i = 0; i < people.Length; ++i)
            observations.Add(direct.Observe(followingAndDeferring, people[i]));
        return people;
    }

    [Benchmark]
    public void ReplaceWhatIsFollowed()
    {
        var current = replacementPartners[turn ^= 1];
        for (var i = 0; i < replacingPeople.Length; ++i)
            replacingPeople[i].Partner = current[i];
    }

    [GlobalSetup]
    public void Setup()
    {
        direct = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        step = -1;
        turn = 0;
        builtPeople = People();
        namedPeople = Observed();
        names = [new string[observationCount], new string[observationCount]];
        for (var i = 0; i < observationCount; ++i)
        {
            names[0][i] = namedPeople[i].Name;
            names[1][i] = $"R{i}";
        }
        var followedPeople = Observed();
        followedPartners = new BenchmarkPersonWithPartner[observationCount];
        for (var i = 0; i < observationCount; ++i)
            followedPartners[i] = followedPeople[i].Partner!;
        replacingPeople = Observed();
        replacementPartners = [new BenchmarkPersonWithPartner[observationCount], new BenchmarkPersonWithPartner[observationCount]];
        for (var i = 0; i < observationCount; ++i)
        {
            replacementPartners[0][i] = replacingPeople[i].Partner!;
            replacementPartners[1][i] = new($"S{i}", i + 1);
        }
    }
}
