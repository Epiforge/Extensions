namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A method, an operator or a property of the consumer's hands back the disposable structure a lambda made and gave it, which is one structure held twice, where two a lambda made apart are two though nothing tells them apart
/// </summary>
[TestClass]
public class StructuresHandedBack
{
    public sealed class Bag(params int[] values) :
        ObservableCollection<int>(values)
    {
        /// <summary>
        /// How many structures made of the bag are yet to be disposed of, by the number each make was given
        /// </summary>
        public List<int> Open { get; } = [];

        public int Made { get; private set; }

        public List<string> Wrongs { get; } = [];

        public int Make()
        {
            Open.Add(++Made);
            return Made;
        }

        public void Close(int make)
        {
            if (!Open.Remove(make))
                Wrongs.Add($"{make} was disposed of twice");
        }
    }

    /// <summary>
    /// A disposable structure each make of which takes a number of its own
    /// </summary>
    public readonly struct Odd(Bag bag) :
        IDisposable
    {
        readonly Bag bag = bag;
        readonly int make = bag.Make();

        public bool IsOpen =>
            bag.Open.Contains(make);

        public Odd Itself
        {
            [return: DisposeWhenDiscarded]
            get => this;
        }

        public void Dispose() =>
            bag?.Close(make);

        [return: DisposeWhenDiscarded]
        public Odd Same() =>
            this;

        public static Odd operator +(Odd x, int y) =>
            x;

        public static Odd operator -(Odd x) =>
            x;
    }

    /// <summary>
    /// A disposable structure which takes something of the bag by the bag alone, so that every make of it from one bag holds the same
    /// </summary>
    public readonly struct Lease :
        IDisposable
    {
        public Lease(Bag bag)
        {
            this.bag = bag;
            bag.Make();
        }

        readonly Bag bag;

        public Bag Bag =>
            bag;

        public void Dispose()
        {
            if (bag.Open.Count == 0)
                bag.Wrongs.Add("more were disposed of than were made");
            else
                bag.Open.RemoveAt(0);
        }
    }

    static object Box(Odd value) =>
        value;

    static Odd Echo(Odd value) =>
        value;

    static Odd Nullable(Odd? value) =>
        value!.Value;

    static Odd ByReference(in Odd value) =>
        value;

    static object Rebox(object value) =>
        (Odd)value;

    static IDisposable Second(int first, Odd value) =>
        value;

    static Odd Read(object value) =>
        (Odd)value;

    static IObservableCollectionQuery<Bag> Source(Bag bag, bool observesElementsDirectly)
    {
        var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
        options.AddConstructedTypeDisposal(typeof(Odd), typeof(Bag));
        options.AddConstructedTypeDisposal(typeof(Lease), typeof(Bag));
        return new CollectionObserver(new ExpressionObserver(options)).ObserveReadOnlyList(new ObservableRangeCollection<Bag>([bag]));
    }

    static Expression<Func<Bag, object>> Shape(string shape, Bag captured) =>
        shape switch
        {
            "boxed" => bag => Box(new Odd(bag)),
            "echoed" => bag => Echo(new Odd(bag)),
            "echoed twice" => bag => Box(Echo(new Odd(bag))),
            "as an object" => bag => Rebox(new Odd(bag)),
            "by reference" => bag => ByReference(new Odd(bag)),
            "nullable" => bag => Nullable(new Odd(bag)),
            "second argument" => bag => Second(bag.Count, new Odd(bag)),
            "in a branch" => bag => Box(bag.Count > 3 ? new Odd(bag) : Echo(new Odd(bag))),
            "operator" => bag => new Odd(bag) + 1,
            "unary operator" => bag => -new Odd(bag),
            "its own method" => bag => new Odd(bag).Same(),
            "its own property" => bag => new Odd(bag).Itself,
            "of what is captured" => bag => bag.Count > 0 ? Box(new Odd(captured)) : Box(new Odd(bag)),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

    static Expression<Func<Bag, object>> InAVariable()
    {
        var bag = Expression.Parameter(typeof(Bag), "bag");
        Expression<Func<Odd, object>> inner = value => Box(value);
        return Expression.Lambda<Func<Bag, object>>(Expression.Invoke(inner, Expression.New(typeof(Odd).GetConstructor([typeof(Bag)])!, bag)), bag);
    }

    static Expression<Func<Bag, object>> SharedAsAnArgument(Bag captured)
    {
        Expression<Func<Bag, object>> lambda = bag => Second(bag.Count, new Odd(captured));
        return lambda;
    }

    static void AssertEachIsDisposedOfOnce(bool observesElementsDirectly, Expression<Func<Bag, object>> selector, Bag made, Bag element)
    {
        using (var source = Source(element, observesElementsDirectly))
        using (var query = source.ObserveSelect(selector))
        {
            Assert.IsTrue(Read(query[0]).IsOpen);
            for (var i = 0; i < 4; ++i)
            {
                var before = made.Made;
                made.Add(i);
                Assert.IsTrue(made.Made > before, "the structure was not made again as its bag's contents changed");
                Assert.IsTrue(Read(query[0]).IsOpen, $"a disposed structure is published after change {i}");
            }
            if (!ReferenceEquals(made, element))
            {
                element.Add(0);
                Assert.IsTrue(Read(query[0]).IsOpen, "a disposed structure is published once another operand changed");
            }
        }
        Assert.AreEqual("", string.Join("; ", made.Wrongs));
        Assert.AreEqual(0, made.Open.Count, "a structure made was not disposed of once the query was");
    }

    /// <summary>
    /// The structure is disposed of once, and not while it is published
    /// </summary>
    [TestMethod]
    [DataRow("boxed", false)]
    [DataRow("boxed", true)]
    [DataRow("echoed", false)]
    [DataRow("echoed", true)]
    [DataRow("echoed twice", false)]
    [DataRow("echoed twice", true)]
    [DataRow("as an object", false)]
    [DataRow("as an object", true)]
    [DataRow("by reference", false)]
    [DataRow("by reference", true)]
    [DataRow("nullable", false)]
    [DataRow("nullable", true)]
    [DataRow("second argument", false)]
    [DataRow("second argument", true)]
    [DataRow("in a branch", false)]
    [DataRow("in a branch", true)]
    [DataRow("operator", false)]
    [DataRow("operator", true)]
    [DataRow("unary operator", false)]
    [DataRow("unary operator", true)]
    [DataRow("its own method", false)]
    [DataRow("its own method", true)]
    [DataRow("its own property", false)]
    [DataRow("its own property", true)]
    public void AStructureHandedBackIsDisposedOfOnce(string shape, bool observesElementsDirectly)
    {
        var bag = new Bag(1, 2);
        AssertEachIsDisposedOfOnce(observesElementsDirectly, Shape(shape, bag), bag, bag);
    }

    /// <summary>
    /// The structure is made of a bag the lambda captured, so that every element can share it, and is disposed of once, and not while it is published
    /// </summary>
    [TestMethod]
    [DataRow("of what is captured", false)]
    [DataRow("of what is captured", true)]
    [DataRow("shared as an argument", false)]
    [DataRow("shared as an argument", true)]
    public void AStructureMadeOfWhatIsCapturedAndHandedBackIsDisposedOfOnce(string shape, bool observesElementsDirectly)
    {
        var captured = new Bag(1, 2);
        AssertEachIsDisposedOfOnce(observesElementsDirectly, shape == "shared as an argument" ? SharedAsAnArgument(captured) : Shape(shape, captured), captured, new Bag(1, 2));
    }

    /// <summary>
    /// The structure is given to a lambda invoked within the lambda, which hands it to the method, and is disposed of once, and not while it is published
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStructureGivenToALambdaWhichHandsItBackIsDisposedOfOnce(bool observesElementsDirectly)
    {
        var bag = new Bag(1, 2);
        AssertEachIsDisposedOfOnce(observesElementsDirectly, InAVariable(), bag, bag);
    }

    /// <summary>
    /// Structures made apart are each disposed of though they hold the very same: two a lambda makes, and one a method makes of what the one it was given holds
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StructuresMadeApartAreEachDisposedOfThoughTheyHoldTheSame(bool observesElementsDirectly)
    {
        var bag = new Bag(1, 2);
        using (var source = Source(bag, observesElementsDirectly))
        using (var query = source.ObserveSelect(x => new { First = new Lease(x), Second = (object)Another(new Lease(x).Bag) }))
        {
            Assert.AreEqual(1, query.Count);
            bag.Add(3);
            Assert.AreEqual(1, query.Count);
        }
        Assert.AreEqual("", string.Join("; ", bag.Wrongs));
        Assert.AreEqual(0, bag.Open.Count, "a structure made was not disposed of once the query was");
    }

    static object Another(Bag bag) =>
        new Lease(bag);

    /// <summary>
    /// Each step of reading a place, making a structure or disposing of one which the test under way has done so far
    /// </summary>
    static readonly List<string> steps = [];

    public sealed class Place
    {
        public int Refused =>
            throw new FormatException($"{Yield("place")}");

        public int Value =>
            Take(5, "place");

        public Place Yield(string step)
        {
            steps.Add(step);
            return this;
        }
    }

    public readonly struct Kept(int number) :
        IDisposable
    {
        public int Number =>
            number;

        public void Dispose() =>
            steps.Add("disposed of");
    }

    static int Take(int number, string step)
    {
        steps.Add(step);
        return number;
    }

    static Kept After(in int place, Kept value) =>
        value;

    static Kept AfterWithReference(in int place, in Kept value) =>
        value;

    static Kept Before(Kept value, in int place) =>
        value;

    static Kept Between(in int first, Kept value, in int second) =>
        value;

    static Expression<Func<FaultsOfCarriedWork.Part, int>> AmongPlaces(string shape, Place place) =>
        shape switch
        {
            "after a property" => item => After(place.Value, new Kept(Take(3, "value"))).Number + item.Rank,
            "after a property of what a call yields" => item => After(place.Yield("call").Value, new Kept(Take(3, "value"))).Number + item.Rank,
            "after a value" => item => After(Take(0, "place"), new Kept(Take(3, "value"))).Number + item.Rank,
            "by reference after a property" => item => AfterWithReference(place.Value, new Kept(Take(3, "value"))).Number + item.Rank,
            "before a property" => item => Before(new Kept(Take(3, "value")), place.Value).Number + item.Rank,
            "between two properties" => item => Between(place.Value, new Kept(Take(3, "value")), place.Yield("call").Value).Number + item.Rank,
            "after a property which throws" => item => After(place.Refused, new Kept(Take(3, "value"))).Number + item.Rank,
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

    /// <summary>
    /// What a call nothing changes is given is evaluated in the order it is given, as the language has it, among properties read for parameters passed by reference too, and no further than the first which throws
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow("after a property", "place,value")]
    [DataRow("after a property of what a call yields", "call,place,value")]
    [DataRow("after a value", "place,value")]
    [DataRow("by reference after a property", "place,value")]
    [DataRow("before a property", "value,place")]
    [DataRow("between two properties", "place,value,call,place")]
    [DataRow("after a property which throws", "place")]
    public void WhatACallIsGivenIsEvaluatedInOrderAmongPlaces(string shape, string inOrder)
    {
        steps.Clear();
        var item = new FaultsOfCarriedWork.Part("item", 2);
        var lambda = AmongPlaces(shape, new());
        (int Result, Type? Threw) expected;
        try
        {
            expected = (lambda.Compile()(item), null);
        }
        catch (Exception ex)
        {
            expected = (0, ex.GetType());
        }
        Assert.AreEqual(inOrder, string.Join(",", steps), "the language has it otherwise");
        steps.Clear();
        using (var observed = new ExpressionObserver().Observe(lambda, item))
        {
            Assert.AreEqual(inOrder, string.Join(",", steps));
            Assert.AreEqual(expected.Threw, observed.Evaluation.Fault?.GetType(), $"{observed.Evaluation.Fault}");
            Assert.AreEqual(expected.Result, observed.Evaluation.Result);
        }
        Assert.AreEqual(expected.Threw is null ? $"{inOrder},disposed of" : inOrder, string.Join(",", steps));
    }
}
