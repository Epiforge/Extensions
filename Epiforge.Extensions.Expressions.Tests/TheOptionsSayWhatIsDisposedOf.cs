namespace Epiforge.Extensions.Expressions.Tests;

[TestClass]
public class TheOptionsSayWhatIsDisposedOf
{
    static IEnumerable<object[]> Ways()
    {
        static object[] way(string name, Expression<Func<Portrait>> example, Expression<Func<Runner, Portrait>> lambda, Func<ExpressionObserverOptions, bool> add, Func<ExpressionObserverOptions, bool> remove, Func<ExpressionObserverOptions, bool> isSaid) =>
            [name, example, lambda, add, remove, isSaid];
        var type = typeof(Studio);
        var load = type.GetMethod(nameof(Studio.Load))!;
        yield return way("a static method", () => Studio.Load(0), runner => Studio.Load(runner.Minutes), one => one.AddMethodReturnValueDisposal(load), one => one.RemoveMethodReturnValueDisposal(load), one => one.IsMethodReturnValueDisposed(load));
        var studio = new Studio();
        var take = type.GetMethod(nameof(Studio.Take))!;
        yield return way("a method", () => studio.Take(0), runner => studio.Take(runner.Minutes), one => one.AddMethodReturnValueDisposal(take), one => one.RemoveMethodReturnValueDisposal(take), one => one.IsMethodReturnValueDisposed(take));
        var loadAny = type.GetMethod(nameof(Studio.LoadAny))!;
        var ofText = loadAny.MakeGenericMethod(typeof(string));
        yield return way("a generic method", () => Studio.LoadAny<string>(0), runner => Studio.LoadAny<string>(runner.Minutes), one => one.AddMethodReturnValueDisposal(ofText), one => one.RemoveMethodReturnValueDisposal(ofText), one => one.IsMethodReturnValueDisposed(ofText));
        yield return way("a generic method, whatever its types", () => Studio.LoadAny<string>(0), runner => Studio.LoadAny<string>(runner.Minutes), one => one.AddMethodReturnValueDisposal(loadAny.MakeGenericMethod(typeof(int)), true), one => one.RemoveMethodReturnValueDisposal(loadAny), one => one.IsMethodReturnValueDisposed(ofText));
        var portrait = typeof(Sitting).GetProperty(nameof(Sitting.Portrait))!;
        yield return way("a property", () => new Sitting(0).Portrait, runner => new Sitting(runner.Minutes).Portrait, one => one.AddPropertyValueDisposal(portrait), one => one.RemovePropertyValueDisposal(portrait), one => one.IsPropertyValueDisposed(portrait));
        var indexer = type.GetProperty("Item")!;
        yield return way("an indexer", () => studio[0], runner => studio[runner.Minutes], one => one.AddPropertyValueDisposal(indexer), one => one.RemovePropertyValueDisposal(indexer), one => one.IsPropertyValueDisposed(indexer));
        var add = type.GetMethod("op_Addition")!;
        yield return way("an operator", () => studio + 0, runner => studio + runner.Minutes, one => one.AddMethodReturnValueDisposal(add), one => one.RemoveMethodReturnValueDisposal(add), one => one.IsMethodReturnValueDisposed(add));
        var convert = typeof(Sitting).GetMethod("op_Explicit")!;
        yield return way("a conversion", () => (Portrait)new Sitting(0), runner => (Portrait)new Sitting(runner.Minutes), one => one.AddMethodReturnValueDisposal(convert), one => one.RemoveMethodReturnValueDisposal(convert), one => one.IsMethodReturnValueDisposed(convert));
        var branch = new Branch();
        var corner = new Corner();
        static MethodInfo named<T>(string name) =>
            typeof(T).GetMethod(name)!;
        var (inherited, overridden, narrowed, again) = (named<Branch>(nameof(Shop.Develop)), named<Branch>(nameof(Shop.Take)), named<Branch>(nameof(Shop.Make)), named<Corner>(nameof(Shop.Make)));
        yield return way("an inherited method, named through who inherits it", () => branch.Develop(0), runner => branch.Develop(runner.Minutes), one => one.AddMethodReturnValueDisposal(inherited), one => one.RemoveMethodReturnValueDisposal(inherited), one => one.IsMethodReturnValueDisposed(inherited));
        yield return way("an override", () => branch.Take(0), runner => branch.Take(runner.Minutes), one => one.AddMethodReturnValueDisposal(overridden), one => one.RemoveMethodReturnValueDisposal(overridden), one => one.IsMethodReturnValueDisposed(overridden));
        yield return way("an override which yields something narrower", () => branch.Make(0), runner => branch.Make(runner.Minutes), one => one.AddMethodReturnValueDisposal(narrowed), one => one.RemoveMethodReturnValueDisposal(narrowed), one => one.IsMethodReturnValueDisposed(narrowed));
        yield return way("an override of that", () => corner.Make(0), runner => corner.Make(runner.Minutes), one => one.AddMethodReturnValueDisposal(again), one => one.RemoveMethodReturnValueDisposal(again), one => one.IsMethodReturnValueDisposed(again));
        var (any, anyOfText) = (named<Branch>(nameof(Shop.TakeAny)), named<Branch>(nameof(Shop.TakeAny)).MakeGenericMethod(typeof(string)));
        yield return way("a generic override", () => branch.TakeAny<string>(0), runner => branch.TakeAny<string>(runner.Minutes), one => one.AddMethodReturnValueDisposal(anyOfText), one => one.RemoveMethodReturnValueDisposal(anyOfText), one => one.IsMethodReturnValueDisposed(anyOfText));
        yield return way("a generic override, whatever its types", () => branch.TakeAny<string>(0), runner => branch.TakeAny<string>(runner.Minutes), one => one.AddMethodReturnValueDisposal(any, true), one => one.RemoveMethodReturnValueDisposal(any), one => one.IsMethodReturnValueDisposed(anyOfText));
        var ofBranch = typeof(Branch).GetProperty("Item")!;
        yield return way("an overridden indexer", () => branch[0], runner => branch[runner.Minutes], one => one.AddPropertyValueDisposal(ofBranch), one => one.RemovePropertyValueDisposal(ofBranch), one => one.IsPropertyValueDisposed(ofBranch));
        var constructor = typeof(Portrait).GetConstructors().Single();
        yield return way("a constructor", () => new Portrait(0), runner => new Portrait(runner.Minutes), one => one.AddConstructedTypeDisposal(constructor), one => one.RemoveConstructedTypeDisposal(constructor), one => one.IsConstructedTypeDisposed(constructor));
        yield return way("a constructor by its types", () => new Portrait(0), runner => new Portrait(runner.Minutes), one => one.AddConstructedTypeDisposal(typeof(Portrait), typeof(int)), one => one.RemoveConstructedTypeDisposal(typeof(Portrait), typeof(int)), one => one.IsConstructedTypeDisposed(typeof(Portrait), typeof(int)));
    }

    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void OfWhatTheyNameAndOfNothingElse(string name, Expression<Func<Portrait>> example, LambdaExpression way, Func<ExpressionObserverOptions, bool> add, Func<ExpressionObserverOptions, bool> remove, Func<ExpressionObserverOptions, bool> isSaid)
    {
        var lambda = (Expression<Func<Runner, Portrait>>)way;
        var options = new ExpressionObserverOptions { DisposeConstructedObjects = false };
        void check(bool isDisposedOf)
        {
            Assert.AreEqual((isDisposedOf, isDisposedOf), (isSaid(options), options.IsExpressionValueDisposed(example)), name);
            var expected = isDisposedOf ? (1, 0, 1) : (0, 0, 0);
            var runner = new Runner("one", 1);
            var query = new CollectionObserver(options).ObserveReadOnlyList<Runner>([runner]).ObserveSelect(lambda);
            Assert.AreEqual(expected, Followed(runner, () => query.Single(), query), name);
            var expression = new ExpressionObserver(options).Observe(lambda, runner);
            Assert.AreEqual(expected, Followed(runner, () => expression.Evaluation.Result!, expression), name);
        }
        check(false);
        Assert.AreEqual((true, false), (add(options), add(options)), name);
        check(true);
        Assert.AreEqual((true, false), (remove(options), remove(options)), name);
        check(false);
        Assert.AreEqual((true, false), (options.AddExpressionValueDisposal(example), options.AddExpressionValueDisposal(example)), name);
        check(true);
        Assert.AreEqual((true, false), (options.RemoveExpressionValueDisposal(example), options.RemoveExpressionValueDisposal(example)), name);
        check(false);
    }

    static (int First, int Second, int SecondAtTheEnd) Followed(Runner runner, Func<Portrait> shown, IDisposable observed)
    {
        var first = shown();
        ++runner.Minutes;
        var second = shown();
        Assert.AreEqual((runner.Minutes - 1, runner.Minutes), (first.Number, second.Number));
        var (ofFirst, ofSecond) = (first.TimesDisposed, second.TimesDisposed);
        observed.Dispose();
        return (ofFirst, ofSecond, second.TimesDisposed);
    }

    [TestMethod]
    public void AsTheyWereWhenTheObserverWasMade()
    {
        var options = new ExpressionObserverOptions();
        var observer = new CollectionObserver(options);
        options.DisposeConstructedObjects = false;
        options.AddExpressionValueDisposal(() => Studio.Load(0));
        var runner = new Runner("one", 1);
        var made = observer.ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => new Portrait(runner.Minutes));
        var loaded = observer.ObserveReadOnlyList<Runner>([runner]).ObserveSelect(runner => Studio.Load(runner.Minutes));
        Assert.AreEqual((1, 0, 1), Followed(runner, () => made.Single(), made));
        Assert.AreEqual((0, 0, 0), Followed(runner, () => loaded.Single(), loaded));
    }

    [TestMethod]
    public void AlsoWithinWhatIsDisposedOfAndInKeys()
    {
        var options = new ExpressionObserverOptions { DisposeConstructedObjects = false };
        options.AddConstructedTypeDisposal(typeof(Frame), typeof(Portrait));
        var runner = new Runner("one", 1);
        var those = new CollectionObserver(options).ObserveReadOnlyList<Runner>([runner]);
        var frames = those.ObserveSelect(runner => new Frame(new Portrait(runner.Minutes)));
        var groups = those.ObserveGroupBy(runner => new Frame(new Portrait(runner.Minutes)));
        var (frame, key) = (frames.Single(), groups.Single().Key);
        runner.Minutes = 2;
        Assert.AreEqual((1, 0, 0), (frame.TimesDisposed, frame.Portrait.TimesDisposed, key.Portrait.TimesDisposed));
        frames.Dispose();
        groups.Dispose();
        Assert.AreEqual((0, 1, 0), (frame.Portrait.TimesDisposed, key.TimesDisposed, key.Portrait.TimesDisposed));
    }

    [TestMethod]
    public void AndThenWhatIsNotDisposedOfMayBeMadeInAnyWay()
    {
        var options = new ExpressionObserverOptions();
        var runner = new Runner("one", 1);
        void observe<T>(Expression<Func<Runner, T>> lambda) =>
            new CollectionObserver(options).ObserveReadOnlyList<Runner>([runner]).ObserveSelect(lambda).Dispose();
        Assert.ThrowsExactly<NotSupportedException>(() => observe(runner => new Portrait(1) { Title = runner.Name }));
        options.DisposeConstructedObjects = false;
        observe(runner => new Portrait(1) { Title = runner.Name });
    }

    /// <summary>
    /// The options say of a mark what an observer makes of it, whichever class the method is named through
    /// </summary>
    [TestMethod]
    public void AMarkCountsWhereCSharpFindsTheMethod()
    {
        var annex = new Annex();
        void check(string name, bool isExpected, Expression<Func<Runner, Portrait>> lambda)
        {
            Assert.AreEqual(isExpected, new ExpressionObserverOptions().IsMethodReturnValueDisposed(typeof(Annex).GetMethod(name)!), name);
            var runner = new Runner("one", 1);
            var expression = new ExpressionObserver().Observe(lambda, runner);
            Assert.AreEqual(isExpected ? (1, 0, 1) : (0, 0, 0), Followed(runner, () => expression.Evaluation.Result!, expression), name);
        }
        check(nameof(Annex.MarkedBelow), true, runner => annex.MarkedBelow(runner.Minutes));
        check(nameof(Annex.MarkedAbove), false, runner => annex.MarkedAbove(runner.Minutes));
        check(nameof(Annex.NarrowedMarkedBelow), false, runner => annex.NarrowedMarkedBelow(runner.Minutes));
        check(nameof(Annex.NarrowedMarkedAbove), true, runner => annex.NarrowedMarkedAbove(runner.Minutes));
    }

    [TestMethod]
    public void WhatCanNeverBeDisposedOfIsNotAdded()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsFalse(options.AddExpressionValueDisposal(() => string.Concat("a", "b")));
        Assert.IsFalse(options.AddConstructedTypeDisposal(typeof(string), typeof(char[])));
        Assert.ThrowsExactly<NotSupportedException>(() => options.AddExpressionValueDisposal(() => 1));
        Assert.ThrowsExactly<NotSupportedException>(() => options.AddExpressionValueDisposal(() => new Portrait(1), true));
        Assert.ThrowsExactly<ArgumentException>(() => options.AddMethodReturnValueDisposal(typeof(Studio).GetMethod(nameof(Studio.Load))!, true));
        Assert.ThrowsExactly<ArgumentException>(() => options.AddPropertyValueDisposal(typeof(Portrait).GetProperty(nameof(Portrait.Hidden))!));
        Assert.ThrowsExactly<ArgumentException>(() => options.AddConstructedTypeDisposal(typeof(Portrait), [null!]));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CollectionObserver((ExpressionObserverOptions)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ExpressionObserver(null!));
    }

    public class Portrait(int number) :
        IDisposable
    {
        internal int Number =>
            number;

        internal int TimesDisposed;

        public string? Title { get; set; }

        public string Hidden { set { } }

        public void Dispose() =>
            ++TimesDisposed;
    }

    public sealed class Frame(Portrait portrait) :
        Portrait(0)
    {
        internal Portrait Portrait =>
            portrait;
    }

    public sealed class Sitting(int number)
    {
        readonly int number = number;

        public Portrait Portrait =>
            new(number);

        public static explicit operator Portrait(Sitting sitting) =>
            new(sitting.number);
    }

    public sealed class Studio
    {
        public static Portrait Load(int number) =>
            new(number);

        public static Portrait LoadAny<T>(int number) =>
            new(number);

        public Portrait Take(int number) =>
            new(number);

        public Portrait this[int number] =>
            new(number);

        public static Portrait operator +(Studio _, int number) =>
            new(number);
    }

    public class Shop
    {
        public Portrait Develop(int number) =>
            new(number);

        public virtual Portrait Make(int number) =>
            new(number);

        public virtual Portrait Take(int number) =>
            new(number);

        public virtual Portrait TakeAny<T>(int number) =>
            new(number);

        public virtual Portrait this[int number] =>
            new(number);
    }

    public class Branch :
        Shop
    {
        public override Large Make(int number) =>
            new(number);

        public override Portrait Take(int number) =>
            new(number);

        public override Portrait TakeAny<T>(int number) =>
            new(number);

        public override Portrait this[int number] =>
            new(number);
    }

    public class Corner :
        Branch
    {
        public override Large Make(int number) =>
            new(number);
    }

    public class House
    {
        [return: DisposeWhenDiscarded]
        public virtual Portrait MarkedBelow(int number) =>
            new(number);

        public virtual Portrait MarkedAbove(int number) =>
            new(number);

        [return: DisposeWhenDiscarded]
        public virtual Portrait NarrowedMarkedBelow(int number) =>
            new(number);

        public virtual Portrait NarrowedMarkedAbove(int number) =>
            new(number);
    }

    public sealed class Annex :
        House
    {
        public override Portrait MarkedBelow(int number) =>
            new(number);

        [return: DisposeWhenDiscarded]
        public override Portrait MarkedAbove(int number) =>
            new(number);

        public override Large NarrowedMarkedBelow(int number) =>
            new(number);

        [return: DisposeWhenDiscarded]
        public override Large NarrowedMarkedAbove(int number) =>
            new(number);
    }

    public sealed class Large(int number) :
        Portrait(number)
    {
    }
}
