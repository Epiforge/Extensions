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
    /// A disposable structure whose equality finds what it is told to, or throws
    /// </summary>
    public readonly struct Answering(bool? answer) :
        IDisposable
    {
        public void Dispose()
        {
        }

        public override bool Equals(object? obj) =>
            answer ?? throw new NotSupportedException();

        public override int GetHashCode() =>
            0;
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
    /// Structures told apart by their own equality are the same where it finds them equal, and are taken for two where it does not and where it throws
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(null, false)]
    public void StructuresAreTheSameWhereTheirOwnEqualityFindsThemSoAndTwoWhereItThrows(bool? answer, bool areSame) =>
        Assert.AreEqual(areSame, Ask("AreEqual", new Answering(answer), new Answering(answer)));
}
