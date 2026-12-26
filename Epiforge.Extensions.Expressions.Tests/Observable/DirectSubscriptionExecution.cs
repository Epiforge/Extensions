namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
public class DirectSubscriptionExecution
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABooleanResultIsAnnouncedOnEveryCrossing(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 0 };
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription });
        var announcements = 0;
        using (var expr = observer.Observe(s => (s.Rank & 1) == 0, subject))
        {
            Assert.AreEqual(true, expr.Evaluation.Result);
            expr.PropertyChanged += (sender, e) => ++announcements;
            for (var rank = 1; rank <= 8; ++rank)
            {
                subject.Rank = rank;
                Assert.AreEqual(rank % 2 == 0, expr.Evaluation.Result);
                Assert.AreEqual(rank, announcements);
            }
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AContentsChangeIsAnnouncedWhenTheValueIsTheCollectionItself(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var items = new ObservableRangeCollection<Recorded>();
        var subject = new Recorded(log) { Rank = 1 };
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription });
        var announcements = 0;
        using (var expr = observer.Observe(s => items, subject))
        {
            Assert.AreSame(items, expr.Evaluation.Result);
            expr.PropertyChanged += (sender, e) => ++announcements;
            items.Add(new Recorded(log));
            Assert.AreEqual(1, announcements);
            Assert.AreSame(items, expr.Evaluation.Result);
            items.Clear();
            Assert.AreEqual(2, announcements);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AContentsChangeIsNotAnnouncedWhenTheValueIsUnaffected(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var items = new ObservableRangeCollection<Recorded>();
        var subject = new Recorded(log) { Rank = 1 };
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription });
        var announcements = 0;
        using (var expr = observer.Observe(s => s.Rank + (items.Count > 0 ? 0 : 0), subject))
        {
            Assert.AreEqual(1, expr.Evaluation.Result);
            expr.PropertyChanged += (sender, e) => ++announcements;
            items.Add(new Recorded(log));
            Assert.AreEqual(0, announcements);
            subject.Rank = 2;
            Assert.AreEqual(1, announcements);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    /// <summary>
    /// A read of a property whose change notifications are ignored, through the observation's own argument, which the fast path holds rather than reading again
    /// </summary>
    [TestMethod]
    public void AnIgnoredPropertyChangeNotificationIsHeld()
    {
        var options = new ExpressionObserverOptions();
        options.AddIgnoredPropertyChangeNotification(typeof(Recorded).GetProperty(nameof(Recorded.Rank))!);
        var subject = new Recorded(new SubscriptionLog()) { Rank = 3 };
        var observer = new ExpressionObserver(options);
        using (var expr = observer.Observe(s => s.Rank * 2, subject))
        {
            Assert.AreEqual(6, expr.Evaluation.Result);
            Assert.AreEqual(0, observer.CachedObservableExpressions, "the analyzer refused a read of an ignored property through the observation's own argument");
            subject.Rank = 100;
            Assert.AreEqual(6, expr.Evaluation.Result, "the observation read a property it was told to ignore again");
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public void AnIgnoredPropertyChangeNotificationThroughAChangeableTargetTakesTheFastPath()
    {
        var options = new ExpressionObserverOptions();
        options.AddIgnoredPropertyChangeNotification(typeof(Recorded).GetProperty(nameof(Recorded.Rank))!);
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3, Next = new Recorded(log) { Rank = 4 } };
        var observer = new ExpressionObserver(options);
        using (var expr = observer.Observe(s => s.Next!.Rank * 2, subject))
        {
            Assert.AreEqual(8, expr.Evaluation.Result);
            Assert.AreEqual(0, observer.CachedObservableExpressions, "the analyzer refused a read of an ignored property through something which can change");
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void ANullInAFixedChainFaultsRatherThanThrows()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3 };
        var outer = new Recorded(log) { Rank = 1 };
        var graphObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var directObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        using (var graphExpression = graphObserver.Observe(s => outer.Linked!.Linked!.Rank + s.Rank, subject))
        using (var directExpression = directObserver.Observe(s => outer.Linked!.Linked!.Rank + s.Rank, subject))
        {
            Assert.IsNotNull(graphExpression.Evaluation.Fault);
            Assert.IsNotNull(directExpression.Evaluation.Fault);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void ACallOnANullReceiverFaultsAlikeInBothMechanisms()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Tag = null };
        var graphObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var directObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        using (var graphExpression = graphObserver.Observe(s => s.Tag!.Trim(), subject))
        using (var directExpression = directObserver.Observe(s => s.Tag!.Trim(), subject))
        {
            Assert.IsNotNull(graphExpression.Evaluation.Fault);
            Assert.IsNotNull(directExpression.Evaluation.Fault);
            Assert.AreEqual(graphExpression.Evaluation.Fault!.GetType(), directExpression.Evaluation.Fault!.GetType(), $"graph: {graphExpression.Evaluation.Fault}; direct: {directExpression.Evaluation.Fault}");
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void ACallWhichThrowsFaultsAlikeInBothMechanisms()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Tag = "s" };
        var graphObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var directObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        using (var graphExpression = graphObserver.Observe(s => s.Tag!.Substring(100), subject))
        using (var directExpression = directObserver.Observe(s => s.Tag!.Substring(100), subject))
        {
            Assert.IsNotNull(graphExpression.Evaluation.Fault);
            Assert.IsNotNull(directExpression.Evaluation.Fault);
            Assert.AreEqual(graphExpression.Evaluation.Fault!.GetType(), directExpression.Evaluation.Fault!.GetType(), $"graph: {graphExpression.Evaluation.Fault}; direct: {directExpression.Evaluation.Fault}");
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void ANullFieldTargetFaultsAlikeInBothMechanisms()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3 };
        var outer = new Recorded(log) { Rank = 1 };
        var graphObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var directObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        using (var graphExpression = graphObserver.Observe(s => outer.Linked!.Linked!.Rank + s.Rank, subject))
        using (var directExpression = directObserver.Observe(s => outer.Linked!.Linked!.Rank + s.Rank, subject))
        {
            Assert.IsNotNull(graphExpression.Evaluation.Fault);
            Assert.IsNotNull(directExpression.Evaluation.Fault);
            Assert.AreEqual(graphExpression.Evaluation.Fault!.GetType(), directExpression.Evaluation.Fault!.GetType(), $"graph: {graphExpression.Evaluation.Fault}; direct: {directExpression.Evaluation.Fault}");
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void ANullPropertyTargetFaultsAlikeInBothMechanisms()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3 };
        var outer = new Recorded(log) { Rank = 1 };
        var graphObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var directObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        using (var graphExpression = graphObserver.Observe(s => outer.Linked!.Rank + s.Rank, subject))
        using (var directExpression = directObserver.Observe(s => outer.Linked!.Rank + s.Rank, subject))
        {
            Assert.IsNotNull(graphExpression.Evaluation.Fault);
            Assert.IsNotNull(directExpression.Evaluation.Fault);
            Assert.AreEqual(graphExpression.Evaluation.Fault!.GetType(), directExpression.Evaluation.Fault!.GetType(), $"graph: {graphExpression.Evaluation.Fault}; direct: {directExpression.Evaluation.Fault}");
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void AStaticFieldIsAFixedTarget()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3 };
        var graphObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var directObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        using (var graphExpression = graphObserver.Observe(s => StaticFieldHolder.Held.Rank + s.Rank, subject))
        using (var directExpression = directObserver.Observe(s => StaticFieldHolder.Held.Rank + s.Rank, subject))
        {
            Assert.AreEqual(6, directExpression.Evaluation.Result);
            Assert.AreEqual(graphExpression.Evaluation.Result, directExpression.Evaluation.Result);
            subject.Rank = 5;
            Assert.AreEqual(8, directExpression.Evaluation.Result);
            Assert.AreEqual(graphExpression.Evaluation.Result, directExpression.Evaluation.Result);
            StaticFieldHolder.Held.Rank = 9;
            Assert.AreEqual(14, directExpression.Evaluation.Result);
            Assert.AreEqual(graphExpression.Evaluation.Result, directExpression.Evaluation.Result);
            StaticFieldHolder.Held = new Recorded(StaticFieldHolder.Log) { Rank = 100 };
            Assert.AreEqual(14, directExpression.Evaluation.Result);
            Assert.AreEqual(graphExpression.Evaluation.Result, directExpression.Evaluation.Result);
        }
        Assert.AreEqual(0, log.Outstanding);
        Assert.AreEqual(0, StaticFieldHolder.Log.Outstanding);
    }

    [TestMethod]
    public void AStaticPropertyIsReadOnce()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3 };
        var graphObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        var directObserver = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = true });
        StaticPropertyHolder.Counter = 10;
        using (var graphExpression = graphObserver.Observe(s => StaticPropertyHolder.Counter + s.Rank, subject))
        using (var directExpression = directObserver.Observe(s => StaticPropertyHolder.Counter + s.Rank, subject))
        {
            Assert.AreEqual(graphExpression.Evaluation.Result, directExpression.Evaluation.Result);
            StaticPropertyHolder.Counter = 100;
            subject.Rank = 5;
            Assert.AreEqual(graphExpression.Evaluation.Result, directExpression.Evaluation.Result, "the two mechanisms disagreed after a static property changed behind them");
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStringComparisonIsObservedAndAnnounced(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Tag = "s" };
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription });
        var announcements = 0;
        using (var expr = observer.Observe(s => s.Tag == "s", subject))
        {
            Assert.AreEqual(true, expr.Evaluation.Result);
            expr.PropertyChanged += (sender, e) => ++announcements;
            subject.Tag = "t";
            Assert.AreEqual(1, announcements);
            Assert.AreEqual(false, expr.Evaluation.Result);
            subject.Tag = "u";
            Assert.AreEqual(1, announcements);
            subject.Tag = "s";
            Assert.AreEqual(2, announcements);
            Assert.AreEqual(true, expr.Evaluation.Result);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void ChangeIsObservedAndAnnouncedOnce()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3 };
        var observer = new ExpressionObserver();
        var announcements = 0;
        using (var expr = observer.Observe(s => s.Rank * 2, subject))
        {
            Assert.AreEqual(6, expr.Evaluation.Result);
            expr.PropertyChanged += (sender, e) => ++announcements;
            subject.Rank = 5;
            Assert.AreEqual(10, expr.Evaluation.Result);
            Assert.AreEqual(1, announcements);
            subject.Rank = 5;
            Assert.AreEqual(1, announcements);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void DisablingTheOptionBuildsTheGraphInstead()
    {
        var subject = new Recorded(new SubscriptionLog()) { Rank = 3 };
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = false });
        using (var expr = observer.Observe(s => s.Rank * 2, subject))
        {
            Assert.AreEqual(6, expr.Evaluation.Result);
            Assert.AreNotEqual(0, observer.CachedObservableExpressions);
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public void EligibleObservationCachesNoNodes()
    {
        var subject = new Recorded(new SubscriptionLog()) { Rank = 3 };
        var observer = new ExpressionObserver();
        using (observer.Observe(s => s.Rank * 2, subject))
            Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public void FaultIsLocalizedToTheObservationWhichThrew()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3 };
        var observer = new ExpressionObserver();
        using (var expr = observer.Observe(s => 10 / s.Rank, subject))
        {
            Assert.AreEqual(3, expr.Evaluation.Result);
            subject.Rank = 0;
            Assert.IsInstanceOfType<DivideByZeroException>(expr.Evaluation.Fault);
            subject.Rank = 2;
            Assert.IsNull(expr.Evaluation.Fault);
            Assert.AreEqual(5, expr.Evaluation.Result);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnUnchangedFaultIsNotAnnouncedAgain(bool useDirectSubscription)
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 1, Score = 0 };
        var observer = new ExpressionObserver(new ExpressionObserverOptions { UseObservationAcceleration = useDirectSubscription });
        var announcements = 0;
        using (var expr = observer.Observe(s => s.Rank / s.Score, subject))
        {
            Assert.IsInstanceOfType<DivideByZeroException>(expr.Evaluation.Fault);
            expr.PropertyChanged += (sender, e) => ++announcements;
            subject.Rank = 2;
            subject.Rank = 3;
            Assert.AreEqual(0, announcements);
            subject.Score = 1;
            Assert.AreEqual(1, announcements);
            Assert.IsNull(expr.Evaluation.Fault);
            Assert.AreEqual(3, expr.Evaluation.Result);
            subject.Score = 0;
            Assert.AreEqual(2, announcements);
            Assert.IsInstanceOfType<DivideByZeroException>(expr.Evaluation.Fault);
        }
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void IneligibleExpressionStillBuildsTheGraph()
    {
        var log = new SubscriptionLog();
        var subject = new Recorded(log) { Rank = 3, Tag = "ab" };
        var observer = new ExpressionObserver();
        using (var expr = observer.Observe(s => new SyncDisposableTestPerson(s.Tag!).Name!.Length, subject))
        {
            Assert.AreEqual(2, expr.Evaluation.Result);
            Assert.AreNotEqual(0, observer.CachedObservableExpressions);
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public void ObservationsOfOneLambdaDoNotCrossTalk()
    {
        var log = new SubscriptionLog();
        var observer = new ExpressionObserver();
        var subjects = new Recorded[5];
        var observations = new IObservableExpression<Recorded, int>[5];
        var announcements = new int[5];
        for (var i = 0; i < 5; ++i)
        {
            subjects[i] = new Recorded(log) { Rank = i };
            observations[i] = observer.Observe(s => s.Rank * 2, subjects[i]);
        }
        for (var i = 0; i < 5; ++i)
        {
            var index = i;
            observations[i].PropertyChanged += (sender, e) => ++announcements[index];
        }
        subjects[2].Rank = 9;
        for (var i = 0; i < 5; ++i)
        {
            Assert.AreEqual(i == 2 ? 1 : 0, announcements[i]);
            Assert.AreEqual(i == 2 ? 18 : i * 2, observations[i].Evaluation.Result);
        }
        for (var i = 0; i < 5; ++i)
            observations[i].Dispose();
        Assert.AreEqual(0, log.Outstanding);
    }

    [TestMethod]
    public void SharedClosureSourceIsSubscribedOnce()
    {
        var log = new SubscriptionLog();
        var threshold = new Recorded(log) { Rank = 2 };
        var observer = new ExpressionObserver();
        var subjects = new Recorded[5];
        var observations = new IObservableExpression<Recorded, bool>[5];
        for (var i = 0; i < 5; ++i)
        {
            subjects[i] = new Recorded(log) { Rank = i };
            observations[i] = observer.Observe(s => s.Rank > threshold.Rank, subjects[i]);
        }
        Assert.AreEqual(6, log.Attachments().Count);
        var announcements = 0;
        for (var i = 0; i < 5; ++i)
            observations[i].PropertyChanged += (sender, e) => ++announcements;
        threshold.Rank = 4;
        Assert.AreEqual(2, announcements);
        for (var i = 0; i < 5; ++i)
            observations[i].Dispose();
        Assert.AreEqual(0, log.Outstanding);
    }
}
