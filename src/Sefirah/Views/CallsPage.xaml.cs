using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Input;
using Sefirah.Data.Models;
using Sefirah.Helpers;
using Windows.ApplicationModel.DataTransfer;
using Sefirah.ViewModels;
using Windows.System;
using Windows.UI.Core;

namespace Sefirah.Views;

public sealed partial class CallsPage : Page
{
    public CallsPageViewModel ViewModel { get; }
    private bool suppressZeroClick;

    public CallsPage()
    {
        InitializeComponent();
        ViewModel = Ioc.Default.GetRequiredService<CallsPageViewModel>();
        DataContext = ViewModel;
        Loaded += (_, _) =>
        {
            UpdatePaneLayout();
            DirectDialOption.IsChecked = ApplicationData.Current.LocalSettings.Values["DialTelLinksImmediately"] is true;
            HookWindowKeys(true);
        };
        Unloaded += (_, _) => HookWindowKeys(false);
    }

    private const double TwoPaneMinWidth = 900;
    private bool _showDialer;

    private void HookWindowKeys(bool enable)
    {
        if (App.MainWindow.Content is not UIElement root)
            return;

        if (enable)
            root.KeyDown += Window_KeyDown;
        else
            root.KeyDown -= Window_KeyDown;
    }

    private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
        => UpdatePaneLayout();

    private void UpdatePaneLayout()
    {
        var narrow = ActualWidth > 0 && ActualWidth < TwoPaneMinWidth;
        OpenDialerButton.Visibility = narrow && !_showDialer ? Visibility.Visible : Visibility.Collapsed;
        DialerBackButton.Visibility = narrow && _showDialer ? Visibility.Visible : Visibility.Collapsed;

        if (!narrow)
        {
            HistoryColumn.Width = new GridLength(2, GridUnitType.Star);
            DialerColumn.Width = new GridLength(1, GridUnitType.Star);
            HistoryPane.Visibility = Visibility.Visible;
            DialerPane.Visibility = Visibility.Visible;
            return;
        }

        HistoryPane.Visibility = _showDialer ? Visibility.Collapsed : Visibility.Visible;
        DialerPane.Visibility = _showDialer ? Visibility.Visible : Visibility.Collapsed;
        HistoryColumn.Width = _showDialer ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        DialerColumn.Width = _showDialer ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    private void OpenDialerButton_Click(object sender, RoutedEventArgs e)
    {
        _showDialer = true;
        UpdatePaneLayout();
    }

    private void DialerBackButton_Click(object sender, RoutedEventArgs e)
    {
        _showDialer = false;
        UpdatePaneLayout();
    }

    public void OpenDialer(string? number)
    {
        if (number is not null)
            ViewModel.PhoneNumber = number;

        _showDialer = true;
        UpdatePaneLayout();
    }

    private void DirectDialOption_Click(object sender, RoutedEventArgs e) =>
        ApplicationData.Current.LocalSettings.Values["DialTelLinksImmediately"] = DirectDialOption.IsChecked;

    private string? FavoritesKey => ViewModel.ActiveDevice is { } device ? $"DialFavorites:{device.Id}" : null;

    private SortedDictionary<string, string> GetFavorites(string key) =>
        ApplicationData.Current.LocalSettings.Values[key] is string value
            ? JsonSerializer.Deserialize<SortedDictionary<string, string>>(value) ?? new()
            : new();

    private void CallingOptions_Opening(object sender, object e)
    {
        FavoritesMenu.Items.Clear();
        var key = FavoritesKey;
        var favorites = key is null ? new SortedDictionary<string, string>() : GetFavorites(key);
        foreach (var (number, name) in favorites)
        {
            var item = new MenuFlyoutItem { Text = name == number ? number : $"{name} ({number})" };
            item.Click += (_, _) => OpenDialer(number);
            FavoritesMenu.Items.Add(item);
        }

        FavoritesMenu.IsEnabled = favorites.Count > 0;
        var currentNumber = DialNumber.Parse(ViewModel.PhoneNumber);
        ToggleFavorite.IsEnabled = key is not null && currentNumber is not null;
        ToggleFavorite.Text = currentNumber is not null && favorites.ContainsKey(currentNumber)
            ? "Remove from favorites"
            : "Save to favorites";
    }

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (FavoritesKey is not { } key || DialNumber.Parse(ViewModel.PhoneNumber) is not { } number)
            return;

        var favorites = GetFavorites(key);
        if (!favorites.Remove(number))
            favorites[number] = ViewModel.DialContact?.DisplayName ?? number;
        ApplicationData.Current.LocalSettings.Values[key] = JsonSerializer.Serialize(favorites);
    }

    private async Task PastePhoneNumberAsync()
    {
        try
        {
            var clipboard = Clipboard.GetContent();
            var number = clipboard.Contains(StandardDataFormats.Text)
                ? DialNumber.Parse(await clipboard.GetTextAsync())
                : null;

            OpenDialer(number);
            if (number is null)
                ViewModel.DialFeedback = "The clipboard does not contain a valid phone number.";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            ViewModel.DialFeedback = "The clipboard could not be read.";
        }
    }

    private async void PasteNumber_Click(object sender, RoutedEventArgs e) => await PastePhoneNumberAsync();

#if WINDOWS
    private async void OpenRecordings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = Sefirah.Platforms.Windows.Calling.CallRecording.RootFolder;
            if (!Directory.Exists(path))
            {
                ViewModel.DialFeedback = "No call recordings yet.";
                return;
            }

            var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(path);
            if (!await Launcher.LaunchFolderAsync(folder))
                ViewModel.DialFeedback = "Could not open the recordings folder.";
        }
        catch (Exception)
        {
            ViewModel.DialFeedback = "Could not open the recordings folder.";
        }
    }
#endif

    private async void BluetoothSettings_Click(object sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri("ms-settings:bluetooth"));

    private async void Window_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down))
        {
            if (e.Key == VirtualKey.V)
            {
                e.Handled = true;
                await PastePhoneNumberAsync();
            }

            return;
        }

        if (e.Key is VirtualKey.Back)
        {
            ViewModel.RemoveLastDialDigitCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key is VirtualKey.Enter)
        {
            _ = ViewModel.DialAsync();
            e.Handled = true;
            return;
        }

        if (TryGetDialKey(e.Key, out string? dialKey))
        {
            ViewModel.AppendDialKeyCommand.Execute(dialKey);
            e.Handled = true;
        }
    }

    private static bool TryGetDialKey(VirtualKey key, out string? dialKey)
    {
        var shift = InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Shift)
            .HasFlag(CoreVirtualKeyStates.Down);

        dialKey = key switch
        {
            VirtualKey.Number0 or VirtualKey.NumberPad0 => "0",
            VirtualKey.Number1 or VirtualKey.NumberPad1 => "1",
            VirtualKey.Number2 or VirtualKey.NumberPad2 => "2",
            VirtualKey.Number3 or VirtualKey.NumberPad3 => shift ? "#" : "3",
            VirtualKey.Number4 or VirtualKey.NumberPad4 => "4",
            VirtualKey.Number5 or VirtualKey.NumberPad5 => "5",
            VirtualKey.Number6 or VirtualKey.NumberPad6 => "6",
            VirtualKey.Number7 or VirtualKey.NumberPad7 => "7",
            VirtualKey.Number8 or VirtualKey.NumberPad8 => shift ? "*" : "8",
            VirtualKey.Number9 or VirtualKey.NumberPad9 => "9",
            VirtualKey.Multiply => "*",
            VirtualKey.Add => "+",
            // 187 = OEM Equals key (= / + )
            (VirtualKey)187 when shift => "+",
            _ => null
        };

        return dialKey is not null;
    }

    private async void DialButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.DialAsync();
    }

    private async void RetryCallingSetupButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RetryCallingSetupAsync();
    }

    private async void EnableBluetoothButton_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.EnableBluetoothAsync();
    }

    private void ContactSearch_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason is AutoSuggestionBoxTextChangeReason.UserInput)
        {
            sender.ItemsSource = ViewModel.SearchContacts(sender.Text);
        }
    }

    private void ContactSearch_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is Contact contact)
        {
            ViewModel.ApplyContactToDialer(contact);
        }
        else
        {
            ViewModel.ApplySearchQueryAsNumber(args.QueryText);
        }

        sender.Text = string.Empty;
        sender.ItemsSource = null;
        ShowDialer();
    }

    private void ShowDialer()
    {
        if (ActualWidth < TwoPaneMinWidth)
        {
            _showDialer = true;
            UpdatePaneLayout();
        }
    }

    private void CallLogs_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is CallLog callLog)
        {
            ViewModel.ToggleSelectingCallLog(callLog);
        }
    }

    private async void CallLogItemCallButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not CallLog callLog)
        {
            return;
        }
        await ViewModel.DialSelectedCallLogAsync(callLog);
    }

    private void CallLogItemReply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CallLog callLog } ||
            DialNumber.Parse(callLog.CallContact.Address) is null ||
            App.MainWindow.Content is not Frame { Content: MainPage page })
            return;

        var messages = Ioc.Default.GetRequiredService<MessagesViewModel>();
        page.NavigateToPage("Messages");
        messages.StartNewConversation();
        messages.AddAddress(callLog.CallContact);
    }

    private void DialZeroButton_Click(object sender, RoutedEventArgs e)
    {
        if (suppressZeroClick)
        {
            suppressZeroClick = false;
            return;
        }

        ViewModel.PhoneNumber += "0";
    }

    private void DialZeroButton_Holding(object sender, HoldingRoutedEventArgs e)
    {
        if (e.HoldingState is HoldingState.Completed)
        {
            suppressZeroClick = true;
            ViewModel.PhoneNumber += "+";
            e.Handled = true;
        }
    }

    private void DialZeroButton_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        suppressZeroClick = true;
        ViewModel.PhoneNumber += "+";
        e.Handled = true;
    }

    private void RepeatBackspaceButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.PhoneNumber.Length == 0)
        {
            return;
        }

        ViewModel.PhoneNumber = ViewModel.PhoneNumber[..^1];
    }
}
