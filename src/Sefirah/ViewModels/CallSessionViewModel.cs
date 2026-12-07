using Microsoft.UI.Dispatching;
using Sefirah.Data.Models;
using Windows.Storage.Streams;
#if WINDOWS
using Sefirah.Platforms.Windows.Calling;
#endif

namespace Sefirah.ViewModels;

public sealed partial class CallSessionViewModel : BaseViewModel, IDisposable
{
    public IPhoneCall PhoneCall;

    public string CallId => PhoneCall.CallId;

    public event EventHandler? SessionEnded;

    private readonly DispatcherQueueTimer durationTimer;

    private DateTimeOffset? callStartedUtc;

    private bool disposed;

    [ObservableProperty]
    public partial string CallerHeadline { get; set; }

    [ObservableProperty]
    public partial string CallerNumber { get; set; }

    [ObservableProperty]
    public partial IRandomAccessStreamReference? CallerAvatar { get; set; }

    [ObservableProperty]
    public partial string CallerInitials { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial string AudioRouteButtonText { get; set; }

    [ObservableProperty]
    public partial bool CanToggleAudioRoute { get; set; }

    [ObservableProperty]
    public partial bool CanToggleHold { get; set; }

    [ObservableProperty]
    public partial bool IsHoldActive { get; set; }

    [ObservableProperty]
    public partial bool CanToggleMute { get; set; }

    [ObservableProperty]
    public partial bool IsMuteActive { get; set; }

#if WINDOWS
    private CallRecording? recording;
    private bool savingRecording;

    [ObservableProperty]
    public partial bool CanRecord { get; set; }

    [ObservableProperty]
    public partial string RecordingButtonText { get; set; }

    [ObservableProperty]
    public partial string RecordingStatus { get; set; }

    public bool IsRecording => recording is not null;

#endif

    public CallSessionViewModel(IPhoneCall call, Contact callContact) : base()
    {
        PhoneCall = call;
        CallerHeadline = callContact.DisplayName;
        CallerNumber = callContact.Address;
        CallerAvatar = callContact.AvatarStream;
        CallerInitials = callContact.Initials;
        StatusText = string.Empty;
        AudioRouteButtonText = string.Empty;
        IsHoldActive = false;
        IsMuteActive = false;
#if WINDOWS
        RecordingButtonText = "Record";
        RecordingStatus = string.Empty;
#endif

        durationTimer = dispatcher.CreateTimer();
        durationTimer.Interval = TimeSpan.FromSeconds(1);
        durationTimer.IsRepeating = true;
        durationTimer.Tick += OnCallDurationTick;

        call.StatusChanged += OnCallStatusChanged;
        call.AudioDeviceChanged += OnCallAudioDeviceChanged;
        call.IsMutedChanged += OnCallIsMutedChanged;
        RefreshStatus();
        RefreshAudioDevice();
        RefreshMuted();
    }

    private void OnCallStatusChanged(object? sender, EventArgs e) => dispatcher.TryEnqueue(RefreshStatus);

    private void OnCallAudioDeviceChanged(object? sender, EventArgs e) => dispatcher.TryEnqueue(RefreshAudioDevice);

    private void OnCallIsMutedChanged(object? sender, EventArgs e) => dispatcher.TryEnqueue(RefreshMuted);

    private void OnCallDurationTick(DispatcherQueueTimer sender, object args)
    {
        if (disposed || PhoneCall.Status is not CallingPhoneCallStatus.Talking || callStartedUtc is null)
        {
            return;
        }

        StatusText = FormatCallDuration(DateTimeOffset.UtcNow - callStartedUtc.Value);
#if WINDOWS
        if (recording is not null)
            RecordingStatus = $"Recording {FormatCallDuration(recording.Elapsed)}";
#endif
    }

    private void RefreshStatus()
    {
        if (disposed)
        {
            return;
        }

#if WINDOWS
        RefreshRecordingAvailability();
#endif
        if (PhoneCall.Status is CallingPhoneCallStatus.Ended or CallingPhoneCallStatus.Lost)
        {
            StopDurationTimer();
            StatusText = string.Empty;
            SessionEnded?.Invoke(this, EventArgs.Empty);
            return;
        }

        InitializeTimer();

        CanToggleHold = PhoneCall.Status is CallingPhoneCallStatus.Talking or CallingPhoneCallStatus.Held;
        CanToggleMute = PhoneCall.Status is CallingPhoneCallStatus.Talking or CallingPhoneCallStatus.Held;
        IsHoldActive = PhoneCall.Status is CallingPhoneCallStatus.Held;
    }

    private void RefreshAudioDevice()
    {
        if (disposed)
        {
            return;
        }

#if WINDOWS
        RefreshRecordingAvailability();
#endif
        AudioRouteButtonText = PhoneCall.AudioDevice switch
        {
            CallingPhoneCallAudioDevice.RemoteDevice => "CallAudioRouteToPc".GetLocalizedResource(),
            CallingPhoneCallAudioDevice.LocalDevice => "CallAudioRouteToPhone".GetLocalizedResource(),
            _ => "CallAudioRouteToPhone".GetLocalizedResource(),
        };
        CanToggleAudioRoute = PhoneCall.AudioDevice is not CallingPhoneCallAudioDevice.Unknown;
    }

    private void RefreshMuted()
    {
        if (disposed)
        {
            return;
        }

#if WINDOWS
        RefreshRecordingAvailability();
#endif
        IsMuteActive = PhoneCall.IsMuted;
    }

#if WINDOWS
    private void RefreshRecordingAvailability()
    {
        CanRecord = !disposed && !savingRecording && PhoneCall.Status is CallingPhoneCallStatus.Talking &&
            PhoneCall.AudioDevice is CallingPhoneCallAudioDevice.LocalDevice && !PhoneCall.IsMuted;
        if (!CanRecord)
            StopRecording();
    }

    public void StartRecording()
    {
        RefreshRecordingAvailability();
        if (!CanRecord || IsRecording) return;

        try
        {
            CallRecording? started = null;
            started = new CallRecording(error => dispatcher.TryEnqueue(() =>
            {
                if (ReferenceEquals(recording, started) && started is not null)
                    StopRecording(error);
            }));
            recording = started;
            RecordingButtonText = "Stop recording";
            RecordingStatus = "Recording 0:00";
        }
        catch (Exception ex)
        {
            Logger.Warn("Could not start call recording.", ex);
            RecordingStatus = "Could not open the microphone or PC audio.";
        }
    }

    public void StopRecording(Exception? error = null)
    {
        if (recording is not { } current) return;

        recording = null;
        savingRecording = true;
        CanRecord = false;
        RecordingButtonText = "Record";
        RecordingStatus = "Saving recording…";
        _ = SaveRecordingAsync(current, error);
    }

    private async Task SaveRecordingAsync(CallRecording current, Exception? error)
    {
        try
        {
            bool hasBothTracks = await current.StopAsync();
            RecordingStatus = error is not null
                ? "Audio capture stopped early. Check the saved recording."
                : hasBothTracks
                    ? "Recording saved"
                    : "Recording saved. One audio channel may be silent.";
            if (error is not null)
                Logger.Warn("Call recording stopped early.", error);
        }
        catch (Exception ex)
        {
            Logger.Warn("Could not finish call recording.", ex);
            RecordingStatus = "Could not finish saving the recording.";
        }
        finally
        {
            savingRecording = false;
            RefreshRecordingAvailability();
        }
    }
#endif

    private void InitializeTimer()
    {
        if (PhoneCall.Status is CallingPhoneCallStatus.Talking)
        {
            callStartedUtc ??= DateTimeOffset.UtcNow;
            StartDurationTimer();
            StatusText = FormatCallDuration(DateTimeOffset.UtcNow - callStartedUtc.Value);
            return;
        }

        StopDurationTimer();

        StatusText = PhoneCall.Status switch
        {
            CallingPhoneCallStatus.Incoming => "CallIncoming".GetLocalizedResource(),
            CallingPhoneCallStatus.Dialing => "CallDialing".GetLocalizedResource(),
            CallingPhoneCallStatus.Held => "CallOnHold".GetLocalizedResource(),
            CallingPhoneCallStatus.Unknown => "CallConnecting".GetLocalizedResource(),
            _ => PhoneCall.Status.ToString(),
        };
    }

    private void StartDurationTimer()
    {
        if (!durationTimer.IsRunning)
        {
            durationTimer.Start();
        }
    }

    private void StopDurationTimer() => durationTimer?.Stop();

    private static string FormatCallDuration(TimeSpan elapsed)
    {
        elapsed = elapsed.Duration();
        if (elapsed.TotalHours >= 1)
        {
            return $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }

        return $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
    }

    [RelayCommand]
    private async Task EndCallAsync()
    {
#if WINDOWS
        StopRecording();
#endif
        await PhoneCall.EndAsync();
    }

    [RelayCommand]
    private async Task ToggleAudioRouteAsync()
    {
#if WINDOWS
        StopRecording();
#endif
        var next = PhoneCall.AudioDevice is CallingPhoneCallAudioDevice.RemoteDevice
            ? CallingPhoneCallAudioDevice.LocalDevice
            : CallingPhoneCallAudioDevice.RemoteDevice;

        await PhoneCall.ChangeAudioDeviceAsync(next);
    }

    [RelayCommand]
    private async Task ToggleHoldAsync()
    {
#if WINDOWS
        StopRecording();
#endif
        if (!CanToggleHold)
        {
            return;
        }

        if (PhoneCall.Status is CallingPhoneCallStatus.Held)
        {
            await PhoneCall.ResumeFromHoldAsync();
            return;
        }

        await PhoneCall.HoldAsync();
    }

    [RelayCommand]
    private async Task ToggleMuteAsync()
    {
#if WINDOWS
        StopRecording();
#endif
        if (!CanToggleMute)
        {
            return;
        }

        if (PhoneCall.IsMuted)
        {
            await PhoneCall.UnmuteAsync();
            return;
        }

        await PhoneCall.MuteAsync();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
#if WINDOWS
        StopRecording();
#endif
        PhoneCall.StatusChanged -= OnCallStatusChanged;
        PhoneCall.AudioDeviceChanged -= OnCallAudioDeviceChanged;
        PhoneCall.IsMutedChanged -= OnCallIsMutedChanged;
        StopDurationTimer();
        durationTimer.Tick -= OnCallDurationTick;
        PhoneCall.Dispose();
    }
}
