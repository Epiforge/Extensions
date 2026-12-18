namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Made = MadeValuesHeldByBusyQueries.Made;
using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;
using static MadeValuesHeldOutOfSight;

/// <summary>
/// Whatever a consumer can read of one observer through what that observer hands out makes every observer which has the consumer's code called a reader of its made values
/// </summary>
[TestClass]
public class MembersWhichReadMadeValues
{
    static readonly Assembly library = typeof(ExpressionObserver).Assembly;

    /// <summary>
    /// The members which yield nothing the observer made: those which announce, build, let go, refuse or say what a thing is
    /// </summary>
    static readonly string[] yieldingNothing =
    [
        "add_", "remove_", "set_",
        "Add", "Clear", "Dispose", "Insert", "Remove", "RemoveAt",
        "Observe",
        "get_Argument", "get_Argument1", "get_Argument2", "get_Argument3", "get_Arguments",
        "get_CachedObservableQueries", "get_CollectionObserver", "get_IsDisposed", "get_IsFixedSize", "get_IsReadOnly", "get_IsSynchronized", "get_Observer", "get_SyncRoot"
    ];

    /// <summary>
    /// The types only the query which made them holds, whose every read is the query's own
    /// </summary>
    static readonly string[] heldByTheirQuery = ["ComparingDeferringDirectObservableExpression`2", "ComparingDirectObservableExpression`2", "ComparingLinkingDirectObservableExpression`2", "ElementObservationView`2", "UnheardObservation`2"];

    public sealed class Holder(Part held) :
        INotifyPropertyChanged
    {
        Part held = held;

        public Part Held
        {
            get => held;
            set
            {
                held = value;
                PropertyChanged?.Invoke(this, new(nameof(Held)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    static CollectionObserver Observer(World world, string mode)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = mode == "direct", UseObservationAcceleration = mode != "graph" };
        options.AddConstructedTypeDisposal(typeof(Made), typeof(Part));
        var expressionObserver = new ExpressionObserver(options);
        expressionObserver.UnhandledException += (_, e) => Reported(world, e);
        var observer = new CollectionObserver(expressionObserver);
        observer.UnhandledException += (_, e) => Reported(world, e);
        return observer;
    }

    static object Values(CollectionObserver observer)
    {
        var engine = typeof(ExpressionObserver).GetField("Engine", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(observer.ExpressionObserver)!;
        return engine.GetType().GetField("Values", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(engine)!;
    }

    static readonly FieldInfo readersField = library.GetType("Epiforge.Extensions.Expressions.Observable.MadeValues")!.GetField("readers", BindingFlags.Instance | BindingFlags.NonPublic)!;

    static void ForgetReaders(object values) =>
        readersField.SetValue(values, Array.CreateInstance(readersField.FieldType.GetElementType()!, 0));

    static bool IsReadBy(object values, object reader) =>
        ((Array)readersField.GetValue(values)!).Cast<object>().Any(each =>
        {
            var arguments = new object?[] { null };
            return (bool)each.GetType().GetMethod("TryGetTarget")!.Invoke(each, arguments)! && ReferenceEquals(arguments[0], reader);
        });

    static bool YieldsNothing(MethodInfo member) =>
        yieldingNothing.Any(each => each is "add_" or "remove_" or "set_" or "Observe" ? member.Name.StartsWith(each, StringComparison.Ordinal) : member.Name == each);

    static object? ArgumentFor(Type type, object?[] known) =>
        type == typeof(object) ? known[^1] :
        known.FirstOrDefault(type.IsInstanceOfType) is { } given ? given :
        type == typeof(Array) ? new object[16] :
        type.IsArray ? Array.CreateInstance(type.GetElementType()!, 16) :
        type == typeof(int) ? 0 :
        type.IsValueType && !type.IsByRef ? Activator.CreateInstance(type) :
        null;

    static List<string> MembersNotMarking(object read, object values, object reader, params object?[] known)
    {
        var found = new List<string>();
        foreach (var each in read.GetType().GetInterfaces().Where(each => each.IsVisible))
            foreach (var member in each.GetMethods())
            {
                if (YieldsNothing(member))
                    continue;
                Assert.IsFalse(member.ContainsGenericParameters, $"{member} is to be called with a type it is given here");
                ForgetReaders(values);
                try
                {
                    member.Invoke(read, member.GetParameters().Select(parameter => ArgumentFor(parameter.ParameterType, known)).ToArray());
                }
                catch (TargetInvocationException)
                {
                }
                if (!IsReadBy(values, reader))
                    found.Add($"{each.Name}.{member.Name} of {read.GetType().Name}");
            }
        return found;
    }

    /// <summary>
    /// Every member of everything a consumer is handed, called by code of the consumer's an evaluation of another observer calls
    /// </summary>
    /// <remarks>
    /// Where a type or a member is added, it is found here: a type by there being nothing read of it, and a member by its marking nothing, unless it is listed as one which yields nothing the observer made
    /// </remarks>
    [TestMethod]
    public void EveryMemberOfEverythingHandedOut()
    {
        var world = new World();
        var parts = new ObservableRangeCollection<Part>([new(world, "a", 1), new(world, "b", 2)]);
        var probed = new HashSet<Type>();
        var found = new List<string>();
        foreach (var mode in new[] { "direct", "accelerated", "graph" })
        {
            var maker = Observer(world, mode);
            var made = maker.ObserveReadOnlyList(parts).ObserveSelect(part => new Made(part));
            var grouped = made.ObserveGroupBy(value => value.Size);
            var lookup = made.ObserveToLookup(value => value.Size);
            var dictionary = made.ObserveToDictionary(value => value.Size, value => value);
            var expressions = maker.ExpressionObserver;
            var other = new Part(world, "c", 3);
            Expression<Func<Made>> none = () => new Made(other);
            object[] handed =
            [
                made, grouped, grouped[0], lookup, lookup[1], dictionary, dictionary.ObserveConcurrently(), made.ObserveFirst(),
                expressions.Observe(none),
                expressions.Observe(part => new Made(part), other),
                expressions.Observe((first, second) => new Made(first), other, other),
                expressions.Observe((first, second, third) => new Made(first), other, other, other),
                expressions.Observe<Made>((LambdaExpression)none),
                expressions.Observe(part => part.Size > 0 ? new Made(part) : null, other),
                expressions.Observe(part => part.Size > 0 ? part.Size : other.Size, parts[0]),
                expressions.Observe(holder => holder.Held.Size, new Holder(other))
            ];
            var reader = Observer(world, mode);
            var isRead = false;
            Func<int> read = () =>
            {
                if (!isRead)
                    foreach (var each in handed)
                    {
                        probed.Add(each.GetType().IsGenericType ? each.GetType().GetGenericTypeDefinition() : each.GetType());
                        found.AddRange(MembersNotMarking(each, Values(maker), Values(reader), 1, made[0]));
                    }
                isRead = true;
                return 0;
            };
            using var evaluating = reader.ExpressionObserver.Observe(part => part.Size + Invoked(read), other);
            Assert.IsNull(evaluating.Evaluation.Fault, $"{evaluating.Evaluation.Fault}");
            Assert.IsTrue(isRead);
        }
        Assert.AreEqual(0, found.Count, string.Join(Environment.NewLine, found));
        var query = library.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuery")!;
        var handedOut = library.GetTypes().Where(type => !type.IsAbstract && type.IsClass && type.GetInterfaces().Any(each => each == typeof(IObservableQuery) || each == typeof(IObservableExpression)) && (!type.IsSubclassOf(query) || type.Name.StartsWith("ObservableGrouping", StringComparison.Ordinal)));
        Assert.AreEqual("", string.Join(Environment.NewLine, handedOut.Where(type => !probed.Contains(type)).Select(type => type.Name).Except(heldByTheirQuery).OrderBy(name => name, StringComparer.Ordinal)), "nothing was read of them");
    }

    public static int Invoked(Func<int> read) =>
        read();

    /// <summary>
    /// What one observer makes, for another to read
    /// </summary>
    sealed class Makes :
        IDisposable
    {
        internal Makes(CollectionObserver maker, World world)
        {
            Parts = [new(world, "a", 1), new(world, "b", 2), new(world, "c", 3)];
            Made = maker.ObserveReadOnlyList(Parts).ObserveSelect(part => new Made(part));
            Dictionary = Made.ObserveToDictionary(value => value.Size, value => value);
            First = Made.ObserveFirstOrDefault();
            Grouped = Made.ObserveGroupBy(value => value.Size % 2);
            Lookup = Made.ObserveToLookup(value => value.Size % 2);
            Observation = maker.ExpressionObserver.Observe(part => new Made(part), Parts[0]);
        }

        internal readonly IObservableDictionaryQuery<int, Made> Dictionary;
        internal readonly IObservableScalarQuery<Made?> First;
        internal readonly IObservableCollectionQuery<IObservableGrouping<int, Made>> Grouped;
        internal readonly IObservableLookupQuery<int, Made> Lookup;
        internal readonly IObservableCollectionQuery<Made> Made;
        internal readonly IObservableExpression<Part, Made> Observation;
        internal readonly ObservableRangeCollection<Part> Parts;

        public void Dispose()
        {
            foreach (var each in new IDisposable[] { Observation, Lookup, Grouped, First, Dictionary, Made })
                each.Dispose();
        }
    }

    static readonly Dictionary<string, Func<CollectionObserver, Makes, Part, IDisposable>> ways = new()
    {
        ["a list"] = (reader, makes, own) => reader.ObserveReadOnlyList(makes.Made),
        ["a generic list"] = (reader, makes, own) => reader.ObserveList((IList<Made>)makes.Made),
        ["a list of objects"] = (reader, makes, own) => reader.ObserveList((IList)makes.Made),
        ["an enumerable"] = (reader, makes, own) => reader.ObserveEnumerable<Made>(makes.Made),
        ["an enumerable of objects"] = (reader, makes, own) => reader.ObserveEnumerable((IEnumerable)makes.Made),
        ["a grouping"] = (reader, makes, own) => reader.ObserveReadOnlyList(makes.Grouped[0]),
        ["groupings"] = (reader, makes, own) => reader.ObserveReadOnlyList(makes.Grouped).ObserveSelectMany(grouping => grouping),
        ["a dictionary"] = (reader, makes, own) => reader.ObserveReadOnlyDictionary(makes.Dictionary),
        ["a lookup's grouping"] = (reader, makes, own) => reader.ObserveEnumerable<Made>(makes.Lookup[1]),
        ["a concatenation's second"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Made>()).ObserveConcat(makes.Made),
        ["many of one"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveSelectMany(_ => makes.Made),
        ["a filter's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveWhere(part => makes.First.Evaluation.Result != null && part.Size > 0),
        ["a projection's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveSelect(_ => makes.Observation.Evaluation.Result),
        ["an order's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveOrderBy(part => part.Size + makes.Made.Count),
        ["a grouping's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveGroupBy(part => makes.First.Evaluation.Result),
        ["a dictionary's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveToDictionary(part => part, _ => makes.First.Evaluation.Result),
        ["a sum's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveSum(part => part.Size + makes.Made.Count),
        ["an extreme's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveMax(part => part.Size + makes.Made.Count),
        ["a key's lambda"] = (reader, makes, own) => reader.ObserveReadOnlyDictionary(new ObservableDictionary<int, Part> { [1] = own }).ObserveWhere((key, part) => makes.Dictionary.ContainsKey(key)),
        ["an aggregate"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveAggregate(() => 0, (sum, part) => sum + makes.Made.Count, sum => sum),
        ["a transform"] = (reader, makes, own) => reader.ObserveReadOnlyList(new ObservableRangeCollection<Part>([own])).ObserveCount().ObserveTransform(count => count + makes.Made.Count),
        ["an observation"] = (reader, makes, own) => reader.ExpressionObserver.Observe(part => part.Size > 0 ? makes.Observation.Evaluation.Result : null, own),
        ["an observation of none"] = (reader, makes, own) => reader.ExpressionObserver.Observe(() => makes.Made.Count)
    };

    static readonly (string Name, Action<Makes, Part> Change)[] changes =
    [
        ("make again", (makes, _) => makes.Parts[0].Size = 6),
        ("add", (makes, _) => makes.Parts.Add(makes.Parts[1])),
        ("remove", (makes, _) => makes.Parts.RemoveAt(0)),
        ("reset", (makes, _) => makes.Parts.Reset([.. makes.Parts])),
        ("change its own", (_, own) => own.Size = 4),
        ("clear", (makes, _) => makes.Parts.Clear())
    ];

    static IEnumerable<object[]> Ways =>
        from mode in new[] { "direct", "accelerated", "graph" } from way in ways.Keys from isWithinAnother in new[] { false, true } select new object[] { mode, way, isWithinAnother };

    /// <summary>
    /// The library reads what another observer holds only on a thread the observer it reads for counts, and is that one's reader from the first
    /// </summary>
    /// <remarks>
    /// A thread no observer counts marks no reader, which nothing else shows, so that each read is asked whether it was one of the library's and not only the consumer's; one counted by a third observer alone, whose handler has the other built, marks only the third
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void EveryWayOneObserverReadsAnother(string mode, string way, bool isWithinAnother)
    {
        var world = new World();
        var maker = Observer(world, mode);
        var reader = Observer(world, mode);
        var third = Observer(world, mode);
        var own = new Part(world, "own", 2);
        using var makes = new Makes(maker, world);
        var uncounted = new HashSet<string>();
        var seam = library.GetType("Epiforge.Extensions.Expressions.Observable.MadeValuesSeams")!.GetField("Read", BindingFlags.Static | BindingFlags.NonPublic)!;
        var thread = Environment.CurrentManagedThreadId;
        var doing = "build";
        seam.SetValue(null, (Action<bool>)(isCounted =>
        {
            if (isCounted || Environment.CurrentManagedThreadId != thread)
                return;
            var callers = new System.Diagnostics.StackTrace().GetFrames().Select(frame => frame.GetMethod()!).TakeWhile(method => method.Name != nameof(EveryWayOneObserverReadsAnother)).SkipWhile(method => method.DeclaringType != typeof(MembersWhichReadMadeValues) && !IsAMemberRead(method));
            if (callers.SkipWhile(IsAMemberRead).FirstOrDefault(method => method.DeclaringType?.Assembly == library) is { } caller)
                uncounted.Add($"{doing}: {caller.DeclaringType!.Name}.{caller.Name}");
        }));
        try
        {
            IDisposable? built = null;
            if (isWithinAnother)
            {
                Func<int> build = () =>
                {
                    built ??= ways[way](reader, makes, own);
                    return 0;
                };
                using var evaluating = third.ExpressionObserver.Observe(part => part.Size + Invoked(build), own);
            }
            else
                built = ways[way](reader, makes, own);
            Assert.IsTrue(IsReadBy(Values(maker), Values(reader)), "the observer reading is not known to be");
            foreach (var (name, change) in changes)
            {
                doing = name;
                change(makes, own);
            }
            doing = "let go";
            built!.Dispose();
        }
        finally
        {
            seam.SetValue(null, null);
        }
        Assert.AreEqual("", string.Join(Environment.NewLine, uncounted), "read on a thread no observer counted");
        makes.Dispose();
        world.AssertHeldTo();
    }

    /// <summary>
    /// Determines whether a method is of what is handed out, which a consumer's code and the library's alike read it through
    /// </summary>
    static bool IsAMemberRead(MethodBase method) =>
        method.DeclaringType is { } type && type.Assembly == library && (type.Name.StartsWith("Scoped", StringComparison.Ordinal) || type.Name.StartsWith("ObservableGrouping", StringComparison.Ordinal) || type.Name.Contains("DirectObservableExpression") && method.Name.EndsWith("get_Evaluation", StringComparison.Ordinal) || type.Name is "IObservableExpression`1");
}
