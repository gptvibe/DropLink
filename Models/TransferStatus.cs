using System;

namespace DropLink.Models;

public sealed record TransferStatus(
    TransferState State,
    string Message,
    long BytesTransferred = 0,
    long? TotalBytes = null,
    DateTimeOffset? Timestamp = null)
{
    public double? Progress =>
        TotalBytes is > 0
            ? Math.Clamp((double)BytesTransferred / TotalBytes.Value, 0, 1)
            : null;
}
