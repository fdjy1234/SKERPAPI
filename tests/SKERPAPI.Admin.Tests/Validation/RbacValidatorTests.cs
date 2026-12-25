using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Admin.Core.Validation;

namespace SKERPAPI.Admin.Tests.Validation;

[TestClass]
public class RbacValidatorTests
{
    [TestMethod]
    [DataRow("client-aoi", true)]
    [DataRow("a b", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void ClientId_Validation(string? value, bool expected) =>
        Assert.AreEqual(expected, RbacValidator.IsValidClientId(value));

    [TestMethod]
    public void ClientId_SixtyFiveCharsIsInvalid() =>
        Assert.IsFalse(RbacValidator.IsValidClientId(new string('a', 65)));

    [TestMethod]
    [DataRow("aoi:inspection:execute", true)]
    [DataRow("aoi:*:*", true)]
    [DataRow("aoi:inspection", false)]
    [DataRow("AOI:x:y", false)]
    [DataRow("a:b:c:d", false)]
    public void PermissionCode_Validation(string value, bool expected) =>
        Assert.AreEqual(expected, RbacValidator.IsValidPermissionCode(value));

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(3650, true)]
    [DataRow(-1, false)]
    [DataRow(3651, false)]
    public void ExpiryDays_Validation(int days, bool expected) =>
        Assert.AreEqual(expected, RbacValidator.IsValidExpiryDays(days));
}
