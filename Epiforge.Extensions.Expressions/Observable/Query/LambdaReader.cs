namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Reads a lambda once: finds what it reads, takes out what it captured, and has it show each object it gets to
/// </summary>
/// <remarks>
/// <c>i => i.Friend.Score + captain.Score</c> becomes <c>own.See(0, i.Friend).Score + shared.See(0, captain).Score</c>; see <c>Design/queries.md</c> for what becomes of what it makes
/// </remarks>
sealed class LambdaReader<T>(ParameterExpression parameter, ExpressionObserverOptions options) :
    Describer(parameter)
{
    static readonly MethodInfo announcements = typeof(Reach<T>).GetMethod(nameof(Reach<T>.Announcements))!;
    static readonly MethodInfo contentsChanges = typeof(Reach<T>).GetMethod(nameof(Reach<T>.ContentsChanges))!;
    static readonly MethodInfo count = typeof(Reach<T>).GetMethod(nameof(Reach<T>.Count))!;
    static readonly MethodInfo from = typeof(Reach<T>).GetMethod(nameof(Reach<T>.From))!;
    static readonly MethodInfo fromAny = typeof(Reach<T>).GetMethod(nameof(Reach<T>.FromAny))!;
    static readonly MethodInfo hold = typeof(Reach<T>).GetMethod(nameof(Reach<T>.Hold))!;
    static readonly MethodInfo isMade = typeof(Reach<T>).GetMethod(nameof(Reach<T>.IsMade))!;
    static readonly MethodInfo isSettled = typeof(Reach<T>).GetMethod(nameof(Reach<T>.IsSettled))!;
    static readonly MethodInfo made = typeof(Reach<T>).GetMethod(nameof(Reach<T>.Made))!;
    static readonly MethodInfo begin = typeof(SharedReach<T>).GetMethod(nameof(SharedReach<T>.Begin), [typeof(int)])!;
    static readonly MethodInfo compare = typeof(SharedReach<T>).GetMethod(nameof(SharedReach<T>.Compare))!;
    static readonly MethodInfo compareAny = typeof(SharedReach<T>).GetMethod(nameof(SharedReach<T>.CompareAny))!;
    static readonly MethodInfo isKept = typeof(SharedReach<T>).GetMethod(nameof(SharedReach<T>.IsKept))!;
    static readonly MethodInfo keep = typeof(SharedReach<T>).GetMethod(nameof(SharedReach<T>.Keep))!;
    static readonly MethodInfo value = typeof(SharedReach<T>).GetMethod(nameof(SharedReach<T>.Value))!;
    static readonly MethodInfo make = typeof(Reach<T>).GetMethod(nameof(Reach<T>.Make))!;
    static readonly MethodInfo see = typeof(Reach<T>).GetMethod(nameof(Reach<T>.See), [typeof(int), typeof(object)])!;
    static readonly MethodInfo seeElement = typeof(Reach<T>).GetMethod(nameof(Reach<T>.See), [typeof(Reach<T>), typeof(int), typeof(object)])!;

    /// <summary>
    /// Whether the lambda gives anything to code which nobody can look into, such as a method
    /// </summary>
    bool asksMethods;

    /// <summary>
    /// How often it got to what may be disposed of: what the lambda makes, a query, or a variable after either. Where only a number or a text comes of that, it doesn't count.
    /// </summary>
    int ending;

    /// <summary>
    /// The variables which hold arguments of invoked lambdas, and of each whether it depends on the element, and what was looked into where it is evaluated
    /// </summary>
    Dictionary<ParameterExpression, (bool IsOfElement, bool NeedsElement, Notes Notes, Source[] Sources)>? arguments;

    /// <summary>
    /// What the lambda made of which something may be in what is being read, beginning with <see cref="sourcesBefore" /> for the expression which is visited
    /// </summary>
    List<Source>? sources;

    int sourcesBefore;
    readonly List<(object? Value, ParameterExpression Variable)> captured = [];

    bool isShareable = true;

    /// <summary>
    /// Whether the lambda only reads something of what is visited next or builds a query over it, so that it isn't part of what the lambda yields
    /// </summary>
    bool isNextOnlyRead;

    /// <summary>
    /// Whether what is being visited may be part of what the lambda yields
    /// </summary>
    bool isShown;

    /// <summary>
    /// The steps at which something which was captured is shown by a part of the lambda whose outcome isn't compared
    /// </summary>
    readonly List<Found> readForEachAt = [];

    /// <summary>
    /// For each part read or compared for all elements, whether it stands within another
    /// </summary>
    readonly List<bool> areWithinOthers = [];

    /// <summary>
    /// Whether what is being visited is part of something the lambda reads once for all elements
    /// </summary>
    bool isWithinKept;

    readonly HashSet<string> names = [];
    readonly ParameterExpression own = Expression.Parameter(typeof(Reach<T>));
    readonly List<Found> ownSteps = [];

    /// <summary>
    /// Whether anything read since this was last reset depends on the element, and not only on what was captured
    /// </summary>
    bool isOfElement;

    /// <summary>
    /// Whether what is being visited can't be told without the element; what a method makes of captured things belongs to the element, but needs nothing of it
    /// </summary>
    bool needsElement;

    /// <summary>
    /// Takes what an object is given which is being visited, while the lambda keeps that, and leaves a variable in the place of each
    /// </summary>
    List<Read>? given;

    /// <summary>
    /// Where what is being visited goes
    /// </summary>
    Way way;

    readonly ParameterExpression shared = Expression.Parameter(typeof(SharedReach<T>));
    readonly List<Found> sharedSteps = [];

    /// <summary>
    /// The parts of the lambda which are known to be read for each element
    /// </summary>
    HashSet<Expression>? readForEach;

    /// <summary>
    /// How often the lambda shows something it captured
    /// </summary>
    int timesShared;

    internal object?[] Captured =>
        captured.Select(one => one.Value).ToArray();

    internal Plan<T> Plan =>
        new([.. names], Steps(ownSteps), Steps(sharedSteps))
        {
            AsksMethods = asksMethods,
            AreWithinOthers = [.. areWithinOthers],
            MayEnd = ending > 0,
            LooksIntoElementOnly = ownSteps is [{ Inputs: < 0, Of: < 0, IsNoted: false, Names.Count: 0 } only] && only.Target == parameter
        };

    internal Shape? Shape =>
        isShareable ? new([typeof(T), .. Parts]) : null;

    /// <summary>
    /// Has the lambda count how often the object it has just shown announces what a getter reads, or yields <c>null</c> if it can't
    /// </summary>
    Expression? Announced(Expression target, int index, bool isOwn, string[] read)
    {
        if (read.Length == 0 || index < 0)
            return null;
        var steps = isOwn ? ownSteps : sharedSteps;
        var counting = new Found(target) { Of = index };
        counting.Names.UnionWith(read);
        steps.Add(counting);
        return Expression.Call(isOwn ? own : shared, announcements, Expression.Constant(steps.Count - 1));
    }

    /// <summary>
    /// Whether two expressions are the same way to the same object: a name, or something captured, and members read from there
    /// </summary>
    /// <remarks>
    /// Whatever else a lambda gets to belongs to the place where it does. One node may stand in several, and each makes or asks for an object of its own.
    /// </remarks>
    bool AreSame(Expression? x, Expression? y) =>
        (x, y) switch
        {
            (null, null) => true,
            (ParameterExpression one, ParameterExpression other) => one == other,
            (ConstantExpression one, ConstantExpression other) => ReferenceEquals(one.Value, other.Value) && one.Type == other.Type,
            (MemberExpression one, MemberExpression other) => one.Member == other.Member && !HasPlace(one) && AreSame(one.Expression, other.Expression),
            _ => false
        };

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Where there is no code for the lambda it is interpreted")]
    internal Func<object?[], Evaluator<T, TResult>> Compile<TResult>(Expression rewritten)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
            return Interpreted<TResult>(rewritten);
        var splitter = new Splitter([parameter, own, shared]);
        rewritten = splitter.Visit(rewritten);
        var evaluator = Expression.Lambda<Evaluator<T, TResult>>(rewritten, parameter, own, shared);
        if (captured.Count == 0 && splitter.Parts.Count == 0)
        {
            var evaluate = evaluator.Compile();
            return _ => evaluate;
        }
        var values = Expression.Parameter(typeof(object?[]));
        return Expression.Lambda<Func<object?[], Evaluator<T, TResult>>>
        (
            Expression.Block
            (
                [.. captured.Select(one => one.Variable), .. splitter.Parts.Select(part => part.Variable)],
                [
                    .. captured.Select((one, i) => (Expression)Expression.Assign(one.Variable, Expression.Convert(Expression.ArrayIndex(values, Expression.Constant(i)), one.Variable.Type))),
                    .. splitter.Parts.Select(part => Expression.Assign(part.Variable, part.Lambda)),
                    evaluator
                ]
            ),
            values
        ).Compile();
    }

    /// <summary>
    /// Has the lambda interpreted as one of two parameters: the element, and an array of all else
    /// </summary>
    /// <remarks>
    /// To get from a delegate of three parameters to its interpreter, .NET writes a method, even where it says that none can be. Of two or fewer it needs none.
    /// </remarks>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Where there is no code for the lambda it is interpreted")]
    Func<object?[], Evaluator<T, TResult>> Interpreted<TResult>(Expression rewritten)
    {
        var given = Expression.Parameter(typeof(object?[]));
        ParameterExpression[] variables = [own, shared, .. captured.Select(one => one.Variable)];
        var evaluate = Expression.Lambda<Func<T, object?[], TResult>>
        (
            Expression.Block(variables, [.. variables.Select((variable, i) => Expression.Assign(variable, Expression.Convert(Expression.ArrayIndex(given, Expression.Constant(i)), variable.Type))), rewritten]),
            parameter,
            given
        ).Compile();
        return values => (element, own, shared) => evaluate(element, [own, shared, .. values]);
    }

    /// <summary>
    /// Has the lambda show the object it reads an indexer of, which may announce that as a property, as a collection, or as both
    /// </summary>
    Read Indexed(Expression target, Read read, string? name)
    {
        var announced = Names(name);
        if (WithoutConversions(target) != parameter)
            return Shown(target, read, true, announced);
        names.UnionWith(announced);
        return Shown(target, read, true);
    }

    /// <summary>
    /// Whether it makes no difference how often an argument is evaluated, since it is only a name for what is there
    /// </summary>
    static bool IsAtHand(Expression argument) =>
        argument is ParameterExpression or ConstantExpression || argument is UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Operand: { Type.IsValueType: false } operand } && argument.Type.IsAssignableFrom(operand.Type) && IsAtHand(operand);

    /// <summary>
    /// Whether an expression yields something which is kept, and so is another whenever that is made anew
    /// </summary>
    bool HasPlace(Expression node) =>
        options.IsDisposedOf(node);

    static bool IsCollection(Type type) =>
        typeof(IEnumerable).IsAssignableFrom(type);

    /// <summary>
    /// Whether an expression yields something of which nobody can announce that it is another: what was captured, the element, a query the lambda makes, and an entry of an array or a part of a structure which is such a thing
    /// </summary>
    bool IsOrigin(Expression node) =>
        Origins.Of(node) is var whole && (whole == parameter || Origins.IsCaptured(whole) || Origins.IsQuery(whole) && HasPlace(whole));

    /// <summary>
    /// Whether a parameter is the element, an argument which depends on it, or an exception which was caught
    /// </summary>
    bool IsOfElement(ParameterExpression one) =>
        arguments is null || !arguments.TryGetValue(one, out var known) || known.IsOfElement;

    /// <summary>
    /// Whether an expression only reads what no element matters to: members, indexers and operators of .NET
    /// </summary>
    bool IsReadOnly(Expression node)
    {
        if (readForEach?.Contains(node) ?? false)
            return false;
        var isReadOnly = node switch
        {
            BinaryExpression { Conversion: null } binary => IsOfDotNet(binary.Method) && node.NodeType is < ExpressionType.AddAssign or > ExpressionType.PostDecrementAssign and not ExpressionType.Assign && IsReadOnly(binary.Left) && IsReadOnly(binary.Right),
            ConditionalExpression condition => IsReadOnly(condition.Test) && IsReadOnly(condition.IfTrue) && IsReadOnly(condition.IfFalse),
            ConstantExpression => true,
            MemberExpression { Expression: { } target } member => !HasPlace(member) && IsReadOnly(target),
            MethodCallExpression { Object: { } target, Method: { IsSpecialName: true, Name: "get_Item" } method } call => !HasPlace(call) && IsReadOnly(target) && call.Arguments.All(IsReadOnly),
            ParameterExpression parameter => !IsOfElement(parameter),
            TypeBinaryExpression type => IsReadOnly(type.Expression),
            UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.Negate or ExpressionType.NegateChecked or ExpressionType.Not or ExpressionType.OnesComplement or ExpressionType.TypeAs or ExpressionType.UnaryPlus or ExpressionType.ArrayLength } unary => IsOfDotNet(unary.Method) && IsReadOnly(unary.Operand),
            _ => false
        };
        if (!isReadOnly)
            (readForEach ??= []).Add(node);
        return isReadOnly;
    }

    static bool IsOfDotNet(MethodInfo? method) =>
        method is null || method.DeclaringType!.Assembly == typeof(int).Assembly;

    /// <summary>
    /// Has the lambda compare what something yields which depends on no element and calls something, if it hears of something captured there
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The generic method is the library's own, and has no requirements of its type")]
    Expression ComparedForAll(Expression node)
    {
        var (partsBefore, readBefore, sharedBefore) = (areWithinOthers.Count, readForEachAt.Count, timesShared);
        var read = base.Visit(node);
        if (needsElement || timesShared == sharedBefore)
            return read;
        for (var i = partsBefore; i < areWithinOthers.Count; ++i)
            areWithinOthers[i] = true;
        readForEachAt.RemoveRange(readBefore, readForEachAt.Count - readBefore);
        var index = Expression.Constant(areWithinOthers.Count);
        areWithinOthers.Add(false);
        var begun = Expression.Call(shared, begin, index);
        return RuntimeFeature.IsDynamicCodeSupported
            ? Expression.Call(shared, compare.MakeGenericMethod(node.Type), begun, read)
            : Expression.Convert(Expression.Call(shared, compareAny, begun, Expression.Convert(read, typeof(object))), node.Type);
    }

    /// <summary>
    /// Has the lambda read something once in each pass over all elements, if it hears of something captured there
    /// </summary>
    Expression KeptForAll(Expression node)
    {
        isWithinKept = true;
        var before = timesShared;
        var read = base.Visit(node);
        isWithinKept = false;
        if (timesShared == before)
            return read;
        var index = Expression.Constant(areWithinOthers.Count);
        areWithinOthers.Add(false);
        return Expression.Condition
        (
            Expression.Call(shared, isKept, index),
            Expression.Convert(Expression.Call(shared, value, index), node.Type),
            Expression.Convert(Expression.Call(shared, keep, index, Expression.Convert(read, typeof(object))), node.Type)
        );
    }

    internal static bool MayAnnounce(Type type) =>
        !type.IsValueType && (!type.IsSealed || typeof(INotifyPropertyChanged).IsAssignableFrom(type) || typeof(INotifyCollectionChanged).IsAssignableFrom(type) || typeof(INotifyDictionaryChanged).IsAssignableFrom(type));

    /// <summary>
    /// Has the lambda make an object only when what it is made from is no longer the same
    /// </summary>
    /// <remarks>
    /// Each element gets one of its own. Only a query made from nothing but what was captured is made once for all, and lives until no element shows it any more, and so is an array which is made for it.
    /// </remarks>
    /// <param name="node">The expression which makes it</param>
    /// <param name="given">What it is made from</param>
    /// <param name="noted">What was looked into there</param>
    /// <param name="isShown">Whether it may be part of what the lambda yields</param>
    /// <param name="isByMethod">Whether a method makes it, for which all counts that was looked into, and not only what nobody announces to be another</param>
    /// <param name="update">Puts other expressions in the place of those it is made from</param>
    /// <param name="announced">How often it was announced that there is another, if that is announced</param>
    /// <param name="isForQuery">Whether it is an array which only a query is made from</param>
    Expression Kept(Expression node, Read[] given, Notes noted, bool isShown, bool isByMethod, Func<Expression[], Expression> update, Expression? announced = null, bool isForQuery = false)
    {
        var isOwn = Array.Exists(given, one => one.IsOfElement) || !Origins.IsQuery(node) && !isForQuery;
        var isHeld = !isOwn && isShown;
        isOfElement |= isOwn;
        needsElement |= isOwn;
        var steps = isOwn ? ownSteps : sharedSteps;
        var reach = isOwn ? own : shared;
        var index = Expression.Constant(steps.Count);
        var inputs = 0;
        var statements = new List<Expression>();
        var variables = new List<ParameterExpression>();
        var remade = new List<Expression>();
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Called only where dynamic code is supported")]
        [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The method asks nothing of its type")]
        static MethodInfo fromOf(Type type) =>
            from.MakeGenericMethod(type);
        void take(Expression value, bool mayEnd)
        {
            var input = Expression.Constant(inputs++);
            statements.Add(RuntimeFeature.IsDynamicCodeSupported
                ? Expression.Call(reach, fromOf(value.Type), index, input, value, Expression.Constant(mayEnd))
                : Expression.Call(reach, fromAny, index, input, Expression.Convert(value, typeof(object)), Expression.Constant(mayEnd)));
        }
        Expression taken(Read one)
        {
            if (one.Given.NodeType is ExpressionType.Quote)
                foreach (var variable in ParameterFinder.Find(one.Given))
                    take(variable, ending > 0 && variable != parameter);
            else if (one.Given is not ConstantExpression || one.Rewritten is not (ConstantExpression or ParameterExpression))
            {
                var variable = Expression.Variable(one.Rewritten.Type);
                variables.Add(variable);
                statements.Add(Expression.Assign(variable, one.Rewritten));
                take(variable, one.MayEnd);
                if (one.HasMade)
                    remade.AddRange(statements.TakeLast(2));
                return variable;
            }
            return one.Rewritten;
        }
        var all = Array.ConvertAll(given, taken);
        if (announced is not null)
            take(announced, false);
        foreach (var one in noted.Of.Where(one => noted.CountsAll || one.IsOfOrigin))
        {
            one.Step.CountsContents = true;
            statements.Add(Expression.Call(reach, count, index, one.Variable));
        }
        way.Notes?.Of.AddRange(noted.Of);
        Declare(noted, variables, statements);
        var madeFrom = TakeSources(sourcesBefore);
        var fromOwn = madeFrom.Where(one => one.Own >= 0).Select(one => one.Own).ToArray();
        steps.Add(new(node) { Inputs = inputs, IsToBeDisposedOf = HasPlace(node), Made = [.. noted.Made], From = isOwn ? fromOwn : [.. madeFrom.Where(one => one.Shared >= 0).Select(one => one.Shared)] });
        (sources ??= []).Add(new(isOwn ? ownSteps.Count - 1 : isHeld ? ownSteps.Count : -1, isOwn ? -1 : sharedSteps.Count - 1));
        if (remade.Count > 0)
            statements.Add(Expression.IfThen(Expression.Not(Expression.Call(reach, isSettled, index)), Expression.Block(remade)));
        var before = Expression.Call(reach, made, index);
        var anew = Expression.Call(reach, make, index, Expression.Convert(update(all), typeof(object)), Expression.Constant(isHeld));
        Expression yielded = Expression.Condition(Expression.Call(reach, isMade, index), before, anew);
        if (isHeld)
        {
            yielded = Expression.Call(own, hold, Expression.Constant(ownSteps.Count), yielded);
            ownSteps.Add(new(node) { Inputs = 0, IsToBeDisposedOf = true, From = fromOwn });
        }
        statements.Add(Expression.Convert(yielded, node.Type));
        return Expression.Block(variables, statements);
    }

    /// <summary>
    /// Has the lambda call a method or an operator again only when it is given something else
    /// </summary>
    Expression KeptOfMethod(Expression node, IEnumerable<Expression> arguments, bool isShown, Func<Expression[], Expression> update)
    {
        var noted = new Notes { IsOfQuery = Origins.IsQuery(node) };
        return Kept(node, GiveKept(arguments, Origins.IsQuery(node) ? Following.Nothing : Following.Everything, noted), noted, isShown, true, update);
    }

    /// <summary>
    /// Declares the variables of what was noted around whatever they are for, each of which is zero until the lambda gets there
    /// </summary>
    /// <remarks>
    /// A compiled lambda uses its variables again for the next block, and doesn't clear them.
    /// </remarks>
    void Declare(Notes noted, List<ParameterExpression> variables, List<Expression> statements)
    {
        if (way.Notes is { } notes)
            notes.Variables.AddRange(noted.Variables);
        else
        {
            variables.AddRange(noted.Variables);
            statements.InsertRange(0, noted.Variables.Select(one => Expression.Assign(one, Expression.Constant(0L))));
        }
    }

    /// <summary>
    /// Has the lambda ask a getter for an object only when that is announced, or when it asks another object or with other arguments
    /// </summary>
    Expression KeptOfGetter(Expression node, Expression? seen, Read target, Read[] given, Notes noted, bool isShown, string[] announced, Func<Expression?, Expression[], Expression> update)
    {
        if (seen is null)
            return Kept(node, given, noted, isShown, true, all => update(null, all));
        var before = way;
        way = way with { Notes = noted };
        target = Shown(seen, target, given.Length > 0, out var index, announced);
        way = before;
        return Kept(node, [target, .. given], noted, isShown, true, all => update(all[0], all[1..]), Announced(seen, index, target.IsOfElement, announced));
    }

    /// <summary>
    /// The names under which an object announces an indexer
    /// </summary>
    static string[] Names(string? name) =>
        name is null ? [] : [name, $"{name}[]"];

    /// <summary>
    /// Reads what somebody is given, and has the lambda look into what that calls for, whichever way it gets there
    /// </summary>
    /// <param name="node">What is given</param>
    /// <param name="to">What is looked into of it</param>
    Read Give(Expression node, Following to)
    {
        var before = way;
        way = way with { Following = to, IsHandedOn = to is Following.Everything, IsForKept = false };
        asksMethods |= to is Following.Everything;
        var read = VisitOne(node);
        way = before;
        return read;
    }

    Expression[] GiveEach(IEnumerable<Expression> nodes, Following to) =>
        nodes.Select(node => Give(node, to).Rewritten).ToArray();

    /// <summary>
    /// Reads what something is given which is kept, and notes what is looked into there
    /// </summary>
    /// <param name="to">What is looked into of it</param>
    /// <param name="noted">What was noted</param>
    /// <param name="read">Reads it</param>
    TRead GiveKept<TRead>(Following to, Notes noted, Func<TRead> read)
    {
        var before = way;
        asksMethods |= to is Following.Everything;
        noted.CountsAll |= to is Following.Everything;
        way = new(before.Following is Following.Everything && to is Following.Origins ? before.Following : to, noted, false, true);
        var given = read();
        way = before;
        return given;
    }

    Read[] GiveKept(IEnumerable<Expression> nodes, Following to, Notes noted) =>
        GiveKept(to, noted, () => nodes.Select(VisitOne).ToArray());

    /// <summary>
    /// Reads a lambda which is invoked where it stands as if its body stood there, after its arguments, each of which is evaluated once
    /// </summary>
    Expression Invoked(InvocationExpression node, LambdaExpression invoked)
    {
        var values = new Dictionary<ParameterExpression, Expression>();
        var evaluated = new List<(ParameterExpression Variable, Expression Argument)>();
        for (var i = 0; i < node.Arguments.Count; ++i)
        {
            var (taken, argument) = (invoked.Parameters[i], node.Arguments[i]);
            if (IsAtHand(argument))
                values.Add(taken, argument.Type == taken.Type ? argument : Expression.Convert(argument, taken.Type));
            else
            {
                var variable = Expression.Variable(taken.Type, taken.Name);
                values.Add(taken, variable);
                evaluated.Add((variable, argument));
            }
        }
        Parts.Add(evaluated.Count);
        var variables = new List<ParameterExpression>();
        var statements = new List<Expression>();
        foreach (var (variable, argument) in evaluated)
        {
            variables.Add(variable);
            statements.Add(Expression.Assign(variable, Argument(variable, argument)));
            Declare(arguments![variable].Notes, variables, statements);
        }
        var body = Visit(new Replacer(values).Visit(invoked.Body));
        return statements.Count == 0 ? body : Expression.Block(variables, [.. statements, body]);
    }

    /// <summary>
    /// Reads what is assigned to a variable, of which nobody knows yet who gets it
    /// </summary>
    Expression Argument(ParameterExpression variable, Expression argument)
    {
        var noted = new Notes();
        var before = way;
        way = new(Following.Everything, noted, false, false);
        var needed = this.needsElement;
        this.needsElement = false;
        var start = sources?.Count ?? 0;
        var read = VisitOne(argument);
        var needsElement = this.needsElement;
        this.needsElement |= needed;
        way = before;
        Name(variable);
        (arguments ??= []).Add(variable, (read.IsOfElement || !IsReadOnly(argument), needsElement, noted, TakeSources(start)));
        return read.Rewritten;
    }

    /// <summary>
    /// Has the lambda show an object before it reads a property of it or looks into it
    /// </summary>
    Read Shown(Expression target, Read read, bool readsContents, params string[] names) =>
        Shown(target, read, readsContents, out _, names);

    Read Shown(Expression target, Read read, bool readsContents, out int index, params string[] names)
    {
        index = -1;
        if (!MayAnnounce(target.Type))
            return read;
        var isOwn = read.IsOfElement;
        var steps = isOwn ? ownSteps : sharedSteps;
        index = steps.FindIndex(step => AreSame(step.Target, target));
        if (index < 0)
        {
            index = steps.Count;
            steps.Add(new(target));
        }
        if (!isOwn && !isWithinKept)
            readForEachAt.Add(steps[index]);
        steps[index].ReadsContents |= readsContents;
        steps[index].Names.UnionWith(names);
        if (!isOwn)
            ++timesShared;
        var reach = isOwn ? own : shared;
        Expression rewritten = Expression.Convert(target == parameter
            ? Expression.Call(seeElement, own, Expression.Constant(index), Expression.Convert(read.Rewritten, typeof(object)))
            : Expression.Call(reach, see, Expression.Constant(index), Expression.Convert(read.Rewritten, typeof(object))), target.Type);
        if (readsContents && way.Notes is { } notes)
        {
            var (value, note) = (Expression.Variable(target.Type), new Note(Expression.Variable(typeof(long)), steps[index], !way.IsHandedOn && IsOrigin(target)));
            steps[index].IsNoted = true;
            notes.Of.Add(note);
            notes.Variables.Add(note.Variable);
            rewritten = Expression.Block([value], Expression.Assign(value, rewritten), Expression.Assign(note.Variable, Expression.Call(reach, contentsChanges, Expression.Constant(index))), value);
        }
        return read with { Rewritten = rewritten };
    }

    Step[] Steps(List<Found> steps)
    {
        if (steps.Count == 0)
            return [];
        var givenTo = steps.SelectMany((step, index) => step.From.Select(source => (source, index))).ToLookup(one => one.source, one => one.index);
        return steps.Select((step, index) => new Step([.. step.Names], step.ReadsContents, step.CountsContents, step.Inputs, step.Of, step.IsToBeDisposedOf, step.Made) { From = step.From, GivenTo = [.. givenTo[index]], IsReadForEach = step.Inputs >= 0 || step.Of >= 0 || readForEachAt.Contains(step), IsHeardMeanwhile = step.CountsContents || step.Of >= 0 || steps.Exists(one => one.Of == index) }).ToArray();
    }

    /// <summary>
    /// Takes what was noted since as made by the lambda, once the only one is known which gets it
    /// </summary>
    Source[] TakeSources(int start)
    {
        if (sources is null || sources.Count == start)
            return [];
        var taken = sources.Skip(start).Distinct().ToArray();
        sources.RemoveRange(start, sources.Count - start);
        return taken;
    }

    /// <summary>
    /// Notes that what a variable holds goes to whoever is read
    /// </summary>
    void NoteSources(ParameterExpression one)
    {
        if (arguments is not null && arguments.TryGetValue(one, out var known) && known.Sources.Length > 0)
            (sources ??= []).AddRange(known.Sources);
    }

    static Expression WithoutConversions(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs, Method: null, Operand: var operand } ? WithoutConversions(operand) : expression;

    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (node is { NodeType: ExpressionType.Extension, CanReduce: true })
            return Visit(node.ReduceAndCheck());
        if (node is null)
            return base.Visit(node);
        if (node is BlockExpression or DebugInfoExpression or DynamicExpression or GotoExpression or LabelExpression or LambdaExpression or LoopExpression or RuntimeVariablesExpression or SwitchExpression || node.NodeType is ExpressionType.Assign or ExpressionType.Extension or >= ExpressionType.AddAssign and <= ExpressionType.PostDecrementAssign)
            throw new NotSupportedException($"{node} can't be observed, since what it reads can't be followed");
        if (node is ListInitExpression or MemberInitExpression && HasPlace(node))
            throw new NotSupportedException($"{node} can't be observed, since it initializes something which is to be disposed of");
        var endingBefore = ending;
        if (HasPlace(node) || Origins.IsQuery(node) || typeof(IObservableExpression).IsAssignableFrom(node.Type) || ending > 0 && node is ParameterExpression && node != parameter)
            ++ending;
        var start = sourcesBefore;
        sourcesBefore = sources?.Count ?? 0;
        isShown = !isNextOnlyRead;
        isNextOnlyRead = false;
        var (before, carriesNothing) = (way, Alike.CarriesNothing(node.Type));
        var toBeGiven = given;
        var madeBefore = way.Notes?.Made.Count;
        given = null;
        if (carriesNothing)
            way = default;
        var (wasOfElement, needed) = (isOfElement, needsElement);
        isOfElement = needsElement = false;
        var visited = isWithinKept || !carriesNothing ? base.Visit(node) : IsReadOnly(node) ? KeptForAll(node) : ComparedForAll(node);
        if (carriesNothing)
        {
            ending = endingBefore;
            TakeSources(sourcesBefore);
        }
        else if (node is ParameterExpression one)
            NoteSources(one);
        sourcesBefore = start;
        way = before;
        if (way is { Following: not Following.Nothing, Notes: { } notes } && node is ParameterExpression variable && arguments is not null && arguments.TryGetValue(variable, out var known))
            notes.Of.AddRange(known.Notes.Of.Select(one => way.IsHandedOn ? one with { IsOfOrigin = false } : one));
        if (!carriesNothing && (way.Following is Following.Everything && !HandsOn(node) || way.Following is Following.Origins && IsOrigin(node)))
            visited = Shown(node, new(node, visited, isOfElement), true).Rewritten;
        given = toBeGiven;
        if (given is not null)
        {
            var place = Expression.Variable(node.Type);
            given.Add(new(node, visited, isOfElement) { HasMade = way.Notes?.Made.Count > madeBefore, MayEnd = ending > endingBefore, Place = place });
            visited = place;
        }
        isOfElement |= wasOfElement;
        needsElement |= needed;
        return visited;
    }

    /// <summary>
    /// Whether an expression only hands on what was looked into within it, or yields what the lambda has just made, so that it needn't be looked into again
    /// </summary>
    bool HandsOn(Expression node) =>
        node is ConditionalExpression or InvocationExpression { Expression: LambdaExpression } or ListInitExpression or MemberInitExpression or NewArrayExpression or TryExpression or UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs, Method: null } or BinaryExpression { NodeType: ExpressionType.Coalesce } or ConstantExpression { Value: null } || node is NewExpression && !HasPlace(node);

    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node.NodeType is ExpressionType.Coalesce)
            return node.Conversion is null ? base.VisitBinary(node) : Converted(node, node.Conversion);
        if (node.Method is null)
            return base.VisitBinary(node);
        Parts.Add(node.Method);
        if (HasPlace(node) && node.NodeType is not (ExpressionType.AndAlso or ExpressionType.OrElse))
            return KeptOfMethod(node, [node.Left, node.Right], isShown, all => node.Update(all[0], node.Conversion, all[1]));
        return node.Update(Give(node.Left, Following.Everything).Rewritten, node.Conversion, Give(node.Right, Following.Everything).Rewritten);
    }

    /// <summary>
    /// Reads what is the first of two, converted, unless that is null
    /// </summary>
    BlockExpression Converted(BinaryExpression node, LambdaExpression conversion)
    {
        var (first, taken) = (Expression.Variable(node.Left.Type), conversion.Parameters[0]);
        var left = Argument(first, node.Left);
        var converted = Visit(new Replacer(new() { [taken] = taken.Type == first.Type ? first : Expression.Convert(first, taken.Type) }).Visit(conversion.Body));
        Expression typed(Expression one) =>
            one.Type == node.Type ? one : Expression.Convert(one, node.Type);
        var variables = new List<ParameterExpression> { first };
        var statements = new List<Expression> { Expression.Assign(first, left) };
        Declare(arguments![first].Notes, variables, statements);
        statements.Add(Expression.Condition(first.Type.IsValueType && Nullable.GetUnderlyingType(first.Type) is null ? Expression.Constant(true) : Expression.TypeIs(first, first.Type), typed(converted), typed(Visit(node.Right))));
        return Expression.Block(variables, statements);
    }

    /// <summary>
    /// Reads an expression, and says whether what it yields depends on the element
    /// </summary>
    Read VisitOne(Expression? node)
    {
        var (wasOfElement, needed) = (isOfElement, needsElement);
        isOfElement = needsElement = false;
        var (endingBefore, madeBefore) = (ending, way.Notes?.Made.Count);
        var read = new Read(node!, Visit(node)!, isOfElement) { HasMade = way.Notes?.Made.Count > madeBefore, MayEnd = ending > endingBefore };
        isOfElement |= wasOfElement;
        needsElement |= needed;
        return read;
    }

    protected override CatchBlock VisitCatchBlock(CatchBlock node) =>
        base.VisitCatchBlock(node.Variable == parameter ? new Replacer(new() { [parameter] = parameter }).Visited(node) : node);

    protected override Expression VisitConstant(ConstantExpression node)
    {
        if (Written.IsPlain(node))
        {
            Parts.Add(node.Value);
            return node;
        }
        var index = captured.FindIndex(one => ReferenceEquals(one.Value, node.Value) && one.Variable.Type == node.Type);
        if (index < 0)
        {
            index = captured.Count;
            captured.Add((node.Value, Expression.Variable(node.Type)));
        }
        Parts.Add(index);
        return captured[index].Variable;
    }

    protected override Expression VisitIndex(IndexExpression node)
    {
        Parts.Add(node.Indexer);
        asksMethods = true;
        return VisitIndexed(node, node.Object, node.Indexer?.Name, HasPlace(node), node.Arguments, (one, all) => node.Update(one!, all));
    }

    /// <summary>
    /// Reads an indexer, and has the lambda keep what that returns if it is to be disposed of
    /// </summary>
    Expression VisitIndexed(Expression node, Expression? asked, string? name, bool isKept, IReadOnlyCollection<Expression> arguments, Func<Expression?, IEnumerable<Expression>, Expression> update)
    {
        var isShown = this.isShown;
        if (!isKept)
        {
            var before = way;
            way = default;
            var seen = asked is null ? null : Indexed(asked, VisitOne(asked), name).Rewritten;
            way = before;
            return update(seen, GiveEach(arguments, Following.Everything));
        }
        var noted = new Notes { IsOfQuery = Origins.IsQuery(node) };
        var target = asked is null ? default : GiveKept([asked], Following.Nothing, noted)[0];
        return KeptOfGetter(node, asked, target, GiveKept(arguments, Origins.IsQuery(node) ? Following.Nothing : Following.Everything, noted), noted, isShown, asked is null ? [] : Names(name), update);
    }

    protected override Expression VisitInvocation(InvocationExpression node) =>
        node.Expression is LambdaExpression invoked
            ? Invoked(node, invoked)
            : node.Update(Visit(node.Expression), GiveEach(node.Arguments, Following.Everything));

    protected override Expression VisitListInit(ListInitExpression node) =>
        Made(node, one => one.Update((NewExpression)base.VisitNew(one.NewExpression), Visit(one.Initializers, VisitElementInit)));

    /// <summary>
    /// Reads an object or an array which the lambda makes, and has it keep that if it is to be disposed of, or on its way to something which is kept
    /// </summary>
    Expression Made<TNode>(TNode node, Func<TNode, Expression> visit)
        where TNode : Expression
    {
        if (HasPlace(node) || way.IsForKept && !node.Type.IsValueType)
        {
            var isForQuery = !HasPlace(node) && way.Notes!.IsOfQuery && node.Type.IsArray;
            var (noted, taken) = (new Notes { IsOfQuery = isForQuery }, new List<Read>());
            var made = GiveKept(isForQuery ? Following.Nothing : Following.Origins, noted, () =>
            {
                given = taken;
                var read = visit(node);
                given = null;
                return read;
            });
            var kept = Kept(node, [.. taken], noted, !isForQuery, false, all => new Replacer(taken.Select((one, i) => (one.Place, Taken: all[i])).ToDictionary(one => one.Place!, one => one.Taken)).Visit(made), isForQuery: isForQuery);
            if (!HasPlace(node) && !isForQuery)
                way.Notes!.Made.Add(ownSteps.Count - 1);
            return kept;
        }
        var before = way;
        if (way.Following is not Following.Everything)
            way = way with { Following = Following.Origins };
        var visited = visit(node);
        way = before;
        isOfElement |= MayAnnounce(node.Type);
        needsElement |= MayAnnounce(node.Type);
        return visited;
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        Parts.Add(node.Member);
        var isShown = this.isShown;
        isNextOnlyRead = node.Expression is not null && (!isShown || Alike.CarriesNothing(node.Type));
        var before = way;
        way = default;
        var target = VisitOne(node.Expression);
        way = before;
        if (HasPlace(node))
            return KeptOfGetter(node, node.Expression, target, [], new(), isShown, [node.Member.Name], (one, _) => node.Update(one));
        if (node.Expression is not { } seen)
            return node;
        if (WithoutConversions(seen) != parameter)
            return node.Update(Shown(seen, target, Origins.IsOfContents(node), node.Member.Name).Rewritten);
        names.Add(node.Member.Name);
        return node.Update((Origins.IsOfContents(node) ? Shown(seen, target, true) : target).Rewritten);
    }

    protected override Expression VisitMemberInit(MemberInitExpression node) =>
        Made(node, one => one.Update((NewExpression)base.VisitNew(one.NewExpression), Visit(one.Bindings, VisitMemberBinding)));

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported && SpansOfArrays.Without(node) is { } other)
            return Visit(other);
        Parts.Add(node.Method);
        var isShown = this.isShown;
        var isKept = HasPlace(node);
        isNextOnlyRead = isKept && Origins.IsQuery(node) && (node.Object is not null || node.Arguments.Count > 0) && node.Method.DeclaringType!.Assembly == typeof(IObservableQuery).Assembly;
        if (node.Method.IsSpecialName && node.Arguments.Count > 0 && node.Method.Name.StartsWith("get_", StringComparison.Ordinal) && node.Object is { } asked)
        {
            asksMethods = true;
            return VisitIndexed(node, asked, node.Method.Name[4..], isKept, node.Arguments, node.Update);
        }
        if (!isKept)
            return node.Update(node.Object is null ? null : Give(node.Object, Following.Everything).Rewritten, GiveEach(node.Arguments, Following.Everything));
        return node.Object is null
            ? KeptOfMethod(node, node.Arguments, isShown, all => node.Update(null, all))
            : KeptOfMethod(node, [node.Object, .. node.Arguments], isShown, all => node.Update(all[0], all[1..]));
    }

    protected override Expression VisitNew(NewExpression node) =>
        Made(node, base.VisitNew);

    protected override Expression VisitNewArray(NewArrayExpression node) =>
        Made(node, base.VisitNewArray);

    protected override Expression VisitParameter(ParameterExpression node)
    {
        isOfElement |= IsOfElement(node);
        needsElement |= arguments is null || !arguments.TryGetValue(node, out var known) || known.NeedsElement;
        return base.VisitParameter(node);
    }

    protected override Expression VisitUnary(UnaryExpression node)
    {
        if (node.NodeType is ExpressionType.Quote)
        {
            var found = ParameterFinder.Find(node);
            if (found.Count == 0)
                return Visit(Expression.Constant(node.Operand, node.Type));
            foreach (var one in found)
                NoteSources(one);
            isShareable = false;
            isOfElement |= found.Any(IsOfElement);
            needsElement = true;
            return node;
        }
        if (node.Method is null)
        {
            isNextOnlyRead = !isShown && WithoutConversions(node) != node;
            return base.VisitUnary(node);
        }
        Parts.Add(node.Method);
        if (HasPlace(node))
            return KeptOfMethod(node, [node.Operand], isShown, all => node.Update(all[0]));
        return node.Update(Give(node.Operand, Following.Everything).Rewritten);
    }

    /// <summary>
    /// An expression as the lambda now reads it
    /// </summary>
    /// <param name="Given">The expression</param>
    /// <param name="Rewritten">What stands in its place</param>
    /// <param name="IsOfElement">Whether what it yields depends on the element, and not only on what was captured</param>
    readonly record struct Read(Expression Given, Expression Rewritten, bool IsOfElement)
    {
        /// <summary>
        /// Whether the lambda makes something there for what it is given to, which is made anew with that
        /// </summary>
        internal bool HasMade { get; init; }

        /// <summary>
        /// Whether it, or something it holds, may be disposed of by a query
        /// </summary>
        internal bool MayEnd { get; init; }

        /// <summary>
        /// The variable in its place, if it is given to something which is kept
        /// </summary>
        internal ParameterExpression? Place { get; init; }
    }

    /// <summary>
    /// Where something goes which is read
    /// </summary>
    /// <param name="Following">What is looked into of it</param>
    /// <param name="Notes">Takes how often what is looked into has changed, where it is evaluated for something which is kept, unless only a number or a text goes on</param>
    /// <param name="IsHandedOn">Whether it is given to a method within what is given to something which is kept</param>
    /// <param name="IsForKept">Whether it is on its way to something which is kept, and to no method before that, so that what the lambda makes there is kept as well</param>
    readonly record struct Way(Following Following, Notes? Notes, bool IsHandedOn, bool IsForKept);

    /// <summary>
    /// The number of the last change of what is in an object, when the lambda got to it
    /// </summary>
    /// <param name="Variable">Holds that, or zero if it didn't get there</param>
    /// <param name="Step">Where the object is counted</param>
    /// <param name="IsOfOrigin">Whether nobody can announce that the object is another, and no method stands between it and what is given it</param>
    sealed record Note(ParameterExpression Variable, Found Step, bool IsOfOrigin);

    /// <summary>
    /// What was noted for one object, and the variables which are to be declared around that
    /// </summary>
    sealed class Notes
    {
        /// <summary>
        /// Whether all counts that is looked into, since a method gets it
        /// </summary>
        internal bool CountsAll;

        /// <summary>
        /// Whether a query is made from it, which changes nothing it is given
        /// </summary>
        internal bool IsOfQuery;

        /// <summary>
        /// The steps at which the lambda makes something for it which is kept as well
        /// </summary>
        internal List<int> Made { get; } = [];

        internal List<Note> Of { get; } = [];
        internal List<ParameterExpression> Variables { get; } = [];
    }

    /// <summary>
    /// Something the lambda makes
    /// </summary>
    /// <param name="Own">Its step for one element, or less than none if there is none</param>
    /// <param name="Shared">Its step for all of them, or less than none if there is none</param>
    readonly record struct Source(int Own, int Shared);

    sealed class Found(Expression target)
    {
        /// <summary>
        /// Whether something is made from it which is to be made again when what is in it changes
        /// </summary>
        internal bool CountsContents;

        /// <summary>
        /// The steps at which the lambda makes something which may be in what this is made from
        /// </summary>
        internal int[] From = [];

        /// <summary>
        /// How many things it is made from, or less than none if the lambda only gets to it
        /// </summary>
        internal int Inputs = -1;

        /// <summary>
        /// Whether the lambda asks when what is in it changed last
        /// </summary>
        internal bool IsNoted;

        /// <summary>
        /// Whether what is made may have to be disposed of
        /// </summary>
        internal bool IsToBeDisposedOf;

        /// <summary>
        /// The steps at which the lambda makes something for what is made here
        /// </summary>
        internal int[] Made = [];

        internal readonly HashSet<string> Names = [];

        /// <summary>
        /// The step whose object announces the names, if this counts how often it does
        /// </summary>
        internal int Of = -1;

        internal bool ReadsContents;

        internal readonly Expression Target = target;
    }
}
