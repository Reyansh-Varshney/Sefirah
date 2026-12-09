using Microsoft.UI.Xaml.Media.Imaging;
using Sefirah.Helpers;

namespace Sefirah.Data.Models;

public partial class MediaSession : ObservableObject
{
    private bool isPositionTrackingEnabled;

    private readonly DispatcherTimer positionUpdateTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    };

    [ObservableProperty]
    public partial string? Source { get; set; }

    [ObservableProperty]
    public partial string? TrackTitle { get; set; }

    [ObservableProperty]
    public partial string? Artist { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayPauseGlyph))]
    public partial bool IsPlaying { get; set; }

    public string PlayPauseGlyph => IsPlaying ? "\uE769" : "\uE768";

    [ObservableProperty]
    public partial bool? IsShuffleActive { get; set; }

    [ObservableProperty]
    public partial int? RepeatMode { get; set; }

    [ObservableProperty]
    public partial double? PlaybackRate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText))]
    public partial double Position { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MaxSeekTimeText))]
    public partial double MaxSeekTime { get; set; }

    public string PositionText => FormatMillisecondsAsTime(Position);

    public string MaxSeekTimeText => FormatMillisecondsAsTime(MaxSeekTime);

    private static string FormatMillisecondsAsTime(double milliseconds)
    {
        if (milliseconds < 0) return "0:00";
        var ts = TimeSpan.FromMilliseconds(milliseconds);
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}";
        return $"{ts.Minutes}:{ts.Seconds:D2}";
    }

    [ObservableProperty]
    public partial double MinSeekTime { get; set; }

    [ObservableProperty]
    public partial BitmapImage? Thumbnail { get; set; }

    [ObservableProperty]
    public partial string? AppName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumePercentText))]
    public partial int Volume { get; set; }

    public string VolumePercentText => $"{Volume}%";

    [ObservableProperty]
    public partial bool? CanPlay { get; set; }

    [ObservableProperty]
    public partial bool? CanPause { get; set; }

    [ObservableProperty]
    public partial bool? CanGoNext { get; set; }

    [ObservableProperty]
    public partial bool? CanGoPrevious { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPositionSliderVisible))]
    public partial bool? CanSeek { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPositionSliderVisible))]
    public partial bool IsVolumeSliderVisible { get; set; }

    public bool IsPositionSliderVisible => CanSeek == true && !IsVolumeSliderVisible;

    public MediaSession()
    {
        positionUpdateTimer.Tick += (s, e) => UpdatePosition();
    }

    internal void SetPositionTrackingEnabled(bool enabled)
    {
        isPositionTrackingEnabled = enabled;
        RefreshPositionTimer();
    }

    partial void OnIsPlayingChanged(bool value) => RefreshPositionTimer();

    partial void OnPositionChanged(double value) => RefreshPositionTimer();

    partial void OnMaxSeekTimeChanged(double value) => RefreshPositionTimer();

    private void RefreshPositionTimer()
    {
        var shouldRun = isPositionTrackingEnabled && IsPlaying && MaxSeekTime > 0 && Position < MaxSeekTime;
        if (shouldRun == positionUpdateTimer.IsEnabled)
            return;

        if (shouldRun)
            positionUpdateTimer.Start();
        else
            positionUpdateTimer.Stop();
    }

    public async Task UpdateFrom(PlaybackInfo session)
    {
        Source = session.Source;
        TrackTitle = session.TrackTitle;
        Artist = session.Artist;
        IsPlaying = session.IsPlaying;
        IsShuffleActive = session.IsShuffleActive;
        RepeatMode = session.RepeatMode;
        PlaybackRate = session.PlaybackRate;
        Position = session.Position ?? 0;
        MaxSeekTime = session.MaxSeekTime ?? 0;
        MinSeekTime = session.MinSeekTime ?? 0;
        AppName = session.AppName;
        Volume = session.Volume ;
        CanPlay = session.CanPlay;
        CanPause = session.CanPause;
        CanGoNext = session.CanGoNext;
        CanGoPrevious = session.CanGoPrevious;
        CanSeek = session.CanSeek;

        if (!string.IsNullOrEmpty(session.Thumbnail))
        {
            Thumbnail = await Convert.FromBase64String(session.Thumbnail).ToBitmapAsync();
        }
    }

    private void UpdatePosition()
    {
        if (positionUpdateTimer.IsEnabled)
            Position = Math.Min(Position + positionUpdateTimer.Interval.TotalMilliseconds, MaxSeekTime);
    }
}
