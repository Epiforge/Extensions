namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The greatest value, and the element with the greatest key, of what holds nulls, where a comparer passed places nulls after every other value or refuses them, and where every key is null
/// </summary>
[TestClass]
public class GreatestValuesPassOverNulls
{
    sealed record Holder(string Tag, string? Text, int? Number);

    /// <summary>
    /// Compares by the default comparer except that a null comes after every other value, or refuses to be given one
    /// </summary>
    sealed class NullsAfter<T>(bool refuses) :
        IComparer<T>
    {
        public int Compare(T? x, T? y)
        {
            if (x is not null && y is not null)
                return Comparer<T>.Default.Compare(x, y);
            if (refuses)
                throw new InvalidOperationException("given a null");
            return (x is null ? 1 : 0) - (y is null ? 1 : 0);
        }
    }

    static CollectionObserver CreateObserver(bool direct) =>
        new(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = direct }));

    static string Show(IReadOnlyList<Holder> source) =>
        string.Join(", ", source.Select(holder => $"{holder.Tag}:{holder.Text ?? "null"}:{holder.Number?.ToString(CultureInfo.InvariantCulture) ?? "null"}"));

    static void Play(Random random, ObservableRangeCollection<Holder> source, Func<Holder> make)
    {
        var count = source.Count;
        switch (count == 0 ? 0 : random.Next(6))
        {
            case 0:
                source.InsertRange(random.Next(count + 1), [make(), make()]);
                break;
            case 1:
                source.Insert(random.Next(count + 1), make());
                break;
            case 2:
                source.RemoveAt(random.Next(count));
                break;
            case 3:
                source[random.Next(count)] = make();
                break;
            case 4:
                source.Move(random.Next(count), random.Next(count));
                break;
            default:
                source.Reset([make(), make(), make()]);
                break;
        }
    }

    /// <summary>
    /// A comparer which places nulls after every other value yields no null while there is another value, and one which refuses nulls is given none
    /// </summary>
    [TestMethod]
    [Timeout(300000)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AComparerPassedIsNotAskedOfNulls(bool refuses, bool direct)
    {
        var texts = new NullsAfter<string?>(refuses);
        var numbers = new NullsAfter<int?>(refuses);
        for (var seed = 0; seed < 20; ++seed)
        {
            var random = new Random(seed);
            var made = 0;
            var chance = 100;
            Holder make() => new($"{++made}", random.Next(100) < chance ? null : $"{(char)('a' + random.Next(4))}", random.Next(100) < chance ? null : random.Next(4));
            var source = new ObservableRangeCollection<Holder>([make(), make()]);
            var observer = CreateObserver(direct);
            using (var query = observer.ObserveReadOnlyList(source))
            using (var greatestText = query.ObserveMax(holder => holder.Text, texts))
            using (var greatestNumber = query.ObserveMax(holder => holder.Number, numbers))
            using (var byText = query.ObserveMaxBy(holder => holder.Text, texts))
            using (var byNumber = query.ObserveMaxBy(holder => holder.Number, numbers))
                for (var step = 0; step < 100; ++step)
                {
                    chance = (step / 15 % 3) switch { 0 => 60, 1 => 100, _ => 0 };
                    Play(random, source, make);
                    if (source.Count == 0)
                        continue;
                    var context = $"seed {seed}, step {step}, holding [{Show(source)}]";
                    Assert.AreEqual(source.Select(holder => holder.Text).Max(texts), greatestText.Evaluation.Result, $"text, {context}: {greatestText.Evaluation.Fault?.Message}");
                    Assert.AreEqual(source.Select(holder => holder.Number).Max(numbers), greatestNumber.Evaluation.Result, $"number, {context}: {greatestNumber.Evaluation.Fault?.Message}");
                    Assert.AreEqual(source.MaxBy(holder => holder.Text, texts)!.Text, byText.Evaluation.Result?.Text, $"by text, {context}: {byText.Evaluation.Fault?.Message}");
                    Assert.AreEqual(source.MaxBy(holder => holder.Number, numbers)!.Number, byNumber.Evaluation.Result?.Number, $"by number, {context}: {byNumber.Evaluation.Fault?.Message}");
                }
            Assert.AreEqual(0, observer.CachedObservableQueries, $"seed {seed}: a query was left cached");
        }
    }

    /// <summary>
    /// Where every key is null the element is the first the collection holds, as it is built and after each change, as LINQ's is from .NET 7 on
    /// </summary>
    [TestMethod]
    [DataRow("build", false)]
    [DataRow("build", true)]
    [DataRow("insert before the first", false)]
    [DataRow("insert before the first", true)]
    [DataRow("move another before the first", false)]
    [DataRow("move another before the first", true)]
    [DataRow("move the first", false)]
    [DataRow("move the first", true)]
    [DataRow("remove the first", false)]
    [DataRow("remove the first", true)]
    [DataRow("replace the first", false)]
    [DataRow("replace the first", true)]
    public void WhereEveryKeyIsNullTheFirstElementIsYielded(string kind, bool direct)
    {
        var source = new ObservableRangeCollection<Holder>([new("1", null, null), new("2", null, null), new("3", null, null)]);
        using var query = CreateObserver(direct).ObserveReadOnlyList(source);
        using var byText = query.ObserveMaxBy(holder => holder.Text);
        using var byNumber = query.ObserveMaxBy(holder => holder.Number);
        switch (kind)
        {
            case "insert before the first":
                source.Insert(0, new("4", null, null));
                break;
            case "move another before the first":
                source.Move(2, 0);
                break;
            case "move the first":
                source.Move(0, 2);
                break;
            case "remove the first":
                source.Insert(1, new("4", null, null));
                source.RemoveAt(0);
                break;
            case "replace the first":
                source[0] = new("4", null, null);
                break;
        }
#if IS_NET_7_0_OR_GREATER
        Assert.AreSame(source.MaxBy(holder => holder.Text), source[0], "LINQ did not yield the first");
#endif
        Assert.AreSame(source[0], byText.Evaluation.Result, $"by text, holding [{Show(source)}], yielded {byText.Evaluation.Result?.Tag}");
        Assert.AreSame(source[0], byNumber.Evaluation.Result, $"by number, holding [{Show(source)}], yielded {byNumber.Evaluation.Result?.Tag}");
    }
}
