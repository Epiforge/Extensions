namespace Epiforge.Extensions.Collections.Tests.ObjectModel;

/// <summary>
/// A range which repeats a key, by the comparer of the dictionary it is given to, is refused before anything of the dictionary is changed or announced
/// </summary>
[TestClass]
public class ObservableDictionaryRepeatedKeys
{
    static IEnumerable<KeyValuePair<string, int>> Lazily(IEnumerable<KeyValuePair<string, int>> pairs)
    {
        foreach (var pair in pairs)
            yield return pair;
    }

    static IObservableRangeDictionary<string, int> Create(bool isSorted, StringComparer comparer) =>
        isSorted ? new ObservableSortedDictionary<string, int>(comparer) : new ObservableDictionary<string, int>(comparer);

    static List<string> Listen(IObservableRangeDictionary<string, int> dictionary)
    {
        var announcements = new List<string>();
        ((INotifyPropertyChanging)dictionary).PropertyChanging += (_, e) => announcements.Add($"changing {e.PropertyName}");
        ((INotifyPropertyChanged)dictionary).PropertyChanged += (_, e) => announcements.Add($"changed {e.PropertyName}");
        ((INotifyCollectionChanged)dictionary).CollectionChanged += (_, e) => announcements.Add($"collection {e.Action}");
        ((INotifyDictionaryChanged<string, int>)dictionary).DictionaryChanged += (_, e) => announcements.Add($"dictionary {e.Action}");
        ((INotifyDictionaryChanged)dictionary).DictionaryChanged += (_, e) => announcements.Add($"boxed {e.Action}");
        return announcements;
    }

    static KeyValuePair<string, int>[] Pairs(string keys) =>
        [..keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((key, index) => new KeyValuePair<string, int>(key, index + 100))];

    static string Show(IEnumerable<KeyValuePair<string, int>> pairs) =>
        string.Join(" ", pairs.Select(pair => $"{pair.Key}={pair.Value}"));

    static void AssertRefused(bool isSorted, StringComparer comparer, Action<IObservableRangeDictionary<string, int>> change)
    {
        var dictionary = Create(isSorted, comparer);
        dictionary.AddRange(Pairs("x y z"));
        var before = Show(dictionary);
        var announcements = Listen(dictionary);
        ArgumentException? refusal = null;
        try
        {
            change(dictionary);
        }
        catch (ArgumentException ex)
        {
            refusal = ex;
        }
        Assert.IsNotNull(refusal, "the range was not refused");
        Assert.AreEqual(before, Show(dictionary), "the refused range changed the dictionary");
        Assert.AreEqual(string.Empty, string.Join(", ", announcements), "the refused range was announced");
    }

    [TestMethod]
    [DataRow(false, "a a")]
    [DataRow(false, "a b c a")]
    [DataRow(false, "a b A")]
    [DataRow(true, "a a")]
    [DataRow(true, "a b c a")]
    [DataRow(true, "a b A")]
    public void AddRangeOfAListIsRefused(bool isSorted, string keys) =>
        AssertRefused(isSorted, StringComparer.OrdinalIgnoreCase, dictionary => dictionary.AddRange((IReadOnlyList<KeyValuePair<string, int>>)Pairs(keys)));

    [TestMethod]
    [DataRow(false, "a a")]
    [DataRow(false, "a b A")]
    [DataRow(true, "a a")]
    [DataRow(true, "a b A")]
    public void AddRangeOfASequenceIsRefused(bool isSorted, string keys) =>
        AssertRefused(isSorted, StringComparer.OrdinalIgnoreCase, dictionary => dictionary.AddRange(Lazily(Pairs(keys))));

    [TestMethod]
    [DataRow(false, "x", "a a")]
    [DataRow(false, "x", "x X")]
    [DataRow(false, "x y", "a A")]
    [DataRow(false, "x y", "y b Y")]
    [DataRow(false, "absent", "a A")]
    [DataRow(false, "", "a A")]
    [DataRow(true, "x", "a a")]
    [DataRow(true, "x", "x X")]
    [DataRow(true, "x y", "a A")]
    [DataRow(true, "x y", "y b Y")]
    [DataRow(true, "absent", "a A")]
    [DataRow(true, "", "a A")]
    public void ReplaceRangeRemovingKeysIsRefusedWithThemInPlace(bool isSorted, string removeKeys, string newKeys)
    {
        AssertRefused(isSorted, StringComparer.OrdinalIgnoreCase, dictionary => dictionary.ReplaceRange(removeKeys.Split(' ', StringSplitOptions.RemoveEmptyEntries), Pairs(newKeys)));
        AssertRefused(isSorted, StringComparer.OrdinalIgnoreCase, dictionary => dictionary.ReplaceRange(removeKeys.Split(' ', StringSplitOptions.RemoveEmptyEntries), Lazily(Pairs(newKeys))));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void KeysTheComparerTellsApartAreAccepted(bool isSorted)
    {
        var dictionary = Create(isSorted, StringComparer.Ordinal);
        dictionary.AddRange(Pairs("a A"));
        dictionary.AddRange(Lazily(Pairs("b B")));
        dictionary.ReplaceRange(["a", "b"], Pairs("c C"));
        Assert.AreEqual("A=101 B=101 C=101 c=100", Show(dictionary.OrderBy(pair => pair.Key, StringComparer.Ordinal)));
    }

    /// <summary>
    /// Replacing the values of keys the dictionary holds adds none, so a key given twice is accepted, and its last value kept
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReplaceRangeOfValuesKeepsTheLastOfAKey(bool isSorted)
    {
        var dictionary = Create(isSorted, StringComparer.OrdinalIgnoreCase);
        dictionary.AddRange(Pairs("x y"));
        var announcements = Listen(dictionary);
        dictionary.ReplaceRange([new("x", 1), new("y", 2), new("X", 3)]);
        Assert.AreEqual("x=3 y=2", Show(dictionary));
        Assert.AreEqual(1, announcements.Count(announcement => announcement is "dictionary Replace"));
    }

    /// <summary>
    /// A sequence is read once, so that what is added is what was found fit to add, whatever it would yield if read again
    /// </summary>
    [TestMethod]
    [DataRow(false, 2)]
    [DataRow(false, 3)]
    [DataRow(false, 4)]
    [DataRow(true, 2)]
    [DataRow(true, 3)]
    [DataRow(true, 4)]
    public void ReplaceRangeAddsWhatItFoundFitToAdd(bool isSorted, int repeatingRead)
    {
        var dictionary = Create(isSorted, StringComparer.OrdinalIgnoreCase);
        dictionary.AddRange(Pairs("x y"));
        var announcements = new List<string>();
        ((INotifyDictionaryChanged<string, int>)dictionary).DictionaryChanged += (_, e) => announcements.Add($"{Show(e.OldItems)} to {Show(e.NewItems)}");
        var reads = 0;
        IEnumerable<KeyValuePair<string, int>> shifting()
        {
            ++reads;
            yield return new("a", reads);
            yield return new(reads == repeatingRead ? "A" : "b", reads);
        }
        dictionary.ReplaceRange(["x"], shifting());
        Assert.AreEqual("a=1 b=1 y=101", Show(dictionary.OrderBy(pair => pair.Key, StringComparer.Ordinal)));
        Assert.AreEqual("x=100 to a=1 b=1", announcements.Single());
        Assert.AreEqual(1, reads);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReplaceRangeAddsWhatASequenceReadingTheDictionaryYieldedAtFirst(bool isSorted)
    {
        var dictionary = Create(isSorted, StringComparer.OrdinalIgnoreCase);
        dictionary.AddRange(Pairs("x y"));
        dictionary.ReplaceRange(["x"], dictionary.Where(pair => pair.Key is "x").Select(pair => new KeyValuePair<string, int>("a", pair.Value)));
        Assert.AreEqual("a=100 y=101", Show(dictionary.OrderBy(pair => pair.Key, StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReplaceRangeOfValuesReplacesWhatItFoundHeld(bool isSorted)
    {
        var dictionary = Create(isSorted, StringComparer.OrdinalIgnoreCase);
        dictionary.AddRange(Pairs("x y"));
        var announcements = new List<string>();
        ((INotifyDictionaryChanged<string, int>)dictionary).DictionaryChanged += (_, e) => announcements.Add($"{Show(e.OldItems)} to {Show(e.NewItems)}");
        var reads = 0;
        IEnumerable<KeyValuePair<string, int>> shifting()
        {
            yield return new(++reads is 1 ? "x" : "a", reads);
        }
        dictionary.ReplaceRange(shifting());
        Assert.AreEqual("x=1 y=101", Show(dictionary));
        Assert.AreEqual("x=100 to x=1", announcements.Single());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneKeyWhichCannotBeOrderedOrRepeatedIsAccepted(bool isSorted)
    {
        IObservableRangeDictionary<object, int> dictionary = isSorted ? new ObservableSortedDictionary<object, int>() : new ObservableDictionary<object, int>();
        var key = new object();
        dictionary.AddRange([new(key, 1)]);
        Assert.AreEqual(1, ((IReadOnlyCollection<KeyValuePair<object, int>>)dictionary).Count);
    }

    /// <summary>
    /// Ranges of every shape either change the dictionary as they would a plain one, or are refused, leaving it as it was
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RandomRangesChangeAllOrNothing(bool isSorted)
    {
        var refused = 0;
        var accepted = 0;
        for (var seed = 0; seed < 40; ++seed)
        {
            var random = new Random(seed);
            var dictionary = Create(isSorted, StringComparer.OrdinalIgnoreCase);
            var model = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var announcements = Listen(dictionary);
            string[] keys(int most) =>
                [..Enumerable.Range(0, random.Next(most + 1)).Select(_ => "aAbBcCdDeEfFgGhH"[random.Next(16)].ToString())];
            for (var step = 0; step < 100; ++step)
            {
                var context = $"seed {seed}, step {step}";
                var removing = random.Next(2) is 0 ? null : keys(3);
                var adding = keys(4).Select(key => new KeyValuePair<string, int>(key, random.Next(1000))).ToArray();
                var range = random.Next(2) is 0 ? adding : Lazily(adding);
                var expected = new Dictionary<string, int>(model, StringComparer.OrdinalIgnoreCase);
                foreach (var key in removing ?? [])
                    expected.Remove(key);
                var isRefusalExpected = adding.Any(pair => !expected.TryAdd(pair.Key, pair.Value));
                announcements.Clear();
                var isRefused = false;
                try
                {
                    if (removing is null)
                        dictionary.AddRange(range);
                    else
                        dictionary.ReplaceRange(removing, range);
                }
                catch (ArgumentException)
                {
                    isRefused = true;
                }
                Assert.AreEqual(isRefusalExpected, isRefused, context);
                if (isRefused)
                {
                    ++refused;
                    Assert.AreEqual(0, announcements.Count, $"{context}: the refused range was announced");
                }
                else
                {
                    ++accepted;
                    model = expected;
                }
                Assert.AreEqual(Show(model.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)), Show(dictionary.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)), context);
            }
        }
        Assert.IsTrue(refused > 100 && accepted > 100, $"{refused} refused, {accepted} accepted");
    }
}
