namespace Epiforge.Extensions.Expressions.Instruments;

/// <summary>
/// Lambdas written at random, each together with several which differ from it in one place, all read by one observer in any order and compared with what the compiler makes of them
/// </summary>
static class RandomWritten
{
    static readonly MethodInfo[] unary = [.. new[] { nameof(Half), nameof(Twice) }.Select(Method)];
    static readonly MethodInfo[] binary = [.. new[] { nameof(Mixed), nameof(Turned) }.Select(Method)];

    sealed record Piece(int Kind, int Way, params Piece[] Inside);

    internal static int Run(int firstSeed, int seeds)
    {
        var (bad, looks) = (0, 0L);
        for (var seed = firstSeed; seed < firstSeed + seeds; ++seed)
        {
            var random = new Random(seed);
            var observer = new CollectionObserver();
            observer.UnhandledException += (_, e) => e.Handled = true;
            var expressions = new ExpressionObserver();
            expressions.UnhandledException += (_, e) => e.Handled = true;
            using var all = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([-7, 0, 3, 250]));
            var first = New(random, random.Next(1, 5));
            var written = new List<Piece> { first };
            for (var i = 0; i < 6; ++i)
                written.Add(OneChanged(written[random.Next(written.Count)], random));
            foreach (var piece in written.Concat(written).OrderBy(_ => random.Next()).ToList())
            {
                var number = Expression.Parameter(typeof(int), random.Next(2) == 0 ? "x" : "y");
                var lambda = Expression.Lambda<Func<int, int>>(Written(piece, number), number);
                var compiled = lambda.Compile(true);
                using var query = all.ObserveSelect(lambda);
                using var observed = expressions.Observe(lambda, 3);
                for (var i = 0; i < all.Count; ++i, ++looks)
                    if (Wanted(compiled, all[i]) is var wanted && wanted != query[i] || i == 2 && wanted != observed.Evaluation.Result)
                    {
                        if (++bad <= 8)
                            Console.WriteLine($"seed {seed}: {lambda} of {all[i]} shows {query[i]}, not {wanted}");
                        break;
                    }
            }
        }
        Console.WriteLine($"{(bad == 0 ? "held" : $"{bad} wrong")}: seeds {firstSeed} to {firstSeed + seeds - 1}, {looks:N0} looks");
        return bad == 0 ? 0 : 1;
    }

    static MethodInfo Method(string name) =>
        typeof(RandomWritten).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    static int Half(int number) =>
        number / 2;

    static int Mixed(int one, int other) =>
        one * 3 ^ other;

    static int Turned(int one, int other) =>
        other - one;

    static int Twice(int number) =>
        unchecked(number * 2);

    static Piece New(Random random, int depth)
    {
        var kind = depth == 0 ? random.Next(3) : random.Next(3, 11);
        var inside = kind switch { < 3 => 0, 3 or 4 or 5 or 6 => 1, 7 or 8 or 9 => 2, _ => 3 };
        return new(kind, random.Next(4), [.. Enumerable.Range(0, inside).Select(_ => New(random, random.Next(depth)))]);
    }

    static Piece OneChanged(Piece piece, Random random)
    {
        if (piece.Inside.Length > 0 && random.Next(3) > 0)
        {
            var at = random.Next(piece.Inside.Length);
            return piece with { Inside = [.. piece.Inside.Select((one, i) => i == at ? OneChanged(one, random) : one)] };
        }
        return random.Next(3) == 0 && piece.Inside.Length > 1 ? piece with { Inside = [.. piece.Inside.Reverse()] } : piece with { Way = (piece.Way + random.Next(1, 4)) % 4 };
    }

    static int Wanted(Func<int, int> compiled, int number)
    {
        try
        {
            return compiled(number);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    static Expression Written(Piece piece, ParameterExpression number)
    {
        var inside = Array.ConvertAll(piece.Inside, one => Written(one, number));
        var way = piece.Way;
        return piece.Kind switch
        {
            0 => number,
            1 => Expression.Constant(way * 100 - 100),
            2 => way < 2 ? Expression.Convert(Expression.Constant(way == 0 ? DayOfWeek.Friday : DayOfWeek.Monday), typeof(int)) : Expression.Property(Expression.Constant(new string('a', way)), nameof(string.Length)),
            3 => way switch { 0 => Expression.Negate(inside[0]), 1 => Expression.NegateChecked(inside[0]), 2 => Expression.Negate(inside[0], unary[0]), _ => Expression.OnesComplement(inside[0]) },
            4 => Expression.Convert(way switch { 0 => Expression.Convert(inside[0], typeof(byte)), 1 => Expression.ConvertChecked(inside[0], typeof(byte)), 2 => Expression.Convert(inside[0], typeof(short)), _ => Expression.Convert(inside[0], typeof(long)) }, typeof(int)),
            5 => Expression.Call(unary[way % 2], inside[0]),
            6 => Expression.Invoke(way < 2 ? Within(inside[0], way) : Expression.Lambda(Expression.Add(number, Expression.Constant(way)), number), inside[0]),
            7 => way switch { 0 => Expression.Add(inside[0], inside[1]), 1 => Expression.AddChecked(inside[0], inside[1]), 2 => Expression.Add(inside[0], inside[1], binary[0]), _ => Expression.Add(inside[0], inside[1], binary[1]) },
            8 => way switch { 0 => Expression.Multiply(inside[0], inside[1]), 1 => Expression.MultiplyChecked(inside[0], inside[1]), 2 => Expression.Subtract(inside[0], inside[1]), _ => Expression.SubtractChecked(inside[0], inside[1]) },
            9 => Expression.Call(binary[way % 2], inside[0], inside[1]),
            _ => Expression.Condition(way switch { 0 => Expression.LessThan(inside[0], inside[1]), 1 => Expression.LessThanOrEqual(inside[0], inside[1]), 2 => Expression.Equal(inside[0], inside[1]), _ => Expression.NotEqual(inside[0], inside[1]) }, inside[1], inside[2])
        };

        Expression<Func<int, int>> Within(Expression around, int which)
        {
            var given = Expression.Parameter(typeof(int));
            return Expression.Lambda<Func<int, int>>(which == 0 ? around : Expression.Add(given, around), given);
        }
    }
}
