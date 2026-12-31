namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// What a lambda gives somebody is followed down to where it comes from, and whatever is kept stays the same for as long as that is
/// </summary>
[TestClass]
public class WhatSomebodyIsGivenIsFollowed
{
    sealed class Person(string name) :
        INotifyPropertyChanged
    {
        int age = 1;
        string name = name;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Age
        {
            get => age;
            set
            {
                age = value;
                PropertyChanged?.Invoke(this, new(nameof(Age)));
            }
        }

        public string Name
        {
            get => name;
            set
            {
                name = value;
                PropertyChanged?.Invoke(this, new(nameof(Name)));
            }
        }

        public object? Anything { get; init; }

        public Box Box { get; init; }

        public string Title { get; private set; } = "title";

        public void ChangeAll(string title, string? announced)
        {
            Title = title;
            PropertyChanged?.Invoke(this, new(announced));
        }

        public static implicit operator string(Person one) =>
            one.Title;
    }

    sealed class Holder :
        INotifyPropertyChanged
    {
        int age;
        ObservableCollection<int>? rows;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Age
        {
            get => age;
            set
            {
                age = value;
                PropertyChanged?.Invoke(this, new(nameof(Age)));
            }
        }

        public ObservableCollection<int>? Rows
        {
            get => rows;
            set
            {
                rows = value;
                PropertyChanged?.Invoke(this, new(nameof(Rows)));
            }
        }

        /// <summary>
        /// Something which is replaced without a word
        /// </summary>
        public object? Held { get; set; }
    }

    /// <summary>
    /// Follows the rows by itself
    /// </summary>
    sealed class Tab(Holder of, ObservableCollection<int> rows)
    {
        public Holder Of =>
            of;

        public ObservableCollection<int> Rows =>
            rows;
    }

    readonly record struct Box(object? Of);

    sealed class Bag(object? of)
    {
        public object? Of =>
            of;
    }

    /// <summary>
    /// Is converted to something which holds the title its person has at that time
    /// </summary>
    sealed class Named(Person of)
    {
        public static implicit operator Bag(Named one) =>
            new(one.Of.Title);

        public Person Of =>
            of;
    }

    /// <summary>
    /// An expression which stands for another
    /// </summary>
    sealed class Shorthand(Expression of) :
        Expression
    {
        public override bool CanReduce =>
            true;

        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            of.Type;

        public override Expression Reduce() =>
            of;
    }

    /// <summary>
    /// A collection which doesn't say that it is the one which changed
    /// </summary>
    sealed class Nameless :
        List<int>,
        INotifyCollectionChanged
    {
        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public void Announce() =>
            CollectionChanged?.Invoke(null, new(NotifyCollectionChangedAction.Reset));
    }

    sealed class Total(IEnumerable<int>? numbers)
    {
        public int Sum { get; } = numbers?.Sum() ?? 0;
    }

    sealed class Sheet(object? of, string? name) :
        IDisposable
    {
        public Sheet(string text) :
            this("text ", text)
        {
        }

        public Sheet(object of) :
            this("object ", $"{of}")
        {
        }

        public Sheet(StringBuilder? builder, string name, bool isAppended) :
            this(isAppended ? Append(builder, name) : name, null)
        {
        }

        public string Text { get; } = $"{TextOf(of)}{name}";

        public int TimesDisposed { get; private set; }

        public void Dispose() =>
            ++TimesDisposed;
    }

    static string Append(StringBuilder? builder, string name) =>
        (builder ?? new("nothing, ")).Append(name).ToString();

    static object FirstOf(IEnumerable<int> numbers, object first) =>
        numbers.Any() ? first : numbers;

    static ObservableCollection<int>? AnyOf(object? one) =>
        one as ObservableCollection<int>;

    [return: DisposeWhenDiscarded]
    static Sheet SheetOf(object? of) =>
        new(of, null);

    [return: DisposeWhenDiscarded]
    static Sheet SheetWritten(StringBuilder? builder, string name) =>
        new(builder, name, true);

    static string TextOf(object? of) =>
        of switch
        {
            Bag bag => $"bag of {TextOf(bag.Of)}",
            Box box => $"box of {TextOf(box.Of)}",
            string text => text,
            StringBuilder builder => $"{builder}",
            IEnumerable those => string.Join(' ', those.Cast<object?>().Select(TextOf)),
            _ => $"{of}"
        };

    /// <summary>
    /// Observes a lambda for some elements and has something changed, and says what it yields then
    /// </summary>
    static TResult[] After<T, TResult>(Action change, Expression<Func<T, TResult>> way, params T[] elements)
    {
        using var query = new CollectionObserver().ObserveReadOnlyList<T>(elements).ObserveSelect(way);
        var expressions = elements.Select(element => new ExpressionObserver().Observe(way, element)).ToArray();
        change();
        Assert.IsNull(query.OperationFault);
        var after = query.ToArray();
        Assert.AreEqual(string.Join(" | ", after.Select(one => Said(one))), string.Join(" | ", expressions.Select(one => Said(one.Evaluation.Result))));
        foreach (var expression in expressions)
            expression.Dispose();
        return after;
    }

    static string Said(object? one) =>
        one switch
        {
            Sheet sheet => sheet.Text,
            Total total => $"{total.Sum}",
            _ => TextOf(one)
        };

    [TestMethod]
    public void WhereAMarkedMethodGetsAnArrayWithSomethingCapturedOnOneOfTwoWays()
    {
        var (rows, none) = (new ObservableCollection<int> { 1 }, default(ObservableCollection<int>));
        void Check(Expression<Func<Person, object?>> way)
        {
            rows.Clear();
            rows.Add(1);
            Assert.AreEqual("1 2", Said(After(() => rows.Add(2), way, new Person("one")).Single())!.Trim(), $"{way}");
        }
        Check(one => SheetOf(new[] { one.Age > 0 ? rows : null }));
        Check(one => SheetOf(new[] { none ?? rows }));
        Check(one => SheetOf(new object[] { (IEnumerable)rows }));
        Check(one => SheetOf(new List<object?> { one.Age > 0 ? rows : null }));
        Check(one => new Sheet(SheetOf(new[] { one.Age > 0 ? rows : null }).Text, null));
    }

    [TestMethod]
    public void WhereAConstructorGetsTheElementOrTheArgumentItself()
    {
        var numbers = new ObservableCollection<int> { 1 };
        void Check<TResult>(string wanted, Expression<Func<ObservableCollection<int>, TResult>> way)
        {
            numbers.Clear();
            numbers.Add(1);
            Assert.AreEqual(wanted, Said(After(() => numbers.Add(5), way, numbers).Single()), $"{way}");
        }
        Check("6", those => new Total(those));
        Check("1 5", those => new Sheet(those, null));
        Check("1 5", those => new Sheet(those.Count > 0 ? those : null, null));
        Check("True", those => new HashSet<int>(those).Contains(5));
        var observer = new ExpressionObserver();
        using var ofTwo = observer.Observe((one, those) => new Total(those), 1, numbers);
        using var ofThree = observer.Observe((one, two, those) => new Total(those), 1, 2, numbers);
        Expression<Func<ObservableCollection<int>, Total>> total = those => new Total(those);
        using var ofAny = observer.Observe<Total>((LambdaExpression)total, numbers);
        using var ofPair = new CollectionObserver().ObserveReadOnlyDictionary<int, ObservableCollection<int>>(new ObservableDictionary<int, ObservableCollection<int>> { { 1, numbers } }).ObserveWhere((key, those) => new HashSet<int>(those).Contains(4));
        numbers.Add(4);
        Assert.AreEqual((10, 10, 10), (ofTwo.Evaluation.Result!.Sum, ofThree.Evaluation.Result!.Sum, ofAny.Evaluation.Result!.Sum));
        Assert.AreEqual(1, ofPair.Count);
    }

    [TestMethod]
    public void WhereAConstructorGetsAGroup()
    {
        var numbers = new ObservableCollection<int> { 1, 2, 3 };
        using var sums = new CollectionObserver().ObserveReadOnlyList<int>(numbers).ObserveGroupBy(number => number % 2).ObserveSelect(group => new Total(group));
        numbers.Add(5);
        Assert.AreEqual("9, 2", string.Join(", ", sums.Select(total => total.Sum)));
    }

    [TestMethod]
    public void WhereALambdaWithinALambdaGivesAwayWhatTheOuterOneGot()
    {
        var numbers = new ObservableCollection<int> { 1 };
        var observer = new CollectionObserver();
        var others = observer.ObserveReadOnlyList<int>(new[] { 1 });
        using var all = observer.ObserveReadOnlyList<ObservableCollection<int>>(new[] { numbers }).ObserveSelect(those => others.ObserveSelect(one => new Sheet(those, null)));
        numbers.Add(5);
        Assert.AreEqual("1 5", all[0][0].Text);
    }

    [NotByTheGraph("The graph keeps an object a lambda made and gives it to a method again, though that changed it")]
    [TestMethod]
    public void ButWhatIsMadeForItIsMadeWithIt()
    {
        void Check(string wanted, Expression<Func<Person, Sheet>> way)
        {
            var one = new Person("a");
            Assert.AreEqual(wanted, After(() => one.Name = "b", way, one).Single().Text, $"{way}");
        }
        StringBuilder? none = null;
        Check("b", one => SheetWritten(new StringBuilder(), one.Name));
        Check("b", one => SheetWritten(one.Age > 0 ? new StringBuilder() : null, one.Name));
        Check("b", one => new Sheet(one.Age > 0 ? new StringBuilder() : null, one.Name, true));
        Check("nothing, b", one => SheetWritten(one.Age > 1 ? new StringBuilder() : null, one.Name));
        Check("b", one => SheetWritten(none ?? new StringBuilder(), one.Name));
        Check("b", one => SheetWritten((StringBuilder)new Bag(new StringBuilder()).Of!, one.Name));
    }

    [TestMethod]
    public void AndStaysTheSameThoughAStructureHoldsWhatIsMadeForIt()
    {
        void Check(Expression<Func<Person, object?>> way, bool stays)
        {
            var one = new Person("a");
            using var query = new CollectionObserver().ObserveReadOnlyList<Person>(new[] { one }).ObserveSelect(one => one);
            using var made = query.ObserveSelect(way);
            var before = (Sheet)((Tuple<string, object>)made[0]!).Item2;
            one.Name = "b";
            var after = (Tuple<string, object>)made[0]!;
            Assert.AreEqual(("b", stays, stays ? 0 : 1), (after.Item1, ReferenceEquals(before, after.Item2), before.TimesDisposed), $"{way}");
            one.Age = 2;
            Assert.AreEqual(1, before.TimesDisposed, $"{way}");
        }
        Check(one => new Tuple<string, object>(one.Name, new Sheet(one.Age > 0 ? (object)new Box(new Bag(one.Age)) : null, null)), true);
        Check(one => new Tuple<string, object>(one.Name, new Sheet(one.Age > 0 ? new ValueTuple<object, int>(new Bag(one.Age), 1) : default, null)), true);
        Check(one => new Tuple<string, object>(one.Name, SheetOf(new Box(new Bag(one.Age)))), true);
        Check(one => new Tuple<string, object>(one.Name, SheetOf(new KeyValuePair<string, Bag>("key", new Bag(one.Age)))), true);
        Check(one => new Tuple<string, object>(one.Name, SheetOf(new object[] { new Box(new Bag(one.Age)) })), true);
        Check(one => new Tuple<string, object>(one.Name, new Sheet(new[] { one.Age > 0 ? new Box(new Bag(one.Age)) : default }, null)), true);
        Check(one => new Tuple<string, object>(one.Name, new Sheet(one.Age < 0 ? null : new Bag(one.Age), null)), true);
        var none = default(object);
        Check(one => new Tuple<string, object>(one.Name, new Sheet(none ?? new Bag(one.Age), null)), true);
        Expression<Func<int, object>> bag = age => new Bag(age);
        var person = Expression.Parameter(typeof(Person), "one");
        Check(Expression.Lambda<Func<Person, object?>>(Expression.New(typeof(Tuple<string, object>).GetConstructors().Single(), Expression.Property(person, nameof(Person.Name)), Expression.New(typeof(Sheet).GetConstructor([typeof(object), typeof(string)])!, Expression.Invoke(bag, Expression.Property(person, nameof(Person.Age))), Expression.Constant(null, typeof(string)))), person), true);
    }

    [TestMethod]
    public void WhereAMethodGetsSomethingCapturedAsAnyObject()
    {
        var rows = new ObservableCollection<int> { 1 };
        void Check(Expression<Func<Person, object?>> way)
        {
            rows.Clear();
            rows.Add(1);
            Assert.AreEqual("1 2", Said(After(() => rows.Add(2), way, new Person("one")).Single()), $"{way}");
        }
        Check(one => TextOf(one.Age > 0 ? (object)rows : null));
        Check(one => SheetOf(one.Age > 0 ? (object)rows : null));
        Check(one => SheetOf(AnyOf(one.Name) ?? (object)rows));
    }

    [TestMethod]
    public void ButNotWhereItWasGivenAnother()
    {
        var (some, others) = (new ObservableCollection<int> { 1 }, new ObservableCollection<int> { 2 });
        void Check(Expression<Func<Person, Sheet>> way)
        {
            using var sheets = new CollectionObserver().ObserveReadOnlyList<Person>(new Person[] { new("one"), new("other") { Age = 0 } }).ObserveSelect(way);
            var before = sheets.ToArray();
            some.Add(3);
            Assert.AreEqual((false, true), (ReferenceEquals(before[0], sheets[0]), ReferenceEquals(before[1], sheets[1])), $"{way}");
        }
        Check(one => new Sheet(one.Age > 0 ? some : others, null));
        Check(one => SheetOf(one.Age > 0 ? some : others));
        Check(one => SheetOf(one.Age > 0 ? new Sheet(some, null) : new Sheet(others, null)));
    }

    [TestMethod]
    public void NorWhereItIsGivenAnotherByNow()
    {
        var (some, others) = (new ObservableCollection<int> { 1 }, new ObservableCollection<int> { 2 });
        void Check(Expression<Func<Person, Sheet>> way)
        {
            var one = new Person("one");
            using var sheets = new CollectionObserver().ObserveReadOnlyList<Person>(new[] { one }).ObserveSelect(way);
            var given = sheets[0];
            some.Add(3);
            Assert.AreNotSame(given, sheets[0], $"{way}");
            one.Age = 0;
            var before = sheets[0];
            some.Add(3);
            Assert.AreSame(before, sheets[0], $"{way}");
            others.Add(3);
            Assert.AreNotSame(before, sheets[0], $"{way}");
        }
        Check(one => SheetOf(one.Age > 0 ? new Bag(some) : new Bag(others)));
        Check(one => SheetOf(one.Age > 0 ? some : others));
    }

    [TestMethod]
    public void AndIsMadeAnewWhenAnotherWayIsTaken()
    {
        void Check(string wanted, Expression<Func<Person, Sheet>> way)
        {
            var one = new Person("one");
            Assert.AreEqual(wanted, After(() => one.Age = 2, way, one).Single().Text, $"{way}");
        }
        Check("bag of ", one => new Sheet(one.Age > 1 ? new Bag(null) : null, null));
        Check("", one => new Sheet(one.Age > 1 ? null : new Bag(null), null));
        Check("bag of ", one => SheetOf(one.Age > 1 ? new Bag(null) : null));
    }

    [NotByTheGraph("The graph keeps what a property yielded until that announces another")]
    [TestMethod]
    public void AndLetsGoOfWhatItWasGivenOnceItIsGivenAnother()
    {
        var one = new Holder { Age = 1 };
        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Held()
        {
            var held = new object();
            one.Held = held;
            return new(held);
        }
        var held = Held();
        using var both = new CollectionObserver().ObserveReadOnlyList<Holder>(new[] { one }).ObserveSelect(who => SheetOf(who.Age > 0 ? new Bag(who.Held) : null));
        using var other = new CollectionObserver().ObserveReadOnlyList<Holder>(new[] { one }).ObserveSelect(who => SheetOf(who.Age < 1 ? null : new Bag(who.Held)));
        one.Age = 0;
        one.Held = null;
        one.Age = 1;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(held.IsAlive);
        GC.KeepAlive(both);
        GC.KeepAlive(other);
    }

    [TestMethod]
    public void AndIsNoticedThoughAVariableHeldAnotherMeanwhile()
    {
        var (some, others) = (new ObservableCollection<int> { 1 }, new ObservableCollection<int> { 100 });
        var rows = some;
        var (one, other) = (new Person("one"), new Person("other"));
        using var sheets = new CollectionObserver().ObserveReadOnlyList<Person>(new[] { one, other }).ObserveSelect(who => new Tuple<string, Sheet>(who.Name, new Sheet(rows, null)));
        rows = others;
        other.Name = "second";
        some.Add(9);
        rows = some;
        other.Name = "third";
        one.Name = "first";
        Assert.AreEqual("1 9, 1 9", string.Join(", ", sheets.Select(sheet => sheet.Item2.Text)));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void WhereAConversionIsAskedAgain(string? announced)
    {
        var none = "none";
        var one = new Person("one");
        Assert.AreEqual("other", After(() => one.ChangeAll("other", announced), who => new Sheet(who ?? none, null), one).Single().Text);
    }

    [TestMethod]
    public void ButNothingIsCountedWhereThereIsNothing()
    {
        var rows = new ObservableCollection<int> { 1 };
        var same = rows;
        var one = new Person("one");
        using var sheets = new CollectionObserver().ObserveReadOnlyList<Person>(new[] { one }).ObserveSelect(who => who.Age > 1 ? SheetOf(null) : new Sheet(new[] { rows, same }, null));
        var counted = sheets[0];
        rows.Add(2);
        Assert.AreNotSame(counted, sheets[0]);
        one.Age = 2;
        var before = sheets[0];
        rows.Add(2);
        Assert.AreSame(before, sheets[0]);
    }

    [TestMethod]
    public void NorWhereSomebodyUnknownAnnouncesIt()
    {
        var rows = new Nameless();
        var none = default(ObservableCollection<int>);
        var one = new Person("one");
        using var sheets = new CollectionObserver().ObserveReadOnlyList<Person>(new[] { one }).ObserveSelect(who => new Tuple<object, int>(SheetOf(none), rows.Count()));
        var before = sheets[0];
        rows.Add(1);
        rows.Announce();
        Assert.AreEqual((true, 1), (ReferenceEquals(before.Item1, sheets[0].Item1), sheets[0].Item2));
    }

    [TestMethod]
    public void WhereAMethodGetsWhatIsOnlyConvertedToACollection()
    {
        var numbers = new ObservableCollection<int> { 1 };
        Assert.AreEqual("1 2", After(() => numbers.Add(2), one => TextOf((IEnumerable?)(one.Age > 0 ? one.Anything : null)), new Person("one") { Anything = numbers }).Single());
    }

    [NotByTheGraph("The graph refuses nodes which C# doesn't write")]
    [TestMethod]
    public void WhereAnExpressionStandsForACondition()
    {
        var rows = new ObservableCollection<int> { 1 };
        var one = Expression.Parameter(typeof(Person));
        Expression<Func<Person, object?>> condition = who => who.Age > 0 ? rows : null;
        var way = Expression.Lambda<Func<Person, object?>>(Expression.New(typeof(Sheet).GetConstructor([typeof(object), typeof(string)])!, new Shorthand(Expression.Invoke(condition, one)), Expression.Constant(null, typeof(string))), one);
        Assert.AreEqual("1 2", Said(After(() => rows.Add(2), way, new Person("one")).Single()));
    }

    [TestMethod]
    public void WhereAVariableHoldsOneOfTwo()
    {
        var (some, others) = (new ObservableCollection<int> { 1 }, new ObservableCollection<int> { 2 });
        var one = Expression.Parameter(typeof(Person));
        Expression<Func<Person, object?>> condition = who => who.Age > 0 ? some : others;
        Expression<Func<object?, object?>> sheet = given => new Sheet(given, null);
        var way = Expression.Lambda<Func<Person, object?>>(Expression.Invoke(sheet, condition.Body), condition.Parameters);
        Assert.AreEqual("1 3 | 2 4", string.Join(" | ", After(() =>
        {
            some.Add(3);
            others.Add(4);
        }, way, new Person("one"), new Person("other") { Age = 0 }).Select(Said)));
    }

    [TestMethod]
    public void AsWhatItIs()
    {
        void Check(string wanted, Expression<Func<Person, object?>> way) =>
            Assert.AreEqual(wanted, Said(After(() => { }, way, new Person("one") { Box = new("a box") }).Single()), $"{way}");
        Check("none", one => SheetOf(((object)new Bag(one.Age) as StringBuilder) ?? (object)"none"));
        Check("box of a box", one => SheetOf((object)(one.Age > 1 ? new Box(new Bag(null)) : one.Box) ?? "none"));
    }

    [TestMethod]
    public void WhereTheFirstOfTwoIsATextWhichIsAnother()
    {
        var rows = new ObservableCollection<int> { 1 };
        var one = new Person("one");
        Assert.AreEqual("other", After(() => one.Name = "other", who => SheetOf(who.Name ?? (object)rows), one).Single().Text);
    }

    [TestMethod]
    public void WhereSomethingMadeIsConverted()
    {
        var none = new Bag("none");
        var one = new Person("one");
        Assert.AreEqual("bag of other", After(() => one.ChangeAll("other", null), who => new Sheet(new Named(who) ?? none, null), one).Single().Text);
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void ButNotFurtherInsideForAConstructor()
    {
        var numbers = new ObservableCollection<int> { 1 };
        var first = new object();
        using var sheets = new CollectionObserver().ObserveReadOnlyList<ObservableCollection<int>>(new[] { numbers }).ObserveSelect(those => new Sheet(FirstOf(those, first), null));
        var before = sheets[0];
        numbers.Add(2);
        Assert.AreSame(before, sheets[0]);
    }

    [TestMethod]
    public void ByTheConstructorWhichWasNamed()
    {
        var name = Expression.Property(Expression.Parameter(typeof(Person), "one"), nameof(Person.Name));
        var all = new CollectionObserver().ObserveReadOnlyList<Person>(new[] { new Person("one") });
        Expression<Func<Person, Sheet>> By(Type given) =>
            Expression.Lambda<Func<Person, Sheet>>(Expression.New(typeof(Sheet).GetConstructor([given])!, name), (ParameterExpression)name.Expression!);
        using var text = all.ObserveSelect(By(typeof(string)));
        using var any = all.ObserveSelect(By(typeof(object)));
        Assert.AreEqual(("text one", "object one"), (text[0].Text, any[0].Text));
    }

    [TestMethod]
    public void AndIsLeftAloneBesideATextOfSomethingElse()
    {
        var rows = new ObservableCollection<int> { 1 };
        var none = "none";
        Assert.AreEqual("1 2", Said(After(() => rows.Add(2), one => one.Age > 0 ? new Bag(new object?[] { rows }).Of : one ?? none, new Person("one")).Single()));
    }

    [TestMethod]
    public void WhereAConstructorGetsAQueryWhichTheLambdaMakes()
    {
        var numbers = new ObservableCollection<int> { 1 };
        var observer = new CollectionObserver();
        var all = observer.ObserveReadOnlyList<int>(numbers);
        void Check(string wanted, Expression<Func<Person, object?>> way)
        {
            numbers.Clear();
            numbers.Add(1);
            using var query = observer.ObserveReadOnlyList<Person>(new[] { new Person("one") }).ObserveSelect(way);
            using var alone = new ExpressionObserver().Observe(way, new Person("one"));
            numbers.Add(9);
            Assert.AreEqual((wanted, wanted), (Said(query[0]), Said(alone.Evaluation.Result)), $"{way}");
        }
        Check("True", one => new HashSet<int>(all.ObserveWhere(number => number > 0)).Contains(9));
        Check("10", one => new Total(all.ObserveWhere(number => number > 0)).Sum);
        Check("10", one => new Total(all.ObserveWhere(number => number > 0)));
        Check("9", one => new Total(all.ObserveWhere(number => number > one.Age)));
        Check("1 9", one => new Sheet(all.ObserveWhere(number => number > 0), null));
        Check("1 9one", one => new Sheet(all.ObserveWhere(number => number > 0), one.Name));
        Check("1 9", one => new Sheet(one.Age > 0 ? all.ObserveWhere(number => number > 0) : null, null));
    }

    [NotByTheGraph("The graph makes what needs no disposal anew at other times")]
    [TestMethod]
    public void ButNotWhereTheElementCanAnnounceAnother()
    {
        var one = new Holder { Rows = [1] };
        using var sheets = new CollectionObserver().ObserveReadOnlyList<Holder>(new[] { one }).ObserveSelect(who => new Tab(who, who.Rows!));
        var before = sheets[0];
        one.Rows.Add(2);
        Assert.AreSame(before, sheets[0]);
        one.Rows = [3];
        Assert.AreNotSame(before, sheets[0]);
    }
}
