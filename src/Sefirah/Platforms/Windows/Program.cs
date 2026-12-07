using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;
using Sefirah.Platforms.Windows.Interop;
using Sefirah.Platforms.Windows.Services;
using Windows.System;
using AppInstance = Microsoft.Windows.AppLifecycle.AppInstance;

namespace Sefirah.Platforms.Windows;

internal class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Initialize the global System.Runtime.InteropServices.ComWrappers instance to use for WinRT
        WinRT.ComWrappersSupport.InitializeComWrappers();

        // Only the hosted app process has package identity containing ".Hosted."
        var isHostedAppProcess = Package.Current.Id.Name.Contains(".Hosted.", StringComparison.OrdinalIgnoreCase);

        if (isHostedAppProcess)
        {
            HandleHostedAppLaunch(args);
            return;
        }

        var currentInstance = AppInstance.GetCurrent();
        var activatedArgs = currentInstance.GetActivatedEventArgs();
        currentInstance.Activated += OnActivated;

        // A stable key avoids relying on process IDs stored by a previous launch.
        const string instanceKey = "Sefirah.Main";
        var instance = AppInstance.FindOrRegisterForKey(instanceKey);
        for (int attempt = 0; instance is null && attempt < 10; attempt++)
        {
            Thread.Sleep(20);
            instance = AppInstance.FindOrRegisterForKey(instanceKey);
        }

        if (instance is { IsCurrent: false })
        {
            RedirectActivationTo(instance, activatedArgs);
            return;
        }

        try
        {
            Helpers.PreferencesBackup.ApplyScheduled();
        }
        catch (Exception ex)
        {
            var folder = ApplicationData.Current.LocalFolder.Path;
            var pending = Path.Combine(folder, "preferences-import.json");
            if (File.Exists(pending))
                File.Move(pending, Path.Combine(folder, "preferences-import.failed.json"), overwrite: true);
            File.WriteAllText(Path.Combine(folder, "preferences-import-error.txt"), ex.Message);
        }

        // Start WinUI
        Application.Start((p) =>
        {
            var context = new DispatcherQueueSynchronizationContext(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);

            _ = new App();
        });
    }

    public static void RedirectActivationTo(AppInstance keyInstance, AppActivationArguments args)
    {
        // WINUI3: https://github.com/microsoft/WindowsAppSDK/issues/1709

        IntPtr redirectEventHandle = InteropHelpers.CreateEvent(IntPtr.Zero, true, false, null);

        Task.Run(() =>
        {
            keyInstance.RedirectActivationToAsync(args).AsTask().Wait();
            InteropHelpers.SetEvent(redirectEventHandle);
        });

        uint CWMO_DEFAULT = 0;
        uint INFINITE = 0xFFFFFFFF;

        _ = InteropHelpers.CoWaitForMultipleObjects(CWMO_DEFAULT, INFINITE, 1, [redirectEventHandle], out uint handleIndex);
    }

    private static async void OnActivated(object? sender, AppActivationArguments args)
    {
        await App.OnActivatedAsync(args);
    }

    private static void HandleHostedAppLaunch(string[] args)
    {
        var package = GetHostedAppPackage(args);
        if (string.IsNullOrEmpty(package))
            return;

        Launcher.LaunchUriAsync(new Uri($"sefirah://{package}")).AsTask().GetAwaiter().GetResult();
    }

    private static string? GetHostedAppPackage(string[] args)
    {
        var prefix = AppShortcutService.HostedPackageParamPrefix;
        foreach (var arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg))
                continue;

            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return arg[prefix.Length..].Trim();
        }
        return null;
    }
}
