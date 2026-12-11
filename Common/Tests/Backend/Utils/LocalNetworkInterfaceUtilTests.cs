using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Utils;
using System.Net;

namespace PasswordManagerLocal.Common.Tests.Backend.Utils;

[TestClass]
public sealed class LocalNetworkInterfaceUtilTests
{
    [TestMethod]
    [DataRow("192.168.10.2", true)]
    [DataRow("169.254.10.2", false)]
    [DataRow("127.0.0.1", false)]
    [DataRow("0.0.0.0", false)]
    [DataRow("255.255.255.255", false)]
    [DataRow("2001:db8::1", false)]
    public void IsUsableIpv4Unicast_PreservesLanAddressFiltering(string value, bool expected) =>
        Assert.AreEqual(expected, LocalNetworkInterfaceUtil.IsUsableIpv4Unicast(IPAddress.Parse(value)));
}
