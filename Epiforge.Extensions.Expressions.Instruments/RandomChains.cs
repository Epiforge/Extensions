namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Queries in layers whose lambdas set what the next layer reads, so that all of them settle however many call for one: afterward each shows what its lambda yields then
/// </summary>
static class RandomChains
{
    internal static int Run(int firstSeed, int seeds)
    {
        var (bad, looks) = (0, 0L);
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            var log = new List<string>();
            try
            {
                Play(new(seed), log, ref looks);
            }
            catch (Exception ex)
            {
                if (++bad <= 5)
                    Console.WriteLine($"seed {seed}: {ex.GetBaseException().Message}\n  {string.Join("; ", log)}");
            }
        }
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks");
        return bad == 0 ? 0 : 1;
    }

    static void Play(Random random, List<string> log, ref long looks)
    {
        var observer = new CollectionObserver();
        var first = new Row();
        var ends = new List<IDisposable>();
        var checks = new List<(string Name, Func<int[]> Shown, Func<int[]> Really)>();
        void look()
        {
            foreach (var (name, shown, really) in checks)
                if (!shown().SequenceEqual(really()))
                    throw new InvalidOperationException($"{name} shows {string.Join(' ', shown())}, not {string.Join(' ', really())}");
        }
        Expression<Func<int>> before = () => first.A;
        var entries = new Row();
        var layers = random.Next(1, 4);
        for (var layer = 0; layer < layers; ++layer)
        {
            var rows = new ObservableCollection<Row>(Enumerable.Range(0, random.Next(2, layers == 1 ? 150 : 16)).Select(i => new Row { Number = i }));
            var (last, factor, name) = (before, random.Next(1, 3), $"layer {layer} of {rows.Count}");
            var isLogged = random.Next(4) == 0;
            var isRow = random.Next(5) == 0;
            if (isRow)
                for (var i = 1; i < rows.Count; ++i)
                    rows[i].Before = rows[i - 1];
            var of = observer.ObserveReadOnlyList<Row>(rows);
            var isReversed = random.Next(2) == 0;
            void work()
            {
                var body = isRow ? (Expression<Func<Row, int, int>>)((t, source) => t.Set(t.Before == null ? source : t.Before.A + 1)) : isLogged ? (t, source) => t.Set(source * factor + t.Number) + entries.Raise() : (t, source) => t.Set(source * factor + t.Number);
                var lambda = Expression.Lambda<Func<Row, int>>(new Put(body.Parameters[1], last.Body).Visit(body.Body)!, body.Parameters[0]);
                ends.Add(of.ObserveSelect(lambda));
                log.Add($"{name}: {(isRow ? "row" : isLogged ? "logged" : "plain")}");
            }
            if (!isReversed)
                work();
            var kind = random.Next(4);
            log.Add($"{name}: {(kind == 0 ? "sum" : kind == 1 ? "minimum" : kind == 2 ? "most" : "one")}{(isReversed ? " first" : "")}");
            if (kind == 3)
            {
                var one = rows[random.Next(rows.Count)];
                before = () => one.A;
            }
            else
            {
                var figure = kind == 0 ? of.ObserveSum(t => t.A) : kind == 1 ? of.ObserveMin(t => t.A) : of.ObserveMax(t => t.A);
                ends.Add(figure);
                checks.Add(($"figure {layer}", () => [figure.Evaluation.Result], () => [kind == 0 ? rows.Sum(t => t.A) : kind == 1 ? rows.Min(t => t.A) : rows.Max(t => t.A)]));
                if (random.Next(2) == 0)
                    before = () => figure.Evaluation.Result;
                else
                {
                    var total = new Row();
                    ends.Add(observer.ObserveReadOnlyList<Row>(new ObservableCollection<Row> { total }).ObserveSelect(t => t.Set(figure.Evaluation.Result)));
                    before = () => total.A;
                }
            }
            if (isReversed)
                work();
            var plain = Expression.Lambda<Func<Row, int>>(Expression.Add(before.Body, ((Expression<Func<int>>)(() => entries.A)).Body), Expression.Parameter(typeof(Row), "t"));
            var (onlyReads, now) = (observer.ObserveReadOnlyList<Row>(new ObservableCollection<Row> { new() }).ObserveSelect(plain), plain.Compile());
            ends.Add(onlyReads);
            checks.Add(($"reader {layer}", () => [.. onlyReads], () => [now(null!)]));
            checks.Add(($"rows {layer}", () => [.. rows.Select(t => t.A)], () =>
            {
                var source = last.Compile()();
                return [.. rows.Select((t, i) => isRow ? source + i : source * factor + t.Number)];
            }));
        }
        look();
        for (var step = 0; step < 6; ++step)
        {
            first.A = random.Next(100);
            log.Add($"{first.A}");
            look();
            looks += checks.Count;
        }
        foreach (var end in ends)
            end.Dispose();
    }

    sealed class Put(ParameterExpression parameter, Expression value) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == parameter ? value : node;
    }

    internal sealed class Row :
        INotifyPropertyChanged
    {
        int a;

        public int A
        {
            get => a;
            set
            {
                if (a == value)
                    return;
                a = value;
                PropertyChanged?.Invoke(this, new(nameof(A)));
            }
        }

        public Row? Before { get; set; }

        public int Number { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;


        /// <summary>
        /// Counts a reading; a list wouldn't do, since a method which is given one reads it, so that who adds to it would never settle
        /// </summary>
        public int Raise()
        {
            ++A;
            return 0;
        }

        public int Set(int value)
        {
            A = value;
            return 0;
        }
    }
}
