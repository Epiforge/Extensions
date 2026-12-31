namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Has consumers ask for few different chains of queries, so that many are equal, also in handlers, and compares each with LINQ
/// </summary>
sealed class RandomTwins(int seed)
{
    static long asked;
    static long looks;

    readonly Runner captain = new("captain", 5);
    /// <summary>
    /// Those which stay until the end, so that lambdas may read them
    /// </summary>
    readonly List<(IObservableCollectionQuery<Runner> Query, Func<List<Runner>> Expected, string Name)> lasting = [];
    IObservableCollectionQuery<Runner> list = null!;
    readonly List<(IObservableCollectionQuery<Runner> Query, Func<List<Runner>> Expected, string Name)> consumers = [];
    readonly CollectionObserver observer = new();
    IObservableCollectionQuery<Runner>? everybody;
    readonly Random random = new(seed);
    readonly ObservableCollection<Runner> runners = [];
    readonly List<Runner> silent = [];
    int depth;
    string? wrong;

    internal static int Run(int seed, int seeds)
    {
        var wrongs = 0;
        for (var i = seed; i < seed + seeds; ++i)
            if (new RandomTwins(i).Race() is { } wrong)
            {
                ++wrongs;
                Console.WriteLine($"seed {i}: {wrong}");
            }
        Console.WriteLine($"{(wrongs == 0 ? "held" : $"{wrongs} wrong")}: seeds {seed} to {seed + seeds - 1}, {asked:N0} chains asked for, {looks:N0} looks");
        return wrongs == 0 ? 0 : 1;
    }

    /// <summary>
    /// Asks for one, two or three operators over the list, each of which is one of a few
    /// </summary>
    (IObservableCollectionQuery<Runner> Query, Func<List<Runner>> Expected, string Name) Ask()
    {
        ++asked;
        IObservableCollectionQuery<Runner> query;
        Func<IEnumerable<Runner>> expected;
        string name;
        var isOverAnother = consumers.Count > 0 && random.Next(3) == 0;
        var below = isOverAnother ? consumers[random.Next(consumers.Count)] : default;
        isOverAnother = isOverAnother && below.Query.Count <= 8 && below.Name.Length < 200;
        if (isOverAnother)
        {
            (query, name) = (below.Query, $"({below.Name})");
            expected = () => depth > 0 ? below.Query : below.Expected();
        }
        else
            (query, expected, name) = (observer.ObserveReadOnlyList(runners), () => runners, "list");
        for (var left = random.Next(1, 4); left > 0; --left)
        {
            var before = query;
            var from = expected;
            var (runner, least) = (Expression.Parameter(typeof(Runner)), random.Next(3) * 3);
            var minutes = Expression.Property(runner, nameof(Runner.Minutes));
            var isDescending = random.Next(2) == 0;
            switch (random.Next(20))
            {
                case 0:
                    query = before.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.GreaterThan(minutes, Expression.Constant(least)), runner));
                    expected = () => from().Where(one => one.Minutes > least);
                    name += $", above {least}";
                    break;
                case 1:
                    query = before.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.LessThan(minutes, Expression.Property(Expression.Constant(captain), nameof(Runner.Minutes))), runner));
                    expected = () => from().Where(one => one.Minutes < captain.Minutes);
                    name += ", ahead of the captain";
                    break;
                case 2:
                    query = before.ObserveOrderBy(one => one.Minutes, isDescending);
                    expected = () => isDescending ? from().OrderByDescending(one => one.Minutes) : from().OrderBy(one => one.Minutes);
                    name += isDescending ? ", slowest first" : ", fastest first";
                    break;
                case 3:
                    query = before.ObserveOrderBy((one => one.Minutes % 3, isDescending), (one => one.Name, false));
                    expected = () => (isDescending ? from().OrderByDescending(one => one.Minutes % 3) : from().OrderBy(one => one.Minutes % 3)).ThenBy(one => one.Name);
                    name += $", by two keys, {isDescending}";
                    break;
                case 4:
                    using (var lookup = before.ObserveToLookup(one => one.Minutes % 3))
                    {
                        var rest = random.Next(3);
                        query = lookup[rest].ObserveWhere(one => one.Name != "7");
                        expected = () => from().Where(one => one.Minutes % 3 == rest && one.Name != "7");
                        name += $", those with the rest {rest}";
                    }
                    break;
                case 5:
                    using (var minutesAndRunners = before.ObserveSelect(one => new KeyValuePair<int, Runner>(one.Minutes % 3, one)))
                    using (var those = minutesAndRunners.ObserveWhere(pair => pair.Key > 0))
                        query = those.ObserveSelect(pair => pair.Value);
                    expected = () => from().Where(one => one.Minutes % 3 > 0);
                    name += ", by pairs";
                    break;
                case 6:
                    query = before.ObserveWhere(one => FastOnes(everybody!, one.Minutes).Count > one.Minutes);
                    expected = () => from().Where(one => runners.Count(other => other.Minutes < 5) > one.Minutes);
                    name += ", fewer minutes than there are fast ones";
                    break;
                case 7:
                    query = before.ObserveWhere(one => 12 / one.Minutes > 2);
                    expected = () => from().Where(one => one.Minutes is > 0 and < 5);
                    name += ", with a fault";
                    break;
                case 8:
                    using (var groups = before.ObserveGroupBy(one => one.Minutes % 3))
                        query = groups.ObserveSelectMany(group => group);
                    expected = () => from().GroupBy(one => one.Minutes % 3).SelectMany(group => group);
                    name += ", grouped";
                    break;
                case 9:
                    query = before.ObserveSelectMany(one => Often(one, one.Minutes));
                    expected = () => from().SelectMany(one => Often(one, one.Minutes));
                    name += ", each as often as half its minutes";
                    break;
                case 10 when !name.Contains("all fast ones"):
                    var own = ++asked;
                    using (var those = before.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.GreaterThan(minutes, Expression.Constant((int)-own)), runner)))
                        query = those.ObserveSelectMany(one => FastOnes(everybody!, one.Minutes));
                    expected = () => from().SelectMany(_ => runners.Where(other => other.Minutes < 5));
                    name += ", a filter of its own, all fast ones for each";
                    break;
                case 11:
                    var its = ++asked;
                    using (var those = before.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.GreaterThan(minutes, Expression.Constant((int)-its)), runner)))
                        query = those.ObserveWhere(one => FastOnes(everybody!, one.Minutes).Count > one.Minutes);
                    expected = () => from().Where(one => runners.Count(other => other.Minutes < 5) > one.Minutes);
                    name += ", a filter of its own, fewer minutes than there are fast ones";
                    break;
                case 12:
                    query = isDescending ? before.ObserveConcat(everybody!) : everybody!.ObserveConcat(before);
                    expected = () => isDescending ? from().Concat(runners) : runners.Concat(from());
                    name += isDescending ? ", then everybody" : ", everybody first";
                    break;
                case 13:
                    query = isDescending ? before.ObserveAppend(captain) : before.ObservePrepend(captain);
                    expected = () => isDescending ? from().Append(captain) : from().Prepend(captain);
                    name += isDescending ? ", then the captain" : ", the captain first";
                    break;
                case 14:
                    using (var quiet = observer.ObserveEnumerable(silent))
                        query = before.ObserveConcat(quiet);
                    var there = silent.ToList();
                    expected = () => from().Concat(there);
                    name += $", then {there.Count} silent ones";
                    break;
                case 15:
                    query = before.ObserveDistinct();
                    expected = () => from().Distinct();
                    name += ", distinct";
                    break;
                case 16:
                    query = before.ObserveSlice(least..^1);
                    expected = () => from().Take(least..^1);
                    name += $", from {least} but the last";
                    break;
                case 17:
                    query = before.ObserveIndividualChanges();
                    name += ", one by one";
                    break;
                case 18:
                    query = before.ObserveWhere(one => HowMany(everybody!).Evaluation.Result > one.Minutes && LastOf(everybody!).Evaluation.Result != one);
                    expected = () => from().Where(one => runners.Count > one.Minutes && runners[^1] != one);
                    name += ", fewer minutes than there are runners, but the last";
                    break;
                default:
                    using (var things = before.ObserveCast<object>())
                        query = things.ObserveOfType<Runner>();
                    name += ", cast";
                    break;
            }
            if (!isOverAnother)
                before.Dispose();
            isOverAnother = false;
        }
        return (query, () => [.. expected()], name);
    }

    [return: DisposeWhenDiscarded]
    static IObservableCollectionQuery<Runner> FastOnes(IObservableCollectionQuery<Runner> everybody, int minutes) =>
        minutes >= 0 ? everybody.ObserveWhere(other => other.Minutes < 5) : throw new ArgumentOutOfRangeException(nameof(minutes));

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<int> HowMany(IObservableCollectionQuery<Runner> everybody) =>
        everybody.ObserveCount();

    [return: DisposeWhenDiscarded]
    static IObservableScalarQuery<Runner?> LastOf(IObservableCollectionQuery<Runner> everybody) =>
        everybody.ObserveLastOrDefault();

    static IEnumerable<Runner> Often(Runner runner, int minutes) =>
        Enumerable.Repeat(runner, minutes / 2);

    void Change()
    {
        if (random.Next(10) == 0)
            silent.Add(new($"{random.Next(20)}", random.Next(10)));
        switch (random.Next(8))
        {
            case 0 or 1:
                runners.Insert(random.Next(runners.Count + 1), new($"{random.Next(20)}", random.Next(10)));
                break;
            case 2 when runners.Count > 0:
                runners.RemoveAt(random.Next(runners.Count));
                break;
            case 3 when runners.Count > 0:
                runners.Move(random.Next(runners.Count), random.Next(runners.Count));
                break;
            case 4:
                captain.Minutes = random.Next(10);
                break;
            default:
                if (runners.Count > 0)
                    runners[random.Next(runners.Count)].Minutes = random.Next(10);
                break;
        }
    }

    void Look(in (IObservableCollectionQuery<Runner> Query, Func<List<Runner>> Expected, string Name) consumer, string when)
    {
        ++looks;
        if (wrong is null && !consumer.Query.SequenceEqual(consumer.Expected()))
            wrong = $"{when}, {consumer.Name}: [{string.Join(' ', consumer.Query.Select(one => one.Minutes))}] and not [{string.Join(' ', consumer.Expected().Select(one => one.Minutes))}]";
    }

    /// <summary>
    /// Asks for another chain while a change is told, and now and then keeps it
    /// </summary>
    void Meet(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (depth > 0)
            return;
        ++depth;
        for (var left = consumers.Count > 0 ? 3 : 0; left > 0; --left)
            MeetAgain();
        if (random.Next(2) > 0)
        {
            --depth;
            return;
        }
        var consumer = Ask();
        Look(consumer, "in a handler");
        if (random.Next(2) == 0)
            consumers.Add(consumer);
        else
            consumer.Query.Dispose();
        --depth;
    }

    /// <summary>
    /// Asks for one of two filters over what a consumer has, so that it often is one which was asked for before in the same change
    /// </summary>
    void MeetAgain()
    {
        ++asked;
        var isAbove = random.Next(2) == 0;
        var isByCount = !isAbove && random.Next(2) == 0;
        var runner = Expression.Parameter(typeof(Runner));
        var below = isAbove ? consumers[random.Next(consumers.Count)] : lasting[random.Next(lasting.Count)];
        (IObservableCollectionQuery<Runner> Query, Func<List<Runner>> Expected, string Name) consumer =
        (
            isAbove ? below.Query.ObserveWhere(one => one.Minutes > 2)
                : isByCount ? list.ObserveWhere(Expression.Lambda<Func<Runner, bool>>(Expression.LessThan(Expression.Property(runner, nameof(Runner.Minutes)), Expression.Property(Expression.Constant(below.Query), nameof(below.Query.Count))), runner))
                : list.ObserveWhere(one => FastOnes(below.Query, one.Minutes).Count > one.Minutes),
            isAbove ? () => [.. (depth > 0 ? below.Query : (IEnumerable<Runner>)below.Expected()).Where(one => one.Minutes > 2)]
                : isByCount ? () => [.. list.Where(one => one.Minutes < (depth > 0 ? below.Query : (IEnumerable<Runner>)below.Expected()).Count())]
                : () => [.. list.Where(one => (depth > 0 ? below.Query : (IEnumerable<Runner>)below.Expected()).Count(other => other.Minutes < 5) > one.Minutes)],
            $"({below.Name}), again {(isAbove ? "above 2" : isByCount ? "by its count" : "by its fast ones")}"
        );
        Look(consumer, "again in a handler");
        if (random.Next(4) == 0 && below.Name.Length < 200)
            consumers.Add(consumer);
        else
            consumer.Query.Dispose();
    }

    string? Race()
    {
        for (var i = 0; i < 5; ++i)
            runners.Add(new($"{i}", random.Next(10)));
        everybody = observer.ObserveReadOnlyList(runners);
        list = observer.ObserveReadOnlyList(runners);
        while (lasting.Count < 3)
        {
            lasting.Add(Ask());
            lasting[^1].Query.CollectionChanged += Meet;
        }
        for (var step = 0; step < 60 && wrong is null; ++step)
        {
            if (random.Next(3) == 0)
            {
                var consumer = Ask();
                Look(consumer, $"step {step}, just made");
                if (random.Next(2) == 0)
                    consumer.Query.CollectionChanged += Meet;
                consumers.Add(consumer);
            }
            if (consumers.Count > 0 && random.Next(consumers.Count > 12 ? 2 : 5) == 0)
            {
                var at = random.Next(consumers.Count);
                consumers[at].Query.Dispose();
                consumers.RemoveAt(at);
            }
            Change();
            foreach (var consumer in consumers.Concat(lasting))
                Look(consumer, $"step {step}");
        }
        foreach (var consumer in consumers)
            consumer.Query.Dispose();
        foreach (var one in lasting)
            one.Query.Dispose();
        list.Dispose();
        everybody.Dispose();
        return wrong
            ?? (observer.QueriesHeld > 0 ? $"{observer.QueriesHeld} are still held" : null)
            ?? (captain.IsHeard || runners.Any(one => one.IsHeard) ? "somebody is still heard" : null);
    }
}
