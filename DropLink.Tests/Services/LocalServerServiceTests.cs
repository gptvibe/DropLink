using System.Net;
using DropLink.Models;
using DropLink.Services;

namespace DropLink.Tests.Services;

[TestClass]
public sealed class LocalServerServiceTests
{
    [TestMethod]
    public async Task StartAsync_WithValidFile_ServesSelectedFileBehindToken()
    {
        var filePath = CreateTemporaryFile("hello from DropLink");
        var statusService = new TransferStatusService();
        await using var server = new LocalServerService(statusService);

        var session = await server.StartAsync(
            filePath,
            IPAddress.Loopback,
            oneTimeDownload: false,
            TimeSpan.FromMinutes(1));

        using var client = new HttpClient();
        var wrongTokenResponse = await client.GetAsync($"http://{session.LanAddress}:{session.Port}/d/wrong");
        var content = await client.GetStringAsync(session.DownloadUrl);

        Assert.AreEqual(HttpStatusCode.NotFound, wrongTokenResponse.StatusCode);
        Assert.AreEqual("hello from DropLink", content);
        Assert.AreEqual(TransferState.Completed, statusService.Current.State);
    }

    [TestMethod]
    public async Task StartAsync_WithOneTimeDownload_RejectsSecondDownload()
    {
        var filePath = CreateTemporaryFile("one time");
        await using var server = new LocalServerService(new TransferStatusService());
        var session = await server.StartAsync(
            filePath,
            IPAddress.Loopback,
            oneTimeDownload: true,
            TimeSpan.FromMinutes(1));

        using var client = new HttpClient();
        var first = await client.GetAsync(session.DownloadUrl);
        var second = await client.GetAsync(session.DownloadUrl);

        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.Gone, second.StatusCode);
    }

    [TestMethod]
    public async Task StartAsync_WithMissingFile_ThrowsFileNotFoundException()
    {
        await using var server = new LocalServerService(new TransferStatusService());

        try
        {
            await server.StartAsync(
                Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.missing"),
                IPAddress.Loopback,
                oneTimeDownload: false,
                TimeSpan.FromMinutes(1));
        }
        catch (FileNotFoundException)
        {
            return;
        }

        Assert.Fail("Missing files should not start a sharing session.");
    }

    private static string CreateTemporaryFile(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"droplink-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, content);
        return path;
    }
}
