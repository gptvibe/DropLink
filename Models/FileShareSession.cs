using System;
using System.Net;

namespace DropLink.Models;

public sealed class FileShareSession
{
    public FileShareSession(
        string filePath,
        string fileName,
        long fileSize,
        string contentType,
        IPAddress lanAddress,
        int port,
        string token,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        bool oneTimeDownload)
    {
        FilePath = filePath;
        FileName = fileName;
        FileSize = fileSize;
        ContentType = contentType;
        LanAddress = lanAddress;
        Port = port;
        Token = token;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        OneTimeDownload = oneTimeDownload;
    }

    public string FilePath { get; }

    public string FileName { get; }

    public long FileSize { get; }

    public string ContentType { get; }

    public IPAddress LanAddress { get; }

    public int Port { get; }

    public string Token { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    public bool OneTimeDownload { get; }

    public int CompletedDownloads { get; private set; }

    public string DownloadUrl => $"http://{LanAddress}:{Port}/d/{Token}";

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool IsConsumed => OneTimeDownload && CompletedDownloads > 0;

    public void MarkCompleted() => CompletedDownloads++;
}
