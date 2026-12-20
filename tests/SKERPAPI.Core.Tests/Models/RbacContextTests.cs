using Microsoft.VisualStudio.TestTools.UnitTesting;
using SKERPAPI.Core.Models;

namespace SKERPAPI.Core.Tests.Models
{
    [TestClass]
    public class RbacContextTests
    {
        [TestMethod]
        [DataRow("aoi:inspection:execute", "aoi:inspection:execute", true)]
        [DataRow("AOI:Inspection:Execute", "aoi:inspection:execute", true)]
        [DataRow("aoi:*:*", "aoi:inspection:execute", true)]
        [DataRow("aoi:*:query", "aoi:device:query", true)]
        [DataRow("*:*:*", "car:vehicle:create", true)]
        [DataRow("aoi:*:query", "aoi:inspection:execute", false)]
        [DataRow("aoi:*:*", "car:vehicle:query", false)]
        [DataRow("aoi:*", "aoi:inspection:execute", false)]
        [DataRow("*", "aoi:inspection:execute", false)]
        [DataRow("aoi:*:*", "", false)]
        [DataRow("aoi:*:*", null, false)]
        public void HasPermission_MatchesExactlyOrByWildcardSegment(string granted, string required, bool expected)
        {
            var context = new RbacContext { IsRegistered = true, Permissions = new[] { granted } };

            Assert.AreEqual(expected, context.HasPermission(required));
        }
    }
}
