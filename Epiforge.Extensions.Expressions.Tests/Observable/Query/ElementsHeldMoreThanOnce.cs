namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// What a projection making an object of each element makes for an element its source holds more than once
/// </summary>
[TestClass]
public class ElementsHeldMoreThanOnce
{
    public sealed class Person(string name) :
        PropertyChangeNotifier
    {
        string name = name;

        public string Name
        {
            get => name;
            set => SetBackedProperty(ref name, in value);
        }
    }

    public sealed class Row(string name)
    {
        public string Name { get; } = name;
    }

    /// <summary>
    /// A projection observing each element makes an object for each place an element holds, as it is built, as another place comes to hold the element, and as the element changes
    /// </summary>
    [TestMethod]
    public void AProjectionObservingEachElementMakesAnObjectForEachPlace()
    {
        var (person, source, query) = Project(false);
        Assert.AreNotSame(query[0], query[1], "the places the element held as the projection was built hold one object");
        source.Add(person);
        Assert.AreEqual(3, query.Distinct(ReferenceEqualityComparer.Instance).Count(), "a place which came to hold the element holds an object another place holds");
        person.Name = "Bridget";
        Assert.AreEqual("Bridget, Bridget, Bridget", string.Join(", ", query.Select(row => row.Name)));
        Assert.AreEqual(3, query.Distinct(ReferenceEqualityComparer.Instance).Count(), "two places hold one object once the element changed");
        query.Dispose();
    }

    /// <summary>
    /// A projection observing its elements itself evaluates an element once for every place it holds, so that each holds the one object made of it, as it is built, as another place comes to hold the element, and as the element changes
    /// </summary>
    [TestMethod]
    public void AProjectionObservingItsElementsItselfMakesOneObjectForEveryPlace()
    {
        var (person, source, query) = Project(true);
        Assert.AreSame(query[0], query[1], "the places the element held as the projection was built hold two objects");
        source.Add(person);
        Assert.AreEqual(1, query.Distinct(ReferenceEqualityComparer.Instance).Count(), "a place which came to hold the element holds an object of its own");
        person.Name = "Bridget";
        Assert.AreEqual("Bridget, Bridget, Bridget", string.Join(", ", query.Select(row => row.Name)));
        Assert.AreEqual(1, query.Distinct(ReferenceEqualityComparer.Instance).Count(), "two places hold objects of their own once the element changed");
        query.Dispose();
    }

    static (Person Person, ObservableRangeCollection<Person> Source, IObservableCollectionQuery<Row> Query) Project(bool observesElementsDirectly)
    {
        var person = new Person("Ben");
        var source = new ObservableRangeCollection<Person>([person, person]);
        var observer = new CollectionObserver(new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly }));
        var query = observer.ObserveReadOnlyList(source).ObserveSelect(each => new Row(each.Name));
        ElementObservation.AssertObserves(query, observesElementsDirectly);
        return (person, source, query);
    }
}
