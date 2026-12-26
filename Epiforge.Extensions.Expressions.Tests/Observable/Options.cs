namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
public class Options
{
    #region Helper Classes

    public class TestObject : PropertyChangeNotifier
    {
        AsyncDisposableTestPerson? asyncDisposable;
        SyncDisposableTestPerson? syncDisposable;

        public SyncDisposableTestPerson? GetSyncDisposableMethod() =>
            syncDisposable;

        public AsyncDisposableTestPerson? AsyncDisposable
        {
            get => asyncDisposable;
            set => SetBackedProperty(ref asyncDisposable, in value);
        }

        public SyncDisposableTestPerson? SyncDisposable
        {
            get => syncDisposable;
            set => SetBackedProperty(ref syncDisposable, in value);
        }

        [SuppressMessage("Performance", "CA1822:Mark members as static")]
        public T GetDefaultOfType<T>() =>
            default!;

        [SuppressMessage("Performance", "CA1822:Mark members as static")]
        public SyncDisposableTestPerson GetPersonNamedAfterType(Type type) =>
            new(type.Name);

        /// <summary>
        /// The same method, declaring by attribute what the other declares by registration
        /// </summary>
        [SuppressMessage("Performance", "CA1822:Mark members as static")]
        [return: DisposeWhenDiscarded]
        public SyncDisposableTestPerson GetAttributedPersonNamedAfterType(Type type) =>
            new(type.Name);

        public SyncDisposableTestPerson GetPersonNamedAfterType<T>() =>
            GetPersonNamedAfterType(typeof(T));
    }

    #endregion Helper Classes

    [TestMethod]
    public void BlockOnAsyncDisposalEnabled()
    {
        AsyncDisposableTestPerson? person;
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { BlockOnAsyncDisposal = true });
        using (var expr = observer.Observe(() => new AsyncDisposableTestPerson()))
            person = expr.Evaluation.Result;
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        Assert.IsTrue(person!.IsDisposed);
    }

    [TestMethod]
    public void DisposalUnsupported()
    {
        var options = new ExpressionObserverOptions();
        var notSupportedThrown = false;
        var expr = Expression.Lambda<Func<int>>(Expression.Block(Expression.Constant(3)));
        try
        {
            options.AddExpressionValueDisposal(expr);
        }
        catch (NotSupportedException)
        {
            notSupportedThrown = true;
        }
        Assert.IsTrue(notSupportedThrown);
        notSupportedThrown = false;
        try
        {
            options.IsExpressionValueDisposed(expr);
        }
        catch (NotSupportedException)
        {
            notSupportedThrown = true;
        }
        Assert.IsTrue(notSupportedThrown);
        notSupportedThrown = false;
        try
        {
            options.RemoveExpressionValueDisposal(expr);
        }
        catch (NotSupportedException)
        {
            notSupportedThrown = true;
        }
        Assert.IsTrue(notSupportedThrown);
    }

    [TestMethod]
    public void DisposeBinaryResult()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(() => SyncDisposableTestPerson.CreateJohn() + SyncDisposableTestPerson.CreateEmily()));
        Assert.IsTrue(options.IsExpressionValueDisposed(() => SyncDisposableTestPerson.CreateJohn() + SyncDisposableTestPerson.CreateEmily()));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(() => SyncDisposableTestPerson.CreateJohn() + SyncDisposableTestPerson.CreateEmily()));
    }

    [TestMethod]
    public void DisposeConstructedType()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddConstructedTypeDisposal(typeof(SyncDisposableTestPerson)));
        Assert.IsTrue(options.IsConstructedTypeDisposed(typeof(SyncDisposableTestPerson)));
        Assert.IsTrue(options.RemoveConstructedTypeDisposal(typeof(SyncDisposableTestPerson)));
    }

    [TestMethod]
    public void DisposeConstructedTypeThatCannotBeDisposedIsRefused() =>
        Assert.IsFalse(new ExpressionObserverOptions().AddConstructedTypeDisposal(typeof(string)));

    [TestMethod]
    public void DisposeConstructor()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(() => new SyncDisposableTestPerson()));
        Assert.IsTrue(options.IsExpressionValueDisposed(() => new SyncDisposableTestPerson()));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(() => new SyncDisposableTestPerson()));
    }

    [TestMethod]
    public void DisposeGenericMethodReturnValue()
    {
        SyncDisposableTestPerson? person;
        using (var expr = ExpressionObserverHelpers.Create().Observe(() => new TestObject().GetPersonNamedAfterType<string>()))
        {
            person = expr.Evaluation.Result!;
            Assert.AreEqual(typeof(string).Name, person.Name);
        }
        Assert.IsFalse(person.IsDisposed);
        person.Dispose();
        var options1 = new ExpressionObserverOptions();
        options1.AddExpressionValueDisposal(() => default(TestObject)!.GetPersonNamedAfterType<int>());
        using (var expr = ExpressionObserverHelpers.Create(options1).Observe(() => new TestObject().GetPersonNamedAfterType<string>()))
        {
            person = expr.Evaluation.Result!;
            Assert.AreEqual(typeof(string).Name, person.Name);
        }
        Assert.IsFalse(person.IsDisposed);
        person.Dispose();
        var options2 = new ExpressionObserverOptions();
        options2.AddExpressionValueDisposal(() => default(TestObject)!.GetPersonNamedAfterType<int>(), true);
        using (var expr = ExpressionObserverHelpers.Create(options2).Observe(() => new TestObject().GetPersonNamedAfterType<string>()))
        {
            person = expr.Evaluation.Result!;
            Assert.AreEqual(typeof(string).Name, person.Name);
        }
        Assert.IsTrue(person.IsDisposed);
    }

    [TestMethod]
    public void DisposeGenericMethodReturnValueWithOpenReturnType() =>
        Assert.IsTrue(new ExpressionObserverOptions().AddMethodReturnValueDisposal(typeof(TestObject).GetMethod(nameof(TestObject.GetDefaultOfType))!.MakeGenericMethod(typeof(int)), true));

    [TestMethod]
    public void DisposeIndexerValue()
    {
        var collectionType = typeof(ObservableCollection<SyncDisposableTestPerson>);
        var indexer = collectionType.GetProperty("Item");
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(Expression.Lambda<Func<SyncDisposableTestPerson>>(Expression.MakeIndex(Expression.New(collectionType), indexer, new Expression[] { Expression.Constant(0) }))));
        Assert.IsTrue(options.IsExpressionValueDisposed(Expression.Lambda<Func<SyncDisposableTestPerson>>(Expression.MakeIndex(Expression.New(collectionType), indexer, new Expression[] { Expression.Constant(0) }))));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(Expression.Lambda<Func<SyncDisposableTestPerson>>(Expression.MakeIndex(Expression.New(collectionType), indexer, new Expression[] { Expression.Constant(0) }))));
    }

    [TestMethod]
    public void DisposeMethodReturnValue()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(() => new TestObject().GetSyncDisposableMethod()));
        Assert.IsTrue(options.IsExpressionValueDisposed(() => new TestObject().GetSyncDisposableMethod()));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(() => new TestObject().GetSyncDisposableMethod()));
    }

    /// <summary>
    /// The options answer the same question an observer built from them answers, which includes the attribute an observer has always honored and the options once did not
    /// </summary>
    /// <summary>
    /// Removal by property removed nothing and reported whether the value was disposed of instead, so a registration made through a property could not be undone through one
    /// </summary>
    [TestMethod]
    public void UndoPropertyValueDisposal()
    {
        var options = new ExpressionObserverOptions();
        var property = typeof(TestObject).GetProperty(nameof(TestObject.SyncDisposable))!;
        Assert.IsTrue(options.AddPropertyValueDisposal(property));
        Assert.IsTrue(options.IsPropertyValueDisposed(property));
        Assert.IsTrue(options.RemovePropertyValueDisposal(property));
        Assert.IsFalse(options.IsPropertyValueDisposed(property));
        Assert.IsFalse(options.RemovePropertyValueDisposal(property));
    }

    [TestMethod]
    public void UndoPropertyValueDisposalByExpression()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(() => default(TestObject)!.SyncDisposable));
        Assert.IsTrue(options.IsExpressionValueDisposed(() => default(TestObject)!.SyncDisposable));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(() => default(TestObject)!.SyncDisposable));
        Assert.IsFalse(options.IsExpressionValueDisposed(() => default(TestObject)!.SyncDisposable));
    }

    [TestMethod]
    public void DisposeMethodReturnValueDeclaredByAttribute() =>
        Assert.IsTrue(new ExpressionObserverOptions().IsMethodReturnValueDisposed(typeof(Recorded).GetMethod(nameof(Recorded.Held))!));

    [TestMethod]
    public void DisposeMethodReturnValueOfAnUnattributedInstanceMethodIsNotAssumed() =>
        Assert.IsFalse(new ExpressionObserverOptions().IsMethodReturnValueDisposed(typeof(Recorded).GetMethod(nameof(Recorded.Self))!));

    [TestMethod]
    public void DisposeMethodReturnValueThatCannotBeDisposedIsRefused() =>
        Assert.IsFalse(new ExpressionObserverOptions().AddMethodReturnValueDisposal(typeof(object).GetMethod(nameof(GetHashCode))!));

    [TestMethod]
    public void DisposeNonGenericMethodReturnValueAsGenericFails() =>
        Assert.ThrowsExactly<ArgumentException>(() => new ExpressionObserverOptions().AddExpressionValueDisposal(() => default(TestObject)!.GetPersonNamedAfterType(default!), true));

    [TestMethod]
    public void DisposePropertyValueByExpression()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(() => new ObservableCollection<SyncDisposableTestPerson>()[0]));
        Assert.IsTrue(options.IsExpressionValueDisposed(() => new ObservableCollection<SyncDisposableTestPerson>()[0]));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(() => new ObservableCollection<SyncDisposableTestPerson>()[0]));
    }

    [TestMethod]
    public void DisposePropertyValueByReflection()
    {
        var testObjectType = typeof(TestObject);
        var property = testObjectType.GetProperty(nameof(TestObject.SyncDisposable))!;
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(Expression.Lambda<Func<SyncDisposableTestPerson>>(Expression.MakeMemberAccess(Expression.New(testObjectType), property))));
        Assert.IsTrue(options.IsExpressionValueDisposed(Expression.Lambda<Func<SyncDisposableTestPerson>>(Expression.MakeMemberAccess(Expression.New(testObjectType), property))));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(Expression.Lambda<Func<SyncDisposableTestPerson>>(Expression.MakeMemberAccess(Expression.New(testObjectType), property))));
    }

    [TestMethod]
    public void DisposePropertyValueThatCannotBeDisposedIsRefused() =>
        Assert.IsFalse(new ExpressionObserverOptions().AddPropertyValueDisposal(typeof(TestPerson).GetProperty(nameof(TestPerson.Name))!));

    [TestMethod]
    public void DisposeUnaryResult()
    {
        var options = new ExpressionObserverOptions();
        Assert.IsTrue(options.AddExpressionValueDisposal(() => -SyncDisposableTestPerson.CreateEmily()));
        Assert.IsTrue(options.IsExpressionValueDisposed(() => -SyncDisposableTestPerson.CreateEmily()));
        Assert.IsTrue(options.RemoveExpressionValueDisposal(() => -SyncDisposableTestPerson.CreateEmily()));
    }

    [TestMethod]
    public void OptimizerAppliedDeMorgan()
    {
        var a = Expression.Parameter(typeof(bool));
        var b = Expression.Parameter(typeof(bool));
        var observer = ExpressionObserverHelpers.Create();
        using (var expr = observer.Observe<bool>(Expression.Lambda<Func<bool, bool, bool>>(Expression.AndAlso(Expression.Not(a), Expression.Not(b)), a, b), false, false))
            Assert.AreEqual("Not((False OrElse False))", expr.ToString());
        Assert.AreEqual(0, observer.CachedObservableExpressions);
    }

    [TestMethod]
    public async Task PreferAsyncDisposalDisabledAsync()
    {
        DisposableTestPerson? person;
        var disposedTcs = new TaskCompletionSource<object?>();
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions { BlockOnAsyncDisposal = true });
        using (var expr = observer.Observe(() => new DisposableTestPerson()))
        {
            person = expr.Evaluation.Result;
            person!.Disposed += (sender, e) => disposedTcs.SetResult(null);
        }
        Assert.AreEqual(0, observer.CachedObservableExpressions);
        await Task.WhenAny(disposedTcs.Task, Task.Delay(TimeSpan.FromSeconds(1)));
        Assert.IsTrue(person.IsDisposed);
    }

    [TestMethod]
    public void UseDirectSubscriptionDefaultsToEnabled()
    {
#pragma warning disable CS0618 // Type or member is obsolete
        Assert.IsTrue(new ExpressionObserverOptions().UseDirectSubscription);
        Assert.IsTrue(new ExpressionObserver().UseDirectSubscription);
#pragma warning restore CS0618 // Type or member is obsolete
    }

    [TestMethod]
    public void UseDirectSubscriptionDisabled() =>
#pragma warning disable CS0618 // Type or member is obsolete
        Assert.IsFalse(new ExpressionObserver(new ExpressionObserverOptions { UseDirectSubscription = false }).UseDirectSubscription);
#pragma warning restore CS0618 // Type or member is obsolete
}
