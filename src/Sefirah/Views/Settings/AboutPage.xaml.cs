#if WINDOWS
using Sefirah.Platforms.Windows.Helpers;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
#endif

namespace Sefirah.Views.Settings;
public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
#if !WINDOWS
        PreferencesCard.Visibility = Visibility.Collapsed;
#endif
    }

    private async void ExportPreferences_Click(object sender, RoutedEventArgs e)
    {
#if WINDOWS
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = "Sefirah-settings" };
            picker.FileTypeChoices.Add("Sefirah settings", [".json"]);
            InitializeWithWindow.Initialize(picker, App.WindowHandle);
            if (await picker.PickSaveFileAsync() is not { } file) return;

            var backup = PreferencesBackup.Capture(Ioc.Default.GetRequiredService<IDeviceManager>().ActiveDevice?.Id);
            await FileIO.WriteTextAsync(file, backup.ToJsonString());
        }
        catch (Exception ex)
        {
            await ShowPreferencesErrorAsync(ex);
        }
#endif
    }

    private async void ImportPreferences_Click(object sender, RoutedEventArgs e)
    {
#if WINDOWS
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".json");
            InitializeWithWindow.Initialize(picker, App.WindowHandle);
            if (await picker.PickSingleFileAsync() is not { } file) return;

            var backup = PreferencesBackup.Read(await FileIO.ReadTextAsync(file));
            var deviceId = Ioc.Default.GetRequiredService<IDeviceManager>().ActiveDevice?.Id;
            var scope = PreferencesBackup.IncludesPhone(backup, deviceId)
                ? "General preferences and preferences for the active phone"
                : "General preferences";
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Import settings",
                Content = $"{scope} will be replaced when you next exit and reopen Sefirah. Your phone pairing and remote storage location will be kept.",
                PrimaryButtonText = "Import on restart",
                CloseButtonText = "Cancel"
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                PreferencesBackup.Schedule(backup, deviceId);
        }
        catch (Exception ex)
        {
            await ShowPreferencesErrorAsync(ex);
        }
#endif
    }

#if WINDOWS
    private async Task ShowPreferencesErrorAsync(Exception exception)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Settings backup",
            Content = exception.Message,
            CloseButtonText = "Close"
        };
        await dialog.ShowAsync();
    }
#endif
}
