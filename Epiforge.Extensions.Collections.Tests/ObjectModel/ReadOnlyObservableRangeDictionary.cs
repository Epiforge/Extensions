namespace Epiforge.Extensions.Collections.Tests.ObjectModel;

[TestClass]
public class ReadOnlyObservableRangeDictionary
{
    [TestMethod]
    public void CollectionChanged()
    {
        var dictionary = new ObservableDictionary<string, string>();
        var readOnlyDictionary = new ReadOnlyObservableRangeDictionary<string, string>(dictionary);
        var collectionChanged = false;
        readOnlyDictionary.CollectionChanged += (sender, e) => collectionChanged = true;
        dictionary.Add("key", "value");
        Assert.IsTrue(collectionChanged);
    }

    [TestMethod]
    public void DisposeUnsubscribesFromCollectionChanged()
    {
        var dictionary = new ObservableDictionary<string, string>();
        var readOnlyDictionary = new ReadOnlyObservableRangeDictionary<string, string>(dictionary);
        var collectionChanges = 0;
        readOnlyDictionary.CollectionChanged += (sender, e) => ++collectionChanges;
        dictionary.Add("key", "value");
        Assert.AreEqual(1, collectionChanges);
        readOnlyDictionary.Dispose();
        dictionary.Add("otherKey", "otherValue");
        Assert.AreEqual(1, collectionChanges);
    }

    [TestMethod]
    public void DisposeUnsubscribesFromDictionaryChanged()
    {
        var dictionary = new ObservableDictionary<string, string>();
        var readOnlyDictionary = new ReadOnlyObservableRangeDictionary<string, string>(dictionary);
        var dictionaryChanges = 0;
        readOnlyDictionary.DictionaryChanged += (sender, e) => ++dictionaryChanges;
        dictionary.Add("key", "value");
        Assert.AreEqual(1, dictionaryChanges);
        readOnlyDictionary.Dispose();
        dictionary.Add("otherKey", "otherValue");
        Assert.AreEqual(1, dictionaryChanges);
    }

    [TestMethod]
    public void IsNotAnObservableRangeDictionary() =>
        Assert.IsFalse(new ReadOnlyObservableRangeDictionary<string, string>(new ObservableDictionary<string, string>()) is IObservableRangeDictionary<string, string>);

    [TestMethod]
    public void NonGenericDictionaryChanged()
    {
        var dictionary = new ObservableDictionary<string, string>();
        var readOnlyDictionary = new ReadOnlyObservableRangeDictionary<string, string>(dictionary);
        var dictionaryChanged = false;
        void handler(object? sender, NotifyDictionaryChangedEventArgs<object?, object?> e) =>
            dictionaryChanged = true;
        ((INotifyDictionaryChanged)readOnlyDictionary).DictionaryChanged += handler;
        dictionary.Add("key", "value");
        Assert.IsTrue(dictionaryChanged);
        ((INotifyDictionaryChanged)readOnlyDictionary).DictionaryChanged -= handler;
    }

    [TestMethod]
    public void WrapsAReadOnlyObservableRangeDictionary()
    {
        var dictionary = new ObservableDictionary<string, string>();
        using var inner = new ReadOnlyObservableRangeDictionary<string, string>(dictionary);
        using var outer = new ReadOnlyObservableRangeDictionary<string, string>(inner);
        var collectionChanged = false;
        outer.CollectionChanged += (sender, e) => collectionChanged = true;
        dictionary.Add("key", "value");
        Assert.IsTrue(collectionChanged);
        Assert.AreEqual("value", outer["key"]);
    }

    /// <summary>
    /// What the wrapped dictionary announces of its properties the wrapper announces as well, each before the changes the wrapped dictionary tells of after it, and with the wrapper already reading as it will once the change is over
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnnouncesPropertiesAsTheWrappedDictionaryDoes(bool isSorted)
    {
        IObservableRangeDictionary<string, string> dictionary = isSorted ? new ObservableSortedDictionary<string, string>() : new ObservableDictionary<string, string>();
        using var wrapper = new ReadOnlyObservableRangeDictionary<string, string>(dictionary);
        using var outer = new ReadOnlyObservableRangeDictionary<string, string>(wrapper);
        var ofDictionary = Follow(dictionary);
        var ofWrapper = Follow(wrapper);
        var ofOuter = Follow(outer);
        dictionary.Add("key", "value");
        dictionary.AddRange(new Dictionary<string, string> { ["second"] = "2", ["third"] = "3" });
        ((IDictionary<string, string>)dictionary)["key"] = "other";
        dictionary.Remove("key");
        dictionary.Reset(new Dictionary<string, string> { ["fourth"] = "4", ["fifth"] = "5" });
        dictionary.Clear();
        CollectionAssert.Contains(ofDictionary, "Count of 1");
        CollectionAssert.Contains(ofDictionary, "Item[] of 1");
        CollectionAssert.AreEqual(ofDictionary, ofWrapper);
        CollectionAssert.AreEqual(ofDictionary, ofOuter);
    }

    [TestMethod]
    public void DisposeUnsubscribesFromPropertyChanged()
    {
        var dictionary = new ObservableDictionary<string, string>();
        var readOnlyDictionary = new ReadOnlyObservableRangeDictionary<string, string>(dictionary);
        var announcements = Follow(readOnlyDictionary);
        dictionary.Add("key", "value");
        CollectionAssert.Contains(announcements, "Count of 1");
        announcements.Clear();
        readOnlyDictionary.Dispose();
        dictionary.Add("otherKey", "otherValue");
        Assert.AreEqual(0, announcements.Count);
    }

    static List<string> Follow(IReadOnlyObservableRangeDictionary<string, string> dictionary)
    {
        var announcements = new List<string>();
        dictionary.PropertyChanged += (sender, e) => announcements.Add($"{e.PropertyName} of {dictionary.Count}{(ReferenceEquals(sender, dictionary) ? "" : ", told by another")}");
        dictionary.CollectionChanged += (sender, e) => announcements.Add($"collection {e.Action} at {dictionary.Count}");
        ((INotifyDictionaryChanged<string, string>)dictionary).DictionaryChanged += (sender, e) => announcements.Add($"dictionary {e.Action} at {dictionary.Count}");
        return announcements;
    }
}
