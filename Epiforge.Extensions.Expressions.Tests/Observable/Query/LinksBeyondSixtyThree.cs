namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Each of the links of a lambda which reads through more than sixty-three is followed for itself, whichever of the others lead to the same object, so that one of them leading elsewhere loses nothing of what the rest lead to
/// </summary>
[TestClass]
public class LinksBeyondSixtyThree
{
    public abstract class Announcing :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;

        public int Handlers =>
            handlers?.GetInvocationList().Length ?? 0;

        protected void Announce(string name) =>
            handlers?.Invoke(this, new PropertyChangedEventArgs(name));

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove => handlers -= value;
        }
    }

    public sealed class Leaf :
        Announcing
    {
        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                Announce(nameof(Value));
            }
        }
    }

    public sealed class Wide :
        Announcing
    {
        public Wide(Func<Leaf> leaf)
        {
            for (var i = 0; i < leaves.Length; ++i)
                leaves[i] = leaf();
        }

        bool isOn;
        readonly Leaf[] leaves = new Leaf[64];
        Wide? more;

        public bool IsOn
        {
            get => isOn;
            set
            {
                isOn = value;
                Announce(nameof(IsOn));
            }
        }

        public Wide? More
        {
            get => more;
            set
            {
                more = value;
                Announce(nameof(More));
            }
        }

        public Leaf Leaf(int index) =>
            leaves[index];

        public void Set(int index, Leaf leaf)
        {
            leaves[index] = leaf;
            Announce($"F{index}");
        }

        public Leaf F0 { get => leaves[0]; set => Set(0, value); }

        public Leaf F1 { get => leaves[1]; set => Set(1, value); }

        public Leaf F2 { get => leaves[2]; set => Set(2, value); }

        public Leaf F3 { get => leaves[3]; set => Set(3, value); }

        public Leaf F4 { get => leaves[4]; set => Set(4, value); }

        public Leaf F5 { get => leaves[5]; set => Set(5, value); }

        public Leaf F6 { get => leaves[6]; set => Set(6, value); }

        public Leaf F7 { get => leaves[7]; set => Set(7, value); }

        public Leaf F8 { get => leaves[8]; set => Set(8, value); }

        public Leaf F9 { get => leaves[9]; set => Set(9, value); }

        public Leaf F10 { get => leaves[10]; set => Set(10, value); }

        public Leaf F11 { get => leaves[11]; set => Set(11, value); }

        public Leaf F12 { get => leaves[12]; set => Set(12, value); }

        public Leaf F13 { get => leaves[13]; set => Set(13, value); }

        public Leaf F14 { get => leaves[14]; set => Set(14, value); }

        public Leaf F15 { get => leaves[15]; set => Set(15, value); }

        public Leaf F16 { get => leaves[16]; set => Set(16, value); }

        public Leaf F17 { get => leaves[17]; set => Set(17, value); }

        public Leaf F18 { get => leaves[18]; set => Set(18, value); }

        public Leaf F19 { get => leaves[19]; set => Set(19, value); }

        public Leaf F20 { get => leaves[20]; set => Set(20, value); }

        public Leaf F21 { get => leaves[21]; set => Set(21, value); }

        public Leaf F22 { get => leaves[22]; set => Set(22, value); }

        public Leaf F23 { get => leaves[23]; set => Set(23, value); }

        public Leaf F24 { get => leaves[24]; set => Set(24, value); }

        public Leaf F25 { get => leaves[25]; set => Set(25, value); }

        public Leaf F26 { get => leaves[26]; set => Set(26, value); }

        public Leaf F27 { get => leaves[27]; set => Set(27, value); }

        public Leaf F28 { get => leaves[28]; set => Set(28, value); }

        public Leaf F29 { get => leaves[29]; set => Set(29, value); }

        public Leaf F30 { get => leaves[30]; set => Set(30, value); }

        public Leaf F31 { get => leaves[31]; set => Set(31, value); }

        public Leaf F32 { get => leaves[32]; set => Set(32, value); }

        public Leaf F33 { get => leaves[33]; set => Set(33, value); }

        public Leaf F34 { get => leaves[34]; set => Set(34, value); }

        public Leaf F35 { get => leaves[35]; set => Set(35, value); }

        public Leaf F36 { get => leaves[36]; set => Set(36, value); }

        public Leaf F37 { get => leaves[37]; set => Set(37, value); }

        public Leaf F38 { get => leaves[38]; set => Set(38, value); }

        public Leaf F39 { get => leaves[39]; set => Set(39, value); }

        public Leaf F40 { get => leaves[40]; set => Set(40, value); }

        public Leaf F41 { get => leaves[41]; set => Set(41, value); }

        public Leaf F42 { get => leaves[42]; set => Set(42, value); }

        public Leaf F43 { get => leaves[43]; set => Set(43, value); }

        public Leaf F44 { get => leaves[44]; set => Set(44, value); }

        public Leaf F45 { get => leaves[45]; set => Set(45, value); }

        public Leaf F46 { get => leaves[46]; set => Set(46, value); }

        public Leaf F47 { get => leaves[47]; set => Set(47, value); }

        public Leaf F48 { get => leaves[48]; set => Set(48, value); }

        public Leaf F49 { get => leaves[49]; set => Set(49, value); }

        public Leaf F50 { get => leaves[50]; set => Set(50, value); }

        public Leaf F51 { get => leaves[51]; set => Set(51, value); }

        public Leaf F52 { get => leaves[52]; set => Set(52, value); }

        public Leaf F53 { get => leaves[53]; set => Set(53, value); }

        public Leaf F54 { get => leaves[54]; set => Set(54, value); }

        public Leaf F55 { get => leaves[55]; set => Set(55, value); }

        public Leaf F56 { get => leaves[56]; set => Set(56, value); }

        public Leaf F57 { get => leaves[57]; set => Set(57, value); }

        public Leaf F58 { get => leaves[58]; set => Set(58, value); }

        public Leaf F59 { get => leaves[59]; set => Set(59, value); }

        public Leaf F60 { get => leaves[60]; set => Set(60, value); }

        public Leaf F61 { get => leaves[61]; set => Set(61, value); }

        public Leaf F62 { get => leaves[62]; set => Set(62, value); }

        public Leaf F63 { get => leaves[63]; set => Set(63, value); }
    }

    static readonly ParameterExpression wide = Expression.Parameter(typeof(Wide), "x");
    static readonly Expression more = Expression.Property(wide, nameof(Wide.More));

    /// <summary>
    /// The value of a leaf by the order in which a lambda reads: the element's own sixty-four, and then, the link to it being the sixty-fifth, those of what the element leads to
    /// </summary>
    static Expression Read(int link) =>
        Expression.Property(Expression.Property(link < 64 ? wide : more, $"F{(link < 64 ? link : link - 65)}"), nameof(Leaf.Value));

    static Leaf Led(Wide element, int link) =>
        (link < 64 ? element : element.More!).Leaf(link < 64 ? link : link - 65);

    static void Lead(Wide element, int link, Leaf leaf) =>
        (link < 64 ? element : element.More!).Set(link < 64 ? link : link - 65, leaf);

    static Expression<Func<Wide, int>> Sum(int links) =>
        links == 64
            ? x => x.F0.Value + x.F1.Value + x.F2.Value + x.F3.Value + x.F4.Value + x.F5.Value + x.F6.Value + x.F7.Value + x.F8.Value + x.F9.Value + x.F10.Value + x.F11.Value + x.F12.Value + x.F13.Value + x.F14.Value + x.F15.Value + x.F16.Value + x.F17.Value + x.F18.Value + x.F19.Value + x.F20.Value + x.F21.Value + x.F22.Value + x.F23.Value + x.F24.Value + x.F25.Value + x.F26.Value + x.F27.Value + x.F28.Value + x.F29.Value + x.F30.Value + x.F31.Value + x.F32.Value + x.F33.Value + x.F34.Value + x.F35.Value + x.F36.Value + x.F37.Value + x.F38.Value + x.F39.Value + x.F40.Value + x.F41.Value + x.F42.Value + x.F43.Value + x.F44.Value + x.F45.Value + x.F46.Value + x.F47.Value + x.F48.Value + x.F49.Value + x.F50.Value + x.F51.Value + x.F52.Value + x.F53.Value + x.F54.Value + x.F55.Value + x.F56.Value + x.F57.Value + x.F58.Value + x.F59.Value + x.F60.Value + x.F61.Value + x.F62.Value + x.F63.Value
            : Expression.Lambda<Func<Wide, int>>(Enumerable.Range(0, links).Where(link => link != 64).Select(Read).Aggregate(Expression.Add), wide);

    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    /// <summary>
    /// Builds a query of the specified kind, yielding what it shows as text, and what it is to show
    /// </summary>
    static (IDisposable Query, Func<string> Shown, Func<string> Due) Build(string kind, Expression<Func<Wide, int>> lambda, int threshold, IObservableCollectionQuery<Wide> source, ObservableCollection<Wide> elements)
    {
        var plain = lambda.Compile();
        static string text<T>(IEnumerable<T> of) =>
            string.Join(",", of);
        switch (kind)
        {
            case "a projection":
                var projection = source.ObserveSelect(lambda);
                return (projection, () => projection.OperationFault?.ToString() ?? text(projection), () => text(elements.Select(plain)));
            case "a filter":
                var filter = source.ObserveWhere(Expression.Lambda<Func<Wide, bool>>(Expression.GreaterThan(lambda.Body, Expression.Constant(threshold)), lambda.Parameters));
                return (filter, () => filter.OperationFault?.ToString() ?? text(filter.Select(element => elements.IndexOf(element))), () => text(elements.Where(element => plain(element) > threshold).Select(element => elements.IndexOf(element))));
            case "an ordering":
                var ordering = source.ObserveOrderBy(Expression.Lambda<Func<Wide, IComparable>>(Expression.Convert(lambda.Body, typeof(IComparable)), lambda.Parameters));
                return (ordering, () => ordering.OperationFault?.ToString() ?? text(ordering.Select(plain)), () => text(elements.Select(plain).OrderBy(value => value)));
            default:
                throw new NotSupportedException(kind);
        }
    }

    public static IEnumerable<object[]> Cases =>
        from places in new[] { (Links: 64, Same: "0 63"), (Links: 64, Same: "0 62"), (Links: 127, Same: "0 63"), (Links: 127, Same: "3 66"), (Links: 127, Same: "0 126"), (Links: 127, Same: "0 63 126") }
        from leaving in Enumerable.Range(0, places.Same.Split(' ').Length)
        from kind in new[] { "a projection", "a filter", "an ordering" }
        from observesElementsDirectly in new[] { true, false }
        select new object[] { places.Links, places.Same, leaving, kind, observesElementsDirectly };

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void AnObjectSeveralLinksLeadToIsHeardUntilNoneDoes(int links, string same, int leaving, string kind, bool observesElementsDirectly)
    {
        static Wide made() =>
            new(() => new Leaf()) { More = new Wide(() => new Leaf()) };
        var places = same.Split(' ').Select(int.Parse).ToArray();
        var shared = new Leaf { Value = 1 };
        var element = made();
        foreach (var place in places)
            Lead(element, place, shared);
        var steady = made();
        steady.F1.Value = 7;
        var elements = new ObservableCollection<Wide> { element, steady };
        var (query, shown, due) = Build(kind, Sum(links), 6, Observer(observesElementsDirectly).ObserveReadOnlyList(elements), elements);
        using (query)
        {
            void shows(string after) =>
                Assert.AreEqual(due(), shown(), $"{after}, with {shared.Handlers} handlers");
            void changes(string after)
            {
                foreach (var value in new[] { 9, 2, 8 })
                {
                    shared.Value = value;
                    shows($"{after}, a change to {value}");
                }
                if (observesElementsDirectly)
                    Assert.AreEqual(1, shared.Handlers, after);
            }
            shows("at first");
            changes("at first");
            for (var i = 0; i < places.Length - 1; ++i)
            {
                Lead(element, places[(leaving + i) % places.Length], new Leaf { Value = i });
                shows($"{i + 1} leading elsewhere");
                changes($"{i + 1} leading elsewhere");
            }
            elements.RemoveAt(0);
            shows("the element gone");
            Assert.AreEqual(0, shared.Handlers, "the element gone");
            elements.Add(element);
            shows("the element back");
            changes("the element back");
            foreach (var place in places)
                Lead(element, place, shared);
            shows("all leading there again");
            changes("all leading there again");
            elements.Remove(element);
            Assert.AreEqual(0, shared.Handlers, "the element gone again");
            elements.Insert(0, element);
            changes("the element back again");
            foreach (var place in places)
                Lead(element, place, new Leaf());
            shows("none leading there");
            Assert.AreEqual(0, shared.Handlers, "none leading there");
        }
        Assert.AreEqual(0, element.Handlers + steady.Handlers + element.More!.Handlers + steady.F1.Handlers);
    }

    /// <summary>
    /// Plays changes on elements whose links, sixty to a hundred and thirty of them, often lead where another some sixty-three away does, comparing what a query shows with what it is to show after each, and what it listens to in the end with what a query built afresh does
    /// </summary>
    internal static void Play(int seed, bool observesElementsDirectly)
    {
        var random = new Random(seed);
        var leaves = Enumerable.Range(0, 90).Select(i => new Leaf { Value = i % 20 }).ToArray();
        Leaf any() =>
            leaves[random.Next(leaves.Length)];
        var wides = Enumerable.Range(0, 3).Select(_ => new Wide(any)).ToArray();
        var rows = Enumerable.Range(0, 4).Select(_ => new Wide(any) { More = wides[random.Next(wides.Length)], IsOn = random.Next(2) == 0 }).ToArray();
        var elements = new ObservableCollection<Wide>(rows.Take(3));
        var reads = Enumerable.Range(0, 129).Where(link => link != 64).OrderBy(_ => random.Next()).Take(random.Next(59, 129)).ToArray();
        var body = reads.Select(link => random.Next(12) == 0 ? Expression.Condition(Expression.Property(wide, nameof(Wide.IsOn)), Read(link), Expression.Constant(0)) : Read(link)).Aggregate(Expression.Add);
        var lambda = Expression.Lambda<Func<Wide, int>>(body, wide);
        var kind = new[] { "a projection", "a filter", "an ordering" }[random.Next(3)];
        var threshold = reads.Length * 11 / 2;
        var (query, shown, due) = Build(kind, lambda, threshold, Observer(observesElementsDirectly).ObserveReadOnlyList(elements), elements);
        using (query)
        {
            var log = new List<string>();
            for (var step = 0; step < 40; ++step)
            {
                var row = random.Next(rows.Length);
                var at = random.Next(reads.Length);
                var link = reads[at];
                switch (random.Next(12))
                {
                    case < 2:
                        Lead(rows[row], link, any());
                        log.Add($"{row}.{link} led elsewhere");
                        break;
                    case < 6 when at + 62 < reads.Length:
                        var beyond = reads[Math.Min(at + random.Next(62, 65), reads.Length - 1)];
                        var shared = any();
                        Lead(rows[row], link, shared);
                        Lead(rows[row], beyond, shared);
                        Lead(rows[row], random.Next(2) == 0 ? link : beyond, any());
                        shared.Value = random.Next(20);
                        log.Add($"{row}.{link} and {beyond} led together, and one of them elsewhere");
                        break;
                    case < 9:
                        Led(rows[row], link).Value = random.Next(20);
                        log.Add($"the value of {row}.{link}");
                        break;
                    case 9:
                        rows[row].IsOn = !rows[row].IsOn;
                        log.Add($"{row} switched");
                        break;
                    case 10:
                        rows[row].More = wides[random.Next(wides.Length)];
                        log.Add($"{row} given another");
                        break;
                    default:
                        if (elements.Contains(rows[row]))
                            elements.Remove(rows[row]);
                        else
                            elements.Insert(random.Next(elements.Count + 1), rows[row]);
                        log.Add($"{row} moved in or out");
                        break;
                }
                Assert.AreEqual(due(), shown(), $"seed {seed}, {kind}, {reads.Length} reads: {string.Join("; ", log)}");
            }
            if (observesElementsDirectly)
            {
                var held = leaves.Select(leaf => leaf.Handlers).ToArray();
                using (Build(kind, lambda, threshold, Observer(true).ObserveReadOnlyList(elements), elements).Query)
                    CollectionAssert.AreEqual(leaves.Select((leaf, i) => leaf.Handlers - held[i]).ToArray(), held, $"seed {seed}, handlers: {string.Join("; ", log)}");
            }
        }
        Assert.AreEqual(0, leaves.Sum(leaf => leaf.Handlers) + rows.Concat(wides).Sum(one => one.Handlers), $"seed {seed}, handlers left");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ManyLinksLeadingWhereOthersDo(bool observesElementsDirectly)
    {
        for (var seed = 0; seed < 40; ++seed)
            Play(seed, observesElementsDirectly);
    }
}
