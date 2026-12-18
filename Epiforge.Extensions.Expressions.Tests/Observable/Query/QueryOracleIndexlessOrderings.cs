namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// An ordering over a source which announces a replacement with no index answers it as a filter and a projection do, with a copy of the source and a Reset (S2-QR)
/// </summary>
[TestClass]
public class QueryOracleIndexlessOrderings
{
    static OraclePlan ReplacementWithNoIndex(int at, int with) =>
        new(0, OracleOperator.OrderBy, OracleShape.Plain, OracleResult.Element, false, 4, 4, [0, 1, 2], [new OracleAction(OracleActionKind.Replace, at, with)])
        {
            Lambda = scene => (Expression<Func<OracleItem, IComparable>>)(x => x.Rank),
            Setup = QueryOracleRegister.Ranked,
            IndexlessReplacements = true
        };

    [TestMethod]
    [DataRow(0, 3)]
    [DataRow(1, 3)]
    [DataRow(2, 3)]
    [DataRow(1, 0)]
    public void AnOrderingTakesAReplacementWithNoIndexAsAReset(int at, int with)
    {
        var verdict = OracleDriver.Play(ReplacementWithNoIndex(at, with), true);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{verdict}; announced {verdict.Log}");
    }
}
