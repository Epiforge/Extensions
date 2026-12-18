namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An observation whose operands not always evaluated follow one link, the operand evaluated heeding a change and the other not, returns from each change, though letting go of what the operand not entered reaches through the link once had a change announced to it without end
/// </summary>
[TestClass]
public class LinksTwoOperandsFollow
{
    /// <summary>
    /// The oracle's seeds which first showed it, each a key whose arms both read through the same two links
    /// </summary>
    [TestMethod]
    [DataRow(869, false)]
    [DataRow(869, true)]
    [DataRow(1851, false)]
    [DataRow(1851, true)]
    public void EveryChangeReturns(int seed, bool observesElementsDirectly)
    {
        var plan = OracleGenerator.MakePlan(seed);
        var player = new Thread(() => OracleDriver.Play(plan, observesElementsDirectly)) { IsBackground = true };
        player.Start();
        Assert.IsTrue(player.Join(TimeSpan.FromSeconds(30)), $"seed {seed} did not return from a change within 30 seconds");
    }
}
