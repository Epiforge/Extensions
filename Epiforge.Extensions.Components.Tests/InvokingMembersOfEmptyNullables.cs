namespace Epiforge.Extensions.Components.Tests;

/// <summary>
/// Invoking a member a nullable declares on a nullable holding no value, which is null once boxed, gives what the member gives in compiled code, whether or not the runtime can generate code, while a member of anything else still refuses null
/// </summary>
[TestClass]
public class InvokingMembersOfEmptyNullables
{
    enum Level
    {
        None,
        Some
    }

    readonly record struct Pair(int First, string? Second);

    static void Gives<T>(object? due, string name, params object?[] arguments)
        where T : struct
    {
        var method = typeof(T?).GetMethod(name, Array.ConvertAll(arguments, argument => name == nameof(Equals) ? typeof(object) : typeof(T)))!;
        Assert.AreEqual(typeof(T?), method.DeclaringType);
        Assert.AreEqual(due, method.FastInvoke(null, arguments), $"{typeof(T)} {name}");
        Assert.AreEqual(due, method.GetFastInvoker().Invoke(null, arguments), $"{typeof(T)} {name} through its invoker with an argument list");
        Assert.AreEqual(due, arguments.Length == 0 ? method.GetFastInvoker().Invoke(null) : method.GetFastInvoker().Invoke(null, arguments[0]), $"{typeof(T)} {name} through its invoker");
    }

    static void GivesWhatCompiledCodeGives<T>(T given)
        where T : struct
    {
        T? empty = null;
        Gives<T>(empty.HasValue, "get_HasValue");
        Gives<T>(empty.GetValueOrDefault(), nameof(Nullable<int>.GetValueOrDefault));
        Gives<T>(empty.GetValueOrDefault(given), nameof(Nullable<int>.GetValueOrDefault), given);
        Gives<T>(empty.ToString(), nameof(ToString));
        Gives<T>(empty.GetHashCode(), nameof(GetHashCode));
        Gives<T>(empty.Equals(null), nameof(Equals), [null]);
        Gives<T>(empty.Equals(given), nameof(Equals), given);
        var value = typeof(T?).GetProperty(nameof(Nullable<int>.Value))!.GetMethod!;
        Assert.ThrowsExactly<InvalidOperationException>(() => value.FastInvoke(null));
        Assert.ThrowsExactly<InvalidOperationException>(() => value.GetFastInvoker().Invoke(null));
        Assert.AreEqual(given, value.GetFastInvoker().Invoke(given));
        Assert.AreEqual(true, typeof(T?).GetProperty(nameof(Nullable<int>.HasValue))!.GetMethod!.GetFastInvoker().Invoke(given));
    }

    [TestMethod]
    public void AnEmptyNullableGivesWhatItGivesInCompiledCode()
    {
        GivesWhatCompiledCodeGives(3);
        GivesWhatCompiledCodeGives(2.50m);
        GivesWhatCompiledCodeGives(Level.Some);
        GivesWhatCompiledCodeGives(new DateTime(2020, 1, 1));
        GivesWhatCompiledCodeGives(new Pair(1, "one"));
    }

    [TestMethod]
    public void AnArgumentIsStillCastAsTheMemberTakesIt()
    {
        var method = typeof(Level?).GetMethod(nameof(Nullable<int>.GetValueOrDefault), [typeof(Level)])!;
        Assert.AreEqual(Level.Some, method.FastInvoke(null, 1));
        Assert.ThrowsExactly<InvalidCastException>(() => method.FastInvoke(null, "one"));
        Assert.ThrowsExactly<NullReferenceException>(() => method.FastInvoke(null, [null]));
    }

    [TestMethod]
    public void AMemberOfAnythingElseStillRefusesNull()
    {
        foreach (var type in new[] { typeof(object), typeof(int), typeof(Pair), typeof(string) })
        {
            var method = type.GetMethod(nameof(ToString), Type.EmptyTypes)!;
            Assert.ThrowsExactly<NullReferenceException>(() => method.FastInvoke(null), type.Name);
            Assert.ThrowsExactly<NullReferenceException>(() => method.GetFastInvoker().Invoke(null), type.Name);
        }
        Assert.ThrowsExactly<NullReferenceException>(() => typeof(string).GetMethod(nameof(string.Equals), [typeof(object)])!.FastInvoke(null, "one"));
    }
}
