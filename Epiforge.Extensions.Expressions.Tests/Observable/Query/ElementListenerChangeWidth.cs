namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What an element listener's change carries from before an evaluation to after it, which keeps whether its unit is evaluated beside apart in the sign bit of the operands the evaluation entered, so that no operands given to it can read as beside apart, and no operand's bit is the sign bit
/// </summary>
[TestClass]
public class ElementListenerChangeWidth
{
    static readonly Type changeType = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListener`2+Change", true)!.MakeGenericType(typeof(object), typeof(int));
    static readonly Type listenerType = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListener`2", true)!.MakeGenericType(typeof(object), typeof(int));

    static object? Read(object change, string name) =>
        changeType.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic) is { } property ? property.GetValue(change) : changeType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(change);

    static void Write(object change, string name, object value)
    {
        if (changeType.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic) is { } property)
            property.SetValue(change, value);
        else
            changeType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(change, value);
    }

    [TestMethod]
    public void OperandsGivenToAChangeNeverReadAsBesideApartNorAsTheSignBit()
    {
        var change = Activator.CreateInstance(changeType)!;
        Write(change, "Reached", -1L);
        Assert.IsFalse((bool)Read(change, "BesideApart")!, "every operand given to a change read as its unit being evaluated beside apart");
        Assert.IsTrue((long)Read(change, "Reached")! >= 0, "a change kept the sign bit among the operands it was given");
        Write(change, "BesideApart", true);
        Write(change, "Reached", 5L);
        Assert.IsTrue((bool)Read(change, "BesideApart")!, "giving a change its operands forgot that its unit is evaluated beside apart");
        Assert.AreEqual(5L, (long)Read(change, "Reached")!);
        Write(change, "Reached", long.MinValue);
        Write(change, "BesideApart", false);
        Assert.AreEqual(0L, (long)Read(change, "Reached")!);
        Write(change, "Reached", 0x2AL);
        Write(change, "BesideApart", true);
        Assert.AreEqual(0x2AL, (long)Read(change, "Reached")!, "marking a change's unit as evaluated beside apart disturbed the operands it holds");
        Write(change, "BesideApart", false);
        Assert.AreEqual(0x2AL, (long)Read(change, "Reached")!, "unmarking a change's unit as evaluated beside apart disturbed the operands it holds");
        Assert.IsFalse((bool)Read(change, "BesideApart")!);
    }

    [TestMethod]
    public void AChangeIsThreeWordsWide()
    {
        var width = (int)typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(changeType).Invoke(null, null)!;
        Assert.AreEqual(3 * IntPtr.Size, width, "a change is wider than its two observations and the operands its evaluation entered, which every claimed change copies");
    }

    [TestMethod]
    public void NoOperandsBitIsTheSignBit()
    {
        var groupBit = listenerType.GetMethod("GroupBit", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(groupBit, "the listener gives no operand's bit by one method, so what reads an operand and what records entering it may not agree on it");
        for (var group = 0; group < 256; ++group)
        {
            var bit = (long)groupBit.Invoke(null, [group])!;
            Assert.IsTrue(bit > 0, $"operand {group} has the sign bit or none");
            if (group < 63)
                Assert.AreEqual(1L << group, bit, $"operand {group} does not have a bit of its own");
        }
    }
}
