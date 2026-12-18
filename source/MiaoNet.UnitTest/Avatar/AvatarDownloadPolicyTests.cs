using System.Net;
using MiaoNet.ClientShared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class AvatarDownloadPolicyTests
{
    [TestMethod]
    public void AllowsOnlyCredentialFreeHttpsUris()
    {
        Assert.IsTrue(AvatarDownloadPolicy.IsAllowedUri(new Uri("https://cdn.example/avatar.png")));
        Assert.IsFalse(AvatarDownloadPolicy.IsAllowedUri(new Uri("http://cdn.example/avatar.png")));
        Assert.IsFalse(AvatarDownloadPolicy.IsAllowedUri(new Uri("https://user:password@cdn.example/avatar.png")));
        Assert.IsFalse(AvatarDownloadPolicy.IsAllowedUri(new Uri("file:///avatar.png")));
        Assert.IsFalse(AvatarDownloadPolicy.IsAllowedUri(new Uri("/avatar.png", UriKind.Relative)));
    }

    [TestMethod]
    [DataRow("0.1.2.3")]
    [DataRow("10.0.0.1")]
    [DataRow("100.64.0.1")]
    [DataRow("127.0.0.1")]
    [DataRow("169.254.1.1")]
    [DataRow("172.16.0.1")]
    [DataRow("192.168.1.1")]
    [DataRow("168.63.129.16")]
    [DataRow("192.0.0.1")]
    [DataRow("192.0.2.1")]
    [DataRow("192.31.196.1")]
    [DataRow("192.52.193.1")]
    [DataRow("192.175.48.1")]
    [DataRow("198.51.100.1")]
    [DataRow("203.0.113.1")]
    [DataRow("192.88.99.1")]
    [DataRow("224.0.0.1")]
    [DataRow("::1")]
    [DataRow("fc00::1")]
    [DataRow("fe80::1")]
    [DataRow("ff02::1")]
    [DataRow("2001:db8::1")]
    [DataRow("2001::1")]
    [DataRow("2001:2::1")]
    [DataRow("2001:3::1")]
    [DataRow("2001:4:112::1")]
    [DataRow("2001:10::1")]
    [DataRow("2001:20::1")]
    [DataRow("2001:30::1")]
    [DataRow("2001:1ff::1")]
    [DataRow("2002::1")]
    [DataRow("2620:4f:8000::1")]
    [DataRow("3fff::1")]
    [DataRow("5f00::1")]
    [DataRow("4000::1")]
    [DataRow("255.255.255.255")]
    public void RejectsReservedOrPrivateAddresses(string text)
        => Assert.IsFalse(AvatarDownloadPolicy.IsPublicAddress(IPAddress.Parse(text)));

    [TestMethod]
    [DataRow("1.1.1.1")]
    [DataRow("8.8.8.8")]
    [DataRow("2606:4700:4700::1111")]
    [DataRow("2001:4860:4860::8888")]
    public void AllowsPublicAddresses(string text)
        => Assert.IsTrue(AvatarDownloadPolicy.IsPublicAddress(IPAddress.Parse(text)));

    [TestMethod]
    public void RejectsIpv4MappedPrivateAddresses()
        => Assert.IsFalse(AvatarDownloadPolicy.IsPublicAddress(IPAddress.Parse("::ffff:10.0.0.1")));

    [TestMethod]
    public void RejectsPrivateIpv4MappedIpv6Address()
        => Assert.IsFalse(AvatarDownloadPolicy.IsPublicAddress(IPAddress.Parse("::ffff:127.0.0.1")));

    [TestMethod]
    public void AcceptsPngHeaderOnlyWithinDimensionLimit()
    {
        Assert.IsTrue(AvatarDownloadPolicy.HasSupportedPngHeader(CreatePng(2048, 2048)));
        Assert.IsFalse(AvatarDownloadPolicy.HasSupportedPngHeader(CreatePng(2049, 1)));
        Assert.IsFalse(AvatarDownloadPolicy.HasSupportedPngHeader(CreatePng(0, 1)));
        Assert.IsFalse(AvatarDownloadPolicy.HasSupportedPngHeader("not a png"u8));
    }

    private static byte[] CreatePng(int width, int height)
    {
        byte[] data = new byte[24];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(data, 0);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20, 4), height);
        return data;
    }
}
