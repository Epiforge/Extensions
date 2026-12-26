namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
public class SubscriptionAgreement
{
    sealed class ParameterReplacer(ParameterExpression parameter, Expression replacement) :
        ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == parameter ? replacement : base.VisitParameter(node);
    }

    /// <summary>
    /// Asserts that the graph attaches exactly the subscriptions the analyzer's plan names for an eligible expression
    /// </summary>
    /// <remarks>
    /// The observer is pinned to the graph deliberately. Direct subscription defaults to <c>true</c> and this overload of <c>Observe</c> honors it, so an observer left at its default takes the fast path and both sides of the comparison become the plan — under which a plan that under-subscribes agrees with its own execution and passes
    /// </remarks>
    static void AssertAgreement<TResult>(Expression<Func<Recorded, TResult>> lambda, Recorded subject, ExpressionObserverOptions? options = null)
    {
        var log = subject.Log;
        var normalized = new ParameterReplacer(lambda.Parameters[0], Expression.Constant(subject, typeof(Recorded))).Visit(lambda.Body);
        var observerOptions = options ?? new ExpressionObserverOptions();
        var plan = new Epiforge.Extensions.Expressions.Observable.DirectSubscriptionAnalyzer(observerOptions).Plan(normalized);
        Assert.IsTrue(plan.IsEligible, plan.ToString());
        observerOptions.UseObservationAcceleration = false;
        var observer = new ExpressionObserver(observerOptions);
        using (observer.Observe(lambda, subject))
        {
            var planned = Planned(plan, log);
            var attached = log.Attachments().Distinct().ToList();
            CollectionAssert.AreEqual(planned.ToArray(), attached.ToArray(), $"plan: [{string.Join(", ", planned)}]; graph: [{string.Join(", ", attached)}]");
        }
        Assert.AreEqual(0, log.Outstanding, "the graph did not detach everything it attached");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    static string EventNameOf(DirectSubscriptionKind kind) =>
        kind switch
        {
            DirectSubscriptionKind.MemberPropertyChanged or DirectSubscriptionKind.IndexerPropertyChanged => "PropertyChanged",
            DirectSubscriptionKind.DictionaryChanged => "DictionaryChanged",
            _ => "CollectionChanged"
        };

    static IReadOnlyList<string> Planned(DirectSubscriptionPlan plan, SubscriptionLog log)
    {
        var planned = new List<string>();
        for (int i = 0, ii = plan.Subscriptions.Count; i < ii; ++i)
        {
            var subscription = plan.Subscriptions[i];
            var value = Resolve(subscription.Source!);
            if (subscription.ResolveKind(value) is var kind && kind is not DirectSubscriptionKind.None && log.Describe(value!, EventNameOf(kind)) is var described && !planned.Contains(described))
                planned.Add(described);
        }
        planned.Sort(StringComparer.Ordinal);
        return planned;
    }

    static object? Resolve(Expression expression) =>
        expression is ConstantExpression constantExpression ? constantExpression.Value : Expression.Lambda(expression).Compile().DynamicInvoke();

    [TestMethod]
    public void TheGraphDoesNotSubscribeToAnUntakenBranchUntilItIsTaken()
    {
        var log = new SubscriptionLog();
        var other = new Recorded(log);
        var subject = new Recorded(log);
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        using (observer.Observe(s => s.Rank > 0 ? other.Rank : s.Score, subject))
        {
            Assert.AreEqual(1, log.Attachments().Count);
            subject.Rank = 1;
            Assert.AreEqual(2, log.Attachments().Count);
        }
        Assert.AreEqual(0, log.Outstanding);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public void TheGraphDoesNotSubscribeToTheRightOperandOfAndAlsoUntilItIsTaken()
    {
        var log = new SubscriptionLog();
        var other = new Recorded(log);
        var subject = new Recorded(log);
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        using (observer.Observe(s => s.Rank > 0 && other.Rank > 0, subject))
        {
            Assert.AreEqual(1, log.Attachments().Count, "the graph attached to the right operand before the left was true");
            subject.Rank = 1;
            Assert.AreEqual(2, log.Attachments().Count, "the graph did not attach to the right operand once the left became true");
        }
        Assert.AreEqual(0, log.Outstanding);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public void TheGraphKeepsItsSubscriptionToTheRightOperandOfAndAlsoAfterItStopsBeingTaken()
    {
        var log = new SubscriptionLog();
        var other = new Recorded(log);
        var subject = new Recorded(log);
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        using (observer.Observe(s => s.Rank > 0 && other.Rank > 0, subject))
        {
            subject.Rank = 1;
            Assert.AreEqual(2, log.Outstanding);
            subject.Rank = 0;
            Assert.AreEqual(2, log.Outstanding, "the graph detached from the right operand when the left became false");
            Assert.AreEqual(2, log.Attachments().Count, "the graph attached to something again");
        }
        Assert.AreEqual(0, log.Outstanding);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public void TheGraphsSourcesForAndAlsoOverOneObjectDoNotChangeWhenTheBranchIsTaken()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log);
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        using (var expr = observer.Observe(s => s.Rank > 0 && s.Score < 100, subject))
        {
            var notifications = 0;
            expr.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(IObservableExpression<object?>.Evaluation))
                    ++notifications;
            };
            var beforeTaken = log.Attachments().Distinct().ToList();
            Assert.AreEqual(1, log.Attachments().Count, $"graph: [{string.Join(", ", log.Attachments())}]");
            subject.Rank = 1;
            var afterTaken = log.Attachments().Distinct().ToList();
            Assert.AreEqual(1, log.Attachments().Count, $"graph: [{string.Join(", ", log.Attachments())}]");
            CollectionAssert.AreEqual(beforeTaken.ToArray(), afterTaken.ToArray(), $"before: [{string.Join(", ", beforeTaken)}]; after: [{string.Join(", ", afterTaken)}]");
            subject.Score = 200;
            Assert.AreEqual(2, notifications, "the right operand was not observed after the branch was taken");
        }
        Assert.AreEqual(0, log.Outstanding);
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACapturedLocalKeepsTheValueItHeldWhenTheObservationBegan(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var first = new Recorded(log) { Rank = 10 };
        var second = new Recorded(log) { Rank = 20 };
        var subject = new Recorded(log) { Rank = 1 };
        var other = first;
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription });
        using (var expr = observer.Observe(s => s.Rank + other.Rank, subject))
        {
            Assert.AreEqual(11, expr.Evaluation.Result);
            other = second;
            Assert.AreEqual(11, expr.Evaluation.Result);
            subject.Rank = 2;
            Assert.AreEqual(12, expr.Evaluation.Result);
            second.Rank = 30;
            Assert.AreEqual(12, expr.Evaluation.Result);
            first.Rank = 40;
            Assert.AreEqual(42, expr.Evaluation.Result);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void TheGraphSharesOneFrozenClosureValueBetweenOverlappingObservations()
    {
        var log = new SubscriptionLog();
        var first = new Recorded(log) { Rank = 10 };
        var second = new Recorded(log) { Rank = 20 };
        var subject = new Recorded(log) { Rank = 1 };
        var other = first;
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        using (var earlier = observer.Observe(s => s.Rank + other.Rank, subject))
        {
            other = second;
            using (var later = observer.Observe(s => s.Rank + other.Rank, subject))
            {
                Assert.AreEqual(11, earlier.Evaluation.Result);
                Assert.AreEqual(11, later.Evaluation.Result);
            }
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void DirectSubscriptionFreezesAClosureValuePerObservation()
    {
        var log = new SubscriptionLog();
        var first = new Recorded(log) { Rank = 10 };
        var second = new Recorded(log) { Rank = 20 };
        var subject = new Recorded(log) { Rank = 1 };
        var other = first;
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        using (var earlier = observer.Observe(s => s.Rank + other.Rank, subject))
        {
            other = second;
            using (var later = observer.Observe(s => s.Rank + other.Rank, subject))
            {
                Assert.AreEqual(11, earlier.Evaluation.Result);
                Assert.AreEqual(21, later.Evaluation.Result);
            }
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void ClosureFieldHoldingACollection()
    {
        var log = new SubscriptionLog();
        var items = new RecordedCollection(log);
        AssertAgreement(subject => subject.Rank + items.Count, new Recorded(log));
    }

    [TestMethod]
    public void ClosureFieldHoldingSomethingIndexed()
    {
        var log = new SubscriptionLog();
        var list = new RecordedList(log);
        AssertAgreement(subject => subject.Rank + list[0], new Recorded(log));
    }

    [TestMethod]
    public void ClosureFieldHoldingSomethingWhichNotifiesBothWays()
    {
        var log = new SubscriptionLog();
        var table = new RecordedTable(log);
        AssertAgreement(subject => subject.Rank + table.Count, new Recorded(log));
    }

    [TestMethod]
    public void ClosureFieldHoldingSomethingWhichNotifiesBothWaysWhenDictionaryChangedIsExcluded()
    {
        var log = new SubscriptionLog();
        var table = new RecordedTable(log);
        AssertAgreement(subject => subject.Rank + table.Count, new Recorded(log), new ExpressionObserverOptions { MemberExpressionsListenToGeneratedTypesFieldValuesForDictionaryChanged = false });
    }

    [TestMethod]
    public void AConstructedPairOverTheArgument() =>
        AssertAgreement(subject => new Tuple<int, int>(subject.Rank, subject.Score), new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void AConstructedPairOverTheArgumentAndAClosure()
    {
        var log = new SubscriptionLog();
        var other = new Recorded(log);
        AssertAgreement(subject => new Tuple<int, int>(subject.Rank, other.Rank), new Recorded(log));
    }

    [TestMethod]
    public void AConstructedPairOfAnElementAndItsKey() =>
        AssertAgreement(subject => new Tuple<Recorded, IComparable>(subject, subject.Rank), new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void AnArrayOfMembersOfTheArgument() =>
        AssertAgreement(subject => new[] { subject.Rank, subject.Score }, new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void AnInitializedObjectOverTheArgument() =>
        AssertAgreement(subject => new TestPerson { Name = subject.Tag }, new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void AndAlsoOverTheArgumentWithTheBranchTaken() =>
        AssertAgreement(subject => subject.Rank > -1 && subject.Score < 100, new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void AndAlsoOverTheArgumentWithTheBranchUntaken() =>
        AssertAgreement(subject => subject.Rank > 0 && subject.Score < 100, new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void CoalesceOverTheArgument() =>
        AssertAgreement(subject => subject.Tag ?? subject.Rank.ToString(), new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void ATryOverTheArgumentWithItsBodyFaulted() =>
        AssertAgreement(Handled(), new Recorded(new SubscriptionLog()) { Rank = 2, Score = 0 });

    [TestMethod]
    public void ATryOverTheArgumentWithItsBodyValued() =>
        AssertAgreement(Handled(), new Recorded(new SubscriptionLog()) { Rank = 2, Score = 5 });

    static Expression<Func<Recorded, int>> Handled()
    {
        var subject = Expression.Parameter(typeof(Recorded), "subject");
        return Expression.Lambda<Func<Recorded, int>>(Expression.TryCatch(Expression.Divide(Expression.Constant(10), Expression.Property(subject, nameof(Recorded.Score))), Expression.Catch(typeof(Exception), Expression.Property(subject, nameof(Recorded.Rank)))), subject);
    }

    [TestMethod]
    public void MemberOfANonNotifyingValueOnTheArgument() =>
        AssertAgreement(subject => subject.Tag!.Length, new Recorded(new SubscriptionLog()) { Tag = "x" });

    [TestMethod]
    public void MemberOnTheArgument() =>
        AssertAgreement(subject => subject.Rank * 2, new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void MemberOnTheArgumentAndOnAClosure()
    {
        var log = new SubscriptionLog();
        var other = new Recorded(log);
        AssertAgreement(subject => subject.Rank > other.Rank, new Recorded(log));
    }

    [TestMethod]
    public void RepeatedMember() =>
        AssertAgreement(subject => subject.Rank + subject.Rank, new Recorded(new SubscriptionLog()));

    [TestMethod]
    public void TwoMembersOnTheArgument() =>
        AssertAgreement(subject => subject.Rank + subject.Score, new Recorded(new SubscriptionLog()));

    static IReadOnlyList<string> GraphAttachmentsFor<TResult>(Expression<Func<Recorded, TResult>> lambda, Recorded subject, SubscriptionLog log)
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        List<string> attached;
        using (observer.Observe(lambda, subject))
            attached = log.Attachments().Distinct().ToList();
        Assert.AreEqual(0, log.Outstanding, "the graph did not detach everything it attached");
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        return attached;
    }

    [TestMethod]
    public void TheGraphAttachesNothingForAnInstanceCallBeyondItsObject()
    {
        var memberLog = new SubscriptionLog();
        var withoutCall = GraphAttachmentsFor(subject => subject.Tag, new Recorded(memberLog) { Tag = "x" }, memberLog);
        var callLog = new SubscriptionLog();
        var withCall = GraphAttachmentsFor(subject => subject.Tag!.ToString(), new Recorded(callLog) { Tag = "x" }, callLog);
        CollectionAssert.AreEqual(withoutCall.ToArray(), withCall.ToArray(), $"member: [{string.Join(", ", withoutCall)}]; call: [{string.Join(", ", withCall)}]");
    }

    [TestMethod]
    public void TheGraphAttachesNothingForAStaticCallBeyondItsArguments()
    {
        var memberLog = new SubscriptionLog();
        var withoutCall = GraphAttachmentsFor(subject => subject.Tag, new Recorded(memberLog) { Tag = "x" }, memberLog);
        var callLog = new SubscriptionLog();
        var withCall = GraphAttachmentsFor(subject => string.IsNullOrEmpty(subject.Tag), new Recorded(callLog) { Tag = "x" }, callLog);
        CollectionAssert.AreEqual(withoutCall.ToArray(), withCall.ToArray(), $"member: [{string.Join(", ", withoutCall)}]; call: [{string.Join(", ", withCall)}]");
    }

    [TestMethod]
    public void TheGraphAttachesNothingForAMemberOfANonNotifyingValue()
    {
        var memberLog = new SubscriptionLog();
        var withoutChain = GraphAttachmentsFor(subject => subject.Tag, new Recorded(memberLog) { Tag = "x" }, memberLog);
        var chainLog = new SubscriptionLog();
        var withChain = GraphAttachmentsFor(subject => subject.Tag!.Length, new Recorded(chainLog) { Tag = "x" }, chainLog);
        CollectionAssert.AreEqual(withoutChain.ToArray(), withChain.ToArray(), $"member: [{string.Join(", ", withoutChain)}]; chain: [{string.Join(", ", withChain)}]");
    }

    [TestMethod]
    public void TheGraphAttachesToEachLinkOfAChainOfNotifyingValues()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Next = new Recorded(log) };
        var attached = GraphAttachmentsFor(s => s.Next!.Rank, subject, log);
        Assert.AreEqual(2, attached.Count, $"chain: [{string.Join(", ", attached)}]");
    }

    [TestMethod]
    public void AStaticCallOverAMemberOnTheArgument() =>
        AssertAgreement(subject => string.IsNullOrEmpty(subject.Tag), new Recorded(new SubscriptionLog()));
}
