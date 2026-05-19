using System;
using System.Linq;
using DropLink.Services;
using DropLink.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace DropLink;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        ViewModel = ActivatorUtilities.CreateInstance<MainViewModel>(
            App.Services,
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());

        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        AppWindow.SetIcon("Assets/AppIcon.ico");
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1180, 760));
        Closed += OnClosed;
    }

    public MainViewModel ViewModel { get; }

    private async void OnBrowseFileClick(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.Downloads,
        };
        picker.FileTypeFilter.Add("*");

        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        if (file is not null)
        {
            await ViewModel.ShareFileAsync(file.Path);
        }
    }

    private void OnDropZoneDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Share with DropLink";
        e.DragUIOverride.IsContentVisible = true;
    }

    private async void OnDropZoneDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        var file = items.OfType<StorageFile>().FirstOrDefault();
        if (file is not null)
        {
            await ViewModel.ShareFileAsync(file.Path);
        }
    }

    private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeComboBox.SelectedItem is not ComboBoxItem item || item.Tag is not string selectedTheme)
        {
            return;
        }

        RootLayout.RequestedTheme = selectedTheme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
    }

    private async void OnClosed(object sender, WindowEventArgs args)
    {
        ViewModel.Dispose();
        await App.Services.GetRequiredService<ILocalServerService>().StopAsync();
    }
}
