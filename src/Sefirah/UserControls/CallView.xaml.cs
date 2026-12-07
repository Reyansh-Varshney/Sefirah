using Sefirah.ViewModels;

namespace Sefirah.UserControls;

public sealed partial class CallView : UserControl
{
    public CallWindowViewModel ViewModel { get; }

    public CallView(CallWindowViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

#if WINDOWS
    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.PrimaryCall is not { } call) return;
        if (call.IsRecording)
        {
            call.StopRecording();
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Record this call?",
            Content = "Let everyone on the call know and get their consent. Sefirah saves one local stereo WAV with your microphone on the left and PC audio on the right. Other sound playing through the call output can also be captured.",
            PrimaryButtonText = "Start recording",
            CloseButtonText = "Cancel"
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && ReferenceEquals(ViewModel.PrimaryCall, call))
            call.StartRecording();
    }
#endif
}
