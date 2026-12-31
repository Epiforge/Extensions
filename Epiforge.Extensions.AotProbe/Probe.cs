namespace Epiforge.Extensions.AotProbe;

/// <summary>
/// Exercises observed expressions and queries and reports, one line per check, whether each followed a change as expected, so that a runtime without dynamic code can be compared with one which has it
/// </summary>
public static class Probe
{
    static void Check(List<string> lines, string name, Func<string?> check)
    {
        try
        {
            var failure = check();
            lines.Add(failure is null ? $"PASS {name}" : $"FAIL {name}: {failure}");
        }
        catch (Exception ex)
        {
            lines.Add($"FAIL {name}: {Describe(ex)}");
        }
    }

    static void CheckExpressions(List<string> lines)
    {
        Check(lines, "expression comparison", () => Follows(person => person.Rank > 1, person => person.Rank = 2, false, true));
        Check(lines, "expression arithmetic", () => Follows(person => person.Rank * 2 + person.Score, person => person.Score = 10, 3, 12));
        Check(lines, "expression chain", () => Follows(person => person.Name.Length, person => person.Name = "Beatrice", 3, 8));
        Check(lines, "expression short circuit", () => Follows(person => person.Manager != null && person.Manager.Rank > 0, person => person.Manager = new ProbePerson { Rank = 1 }, false, true));
        Check(lines, "expression static call", () => Follows(person => Math.Max(person.Rank, person.Score), person => person.Score = 7, 1, 7));
        Check(lines, "expression array of names", () =>
        {
            string[] names = ["Bea", "Cyd"];
            return Follows(person => names.Contains(person.Name), person => person.Name = "Bea", false, true);
        });
        Check(lines, "expression array of numbers", () =>
        {
            int[] ranks = [2, 3];
            return Follows(person => ranks.Contains(person.Rank), person => person.Rank = 2, false, true);
        });
        Check(lines, "expression value type property", () => Follows(person => person.Span.TotalMinutes, person => person.Span = TimeSpan.FromMinutes(90), 0.0, 90.0));
        Check(lines, "expression fault and recovery", () =>
        {
            var person = new ProbePerson { Rank = 6 };
            using var observation = new ExpressionObserver().Observe((ProbePerson p) => p.Rank / p.Score, person);
            if (observation.Evaluation.Fault is not DivideByZeroException)
                return $"expected DivideByZeroException, observed {Describe(observation.Evaluation)}";
            person.Score = 2;
            if (observation.Evaluation.Fault is not null || observation.Evaluation.Result != 3)
                return $"expected 3 after recovery, observed {Describe(observation.Evaluation)}";
            return null;
        });
        Check(lines, "expression several arguments", () =>
        {
            var (one, other) = (new ProbePerson { Rank = 1 }, new ProbePerson { Rank = 2 });
            var observer = new ExpressionObserver();
            using var ofTwo = observer.Observe((ProbePerson x, ProbePerson y) => x.Rank * 10 + y.Rank, one, other);
            using var ofThree = observer.Observe((ProbePerson x, ProbePerson y, int z) => (x.Rank * 10 + y.Rank) * z, one, other, 2);
            using var ofAny = observer.Observe<int>((Expression<Func<ProbePerson, int, int>>)((x, y) => x.Rank + y), one, 5);
            var before = $"{ofTwo.Evaluation.Result},{ofThree.Evaluation.Result},{ofAny.Evaluation.Result}";
            one.Rank = 3;
            return Expect(before, "12,24,6", $"{ofTwo.Evaluation.Result},{ofThree.Evaluation.Result},{ofAny.Evaluation.Result}", "32,64,8");
        });
        Check(lines, "expression comparer", () =>
        {
            var comparer = ExpressionEqualityComparer.Default;
            static Expression made(object? value) =>
                Expression.Constant(value);
            return comparer.Equals(made(new DateTime(5)), made(new DateTime(5))) && comparer.Equals(made("a"), made("a")) && !comparer.Equals(made((1.0, "a", 5)), made((1.0, "a", 6))) ? null : "constants were not compared by what is in them";
        });
        Check(lines, "expression substituted method", () =>
        {
            Expression<Func<int, int>> expression = number => Math.Abs(number);
            var other = (Expression<Func<int, int>>)expression.SubstituteMethods((((MethodCallExpression)expression.Body).Method, typeof(Math).GetMethod(nameof(Math.Sign), [typeof(int)])!));
            return other.Compile()(-5) == -1 ? null : "the method was not substituted";
        });
    }

    static void CheckQueries(List<string> lines)
    {
        static CollectionObserver Observer() =>
            new();
        static ObservableRangeCollection<ProbePerson> People() =>
            new(Enumerable.Range(1, 5).Select(i => new ProbePerson { Name = $"P{i}", Rank = i, Score = i * 10 }));
        Check(lines, "query where", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var where = observation.ObserveWhere(person => person.Rank > 2);
            var before = where.Count;
            people[0].Rank = 9;
            return Expect(before, 3, where.Count, 4);
        });
        Check(lines, "query order by", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var ordered = observation.ObserveOrderBy(person => person.Rank);
            var before = string.Join(",", ordered.Select(person => person.Name));
            people[0].Rank = 9;
            return Expect(before, "P1,P2,P3,P4,P5", string.Join(",", ordered.Select(person => person.Name)), "P2,P3,P4,P5,P1");
        });
        Check(lines, "query group by", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var groups = observation.ObserveGroupBy(person => person.Rank % 2);
            static string Shape(IObservableCollectionQuery<IObservableGrouping<int, ProbePerson>> groups) =>
                string.Join(",", groups.OrderBy(group => group.Key).Select(group => $"{group.Key}:{group.Count}"));
            var before = Shape(groups);
            people[0].Rank = 2;
            return Expect(before, "0:2,1:3", Shape(groups), "0:3,1:2");
        });
        Check(lines, "query sum", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var ranks = observation.ObserveSelect(person => person.Rank);
            using var sum = ranks.ObserveSum();
            var before = Describe(sum.Evaluation);
            people[0].Rank = 11;
            return Expect(before, "15", Describe(sum.Evaluation), "25");
        });
        Check(lines, "query select", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var lengths = observation.ObserveSelect(person => person.Name.Length);
            var before = string.Join(",", lengths);
            people[0].Name = "Quinn";
            return Expect(before, "2,2,2,2,2", string.Join(",", lengths), "5,2,2,2,2");
        });
        Check(lines, "query max", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var scores = observation.ObserveSelect(person => person.Score);
            using var max = scores.ObserveMax();
            var before = Describe(max.Evaluation);
            people[0].Score = 99;
            return Expect(before, "50", Describe(max.Evaluation), "99");
        });
        Check(lines, "query keyed by a structure", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var groups = observation.ObserveGroupBy(person => new ValueTuple<int, bool>(person.Rank % 2, person.Score > 30));
            var before = groups.Count;
            people[3].Score = 0;
            return Expect(before, 4, groups.Count, 3);
        });
        Check(lines, "query of dates", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var days = observation.ObserveSelect(person => new DateTime(2026, 1, 1).AddDays(person.Score));
            using var latest = days.ObserveMax();
            var before = latest.Evaluation.Result.DayOfYear;
            people[0].Score = 99;
            return Expect(before, 51, latest.Evaluation.Result.DayOfYear, 100);
        });
        Check(lines, "query of structures", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var standings = observation.ObserveSelect(person => new Standing(person.Rank, person.Score));
            using var first = standings.ObserveFirst();
            var before = first.Evaluation.Result.Score;
            people[0].Score = 99;
            people[0].Score = 98;
            return Expect(before, 10, first.Evaluation.Result.Score, 98);
        });
        Check(lines, "query of structures as objects", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var standings = observation.ObserveSelect(person => (object)new Standing(person.Rank, person.Score));
            using var pairs = observation.ObserveSelect(person => (object)new KeyValuePair<int, long>(person.Rank, person.Score));
            using var texts = standings.ObserveSelect(standing => $"{standing}");
            var before = $"{((Standing)standings[0]).Score} {((KeyValuePair<int, long>)pairs[0]).Value}";
            people[0].Score = 99;
            people[0].Score = 98;
            return Expect(before, "10 10", $"{((Standing)standings[0]).Score} {((KeyValuePair<int, long>)pairs[0]).Value} {texts[0] == standings[0].ToString()}", "98 98 True");
        });
        Check(lines, "query made by a lambda", () =>
        {
            var observer = Observer();
            var team = People();
            var teams = new ObservableRangeCollection<ObservableRangeCollection<ProbePerson>> { team, People() };
            using var observation = observer.ObserveReadOnlyList(teams);
            using var ranks = observation.ObserveSelect(one => observer.ObserveReadOnlyList(one).ObserveSum(person => person.Rank).Evaluation.Result);
            using var all = observation.ObserveSelectMany(one => one);
            using var over = all.ObserveWhere(person => person.Rank > 4);
            var before = $"{string.Join(",", ranks)} {over.Count}";
            team[0].Rank = 11;
            return Expect(before, "15,15 2", $"{string.Join(",", ranks)} {over.Count}", "25,15 3");
        });
        Check(lines, "query made by a lambda from values", () =>
        {
            var observer = Observer();
            var people = People();
            using var observation = observer.ObserveReadOnlyList(people);
            using var pairs = observation.ObserveSelect(person => observer.ObserveReadOnlyList(people).ObserveTake(person.Rank).Count + new ProbeSpan(person.Span).Minutes);
            var before = string.Join(",", pairs);
            people[0].Rank = 3;
            people[1].Span = TimeSpan.FromMinutes(10);
            return Expect(before, "1,2,3,4,5", string.Join(",", pairs), "3,12,3,4,5");
        });
        Check(lines, "query dictionary", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var byName = observation.ObserveToDictionary(person => person.Name, person => person.Rank);
            using var third = byName.ObserveValueForOrDefault("P3");
            var before = Describe(third.Evaluation);
            people[2].Rank = 7;
            return Expect(before, "3", Describe(third.Evaluation), "7");
        });
        Check(lines, "query average and distinct", () =>
        {
            var people = People();
            using var observation = Observer().ObserveReadOnlyList(people);
            using var ranks = observation.ObserveSelect(person => person.Rank);
            using var average = observation.ObserveAverage(person => (double)person.Rank);
            using var distinct = ranks.ObserveDistinct();
            var before = $"{Describe(average.Evaluation)} {distinct.Count}";
            people[0].Rank = 5;
            return Expect(before, "3 5", $"{Describe(average.Evaluation)} {distinct.Count}", "3.8 4");
        });
    }

    static string CompileOutcome()
    {
        Expression<Func<int>> fortyTwo = () => 42;
        return fortyTwo.Compile().Target?.GetType().Name ?? "no target";
    }

    static string Describe(Exception ex)
    {
        var innermost = ex;
        while (innermost.InnerException is { } inner)
            innermost = inner;
        var frames = (innermost.StackTrace ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        frames = [.. frames.Take(1), .. frames.Skip(1).Where(frame => frame.Contains("Epiforge.Extensions.", StringComparison.Ordinal) && !frame.Contains(".AotProbe.", StringComparison.Ordinal)).Take(3)];
        return $"{innermost.GetType().FullName}: {innermost.Message}{(innermost == ex ? string.Empty : $" (thrown as {ex.GetType().FullName})")} | {string.Join(" | ", frames)}";
    }

    static string Describe<TResult>((Exception? Fault, TResult Result) evaluation) =>
        evaluation.Fault is { } fault ? $"fault {fault.GetType().FullName}: {fault.Message}" : Convert.ToString(evaluation.Result, CultureInfo.InvariantCulture) ?? "null";

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The probe reports whether creating a dynamic method throws")]
    static string DynamicMethodOutcome()
    {
        try
        {
            var dynamicMethod = new DynamicMethod("FortyTwo", typeof(int), Type.EmptyTypes);
            var il = dynamicMethod.GetILGenerator();
            il.Emit(OpCodes.Ldc_I4, 42);
            il.Emit(OpCodes.Ret);
            return ((Func<int>)dynamicMethod.CreateDelegate(typeof(Func<int>)))() == 42 ? "works" : "returned the wrong value";
        }
        catch (Exception ex)
        {
            return $"throws {ex.GetType().FullName}: {ex.Message}";
        }
    }

    static string? Expect<T>(T before, T expectedBefore, T after, T expectedAfter) =>
        EqualityComparer<T>.Default.Equals(before, expectedBefore) && EqualityComparer<T>.Default.Equals(after, expectedAfter) ? null : $"expected {expectedBefore} then {expectedAfter}, observed {before} then {after}";

    static string? Follows<TResult>(Expression<Func<ProbePerson, TResult>> expression, Action<ProbePerson> change, TResult expectedBefore, TResult expectedAfter)
    {
        var person = new ProbePerson { Name = "Ann", Rank = 1, Score = 1 };
        using var observation = new ExpressionObserver().Observe(expression, person);
        var before = Describe(observation.Evaluation);
        change(person);
        return Expect(before, Describe(((Exception?)null, expectedBefore)), Describe(observation.Evaluation), Describe(((Exception?)null, expectedAfter)));
    }

    /// <summary>
    /// Runs every check, and every timing unless told not to, and returns the report, beginning with what the runtime says about dynamic code
    /// </summary>
    public static IReadOnlyList<string> Run(string host, bool isToTime = true)
    {
        var lines = new List<string>
        {
            $"host {host}",
            $"framework {RuntimeInformation.FrameworkDescription}",
            $"runtime identifier {RuntimeInformation.RuntimeIdentifier}",
            $"os {RuntimeInformation.OSDescription}",
            $"IsDynamicCodeSupported {RuntimeFeature.IsDynamicCodeSupported}",
            $"IsDynamicCodeCompiled {RuntimeFeature.IsDynamicCodeCompiled}",
            $"DynamicMethod {DynamicMethodOutcome()}",
            $"Compile {CompileOutcome()}",
            $"CanEmitObjectArrayDelegate {SwitchOutcome("System.Linq.Expressions.CanEmitObjectArrayDelegate")}"
        };
        CheckExpressions(lines);
        CheckQueries(lines);
        try
        {
            if (isToTime)
                ProbeTiming.Run(lines);
        }
        catch (Exception ex)
        {
            lines.Add($"timing failed: {Describe(ex)}");
        }
        var failed = lines.Count(line => line.StartsWith("FAIL ", StringComparison.Ordinal));
        var passed = lines.Count(line => line.StartsWith("PASS ", StringComparison.Ordinal));
        lines.Add($"summary {passed} passed, {failed} failed");
        return lines;
    }

    static string SwitchOutcome(string name) =>
        AppContext.TryGetSwitch(name, out var isEnabled) ? isEnabled.ToString() : "unset";
}
