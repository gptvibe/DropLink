using System;
using System.Net;
using DropLink.Models;

namespace DropLink.Tests.Models;

[TestClass]
public sealed class FileShareSessionTests
{
    [TestMethod]
    public void DownloadUrl_WithSession_UsesTokenizedDownloadRoute()
    {
        var session = CreateSession("/secret/report.pdf");

        StringAssert.StartsWith(session.DownloadUrl, "http://192.168.1.8:54780/d/");
        StringAssert.Contains(session.DownloadUrl, "token");
        Assert.IsFalse(session.DownloadUrl.Contains(session.FilePath, StringComparison.Ordinal));
    }

    [TestMethod]
    public void IsExpired_BeforeExpiry_ReturnsFalse()
    {
        var session = CreateSession("report.pdf");

        Assert.IsFalse(session.IsExpired(DateTimeOffset.Now));
    }

    [TestMethod]
    public void MarkCompleted_WithOneTimeDownload_MarksSessionConsumed()
    {
        var session = CreateSession("report.pdf", oneTimeDownload: true);

        session.MarkCompleted();

        Assert.IsTrue(session.IsConsumed);
    }

    private static FileShareSession CreateSession(string path, bool oneTimeDownload = false)
    {
        var now = DateTimeOffset.Now;
        return new FileShareSession(
            path,
            "report.pdf",
            42,
            "application/pdf",
            IPAddress.Parse("192.168.1.8"),
            54780,
            "token",
            now,
            now.AddMinutes(10),
            oneTimeDownload);
    }
}
