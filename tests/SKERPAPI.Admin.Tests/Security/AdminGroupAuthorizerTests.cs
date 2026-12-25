using System.Security.Claims;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Admin.Core.Security;

namespace SKERPAPI.Admin.Tests.Security;

[TestClass]
public class AdminGroupAuthorizerTests
{
    [TestMethod]
    public void NullOrUnauthenticated_IsFalse()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        Assert.IsFalse(AdminGroupAuthorizer.IsInGroup(null, "S-1-5-21-1"));
        Assert.IsFalse(AdminGroupAuthorizer.IsInGroup(anonymous, "S-1-5-21-1"));
    }

    [TestMethod]
    public void MatchingGroupSid_IsTrue()
    {
        var identity = new ClaimsIdentity("Negotiate", ClaimTypes.Name, ClaimTypes.Role);
        identity.AddClaim(new Claim(ClaimTypes.GroupSid, "S-1-5-21-1-2-3-1001"));
        var user = new ClaimsPrincipal(identity);

        Assert.IsTrue(AdminGroupAuthorizer.IsInGroup(user, "s-1-5-21-1-2-3-1001"));
        Assert.IsFalse(AdminGroupAuthorizer.IsInGroup(user, "S-1-5-21-1-2-3-9999"));
    }

    [TestMethod]
    public void EmptyGroupSetting_IsFalse()
    {
        var identity = new ClaimsIdentity("Negotiate", ClaimTypes.Name, ClaimTypes.Role);
        identity.AddClaim(new Claim(ClaimTypes.GroupSid, "S-1-5-21-1-2-3-1001"));

        Assert.IsFalse(AdminGroupAuthorizer.IsInGroup(new ClaimsPrincipal(identity), ""));
    }
}
