using DesktopFlyouts;

namespace Sefirah.Platforms.Windows.Services;

public sealed partial class TrayContextMenu : DesktopMenuFlyout
{
    public TrayContextMenu(Action onShowHide, Action onExit)
    {
        InitializeComponent();
        ShowHideItem.Click += (_, _) => onShowHide();
        DialerItem.Click += (_, _) =>
        {
            App.ShowMainWindow();
            if (App.MainWindow.Content is Frame { Content: Sefirah.Views.MainPage page })
                page.OpenDialer();
        };
        ExitItem.Click += (_, _) => onExit();
    }
}
