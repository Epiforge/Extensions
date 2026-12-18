namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What an element listener's change carries from before an evaluation to after it, which is no wider than every claimed change can copy, and no operand's bit is the sign bit
/// </summary>
[TestClass]
public class ElementListenerChangeWidth
{
    static readonly Type changeType = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListener`2+Change", true)!.MakeGenericType(typeof(object), typeof(int));
    static readonly Type listenerType = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ElementListener`2", true)!.MakeGenericType(typeof(object), typeof(int));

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
