using DropLink.Services;

namespace DropLink.Tests.Services;

[TestClass]
public sealed class QRCodeServiceTests
{
    [TestMethod]
    public void GeneratePng_WithPayload_ReturnsPngBytes()
    {
        var service = new QRCodeService();

        var bytes = service.GeneratePng("http://192.168.1.8:54780/d/token");

        Assert.IsGreaterThan(8, bytes.Length);
        CollectionAssert.AreEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
    }
}
