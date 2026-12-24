namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Another thread changes the source or a key while a thread is telling of a change a grouping took, or just as it ends with nothing left waiting: the other thread's change is taken before the call which made it returns, and neither thread comes to wait for good
/// </summary>
[TestClass]
[DoNotParallelize]
public class GroupingsTakeOneChangeOfManyThreadsAtATime
{
    const string grouping = "grouping";
    const string lookup = "lookup";
    static readonly TimeSpan limit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Has another thread make a change, and waits until it has or is waiting for the calling thread to end its own
    /// </summary>
    sealed class Other
    {
        internal Other(Action change) =>
            thread = new(() =>
            {
                try
                {
                    change();
                    HasReturned = true;
                }
                catch (Exception ex)
                {
                    thrown = ex;
                }
            })
            { IsBackground = true };

        volatile bool hasReturned;
        readonly Thread thread;
        volatile Exception? thrown;

        internal bool HasReturned
        {
            get => hasReturned;
            private set => hasReturned = value;
        }

        internal bool BeginAndHaveWait()
        {
            thread.Start();
            return SpinWait.SpinUntil(() => HasReturned || thrown is not null || (thread.ThreadState & ThreadState.WaitSleepJoin) != 0, limit) && !HasReturned && thrown is null;
        }

        internal void AssertEnded()
        {
            Assert.IsTrue(thread.Join(limit), "the other thread never came to an end");
            Assert.IsNull(thrown, $"{thrown}");
        }
    }

    static void Run(Action play)
    {
        var playing = new Other(play);
        _ = playing.BeginAndHaveWait();
        playing.AssertEnded();
    }

    /// <summary>
    /// The other thread's change arrives as a group tells of an element which left it, the handler then making a change of its own, which waits
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false, true)]
    [DataRow(grouping, true, true)]
    [DataRow(lookup, false, true)]
    [DataRow(lookup, true, true)]
    [DataRow(grouping, false, false)]
    [DataRow(grouping, true, false)]
    [DataRow(lookup, false, false)]
    [DataRow(lookup, true, false)]
    public void AChangeOfAnotherThreadArrivingAsAGroupTells(string kind, bool direct, bool ofAKey) =>
        Run(() =>
        {
            using var scene = new GroupingScene(kind, direct);
            var other = new Other(() =>
            {
                if (ofAKey)
                    scene.C.Rank = 5;
                else
                    scene.Source.Add(new("x", 5));
            });
            var hadToWait = false;
            scene.Once(1, () =>
            {
                hadToWait = other.BeginAndHaveWait();
                if (ofAKey)
                    scene.Source.Remove(scene.A);
                else
                    scene.A.Rank = 3;
            });
            scene.A.Rank = 2;
            other.AssertEnded();
            Assert.IsTrue(hadToWait, "the other thread's change returned before it was taken");
            scene.AssertAsAfresh("once both threads had ended");
            scene.B.Rank = 2;
            scene.AssertAsAfresh("once a later change was taken");
            scene.AssertNothingIsLeft();
        });

    /// <summary>
    /// The other thread's change arrives as the grouping tells of the last thing the change did, once nothing waits to be taken any longer
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false, true)]
    [DataRow(grouping, true, true)]
    [DataRow(lookup, false, true)]
    [DataRow(lookup, true, true)]
    [DataRow(grouping, false, false)]
    [DataRow(grouping, true, false)]
    [DataRow(lookup, false, false)]
    [DataRow(lookup, true, false)]
    public void AChangeOfAnotherThreadArrivingAsTheLastIsTold(string kind, bool direct, bool ofAKey) =>
        Run(() =>
        {
            using var scene = new GroupingScene(kind, direct);
            var other = new Other(() =>
            {
                if (ofAKey)
                    scene.C.Rank = 1;
                else
                    scene.Source.Add(new("x", 1));
            });
            scene.Once(1, () => scene.B.Rank = 6);
            var hadToWait = false;
            var told = 0;
            scene.Groups.CollectionChanged += (_, e) =>
            {
                if (e.NewItems?[0] is IObservableGrouping<int, GroupingScene.Element> { Key: 6 } && ++told == 1)
                    hadToWait = other.BeginAndHaveWait();
            };
            scene.A.Rank = 5;
            other.AssertEnded();
            Assert.AreEqual(1, told);
            Assert.IsTrue(hadToWait, "the other thread's change returned before it was taken");
            scene.AssertAsAfresh("once both threads had ended");
            scene.D.Rank = 1;
            scene.AssertAsAfresh("once a later change was taken");
            scene.AssertNothingIsLeft();
        });

    /// <summary>
    /// A handler told of a key resets the source, and by the time the reset, which waited, is taken, another thread is part way through a change of the source, which can be read already but has yet to be numbered: the reset brings what the source held as it was reset, and the other thread's change is taken once
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AnotherThreadChangesTheSourceAsAResetWaits(string kind, bool direct) =>
        Run(() =>
        {
            var numbering = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams")!.GetField("Numbering", BindingFlags.Static | BindingFlags.NonPublic)!;
            GroupingScene.Element a = new("a", 1), b = new("b", 1), c = new("c", 2), x = new("x", 2);
            ObservableRangeCollection<GroupingScene.Element> first = new([a, b]), second = new([c]);
            var observer = ElementObservation.Observer(direct);
            using var firstQuery = observer.ObserveReadOnlyList(first);
            using var secondQuery = observer.ObserveReadOnlyList(second);
            using var both = firstQuery.ObserveConcat(secondQuery);
            using IObservableCollectionQuery<IObservableGrouping<int, GroupingScene.Element>> groups = kind == lookup ? both.ObserveToLookup(element => element.Rank) : both.ObserveGroupBy(element => element.Rank);
            using var isPartWay = new ManualResetEventSlim();
            using var isTaken = new ManualResetEventSlim();
            var other = new Thread(() => second.Add(x)) { IsBackground = true };
            var met = false;
            var reset = 0;
            both.CollectionChanged += (_, e) => reset += e.Action is NotifyCollectionChangedAction.Reset ? 1 : 0;
            numbering.SetValue(null, (Action<object>)(_ =>
            {
                if (Thread.CurrentThread != other)
                    return;
                isPartWay.Set();
                isTaken.Wait(TimeSpan.FromSeconds(5));
            }));
            try
            {
                var done = false;
                groups.Single(group => group.Key == 1).CollectionChanged += (_, _) =>
                {
                    if (done)
                        return;
                    done = true;
                    first.Reset([b]);
                    other.Start();
                    met = isPartWay.Wait(limit);
                };
                a.Rank = 2;
                isTaken.Set();
                Assert.IsTrue(other.Join(limit), "the other thread never came to an end");
            }
            finally
            {
                numbering.SetValue(null, null);
            }
            Assert.IsTrue(met, "the other thread was never part way through its change as the reset waited");
            Assert.AreEqual(1, reset, "the handler's change did not reach the grouping as a reset");
            Assert.AreEqual("1:b 2:cx", GroupingScene.Show(groups));
            b.Rank = 2;
            Assert.AreEqual("2:bcx", GroupingScene.Show(groups));
        });
}
