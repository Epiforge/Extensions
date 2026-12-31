namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Lambdas put together at random which are handed one lease for equal numbers, in several places of one element, by several elements and by several queries, where a lease counts its uses and ends with the last: none which is shown has ended, and each lives while a place shows it or got it last, also in a branch which isn't taken any more, and in the end each was disposed of as often as it was handed out, whether or not a lambda threw meanwhile
/// </summary>
static class RandomLeases
{
    static readonly Dictionary<int, Lease> known = [];
    static readonly List<Lease> leases = [];

    internal static int Run(int firstSeed, int seeds, bool isAlone)
    {
        var (bad, looks) = (0, 0L);
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            var lambda = "";
            try
            {
                Play(new(seed), isAlone, ref lambda, ref looks);
            }
            catch (Exception ex)
            {
                if (++bad <= 12)
                    Console.WriteLine($"seed {seed}: {ex.GetBaseException().Message}\n  {lambda}");
            }
        }
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks");
        return bad == 0 ? 0 : 1;
    }

    static void Play(Random random, bool isAlone, ref string lambda, ref long looks)
    {
        known.Clear();
        leases.Clear();
        var element = Expression.Parameter(typeof(Item), "t");
        var (a, b) = (Expression.Property(element, nameof(Item.A)), Expression.Property(element, nameof(Item.B)));
        MethodInfo method(string name) =>
            typeof(RandomLeases).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;
        var places = 0;
        Func<Item, int> kept(Func<Item, int> number)
        {
            var place = places++;
            return item => item.Got[place] = number(item);
        }
        (Expression, Func<Item, int>) any(int depth)
        {
            switch (random.Next(depth == 0 ? 3 : 6))
            {
                case 0:
                    return (Expression.Call(method(nameof(LeaseOf)), a), kept(item => item.A));
                case 1:
                    return (Expression.Call(method(nameof(LeaseOf)), b), kept(item => item.B));
                case 2:
                    return (Expression.Call(method(nameof(LeaseOf)), Expression.Add(a, b)), kept(item => item.A + item.B));
                case 3:
                {
                    var ((one, first), (other, second)) = (any(depth - 1), any(depth - 1));
                    return (Expression.Condition(Expression.GreaterThan(a, b), one, other), item => item.A > item.B ? first(item) : second(item));
                }
                case 4:
                {
                    var (one, first) = any(depth - 1);
                    return (Expression.Call(method(nameof(Back)), one), kept(first));
                }
                default:
                {
                    var (one, first) = any(depth - 1);
                    return (Expression.Call(method(nameof(Checked)), one, a), item => first(item) is var number && item.A == 0 ? throw new InvalidOperationException() : number);
                }
            }
        }
        var parts = Enumerable.Range(0, random.Next(1, 4)).Select(_ => any(2)).ToArray();
        var way = Expression.Lambda<Func<Item, Shown>>(Expression.New(typeof(Shown).GetConstructors()[0], Expression.NewArrayInit(typeof(Lease), parts.Select(part => part.Item1))), element);
        lambda = way.ToString();
        var items = new ObservableCollection<Item>(Enumerable.Range(0, isAlone ? 1 : 3).Select(_ => new Item { A = random.Next(4), B = random.Next(4) }));
        var observer = new CollectionObserver();
        observer.UnhandledException += (_, e) => e.Handled = e.Exception is EvaluationFaultException;
        var all = observer.ObserveReadOnlyList(items);
        var shown = all.ObserveSelect(way);
        var ofA = isAlone ? null : all.ObserveSelect(item => LeaseOf(item.A));
        var groups = ofA?.ObserveGroupBy(lease => lease);
        var different = ofA?.ObserveDistinct();
        var own = isAlone ? null : all.ObserveGroupBy(item => LeaseOf(item.B));
        ofA?.Dispose();
        var log = "at first";
        for (var step = 0; step < 16; ++step)
        {
            ++looks;
            var isFaulted = false;
            var wanted = new HashSet<int>();
            void look(IEnumerable<Lease> those, IEnumerable<int> numbers, string what)
            {
                var (now, then) = (those.ToArray(), numbers.ToArray());
                if (!now.Select(lease => lease.Number).SequenceEqual(then) || now.Any(lease => lease.HasEnded))
                    throw new InvalidOperationException($"{what} {string.Join(' ', now.Select(lease => lease.HasEnded ? $"{lease.Number}, gone" : $"{lease.Number}"))}, not {string.Join(' ', then)}, after {log}");
                wanted.UnionWith(then);
            }
            for (var i = 0; i < items.Count; ++i)
            {
                int[]? numbers = null;
                try
                {
                    numbers = Array.ConvertAll(parts, part => part.Item2(items[i]));
                }
                catch (InvalidOperationException)
                {
                    isFaulted = true;
                }
                if (numbers is null != shown[i] is null)
                    throw new InvalidOperationException($"{(numbers is null ? "shows something" : "is faulted")} after {log}");
                if (numbers is not null)
                    look(shown[i].Leases, numbers, "shows");
            }
            if (groups is not null)
            {
                look(groups.Select(grouping => grouping.Key).OrderBy(lease => lease.Number), items.Select(item => item.A).Distinct().Order(), "groups");
                look(different!.OrderBy(lease => lease.Number), items.Select(item => item.A).Distinct().Order(), "different");
                look(own!.Select(grouping => grouping.Key).OrderBy(lease => lease.Number), items.Select(item => item.B).Distinct().Order(), "own");
            }
            foreach (var item in items)
                wanted.UnionWith(item.Got.Values);
            if (!isFaulted && !leases.Where(lease => !lease.HasEnded).Select(lease => lease.Number).Order().SequenceEqual(wanted.Order()))
                throw new InvalidOperationException($"{string.Join(' ', leases.Where(lease => !lease.HasEnded).Select(lease => lease.Number))} live, not {string.Join(' ', wanted.Order())}, after {log}");
            var one = items.Count > 0 ? items[random.Next(items.Count)] : null;
            switch (random.Next(isAlone ? 4 : 6))
            {
                case 0 when one is not null:
                    one.A = random.Next(4);
                    log += $"; A = {one.A}";
                    break;
                case 1 when one is not null:
                    one.B = random.Next(4);
                    log += $"; B = {one.B}";
                    break;
                case 2 or 3 when one is not null:
                    log += "; both are swapped";
                    one.Swap();
                    break;
                case 4 when one is not null:
                    log += "; one leaves";
                    items.Remove(one);
                    break;
                case 5:
                    log += "; another";
                    items.Insert(0, new() { A = random.Next(4), B = random.Next(4) });
                    break;
            }
        }
        foreach (var query in new IDisposable?[] { all, shown, groups, different, own }.OrderBy(_ => random.Next()))
            query?.Dispose();
        if (leases.Count(lease => lease.TimesDisposed != lease.HandedOut) is > 0 and var wrong)
            throw new InvalidOperationException($"{wrong} not disposed of as often as handed out at the end, after {log}");
    }

    [return: DisposeWhenDiscarded]
    internal static Lease Back(Lease one) =>
        one.Again();

    internal static Lease Checked(Lease one, int number) =>
        number == 0 ? throw new InvalidOperationException("none") : one;

    [return: DisposeWhenDiscarded]
    internal static Lease LeaseOf(int number) =>
        (known.TryGetValue(number, out var lease) && !lease.HasEnded ? lease : known[number] = new(number)).Again();

    internal sealed class Shown(Lease[] leases)
    {
        public Lease[] Leases { get; } = leases;
    }

    internal sealed class Lease :
        IDisposable
    {
        internal Lease(int number)
        {
            Number = number;
            leases.Add(this);
        }

        internal int HandedOut { get; private set; }

        internal bool HasEnded =>
            TimesDisposed >= HandedOut;

        internal int Number { get; }
        internal int TimesDisposed { get; private set; }

        internal Lease Again()
        {
            ++HandedOut;
            return this;
        }

        public void Dispose() =>
            ++TimesDisposed;
    }

    internal sealed class Item :
        INotifyPropertyChanged
    {
        int a;
        int b;

        public int A
        {
            get => a;
            set
            {
                a = value;
                PropertyChanged?.Invoke(this, new(nameof(A)));
            }
        }

        public int B
        {
            get => b;
            set
            {
                b = value;
                PropertyChanged?.Invoke(this, new(nameof(B)));
            }
        }

        /// <summary>
        /// The number each place of the lambda got last for this element
        /// </summary>
        internal Dictionary<int, int> Got { get; } = [];

        public event PropertyChangedEventHandler? PropertyChanged;

        internal void Swap()
        {
            (a, b) = (b, a);
            PropertyChanged?.Invoke(this, new(null));
        }
    }
}
