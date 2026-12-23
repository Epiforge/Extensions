namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The least value, and the element with the least key, of what holds nulls, which are passed over as LINQ passes over them, whether by the default comparer or by one passed, which is never given a null
/// </summary>
/// <remarks>
/// Which of several elements tied on a least key which is not null is returned is unspecified, so of those only the key is judged; where every key is null the element is the first, as LINQ's is from .NET 7 on
/// </remarks>
[TestClass]
public class LeastValuesPassOverNulls
{
    sealed class Holder(string tag, string? text, int? number) :
        PropertyChangeNotifier
    {
        int? number = number;
        string? text = text;

        public int? Number
        {
            get => number;
            set => SetBackedProperty(ref number, in value);
        }

        public int Rank { get; } = tag.Length;

        public string Tag { get; } = tag;

        public string? Text
        {
            get => text;
            set => SetBackedProperty(ref text, in value);
        }

        public override string ToString() =>
            $"{Tag}:{Text ?? "null"}:{Number?.ToString(CultureInfo.InvariantCulture) ?? "null"}";
    }

    /// <summary>
    /// Compares in reverse, by which a null would come after every other value, and refuses to be given one
    /// </summary>
    sealed class ReverseRefusingNulls<T> :
        IComparer<T>
    {
        public static ReverseRefusingNulls<T> Instance { get; } = new();

        public int Compare(T? x, T? y) =>
            x is null || y is null ? throw new InvalidOperationException("given a null") : Comparer<T>.Default.Compare(y, x);
    }

    /// <summary>
    /// The queries over one source, each with what LINQ yields of the source as it stands, which announce a value once as it changes and not as it stays, or no more often than the source announces changes where it announces one as several
    /// </summary>
    sealed class Watched :
        IDisposable
    {
        readonly List<IDisposable> queries = [];
        readonly List<Action<string>> rows = [];
        int sourceChanges;

        void CountChangesOf(INotifyCollectionChanged source) =>
            source.CollectionChanged += (_, _) => ++sourceChanges;

        void Watch<T>(string name, IObservableScalarQuery<T> query, Func<bool> isEmpty, Func<T?> owed, Func<T?, object?> judged)
        {
            queries.Add(query);
            var announced = 0;
            var shown = query.Evaluation;
            query.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(query.Evaluation))
                    ++announced;
            };
            rows.Add(context =>
            {
                var (fault, result) = query.Evaluation;
                if (isEmpty())
                    Assert.IsNotNull(fault, $"{name}, {context}: nothing did not fault");
                else
                {
                    Assert.IsNull(fault, $"{name}, {context}: faulted: {fault?.Message}");
                    Assert.AreEqual(judged(owed()), judged(result), $"{name}, {context}");
                }
                var isChanged = fault is null != shown.Fault is null || !EqualityComparer<T>.Default.Equals(shown.Result, result);
                if (fault is null || shown.Fault is null)
                    Assert.IsTrue(announced >= (isChanged ? 1 : 0) && announced <= (sourceChanges > 1 ? sourceChanges : isChanged ? 1 : 0), $"{name}, {context}: {announced} announcements of a value which {(isChanged ? "changed" : "stayed")}, after {sourceChanges} changes of the source");
                announced = 0;
                shown = query.Evaluation;
            });
        }

        public void WatchValues<T>(IObservableCollectionQuery<T> query, IReadOnlyList<T> source, IComparer<T> comparer)
        {
            CountChangesOf(query);
            bool isEmpty() => source.Count == 0;
            Watch("min", query.ObserveMin(), isEmpty, () => source.Min(), value => value);
            Watch("min by a comparer", query.ObserveMin(comparer), isEmpty, () => source.Min(comparer), value => value);
            Watch("min of a selector", query.ObserveMin(value => value), isEmpty, () => source.Min(value => value), value => value);
            Watch("min by itself", query.ObserveMinBy(value => value), isEmpty, () => source.MinBy(value => value), value => value);
        }

        public void WatchHolders(IObservableCollectionQuery<Holder> query, IReadOnlyList<Holder> source)
        {
            CountChangesOf(query);
            bool isEmpty() => source.Count == 0;
            Watch("min text", query.ObserveMin(holder => holder.Text), isEmpty, () => source.Min(holder => holder.Text), value => value);
            Watch("min text by a comparer", query.ObserveMin(holder => holder.Text, ReverseRefusingNulls<string?>.Instance), isEmpty, () => source.Select(holder => holder.Text).Min(ReverseRefusingNulls<string?>.Instance), value => value);
            Watch("min number", query.ObserveMin(holder => holder.Number), isEmpty, () => source.Min(holder => holder.Number), value => value);
            Watch("min rank", query.ObserveMin(holder => holder.Rank), isEmpty, () => source.Min(holder => holder.Rank), value => value);
            Watch("min by text", query.ObserveMinBy(holder => holder.Text), isEmpty, () => LeastBy(source, holder => holder.Text), holder => holder!.Text ?? (object)holder);
            Watch("min by text by a comparer", query.ObserveMinBy(holder => holder.Text, ReverseRefusingNulls<string?>.Instance), isEmpty, () => LeastBy(source, holder => holder.Text, ReverseRefusingNulls<string?>.Instance), holder => holder!.Text ?? (object)holder);
            Watch("min by number", query.ObserveMinBy(holder => holder.Number), isEmpty, () => LeastBy(source, holder => holder.Number), holder => holder!.Number ?? (object)holder);
            Watch("min by number by a comparer", query.ObserveMinBy(holder => holder.Number, ReverseRefusingNulls<int?>.Instance), isEmpty, () => LeastBy(source, holder => holder.Number, ReverseRefusingNulls<int?>.Instance), holder => holder!.Number ?? (object)holder);
            Watch("min by rank", query.ObserveMinBy(holder => holder.Rank), isEmpty, () => source.MinBy(holder => holder.Rank), holder => holder!.Rank);
        }

        public void WatchDictionary(IObservableDictionaryQuery<int, string?> query, IReadOnlyDictionary<int, string?> source)
        {
            var values = query.ObserveToCollection();
            queries.Add(values);
            CountChangesOf(values);
            bool isEmpty() => source.Count == 0;
            Watch("min of values", query.ObserveMin(), isEmpty, () => source.Values.Min(), value => value);
            Watch("min of a selector of pairs", query.ObserveMin((key, value) => value == null ? null : (int?)key), isEmpty, () => source.Min(pair => pair.Value is null ? null : (int?)pair.Key), value => value);
        }

        /// <summary>
        /// Yields what LINQ does, except on .NET 6, where it yields the last element rather than the first when every key is null
        /// </summary>
        static Holder? LeastBy<TKey>(IReadOnlyList<Holder> source, Func<Holder, TKey> keySelector, IComparer<TKey>? comparer = null) =>
#if IS_NET_7_0_OR_GREATER
            source.MinBy(keySelector, comparer);
#else
            source.All(holder => keySelector(holder) is null) ? source[0] : source.MinBy(keySelector, comparer);
#endif

        public void Judge(string context)
        {
            foreach (var row in rows)
                row(context);
            sourceChanges = 0;
        }

        public void Dispose()
        {
            foreach (var query in queries)
                query.Dispose();
        }
    }

    static CollectionObserver CreateObserver(bool direct) =>
        new(ExpressionObserverHelpers.Create(new ExpressionObserverOptions { ObservesElementsDirectly = direct }));

    /// <summary>
    /// Changes a list in one way of every kind, making what arrives of a function
    /// </summary>
    static string Mutate<T>(Random random, ObservableRangeCollection<T> source, Func<T> make)
    {
        List<T> makeSome(int least, int most) =>
            [.. Enumerable.Range(0, random.Next(least, most + 1)).Select(_ => make())];
        var count = source.Count;
        var choice = count == 0 ? 0 : random.Next(9);
        var index = random.Next(count + (choice < 2 ? 1 : 0));
        var span = random.Next(1, Math.Min(3, Math.Max(1, count - index)) + 1);
        switch (choice)
        {
            case 0:
                source.Insert(index, make());
                return $"insert at {index}";
            case 1:
                source.InsertRange(index, makeSome(1, 3));
                return $"insert some at {index}";
            case 2:
                source.RemoveAt(index);
                return $"remove at {index}";
            case 3:
                source.RemoveRange(index, span);
                return $"remove {span} at {index}";
            case 4:
                source[index] = make();
                return $"replace at {index}";
            case 5:
                source.ReplaceRange(index, span, makeSome(1, 3));
                return $"replace {span} at {index}";
            case 6:
                var to = random.Next(count);
                source.Move(index, to);
                return $"move {index} to {to}";
            case 7:
                span = Math.Min(span, count - index);
                var start = random.Next(count - span + 1);
                source.MoveRange(index, start, span);
                return $"move {span} at {index} to {start}";
            default:
                source.Reset(makeSome(0, 4));
                return "reset";
        }
    }

    static void PlayValues<T>(bool direct, Func<Random, T> makeValue, T none)
    {
        for (var seed = 0; seed < 25; ++seed)
        {
            var random = new Random(seed);
            var chance = 100;
            T make() => random.Next(100) < chance ? none : makeValue(random);
            var source = new ObservableRangeCollection<T>([make(), make()]);
            var observer = CreateObserver(direct);
            using (var query = observer.ObserveReadOnlyList(source))
            using (var watched = new Watched())
            {
                watched.WatchValues(query, source, ReverseRefusingNulls<T>.Instance);
                watched.Judge($"seed {seed}, as built");
                for (var step = 0; step < 120; ++step)
                {
                    chance = (step / 15 % 4) switch { 0 => 100, 1 => 60, 2 => 0, _ => 90 };
                    var change = Mutate(random, source, make);
                    watched.Judge($"seed {seed}, step {step}, after {change}, holding [{string.Join(", ", source.Select(value => value?.ToString() ?? "null"))}]");
                }
            }
            Assert.AreEqual(0, observer.CachedObservableQueries, $"seed {seed}: a query was left cached");
        }
    }

    [TestMethod]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void TheLeastOfTextsFollowsLinq(bool direct) =>
        PlayValues(direct, random => $"{(char)('a' + random.Next(5))}", (string?)null);

    [TestMethod]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void TheLeastOfNullableNumbersFollowsLinq(bool direct) =>
        PlayValues(direct, random => (int?)random.Next(-2, 3), null);

    [TestMethod]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void TheLeastOfHoldersFollowsLinq(bool direct)
    {
        for (var seed = 0; seed < 25; ++seed)
        {
            var random = new Random(seed);
            var chance = 100;
            var made = 0;
            string? makeText() => random.Next(100) < chance ? null : $"{(char)('a' + random.Next(5))}";
            int? makeNumber() => random.Next(100) < chance ? null : random.Next(-2, 3);
            Holder make() => new($"{++made}", makeText(), makeNumber());
            var source = new ObservableRangeCollection<Holder>([make(), make(), make()]);
            var observer = CreateObserver(direct);
            using (var query = observer.ObserveReadOnlyList(source))
            using (var watched = new Watched())
            {
                watched.WatchHolders(query, source);
                watched.Judge($"seed {seed}, as built");
                for (var step = 0; step < 120; ++step)
                {
                    chance = (step / 15 % 4) switch { 0 => 100, 1 => 60, 2 => 0, _ => 90 };
                    string change;
                    if (source.Count > 0 && random.Next(3) == 0)
                    {
                        var changed = source[random.Next(source.Count)];
                        if (random.Next(2) == 0)
                            changed.Text = makeText();
                        else
                            changed.Number = makeNumber();
                        change = $"a key of {changed.Tag} changed";
                    }
                    else
                        change = Mutate(random, source, make);
                    watched.Judge($"seed {seed}, step {step}, after {change}, holding [{string.Join(", ", source)}]");
                }
            }
            Assert.AreEqual(0, observer.CachedObservableQueries, $"seed {seed}: a query was left cached");
        }
    }

    [TestMethod]
    [Timeout(300000)]
    [DataRow(false)]
    [DataRow(true)]
    public void TheLeastOfADictionaryFollowsLinq(bool direct)
    {
        for (var seed = 0; seed < 25; ++seed)
        {
            var random = new Random(seed);
            var chance = 100;
            string? make() => random.Next(100) < chance ? null : $"{(char)('a' + random.Next(5))}";
            Dictionary<int, string?> makeSome() => Enumerable.Range(0, 6).Where(_ => random.Next(2) == 0).ToDictionary(key => key, _ => make());
            var source = new ObservableDictionary<int, string?> { [0] = null, [1] = null };
            var observer = CreateObserver(direct);
            using (var query = observer.ObserveReadOnlyDictionary(source))
            using (var watched = new Watched())
            {
                watched.WatchDictionary(query, source);
                watched.Judge($"seed {seed}, as built");
                for (var step = 0; step < 120; ++step)
                {
                    chance = (step / 15 % 4) switch { 0 => 100, 1 => 60, 2 => 0, _ => 90 };
                    var choice = random.Next(8);
                    if (choice < 4)
                        source[random.Next(6)] = make();
                    else if (choice < 6)
                        source.Remove(random.Next(6));
                    else if (choice < 7)
                        source.RemoveRange([.. source.Keys.Take(2)]);
                    else
                        source.Reset(makeSome());
                    watched.Judge($"seed {seed}, step {step}, choice {choice}, holding [{string.Join(", ", source.Select(pair => $"{pair.Key}:{pair.Value ?? "null"}"))}]");
                }
            }
            Assert.AreEqual(0, observer.CachedObservableQueries, $"seed {seed}: a query was left cached");
        }
    }

    /// <summary>
    /// Builds the queries over a list, makes one kind of change to it, and judges them as they are built and after it
    /// </summary>
    [TestMethod]
    [DataRow("build", false)]
    [DataRow("build", true)]
    [DataRow("add", false)]
    [DataRow("add", true)]
    [DataRow("insert some", false)]
    [DataRow("insert some", true)]
    [DataRow("remove", false)]
    [DataRow("remove", true)]
    [DataRow("remove some", false)]
    [DataRow("remove some", true)]
    [DataRow("replace", false)]
    [DataRow("replace", true)]
    [DataRow("replace some", false)]
    [DataRow("replace some", true)]
    [DataRow("move", false)]
    [DataRow("move", true)]
    [DataRow("reset", false)]
    [DataRow("reset", true)]
    [DataRow("key", false)]
    [DataRow("key", true)]
    [DataRow("every key to null and back", false)]
    [DataRow("every key to null and back", true)]
    public void EachKindOfChangeFollowsLinq(string kind, bool direct)
    {
        var none = new Holder("none", null, null);
        var some = new Holder("some", "b", 2);
        var source = new ObservableRangeCollection<Holder>(kind is "build" ? [none, some] : kind is "add" or "insert some" or "replace" or "replace some" or "move" or "key" or "reset" ? [none, new("other", null, null), new("last", null, null)] : [some, none, new("other", null, null)]);
        var observer = CreateObserver(direct);
        using var query = observer.ObserveReadOnlyList(source);
        using var watched = new Watched();
        watched.WatchHolders(query, source);
        watched.Judge("as built");
        switch (kind)
        {
            case "add":
                source.Add(some);
                break;
            case "insert some":
                source.InsertRange(0, [new("before", null, null), new("before too", null, null)]);
                watched.Judge("after inserting nulls first");
                source.InsertRange(1, [some, new("more", "a", 1)]);
                break;
            case "remove":
                source.Remove(some);
                watched.Judge("after the only key left");
                source.Remove(none);
                break;
            case "remove some":
                source.RemoveRange(0, 2);
                break;
            case "replace":
                source[0] = new("new", null, null);
                watched.Judge("after replacing null by null");
                source[1] = some;
                watched.Judge("after replacing null by a key");
                source[1] = none;
                break;
            case "replace some":
                source.ReplaceRange(0, 2, [some, new("new", null, null)]);
                watched.Judge("after replacing nulls by a key");
                source.ReplaceRange(0, 2, [none]);
                break;
            case "move":
                source.Move(2, 0);
                break;
            case "reset":
                source.Reset([none, some]);
                watched.Judge("after a key came");
                source.Reset([new("new", null, null), none]);
                break;
            case "key":
                source[1].Text = "a";
                source[1].Number = 1;
                break;
            case "every key to null and back":
                some.Text = null;
                some.Number = null;
                watched.Judge("after every key was null");
                none.Text = "c";
                none.Number = 3;
                break;
        }
        watched.Judge($"after {kind}");
    }
}
