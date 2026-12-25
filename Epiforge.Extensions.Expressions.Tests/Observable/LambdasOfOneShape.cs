namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
public class LambdasOfOneShape
{
    public class Told :
        INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Tell([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new(name));
    }

    public sealed class Item :
        Told
    {
        int rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Tell();
            }
        }

        public string? Name { get; init; }
    }

    public class Quiet
    {
        public virtual int Limit { get; set; }
    }

    public sealed class Loud :
        Quiet,
        INotifyPropertyChanged
    {
        int limit;

        public override int Limit
        {
            get => limit;
            set
            {
                limit = value;
                PropertyChanged?.Invoke(this, new(nameof(Limit)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public struct Span
    {
        public int From;
        public int To;

        public readonly bool Holds(int number) =>
            number >= From && number <= To;
    }

    public sealed record Range(int From, int To)
    {
        public bool Holds(int number) =>
            number >= From && number <= To;
    }

    public sealed class Page :
        Told
    {
        int least;
        Page? next;

        public static int Common { get; set; } = 4;

        public ObservableCollection<int> Allowed { get; } = [];

        public int Field;

        public int Least
        {
            get => least;
            set
            {
                least = value;
                Tell();
            }
        }

        public Page? Next
        {
            get => next;
            set
            {
                next = value;
                Tell();
            }
        }

        public bool Admits(int number) =>
            number > Field;
    }

    static readonly string[] kinds =
    [
        "field", "property", "path", "method", "collection", "constant collection", "structure", "made", "conditional", "and", "coalesce", "try", "static", "two objects", "one object twice", "constant structure", "quoted"
    ];

    static IEnumerable<object[]> Kinds =>
        kinds.SelectMany(kind => new object[][] { [kind, false], [kind, true] });

    static bool Quoted(int number, Expression<Func<int, bool>> test) =>
        test.Compile()(number);

    static Expression<Func<Item, bool>> Lambda(string kind, Page page)
    {
        var span = new Span { From = page.Field, To = page.Field + 5 };
        var other = page.Next!;
        var item = Expression.Parameter(typeof(Item), "item");
        var rank = Expression.Property(item, nameof(Item.Rank));
        Expression Least(Page of) => Expression.Property(Expression.Constant(of), nameof(Page.Least));
        switch (kind)
        {
            case "field":
                return x => x.Rank > page.Field;
            case "property":
                return x => x.Rank > page.Least;
            case "path":
                return x => x.Rank > page.Next!.Least;
            case "method":
                return x => page.Admits(x.Rank);
            case "collection":
                var allowed = page.Allowed;
                return x => allowed.Contains(x.Rank);
            case "constant collection":
                return Expression.Lambda<Func<Item, bool>>(Expression.Call(Expression.Constant(page.Allowed), nameof(page.Allowed.Contains), null, rank), item);
            case "structure":
                return x => span.Holds(x.Rank);
            case "made":
                return x => new Range(page.Least, page.Least + 5).Holds(x.Rank);
            case "conditional":
                return x => x.Rank % 2 == 0 ? x.Rank > page.Least : x.Rank > page.Next!.Least;
            case "and":
                return x => x.Rank > 3 && x.Rank > page.Least;
            case "coalesce":
                return x => (x.Name ?? page.Least.ToString()).Length > 1;
            case "static":
                return x => x.Rank > Page.Common + page.Field;
            case "quoted":
                return x => Quoted(x.Rank, y => y > page.Field);
            case "constant structure":
                return Expression.Lambda<Func<Item, bool>>(Expression.Call(Expression.Constant(span), nameof(Span.Holds), null, rank), item);
            case "two objects":
                return Expression.Lambda<Func<Item, bool>>(Expression.GreaterThan(rank, Expression.Subtract(Expression.Add(Least(page), Least(other)), Expression.Constant(5))), item);
            case "one object twice":
                return Expression.Lambda<Func<Item, bool>>(Expression.GreaterThan(rank, Expression.Subtract(Expression.Add(Least(page), Least(page)), Expression.Constant(5))), item);
            default:
                return Expression.Lambda<Func<Item, bool>>(Expression.TryCatch(Expression.GreaterThan(Expression.Divide(Expression.Constant(20), rank), Least(page)), Expression.Catch(typeof(DivideByZeroException), Expression.GreaterThan(Least(other), Expression.Constant(5)))), item);
        }
    }

    static Page MadePage(Random random)
    {
        var page = new Page { Field = random.Next(10), Least = random.Next(10), Next = new() { Least = random.Next(10) } };
        for (var i = 0; i < 3; ++i)
            page.Allowed.Add(random.Next(10));
        return page;
    }

    static ObservableCollection<Item> Items() =>
        [.. Enumerable.Range(0, 10).Select(i => new Item { Rank = i, Name = i % 3 == 0 ? null : new('n', i % 3) })];

    static CollectionObserver Observer(bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));

    static CollectionObserver Keeping(int compiledLambdasKept, bool observesElementsDirectly) =>
        new(new ExpressionObserver(new ExpressionObserverOptions { CompiledLambdasKept = compiledLambdasKept, ObservesElementsDirectly = observesElementsDirectly }));

    static void AssertShows(IEnumerable<Item> items, Expression<Func<Item, bool>> lambda, IEnumerable<Item> shown, string when) =>
        Assert.AreEqual(string.Join(",", items.Where(lambda.Compile()).Select(item => item.Rank)), string.Join(",", shown.Select(item => item.Rank)), $"{when}: {lambda}");

    /// <summary>
    /// Queries over lambdas of one shape live beside each other, each over what its own lambda captured, whatever of it changes and in whatever order they are let go of
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void EachAnswersForWhatItsOwnLambdaCaptured(string kind, bool observesElementsDirectly)
    {
        var random = new Random(7);
        var items = Items();
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(items);
        var announces = kind is not ("field" or "method" or "structure" or "constant structure" or "static" or "quoted");
        for (var round = 0; round < 4; ++round)
        {
            var pages = Enumerable.Range(0, 6).Select(_ => MadePage(random)).ToArray();
            var lambdas = pages.Select(page => Lambda(kind, page)).ToArray();
            var queries = lambdas.Select(lambda => source.ObserveWhere(lambda)).ToArray();
            void AssertAllShow(string when)
            {
                for (var i = 0; i < queries.Length; ++i)
                    AssertShows(items, lambdas[i], queries[i], when);
            }
            AssertAllShow("built");
            for (var i = 0; i < pages.Length && announces; ++i)
            {
                pages[i].Least = random.Next(10);
                AssertAllShow("a captured object changed");
                pages[i].Next!.Least = random.Next(10);
                AssertAllShow("an object it leads to changed");
                pages[i].Allowed.Add(random.Next(10));
                AssertAllShow("its collection changed");
                if (kind is "path" or "conditional")
                {
                    pages[i].Next = new() { Least = random.Next(10) };
                    AssertAllShow("it leads to another");
                }
            }
            for (var i = 0; i < items.Count; ++i)
                items[i].Rank = random.Next(10);
            AssertAllShow("the elements changed");
            queries[0].Dispose();
            queries = queries[1..];
            lambdas = lambdas[1..];
            items.Add(new() { Rank = random.Next(10) });
            AssertAllShow("the first was let go of");
            foreach (var query in queries)
                query.Dispose();
        }
    }

    /// <summary>
    /// Code is generated for a shape once, not for each lambda of it, but for a lambda which holds a quoted one
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void NoCodeIsGeneratedForAnotherLambdaOfAShape(string kind, bool observesElementsDirectly)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return;
        var random = new Random(7);
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(Items());
        using var first = source.ObserveWhere(Lambda(kind, MadePage(random)));
        for (var i = 0; i < 50; ++i)
            source.ObserveWhere(Lambda(kind, MadePage(random))).Dispose();
        var before = System.Runtime.JitInfo.GetCompiledMethodCount(true);
        for (var i = 0; i < 20; ++i)
            source.ObserveWhere(Lambda(kind, MadePage(random))).Dispose();
        var generated = System.Runtime.JitInfo.GetCompiledMethodCount(true) - before;
        if (kind == "quoted")
            Assert.IsTrue(generated >= 20);
        else
            Assert.AreEqual(0, generated);
    }

    static Expression<Func<Item, bool>> Over(Quiet quiet) =>
        OverConstant(Expression.Property(Expression.Constant(quiet, typeof(Quiet)), nameof(Quiet.Limit)));

    static Expression<Func<Item, bool>> OverConstant(Expression limit)
    {
        var item = Expression.Parameter(typeof(Item), "item");
        return Expression.Lambda<Func<Item, bool>>(Expression.GreaterThan(Expression.Property(item, nameof(Item.Rank)), limit), item);
    }

    /// <summary>
    /// A captured object which announces its changes is listened to, though another lambda alike was first observed over one which does not, or over none
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatACapturedObjectCanAnnounceIsOfItAlone(bool observesElementsDirectly)
    {
        var items = Items();
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(items);
        var quiet = new Quiet { Limit = 3 };
        var loud = new Loud { Limit = 3 };
        using var overQuiet = source.ObserveWhere(Over(quiet));
        using var overLoud = source.ObserveWhere(Over(loud));
        var alone = new Loud { Limit = 5 };
        using var overAlone = source.ObserveWhere(Over(alone));
        loud.Limit = 7;
        Assert.AreEqual("4,5,6,7,8,9", string.Join(",", overQuiet.Select(item => item.Rank)));
        Assert.AreEqual("8,9", string.Join(",", overLoud.Select(item => item.Rank)));
        Assert.AreEqual("6,7,8,9", string.Join(",", overAlone.Select(item => item.Rank)));
    }

    /// <summary>
    /// A captured object a lambda holds as two types is each of them where it holds it so
    /// </summary>
    [TestMethod]
    public void AnObjectHeldAsTwoTypesIsEachOfThem()
    {
        var observer = new ExpressionObserver();
        for (var rank = 1; rank < 4; ++rank)
        {
            var held = new Item { Rank = rank };
            var body = Expression.Condition(Expression.TypeIs(Expression.Constant(held, typeof(object)), typeof(Item)), Expression.Property(Expression.Constant(held), nameof(Item.Rank)), Expression.Constant(0));
            using var observation = observer.Observe(Expression.Lambda<Func<Item, int>>(body, Expression.Parameter(typeof(Item))), new Item());
            Assert.AreEqual((null, rank), observation.Evaluation);
        }
    }

    /// <summary>
    /// Lambdas alike but for what they catch each catch that
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsCaughtIsWhatTheLambdaSays(bool isOtherFirst)
    {
        var observer = new ExpressionObserver();
        (Type?, int) Seen(Type caught)
        {
            var parameter = Expression.Parameter(typeof(Item));
            using var observation = observer.Observe(Expression.Lambda<Func<Item, int>>(Expression.TryCatch(Expression.Divide(Expression.Constant(1), Expression.Property(parameter, nameof(Item.Rank))), Expression.Catch(caught, Expression.Constant(-1))), parameter), new Item());
            return (observation.Evaluation.Fault?.GetType(), observation.Evaluation.Result);
        }
        if (isOtherFirst)
            Seen(typeof(FormatException));
        Assert.AreEqual((null, -1), Seen(typeof(DivideByZeroException)));
        Assert.AreEqual((typeof(DivideByZeroException), 0), Seen(typeof(FormatException)));
    }

    static string Written(int number, Expression<Func<int, bool>> test) =>
        $"{number} {test}";

    /// <summary>
    /// A lambda quoted within another is given to what takes it as it was written
    /// </summary>
    [TestMethod]
    public void AQuotedLambdaIsGivenAsItWasWritten()
    {
        var observer = new ExpressionObserver();
        for (var rank = 1; rank < 4; ++rank)
        {
            var item = new Item { Rank = rank };
            Expression<Func<Item, string>> lambda = x => Written(x.Rank, y => y > item.Rank);
            using var observation = observer.Observe(lambda, item);
            Assert.AreEqual((null, lambda.Compile()(item)), observation.Evaluation);
        }
    }

    /// <summary>
    /// Lambdas alike but for a constant's value, type or representation, or a method's or an operator's variant, are each answered for themselves
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LambdasNearlyAlikeAreToldApart(bool observesElementsDirectly)
    {
        var items = Items();
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(items);
        Expression<Func<Item, bool>>[] lambdas =
        [
            x => x.Rank > 3,
            x => x.Rank > 4,
            x => x.Rank > 3L,
            x => 1 / (x.Rank * 0.0) > 0,
            x => 1 / (x.Rank * -0.0) > 0,
            x => (x.Rank * 1.0m).ToString().Length > 3,
            x => (x.Rank * 1.00m).ToString().Length > 3,
            x => (object)x.Rank == (object)3,
            x => ((object)x.Rank).Equals(3),
            x => ((object)x.Rank).Equals(3L),
            x => checked(x.Rank * int.MaxValue) > 0 || x.Rank > 5,
            x => unchecked(x.Rank * int.MaxValue) > 0 || x.Rank > 5,
            x => new DateTime(1, DateTimeKind.Utc).Kind == DateTimeKind.Utc,
            x => x.Name == null,
            x => x.Name == "nn",
            x => x.Name == "n"
        ];
        lambdas = [.. lambdas.Where(lambda => { try { _ = items.Count(lambda.Compile()); return true; } catch (OverflowException) { return false; } })];
        var queries = lambdas.Concat(lambdas).Select(lambda => (lambda, query: source.ObserveWhere(Expression.Lambda<Func<Item, bool>>(lambda.Body, lambda.Parameters)))).ToArray();
        foreach (var (lambda, query) in queries)
            AssertShows(items, lambda, query, "built");
        items[2].Rank = 12;
        foreach (var (lambda, query) in queries)
        {
            AssertShows(items, lambda, query, "an element changed");
            query.Dispose();
        }
    }

    /// <summary>
    /// Nothing one lambda captured is held for another of its shape
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void WhatALambdaCapturedIsLetGoOfWithItsQuery(string kind, bool observesElementsDirectly)
    {
        var random = new Random(7);
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(Items());
        var captured = ObserveOnce(source, kind, random, out var second);
        for (var i = 0; i < 10 && captured.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(captured.IsAlive);
        second.Dispose();
    }

    /// <summary>
    /// A page which is left and opened again makes its queries again without generating code again
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void AShapeOutlivesItsLastQuery(string kind, bool observesElementsDirectly)
    {
        if (kind == "quoted" || !RuntimeFeature.IsDynamicCodeSupported)
            return;
        var random = new Random(7);
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(Items());
        for (var i = 0; i < 50; ++i)
            _ = ObserveAndLetGo(source, kind, random);
        for (var round = 0; round < 3; ++round)
        {
            for (var i = 0; i < 3; ++i)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            var before = System.Runtime.JitInfo.GetCompiledMethodCount(true);
            _ = ObserveAndLetGo(source, kind, random);
            Assert.AreEqual(0, System.Runtime.JitInfo.GetCompiledMethodCount(true) - before);
        }
    }

    /// <summary>
    /// An app going round more pages than it shows at once makes each one's queries again without generating code again
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GoingRoundManyShapesGeneratesNoCode(bool observesElementsDirectly)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return;
        var random = new Random(7);
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(Items());
        void GoRound()
        {
            for (var i = 0; i < 400; ++i)
                source.ObserveWhere(OverConstant(Expression.Add(Expression.Constant(i), Expression.Property(Expression.Constant(MadePage(random)), nameof(Page.Least))))).Dispose();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        GoRound();
        GoRound();
        var before = System.Runtime.JitInfo.GetCompiledMethodCount(true);
        GoRound();
        Assert.AreEqual(0, System.Runtime.JitInfo.GetCompiledMethodCount(true) - before);
    }

    /// <summary>
    /// Shapes no longer used are kept only up to a number, so that making ever new ones does not hold ever more
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AShapeLongUnusedIsForgotten(bool observesElementsDirectly)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return;
        var random = new Random(7);
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(Items());
        for (var i = 0; i < 50; ++i)
            _ = ObserveAndLetGo(source, "field", random);
        for (var i = 0; i < 1000; ++i)
            source.ObserveWhere(OverConstant(Expression.Constant(i))).Dispose();
        for (var i = 0; i < 3; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        var before = System.Runtime.JitInfo.GetCompiledMethodCount(true);
        _ = ObserveAndLetGo(source, "field", random);
        Assert.AreNotEqual(0, System.Runtime.JitInfo.GetCompiledMethodCount(true) - before);
    }

    static long GeneratedGoingRound(int shapes, int kept, bool observesElementsDirectly)
    {
        var source = Keeping(kept, observesElementsDirectly).ObserveReadOnlyList(Items());
        var generated = 0L;
        for (var round = 0; round < 20; ++round)
        {
            var before = System.Runtime.JitInfo.GetCompiledMethodCount(true);
            for (var i = 0; i < shapes; ++i)
            {
                ObserveShape(source, i);
                for (var j = 0; j < 2; ++j)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }
            }
            generated = System.Runtime.JitInfo.GetCompiledMethodCount(true) - before;
        }
        return generated;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ObserveShape(IObservableCollectionQuery<Item> source, int shape) =>
        source.ObserveWhere(OverConstant(Expression.Constant(shape))).Dispose();

    /// <summary>
    /// As many shapes are kept as the options say, and not one more
    /// </summary>
    [TestMethod]
    [DataRow(1, 0, false, false)]
    [DataRow(1, 0, true, false)]
    [DataRow(3, 3, false, true)]
    [DataRow(3, 3, true, true)]
    [DataRow(4, 3, false, false)]
    [DataRow(4, 3, true, false)]
    public void AsManyShapesAreKeptAsTheOptionsSay(int shapes, int kept, bool observesElementsDirectly, bool areAllKept)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return;
        Assert.AreEqual(areAllKept ? 0L : shapes, GeneratedGoingRound(shapes, kept, observesElementsDirectly));
    }

    /// <summary>
    /// With none kept, lambdas of a shape in use still share it
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AShapeInUseIsSharedThoughNoneIsKept(bool observesElementsDirectly)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return;
        var random = new Random(7);
        var source = Keeping(0, observesElementsDirectly).ObserveReadOnlyList(Items());
        using var first = source.ObserveWhere(Lambda("property", MadePage(random)));
        for (var i = 0; i < 50; ++i)
            _ = ObserveAndLetGo(source, "property", random);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var before = System.Runtime.JitInfo.GetCompiledMethodCount(true);
        _ = ObserveAndLetGo(source, "property", random);
        Assert.AreEqual(0, System.Runtime.JitInfo.GetCompiledMethodCount(true) - before);
    }

    [TestMethod]
    public void TheNumberKeptIsReadFromTheOptionsAsTheObserverIsMade()
    {
        var options = new ExpressionObserverOptions();
        Assert.AreEqual(512, options.CompiledLambdasKept);
        Assert.AreEqual(512, new ExpressionObserver().CompiledLambdasKept);
        options.CompiledLambdasKept = 7;
        var observer = new ExpressionObserver(options);
        options.CompiledLambdasKept = 9;
        Assert.AreEqual(7, observer.CompiledLambdasKept);
    }

    [TestMethod]
    public void ANegativeNumberKeptIsRefused()
    {
        var options = new ExpressionObserverOptions();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.CompiledLambdasKept = -1);
        Assert.AreEqual(512, options.CompiledLambdasKept);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int ObserveAndLetGo(IObservableCollectionQuery<Item> source, string kind, Random random)
    {
        using var query = source.ObserveWhere(Lambda(kind, MadePage(random)));
        return query.Count;
    }

    /// <summary>
    /// A type which can be unloaded is let go of with the last query over it
    /// </summary>
    [TestMethod]
    [DataRow("class", false)]
    [DataRow("class", true)]
    [DataRow("structure", false)]
    [DataRow("structure", true)]
    [DataRow("number", false)]
    [DataRow("number", true)]
    public void ATypeWhichCanBeUnloadedIsLetGoOf(string kind, bool observesElementsDirectly)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return;
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(Items());
        Assert.IsTrue(IsLetGoOf(ObserveOverUnloadable(source, kind)));
        GC.KeepAlive(source);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ObserveOverUnloadable(IObservableCollectionQuery<Item> source, string kind)
    {
        var module = System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(new("Unloadable"), System.Reflection.Emit.AssemblyBuilderAccess.RunAndCollect).DefineDynamicModule("Unloadable");
        object value;
        Expression limit;
        if (kind == "number")
        {
            var made = module.DefineEnum("Number", TypeAttributes.Public, typeof(int));
            made.DefineLiteral("Three", 3);
            value = Enum.ToObject(made.CreateType()!, 3);
            limit = Expression.Call(Expression.Constant(value, typeof(object)), nameof(GetHashCode), null);
        }
        else
        {
            var made = kind == "class" ? module.DefineType("Holder", TypeAttributes.Public) : module.DefineType("Holder", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout, typeof(ValueType));
            made.DefineField("Limit", typeof(int), FieldAttributes.Public);
            value = Activator.CreateInstance(made.CreateType()!)!;
            value.GetType().GetField("Limit")!.SetValue(value, 3);
            limit = Expression.Field(Expression.Constant(value), "Limit");
        }
        using var query = source.ObserveWhere(OverConstant(limit));
        Assert.AreEqual(6, query.Count);
        return new(value.GetType());
    }

    static bool IsLetGoOf(WeakReference reference)
    {
        for (var i = 0; i < 20 && reference.IsAlive; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return !reference.IsAlive;
    }

    /// <summary>
    /// Text the app made and more objects than are looked through are let go of with the query over them
    /// </summary>
    [TestMethod]
    [DataRow("text", false)]
    [DataRow("text", true)]
    [DataRow("boxed", false)]
    [DataRow("boxed", true)]
    [DataRow("many", false)]
    [DataRow("many", true)]
    public void WhateverALambdaHoldsIsLetGoOf(string kind, bool observesElementsDirectly)
    {
        var source = Observer(observesElementsDirectly).ObserveReadOnlyList(Items());
        Assert.IsTrue(IsLetGoOf(ObserveHolding(source, kind)));
        GC.KeepAlive(source);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ObserveHolding(IObservableCollectionQuery<Item> source, string kind)
    {
        var random = new Random(7);
        object[] held = kind switch
        {
            "text" => [new string('t', 300)],
            "boxed" => [300],
            _ => [.. Enumerable.Range(0, 70).Select(_ => MadePage(random))]
        };
        source.ObserveWhere(OverConstant(held.Select(value => (Expression)(value switch
        {
            string => Expression.Property(Expression.Constant(value), nameof(string.Length)),
            int => Expression.Call(Expression.Constant(value, typeof(object)), nameof(GetHashCode), null),
            _ => Expression.Property(Expression.Constant(value), nameof(Page.Least))
        })).Aggregate(Expression.Add))).Dispose();
        return new(held[^1]);
    }

    /// <summary>
    /// A lambda yields the very text, or the very box, which it holds, and not one like it which another of its shape does
    /// </summary>
    [TestMethod]
    public void EachYieldsItsOwnInstance()
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        var item = new Item();
        foreach (var make in new Func<object>[] { () => new string('t', 3), () => 3, () => 3.5m })
            foreach (var held in new[] { make(), make() })
            {
                using var observation = observer.Observe(Expression.Lambda<Func<Item, object>>(Expression.Constant(held, typeof(object)), Expression.Parameter(typeof(Item))), item);
                Assert.AreSame(held, observation.Evaluation.Result);
                var parameter = Expression.Parameter(typeof(Item));
                using var conditional = observer.Observe(Expression.Lambda<Func<Item, object>>(Expression.Condition(Expression.GreaterThan(Expression.Property(parameter, nameof(Item.Rank)), Expression.Constant(-1)), Expression.Constant(held, typeof(object)), Expression.Constant(null)), parameter), item);
                Assert.AreSame(held, conditional.Evaluation.Result);
            }
    }

    /// <summary>
    /// A block the library refuses is refused though it is just what an invocation observed before it was turned into
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABlockIsRefusedWhateverWasObservedBefore(bool isInvocationObserved)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions());
        var item = new Item { Rank = 3 };
        var parameter = Expression.Parameter(typeof(Item));
        var variable = Expression.Variable(typeof(int));
        var body = Expression.Add(Expression.Multiply(variable, variable), Expression.Constant(4));
        var rank = Expression.Property(parameter, nameof(Item.Rank));
        using var invocation = isInvocationObserved ? observer.Observe(Expression.Lambda<Func<Item, int>>(Expression.Invoke(Expression.Lambda<Func<int, int>>(body, variable), rank), parameter), item) : null;
        Assert.ThrowsExactly<NotSupportedException>(() => observer.Observe(Expression.Lambda<Func<Item, int>>(Expression.Block([variable], Expression.Assign(variable, rank), body), parameter), item));
        if (invocation is not null)
            Assert.AreEqual(13, invocation.Evaluation.Result);
    }

    /// <summary>
    /// A shape used again is kept in preference to one which has not been used since
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheShapesUsedLastAreKept(bool observesElementsDirectly)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return;
        var source = Keeping(3, observesElementsDirectly).ObserveReadOnlyList(Items());
        for (var i = 100; i < 150; ++i)
            ObserveShape(source, i);
        foreach (var shape in (int[])[1, 2, 3, 1, 4])
            ObserveShape(source, shape);
        for (var i = 0; i < 3; ++i)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        var before = System.Runtime.JitInfo.GetCompiledMethodCount(true);
        ObserveShape(source, 1);
        Assert.AreEqual(0, System.Runtime.JitInfo.GetCompiledMethodCount(true) - before);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference ObserveOnce(IObservableCollectionQuery<Item> source, string kind, Random random, out IDisposable second)
    {
        var page = MadePage(random);
        var first = source.ObserveWhere(Lambda(kind, page));
        second = source.ObserveWhere(Lambda(kind, MadePage(random)));
        first.Dispose();
        return new(page);
    }
}
