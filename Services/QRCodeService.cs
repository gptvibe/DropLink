using System;
using QRCoder;

namespace DropLink.Services;

public interface IQRCodeService
{
    byte[] GeneratePng(string payload);
}

public sealed class QRCodeService : IQRCodeService
{
    public byte[] GeneratePng(string payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        var qrCode = new PngByteQRCode(data);
        return qrCode.GetGraphic(12);
    }
}
