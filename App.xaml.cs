using System;
using DropLink.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

namespace DropLink;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        Services = ConfigureServices();
        InitializeComponent();
    }

    public static IServiceProvider Services { get; private set; } = null!;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<INetworkService, NetworkService>();
        services.AddSingleton<ITransferStatusService, TransferStatusService>();
        services.AddSingleton<ILocalServerService, LocalServerService>();
        services.AddSingleton<IQRCodeService, QRCodeService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        return services.BuildServiceProvider();
    }
}
