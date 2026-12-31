namespace Epiforge.Extensions.Expressions.Tests;

/// <summary>
/// Several queries hear one element, and some leave while the others have yet to hear what it says, or right after
/// </summary>
[TestClass]
public class OthersHearThoughOneLeaves
{
    readonly CollectionObserver observer = new();
    readonly Racer racer = new();

    IObservableCollectionQuery<Racer> Slow()
    {
        using var all = observer.ObserveReadOnlyList(new ObservableCollection<Racer> { racer });
        return all.ObserveWhere(one => one.Minutes > 5);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(40)]
    public void WhoeverLeaves(int count)
    {
        for (var leaver = 0; leaver < count; ++leaver)
            for (var hearer = 0; hearer < count; ++hearer)
            {
                racer.Minutes = 0;
                var those = Enumerable.Range(0, count).Select(_ => Slow()).ToList();
                var leaving = those[leaver];
                those[hearer].CollectionChanged += (_, _) => leaving.Dispose();
                racer.Minutes = 9;
                Assert.AreEqual(count - 1, those.Count(one => one != leaving && one.Count == 1), $"{leaver} left as {hearer} heard");
                racer.Minutes = 1;
                Assert.IsTrue(those.All(one => one == leaving || one.Count == 0), $"{leaver} left as {hearer} heard, and then another change");
                using (var another = Slow())
                {
                    racer.Minutes = 8;
                    Assert.HasCount(1, another);
                    Assert.IsTrue(those.All(one => one == leaving || one.Count == 1), $"{leaver} left as {hearer} heard, and then another came");
                }
                foreach (var one in those)
                    one.Dispose();
                Assert.AreEqual(0, observer.QueriesHeld);
                Assert.IsFalse(racer.IsHeard);
            }
    }

    sealed class Racer :
        INotifyPropertyChanged
    {
        internal bool IsHeard =>
            PropertyChanged is not null;

        public int Minutes
        {
            get;
            set
            {
                if (field == value)
                    return;
                field = value;
                PropertyChanged?.Invoke(this, new(nameof(Minutes)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
