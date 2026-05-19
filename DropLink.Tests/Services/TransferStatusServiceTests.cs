using DropLink.Models;
using DropLink.Services;

namespace DropLink.Tests.Services;

[TestClass]
public sealed class TransferStatusServiceTests
{
    [TestMethod]
    public void SetStatus_WithStatus_StoresCurrentStatusAndRaisesEvent()
    {
        var service = new TransferStatusService();
        TransferStatus? raisedStatus = null;
        service.StatusChanged += (_, status) => raisedStatus = status;

        service.SetStatus(new TransferStatus(TransferState.Sharing, "Sharing."));

        Assert.AreEqual(TransferState.Sharing, service.Current.State);
        Assert.AreEqual("Sharing.", raisedStatus?.Message);
        Assert.IsNotNull(service.Current.Timestamp);
    }
}
