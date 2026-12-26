namespace Epiforge.Extensions.Components.Tests;

public class DynamicPropertyChangeNotifier
{
    public sealed class Tally :
        Components.DynamicPropertyChangeNotifier
    {
        static readonly PropertyChangedEventArgs propertyChangedEventArgs = new(nameof(Count));
        static readonly PropertyChangingEventArgs propertyChangingEventArgs = new(nameof(Count));

        int count;

        public int Count
        {
            get => count;
            set => SetBackedProperty(ref count, in value);
        }

        public int CountWithCachedEventArgs
        {
            get => count;
            set => SetBackedProperty(ref count, in value, propertyChangingEventArgs, propertyChangedEventArgs);
        }

        public int CountWithoutIn
        {
            get => count;
            set => SetBackedProperty(ref count, value);
        }

        public int CountWithoutInAndCachedEventArgs
        {
            get => count;
            set => SetBackedProperty(ref count, value, propertyChangingEventArgs, propertyChangedEventArgs);
        }
    }

    [Soak]
    [DataRow(nameof(Tally.Count))]
    [DataRow(nameof(Tally.CountWithCachedEventArgs))]
    [DataRow(nameof(Tally.CountWithoutIn))]
    [DataRow(nameof(Tally.CountWithoutInAndCachedEventArgs))]
    public void AHandlerAddedWhileAPropertyIsSetIsRaisedForTheChangeOrReadsTheNewValue(string property)
    {
        Action<Tally, int> write = property switch
        {
            nameof(Tally.CountWithCachedEventArgs) => (tally, count) => tally.CountWithCachedEventArgs = count,
            nameof(Tally.CountWithoutIn) => (tally, count) => tally.CountWithoutIn = count,
            nameof(Tally.CountWithoutInAndCachedEventArgs) => (tally, count) => tally.CountWithoutInAndCachedEventArgs = count,
            _ => (tally, count) => tally.Count = count
        };
        var tallies = new Tally[64];
        for (var i = 0; i < tallies.Length; ++i)
            tallies[i] = new();
        Assert.AreEqual(0, HandlersAddedDuringChanges.Missed(tallies, tally => tally.Count, write), "a property changed after a handler was added and the property read, and the handler was not raised for it");
    }
}
