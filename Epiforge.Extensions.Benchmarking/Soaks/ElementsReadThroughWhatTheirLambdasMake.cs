namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ElementsReadThroughWhatTheirLambdasMake
{
    /// <summary>
    /// One thread changes the source while another changes the elements, the arms they take and their traits: at rest the query is right, and no value is read once disposed of, held for an element which reads none, or disposed of twice
    /// </summary>
    [Soak]
    [DataRow("where", "owner by type")]
    [DataRow("select", "owner by type")]
    [DataRow("order by", "owner by type")]
    [DataRow("where", "owner by flag")]
    [DataRow("select", "owner by flag")]
    [DataRow("order by", "owner by flag")]
    [DataRow("where", "contents")]
    [DataRow("select", "contents")]
    [DataRow("order by", "contents")]
    public void TwoThreadsLeaveAQueryReadThroughWhatItsLambdaMakesRight(string kind, string shape)
    {
        var changedWhileTheSourceWas = 0;
        for (var seed = 1; seed <= 25; ++seed)
        {
            var isSourceDone = false;
            var pool = Enumerable.Range(0, 8).Select(i => i % 4 == 3 ? MakeOwner(shape, $"s{i}", i * 10) : Make(shape, $"s{i}", i * 10)).ToArray();
            using var play = new Play(kind, shape, pool[..5]);
            play.Build();
            using var start = new Barrier(2);
            void ChangeSource()
            {
                var random = new Random(seed);
                start.SignalAndWait();
                for (var i = 0; i < 300; ++i)
                    switch (random.Next(8))
                    {
                        case 0 or 1 or 2 when play.Source.Count < 12:
                            play.Source.Insert(random.Next(play.Source.Count + 1), pool[random.Next(pool.Length)]);
                            break;
                        case 3 or 4 when play.Source.Count > 0:
                            play.Source.RemoveAt(random.Next(play.Source.Count));
                            break;
                        case 5 when play.Source.Count > 0:
                            play.Source[random.Next(play.Source.Count)] = pool[random.Next(pool.Length)];
                            break;
                        case 6 when play.Source.Count > 1:
                            play.Source.Move(random.Next(play.Source.Count), random.Next(play.Source.Count));
                            break;
                        case 7 when random.Next(5) == 0:
                            play.Source.Reset([.. Enumerable.Range(0, random.Next(6)).Select(_ => pool[random.Next(pool.Length)])]);
                            break;
                    }
            }
            void ChangeElements()
            {
                var random = new Random(~seed);
                start.SignalAndWait();
                for (var after = 0; after < 50;)
                {
                    if (Volatile.Read(ref isSourceDone))
                        ++after;
                    else
                        ++changedWhileTheSourceWas;
                    var subject = pool[random.Next(pool.Length)];
                    switch (random.Next(4))
                    {
                        case 0:
                            subject.IsOwner = !subject.IsOwner;
                            break;
                        case 1:
                            subject.Own = random.Next(100);
                            break;
                        case 2:
                            subject.Start = random.Next(3);
                            break;
                        default:
                            subject.Trait = random.Next(100);
                            break;
                    }
                }
            }
            var changing = Task.Factory.StartNew(ChangeElements, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            try
            {
                ChangeSource();
            }
            finally
            {
                Volatile.Write(ref isSourceDone, true);
            }
            Assert.IsTrue(changing.Wait(TimeSpan.FromSeconds(60)), $"seed {seed}: the elements' thread never finished");
            play.AssertIsRight($"at rest, seed {seed}");
            play.Dispose();
            play.Reckoner.AssertHeld([], $"once the query is disposed of, seed {seed}");
        }
        Assert.IsTrue(changedWhileTheSourceWas > 25 * 20, $"the elements were changed only {changedWhileTheSourceWas} times while the source was, so this row does not try what it is for");
    }
}
