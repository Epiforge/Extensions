namespace Epiforge.Extensions.Collections.Tests;

[TestClass]
public class WritingALogChangesNothing
{
    /// <summary>
    /// A logger which writes what it is given as loggers do, or fails
    /// </summary>
    sealed class Written(string fails) :
        Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) =>
            fails is "asked" ? throw new InvalidOperationException("the logger failed") : true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _ = fails is "writing" ? throw new InvalidOperationException("the logger failed") : formatter(state, exception);
    }

    /// <summary>
    /// What cannot say what it is
    /// </summary>
    sealed class Nameless :
        IComparable<Nameless>
    {
        public int CompareTo(Nameless? other) =>
            0;

        public override string ToString() =>
            throw new InvalidOperationException("this has no name");
    }

    static string Seen(string kind, Microsoft.Extensions.Logging.ILogger? logger)
    {
        var heard = new List<string>();
        void Do(Action action)
        {
            try
            {
                action();
                heard.Add("done");
            }
            catch (Exception ex)
            {
                heard.Add($"threw {ex.GetType().Name}");
            }
        }
        if (kind == nameof(ObservableRangeCollection<Nameless>))
        {
            ObservableRangeCollection<Nameless?> collection = logger is null ? new() : new(logger);
            collection.CollectionChanged += (sender, e) => heard.Add($"collection {e.Action}");
            Do(() => collection.AddRange([new(), null]));
            Do(() => collection[0] = new());
            Do(() => collection.Move(0, 1));
            Do(() => collection.RemoveAt(0));
            Do(collection.Clear);
            return string.Join(", ", heard.Append($"{collection.Count}"));
        }
        IDictionary<Nameless, Nameless> dictionary = kind switch
        {
            nameof(ObservableConcurrentDictionary<Nameless, Nameless>) => logger is null ? new ObservableConcurrentDictionary<Nameless, Nameless>() : new ObservableConcurrentDictionary<Nameless, Nameless>(logger),
            nameof(ObservableDictionary<Nameless, Nameless>) => logger is null ? new ObservableDictionary<Nameless, Nameless>() : new ObservableDictionary<Nameless, Nameless>(logger),
            nameof(ObservableSortedDictionary<Nameless, Nameless>) => logger is null ? new ObservableSortedDictionary<Nameless, Nameless>() : new ObservableSortedDictionary<Nameless, Nameless>(logger),
            nameof(NullableKeyDictionary<Nameless, Nameless>) => logger is null ? new NullableKeyDictionary<Nameless, Nameless>() : new NullableKeyDictionary<Nameless, Nameless>(logger),
            _ => logger is null ? new NullableKeySortedDictionary<Nameless, Nameless>() : new NullableKeySortedDictionary<Nameless, Nameless>(logger)
        };
        if (dictionary is INotifyCollectionChanged collectionNotifier)
            collectionNotifier.CollectionChanged += (sender, e) => heard.Add($"collection {e.Action}");
        if (dictionary is INotifyDictionaryChanged<Nameless, Nameless> dictionaryNotifier)
            dictionaryNotifier.DictionaryChanged += (sender, e) => heard.Add($"dictionary {e.Action}");
        if (dictionary is INotifyPropertyChanged propertyNotifier)
            propertyNotifier.PropertyChanged += (sender, e) => heard.Add($"property {e.PropertyName}");
        var key = new Nameless();
        Do(() => dictionary.Add(key, new()));
        Do(() => heard.Add($"holds it {dictionary.ContainsKey(key)} {dictionary.TryGetValue(key, out _)}"));
        Do(() => dictionary[key] = new());
        Do(() => dictionary.Remove(key));
        Do(() => dictionary[key] = new());
        Do(dictionary.Clear);
        return string.Join(", ", heard.Append($"{dictionary.Count}"));
    }

    public static IEnumerable<object?[]> Watched =>
        from kind in new[] { nameof(ObservableRangeCollection<Nameless>), nameof(ObservableConcurrentDictionary<Nameless, Nameless>), nameof(ObservableDictionary<Nameless, Nameless>), nameof(ObservableSortedDictionary<Nameless, Nameless>), nameof(NullableKeyDictionary<Nameless, Nameless>), nameof(NullableKeySortedDictionary<Nameless, Nameless>) }
        from fails in new[] { "nothing", "writing", "asked" }
        select new object?[] { kind, fails };

    /// <summary>
    /// A collection changes and announces its changes the same whether or not anything is written of them, though what it holds cannot say what it is or the logger fails
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Watched))]
    public void ForACollection(string kind, string fails)
    {
        var unwritten = Seen(kind, null);
        Assert.IsFalse(unwritten.Contains("threw"), unwritten);
        Assert.AreEqual(unwritten, Seen(kind, new Written(fails)));
    }
}
