using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DropLink.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;

namespace DropLink.Services;

public interface ILocalServerService : IAsyncDisposable
{
    FileShareSession? CurrentSession { get; }

    Task<FileShareSession> StartAsync(
        string filePath,
        IPAddress lanAddress,
        bool oneTimeDownload,
        TimeSpan duration,
        CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);
}

public sealed class LocalServerService : ILocalServerService
{
    private const int PreferredPort = 54780;
    private const int MaxPortAttempts = 40;
    private const int TokenByteLength = 32;

    private static readonly FileExtensionContentTypeProvider ContentTypeProvider = new();

    private readonly ITransferStatusService _statusService;
    private readonly SemaphoreSlim _sessionGate = new(1, 1);
    private WebApplication? _app;
    private CancellationTokenSource? _expiryCancellation;
    private int _activeDownloads;

    public LocalServerService(ITransferStatusService statusService)
    {
        _statusService = statusService;
    }

    public FileShareSession? CurrentSession { get; private set; }

    public async Task<FileShareSession> StartAsync(
        string filePath,
        IPAddress lanAddress,
        bool oneTimeDownload,
        TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(lanAddress);

        var file = new FileInfo(filePath);
        if (!file.Exists)
        {
            throw new FileNotFoundException("The selected file no longer exists.", filePath);
        }

        await _sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync(null, cancellationToken).ConfigureAwait(false);
            _statusService.SetStatus(new TransferStatus(TransferState.Preparing, "Preparing local share..."));

            Exception? lastBindException = null;
            for (var attempt = 0; attempt < MaxPortAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var port = PreferredPort + attempt;
                var session = CreateSession(file, lanAddress, port, oneTimeDownload, duration);
                var app = BuildApplication(session);

                try
                {
                    await app.StartAsync(cancellationToken).ConfigureAwait(false);

                    _app = app;
                    CurrentSession = session;
                    _activeDownloads = 0;
                    StartExpiryMonitor(session);

                    var message = attempt == 0
                        ? "Sharing on the local network."
                        : string.Create(
                            CultureInfo.CurrentCulture,
                            $"Port {PreferredPort} was busy, so DropLink is sharing on port {port}.");

                    _statusService.SetStatus(new TransferStatus(TransferState.Sharing, message));
                    return session;
                }
                catch (Exception ex) when (IsAddressInUse(ex))
                {
                    lastBindException = ex;
                    await app.DisposeAsync().ConfigureAwait(false);
                }
            }

            throw new IOException("No available local sharing port was found.", lastBindException);
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync(
                new TransferStatus(TransferState.Stopped, "Sharing stopped."),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _sessionGate.Dispose();
    }

    private static FileShareSession CreateSession(
        FileInfo file,
        IPAddress lanAddress,
        int port,
        bool oneTimeDownload,
        TimeSpan duration)
    {
        var now = DateTimeOffset.Now;
        var contentType = ContentTypeProvider.TryGetContentType(file.Name, out var detectedType)
            ? detectedType
            : "application/octet-stream";

        return new FileShareSession(
            file.FullName,
            file.Name,
            file.Length,
            contentType,
            lanAddress,
            port,
            CreateToken(),
            now,
            now.Add(duration),
            oneTimeDownload);
    }

    private static string CreateToken()
    {
        Span<byte> bytes = stackalloc byte[TokenByteLength];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace("+", "-", StringComparison.Ordinal)
            .Replace("/", "_", StringComparison.Ordinal);
    }

    private WebApplication BuildApplication(FileShareSession session)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(LocalServerService).Assembly.GetName().Name,
        });

        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(options =>
        {
            options.Listen(session.LanAddress, session.Port);
        });

        var app = builder.Build();
        app.MapGet("/", () => Results.Redirect($"/d/{session.Token}"));
        app.MapGet("/d/{token}", (HttpContext context, string token) => HandleDownloadAsync(context, session, token));
        return app;
    }

    private async Task HandleDownloadAsync(HttpContext context, FileShareSession session, string token)
    {
        context.Response.Headers.CacheControl = "no-store";

        if (!string.Equals(token, session.Token, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsync("Download link not found.", context.RequestAborted).ConfigureAwait(false);
            return;
        }

        if (session.IsExpired(DateTimeOffset.Now))
        {
            _statusService.SetStatus(new TransferStatus(TransferState.Expired, "Sharing expired."));
            context.Response.StatusCode = StatusCodes.Status410Gone;
            await context.Response.WriteAsync("This DropLink share has expired.", context.RequestAborted).ConfigureAwait(false);
            return;
        }

        if (session.IsConsumed)
        {
            context.Response.StatusCode = StatusCodes.Status410Gone;
            await context.Response.WriteAsync("This one-time DropLink link has already been used.", context.RequestAborted).ConfigureAwait(false);
            return;
        }

        if (Interlocked.CompareExchange(ref _activeDownloads, 1, 0) != 0)
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsync("A download is already in progress.", context.RequestAborted).ConfigureAwait(false);
            return;
        }

        try
        {
            var file = new FileInfo(session.FilePath);
            if (!file.Exists)
            {
                _statusService.SetStatus(new TransferStatus(TransferState.Error, "The file was moved or deleted."));
                context.Response.StatusCode = StatusCodes.Status410Gone;
                await context.Response.WriteAsync("The shared file is no longer available.", context.RequestAborted).ConfigureAwait(false);
                return;
            }

            await SendFileAsync(context, session, file).ConfigureAwait(false);
            session.MarkCompleted();
            var message = session.OneTimeDownload
                ? "Download completed. One-time link is now used."
                : "Download completed.";
            _statusService.SetStatus(new TransferStatus(TransferState.Completed, message, file.Length, file.Length));
        }
        catch (OperationCanceledException)
        {
            _statusService.SetStatus(new TransferStatus(TransferState.Error, "Download was interrupted."));
        }
        catch (IOException)
        {
            _statusService.SetStatus(new TransferStatus(TransferState.Error, "The file could not be read during transfer."));
        }
        finally
        {
            Interlocked.Exchange(ref _activeDownloads, 0);
        }
    }

    private async Task SendFileAsync(HttpContext context, FileShareSession session, FileInfo file)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = session.ContentType;
        context.Response.ContentLength = file.Length;
        context.Response.Headers.ContentDisposition = BuildContentDisposition(session.FileName);

        _statusService.SetStatus(new TransferStatus(TransferState.Downloading, "Downloading...", 0, file.Length));

        await using var stream = new FileStream(
            file.FullName,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 128,
            useAsync: true);

        var buffer = ArrayPool<byte>.Shared.Rent(1024 * 128);
        var lastStatusAt = DateTimeOffset.MinValue;
        long transferred = 0;

        try
        {
            while (true)
            {
                var read = await stream.ReadAsync(buffer, context.RequestAborted).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted).ConfigureAwait(false);
                transferred += read;

                if (DateTimeOffset.Now - lastStatusAt > TimeSpan.FromMilliseconds(250))
                {
                    lastStatusAt = DateTimeOffset.Now;
                    _statusService.SetStatus(new TransferStatus(
                        TransferState.Downloading,
                        $"Downloading {FormatBytes(transferred)} of {FormatBytes(file.Length)}...",
                        transferred,
                        file.Length));
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static string BuildContentDisposition(string fileName)
    {
        var asciiName = fileName.Replace("\"", string.Empty, StringComparison.Ordinal);
        var encodedName = Uri.EscapeDataString(fileName);
        return $"attachment; filename=\"{asciiName}\"; filename*=UTF-8''{encodedName}";
    }

    private static bool IsAddressInUse(Exception ex) =>
        ex is AddressInUseException ||
        ex is IOException { InnerException: AddressInUseException } ||
        ex is IOException { InnerException: SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse } } ||
        ex.InnerException is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse };

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)bytes;
        var unit = 0;

        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.CurrentCulture, $"{size:0.#} {units[unit]}");
    }

    private void StartExpiryMonitor(FileShareSession session)
    {
        _expiryCancellation?.Cancel();
        _expiryCancellation?.Dispose();
        _expiryCancellation = new CancellationTokenSource();
        var token = _expiryCancellation.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                var delay = session.ExpiresAt - DateTimeOffset.Now;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, token).ConfigureAwait(false);
                }

                if (!token.IsCancellationRequested)
                {
                    await _sessionGate.WaitAsync(token).ConfigureAwait(false);
                    try
                    {
                        if (ReferenceEquals(CurrentSession, session))
                        {
                            await StopCoreAsync(
                                new TransferStatus(TransferState.Expired, "Sharing expired."),
                                CancellationToken.None).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        _sessionGate.Release();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, token);
    }

    private async Task StopCoreAsync(TransferStatus? finalStatus, CancellationToken cancellationToken)
    {
        _expiryCancellation?.Cancel();
        _expiryCancellation?.Dispose();
        _expiryCancellation = null;

        if (_app is not null)
        {
            await _app.StopAsync(cancellationToken).ConfigureAwait(false);
            await _app.DisposeAsync().ConfigureAwait(false);
            _app = null;
        }

        CurrentSession = null;
        _activeDownloads = 0;

        if (finalStatus is not null)
        {
            _statusService.SetStatus(finalStatus);
        }
    }
}
