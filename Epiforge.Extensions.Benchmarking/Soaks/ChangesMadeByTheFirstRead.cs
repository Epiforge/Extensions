namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

public partial class ChangesMadeByTheFirstRead
{
    /// <summary>
    /// Another thread changes the source without pause while queries are built over it, one after another; it is held between one build and the next only for what was built to be compared with what it left
    /// </summary>
    [Soak]
    [Timeout(120000)]
    [DataRow("filter", false)]
    [DataRow("filter", true)]
    [DataRow("aggregate", false)]
    [DataRow("conversion", false)]
    public void QueriesBuiltWhileAnotherThreadChangesTheSourceWithoutPauseHoldWhatTheSourceMakes(string kind, bool observesElementsDirectly)
    {
        const int builds = 200;
        var list = new ObservableCollection<Item>(Enumerable.Range(0, 20).Select(number => new Item($"{number}", number)));
        var dictionary = new ObservableDictionary<int, Item>(list.ToDictionary(item => item.Weight));
        var observer = Observer(observesElementsDirectly);
        using var listQuery = observer.ObserveReadOnlyList(list);
        using var dictionaryQuery = observer.ObserveReadOnlyDictionary(dictionary);
        using var isToPause = new SemaphoreSlim(0);
        using var paused = new SemaphoreSlim(0);
        using var resumed = new SemaphoreSlim(0);
        using var stopping = new CancellationTokenSource();
        ExceptionDispatchInfo? thrown = null;
        var writes = 0;
        var writer = new Thread(() =>
        {
            try
            {
                for (var number = 20; !stopping.IsCancellationRequested; ++number)
                {
                    var item = new Item($"{number}", number);
                    if (kind == "conversion")
                    {
                        dictionary.Remove(number - 20);
                        dictionary.Add(number, item);
                    }
                    else
                    {
                        list.RemoveAt(0);
                        list.Add(item);
                    }
                    Volatile.Write(ref writes, writes + 1);
                    if (isToPause.Wait(0))
                    {
                        paused.Release();
                        if (!resumed.Wait(TimeSpan.FromSeconds(30)))
                            throw new TimeoutException("the test never let the writer go on");
                    }
                }
            }
            catch (Exception ex)
            {
                thrown = ExceptionDispatchInfo.Capture(ex);
                paused.Release();
            }
        }) { IsBackground = true };
        writer.Start();
        try
        {
            for (var build = 0; build < builds; ++build)
            {
                using var query = kind switch
                {
                    "filter" => (IDisposable)listQuery.ObserveWhere(item => item.Value % 2 == 0),
                    "aggregate" => listQuery.ObserveAggregate(() => 0, (total, item) => total + item.Weight, total => total),
                    _ => dictionaryQuery.ObserveCast<object>()
                };
                isToPause.Release();
                Assert.IsTrue(paused.Wait(TimeSpan.FromSeconds(30)), "the writer never paused");
                thrown?.Throw();
                var (made, held) = query switch
                {
                    IObservableCollectionQuery<Item> filter => (Described(list.Where(item => item.Weight % 2 == 0)), Described(filter)),
                    IObservableScalarQuery<int> aggregate => ($"{list.Sum(item => item.Weight)}", Described(aggregate)),
                    _ => (DescribedPairs(dictionary), DescribedPairs(((IObservableDictionaryQuery<int, object>)query).Keys.Select(key => new KeyValuePair<int, object>(key, ((IObservableDictionaryQuery<int, object>)query)[key]))))
                };
                Assert.AreEqual(made, held, $"build {build} does not hold what the source makes");
                resumed.Release();
            }
        }
        finally
        {
            stopping.Cancel();
            resumed.Release();
        }
        Assert.IsTrue(writer.Join(TimeSpan.FromSeconds(30)), "the writer never stopped");
        thrown?.Throw();
        Assert.IsTrue(writes > builds, "the source was not changed between builds, so this row does not try what it is for");
    }
}
