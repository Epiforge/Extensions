namespace Epiforge.Extensions.Components.Tests;

[TestClass]
public class DisposalExtensions
{
    public class Dependency :
        Components.Disposable
    {
        protected override bool Dispose(bool disposing) =>
            true;

        protected override ValueTask<bool> DisposeAsyncCore() =>
            new(true);
    }

    public class Dependent :
        Components.SyncDisposable
    {
        protected override bool Dispose(bool disposing) =>
            true;
    }

    static async Task<TimeSpan> TimeToDisposalAsync(params Dependency[] dependencies)
    {
        var stopwatch = Stopwatch.StartNew();
        var times = await Task.WhenAll(dependencies.Select(dependency =>
        {
            var disposal = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
            dependency.Disposed += (_, _) => disposal.TrySetResult(stopwatch.Elapsed);
            return disposal.Task;
        })).WaitAsync(TimeSpan.FromSeconds(30));
        return times.Min();
    }

    [TestMethod]
    public void DisposeWhenDependentDisposedNoFactoryArguments()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeWhenDependentDisposed(() => new Dependent());
        dependent.Dispose();
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeWhenDependentDisposedNoFactoryArgumentsDeferredAsync()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeWhenDependentDisposed(() => new Dependent(), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public void DisposeWhenDependentDisposedNoFactoryArgumentsDeferredInvalid() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            var dependency = new Dependency();
            dependency.DisposeWhenDependentDisposed(() => new Dependent(), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public void DisposeWhenDependentDisposedNoFactoryArgumentsNullDependency() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => default(Dependency)!.DisposeWhenDependentDisposed(() => new Dependent()));

    [TestMethod]
    public void DisposeWhenDependentDisposedNoFactoryArgumentsNullFactory() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dependency().DisposeWhenDependentDisposed((Func<Dependent>)null!));

    [TestMethod]
    public void DisposeWhenDependentDisposed()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeWhenDependentDisposed(_ => new Dependent());
        dependent.Dispose();
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeWhenDependentDisposedDeferredAsync()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeWhenDependentDisposed(_ => new Dependent(), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public void DisposeWhenDependentDisposedDeferredInvalid() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
        {
            var dependency = new Dependency();
            dependency.DisposeWhenDependentDisposed(_ => new Dependent(), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public void DisposeWhenDependentDisposedNullDependency() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => default(Dependency)!.DisposeWhenDependentDisposed(_ => new Dependent()));

    [TestMethod]
    public void DisposeWhenDependentDisposedNullFactory() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dependency().DisposeWhenDependentDisposed((Func<Dependency, Dependent>)null!));

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncNoFactoryArgumentsAsync()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeWhenDependentDisposedAsync(() => Task.FromResult(new Dependent()));
        dependent.Dispose();
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncNoFactoryArgumentsDeferredAsync()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeWhenDependentDisposedAsync(() => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncNoFactoryArgumentsInvalidDeferredAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency = new Dependency();
            await dependency.DisposeWhenDependentDisposedAsync(() => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncNoFactoryArgumentsNullDependency() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await default(Dependency)!.DisposeWhenDependentDisposedAsync(() => Task.FromResult(new Dependent())));

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncNoFactoryArgumentsNullFactory() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await new Dependency().DisposeWhenDependentDisposedAsync((Func<Task<Dependent>>)null!));

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsync()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent()));
        dependent.Dispose();
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncDeferredAsync()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncInvalidDeferredAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency = new Dependency();
            await dependency.DisposeWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncNullDependency() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await default(Dependency)!.DisposeWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent())));

    [TestMethod]
    public async Task DisposeWhenDependentDisposedAsyncNullFactory() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await new Dependency().DisposeWhenDependentDisposedAsync((Func<Dependency, Task<Dependent>>)null!));

    [TestMethod]
    public void DisposeAsyncWhenDependentDisposedNoFactoryArguments()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeAsyncWhenDependentDisposed(() => new Dependent());
        dependent.Dispose();
        while (!dependency.IsDisposed)
        {
        }
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedNoFactoryArgumentsDeferredAsync()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeAsyncWhenDependentDisposed(() => new Dependent(), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedNoFactoryArgumentsInvalidDeferredAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency = new Dependency();
            dependency.DisposeAsyncWhenDependentDisposed(() => new Dependent(), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public void DisposeAsyncWhenDependentDisposedNoFactoryArgumentsNullDependency() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => default(Dependency)!.DisposeAsyncWhenDependentDisposed(() => new Dependent()));

    [TestMethod]
    public void DisposeAsyncWhenDependentDisposedNoFactoryArgumentsNullFactory() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dependency().DisposeAsyncWhenDependentDisposed((Func<Dependent>)null!));

    [TestMethod]
    public void DisposeAsyncWhenDependentDisposed()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeAsyncWhenDependentDisposed(_ => new Dependent());
        dependent.Dispose();
        while (!dependency.IsDisposed)
        {
        }
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedDeferredAsync()
    {
        var dependency = new Dependency();
        var dependent = dependency.DisposeAsyncWhenDependentDisposed(_ => new Dependent(), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedDeferredInvalidAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency = new Dependency();
            dependency.DisposeAsyncWhenDependentDisposed(_ => new Dependent(), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public void DisposeAsyncWhenDependentDisposeNullDependency() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => default(Dependency)!.DisposeAsyncWhenDependentDisposed(_ => new Dependent()));

    [TestMethod]
    public void DisposeAsyncWhenDependentDisposeNullFactory() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dependency().DisposeAsyncWhenDependentDisposed((Func<Dependency, Dependent>)null!));

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedNoFactoryArgumentsAsync()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeAsyncWhenDependentDisposedAsync(() => Task.FromResult(new Dependent()));
        dependent.Dispose();
        while (!dependency.IsDisposed)
        {
        }
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedNoFactoryArgumentsDeferredAsync2()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeAsyncWhenDependentDisposedAsync(() => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedNoFactoryArgumentsInvalidDeferredAsync2() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency = new Dependency();
            await dependency.DisposeAsyncWhenDependentDisposedAsync(() => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedNoFactoryArgumentsNullDependencyAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await default(Dependency)!.DisposeAsyncWhenDependentDisposedAsync(() => Task.FromResult(new Dependent())));

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedNoFactoryArgumentsNullFactoryAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await new Dependency().DisposeAsyncWhenDependentDisposedAsync((Func<Task<Dependent>>)null!));

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedAsync()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeAsyncWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent()));
        dependent.Dispose();
        while (!dependency.IsDisposed)
        {
        }
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedDeferredAsync2()
    {
        var dependency = new Dependency();
        var dependent = await dependency.DisposeAsyncWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(0.25));
        var timeToDisposal = TimeToDisposalAsync(dependency);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposedInvalidDeferredAsync2() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency = new Dependency();
            await dependency.DisposeAsyncWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent()), TimeSpan.FromSeconds(-0.25));
        });

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposeNullDependencyAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await default(Dependency)!.DisposeAsyncWhenDependentDisposedAsync(_ => Task.FromResult(new Dependent())));

    [TestMethod]
    public async Task DisposeAsyncWhenDependentDisposeNullFactoryAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await new Dependency().DisposeAsyncWhenDependentDisposedAsync((Func<Dependency, Task<Dependent>>)null!));

    [TestMethod]
    public void DisposeDependenciesWhenDisposed()
    {
        var dependency1 = new Dependency();
        var dependency2 = new Dependency();
        var dependent = new Dependent().DisposeDependenciesWhenDisposed(dependency1, dependency2);
        dependent.Dispose();
        Assert.IsTrue(dependency1.IsDisposed);
        Assert.IsTrue(dependency2.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeDependenciesWhenDisposedDeferredAsync()
    {
        var dependency1 = new Dependency();
        var dependency2 = new Dependency();
        var dependent = new Dependent().DisposeDependenciesWhenDisposed(TimeSpan.FromSeconds(0.25), dependency1, dependency2);
        var timeToDisposal = TimeToDisposalAsync(dependency1, dependency2);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency1.IsDisposed);
        Assert.IsTrue(dependency2.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeDependenciesWhenDisposedInvalidDeferredAsync() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency1 = new Dependency();
            var dependency2 = new Dependency();
            new Dependent().DisposeDependenciesWhenDisposed(TimeSpan.FromSeconds(-0.25), dependency1, dependency2);
        });

    [TestMethod]
    public void DisposeDependenciesWhenDisposedNullDependent() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => default(Dependent)!.DisposeDependenciesWhenDisposed(default(Dependency)!, default(Dependency)!));

    [TestMethod]
    public void DisposeDependenciesWhenDisposeNullDependencies() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dependent().DisposeDependenciesWhenDisposed(null!));

    [TestMethod]
    public void DisposeAsyncDependenciesWhenDisposed()
    {
        var dependency1 = new Dependency();
        var dependency2 = new Dependency();
        var dependent = new Dependent().DisposeAsyncDependenciesWhenDisposed(dependency1, dependency2);
        dependent.Dispose();
        while (!dependency1.IsDisposed)
        {
        }
        Assert.IsTrue(dependency1.IsDisposed);
        Assert.IsTrue(dependency2.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncDependenciesWhenDisposedDeferred()
    {
        var dependency1 = new Dependency();
        var dependency2 = new Dependency();
        var dependent = new Dependent().DisposeAsyncDependenciesWhenDisposed(TimeSpan.FromSeconds(0.25), dependency1, dependency2);
        var timeToDisposal = TimeToDisposalAsync(dependency1, dependency2);
        dependent.Dispose();
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.2), await timeToDisposal);
        Assert.IsTrue(dependency1.IsDisposed);
        Assert.IsTrue(dependency2.IsDisposed);
    }

    [TestMethod]
    public async Task DisposeAsyncDependenciesWhenDisposedInvalidDeferred() =>
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
        {
            var dependency1 = new Dependency();
            var dependency2 = new Dependency();
            new Dependent().DisposeAsyncDependenciesWhenDisposed(TimeSpan.FromSeconds(-0.25), dependency1, dependency2);
        });

    [TestMethod]
    public void DisposeAsyncDependenciesWhenDisposedNullDependent() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => default(Dependent)!.DisposeAsyncDependenciesWhenDisposed(default(Dependency)!, default(Dependency)!));

    [TestMethod]
    public void DisposeAsyncDependenciesWhenDisposeNullDependencies() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dependent().DisposeAsyncDependenciesWhenDisposed(null!));
}
