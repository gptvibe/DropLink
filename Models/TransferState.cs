namespace DropLink.Models;

public enum TransferState
{
    Idle,
    Preparing,
    Sharing,
    Downloading,
    Completed,
    Expired,
    Stopped,
    Error,
}
