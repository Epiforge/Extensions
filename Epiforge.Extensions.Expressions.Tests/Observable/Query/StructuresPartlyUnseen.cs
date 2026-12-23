namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Structures some of whose fields a program compiled ahead of time may leave unseen are told apart by their own equality as well, and none is where every field is seen; no row here is compiled so, so none shows what such a program would do without it
/// </summary>
[TestClass]
public class StructuresPartlyUnseen
{
    /// <summary>
    /// A disposable structure which refuses to be compared or hashed
    /// </summary>
    public readonly struct Incomparable(int value) :
        IDisposable
    {
        public int Value { get; } = value;

        public void Dispose()
        {
        }

        public override bool Equals(object? obj) =>
            throw new NotSupportedException();

        public override int GetHashCode() =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// A disposable structure equal to any other of its kind, whose comparison waits, or throws an interrupt of its own each time until it has been asked too often
    /// </summary>
    public readonly struct Interruptible(bool throwsEachTime) :
        IDisposable
    {
        public const int TooOften = 1000;

        [ThreadStatic]
        public static int Asked;

        public void Dispose()
        {
        }

        public override bool Equals(object? obj)
        {
            if (++Asked > TooOften)
                return true;
            if (throwsEachTime)
                throw new ThreadInterruptedException();
            Thread.Sleep(1);
            return obj is Interruptible;
        }

        public override int GetHashCode() =>
            0;
    }

    static bool AreEqual(bool throwsEachTime, bool interrupts)
    {
        var (x, y) = (new Interruptible(throwsEachTime), new Interruptible(throwsEachTime));
        if (interrupts)
            Thread.CurrentThread.Interrupt();
        return (bool)Ask("AreEqual", x, y)!;
    }

    static int CountInterruptsDue()
    {
        var due = 0;
        for (var i = 0; i < 3; ++i)
            try
            {
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException)
            {
                ++due;
            }
        return due;
    }

    static object? Ask(string method, params object[] values) =>
        typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.MadeInstance")!.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic, [.. values.Select(_ => typeof(object))])!.Invoke(null, values);

    /// <summary>
    /// The fields of a <see cref="DictionaryEntry"/> are named among those trimming is to keep
    /// </summary>
    [TestMethod]
    public void TheFieldsOfADictionaryEntryAreKept()
    {
        var kept = typeof(ExpressionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.StructureFields")!.GetMethod("Of", BindingFlags.Static | BindingFlags.NonPublic)!.GetCustomAttributes<DynamicDependencyAttribute>();
        Assert.AreEqual(0, typeof(DictionaryEntry).GetFields(BindingFlags.Instance | BindingFlags.Public).Length, "a public field would not be kept");
        Assert.IsTrue(kept.Any(dependency => dependency.Type == typeof(DictionaryEntry) && dependency.MemberTypes.HasFlag(DynamicallyAccessedMemberTypes.NonPublicFields)), "the fields are not kept");
    }

    /// <summary>
    /// Where every field is seen, structures are told apart by them alone, whether or not the runtime can generate code, and their own equality and hashing are never asked
    /// </summary>
    [TestMethod]
    public void AStructureWhoseFieldsAreAllSeenIsNotAskedForItsEquality()
    {
        Assert.AreEqual(true, Ask("IsSame", new Incomparable(1), new Incomparable(1)), "its equality was asked");
        Assert.AreEqual(false, Ask("IsSame", new Incomparable(1), new Incomparable(2)));
        Assert.AreEqual((17 * 31) + 1, Ask("HashCodeOf", new Incomparable(1)), "its hashing was asked");
    }

    /// <summary>
    /// A structure asked for its equality is asked once more past an interrupt, which the thread is owed once, and is taken for another where a second comes, rather than being asked for ever
    /// </summary>
    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public void AnInterruptedEqualityIsAskedOnceMore(bool throwsEachTime, bool areEqual)
    {
        var (asked, due) = (0, 0);
        bool? found = null;
        var thread = new Thread(() =>
        {
            Interruptible.Asked = 0;
            try
            {
                using var observation = new ExpressionObserver().Observe(() => AreEqual(throwsEachTime, !throwsEachTime));
                found = observation.Evaluation.Result;
            }
            catch (ThreadInterruptedException)
            {
                ++due;
            }
            asked = Interruptible.Asked;
            due += CountInterruptsDue();
        });
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.AreEqual(2, asked);
        Assert.AreEqual(areEqual, found);
        Assert.AreEqual(1, due);
    }
}
