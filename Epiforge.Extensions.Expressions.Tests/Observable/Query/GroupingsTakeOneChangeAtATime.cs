namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A handler told of a change of a group, or of a lookup, changes the source or a key while the grouping is part way through the change it tells of: the grouping finishes the one change before it takes the next, and so ends holding what one made afresh does
/// </summary>
[TestClass]
public class GroupingsTakeOneChangeAtATime
{
    /// <summary>
    /// A sequence which announces nothing, and once armed does something the next time an enumeration of it begins
    /// </summary>
    sealed class Sequence :
        IEnumerable<GroupingScene.Element>
    {
        internal Action? Next { get; set; }

        public IEnumerator<GroupingScene.Element> GetEnumerator()
        {
            var next = Next;
            Next = null;
            next?.Invoke();
            return Enumerable.Empty<GroupingScene.Element>().GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    const string grouping = "grouping";
    const string lookup = "lookup";

    [TestMethod]
    [DataRow(grouping, false, true)]
    [DataRow(grouping, true, true)]
    [DataRow(grouping, false, false)]
    [DataRow(lookup, false, true)]
    [DataRow(lookup, true, true)]
    [DataRow(lookup, false, false)]
    public void AnElementRemovedAsItsGroupTellsItLeft(string kind, bool direct, bool accelerated)
    {
        using var scene = new GroupingScene(kind, direct, accelerated);
        scene.Once(1, () => scene.Source.Remove(scene.A));
        scene.A.Rank = 2;
        scene.AssertAsAfresh("once the element which moved was removed");
        scene.AssertNothingIsLeft();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnElementRemovedAsALookupTellsOfItsNewGroup(bool direct)
    {
        using var scene = new GroupingScene(lookup, direct);
        var told = 0;
        ((INotifyDictionaryChanged<int, IObservableGrouping<int, GroupingScene.Element>>)scene.Groups).DictionaryChanged += (_, _) =>
        {
            ++told;
            scene.Source.Remove(scene.A);
        };
        scene.A.Rank = 3;
        Assert.AreEqual(1, told);
        scene.AssertAsAfresh("once the element of the new group was removed");
        scene.AssertNothingIsLeft();
    }

    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AnElementRemovedAsSeveralAreAdded(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        GroupingScene.Element x = new("x", 1), y = new("y", 2);
        scene.Once(1, () => scene.Source.Remove(y));
        scene.Source.AddRange([x, y]);
        scene.AssertAsAfresh("once one of those added was removed");
        scene.AssertNothingIsLeft();
        Assert.AreEqual(0, y.Handlers);
    }

    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AnElementAddedAsTheSourceIsEmptied(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        scene.Once(1, () => scene.Source.Add(new("x", 2)));
        scene.Source.RemoveRange(0, scene.Source.Count);
        scene.AssertAsAfresh("once an element was added to the emptied source");
        scene.AssertNothingIsLeft();
    }

    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AnElementOfALaterGroupRemovedAsTheSourceIsReset(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        scene.Once(1, () => scene.Source.Remove(scene.C));
        scene.Source.Reset([scene.B, scene.C]);
        scene.AssertAsAfresh("once an element of a later group was removed");
        scene.AssertNothingIsLeft();
    }

    [TestMethod]
    [DataRow(grouping, false, new[] { 1 })]
    [DataRow(grouping, true, new[] { 1 })]
    [DataRow(grouping, false, new[] { 3 })]
    [DataRow(grouping, true, new[] { 3, 4 })]
    [DataRow(grouping, false, new[] { 3, 1 })]
    [DataRow(grouping, true, new[] { 1, 3 })]
    [DataRow(lookup, false, new[] { 1 })]
    [DataRow(lookup, true, new[] { 1 })]
    [DataRow(lookup, false, new[] { 3 })]
    [DataRow(lookup, true, new[] { 3, 4 })]
    [DataRow(lookup, false, new[] { 3, 1 })]
    [DataRow(lookup, true, new[] { 1, 3 })]
    public void AKeyChangedAgainAsTheGroupItLeavesTells(string kind, bool direct, int[] again)
    {
        using var scene = new GroupingScene(kind, direct);
        scene.Once(1, () =>
        {
            foreach (var rank in again)
                scene.A.Rank = rank;
        });
        scene.A.Rank = 2;
        Assert.AreEqual(again[^1], scene.A.Rank);
        scene.AssertAsAfresh("once the key had changed again");
        scene.AssertNothingIsLeft();
    }

    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AKeyChangedOfAnElementWhichLeavesBeforeItIsTaken(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        scene.Once(1, () =>
        {
            scene.A.Rank = 3;
            scene.Source.Remove(scene.A);
            scene.A.Rank = 4;
        });
        scene.A.Rank = 2;
        scene.AssertAsAfresh("once the element whose key changed had left");
        scene.AssertNothingIsLeft();
    }

    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void HandlersNestedTwoDeep(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        var told = 0;
        scene.Group(1).CollectionChanged += (_, _) =>
        {
            switch (++told)
            {
                case 1:
                    scene.B.Rank = 2;
                    scene.Source.Add(new("x", 1));
                    break;
                case 2:
                    scene.Source.Remove(scene.B);
                    scene.C.Rank = 1;
                    break;
            }
        };
        scene.A.Rank = 2;
        Assert.IsTrue(told >= 2);
        scene.AssertAsAfresh("once a change made by the handler of a change made by a handler was taken");
        scene.AssertNothingIsLeft();
    }

    /// <summary>
    /// The handler which changes the source is one of a query over the groups, which passes on what a group tells
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AnElementRemovedAsAQueryOverTheGroupsTellsItLeft(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        using (var flattened = scene.Groups.ObserveSelectMany(group => group))
        {
            var done = false;
            flattened.CollectionChanged += (_, _) =>
            {
                if (done)
                    return;
                done = true;
                scene.Source.Remove(scene.A);
            };
            scene.A.Rank = 2;
            Assert.IsTrue(done);
            scene.AssertAsAfresh("once the element which moved was removed");
            Assert.AreEqual(GroupingScene.Names(scene.Source), GroupingScene.Names(flattened), "the query over the groups does not hold what the source does");
        }
        scene.AssertNothingIsLeft();
    }

    /// <summary>
    /// Until the change it is told of is finished, a handler reads the grouping without the change it made, and it and the handlers after it are told of the two in the order they were made
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AHandlerHearsOfItsOwnChangeAfterTheOneItWasToldOf(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        string? read = null;
        scene.Source.Add(new("x", 1));
        scene.Once(1, () =>
        {
            scene.Source.Remove(scene.B);
            read = GroupingScene.Names(scene.Group(1));
        });
        List<GroupingScene.Element> copy = [.. scene.Group(1)];
        List<string> told = [];
        scene.Group(1).CollectionChanged += (_, e) =>
        {
            told.Add(GroupingScene.Names(e.OldItems!.Cast<GroupingScene.Element>()));
            copy.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
        };
        scene.A.Rank = 2;
        Assert.AreEqual("bx", read);
        Assert.AreEqual("a b", string.Join(" ", told));
        Assert.AreEqual("x", GroupingScene.Names(copy));
        scene.AssertAsAfresh("once the handler's change was taken");
    }

    /// <summary>
    /// What throws part way through a change, after a handler made others, costs neither those nor any which comes later, and is reported once
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false, false)]
    [DataRow(grouping, true, false)]
    [DataRow(lookup, false, false)]
    [DataRow(lookup, true, false)]
    [DataRow(grouping, false, true)]
    [DataRow(grouping, true, true)]
    [DataRow(lookup, false, true)]
    [DataRow(lookup, true, true)]
    public void ChangesWaitingAsTheOneBeforeThemThrows(string kind, bool direct, bool ofAKey)
    {
        using var scene = new GroupingScene(kind, direct);
        var arrivingLast = new GroupingScene.Element("y", 2);
        scene.Once(1, () =>
        {
            scene.Source.Remove(scene.B);
            scene.D.Rank = 1;
            scene.Keys.Next = () => throw new InvalidOperationException("a comparer throws");
        });
        if (ofAKey)
            scene.A.Rank = 2;
        else
            scene.Source.AddRange([new("x", 1), arrivingLast]);
        Assert.AreEqual(1, scene.Reports.Count, string.Join(" ##### ", scene.Reports));
        Assert.IsInstanceOfType<InvalidOperationException>(scene.Reports[0]);
        Assert.IsFalse(scene.Group(1).Contains(scene.B), "the first change which waited was not taken");
        Assert.IsTrue(scene.Group(1).Contains(scene.D), "the second change which waited was not taken");
        if (ofAKey)
            scene.A.Rank = 3;
        else
            scene.Source.Remove(arrivingLast);
        scene.C.Rank = 1;
        scene.AssertAsAfresh("once changes after the one which threw were taken", 1);
        scene.AssertNothingIsLeft();
    }

    /// <summary>
    /// A handler which throws once it has changed the source costs neither its change nor any which comes later
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false)]
    [DataRow(grouping, true)]
    [DataRow(lookup, false)]
    [DataRow(lookup, true)]
    public void AHandlerWhichThrowsOnceItHasChangedTheSource(string kind, bool direct)
    {
        using var scene = new GroupingScene(kind, direct);
        scene.Once(1, () =>
        {
            scene.Source.Remove(scene.A);
            throw new InvalidOperationException("a handler throws");
        });
        scene.A.Rank = 2;
        scene.AssertAsAfresh("once the change of the handler which threw was taken", 1);
        scene.D.Rank = 1;
        scene.AssertAsAfresh("once a later change was taken", 1);
        scene.AssertNothingIsLeft();
    }

    /// <summary>
    /// An interrupt of the thread part way through a change, after a handler made another, has the grouping told everything its source holds, the change which waited included
    /// </summary>
    [TestMethodOnItsOwnThread]
    [DataRow(grouping, false, false)]
    [DataRow(grouping, true, false)]
    [DataRow(lookup, false, false)]
    [DataRow(lookup, true, false)]
    [DataRow(grouping, false, true)]
    [DataRow(grouping, true, true)]
    [DataRow(lookup, false, true)]
    [DataRow(lookup, true, true)]
    public void AChangeWaitingAsTheOneBeforeItIsInterrupted(string kind, bool direct, bool ofAKey)
    {
        using var scene = new GroupingScene(kind, direct);
        scene.Once(1, () =>
        {
            scene.Source.Remove(scene.B);
            scene.D.Rank = 1;
            scene.Keys.Next = () =>
            {
                Thread.CurrentThread.Interrupt();
                Thread.Sleep(Timeout.Infinite);
            };
        });
        if (ofAKey)
            scene.A.Rank = 2;
        else
            scene.Source.AddRange([new("x", 1), new("y", 2)]);
        Assert.ThrowsExactly<ThreadInterruptedException>(() => Thread.Sleep(1000));
        scene.AssertAsAfresh("once the change which was interrupted was made up for");
        scene.C.Rank = 1;
        scene.Source.Remove(scene.D);
        scene.AssertAsAfresh("once later changes were taken");
        scene.AssertNothingIsLeft();
    }

    /// <summary>
    /// A handler which lets go of the grouping with a change of its own waiting leaves nothing of it behind, whatever change it was told of, nothing more being taken by it
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false, "key")]
    [DataRow(grouping, true, "key")]
    [DataRow(lookup, false, "key")]
    [DataRow(lookup, true, "key")]
    [DataRow(grouping, false, "add")]
    [DataRow(grouping, true, "add")]
    [DataRow(lookup, false, "add")]
    [DataRow(lookup, true, "add")]
    [DataRow(grouping, false, "remove")]
    [DataRow(grouping, true, "remove")]
    [DataRow(lookup, false, "remove")]
    [DataRow(lookup, true, "remove")]
    [DataRow(grouping, false, "empty")]
    [DataRow(grouping, true, "empty")]
    [DataRow(lookup, false, "empty")]
    [DataRow(lookup, true, "empty")]
    [DataRow(grouping, false, "reset")]
    [DataRow(grouping, true, "reset")]
    [DataRow(lookup, false, "reset")]
    [DataRow(lookup, true, "reset")]
    public void AGroupingLetGoOfWithAChangeWaiting(string kind, bool direct, string change)
    {
        using var scene = new GroupingScene(kind, direct);
        GroupingScene.Element x = new("x", 1), y = new("y", 5), z = new("z", 6);
        var told = 0;
        var toldAfter = 0;
        var isLetGoOf = false;
        foreach (var group in scene.Groups.ToList())
            group.CollectionChanged += (_, _) =>
            {
                if (isLetGoOf)
                    ++toldAfter;
            };
        scene.Once(1, () =>
        {
            ++told;
            scene.Source.Add(z);
            scene.B.Rank = 7;
            scene.Groups.Dispose();
            isLetGoOf = true;
            scene.C.Rank = 8;
        });
        switch (change)
        {
            case "key":
                scene.A.Rank = 5;
                break;
            case "add":
                scene.Source.AddRange([x, y]);
                break;
            case "remove":
                scene.Source.Remove(scene.A);
                break;
            case "empty":
                scene.Source.RemoveRange(0, scene.Source.Count);
                break;
            default:
                scene.Source.Reset([scene.B, x, y]);
                break;
        }
        Assert.AreEqual(1, told);
        Assert.AreEqual(0, toldAfter, "a group told of a change after the grouping was let go of");
        Assert.AreEqual(0, scene.Reports.Count, string.Join(" ##### ", scene.Reports));
        scene.AssertNothingIsLeft();
        foreach (var element in new[] { x, y, z })
            Assert.AreEqual(0, element.Handlers, $"{element.Name} still has handlers of queries let go of");
    }

    /// <summary>
    /// A getter changes the key of an element read before it, as the grouping is built or takes several elements at once, which it takes once it has
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false, false)]
    [DataRow(grouping, true, false)]
    [DataRow(lookup, false, false)]
    [DataRow(lookup, true, false)]
    [DataRow(grouping, false, true)]
    [DataRow(grouping, true, true)]
    [DataRow(lookup, false, true)]
    [DataRow(lookup, true, true)]
    public void AKeyChangedByTheGetterOfALaterOne(string kind, bool direct, bool isBuilding)
    {
        GroupingScene.Element x = new("x", 1), y = new("y", 2);
        y.Reading = () =>
        {
            y.Reading = null;
            x.Rank = 2;
        };
        using var scene = isBuilding ? new GroupingScene(kind, direct, true, x, y) : new GroupingScene(kind, direct);
        if (!isBuilding)
            scene.Source.AddRange([x, y]);
        Assert.AreEqual(2, x.Rank);
        scene.AssertAsAfresh("once a getter had changed the key of an element read before");
        x.Rank = 1;
        scene.AssertAsAfresh("once that key had changed again");
        scene.AssertNothingIsLeft();
        Assert.AreEqual(0, x.Handlers + y.Handlers);
    }

    /// <summary>
    /// Reading the source again, as the grouping takes a reset or as one is left waiting, runs what changes the source: what was read has the change already, so that it is not taken again
    /// </summary>
    [TestMethod]
    [DataRow(grouping, false, false)]
    [DataRow(grouping, true, false)]
    [DataRow(lookup, false, false)]
    [DataRow(lookup, true, false)]
    [DataRow(grouping, false, true)]
    [DataRow(grouping, true, true)]
    [DataRow(lookup, false, true)]
    [DataRow(lookup, true, true)]
    public void AChangeMadeAsTheSourceIsReadAgain(string kind, bool direct, bool isWaiting)
    {
        GroupingScene.Element a = new("a", 1), b = new("b", 1), x = new("x", 2);
        var sequence = new Sequence();
        ObservableRangeCollection<GroupingScene.Element> list = new([a, b]);
        var observer = ElementObservation.Observer(direct);
        using var first = observer.ObserveEnumerable<GroupingScene.Element>(sequence);
        using var second = observer.ObserveReadOnlyList(list);
        using var both = first.ObserveConcat(second);
        using IObservableCollectionQuery<IObservableGrouping<int, GroupingScene.Element>> groups = kind == lookup ? both.ObserveToLookup(element => element.Rank) : both.ObserveGroupBy(element => element.Rank);
        void reset()
        {
            sequence.Next = () => list.Add(x);
            list.Reset([b]);
        }
        if (isWaiting)
        {
            var done = false;
            groups.Single(group => group.Key == 1).CollectionChanged += (_, _) =>
            {
                if (done)
                    return;
                done = true;
                reset();
            };
            a.Rank = 2;
        }
        else
            reset();
        Assert.IsNull(sequence.Next, "the source was not read again");
        Assert.AreEqual("bx", GroupingScene.Names(list));
        Assert.AreEqual("1:b 2:x", GroupingScene.Show(groups));
        list.Remove(x);
        Assert.AreEqual("1:b", GroupingScene.Show(groups));
    }
}
