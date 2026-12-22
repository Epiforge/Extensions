namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A projection of a dictionary announces each change of its count to a subscriber listening only for the count, while another thread adds and removes a handler of its changes
/// </summary>
/// <remarks>
/// Whether anything listened for the projection's changes was read after a change was made, so that a handler added between the two left the count never announced
/// </remarks>
[TestClass]
public class CountOfADictionaryProjectionWhileAHandlerIsAdded
{
    public sealed class Ranked(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    const int changes = 500_000;

    [TestMethod]
    [DataRow("source", "collection")]
    [DataRow("source", "dictionary")]
    [DataRow("source", "boxed dictionary")]
    [DataRow("element", "collection")]
    [DataRow("element", "dictionary")]
    [DataRow("element", "boxed dictionary")]
    [DataRow("reset", "collection")]
    [DataRow("reset", "dictionary")]
    [DataRow("reset", "boxed dictionary")]
    public void ACountListenerSeesEveryChangeWhileAnotherThreadTogglesAHandler(string changed, string listenedFor)
    {
        var first = new Ranked(1);
        var source = new ObservableDictionary<int, Ranked>
        {
            [1] = first,
            [2] = new(2)
        };
        var withoutTheFirst = new Dictionary<int, Ranked>
        {
            [2] = source[2]
        };
        var withBoth = new Dictionary<int, Ranked>(source);
        using var sourceQuery = ElementObservation.Observer(false).ObserveReadOnlyDictionary(source);
        using var query = sourceQuery.ObserveSelect((key, value) => value.Rank, (key, value) => key);
        var announced = query.Count;
        ((INotifyPropertyChanged)query).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(query.Count))
                announced = query.Count;
        };
        NotifyCollectionChangedEventHandler collectionHandler = (_, _) => { };
        EventHandler<NotifyDictionaryChangedEventArgs<int, int>> dictionaryHandler = (_, _) => { };
        EventHandler<NotifyDictionaryChangedEventArgs<object?, object?>> boxedDictionaryHandler = (_, _) => { };
        Action toggle = listenedFor switch
        {
            "collection" => () =>
            {
                ((INotifyCollectionChanged)query).CollectionChanged += collectionHandler;
                ((INotifyCollectionChanged)query).CollectionChanged -= collectionHandler;
            },
            "dictionary" => () =>
            {
                ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged += dictionaryHandler;
                ((INotifyDictionaryChanged<int, int>)query).DictionaryChanged -= dictionaryHandler;
            },
            _ => () =>
            {
                ((INotifyDictionaryChanged)query).DictionaryChanged += boxedDictionaryHandler;
                ((INotifyDictionaryChanged)query).DictionaryChanged -= boxedDictionaryHandler;
            }
        };
        var stop = false;
        var toggles = 0L;
        var toggler = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                toggle();
                Interlocked.Increment(ref toggles);
            }
        })
        {
            IsBackground = true
        };
        toggler.Start();
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => Interlocked.Read(ref toggles) > 0, 30_000), "no handler was added or removed before the first change");
            for (var change = 0; change < changes; ++change)
            {
                if (changed == "element")
                    first.Rank = change % 2 == 0 ? 2 : 1;
                else if (changed == "reset")
                    source.Reset(change % 2 == 0 ? withoutTheFirst : withBoth);
                else if (change % 2 == 0)
                    source.Remove(1);
                else
                    source.Add(1, first);
                Assert.AreEqual(change % 2 == 0 ? 1 : 2, query.Count);
                Assert.AreEqual(query.Count, announced, $"the count change {change} left was not announced");
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            toggler.Join();
        }
    }
}
