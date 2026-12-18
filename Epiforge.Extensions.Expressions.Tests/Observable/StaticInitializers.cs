namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// No static initializer of the library does anything which could wait, other than through what makes a value again past an interrupt, since the runtime keeps the failure of one for good, and the type with it
/// </summary>
[TestClass]
public class StaticInitializers
{
    static readonly Dictionary<short, System.Reflection.Emit.OpCode> operations = typeof(System.Reflection.Emit.OpCodes).GetFields().Select(field => (System.Reflection.Emit.OpCode)field.GetValue(null)!).ToDictionary(operation => operation.Value);

    /// <summary>
    /// What an initializer may call, as it waits for nothing
    /// </summary>
    static readonly HashSet<string> harmless =
    [
        "Array.Empty",
        "Enumerable.Range",
        "Enumerable.Select",
        "Enumerable.ToArray",
        "EqualityComparer`1.get_Default",
        "NotifyCollectionChangedEventArgs.get_NewItems",
        "Object.GetType",
        "OwedInterrupts.Once",
        "ReferenceEqualityComparer.get_Instance",
        "RuntimeHelpers.InitializeArray",
        "TimeSpan.FromMilliseconds",
        "Type.GetTypeFromHandle",
        "Type.IsAssignableFrom",
        "Type.get_IsValueType",
        "Type.op_Equality",
        "Type.op_Inequality"
    ];

    static IEnumerable<(bool Makes, MethodBase Called)> Calls(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } body)
            yield break;
        var typeArguments = method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
        for (var i = 0; i < body.Length;)
        {
            short value = body[i++];
            if (value == 0xFE)
                value = unchecked((short)(0xFE00 | body[i++]));
            var operation = operations[value];
            if (operation.OperandType is System.Reflection.Emit.OperandType.InlineMethod && operation != System.Reflection.Emit.OpCodes.Ldftn)
                yield return (operation == System.Reflection.Emit.OpCodes.Newobj, method.Module.ResolveMethod(BitConverter.ToInt32(body, i), typeArguments, null)!);
            i += operation.OperandType switch
            {
                System.Reflection.Emit.OperandType.InlineNone => 0,
                System.Reflection.Emit.OperandType.ShortInlineBrTarget or System.Reflection.Emit.OperandType.ShortInlineI or System.Reflection.Emit.OperandType.ShortInlineVar => 1,
                System.Reflection.Emit.OperandType.InlineVar => 2,
                System.Reflection.Emit.OperandType.InlineI8 or System.Reflection.Emit.OperandType.InlineR => 8,
                System.Reflection.Emit.OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(body, i),
                _ => 4
            };
        }
    }

    static void Follow(MethodBase method, string path, HashSet<MethodBase> followed, List<string> found)
    {
        if (!followed.Add(method))
            return;
        foreach (var (makes, called) in Calls(method))
        {
            var name = $"{called.DeclaringType?.Name}.{called.Name}";
            if (makes || called.IsConstructor)
            {
                if (called.DeclaringType?.Assembly == typeof(ExpressionObserverOptions).Assembly)
                    Follow(called, $"{path} > {name}", followed, found);
            }
            else if (!harmless.Contains(name))
                found.Add($"{path} calls {name}");
        }
    }

    [TestMethod]
    public void NoInitializerDoesWhatCouldWaitSaveByMakingItAgain()
    {
        var found = new List<string>();
        var initializers = typeof(ExpressionObserverOptions).Assembly.GetTypes().Select(type => type.TypeInitializer).OfType<ConstructorInfo>().ToList();
        Assert.IsTrue(initializers.Count > 100, $"only {initializers.Count} initializers were found");
        foreach (var initializer in initializers)
            Follow(initializer, initializer.DeclaringType!.FullName!, [], found);
        Assert.AreEqual(0, found.Count, string.Join(Environment.NewLine, found));
    }
}
