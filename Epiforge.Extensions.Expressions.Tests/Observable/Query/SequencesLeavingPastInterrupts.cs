namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A sequence leaving a flattening as its source changes, whose taking off of the flattening's handler an interrupt of the changing thread ends, is heard by the flattening as one which never left is when it comes back, and not at all once the flattening is let go of
/// </summary>
[TestClass]
public class SequencesLeavingPastInterrupts
{
    /// <summary>
    /// A sequence which counts the handlers it has and, when told to, has the thread taking one off interrupted before it does
    /// </summary>
    sealed class Sequence(IEnumerable<int> items) :
        ObservableRangeCollection<int>(items)
    {
        readonly List<NotifyCollectionChangedEventHandler> handlers = [];

        public bool InterruptsItsNextRemoval { get; set; }

        public int Handlers
        {
            get
            {
                lock (handlers)
                    return handlers.Count;
            }
        }

        public override event NotifyCollectionChangedEventHandler? CollectionChanged
        {
            add
            {
                base.CollectionChanged += value;
                lock (handlers)
                    handlers.Add(value!);
            }
            remove
            {
                if (InterruptsItsNextRemoval)
                {
                    InterruptsItsNextRemoval = false;
                    Thread.CurrentThread.Interrupt();
                    Thread.Sleep(Timeout.Infinite);
                }
                base.CollectionChanged -= value;
                lock (handlers)
                    handlers.Remove(value!);
            }
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ASequenceWhoseLeavingAnInterruptEndsIsHeardAsAnyOtherOnceItComesBackAndNotOnceLetGoOf(bool observesElementsDirectly, bool resets)
    {
        var sequences = new[] { new Sequence([1]), new Sequence([2]), new Sequence([3]) };
        var source = new ObservableRangeCollection<Sequence>(sequences);
        var observer = ElementObservation.Observer(observesElementsDirectly);
        var root = observer.ObserveReadOnlyList(source);
        var flattened = root.ObserveSelectMany(sequence => sequence);
        sequences[0].InterruptsItsNextRemoval = true;
        var (threw, met) = InterruptedPlays.OnAThread(() =>
        {
            if (resets)
                source.Reset([sequences[1], sequences[2]]);
            else
                source.RemoveAt(0);
        });
        Assert.IsNull(threw, $"the change threw {threw}");
        Assert.IsTrue(met, "the interrupt was lost");
        Assert.AreEqual(2, flattened.Count);
        source.Add(sequences[0]);
        sequences[0].Add(77);
        Assert.AreEqual(sequences[1].Handlers, sequences[0].Handlers, "the sequence which came back has not the handlers one which never left has");
        CollectionAssert.AreEqual(source.SelectMany(sequence => sequence).ToArray(), flattened.ToArray(), $"the flattening holds {string.Join(",", flattened)}");
        flattened.Dispose();
        root.Dispose();
        using (var other = observer.ObserveReadOnlyList<int>([1]))
            Assert.AreEqual(1, other.Count);
        Assert.AreEqual("0,0,0", string.Join(",", sequences.Select(sequence => sequence.Handlers)), "a sequence keeps a handler of the flattening let go of");
    }
}
