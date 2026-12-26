namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a lambda reads apart from its element is observed once for every query of that lambda, and that observation keeps nothing of the query it was first made for, and names the query which still reads it in what it reports
/// </summary>
[TestClass]
[DoNotParallelize]
public class SharedPartsKeepNothingOfTheFirstQuery
{
    public sealed class Settings :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int size;

        public bool ThrowsOnRemoval { get; set; }

        public int Size
        {
            get => size;
            set
            {
                size = value;
                handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Size)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove
            {
                handlers -= value;
                if (ThrowsOnRemoval)
                    throw new InvalidOperationException("the settings throw as a handler is removed");
            }
        }
    }

    public sealed class Item
    {
        public int Size { get; } = 1;
    }

    static Expression<Func<Item, int>> Lambda(string form, Settings settings) =>
        form is "a branch" ? x => x.Size > 0 ? settings.Size : 0 : x => x.Size + settings.Size;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference List, WeakReference Element) DisposeOfTheFirst(CollectionObserver observer, Expression<Func<Item, int>> lambda, out IDisposable kept)
    {
        var element = new Item();
        var list = new ObservableCollection<Item> { element };
        using var source = observer.ObserveReadOnlyList(list);
        using var query = source.ObserveSelect(lambda);
        kept = observer.ObserveReadOnlyList(new ObservableCollection<Item> { new() }).ObserveSelect(lambda);
        return (new(list), new(element));
    }

    [TestMethod, Timeout(60000)]
    [DataRow("a sum", false)]
    [DataRow("a sum", true)]
    [DataRow("a branch", false)]
    [DataRow("a branch", true)]
    public void TheListAndElementsOfADisposedQueryAreCollected(string form, bool useDirectSubscription)
    {
        var settings = new Settings();
        var lambda = Lambda(form, settings);
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        var (list, element) = DisposeOfTheFirst(observer, lambda, out var kept);
        for (var i = 0; i < 3; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(list.IsAlive, "the list of the query disposed of is kept");
        Assert.IsFalse(element.IsAlive, "the element of the query disposed of is kept");
        settings.Size = 5;
        Assert.AreEqual(form is "a branch" ? 5 : 6, ((IEnumerable<int>)kept).Single());
        kept.Dispose();
        GC.KeepAlive(lambda);
        GC.KeepAlive(observer);
    }

    [TestMethod, Timeout(60000)]
    [DataRow("a sum", false)]
    [DataRow("a sum", true)]
    [DataRow("a branch", false)]
    [DataRow("a branch", true)]
    public void WhatASharedPartReportsNamesTheQueryWhichReadsIt(string form, bool useDirectSubscription)
    {
        var settings = new Settings();
        var lambda = Lambda(form, settings);
        var observer = new CollectionObserver(ExpressionObserverHelpers.Create(useDirectSubscription));
        var reported = new List<(Type Exception, object? Subject, string? Query)>();
        observer.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            reported.Add((e.Exception.GetType(), e.Subject, e.Query?.ToString()));
        };
        using var firstSource = observer.ObserveReadOnlyList(new ObservableCollection<Item> { new() });
        using var secondSource = observer.ObserveReadOnlyList(new ObservableCollection<Item> { new() });
        var first = firstSource.ObserveSelect(lambda);
        var second = secondSource.ObserveSelect(lambda);
        var (nameOfFirst, nameOfSecond) = (first.ToString(), second.ToString());
        Assert.AreNotEqual(nameOfFirst, nameOfSecond);
        first.Dispose();
        settings.ThrowsOnRemoval = true;
        second.Dispose();
        Assert.AreEqual(1, reported.Count);
        Assert.AreEqual(typeof(InvalidOperationException), reported[0].Exception);
        Assert.AreSame(settings, reported[0].Subject);
        Assert.AreEqual(nameOfSecond, reported[0].Query);
    }
}
