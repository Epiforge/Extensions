namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Every member of every kind of expression the .NET libraries define: each is either shown to tell apart two trees which differ in it alone, or named among those which can't, so that a member the comparison leaves out, or a member a later version of .NET adds, fails a row
/// </summary>
[TestClass]
public class ExpressionComparisonMembers
{
    sealed class Binder(int number) :
        DynamicMetaObjectBinder
    {
        public override DynamicMetaObject Bind(DynamicMetaObject target, DynamicMetaObject[] args) =>
            throw new NotSupportedException($"binder {number}");
    }

    public class Gathering :
        List<int>
    {
        public new void Add(int item) =>
            base.Add(-item);
    }

    public class Holder :
        List<int>
    {
        public Holder()
        {
        }

        public Holder(object? value) =>
            X = value is null ? 0 : 1;

        public Holder(string? value) =>
            X = value is null ? 2 : 3;

        public Holder Child { get; } = null!;
        public int X { get; set; }
        public int Y { get; set; }
    }

    public class Numbered
    {
        public int this[int index] =>
            index;
    }

    public class NumberedAgain :
        Numbered
    {
        public new int this[int index] =>
            -index;
    }

    sealed class Opaque(int number) :
        Expression
    {
        public override bool CanReduce =>
            true;

        public override ExpressionType NodeType =>
            ExpressionType.Extension;

        public override Type Type =>
            typeof(int);

        public override Expression Reduce() =>
            Constant(number);
    }

    public delegate object OtherSite(CallSite site, object argument);

    static readonly Binder binder = new(1);
    static readonly ParameterExpression first = Expression.Parameter(typeof(int), "first");
    static readonly LabelTarget goneTo = Expression.Label(typeof(int));
    static readonly MemberInfo holderChild = typeof(Holder).GetProperty(nameof(Holder.Child))!;
    static readonly NewExpression holderNew = Expression.New(typeof(Holder).GetConstructor(Type.EmptyTypes)!);
    static readonly MemberInfo holderX = typeof(Holder).GetProperty(nameof(Holder.X))!;
    static readonly MemberInfo holderY = typeof(Holder).GetProperty(nameof(Holder.Y))!;
    static readonly MethodInfo listAdd = typeof(List<int>).GetMethod(nameof(List<int>.Add))!;
    static readonly Binder otherBinder = new(2);
    static readonly ParameterExpression second = Expression.Parameter(typeof(int), "second");

    static ConstantExpression Boxed(object? value) =>
        Expression.Constant(value, typeof(object));

    public static int Less(int a, int b) =>
        a - b;

    public static int More(int a, int b) =>
        a + b;

    public static bool Near(int a, int b) =>
        a == b;

    public static bool Far(int a, int b) =>
        a != b;

    static MethodInfo Method(string name) =>
        typeof(ExpressionComparisonMembers).GetMethod(name)!;

    static ConstantExpression Number(bool differs) =>
        Expression.Constant(differs ? 2 : 1);

    static LambdaExpression Suffixing(string suffix)
    {
        var text = Expression.Parameter(typeof(string), "text");
        return Expression.Lambda<Func<string, string>>(Expression.Call(typeof(string).GetMethod(nameof(string.Concat), [typeof(string), typeof(string)])!, text, Expression.Constant(suffix)), text);
    }

    static SwitchExpression Switched(Expression value, Expression? defaultBody, string? comparison, params SwitchCase[] cases) =>
        Expression.Switch(value, defaultBody, comparison is null ? null : Method(comparison), cases);

    static CatchBlock Caught(Type test, bool declares, Expression body, Expression? filter) =>
        Expression.MakeCatchBlock(test, declares ? Expression.Parameter(test) : null, body, filter);

    static BlockExpression WithTwoLabels(Func<LabelTarget, LabelTarget, Expression> make)
    {
        var one = Expression.Label();
        var two = Expression.Label();
        return Expression.Block(make(one, two), Expression.Label(one), Expression.Label(two));
    }

    static readonly SortedDictionary<string, Func<bool, Expression>> recorded = new(StringComparer.Ordinal)
    {
        ["BinaryExpression.Conversion"] = differs => Expression.Coalesce(Expression.Constant("a"), Expression.Constant("b"), Suffixing(differs ? "2" : "1")),
        ["BinaryExpression.Left"] = differs => Expression.Subtract(Number(differs), Expression.Constant(3)),
        ["BinaryExpression.Method"] = differs => Expression.Add(Expression.Constant(1), Expression.Constant(2), Method(differs ? nameof(Less) : nameof(More))),
        ["BinaryExpression.Right"] = differs => Expression.Subtract(Expression.Constant(3), Number(differs)),
        ["BlockExpression.Expressions"] = differs => Expression.Block(Number(differs), Expression.Constant(3)),
        ["BlockExpression.Variables"] = differs => Expression.Block(differs ? [first, second] : [first], Expression.Constant(3)),
        ["CatchBlock.Body"] = differs => Expression.TryCatch(Expression.Constant(3), Caught(typeof(Exception), false, Number(differs), null)),
        ["CatchBlock.Filter"] = differs => Expression.TryCatch(Expression.Constant(3), Caught(typeof(Exception), false, Expression.Constant(4), Expression.Constant(differs))),
        ["CatchBlock.Test"] = differs => Expression.TryCatch(Expression.Constant(3), Caught(differs ? typeof(FormatException) : typeof(OverflowException), false, Expression.Constant(4), null)),
        ["ConditionalExpression.IfFalse"] = differs => Expression.Condition(Expression.Constant(true), Expression.Constant(3), Number(differs)),
        ["ConditionalExpression.IfTrue"] = differs => Expression.Condition(Expression.Constant(true), Number(differs), Expression.Constant(3)),
        ["ConditionalExpression.Test"] = differs => Expression.Condition(Expression.Constant(differs), Expression.Constant(3), Expression.Constant(4)),
        ["ConstantExpression.Value"] = differs => Number(differs),
        ["DebugInfoExpression.EndColumn"] = differs => Expression.DebugInfo(Expression.SymbolDocument("a"), 1, 1, 2, differs ? 4 : 3),
        ["DebugInfoExpression.EndLine"] = differs => Expression.DebugInfo(Expression.SymbolDocument("a"), 1, 1, differs ? 4 : 3, 2),
        ["DebugInfoExpression.StartColumn"] = differs => Expression.DebugInfo(Expression.SymbolDocument("a"), 1, differs ? 4 : 3, 2, 2),
        ["DebugInfoExpression.StartLine"] = differs => Expression.DebugInfo(Expression.SymbolDocument("a"), differs ? 2 : 1, 1, 3, 2),
        ["DynamicExpression.Arguments"] = differs => Expression.MakeDynamic(typeof(OtherSite), binder, Boxed(differs)),
        ["DynamicExpression.Binder"] = differs => Expression.MakeDynamic(typeof(OtherSite), differs ? otherBinder : binder, Boxed(1)),
        ["DynamicExpression.DelegateType"] = differs => Expression.MakeDynamic(differs ? typeof(OtherSite) : typeof(Func<CallSite, object, object>), binder, Boxed(1)),
        ["ElementInit.AddMethod"] = differs => Expression.ListInit(Expression.New(typeof(Gathering)), Expression.ElementInit(differs ? typeof(Gathering).GetMethod(nameof(Gathering.Add))! : listAdd, Expression.Constant(1))),
        ["ElementInit.Arguments"] = differs => Expression.ListInit(Expression.New(typeof(List<int>)), Expression.ElementInit(listAdd, Number(differs))),
        ["Expression.NodeType"] = differs => differs ? Expression.AddChecked(first, second) : Expression.Add(first, second),
        ["Expression.Type"] = differs => Expression.Default(differs ? typeof(string) : typeof(object)),
        ["GotoExpression.Kind"] = differs => WithTwoLabels((one, _) => Expression.MakeGoto(differs ? GotoExpressionKind.Break : GotoExpressionKind.Goto, one, null, typeof(void))),
        ["GotoExpression.Target"] = differs => WithTwoLabels((one, two) => Expression.Goto(differs ? two : one)),
        ["GotoExpression.Value"] = differs => WithTwoLabels((one, _) => Expression.Goto(one, Number(differs))),
        ["IndexExpression.Arguments"] = differs => Expression.ArrayAccess(Expression.Default(typeof(int[])), Number(differs)),
        ["IndexExpression.Indexer"] = differs => Expression.MakeIndex(Expression.Default(typeof(NumberedAgain)), (differs ? typeof(NumberedAgain) : typeof(Numbered)).GetProperty("Item", typeof(int), [typeof(int)]), [Expression.Constant(1)]),
        ["IndexExpression.Object"] = differs => Expression.ArrayAccess(differs ? Expression.Default(typeof(int[])) : Expression.Constant(null, typeof(int[])), Expression.Constant(1)),
        ["InvocationExpression.Arguments"] = differs => Expression.Invoke(Expression.Default(typeof(Func<int, int>)), Number(differs)),
        ["InvocationExpression.Expression"] = differs => Expression.Invoke(differs ? Expression.Default(typeof(Func<int, int>)) : Expression.Constant(null, typeof(Func<int, int>)), Expression.Constant(1)),
        ["LabelExpression.DefaultValue"] = differs => Expression.Label(goneTo, Number(differs)),
        ["LabelExpression.Target"] = differs =>
        {
            var one = Expression.Label();
            var two = Expression.Label();
            return Expression.Block(Expression.Goto(one), Expression.Label(differs ? two : one), Expression.Label(differs ? one : two));
        },
        ["LabelTarget.Name"] = differs => Expression.Label(Expression.Label(differs ? "b" : "a")),
        ["LambdaExpression.Body"] = differs => Expression.Lambda<Func<int>>(Number(differs)),
        ["LambdaExpression.Name"] = differs => Expression.Lambda<Func<int>>(Expression.Constant(1), differs ? "b" : "a", []),
        ["LambdaExpression.Parameters"] = differs => Expression.Lambda<Func<int, int, int>>(first, differs ? [second, first] : [first, second]),
        ["LambdaExpression.TailCall"] = differs => Expression.Lambda<Func<int>>(Expression.Constant(1), differs, []),
        ["ListInitExpression.Initializers"] = differs => Expression.ListInit(Expression.New(typeof(List<int>)), Expression.Constant(1), Number(differs)),
        ["ListInitExpression.NewExpression"] = differs => Expression.ListInit(Expression.New(typeof(List<int>).GetConstructor([typeof(int)])!, Number(differs)), Expression.Constant(1)),
        ["LoopExpression.Body"] = differs => Expression.Loop(Number(differs)),
        ["LoopExpression.BreakLabel"] = differs =>
        {
            var one = Expression.Label();
            var two = Expression.Label();
            return Expression.Block(Expression.Goto(one), Expression.Loop(Expression.Empty(), differs ? two : one), Expression.Label(differs ? one : two));
        },
        ["LoopExpression.ContinueLabel"] = differs => Expression.Loop(Expression.Empty(), null, differs ? Expression.Label() : null),
        ["MemberAssignment.Expression"] = differs => Expression.MemberInit(holderNew, Expression.Bind(holderX, Number(differs))),
        ["MemberBinding.BindingType"] = differs => Expression.MemberInit(holderNew, differs ? Expression.ListBind(holderChild) : Expression.MemberBind(holderChild)),
        ["MemberBinding.Member"] = differs => Expression.MemberInit(holderNew, Expression.Bind(differs ? holderY : holderX, Expression.Constant(1))),
        ["MemberExpression.Expression"] = differs => Expression.Property(differs ? Expression.Default(typeof(Holder)) : Expression.Constant(null, typeof(Holder)), nameof(Holder.X)),
        ["MemberExpression.Member"] = differs => Expression.MakeMemberAccess(Expression.Default(typeof(Holder)), differs ? holderY : holderX),
        ["MemberInitExpression.Bindings"] = differs => Expression.MemberInit(holderNew, differs ? [Expression.Bind(holderX, Expression.Constant(1)), Expression.Bind(holderY, Expression.Constant(1))] : [Expression.Bind(holderX, Expression.Constant(1))]),
        ["MemberInitExpression.NewExpression"] = differs => Expression.MemberInit(Expression.New(typeof(Holder).GetConstructor([typeof(object)])!, Boxed(differs)), Expression.Bind(holderX, Expression.Constant(1))),
        ["MemberListBinding.Initializers"] = differs => Expression.MemberInit(holderNew, Expression.ListBind(holderChild, Expression.ElementInit(listAdd, Number(differs)))),
        ["MemberMemberBinding.Bindings"] = differs => Expression.MemberInit(holderNew, Expression.MemberBind(holderChild, Expression.Bind(holderX, Number(differs)))),
        ["MethodCallExpression.Arguments"] = differs => Expression.Call(Method(nameof(More)), Expression.Constant(3), Number(differs)),
        ["MethodCallExpression.Method"] = differs => Expression.Call(Method(differs ? nameof(Less) : nameof(More)), Expression.Constant(3), Expression.Constant(4)),
        ["MethodCallExpression.Object"] = differs => Expression.Call(Number(differs), typeof(int).GetMethod(nameof(int.GetHashCode))!),
        ["NewArrayExpression.Expressions"] = differs => Expression.NewArrayInit(typeof(int), Number(differs)),
        ["NewExpression.Arguments"] = differs => Expression.New(typeof(Version).GetConstructor([typeof(int), typeof(int)])!, Expression.Constant(3), Number(differs)),
        ["NewExpression.Constructor"] = differs => Expression.New(typeof(Holder).GetConstructor([differs ? typeof(string) : typeof(object)])!, Expression.Constant("a")),
        ["NewExpression.Members"] = differs => Expression.New(typeof(Version).GetConstructor([typeof(int), typeof(int)])!, [Expression.Constant(3), Expression.Constant(3)], typeof(Version).GetProperty(differs ? nameof(Version.Build) : nameof(Version.Major))!, typeof(Version).GetProperty(nameof(Version.Minor))!),
        ["RuntimeVariablesExpression.Variables"] = differs => Expression.Block([first, second], differs ? Expression.RuntimeVariables(second, first) : Expression.RuntimeVariables(first, second)),
        ["SwitchCase.Body"] = differs => Switched(Expression.Constant(3), Expression.Constant(4), null, Expression.SwitchCase(Number(differs), Expression.Constant(5))),
        ["SwitchCase.TestValues"] = differs => Switched(Expression.Constant(3), Expression.Constant(4), null, Expression.SwitchCase(Expression.Constant(5), Number(differs))),
        ["SwitchExpression.Cases"] = differs => Switched(Expression.Constant(3), Expression.Constant(4), null, differs ? [Expression.SwitchCase(Expression.Constant(5), Expression.Constant(6)), Expression.SwitchCase(Expression.Constant(7), Expression.Constant(8))] : [Expression.SwitchCase(Expression.Constant(5), Expression.Constant(6))]),
        ["SwitchExpression.Comparison"] = differs => Switched(Expression.Constant(3), Expression.Constant(4), differs ? nameof(Far) : nameof(Near), Expression.SwitchCase(Expression.Constant(5), Expression.Constant(6))),
        ["SwitchExpression.DefaultBody"] = differs => Switched(Expression.Constant(3), Number(differs), null, Expression.SwitchCase(Expression.Constant(5), Expression.Constant(6))),
        ["SwitchExpression.SwitchValue"] = differs => Switched(Number(differs), Expression.Constant(4), null, Expression.SwitchCase(Expression.Constant(5), Expression.Constant(6))),
        ["SymbolDocumentInfo.DocumentType"] = differs => Expression.DebugInfo(Expression.SymbolDocument("a", new(1, 0, 0, new byte[8]), new(2, 0, 0, new byte[8]), new(differs ? 4 : 3, 0, 0, new byte[8])), 1, 1, 2, 2),
        ["SymbolDocumentInfo.FileName"] = differs => Expression.DebugInfo(Expression.SymbolDocument(differs ? "b" : "a"), 1, 1, 2, 2),
        ["SymbolDocumentInfo.Language"] = differs => Expression.DebugInfo(Expression.SymbolDocument("a", new Guid(differs ? 2 : 1, 0, 0, new byte[8])), 1, 1, 2, 2),
        ["SymbolDocumentInfo.LanguageVendor"] = differs => Expression.DebugInfo(Expression.SymbolDocument("a", new(1, 0, 0, new byte[8]), new Guid(differs ? 3 : 2, 0, 0, new byte[8])), 1, 1, 2, 2),
        ["TryExpression.Body"] = differs => Expression.TryCatch(Number(differs), Caught(typeof(Exception), false, Expression.Constant(3), null)),
        ["TryExpression.Fault"] = differs => Expression.TryFault(Expression.Constant(3), Number(differs)),
        ["TryExpression.Finally"] = differs => Expression.TryFinally(Expression.Constant(3), Number(differs)),
        ["TryExpression.Handlers"] = differs => Expression.TryCatch(Expression.Constant(3), differs ? [Caught(typeof(FormatException), false, Expression.Constant(4), null), Caught(typeof(Exception), false, Expression.Constant(4), null)] : [Caught(typeof(FormatException), false, Expression.Constant(4), null)]),
        ["TypeBinaryExpression.Expression"] = differs => Expression.TypeIs(Boxed(differs), typeof(int)),
        ["TypeBinaryExpression.TypeOperand"] = differs => Expression.TypeIs(Boxed(1), differs ? typeof(string) : typeof(int)),
        ["UnaryExpression.Method"] = differs => Expression.Negate(Expression.Constant(1), typeof(ExpressionComparisonMembers).GetMethod(differs ? nameof(Flip) : nameof(Keep))),
        ["UnaryExpression.Operand"] = differs => Expression.Negate(Number(differs))
    };

    static readonly SortedDictionary<string, string> toldByOthers = new(StringComparer.Ordinal)
    {
        ["BinaryExpression.IsLifted"] = "follows from the operands and the method",
        ["BinaryExpression.IsLiftedToNull"] = "follows from the operands, the method and the type",
        ["BlockExpression.Result"] = "is the last of the expressions",
        ["CatchBlock.Variable"] = "is told apart by which variable it is, so two trees which each declare their own are unequal whatever else they hold",
        ["DebugInfoExpression.Document"] = "is compared by its own members",
        ["DebugInfoExpression.IsClear"] = "follows from the lines",
        ["ElementInit.ArgumentCount"] = "is how many arguments there are",
        ["Expression.CanReduce"] = "follows from the kind of node",
        ["IndexExpression.ArgumentCount"] = "is how many arguments there are",
        ["InvocationExpression.ArgumentCount"] = "is how many arguments there are",
        ["LabelTarget.Type"] = "follows from the type of the node which places the label",
        ["LambdaExpression.ReturnType"] = "follows from the type of the lambda",
        ["MethodCallExpression.ArgumentCount"] = "is how many arguments there are",
        ["NewExpression.ArgumentCount"] = "is how many arguments there are",
        ["ParameterExpression.IsByRef"] = "follows from the type of the lambda which declares it",
        ["ParameterExpression.Name"] = "is not compared, as nothing evaluates it",
        ["UnaryExpression.IsLifted"] = "follows from the operand and the method",
        ["UnaryExpression.IsLiftedToNull"] = "follows from the operand, the method and the type"
    };

    static readonly SortedDictionary<string, Func<(Expression, Expression)>> nestings = new(StringComparer.Ordinal)
    {
        ["arrays"] = () =>
        (
            Expression.NewArrayInit(typeof(object), Expression.NewArrayInit(typeof(object), Boxed(1)), Boxed(2)),
            Expression.NewArrayInit(typeof(object), Expression.NewArrayInit(typeof(object), Boxed(1), Boxed(2)))
        ),
        ["blocks"] = () =>
        (
            Expression.Block(Expression.Block(Expression.Constant(1)), Expression.Constant(2)),
            Expression.Block(Expression.Block(Expression.Constant(1), Expression.Constant(2)))
        ),
        ["member initializers"] = () =>
        (
            Expression.MemberInit(holderNew, Expression.MemberBind(holderChild, Expression.Bind(holderX, Expression.Constant(1))), Expression.Bind(holderY, Expression.Constant(2))),
            Expression.MemberInit(holderNew, Expression.MemberBind(holderChild, Expression.Bind(holderX, Expression.Constant(1)), Expression.Bind(holderY, Expression.Constant(2))))
        ),
        ["switch cases"] = () =>
        (
            Switched(first, Expression.Constant(5), null, Expression.SwitchCase(Expression.Constant(2), Expression.Constant(1)), Expression.SwitchCase(Expression.Constant(4), Expression.Constant(3))),
            Switched(first, Expression.Constant(5), null, Expression.SwitchCase(Expression.Constant(4), Expression.Constant(1), Expression.Constant(2), Expression.Constant(3)))
        )
    };

    readonly Expressions.ExpressionEqualityComparer comparer = Expressions.ExpressionEqualityComparer.Default;

    public static int Flip(int value) =>
        -value;

    public static int Keep(int value) =>
        value;

    public static IEnumerable<object[]> Nestings =>
        nestings.Keys.Select(name => new object[] { name });

    public static IEnumerable<object[]> Recorded =>
        recorded.Keys.Select(name => new object[] { name });

    static bool IsPartOfATree(Type type) =>
        type.Assembly == typeof(Expression).Assembly && type.Namespace == typeof(Expression).Namespace && type.IsClass && !typeof(Delegate).IsAssignableFrom(type);

    static SortedSet<string> MembersOfTrees()
    {
        var members = new SortedSet<string>(StringComparer.Ordinal);
        var found = new HashSet<Type>(typeof(Expression).Assembly.GetExportedTypes().Where(type => typeof(Expression).IsAssignableFrom(type) || typeof(MemberBinding).IsAssignableFrom(type)));
        var remaining = new Queue<Type>(found);
        while (remaining.TryDequeue(out var type))
            foreach (var property in type.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public))
            {
                if (property.GetMethod is not { } getMethod || getMethod.GetBaseDefinition() != getMethod)
                    continue;
                members.Add($"{type.Name}.{property.Name}");
                foreach (var held in property.PropertyType.GetGenericArguments().Append(property.PropertyType))
                    if (IsPartOfATree(held) && found.Add(held))
                        remaining.Enqueue(held);
            }
        return members;
    }

    [TestMethod]
    public void EveryMemberOfATreeIsAccountedFor()
    {
        var members = MembersOfTrees();
        Assert.AreEqual(string.Empty, string.Join(", ", members.Except(recorded.Keys).Except(toldByOthers.Keys)), "members of expression trees no row accounts for");
        Assert.AreEqual(string.Empty, string.Join(", ", recorded.Keys.Concat(toldByOthers.Keys).Except(members)), "rows for members expression trees don't have");
        Assert.AreEqual(string.Empty, string.Join(", ", recorded.Keys.Intersect(toldByOthers.Keys)), "members accounted for twice");
    }

    [TestMethod]
    [DynamicData(nameof(Recorded))]
    public void TreesDifferingInOneMemberAreUnequal(string member)
    {
        var make = recorded[member];
        foreach (var differs in new[] { false, true })
        {
            Assert.IsTrue(comparer.Equals(make(differs), make(differs)), "two trees made alike are unequal, so the row shows nothing");
            Assert.AreEqual(comparer.GetHashCode(make(differs)), comparer.GetHashCode(make(differs)));
        }
        Assert.IsFalse(comparer.Equals(make(false), make(true)));
        Assert.IsFalse(comparer.Equals(make(true), make(false)));
    }

    [TestMethod]
    [DynamicData(nameof(Nestings))]
    public void TheSameItemsNestedDifferentlyAreUnequal(string nested)
    {
        var (x, y) = nestings[nested]();
        Assert.IsFalse(comparer.Equals(x, y));
        var (again, _) = nestings[nested]();
        Assert.IsTrue(comparer.Equals(x, again));
        Assert.AreEqual(comparer.GetHashCode(x), comparer.GetHashCode(again));
    }

    [TestMethod]
    public void ACoalesceWithAConversionAndOneWithoutAreUnequal() =>
        Assert.IsFalse(comparer.Equals(Expression.Coalesce(Expression.Constant("a"), Expression.Constant("b")), Expression.Coalesce(Expression.Constant("a"), Expression.Constant("b"), Suffixing("1"))));

    [TestMethod]
    public void JumpsToLabelsPlacedOutsideTheTreesComparedAreEqualOnlyWhereTheLabelIsTheSame()
    {
        var one = Expression.Label();
        var two = Expression.Label();
        Assert.IsTrue(comparer.Equals(Expression.Goto(one), Expression.Goto(one)));
        Assert.IsFalse(comparer.Equals(Expression.Goto(one), Expression.Goto(two)));
        Assert.AreEqual(comparer.GetHashCode(Expression.Goto(one)), comparer.GetHashCode(Expression.Goto(one)));
    }

    [TestMethod]
    public void NodesOfKindsTheLibraryDoesNotKnowAreEqualOnlyWhereTheySayTheyAre()
    {
        var opaque = new Opaque(1);
        Assert.IsTrue(comparer.Equals(Expression.Negate(opaque), Expression.Negate(opaque)));
        Assert.AreEqual(comparer.GetHashCode(Expression.Negate(opaque)), comparer.GetHashCode(Expression.Negate(opaque)));
        Assert.IsFalse(comparer.Equals(Expression.Negate(opaque), Expression.Negate(new Opaque(2))));
    }

    [TestMethod]
    public void AParameterReadPastTheLambdaWhichDeclaresItAgainIsNotThatLambdas()
    {
        var outer = Expression.Parameter(typeof(int));
        var inner = Expression.Parameter(typeof(int));
        static Expression<Func<int, int>> make(ParameterExpression declared, ParameterExpression nested, ParameterExpression read) =>
            Expression.Lambda<Func<int, int>>(Expression.Add(Expression.Invoke(Expression.Lambda<Func<int, int>>(nested, nested), Expression.Constant(1)), read), declared);
        Assert.IsFalse(comparer.Equals(make(outer, outer, outer), make(outer, inner, inner)));
        Assert.IsTrue(comparer.Equals(make(outer, outer, outer), make(outer, inner, outer)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnObservationShowsTheValueEachConversionGives(bool useObservationAcceleration)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useObservationAcceleration });
        var person = Expression.Parameter(typeof(Observable.TestPerson), "person");
        var name = Expression.Property(person, nameof(Observable.TestPerson.Name));
        var lambda = Expression.Lambda<Func<Observable.TestPerson, string[]>>(Expression.NewArrayInit(typeof(string), Expression.Coalesce(name, Expression.Constant("none"), Suffixing("1")), Expression.Coalesce(name, Expression.Constant("none"), Suffixing("2"))), person);
        var john = new Observable.TestPerson("John");
        using var observation = observer.Observe(lambda, john);
        Assert.IsNull(observation.Evaluation.Fault);
        CollectionAssert.AreEqual(new[] { "John1", "John2" }, observation.Evaluation.Result);
        john.Name = "Jon";
        CollectionAssert.AreEqual(new[] { "Jon1", "Jon2" }, observation.Evaluation.Result);
    }
}
