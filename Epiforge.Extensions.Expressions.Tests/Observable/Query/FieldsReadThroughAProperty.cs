namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A field read through a property of something captured is pinned by each element, and by each observation, as it first reads it, though others read it before it was assigned, as a field of the captured object itself is
/// </summary>
[TestClass]
public class FieldsReadThroughAProperty
{
    public abstract class Notifier :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public sealed class Holder
    {
        public readonly int Size = 3;
        public int Threshold;
    }

    public sealed class Scene(Holder holder) :
        Notifier
    {
        Holder holder = holder;

        public int Reads { get; set; }

        public Holder Holder
        {
            get
            {
                ++Reads;
                return holder;
            }
            set => Set(ref holder, value);
        }

        public int Subscribers { get; private set; }
    }

    public sealed class Element(string name, int rank, bool isUsed = true) :
        Notifier
    {
        bool isUsed = isUsed;
        int rank = rank;

        public bool IsUsed
        {
            get => isUsed;
            set => Set(ref isUsed, value);
        }

        public int Rank
        {
            get => rank;
            set => Set(ref rank, value);
        }

        public override string ToString() =>
            name;
    }

    static ExpressionObserverOptions Options(string mode) =>
        new() { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };

    [ThreadStatic]
    static int Doublings;

    static int Doubled(int size)
    {
        ++Doublings;
        return 2 * size;
    }

    /// <summary>
    /// An element which arrives after the field was assigned is compared with what it is then, and those which read it before with what it was
    /// </summary>
    [TestMethod]
    [DataRow("accelerated")]
    [DataRow("direct")]
    public void AnArrivalReadsTheFieldAsItIsThen(string mode)
    {
        var holder = new Holder { Threshold = 5 };
        var scene = new Scene(holder);
        var first = new Element("first", 7);
        var elements = new ObservableRangeCollection<Element>([first]);
        using var source = new CollectionObserver(new ExpressionObserver(Options(mode))).ObserveReadOnlyList(elements);
        using var filter = source.ObserveWhere(element => element.Rank > scene.Holder.Threshold);
        using var projection = source.ObserveSelect(element => element.Rank * 100 + scene.Holder.Threshold);
        using var ordering = source.ObserveOrderBy(element => element.Rank % 7 * 100 + scene.Holder.Threshold);
        ElementObservation.AssertObserves(filter, mode == "direct");
        ElementObservation.AssertObserves(projection, mode == "direct");
        holder.Threshold = 10;
        elements.Insert(0, new Element("second", 7));
        Assert.AreEqual("first", string.Join(",", filter));
        Assert.AreEqual("710,705", string.Join(",", projection));
        Assert.AreEqual("first,second", string.Join(",", ordering));
        first.Rank = 14;
        Assert.AreEqual("710,1405", string.Join(",", projection), "the first did not keep what it read");
    }

    /// <summary>
    /// An element which first reaches the field after it was assigned is compared with what it is then
    /// </summary>
    [TestMethod]
    [DataRow("accelerated")]
    [DataRow("direct")]
    public void AnElementWhichFirstReachesTheFieldLaterReadsItAsItIsThen(string mode)
    {
        var holder = new Holder { Threshold = 5 };
        var scene = new Scene(holder);
        var later = new Element("later", 7, false);
        using var source = new CollectionObserver(new ExpressionObserver(Options(mode))).ObserveReadOnlyList(new ObservableRangeCollection<Element>([new Element("first", 7), later]));
        using var query = source.ObserveWhere(element => element.IsUsed && element.Rank > scene.Holder.Threshold);
        ElementObservation.AssertObserves(query, mode == "direct");
        holder.Threshold = 10;
        later.IsUsed = true;
        Assert.AreEqual("first", string.Join(",", query));
    }

    /// <summary>
    /// An element which comes to read something beyond itself within an operand keeps the field as it first read it
    /// </summary>
    [TestMethod]
    [DataRow("accelerated")]
    [DataRow("direct")]
    public void AnElementWhichComesToReadBeyondItselfKeepsTheFieldAsItFirstReadIt(string mode)
    {
        var holder = new Holder { Threshold = 5 };
        var scene = new Scene(holder);
        ObservableCollection<int> numbers = [1];
        var only = new Element("only", 100, false);
        using var source = new CollectionObserver(new ExpressionObserver(Options(mode))).ObserveReadOnlyList(new ObservableRangeCollection<Element>([only]));
        using var query = source.ObserveSelect(element => element.Rank + scene.Holder.Threshold + (element.IsUsed ? numbers[element.Rank % 1] : 0));
        Assert.AreEqual(105, query.Single());
        holder.Threshold = 10;
        only.IsUsed = true;
        Assert.AreEqual(106, query.Single());
    }

    /// <summary>
    /// An observation made after the field was assigned gives what it is then, though another of the same expression still gives what it was
    /// </summary>
    [TestMethod]
    [DataRow("accelerated")]
    public void AnObservationReadsTheFieldAsItIsThen(string mode)
    {
        var holder = new Holder { Threshold = 5 };
        var scene = new Scene(holder);
        var observer = new ExpressionObserver(Options(mode));
        Expression<Func<Element, int>> sum = element => element.Rank + scene.Holder.Threshold;
        using var first = observer.Observe(sum, new Element("first", 100));
        holder.Threshold = 10;
        using var second = observer.Observe(sum, new Element("second", 200));
        Assert.AreEqual(105, first.Evaluation.Result);
        Assert.AreEqual(210, second.Evaluation.Result);
    }

    /// <summary>
    /// Replacing what the field is read through has every element read the new one's, and only then
    /// </summary>
    [TestMethod]
    [DataRow("accelerated")]
    [DataRow("direct")]
    public void ReplacingWhatTheFieldIsReadThroughHasEveryElementReadTheNewOnes(string mode)
    {
        var scene = new Scene(new Holder { Threshold = 5 });
        using var source = new CollectionObserver(new ExpressionObserver(Options(mode))).ObserveReadOnlyList(new ObservableRangeCollection<Element>([new Element("first", 100), new Element("second", 200)]));
        using var query = source.ObserveSelect(element => element.Rank + scene.Holder.Threshold);
        ElementObservation.AssertObserves(query, mode == "direct");
        scene.Holder = new Holder { Threshold = 7 };
        Assert.AreEqual("107,207", string.Join(",", query));
    }

    /// <summary>
    /// A field its object is built with is the same whoever reads it, so a subexpression which reads one is still evaluated once for every element
    /// </summary>
    [TestMethod]
    public void ASubexpressionReadingAFieldWhichCannotChangeIsEvaluatedOnceForEveryElement()
    {
        var scene = new Scene(new Holder { Threshold = 5 });
        using var source = new CollectionObserver(new ExpressionObserver(Options("direct"))).ObserveReadOnlyList(new ObservableRangeCollection<Element>(Enumerable.Range(0, 50).Select(i => new Element($"{i}", i))));
        using var query = source.ObserveSelect(element => element.Rank + Doubled(scene.Holder.Size));
        ElementObservation.AssertObserves(query, true);
        Doublings = 0;
        scene.Holder = new Holder { Threshold = 7 };
        Assert.AreEqual(1, Doublings);
    }

    /// <summary>
    /// What the field is read through is still read once for every element a change of it reaches
    /// </summary>
    [TestMethod]
    public void WhatTheFieldIsReadThroughIsReadOnceForEveryElement()
    {
        var scene = new Scene(new Holder { Threshold = 5 });
        using var source = new CollectionObserver(new ExpressionObserver(Options("direct"))).ObserveReadOnlyList(new ObservableRangeCollection<Element>(Enumerable.Range(0, 50).Select(i => new Element($"{i}", i))));
        using var query = source.ObserveSelect(element => element.Rank + scene.Holder.Threshold);
        ElementObservation.AssertObserves(query, true);
        scene.Reads = 0;
        scene.Holder = new Holder { Threshold = 7 };
        Assert.AreEqual(1, scene.Reads);
    }
}