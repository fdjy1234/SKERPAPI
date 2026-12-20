using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Admin.Core.Security;

namespace SKERPAPI.Admin.Tests.Security;

[TestClass]
public class SettingsMaskerTests
{
    [TestMethod]
    public void SensitiveKey_IsMasked()
    {
        Assert.AreEqual("••••（已遮蔽）", SettingsMasker.Mask("Jwt:Secret", "abc123"));
    }

    [TestMethod]
    public void OrdinaryKey_IsShown()
    {
        Assert.AreEqual("60", SettingsMasker.Mask("Jwt:ExpiryMinutes", "60"));
    }

    [TestMethod]
    public void EmptyValue_IsReturnedAsIs()
    {
        Assert.AreEqual("", SettingsMasker.Mask("Jwt:Secret", ""));
    }
}
