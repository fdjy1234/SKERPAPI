using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Admin.Core.Security;

namespace SKERPAPI.Admin.Tests.Security;

[TestClass]
public class ApiKeyGeneratorTests
{
    [TestMethod]
    public void Generate_ReturnsLowercaseHex64()
    {
        var key = ApiKeyGenerator.Generate();

        Assert.AreEqual(64, key.PlainKey.Length);
        Assert.IsTrue(key.PlainKey.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'));
    }

    [TestMethod]
    public void Generate_HashMatchesPlainKey()
    {
        var key = ApiKeyGenerator.Generate();

        CollectionAssert.AreEqual(ApiKeyGenerator.Hash(key.PlainKey), key.KeyHash);
        Assert.AreEqual(32, key.KeyHash.Length);
    }

    [TestMethod]
    public void Generate_ProducesDifferentKeys()
    {
        Assert.AreNotEqual(ApiKeyGenerator.Generate().PlainKey, ApiKeyGenerator.Generate().PlainKey);
    }

    [TestMethod]
    public void Hash_MatchesKnownSha256()
    {
        var hex = Convert.ToHexString(ApiKeyGenerator.Hash("abc")).ToLowerInvariant();

        Assert.AreEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hex);
    }
}
