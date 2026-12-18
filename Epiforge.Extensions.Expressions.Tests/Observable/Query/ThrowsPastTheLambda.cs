namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query observing its elements itself whose evaluation of an arriving unit ends past the lambda in a throw lets go of what the arrival took and keeps the base it had, so that the base's parts are let go of exactly once
/// </summary>
[TestClass]
[DoNotParallelize]
public class ThrowsPastTheLambda
{
    public sealed class Holder :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int adds;
        int removes;
        int value;

        public int Adds =>
            Volatile.Read(ref adds);

        public int Removes =>
            Volatile.Read(ref removes);

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                Interlocked.Increment(ref adds);
                handlers += value;
            }
            remove
            {
                Interlocked.Increment(ref removes);
                handlers -= value;
            }
        }
    }

    public sealed class Item(int rank)
    {
        public int Rank { get; } = rank;
    }

    static readonly FieldInfo evaluatedSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListenerSeams")!.GetField("Evaluated", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        evaluatedSeam.SetValue(null, null);

    /// <summary>
    /// An arrival whose evaluation ends past the lambda in a throw, then another arrival, leave the base's shared part subscribed to once and let go of once as the query is
    /// </summary>
    [TestMethod]
    public void AnArrivalEndingPastTheLambdaInAThrowLeavesTheBasesPartsLetGoOfOnce()
    {
        var holder = new Holder { Value = 10 };
        var b = new Item(2);
        var items = new ObservableRangeCollection<Item>([new Item(1)]);
        using var reported = UnhandledReports.Expect(report => report.Kind == ObserverFaultKind.LibraryDefect);
        using (var source = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = true })).ObserveReadOnlyList(items))
        using (var query = source.ObserveSelect(x => holder.Value + x.Rank))
        {
            ElementObservation.AssertObserves(query, true);
            var armed = 1;
            evaluatedSeam.SetValue(null, (Action<object?>)(element =>
            {
                if (ReferenceEquals(element, b) && Interlocked.Exchange(ref armed, 0) == 1)
                    throw new InvalidOperationException("injected past the lambda");
            }));
            try
            {
                items.Add(b);
            }
            catch (InvalidOperationException)
            {
            }
            evaluatedSeam.SetValue(null, null);
            Assert.AreEqual(0, armed, "nothing ended an evaluation past the lambda, so this row does not try what it is for");
            items.Add(new Item(3));
            holder.Value = 20;
        }
        Assert.AreEqual(holder.Adds, holder.Removes, $"the holder gave out {holder.Adds} handlers and {holder.Removes} were taken back");
    }
}
