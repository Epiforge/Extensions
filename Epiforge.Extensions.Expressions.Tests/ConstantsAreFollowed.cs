namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// `this` stands in a lambda as a constant, and so does whatever a formula was given when it was built
/// </summary>
[TestClass]
public class ConstantsAreFollowed
{
    static void AssertFollows(Func<Page, Runner, (Func<string> Read, IDisposable Observed)> observe)
    {
        var (page, captain) = (new Page(), new Runner("Ann", 1));
        var (read, observed) = observe(page, captain);
        using (observed)
        {
            Assert.AreEqual("Ann tin", read());
            page.File = "silver";
            Assert.AreEqual("Ann silver", read());
            captain.Name = "Cid";
            Assert.AreEqual("Cid silver", read());
            page.File = "gold";
            Assert.AreEqual("Cid gold", read());
            page.File = "lead";
            Assert.AreEqual("Cid lead", read());
        }
        Assert.IsFalse(page.IsHeard || page.Files.IsHeard || captain.IsHeard);
    }

    [TestMethod]
    public void WhereAMarkedGetterIsReadOfThem()
    {
        AssertFollows((page, captain) => page.InAnExpression(captain));
        AssertFollows((page, captain) => page.InAQuery(captain));
    }

    /// <summary>
    /// Lambdas which differ only in whether two of their constants are one object share no code, if those are given as two types
    /// </summary>
    [TestMethod]
    public void EachThoughAnotherLambdaHadOneObjectInBothPlaces()
    {
        static Expression<Func<string>> Both(ObservableCollection<int> counted, ObservableCollection<int> given) =>
            Expression.Lambda<Func<string>>(Expression.Call(((Func<int, object, string>)Told).Method, Expression.Property(Expression.Constant(counted), nameof(counted.Count)), Expression.Constant(given, typeof(object))));
        static string Told(int count, object given) =>
            $"{count} {((ObservableCollection<int>)given).Count}";
        var observer = new ExpressionObserver();
        var (one, other) = (new ObservableCollection<int>(), new ObservableCollection<int>());
        using var twice = observer.Observe(Both(one, one));
        using var each = observer.Observe(Both(one, other));
        one.Add(1);
        Assert.AreEqual(("1 1", "1 0"), (twice.Evaluation.Result, each.Evaluation.Result));
        other.Add(1);
        Assert.AreEqual("1 1", each.Evaluation.Result);
    }

    /// <summary>
    /// The row stays while the captain's name changes, and is still made of the files
    /// </summary>
    [TestMethod]
    public void WhereACollectionIsGivenToSomethingMade()
    {
        static Expression Text(Page page, Runner captain) =>
            Expression.Call(((Func<string, string, string>)string.Concat).Method, Expression.Property(Expression.Constant(captain), nameof(Runner.Name)), Expression.Property(Expression.New(typeof(Row).GetConstructors().Single(), Expression.Constant(""), Expression.Constant(page.Files)), nameof(Row.Text)));
        AssertFollows((page, captain) =>
        {
            var observed = new ExpressionObserver().Observe(Expression.Lambda<Func<string>>(Text(page, captain)));
            return (() => observed.Evaluation.Result!, observed);
        });
        AssertFollows((page, captain) =>
        {
            var all = new CollectionObserver().ObserveReadOnlyList<Runner>([new("Bob", 1)]);
            var texts = all.ObserveSelect(Expression.Lambda<Func<Runner, string>>(Text(page, captain), Expression.Parameter(typeof(Runner))));
            all.Dispose();
            return (() => texts[0], texts);
        });
    }

    sealed class Files :
        IEnumerable<string>,
        INotifyCollectionChanged
    {
        string only = "tin";

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public bool IsHeard =>
            CollectionChanged is not null;

        public string Only
        {
            set
            {
                only = value;
                CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
            }
        }

        public IEnumerator<string> GetEnumerator() =>
            Enumerable.Repeat(only, 1).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    sealed class Page :
        INotifyPropertyChanged
    {
        string file = "tin";

        public event PropertyChangedEventHandler? PropertyChanged;

        public Row Badge
        {
            [return: DisposeWhenDiscarded]
            get => new("", [file]);
        }

        public string File
        {
            set
            {
                file = value;
                Files.Only = value;
                PropertyChanged?.Invoke(this, new(nameof(Badge)));
            }
        }

        public Files Files { get; } = new();

        public bool IsHeard =>
            PropertyChanged is not null;

        internal (Func<string>, IDisposable) InAnExpression(Runner captain)
        {
            var observed = new ExpressionObserver().Observe(() => new Row(captain.Name!, Badge));
            return (() => observed.Evaluation.Result!.Text, observed);
        }

        internal (Func<string>, IDisposable) InAQuery(Runner captain)
        {
            var all = new CollectionObserver().ObserveReadOnlyList<Runner>([new("Bob", 1)]);
            var rows = all.ObserveSelect(one => new Row(captain.Name!, Badge));
            all.Dispose();
            return (() => rows[0].Text, rows);
        }
    }

    sealed class Row(string name, IEnumerable<string> files) :
        IDisposable,
        IEnumerable<string>
    {
        public string Text { get; } = $"{name} {string.Join(' ', files)}";

        public void Dispose()
        {
        }

        public IEnumerator<string> GetEnumerator() =>
            files.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }
}
