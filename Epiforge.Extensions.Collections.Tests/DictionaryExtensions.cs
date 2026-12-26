namespace Epiforge.Extensions.Collections.Tests;

[TestClass]
public class DictionaryExtensions
{
    [TestMethod]
    public void GetOrAdd()
    {
        var dictionary = new Dictionary<string, string>();
        var value = dictionary.GetOrAdd("key", key => "value");
        Assert.AreEqual("value", value);
        Assert.AreEqual("value", dictionary["key"]);
    }

    [TestMethod]
    public void GetOrAddExisting()
    {
        var dictionary = new Dictionary<string, string> { { "key", "value" } };
        var value = dictionary.GetOrAdd("key", key => "other value");
        Assert.AreEqual("value", value);
        Assert.AreEqual("value", dictionary["key"]);
    }

    [TestMethod]
    public void GetOrAddWithNullDictionary() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ((IDictionary<string, string>)null!).GetOrAdd("key", key => "value"));

    [TestMethod]
    public void GetOrAddWithNullValueFactory() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dictionary<string, string>().GetOrAdd("key", null!));

    [TestMethod]
    public void NonGenericGetOrAdd()
    {
        var dictionary = new Dictionary<string, string>();
        var value = ((IDictionary)dictionary).GetOrAdd("key", key => "value");
        Assert.AreEqual("value", value);
        Assert.AreEqual("value", dictionary["key"]);
    }

    [TestMethod]
    public void NonGenericGetOrAddExisting()
    {
        var dictionary = new Dictionary<string, string> { { "key", "value" } };
        var value = ((IDictionary)dictionary).GetOrAdd("key", key => "other value");
        Assert.AreEqual("value", value);
        Assert.AreEqual("value", dictionary["key"]);
    }

    [TestMethod]
    public void NonGenericGetOrAddWithNullDictionary() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ((IDictionary)null!).GetOrAdd("key", key => "value"));

    [TestMethod]
    public void NonGenericGetOrAddWithNullValueFactory() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ((IDictionary)new Dictionary<string, string>()).GetOrAdd("key", null!));

    [TestMethod]
    public void NonGenericTryRemove()
    {
        var dictionary = new Dictionary<string, string> { { "key", "value" } };
        var removed = ((IDictionary)dictionary).TryRemove("key", out var value);
        Assert.IsTrue(removed);
        Assert.AreEqual("value", value);
    }

    [TestMethod]
    public void NonGenericTryRemoveNotFound()
    {
        var dictionary = new Dictionary<string, string> { { "key", "value" } };
        var removed = ((IDictionary)dictionary).TryRemove("other key", out var value);
        Assert.IsFalse(removed);
        Assert.IsNull(value);
    }

    [TestMethod]
    public void NonGenericTryRemoveWithNullDictionary() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ((IDictionary)null!).TryRemove("key", out _));

    [TestMethod]
    public void NonGenericTryRemoveWithNullKey() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ((IDictionary)new Dictionary<string, string>()).TryRemove(null!, out _));

    [TestMethod]
    public void TryRemove()
    {
        var dictionary = new Dictionary<string, string> { { "key", "value" } };
        var removed = dictionary.TryRemove("key", out var value);
        Assert.IsTrue(removed);
        Assert.AreEqual("value", value);
    }

    [TestMethod]
    public void TryRemoveNotFound()
    {
        var dictionary = new Dictionary<string, string> { { "key", "value" } };
        var removed = dictionary.TryRemove("other key", out var value);
        Assert.IsFalse(removed);
        Assert.IsNull(value);
    }

    [TestMethod]
    public void TryRemoveWithNullDictionary() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ((IDictionary<string, string>)null!).TryRemove("key", out _));

    [TestMethod]
    public void TryRemoveWithNullKey() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new Dictionary<string, string>().TryRemove(null!, out _));
}
