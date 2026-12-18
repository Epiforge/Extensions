namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Every operator, observing its elements itself or observing each element, answers a change its source announces with no index, an addition, a removal, a replacement or a move, with a copy of the source and one Reset, and throws nothing
/// </summary>
[TestClass]
public class QueryOracleIndexlessChanges
{
    static OraclePlan IndexlessChange(OracleOperator @operator, NotifyCollectionChangedAction kind)
    {
        var action = kind switch
        {
            NotifyCollectionChangedAction.Add => new OracleAction(OracleActionKind.Insert, 1, 3),
            NotifyCollectionChangedAction.Remove => new OracleAction(OracleActionKind.Remove, 1),
            NotifyCollectionChangedAction.Replace => new OracleAction(OracleActionKind.Replace, 1, 3),
            _ => new OracleAction(OracleActionKind.Move, 0, 2)
        };
        return new(0, @operator, OracleShape.Plain, @operator == OracleOperator.Select ? OracleResult.Plain : OracleResult.Element, false, 4, 4, [0, 1, 2], [action])
        {
            Lambda = scene => @operator switch
            {
                OracleOperator.Where => (Expression<Func<OracleItem, bool>>)(x => x.Rank >= 0),
                OracleOperator.Select => (Expression<Func<OracleItem, int>>)(x => x.Rank),
                _ => (Expression<Func<OracleItem, IComparable>>)(x => x.Rank)
            },
            Setup = QueryOracleRegister.Ranked,
            Indexless = kind is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove,
            IndexlessReplacements = kind == NotifyCollectionChangedAction.Replace,
            IndexlessMoves = kind == NotifyCollectionChangedAction.Move
        };
    }

    [TestMethod]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Add, true)]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Add, false)]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Remove, true)]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Remove, false)]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Replace, true)]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Replace, false)]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Move, true)]
    [DataRow(OracleOperator.Where, NotifyCollectionChangedAction.Move, false)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Add, true)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Add, false)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Remove, true)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Remove, false)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Replace, true)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Replace, false)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Move, true)]
    [DataRow(OracleOperator.Select, NotifyCollectionChangedAction.Move, false)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Add, true)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Add, false)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Remove, true)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Remove, false)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Replace, true)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Replace, false)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Move, true)]
    [DataRow(OracleOperator.OrderBy, NotifyCollectionChangedAction.Move, false)]
    public void AChangeWithNoIndexIsTakenAsAReset(OracleOperator @operator, NotifyCollectionChangedAction kind, bool observesElementsDirectly)
    {
        var verdict = OracleDriver.Play(IndexlessChange(@operator, kind), observesElementsDirectly);
        Assert.IsTrue(verdict.Failures.Count == 0 && verdict.Thrown.Count == 0, $"{verdict}; announced {verdict.Log}");
    }
}
