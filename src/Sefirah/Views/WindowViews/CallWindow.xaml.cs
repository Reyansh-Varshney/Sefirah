using Microsoft.UI.Windowing;
using Sefirah.UserControls;
using Sefirah.ViewModels;
using Windows.Graphics;
namespace Sefirah.Views.WindowViews;

public sealed partial class CallWindow : Window
{
    private const int WindowWidth = 550;
    private const int SingleCallWindowHeight = 318;
    private const int DualCallWindowHeight = 396;

    public CallWindowViewModel ViewModel { get; }

    public CallWindow()
    {
        ViewModel = new CallWindowViewModel();
        InitializeComponent();
        Content = new CallView(ViewModel);

        Title = "Call window";
        this.SetWindowIcon();

        var overlapped = (AppWindow.Presenter as OverlappedPresenter) ?? OverlappedPresenter.Create();
        overlapped.IsResizable = false;
        overlapped.IsMaximizable = false;
        overlapped.IsMinimizable = true;
        overlapped.IsAlwaysOnTop = true;
        UpdateWindowSize(false);
        Ioc.Default.GetRequiredService<IAppThemeModeService>().ManageAppearance(this);
        Closed += OnClosed;
        Activate();
        if (Content is FrameworkElement callView)
            callView.Loaded += OnViewLoaded;
    }

    private void OnViewLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement callView)
            callView.Loaded -= OnViewLoaded;
        UpdateWindowSize(ViewModel.SecondaryCall is not null);
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        Closed -= OnClosed;
#if WINDOWS
        ViewModel.PrimaryCall?.StopRecording();
        ViewModel.SecondaryCall?.StopRecording();
#endif
        ViewModel.Dispose();
    }

    public void UpdateWindowSize(bool hasSecondarySession)
    {
        var height = hasSecondarySession ? DualCallWindowHeight : SingleCallWindowHeight;
        double scale = (Content as FrameworkElement)?.XamlRoot?.RasterizationScale ?? 1;
        AppWindow.ResizeClient(new SizeInt32
        {
            Width = (int)Math.Round(WindowWidth * scale),
            Height = (int)Math.Round(height * scale)
        });
    }
}
