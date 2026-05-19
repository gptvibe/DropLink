using System;
using DropLink.Models;

namespace DropLink.Services;

public interface ITransferStatusService
{
    event EventHandler<TransferStatus>? StatusChanged;

    TransferStatus Current { get; }

    void SetStatus(TransferStatus status);
}

public sealed class TransferStatusService : ITransferStatusService
{
    private readonly object _gate = new();
    private TransferStatus _current = new(TransferState.Idle, "Ready.");

    public event EventHandler<TransferStatus>? StatusChanged;

    public TransferStatus Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void SetStatus(TransferStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        lock (_gate)
        {
            _current = status with { Timestamp = status.Timestamp ?? DateTimeOffset.Now };
        }

        StatusChanged?.Invoke(this, Current);
    }
}
