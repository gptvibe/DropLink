using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DropLink.Models;
using DropLink.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace DropLink.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan ShareDuration = TimeSpan.FromMinutes(10);

    private readonly INetworkService _networkService;
    private readonly ILocalServerService _localServerService;
    private readonly IQRCodeService _qrCodeService;
    private readonly IClipboardService _clipboardService;
    private readonly ITransferStatusService _transferStatusService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _expiryTimer;

    private bool _isSharing;

    private bool _hasSelectedFile;

    private bool _oneTimeDownload = true;

    private string _fileName = "No file selected";

    private string _fileSize = "-";

    private string _fileType = "-";

    private string _downloadUrl = string.Empty;

    private string _networkAddress = "Waiting for a file";

    private string _transferStatus = "Ready.";

    private string _expiryText = "Not sharing";

    private string _problemHint = "Keep both devices on the same Wi-Fi. If Windows Firewall appears, allow DropLink on private networks.";

    private BitmapImage? _qrCodeImage;

    private FileShareSession? _currentSession;

    public MainViewModel(
        INetworkService networkService,
        ILocalServerService localServerService,
        IQRCodeService qrCodeService,
        IClipboardService clipboardService,
        ITransferStatusService transferStatusService,
        DispatcherQueue dispatcherQueue)
    {
        _networkService = networkService;
        _localServerService = localServerService;
        _qrCodeService = qrCodeService;
        _clipboardService = clipboardService;
        _transferStatusService = transferStatusService;
        _dispatcherQueue = dispatcherQueue;
        _transferStatusService.StatusChanged += OnTransferStatusChanged;

        _expiryTimer = _dispatcherQueue.CreateTimer();
        _expiryTimer.Interval = TimeSpan.FromSeconds(1);
        _expiryTimer.Tick += OnExpiryTimerTick;
    }

    public bool HasNoSelectedFile => !HasSelectedFile;

    public bool CanStopSharing => IsSharing;

    public Visibility SelectedFileVisibility => HasSelectedFile ? Visibility.Visible : Visibility.Collapsed;

    public Visibility NoSelectedFileVisibility => HasSelectedFile ? Visibility.Collapsed : Visibility.Visible;

    public Visibility SharingVisibility => IsSharing ? Visibility.Visible : Visibility.Collapsed;

    public bool IsSharing
    {
        get => _isSharing;
        set
        {
            if (SetProperty(ref _isSharing, value))
            {
                OnPropertyChanged(nameof(CanStopSharing));
                OnPropertyChanged(nameof(SharingVisibility));
                StopSharingCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasSelectedFile
    {
        get => _hasSelectedFile;
        set
        {
            if (SetProperty(ref _hasSelectedFile, value))
            {
                OnPropertyChanged(nameof(HasNoSelectedFile));
                OnPropertyChanged(nameof(SelectedFileVisibility));
                OnPropertyChanged(nameof(NoSelectedFileVisibility));
            }
        }
    }

    public bool OneTimeDownload
    {
        get => _oneTimeDownload;
        set => SetProperty(ref _oneTimeDownload, value);
    }

    public string FileName
    {
        get => _fileName;
        set => SetProperty(ref _fileName, value);
    }

    public string FileSize
    {
        get => _fileSize;
        set => SetProperty(ref _fileSize, value);
    }

    public string FileType
    {
        get => _fileType;
        set => SetProperty(ref _fileType, value);
    }

    public string DownloadUrl
    {
        get => _downloadUrl;
        set
        {
            if (SetProperty(ref _downloadUrl, value))
            {
                CopyLinkCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string NetworkAddress
    {
        get => _networkAddress;
        set => SetProperty(ref _networkAddress, value);
    }

    public string TransferStatus
    {
        get => _transferStatus;
        set => SetProperty(ref _transferStatus, value);
    }

    public string ExpiryText
    {
        get => _expiryText;
        set => SetProperty(ref _expiryText, value);
    }

    public string ProblemHint
    {
        get => _problemHint;
        set => SetProperty(ref _problemHint, value);
    }

    public BitmapImage? QrCodeImage
    {
        get => _qrCodeImage;
        set => SetProperty(ref _qrCodeImage, value);
    }

    public async Task ShareFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            SetError("DropLink could not read that file path.");
            return;
        }

        var file = new FileInfo(filePath);
        if (!file.Exists)
        {
            SetError("The selected file was moved or deleted.");
            return;
        }

        HasSelectedFile = true;
        FileName = file.Name;
        FileSize = FormatBytes(file.Length);
        TransferStatus = "Preparing local share...";
        DownloadUrl = string.Empty;
        QrCodeImage = null;

        var lanAddress = _networkService.GetLanIpAddress();
        if (lanAddress is null)
        {
            IsSharing = false;
            FileType = "Unknown";
            NetworkAddress = "No LAN IP found";
            ExpiryText = "Not sharing";
            SetError("No LAN IP address was found. Connect to Wi-Fi or Ethernet and try again.");
            return;
        }

        try
        {
            var session = await _localServerService.StartAsync(
                file.FullName,
                lanAddress,
                OneTimeDownload,
                ShareDuration,
                cancellationToken).ConfigureAwait(false);

            await RunOnUiThreadAsync(async () =>
            {
                _currentSession = session;
                FileName = session.FileName;
                FileSize = FormatBytes(session.FileSize);
                FileType = session.ContentType;
                DownloadUrl = session.DownloadUrl;
                NetworkAddress = $"{session.LanAddress}:{session.Port}";
                IsSharing = true;
                TransferStatus = _transferStatusService.Current.Message;
                ProblemHint = "Scan the QR code from a phone on the same Wi-Fi. If it cannot connect, allow DropLink through Windows Firewall for private networks.";
                QrCodeImage = await CreateQrCodeImageAsync(session.DownloadUrl).ConfigureAwait(true);
                UpdateExpiryText();
                _expiryTimer.Start();
            }).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            await RunOnUiThreadAsync(() =>
            {
                IsSharing = false;
                SetError($"Port binding failed: {ex.Message}");
            }).ConfigureAwait(false);
        }
        catch (UnauthorizedAccessException)
        {
            await RunOnUiThreadAsync(() =>
            {
                IsSharing = false;
                SetError("DropLink could not read that file. Try a file you can open normally.");
            }).ConfigureAwait(false);
        }
    }

    [RelayCommand(CanExecute = nameof(CanStopSharing))]
    private async Task StopSharingAsync()
    {
        await _localServerService.StopAsync().ConfigureAwait(false);
        await RunOnUiThreadAsync(() =>
        {
            IsSharing = false;
            DownloadUrl = string.Empty;
            QrCodeImage = null;
            ExpiryText = "Not sharing";
            _expiryTimer.Stop();
        }).ConfigureAwait(false);
    }

    [RelayCommand(CanExecute = nameof(CanCopyLink))]
    private void CopyLink()
    {
        if (string.IsNullOrWhiteSpace(DownloadUrl))
        {
            return;
        }

        _clipboardService.SetText(DownloadUrl);
        TransferStatus = "Link copied.";
    }

    private bool CanCopyLink() => !string.IsNullOrWhiteSpace(DownloadUrl);

    public void Dispose()
    {
        _transferStatusService.StatusChanged -= OnTransferStatusChanged;
        _expiryTimer.Stop();
    }

    private async void OnTransferStatusChanged(object? sender, TransferStatus status)
    {
        await RunOnUiThreadAsync(() =>
        {
            TransferStatus = status.Message;

            if (status.State is TransferState.Expired or TransferState.Stopped)
            {
                IsSharing = false;
                DownloadUrl = string.Empty;
                QrCodeImage = null;
                _expiryTimer.Stop();
                ExpiryText = status.State == TransferState.Expired ? "Expired" : "Not sharing";
            }
        }).ConfigureAwait(false);
    }

    private void OnExpiryTimerTick(DispatcherQueueTimer sender, object args)
    {
        UpdateExpiryText();
    }

    private void UpdateExpiryText()
    {
        if (_currentSession is null || !IsSharing)
        {
            ExpiryText = "Not sharing";
            return;
        }

        var remaining = _currentSession.ExpiresAt - DateTimeOffset.Now;
        if (remaining <= TimeSpan.Zero)
        {
            ExpiryText = "Expired";
            return;
        }

        ExpiryText = string.Create(
            CultureInfo.CurrentCulture,
            $"Expires at {_currentSession.ExpiresAt:t} ({Math.Ceiling(remaining.TotalMinutes):0} min left)");
    }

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

    private async Task<BitmapImage> CreateQrCodeImageAsync(string payload)
    {
        var bytes = _qrCodeService.GeneratePng(payload);
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(bytes.AsBuffer());
        stream.Seek(0);

        var image = new BitmapImage();
        await image.SetSourceAsync(stream);
        return image;
    }

    private void SetError(string message)
    {
        TransferStatus = message;
        ProblemHint = "Check that the PC is on a private Wi-Fi/Ethernet network and the phone is connected to the same network.";
    }

    private Task RunOnUiThreadAsync(Action action)
    {
        var completion = new TaskCompletionSource();
        if (!_dispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        }))
        {
            completion.SetException(new InvalidOperationException("The UI dispatcher is not available."));
        }

        return completion.Task;
    }

    private Task RunOnUiThreadAsync(Func<Task> action)
    {
        var completion = new TaskCompletionSource();
        if (!_dispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                await action().ConfigureAwait(true);
                completion.SetResult();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        }))
        {
            completion.SetException(new InvalidOperationException("The UI dispatcher is not available."));
        }

        return completion.Task;
    }
}
