namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Lambdas with methods which change at random what the lambda, or that of another element, reads: each shows what is there in the end, and comes to one
/// </summary>
static class RandomAnswers
{
    /// <summary>
    /// How many readings may follow one change, where some methods never stop changing something
    /// </summary>
    const int Most = 5_000_000;

    static Act[] acts = [];
    static int calls;

    internal static int Run(int firstSeed, int seeds)
    {
        var (bad, looks, most) = (0, 0L, 0);
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            var lambda = "";
            try
            {
                Play(new(seed), ref lambda, ref looks, ref most);
            }
            catch (Exception ex)
            {
                if (++bad <= 12)
                    Console.WriteLine($"seed {seed}: {ex.GetBaseException().Message}\n  {lambda}, where {string.Join(", ", acts.Select((act, i) => $"{i} is {act}"))}");
            }
        }
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks, up to {most:N0} calls for one change");
        return bad == 0 ? 0 : 1;
    }

    static void Play(Random random, ref string lambda, ref long looks, ref int most)
    {
        var isEndless = random.Next(8) == 0;
        acts = [.. Enumerable.Range(0, random.Next(1, 3)).Select(_ => new Act((Of)random.Next(4), random.Next(3), (Of)random.Next(4), random.Next(2), random.Next(2), isEndless && random.Next(2) == 0 ? int.MaxValue : random.Next(1, 4)))];
        var captured = new Item();
        captured.Next = captured;
        var items = new ObservableCollection<Item>(Enumerable.Range(0, random.Next(1, 5)).Select(_ => new Item()));
        void link()
        {
            for (var i = 0; i < items.Count; ++i)
                items[i].Next ??= items[(i + 1) % items.Count];
        }
        link();
        if (random.Next(5) == 0)
            items.Add(items[0]);
        var element = Expression.Parameter(typeof(Item), "t");
        var held = Expression.Constant(captured);
        var parts = new List<Expression>();
        var reads = new List<Func<Item, int>>();
        for (var i = 0; i < acts.Length; ++i)
            parts.Add(Expression.Call(typeof(RandomAnswers).GetMethod(nameof(Done), BindingFlags.NonPublic | BindingFlags.Static)!, Expression.Constant(i), element, held));
        for (var i = random.Next(1, 5); i > 0; --i)
        {
            var (of, which) = ((Of)random.Next(4), random.Next(3));
            var one = of switch
            {
                Of.Element => element,
                Of.Next => Expression.Property(element, nameof(Item.Next)),
                _ => (Expression)held
            };
            var part = which == 2 ? Expression.Property(Expression.Property(one, nameof(Item.Rows)), nameof(Item.Rows.Count)) : Expression.Property(one, which == 0 ? nameof(Item.A) : nameof(Item.B));
            parts.Insert(random.Next(parts.Count + 1), Expression.Call(part, nameof(int.ToString), null));
        }
        var changesNothing = Expression.Lambda<Func<Item, string>>(Expression.Call(typeof(string).GetMethod(nameof(string.Concat), [typeof(string[])])!, Expression.NewArrayInit(typeof(string), parts.Where(part => part is MethodCallExpression { Object: not null }))), element);
        var body = Expression.Call(typeof(string).GetMethod(nameof(string.Concat), [typeof(string[])])!, Expression.NewArrayInit(typeof(string), parts));
        var way = Expression.Lambda<Func<Item, string>>(body, element);
        lambda = way.ToString();
        var now = way.Compile();
        var observer = new CollectionObserver();
        Exception? fault = null;
        observer.UnhandledException += (_, e) => (e.Handled, fault) = (true, fault ?? e.Exception);
        calls = 0;
        using var all = observer.ObserveReadOnlyList(items);
        using var shown = all.ObserveSelect(way);
        using var plain = all.ObserveSelect(changesNothing);
        var plainNow = changesNothing.Compile();
        using var few = all.ObserveWhere(Expression.Lambda<Func<Item, bool>>(Expression.LessThan(Expression.Property(body, nameof(string.Length)), Expression.Constant(100)), element));
        var log = "at first";
        for (var step = 0; ; ++step)
        {
            ++looks;
            most = Math.Max(most, calls);
            if (fault is not null)
                throw fault;
            if (calls > Most)
                throw new InvalidOperationException($"{calls} calls after {log}");
            if (!items.Select(plainNow).SequenceEqual(plain))
                throw new InvalidOperationException($"one which changes nothing shows {string.Join(' ', plain)}, not {string.Join(' ', items.Select(plainNow))}, after {log}");
            if (!acts.Any(act => act.Limit == int.MaxValue))
            {
                var texts = shown.ToArray();
                var before = acts;
                acts = [];
                var wanted = items.Select(now).ToArray();
                acts = before;
                if (!wanted.SequenceEqual(texts))
                    throw new InvalidOperationException($"shows {string.Join(' ', texts)}, not {string.Join(' ', wanted)}, after {log}");
                if (!few.SequenceEqual(items))
                    throw new InvalidOperationException($"the filter has {few.Count}, after {log}");
            }
            if (step == 8)
                return;
            calls = 0;
            var one = random.Next(3) == 0 ? captured : items[random.Next(items.Count)];
            var number = random.Next(3);
            switch (random.Next(5))
            {
                case 0 or 1:
                    log += $"; A = {number}";
                    one.A = number;
                    break;
                case 2:
                    log += $"; B = {number}";
                    one.B = number;
                    break;
                case 3:
                    log += "; no rows";
                    one.Rows.Clear();
                    break;
                default:
                    log += "; another element";
                    items.Add(new() { Next = items[0] });
                    break;
            }
        }
    }

    static string Done(int index, Item item, Item captured)
    {
        if (index < acts.Length && ++calls <= Most)
            acts[index].Do(item, captured);
        return "";
    }

    enum Of
    {
        Element,
        Next,
        Captured,
        ElementAgain
    }

    sealed record Act(Of Of, int Which, Of From, int Read, int Least, int Limit)
    {
        internal void Do(Item item, Item captured)
        {
            Item one(Of of) =>
                of switch
                {
                    Of.Next => item.Next!,
                    Of.Captured => captured,
                    _ => item
                };
            var (target, source) = (one(Of), one(From));
            if ((Read == 0 ? source.A : source.B) < Least)
                return;
            if (Which == 0 && target.A < Limit)
                ++target.A;
            else if (Which == 1 && target.B < Limit)
                ++target.B;
            else if (Which == 2 && target.Rows.Count < Limit)
                target.Rows.Add(0);
        }
    }

    internal sealed class Item :
        INotifyPropertyChanged
    {
        public int A
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(A)));
            }
        }

        public int B
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(B)));
            }
        }

        public Item? Next { get; set; }
        public ObservableCollection<int> Rows { get; } = [];

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
