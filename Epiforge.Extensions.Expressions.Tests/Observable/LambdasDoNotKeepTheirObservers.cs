namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A lambda which outlives the observer it was observed with, as one a static field holds does, and reads nothing apart from
/// its argument doesn't keep that observer
/// </summary>
[TestClass]
[DoNotParallelize]
public class LambdasDoNotKeepTheirObservers
{
    public sealed class Item :
        INotifyPropertyChanged
    {
        Item? link;
        int size = 1;

        public ObservableCollection<int> Contents { get; } = [1];

        public Item? Link
        {
            get => link;
            set
            {
                link = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Link)));
            }
        }

        public int Size
        {
            get => size;
            set
            {
                size = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Size)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static readonly Dictionary<string, Expression<Func<Item, int>>> lambdas = new()
    {
        ["a member"] = x => x.Size,
        ["a link"] = x => x.Link!.Size,
        ["a link in a branch"] = x => x.Link != null ? x.Link!.Size : 0,
        ["contents"] = x => x.Contents.Count
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Observe(string form, bool useDirectSubscription, bool moves)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var item = new Item { Link = new() };
        using var observation = observer.Observe(lambdas[form], item);
        Assert.AreEqual(1, observation.Evaluation.Result);
        if (moves)
        {
            item.Link = new() { Size = 2 };
            item.Link.Size = 3;
            item.Contents.Add(2);
            Assert.AreEqual(form switch { "a member" => 1, "contents" => 2, _ => 3 }, observation.Evaluation.Result);
        }
        return new(observer);
    }

    public static IEnumerable<object[]> Rows =>
        from form in lambdas.Keys from useDirectSubscription in new[] { false, true } from moves in new[] { false, true } select new object[] { form, useDirectSubscription, moves };

    [TestMethod, Timeout(60000)]
    [DynamicData(nameof(Rows))]
    public void TheObserverIsCollected(string form, bool useDirectSubscription, bool moves)
    {
        var observer = Observe(form, useDirectSubscription, moves);
        for (var i = 0; i < 3; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(observer.IsAlive, "the lambda keeps the observer it was observed with");
    }
}
