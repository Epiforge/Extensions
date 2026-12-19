namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// The plays of <see cref="InterruptedPlays"/> against a copy of the library rewritten so that an interrupt can be had before each call by which it could wait, and as it waits at each lock of its own as if another thread held that, one at every such point a play reaches, the first time the copy does anything and once it has done everything before
/// </summary>
[TestClass]
public class InterruptsAtEveryWait
{
    const string pointsName = "InterruptPoints";
    static readonly string[] rewritten = ["Epiforge.Extensions.Collections", "Epiforge.Extensions.Components", "Epiforge.Extensions.Expressions"];
    static readonly Lazy<Dictionary<string, byte[]>> images = new(Rewrite);

    /// <summary>
    /// The types of the runtime any of whose members could wait, as each takes a lock, or runs code which does
    /// </summary>
    static readonly HashSet<string> waiting =
    [
        "System.Buffers.ArrayPool`1",
        "System.Collections.Concurrent.ConcurrentDictionary`2",
        "System.Collections.Concurrent.ConcurrentQueue`1",
        "System.Lazy`1",
        "System.Linq.Expressions.Expression`1",
        "System.Linq.Expressions.LambdaExpression",
        "System.Reflection.MethodBase",
        "System.Reflection.MethodInfo",
        "System.Runtime.CompilerServices.ConditionalWeakTable`2",
        "System.Threading.Lock",
        "System.Threading.Monitor",
        "System.Type"
    ];

    /// <summary>
    /// Those of their members which wait for nothing
    /// </summary>
    static readonly HashSet<string> harmless =
    [
        "Equals",
        "Exit",
        "ExitLock",
        "GetHashCode",
        "GetTypeFromHandle",
        "PulseAll",
        "TryGetValue",
        "get_IsHeldByCurrentThread",
        "op_Equality",
        "op_Inequality"
    ];

    static bool CouldWait(Mono.Cecil.MethodReference called)
    {
        var type = called.DeclaringType.GetElementType().FullName;
        return waiting.Contains(type) && !harmless.Contains(called.Name) && !(called.Name == "TryEnter" && called.Parameters.All(parameter => parameter.ParameterType.FullName is "System.Object" or "System.Boolean&")) && !(called.Name.StartsWith("get_", StringComparison.Ordinal) && type != "System.Lazy`1") && !called.Name.StartsWith("Is", StringComparison.Ordinal);
    }

    /// <summary>
    /// Rewrites the library, giving each assembly an identifier of its own, since what collects code coverage takes one bearing the identifier of another it has instrumented for that other, whose instrumented methods are no valid program in it
    /// </summary>
    static Dictionary<string, byte[]> Rewrite()
    {
        var folder = Path.GetDirectoryName(typeof(InterruptsAtEveryWait).Assembly.Location)!;
        var resolver = new Mono.Cecil.DefaultAssemblyResolver();
        resolver.AddSearchDirectory(folder);
        resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location)!);
        var images = new Dictionary<string, byte[]>();
        foreach (var name in rewritten)
        {
            using var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(Path.Combine(folder, $"{name}.dll"), new Mono.Cecil.ReaderParameters { AssemblyResolver = resolver });
            var module = assembly.MainModule;
            var methods = module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody).ToList();
            var points = new Mono.Cecil.TypeDefinition(string.Empty, pointsName, Mono.Cecil.TypeAttributes.Abstract | Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Sealed, module.TypeSystem.Object);
            var reached = new Mono.Cecil.FieldDefinition("Reached", Mono.Cecil.FieldAttributes.Public | Mono.Cecil.FieldAttributes.Static, module.ImportReference(typeof(Func<string, bool>)));
            points.Fields.Add(reached);
            var reach = new Mono.Cecil.MethodDefinition("Reach", Mono.Cecil.MethodAttributes.Public | Mono.Cecil.MethodAttributes.Static, module.TypeSystem.Boolean);
            reach.Parameters.Add(new(module.TypeSystem.String));
            var il = reach.Body.GetILProcessor();
            var nothing = il.Create(Mono.Cecil.Cil.OpCodes.Pop);
            il.Emit(Mono.Cecil.Cil.OpCodes.Ldsfld, reached);
            il.Emit(Mono.Cecil.Cil.OpCodes.Dup);
            il.Emit(Mono.Cecil.Cil.OpCodes.Brfalse, nothing);
            il.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0);
            il.Emit(Mono.Cecil.Cil.OpCodes.Callvirt, module.ImportReference(typeof(Func<string, bool>).GetMethod(nameof(Func<string, bool>.Invoke))));
            il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
            il.Append(nothing);
            il.Emit(Mono.Cecil.Cil.OpCodes.Ldc_I4_0);
            il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
            points.Methods.Add(reach);
            module.Types.Add(points);
            foreach (var method in methods)
            {
                var waits = method.Body.Instructions.Where(instruction => instruction.OpCode.Code is Mono.Cecil.Cil.Code.Call or Mono.Cecil.Cil.Code.Callvirt && instruction.Operand is Mono.Cecil.MethodReference called && CouldWait(called)).ToList();
                if (waits.Count == 0)
                    continue;
                Mono.Cecil.Rocks.MethodBodyRocks.SimplifyMacros(method.Body);
                foreach (var wait in waits)
                {
                    var original = Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Nop);
                    original.OpCode = wait.OpCode;
                    original.Operand = wait.Operand;
                    var called = (Mono.Cecil.MethodReference)wait.Operand;
                    var calling = $"{called.DeclaringType.Name}.{called.Name}";
                    var first = wait.Previous is { OpCode.OpCodeType: Mono.Cecil.Cil.OpCodeType.Prefix } prefix ? prefix : wait;
                    if (!ReferenceEquals(first, wait))
                    {
                        method.Body.GetILProcessor().InsertBefore(first, Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ldstr, calling));
                        method.Body.GetILProcessor().InsertBefore(first, Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Call, reach));
                        method.Body.GetILProcessor().InsertBefore(first, Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Pop));
                        continue;
                    }
                    wait.OpCode = Mono.Cecil.Cil.OpCodes.Ldstr;
                    wait.Operand = calling;
                    method.Body.GetILProcessor().InsertAfter(wait, original);
                    method.Body.GetILProcessor().InsertAfter(wait, Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Pop));
                    method.Body.GetILProcessor().InsertAfter(wait, Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Call, reach));
                }
                Mono.Cecil.Rocks.MethodBodyRocks.OptimizeMacros(method.Body);
            }
            foreach (var method in methods.Where(method => method.DeclaringType.Name == "ObservedLock" && method.Name is "EnterHeld" or "EnterHeldPastInterrupts"))
            {
                var first = method.Body.Instructions[0];
                var contended = method.Body.GetILProcessor();
                foreach (var instruction in new[]
                {
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ldstr, InterruptedPlays.Contended),
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Call, reach),
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Brfalse, first),
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ldarg_0),
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ldarg_1),
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ldarg_2),
                    Mono.Cecil.Cil.Instruction.Create(method.Name is "EnterHeld" ? Mono.Cecil.Cil.OpCodes.Ldc_I4_0 : Mono.Cecil.Cil.OpCodes.Ldc_I4_1),
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Call, (Mono.Cecil.MethodReference)method.Body.Instructions.Single(instruction => instruction.Operand is Mono.Cecil.MethodReference { Name: "Wait" }).Operand),
                    Mono.Cecil.Cil.Instruction.Create(Mono.Cecil.Cil.OpCodes.Ret)
                })
                    contended.InsertBefore(first, instruction);
            }
            module.Mvid = Guid.NewGuid();
            using var image = new MemoryStream();
            assembly.Write(image);
            images.Add(name, image.ToArray());
        }
        images.Add(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!, File.ReadAllBytes(typeof(InterruptsAtEveryWait).Assembly.Location));
        return images;
    }

    /// <summary>
    /// A copy of the library and of the plays, in which nothing has been done yet
    /// </summary>
    sealed class Copy :
        System.Runtime.Loader.AssemblyLoadContext
    {
        public Copy() :
            base(isCollectible: true)
        {
            foreach (var image in images.Value.Values)
                LoadFromStream(new MemoryStream(image));
            var points = rewritten.Select(name => Named(name).GetType(pointsName)!.GetField("Reached")!).ToArray();
            play = (Func<string, bool, int, Action<Func<string, bool>?>, (bool, string?)>)Named(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!).GetType(typeof(InterruptedPlays).FullName!)!.GetMethod(nameof(InterruptedPlays.Play))!.CreateDelegate(typeof(Func<string, bool, int, Action<Func<string, bool>?>, (bool, string?)>));
            playDisposals = (Func<string, int, Action<Func<string, bool>?>, (bool, string?)>)Named(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!).GetType(typeof(InterruptedPlays).FullName!)!.GetMethod(nameof(InterruptedPlays.PlayDisposals))!.CreateDelegate(typeof(Func<string, int, Action<Func<string, bool>?>, (bool, string?)>));
            playDisposalBeforeAUse = (Func<string, string, int, Action<Func<string, bool>?>, (bool, string?)>)Named(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!).GetType(typeof(InterruptedPlays).FullName!)!.GetMethod(nameof(InterruptedPlays.PlayDisposalBeforeAUse))!.CreateDelegate(typeof(Func<string, string, int, Action<Func<string, bool>?>, (bool, string?)>));
            playHandedOffWork = (Func<string, int, Action<Func<string, bool>?>, (bool, string?)>)Named(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!).GetType(typeof(InterruptedPlays).FullName!)!.GetMethod(nameof(InterruptedPlays.PlayHandedOffWork))!.CreateDelegate(typeof(Func<string, int, Action<Func<string, bool>?>, (bool, string?)>));
            playRootChangedAsAnotherReads = (Func<string, int, int, Action<Func<string, bool>?>, (int, string?)>)Named(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!).GetType(typeof(InterruptedPlays).FullName!)!.GetMethod(nameof(InterruptedPlays.PlayRootChangedAsAnotherReads))!.CreateDelegate(typeof(Func<string, int, int, Action<Func<string, bool>?>, (int, string?)>));
            setReached = reached =>
            {
                foreach (var point in points)
                    point.SetValue(null, reached);
            };
        }

        readonly Func<string, bool, int, Action<Func<string, bool>?>, (bool, string?)> play;
        readonly Func<string, int, Action<Func<string, bool>?>, (bool, string?)> playDisposals;
        readonly Func<string, string, int, Action<Func<string, bool>?>, (bool, string?)> playDisposalBeforeAUse;
        readonly Func<string, int, int, Action<Func<string, bool>?>, (int, string?)> playRootChangedAsAnotherReads;
        readonly Func<string, int, Action<Func<string, bool>?>, (bool, string?)> playHandedOffWork;
        readonly Action<Func<string, bool>?> setReached;

        /// <summary>
        /// Has the copy's plays act on threads of the pool, and the copy's library tell the specified action of each interrupt owed on such a thread outside every call of the consumer's it marks
        /// </summary>
        public void ActOnThePool(Action<string> unscoped)
        {
            Named(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!).GetType(typeof(InterruptedPlays).FullName!)!.GetField(nameof(InterruptedPlays.ActsOnThePool))!.SetValue(null, true);
            Named(typeof(ExpressionObserverOptions).Assembly.GetName().Name!).GetType("Epiforge.Extensions.Expressions.Observable.OwedInterruptSeams")!.GetField("Unscoped", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, unscoped);
        }

        public (bool Interrupted, string? Wrong) PlayNamed(string method, string kind, int point) =>
            ((Func<string, int, Action<Func<string, bool>?>, (bool, string?)>)Named(typeof(InterruptsAtEveryWait).Assembly.GetName().Name!).GetType(typeof(InterruptedPlays).FullName!)!.GetMethod(method)!.CreateDelegate(typeof(Func<string, int, Action<Func<string, bool>?>, (bool, string?)>)))(kind, point, setReached);

        protected override Assembly? Load(AssemblyName assemblyName) =>
            Assemblies.FirstOrDefault(assembly => assembly.GetName().Name == assemblyName.Name);

        Assembly Named(string name) =>
            Assemblies.Single(assembly => assembly.GetName().Name == name);

        public (bool Interrupted, string? Wrong) Play(string name, bool observesElementsDirectly, int point) =>
            play(name, observesElementsDirectly, point, setReached);

        public (bool Interrupted, string? Wrong) PlayDisposals(string path, int point) =>
            playDisposals(path, point, setReached);

        public (bool Interrupted, string? Wrong) PlayDisposalBeforeAUse(string path, string use, int point) =>
            playDisposalBeforeAUse(path, use, point, setReached);

        public (int Interrupts, string? Wrong) PlayRootChangedAsAnotherReads(string reading, int seed, int perMille) =>
            playRootChangedAsAnotherReads(reading, seed, perMille, setReached);

        public (bool Interrupted, string? Wrong) PlayHandedOffWork(string handOff, int point) =>
            playHandedOffWork(handOff, point, setReached);
    }

    static IEnumerable<object[]> Plays =>
        from name in InterruptedPlays.Names
        from observesElementsDirectly in new[] { true, false }
        select new object[] { name, observesElementsDirectly };

    /// <summary>
    /// Gathers what was wrong at each point, each thing once with the first point it was seen at
    /// </summary>
    static void AssertRight(Func<int, (bool Interrupted, string? Wrong)> play)
    {
        var wrong = new List<string>();
        var point = 1;
        for (; ; ++point)
        {
            var (interrupted, found) = play(point);
            if (found is not null)
                wrong.Add($"{point}: {found}");
            if (!interrupted)
                break;
            Assert.IsTrue(point < 100000, "the points never ended");
        }
        Assert.AreEqual(0, wrong.Count, $"wrong at {wrong.Count} of {point - 1} points: {string.Join(Environment.NewLine, wrong.Take(40))}");
    }

    /// <summary>
    /// Once the copy has done everything before; every query is right after the source's next change. Until then, one kept by a synchronization callback shows either all it did before the change or all its source holds, and so does every query over a source whose change the query reading it was kept from taking
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Plays))]
    public void AnInterruptAtEveryPointTheLibraryCouldWaitLeavesEveryQueryRight(string name, bool observesElementsDirectly)
    {
        var copy = new Copy();
        for (var i = 0; i < 2; ++i)
        {
            var (_, wrong) = copy.Play(name, observesElementsDirectly, int.MaxValue);
            Assert.IsNull(wrong, $"with no interrupt: {wrong}");
        }
        AssertRight(point => copy.Play(name, observesElementsDirectly, point));
        copy.Unload();
    }

    static IEnumerable<object[]> Paths =>
        InterruptedPlays.Paths.Select(path => new object[] { path });

    /// <summary>
    /// A query of every kind disposed of by a thread interrupted at each point in turn, each thing a disposal is to let go of being let go of once, by then or when the observer is next used
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Paths))]
    public void AnInterruptAtEveryPointADisposalCouldWaitLeavesNothingHeld(string path)
    {
        var copy = new Copy();
        for (var i = 0; i < 2; ++i)
        {
            var (_, wrong) = copy.PlayDisposals(path, int.MaxValue);
            Assert.IsNull(wrong, $"with no interrupt: {wrong}");
        }
        AssertRight(point => copy.PlayDisposals(path, point));
        copy.Unload();
    }

    static IEnumerable<object[]> PathsAndUses =>
        from path in InterruptedPlays.Paths
        from use in InterruptedPlays.Uses
        select new object[] { path, use };

    /// <summary>
    /// A query and a projection of it disposed of by a thread interrupted at each point in turn, each thing the disposal is to let go of being let go of once the observer is next used in any way, not only as a query or an observation is read
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(PathsAndUses))]
    public void AnInterruptAtEveryPointADisposalCouldWaitLeavesNothingHeldPastAnyUse(string path, string use)
    {
        var copy = new Copy();
        for (var i = 0; i < 2; ++i)
        {
            var (_, wrong) = copy.PlayDisposalBeforeAUse(path, use, int.MaxValue);
            Assert.IsNull(wrong, $"with no interrupt: {wrong}");
        }
        AssertRight(point => copy.PlayDisposalBeforeAUse(path, use, point));
        copy.Unload();
    }

    static IEnumerable<object[]> HandOffs =>
        InterruptedPlays.HandOffs.Select(handOff => new object[] { handOff });

    /// <summary>
    /// A query which hands work of the library's own to a thread it does not own, whose thread is interrupted at each point in turn as it does that work, which leaves no interrupt set on a thread of the pool for the pool's own waits to meet, reporting it once instead, a context's own thread seeing the interrupt once at its next wait with nothing reported, a context pumped on a thread of the pool it holds taken for the pool, nothing escaping what was handed to a context, no interrupt on the thread which changed the source, and the query a copy of its source
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(HandOffs))]
    public void AnInterruptAtEveryPointWorkHandedToAnotherThreadCouldWaitLeavesThatThreadAsItsOwnerWouldHaveIt(string handOff)
    {
        var copy = new Copy();
        for (var i = 0; i < 2; ++i)
        {
            var (_, wrong) = copy.PlayHandedOffWork(handOff, int.MaxValue);
            Assert.IsNull(wrong, $"with no interrupt: {wrong}");
        }
        AssertRight(point => copy.PlayHandedOffWork(handOff, point));
        copy.Unload();
    }

    static IEnumerable<object[]> Readings =>
        InterruptedPlays.Readings.Select(reading => new object[] { reading });

    /// <summary>
    /// A root query whose source is changed by threads interrupted at random, as another thread reads or changes as specified, 600 times, a copy of its source each time once the source has changed once more with no interrupt; owed work never reads a source on a thread which may not read it then
    /// </summary>
    /// <remarks>
    /// Where owed work read a source on any thread, two writers sharing a lock were wrong in one play of some thousands, so that reading passing once says little; with nothing else, no play ever was, which makes that one a control
    /// </remarks>
    [TestMethod]
    [DynamicData(nameof(Readings))]
    public void ARootChangedByInterruptedThreadsIsACopyOfItsSourceAfterItsNextChange(string reading)
    {
        var copy = new Copy();
        var wrong = new List<string>();
        var interrupts = 0;
        for (var seed = 0; seed < 600; ++seed)
        {
            var (had, found) = copy.PlayRootChangedAsAnotherReads(reading, seed, new[] { 5, 20, 60 }[seed % 3]);
            interrupts += had;
            if (found is not null)
                wrong.Add($"seed {seed}: {found}");
        }
        copy.Unload();
        Assert.AreNotEqual(0, interrupts, "nothing was interrupted, so this row does not try what it is for");
        Assert.AreEqual(0, wrong.Count, $"wrong in {wrong.Count} of 600 plays: {string.Join(Environment.NewLine, wrong.Take(10))}");
    }

    /// <summary>
    /// As a copy does everything for the first time, when what is kept for good is made, each point in a copy of its own, which takes seconds to do everything, so that only one point in so many is played
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnInterruptTheFirstTimeTheLibraryDoesAnythingLeavesEveryQueryRight(bool observesElementsDirectly)
    {
        const int apart = 41;
        AssertRight(index =>
        {
            var copy = new Copy();
            var played = copy.Play("building", observesElementsDirectly, 1 + (index - 1) * apart);
            copy.Unload();
            return played;
        });
    }

    static IEnumerable<object[]> ConsumersCallbacks =>
        InterruptedPlays.ConsumersCallbacks.Select(kind => new object[] { kind });

    /// <summary>
    /// A query kept by a consumer's synchronization callback, which runs what the query hands it on a thread of the pool, interrupted at each point in turn as that thread does the work, which escapes into nothing of the consumer's, leaves no interrupt set on the pool's thread, reports it once, reaches no other thread, and leaves the query a copy of its source
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ConsumersCallbacks))]
    public void AnInterruptAtEveryPointWorkHandedToAConsumersCallbackCouldWaitStaysInTheWork(string kind)
    {
        var copy = new Copy();
        for (var i = 0; i < 2; ++i)
        {
            var (_, wrong) = copy.PlayNamed(nameof(InterruptedPlays.PlayConsumersCallback), kind, int.MaxValue);
            Assert.IsNull(wrong, $"with no interrupt: {wrong}");
        }
        AssertRight(point => copy.PlayNamed(nameof(InterruptedPlays.PlayConsumersCallback), kind, point));
        copy.Unload();
    }

    /// <summary>
    /// A query kept by sending to a context which pumps inside a call into the library and gives a sender back what what it sent threw, its thread interrupted at each point in turn as it does the send's work there, which the context's thread meets once, reaching neither the sender nor what it sent
    /// </summary>
    [TestMethod]
    public void AnInterruptAtEveryPointASendRunInsideACallCouldWaitStaysWithItsThread()
    {
        var copy = new Copy();
        for (var i = 0; i < 2; ++i)
        {
            var (_, wrong) = copy.PlayNamed(nameof(InterruptedPlays.PlayContextPumpingInsideACall), "", int.MaxValue);
            Assert.IsNull(wrong, $"with no interrupt: {wrong}");
        }
        AssertRight(point => copy.PlayNamed(nameof(InterruptedPlays.PlayContextPumpingInsideACall), "", point));
        copy.Unload();
    }

    /// <summary>
    /// Work handed to the pool which an interrupt cuts short at every attempt is given up at the count its report gives, reported once, and ends nothing through the thread pool, even where the handler of what is reported on the pool's thread meets an interrupt there
    /// </summary>
    [TestMethod]
    [DataRow("the handler is quiet")]
    [DataRow("the handler meets an interrupt")]
    public void WorkGivenUpIsReportedOnceAndAnInterruptInTheReportsHandlerEndsNothing(string kind)
    {
        var copy = new Copy();
        var (_, wrong) = copy.PlayNamed(nameof(InterruptedPlays.PlayGivenUpThenReported), kind, 0);
        copy.Unload();
        Assert.IsNull(wrong, wrong);
    }

    /// <summary>
    /// Every play acted out as work of the consumer's on a thread of the pool, interrupted at each point in turn, owes the pool's thread no interrupt outside a call of the consumer's the library marks, so that every way into the library is one such a call marks and the interrupt is given back by it rather than set again on the pool's thread or kept from it
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Plays))]
    public void AnInterruptAtEveryPointOnAThreadOfThePoolIsOwedOnlyInsideACallTheLibraryMarks(string name, bool observesElementsDirectly)
    {
        var copy = new Copy();
        var unscoped = new ConcurrentDictionary<string, int>();
        copy.ActOnThePool(stack =>
        {
            var frames = stack.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("at Epiforge.Extensions.Expressions.Observable", StringComparison.Ordinal) && !line.Contains("OwedInterrupts", StringComparison.Ordinal) && !line.Contains("LockWaits", StringComparison.Ordinal)).Select(line => line.Split('(')[0]).ToArray();
            unscoped.AddOrUpdate($"{string.Join(" < ", frames.Take(2))} ... {string.Join(" < ", frames.TakeLast(3))}", 1, (_, count) => count + 1);
        });
        for (var point = 1; ; ++point)
        {
            var (interrupted, _) = copy.Play(name, observesElementsDirectly, point);
            if (!interrupted)
                break;
            Assert.IsTrue(point < 100000, "the points never ended");
        }
        copy.Unload();
        Assert.AreEqual(0, unscoped.Count, string.Join(Environment.NewLine, unscoped.Select(entry => $"{entry.Value}: {entry.Key}")));
    }
}
