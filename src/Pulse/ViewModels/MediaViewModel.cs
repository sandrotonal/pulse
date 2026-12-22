using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Pulse.Core.Events;
using Pulse.Core.Interfaces;
using Pulse.Core.Models;
using Pulse.Core.Services;
using Pulse.Services.Lyrics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Pulse.ViewModels;

public sealed class MediaViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IMediaSessionService _mediaSessionService;
    private readonly IPlaybackController _playbackController;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ISettingsService _settingsService;
    private readonly IEventRouter? _eventRouter;
    private readonly LyricsService _lyricsService;
    private readonly IslandStateMachine _stateMachine = new();
    private readonly DispatcherQueueTimer _stateTimer;
    private readonly DispatcherQueueTimer _playbackTicker;
    private readonly Microsoft.UI.Xaml.Media.SolidColorBrush _shuffleActiveBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 0, 122, 255));
    private readonly Microsoft.UI.Xaml.Media.SolidColorBrush _favoriteActiveBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 255, 59, 48));
    private readonly Microsoft.UI.Xaml.Media.SolidColorBrush _controlInactiveBrush = new(Microsoft.UI.ColorHelper.FromArgb(255, 164, 171, 182));
    private DateTimeOffset _lastTickTime = DateTimeOffset.UtcNow;
    private CancellationTokenSource? _lyricsCts;
    private MediaTrack? _currentTrack;
    private ImageSource? _artworkImage;
    private ImageSource? _compactArtworkImage;
    private uint _artworkAccentColor = 0xFF007AFFu;
    private LyricsResult? _lyrics;
    private string _currentLyricLine = Pulse.Core.Localization.AppLocalization.Get("Media_SearchingLyrics");
    private string _nextLyricLine = "";
    private string? _lyricsLookupKey;
    private double? _seekPreviewPercent;
    private string? _seekStatus;
    private bool _isInitialized;
    private bool _lastShowLyrics;
    private AppSettings _lastAppliedSettings;
    private volatile bool _disposed;

    public MediaViewModel(
        IMediaSessionService mediaSessionService,
        IPlaybackController playbackController,
        ISettingsService settingsService,
        DispatcherQueue dispatcherQueue,
        IEventRouter? eventRouter = null,
        HttpClient? httpClient = null)
    {
        _mediaSessionService = mediaSessionService;
        _playbackController = playbackController;
        _settingsService = settingsService;
        _lastAppliedSettings = _settingsService.Current;
        _lastShowLyrics = _lastAppliedSettings.ShowLyrics;
        _dispatcherQueue = dispatcherQueue;
        _eventRouter = eventRouter;
        _lyricsService = new LyricsService(httpClient);
        _stateTimer = dispatcherQueue.CreateTimer();
        _stateTimer.Interval = TimeSpan.FromSeconds(2.4);
        _stateTimer.Tick += OnStateTimerTick;
        _playbackTicker = dispatcherQueue.CreateTimer();
        _playbackTicker.Interval = TimeSpan.FromMilliseconds(250);
        _playbackTicker.Tick += OnPlaybackTickerTick;
        _stateMachine.StateChanged += OnIslandStateChanged;
        _settingsService.SettingsChanged += OnSettingsChanged;
        Pulse.Core.Localization.AppLocalization.LanguageChanged += OnAppLanguageChanged;
        PreviousCommand = new AsyncCommand(() => _playbackController.PreviousAsync());
        PlayPauseCommand = new AsyncCommand(() => _playbackController.TogglePlayPauseAsync());
        NextCommand = new AsyncCommand(() => _playbackController.NextAsync());
        SeekBackwardCommand = new AsyncCommand(() => SeekByOffsetAsync(TimeSpan.FromSeconds(-15)));
        SeekForwardCommand = new AsyncCommand(() => SeekByOffsetAsync(TimeSpan.FromSeconds(15)));
        ToggleShuffleCommand = new RelayCommand(() => IsShuffleEnabled = !IsShuffleEnabled);
        ToggleFavoriteCommand = new RelayCommand(() => IsFavorite = !IsFavorite);
        _mediaSessionService.CurrentTrackChanged += OnCurrentTrackChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private string? _lastArtworkKey;

    public MediaTrack? CurrentTrack
    {
        get => _currentTrack;
        private set
        {
            var artworkChanged = HasArtworkChanged(value);
            if (SetProperty(ref _currentTrack, value))
            {
                OnPropertyChanged(nameof(HasTrack));
                OnPropertyChanged(nameof(CurrentTrackTitle));
                OnPropertyChanged(nameof(IsPlaying));
                OnPropertyChanged(nameof(CanTogglePlayback));
                OnPropertyChanged(nameof(CanGoNext));
                OnPropertyChanged(nameof(CanGoPrevious));
                OnPropertyChanged(nameof(PlaybackLabel));
                OnPropertyChanged(nameof(PlayPauseGlyph));
                OnPropertyChanged(nameof(AppDisplayName));
                OnPropertyChanged(nameof(AppBadgeText));
                OnPropertyChanged(nameof(IsSpotify));
                OnPropertyChanged(nameof(PositionLabel));
                OnPropertyChanged(nameof(DurationLabel));
                OnPropertyChanged(nameof(SeekControlsVisibility));
                OnPropertyChanged(nameof(SeekPercent));
                if (artworkChanged)
                {
                    _ = UpdateArtworkAsync(value?.Artwork);
                }
            }
        }
    }

    private bool HasArtworkChanged(MediaTrack? newTrack)
    {
        var newKey = newTrack is null
            ? null
            : $"{newTrack.SourceApplicationId}|{newTrack.Title}|{newTrack.Artist}|{newTrack.Album}|{newTrack.Artwork?.Length ?? 0}";
        if (_lastArtworkKey == newKey)
        {
            return false;
        }
        _lastArtworkKey = newKey;
        return true;
    }

    public bool HasTrack => CurrentTrack is not null;
    public bool IsPlaying => CurrentTrack?.PlaybackStatus == PlaybackStatus.Playing;
    public string AppDisplayName
        => MediaAppIdentity.ResolveDisplayName(CurrentTrack?.SourceApplicationId);

    public string AppBadgeText
        => MediaAppIdentity.ResolveBadgeText(AppDisplayName);

    private Task SeekByOffsetAsync(TimeSpan delta)
    {
        if (CurrentTrack is { Position: var pos, Duration: var dur })
        {
            var target = PlaybackPosition.Offset(pos, delta, dur);
            _currentTrack = CurrentTrack with { Position = target };
            OnPropertyChanged(nameof(PositionLabel));
            OnPropertyChanged(nameof(SeekPercent));
        }

        return delta < TimeSpan.Zero
            ? ExecuteSeekAsync(() => _playbackController.SeekBackwardAsync(-delta))
            : ExecuteSeekAsync(() => _playbackController.SeekForwardAsync(delta));
    }
    public bool IsSpotify => CurrentTrack?.SourceApplicationId?.Contains("Spotify", StringComparison.OrdinalIgnoreCase) == true;
    public IslandState CurrentIslandState => _stateMachine.CurrentState;
    public bool IsIdle => CurrentIslandState == IslandState.Idle;
    public bool IsExpanded => CurrentIslandState == IslandState.Expanded;
    public bool IsCompact => CurrentIslandState.IsCompactPill();
    /// <summary>
    /// Collapsing renders the compact layout while the card shrinks, so the compact
    /// content must be laid out for the whole shrink — otherwise the pill is blank.
    /// </summary>
    public bool ShowsCompactContent => CurrentIslandState.ShowsCompactContent();
    public bool ShowSeekControls => _settingsService.Current.ShowSeekControls;
    public bool NotificationsPaused => _settingsService.Current.NotificationsPaused;
    public Microsoft.UI.Xaml.Visibility IdleVisibility => !HasTrack && CurrentIslandState is (IslandState.Idle or IslandState.Hover)
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility CompactVisibility => ShowsCompactContent ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility ExpandedVisibility => IsExpanded ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility SeekPanelVisibility => ShowSeekControls ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public bool AutoCollapse => _settingsService.Current.AutoCollapse;
    public bool EnableHoverExpand => _settingsService.Current.EnableHoverExpand;
    public int HoverExpandDelayMs => _settingsService.Current.HoverExpandDelayMs;
    public bool AutoHideOnFullscreen => _settingsService.Current.AutoHideOnFullscreen;
    public bool DynamicColorTint => _settingsService.Current.DynamicColorTint;
    public bool ShowEqualizer => _settingsService.Current.ShowEqualizer;
    public bool UseTransparency => _settingsService.Current.UseTransparency;
    public int TransparencyLevel => _settingsService.Current.TransparencyLevel;
    public int ArtworkTintStrength => _settingsService.Current.ArtworkTintStrength;
    public int MotionSpeed => _settingsService.Current.MotionSpeed;
    public int TopOffset => _settingsService.Current.TopOffset;
    public double IslandScale => _settingsService.Current.IslandScale / 100d;
    public string AnimationIntensity => _settingsService.Current.AnimationIntensity;
    public string Theme => _settingsService.Current.Theme;
    public string PreferredMonitorDeviceName => _settingsService.Current.PreferredMonitorDeviceName;
    public int HorizontalOffset => _settingsService.Current.HorizontalOffset;
    public int AutoCollapseDelayMs => _settingsService.Current.AutoCollapseDelayMs;
    public string CompactClickAction => _settingsService.Current.CompactClickAction;
    public string HoverAction => _settingsService.Current.HoverAction;
    public bool Use24HourClock => _settingsService.Current.Use24HourClock;
    public string TemperatureUnit => _settingsService.Current.TemperatureUnit;
    public bool ShowLyrics => _settingsService.Current.ShowLyrics;
    public int FocusDefaultMinutes => _settingsService.Current.FocusDefaultMinutes;
    public int FocusBreakMinutes => _settingsService.Current.FocusBreakMinutes;
    public int FocusCustomMinutes => _settingsService.Current.FocusCustomMinutes;
    public bool EnableGlobalHotkeys => _settingsService.Current.EnableGlobalHotkeys;
    public bool ScreenshotNotifications => _settingsService.Current.ScreenshotNotifications;
    public bool DoNotDisturb => _settingsService.Current.DoNotDisturb;
    public bool CanTogglePlayback => CurrentTrack is { CanPlay: true } or { CanPause: true };
    public string? SourceAppUserModelId => CurrentTrack?.SourceApplicationId;
    public bool CanGoNext => CurrentTrack?.CanNext == true;
    public bool CanGoPrevious => CurrentTrack?.CanPrevious == true;
    public ImageSource? ArtworkImage => _artworkImage;
    public ImageSource? CompactArtworkImage => _compactArtworkImage;
    public bool HasArtwork => _artworkImage is not null;
    public Microsoft.UI.Xaml.Visibility ArtworkFallbackVisibility => HasArtwork
        ? Microsoft.UI.Xaml.Visibility.Collapsed
        : Microsoft.UI.Xaml.Visibility.Visible;
    public uint ArtworkAccentColor => _artworkAccentColor;
    public bool HasLyrics => _lyrics?.HasLyrics == true;
    public string CurrentLyricLine => _currentLyricLine;
    public string NextLyricLine => _nextLyricLine;
    public bool IsScrubbing { get; private set; }
    public string PlaybackLabel => CurrentTrack?.PlaybackStatus == PlaybackStatus.Playing ? "Pause" : "Play";
    public string PlayPauseGlyph => CurrentTrack?.PlaybackStatus == PlaybackStatus.Playing ? "\uE769" : "\uE768";
    public string PositionLabel
    {
        get
        {
            if (IsScrubbing && _seekPreviewPercent is { } pct && CurrentTrack?.Duration is { } duration)
            {
                var previewPos = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * pct / 100);
                return FormatTime(previewPos);
            }
            return FormatTime(CurrentTrack?.Position);
        }
    }
    public string DurationLabel => FormatTime(CurrentTrack?.Duration);
    public double SeekPercent
    {
        get => _seekPreviewPercent ?? (CurrentTrack?.Duration is { Ticks: > 0 } duration
            ? Math.Clamp(CurrentTrack.Position.TotalMilliseconds / duration.TotalMilliseconds * 100, 0, 100)
            : 0);
        set
        {
            var bounded = Math.Clamp(value, 0, 100);
            if (_seekPreviewPercent != bounded)
            {
                _seekPreviewPercent = bounded;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PositionLabel));
            }
        }
    }
    public string CurrentTrackTitle => CurrentTrack?.Title ?? Pulse.Core.Localization.AppLocalization.Get("Media_StartMusic");
    public string SeekStatus => _seekStatus ?? Pulse.Core.Localization.AppLocalization.Get("Media_WindowsSession");
    public Microsoft.UI.Xaml.Visibility SeekControlsVisibility => CurrentTrack?.CanSeek == true
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;

    public AsyncCommand PreviousCommand { get; }
    public AsyncCommand PlayPauseCommand { get; }
    public AsyncCommand NextCommand { get; }
    public AsyncCommand SeekBackwardCommand { get; }
    public AsyncCommand SeekForwardCommand { get; }
    public RelayCommand ToggleShuffleCommand { get; }
    public RelayCommand ToggleFavoriteCommand { get; }

    private bool _isShuffleEnabled;
    public bool IsShuffleEnabled
    {
        get => _isShuffleEnabled;
        set
        {
            if (SetProperty(ref _isShuffleEnabled, value))
            {
                OnPropertyChanged(nameof(ShuffleBrush));
            }
        }
    }

    private bool _isFavorite;
    public bool IsFavorite
    {
        get => _isFavorite;
        set
        {
            if (SetProperty(ref _isFavorite, value))
            {
                OnPropertyChanged(nameof(FavoriteGlyph));
                OnPropertyChanged(nameof(FavoriteBrush));
            }
        }
    }

    public string FavoriteGlyph => IsFavorite ? "\uEB52" : "\uEB51";

    public Microsoft.UI.Xaml.Media.SolidColorBrush ShuffleBrush => IsShuffleEnabled ? _shuffleActiveBrush : _controlInactiveBrush;

    public Microsoft.UI.Xaml.Media.SolidColorBrush FavoriteBrush => IsFavorite ? _favoriteActiveBrush : _controlInactiveBrush;

    public async Task InitializeAsync()
    {
        if (_isInitialized)
        {
            return;
        }

        try
        {
            await _mediaSessionService.InitializeAsync();
            _isInitialized = true;
            CurrentTrack = _mediaSessionService.CurrentTrack;
            _stateMachine.SetHasMedia(CurrentTrack is not null);
        }
        catch (Exception ex)
        {
            CrashLogger.Write("MediaViewModel.InitializeAsync", ex);
            CurrentTrack = null;
        }
    }

    public async Task RefreshSessionAsync()
    {
        try
        {
            await _mediaSessionService.RefreshAsync();
        }
        catch (Exception ex)
        {
            CrashLogger.Write("MediaViewModel.RefreshSessionAsync", ex);
        }
    }

    public Task<bool> SeekToPercentAsync(double percent)
    {
        if (CurrentTrack?.Duration is not { } duration)
        {
            return Task.FromResult(false);
        }

        var boundedPercent = Math.Clamp(percent, 0, 100);
        var position = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * boundedPercent / 100);
        if (CurrentTrack is not null)
        {
            _currentTrack = CurrentTrack with { Position = position };
            OnPropertyChanged(nameof(PositionLabel));
            OnPropertyChanged(nameof(SeekPercent));
        }
        return ExecuteSeekAsync(() => _playbackController.SeekAsync(position));
    }

    public void BeginScrub(double percent)
    {
        IsScrubbing = true;
        _seekPreviewPercent = Math.Clamp(percent, 0, 100);
        OnPropertyChanged(nameof(IsScrubbing));
        OnPropertyChanged(nameof(SeekPercent));
        OnPropertyChanged(nameof(PositionLabel));
    }

    public void UpdateScrub(double percent)
    {
        if (!IsScrubbing)
        {
            return;
        }

        _seekPreviewPercent = Math.Clamp(percent, 0, 100);
        OnPropertyChanged(nameof(SeekPercent));
        OnPropertyChanged(nameof(PositionLabel));
    }

    public async Task<bool> EndScrubAsync(double percent)
    {
        var bounded = Math.Clamp(percent, 0, 100);
        _seekPreviewPercent = bounded;
        bool result = false;
        try
        {
            if (CurrentTrack?.Duration is { } duration)
            {
                var targetPosition = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * bounded / 100);
                if (CurrentTrack is not null)
                {
                    _currentTrack = CurrentTrack with { Position = targetPosition };
                }
                result = await ExecuteSeekAsync(() => _playbackController.SeekAsync(targetPosition));
            }
        }
        catch (Exception)
        {
            result = false;
        }
        finally
        {
            _seekPreviewPercent = null;
            IsScrubbing = false;
            _lastTickTime = DateTimeOffset.UtcNow;
            OnPropertyChanged(nameof(IsScrubbing));
            OnPropertyChanged(nameof(SeekPercent));
            OnPropertyChanged(nameof(PositionLabel));
        }
        return result;
    }

    public void OnPointerEntered()
    {
        _stateTimer.Stop();
        if (_stateMachine.CurrentState == IslandState.Collapsing)
        {
            _stateMachine.SetHovered(true);
            return;
        }
        if (EnableHoverExpand)
        {
            _stateMachine.SetHovered(true);
        }
    }

    public void OnPointerExited()
    {
        _stateMachine.SetHovered(false);
    }

    public void ToggleExpanded()
    {
        _stateMachine.ToggleExpanded();
        _stateTimer.Stop();
        if (_stateMachine.CurrentState == IslandState.Expanded)
        {
            _eventRouter?.LockUserInteraction();
        }
        else
        {
            _eventRouter?.UnlockUserInteraction();
        }
    }

    public void Collapse()
    {
        if (CurrentIslandState == IslandState.Expanded)
        {
            _stateMachine.ToggleExpanded();
            _eventRouter?.UnlockUserInteraction();
        }
    }

    public void CompleteCollapse() => _stateMachine.CompleteCollapse();

    public void ShowNotificationState()
    {
        _stateMachine.ShowNotification();
        _stateTimer.Interval = TimeSpan.FromSeconds(2.4);
        _stateTimer.Start();
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        _mediaSessionService.CurrentTrackChanged -= OnCurrentTrackChanged;
        _settingsService.SettingsChanged -= OnSettingsChanged;
        Pulse.Core.Localization.AppLocalization.LanguageChanged -= OnAppLanguageChanged;
        _stateMachine.StateChanged -= OnIslandStateChanged;
        _stateTimer.Stop();
        _stateTimer.Tick -= OnStateTimerTick;
        _playbackTicker.Stop();
        _playbackTicker.Tick -= OnPlaybackTickerTick;
        try { _lyricsCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _lyricsCts?.Dispose(); } catch (ObjectDisposedException) { }
        _lyricsCts = null;
        _lyricsService.Dispose();
        return ValueTask.CompletedTask;
    }

    private void OnCurrentTrackChanged(object? sender, MediaTrack? track)
    {
        if (_disposed)
        {
            return;
        }

        if (_dispatcherQueue.HasThreadAccess)
        {
            ApplyTrackUpdate(track);
            return;
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!_disposed)
            {
                ApplyTrackUpdate(track);
            }
        });
    }

    private void ApplyTrackUpdate(MediaTrack? track)
    {
        if (_disposed)
        {
            return;
        }

        var oldTrack = CurrentTrack;
        var changedTrack = track is not null && (oldTrack is null || track.Title != oldTrack.Title || track.Artist != oldTrack.Artist || track.SourceApplicationId != oldTrack.SourceApplicationId);
        CurrentTrack = track;
        OnPropertyChanged(nameof(SourceAppUserModelId));
        if (changedTrack)
        {
            _ = UpdateLyricsAsync(track);
        }
        _lastTickTime = DateTimeOffset.UtcNow;
        UpdatePlaybackTickerState();

        _stateMachine.SetHasMedia(track is not null);
        if (track is not null)
        {
            _eventRouter?.Publish(new MediaEvent(
                "active_media",
                track,
                track.PlaybackStatus == PlaybackStatus.Playing,
                DateTimeOffset.UtcNow));
        }
        else
        {
            _eventRouter?.Dismiss("active_media");
        }

        if (changedTrack && !NotificationsPaused && !DoNotDisturb && _stateMachine.ShowTrackChanged())
        {
            _stateTimer.Interval = TimeSpan.FromSeconds(2.4);
            _stateTimer.Start();
        }
    }

    private bool _presentationPaused;

    public void SetPresentationPaused(bool paused)
    {
        if (_disposed || _presentationPaused == paused)
        {
            return;
        }

        _presentationPaused = paused;
        UpdatePlaybackTickerState();
    }

    private void UpdatePlaybackTickerState()
    {
        if (_disposed || _presentationPaused)
        {
            _playbackTicker.Stop();
            return;
        }

        if (IsExpanded && CurrentTrack?.PlaybackStatus == PlaybackStatus.Playing)
        {
            AdvancePlaybackPositionFromClock();
            if (!_playbackTicker.IsRunning)
            {
                _playbackTicker.Start();
            }
        }
        else
        {
            _playbackTicker.Stop();
        }
    }

    private void AdvancePlaybackPositionFromClock()
    {
        var now = DateTimeOffset.UtcNow;
        var elapsed = now - _lastTickTime;
        _lastTickTime = now;

        if (IsScrubbing || CurrentTrack is not { PlaybackStatus: PlaybackStatus.Playing, Duration: { Ticks: > 0 } duration } track)
        {
            return;
        }

        if (elapsed <= TimeSpan.Zero || elapsed > TimeSpan.FromMinutes(30))
        {
            return;
        }

        var newPos = track.Position + elapsed;
        if (newPos > duration)
        {
            newPos = duration;
        }

        _currentTrack = track with { Position = newPos };
        UpdateActiveLyric(newPos);
        OnPropertyChanged(nameof(PositionLabel));
        OnPropertyChanged(nameof(SeekPercent));
    }

    private void OnPlaybackTickerTick(DispatcherQueueTimer sender, object args)
    {
        if (_disposed || !IsExpanded)
        {
            sender.Stop();
            return;
        }

        AdvancePlaybackPositionFromClock();
    }

    private void OnStateTimerTick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();
        // The timer only retires transient announcements. It must never collapse an
        // island the user opened: expanded presentations stay open until dismissed.
        if (CurrentIslandState is IslandState.TrackChanged or IslandState.Notification)
        {
            _stateMachine.ReturnToCompact(HasTrack, restoreHoverIfHovered: EnableHoverExpand);
        }
    }

    private async Task<bool> ExecuteSeekAsync(Func<Task<bool>> execute)
    {
        var succeeded = await execute();
        _seekPreviewPercent = null;
        OnPropertyChanged(nameof(SeekPercent));
        _seekStatus = succeeded
            ? Pulse.Core.Localization.AppLocalization.Get("Media_PositionUpdated")
            : Pulse.Core.Localization.AppLocalization.Get("Media_SeekUnsupported");
        OnPropertyChanged(nameof(SeekStatus));
        return succeeded;
    }

    private void OnIslandStateChanged(object? sender, IslandState state)
    {
        if (state == IslandState.Expanded)
        {
            _eventRouter?.LockUserInteraction();
        }
        else
        {
            _eventRouter?.UnlockUserInteraction();
        }

        OnPropertyChanged(nameof(CurrentIslandState));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsExpanded));
        OnPropertyChanged(nameof(IsCompact));
        OnPropertyChanged(nameof(IdleVisibility));
        OnPropertyChanged(nameof(CompactVisibility));
        OnPropertyChanged(nameof(ExpandedVisibility));
        UpdatePlaybackTickerState();
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        if (_disposed)
        {
            return;
        }

        if (!_dispatcherQueue.HasThreadAccess)
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (!_disposed)
                {
                    ApplySettingsChanged(settings);
                }
            });
            return;
        }

        ApplySettingsChanged(settings);
    }

    private void ApplySettingsChanged(AppSettings settings)
    {
        var prev = _lastAppliedSettings;
        _lastAppliedSettings = settings;

        if (prev.ShowSeekControls != settings.ShowSeekControls)
        {
            OnPropertyChanged(nameof(ShowSeekControls));
            OnPropertyChanged(nameof(SeekPanelVisibility));
        }
        if (prev.NotificationsPaused != settings.NotificationsPaused) OnPropertyChanged(nameof(NotificationsPaused));
        if (prev.AutoCollapse != settings.AutoCollapse) OnPropertyChanged(nameof(AutoCollapse));
        if (prev.EnableHoverExpand != settings.EnableHoverExpand) OnPropertyChanged(nameof(EnableHoverExpand));
        if (prev.HoverExpandDelayMs != settings.HoverExpandDelayMs) OnPropertyChanged(nameof(HoverExpandDelayMs));
        if (prev.AutoHideOnFullscreen != settings.AutoHideOnFullscreen) OnPropertyChanged(nameof(AutoHideOnFullscreen));
        if (prev.DynamicColorTint != settings.DynamicColorTint) OnPropertyChanged(nameof(DynamicColorTint));
        if (prev.ShowEqualizer != settings.ShowEqualizer) OnPropertyChanged(nameof(ShowEqualizer));
        if (prev.UseTransparency != settings.UseTransparency) OnPropertyChanged(nameof(UseTransparency));
        if (prev.TransparencyLevel != settings.TransparencyLevel) OnPropertyChanged(nameof(TransparencyLevel));
        if (prev.ArtworkTintStrength != settings.ArtworkTintStrength) OnPropertyChanged(nameof(ArtworkTintStrength));
        if (prev.MotionSpeed != settings.MotionSpeed) OnPropertyChanged(nameof(MotionSpeed));
        if (prev.TopOffset != settings.TopOffset) OnPropertyChanged(nameof(TopOffset));
        if (prev.IslandScale != settings.IslandScale) OnPropertyChanged(nameof(IslandScale));
        if (!string.Equals(prev.AnimationIntensity, settings.AnimationIntensity, StringComparison.Ordinal)) OnPropertyChanged(nameof(AnimationIntensity));
        if (!string.Equals(prev.Theme, settings.Theme, StringComparison.Ordinal)) OnPropertyChanged(nameof(Theme));
        if (!string.Equals(prev.PreferredMonitorDeviceName, settings.PreferredMonitorDeviceName, StringComparison.Ordinal)) OnPropertyChanged(nameof(PreferredMonitorDeviceName));
        if (prev.HorizontalOffset != settings.HorizontalOffset) OnPropertyChanged(nameof(HorizontalOffset));
        if (prev.AutoCollapseDelayMs != settings.AutoCollapseDelayMs) OnPropertyChanged(nameof(AutoCollapseDelayMs));
        if (!string.Equals(prev.CompactClickAction, settings.CompactClickAction, StringComparison.Ordinal)) OnPropertyChanged(nameof(CompactClickAction));
        if (!string.Equals(prev.HoverAction, settings.HoverAction, StringComparison.Ordinal)) OnPropertyChanged(nameof(HoverAction));
        if (prev.Use24HourClock != settings.Use24HourClock) OnPropertyChanged(nameof(Use24HourClock));
        if (!string.Equals(prev.TemperatureUnit, settings.TemperatureUnit, StringComparison.Ordinal)) OnPropertyChanged(nameof(TemperatureUnit));
        if (prev.ShowLyrics != settings.ShowLyrics) OnPropertyChanged(nameof(ShowLyrics));
        if (prev.FocusDefaultMinutes != settings.FocusDefaultMinutes) OnPropertyChanged(nameof(FocusDefaultMinutes));
        if (prev.FocusBreakMinutes != settings.FocusBreakMinutes) OnPropertyChanged(nameof(FocusBreakMinutes));
        if (prev.FocusCustomMinutes != settings.FocusCustomMinutes) OnPropertyChanged(nameof(FocusCustomMinutes));
        if (prev.EnableGlobalHotkeys != settings.EnableGlobalHotkeys) OnPropertyChanged(nameof(EnableGlobalHotkeys));
        if (prev.ScreenshotNotifications != settings.ScreenshotNotifications) OnPropertyChanged(nameof(ScreenshotNotifications));
        if (prev.DoNotDisturb != settings.DoNotDisturb) OnPropertyChanged(nameof(DoNotDisturb));

        if (_lastShowLyrics != settings.ShowLyrics)
        {
            _lastShowLyrics = settings.ShowLyrics;
            _ = UpdateLyricsAsync(CurrentTrack);
        }

        if (!settings.AutoCollapse)
        {
            _stateTimer.Stop();
        }
    }

    private async Task UpdateLyricsAsync(MediaTrack? track)
    {
        var prevCts = _lyricsCts;
        if (!_settingsService.Current.ShowLyrics)
        {
            _lyricsCts = null;
            if (prevCts is not null)
            {
                try { prevCts.Cancel(); } catch (ObjectDisposedException) { }
            }

            _lyricsLookupKey = null;
            _lyrics = null;
            _lyricStatusKey = "Media_LyricsOff";
            SetLyricLines(Pulse.Core.Localization.AppLocalization.Get("Media_LyricsOff"), string.Empty);
            OnPropertyChanged(nameof(HasLyrics));
            return;
        }

        var cts = new CancellationTokenSource();
        _lyricsCts = cts;
        if (prevCts is not null)
        {
            try { prevCts.Cancel(); } catch (ObjectDisposedException) { }
        }

        try
        {
            var lookupKey = track is null ? null : string.Join("|", track.Title, track.Artist, track.Album, track.Duration?.TotalSeconds.ToString("0"));
            _lyricsLookupKey = lookupKey;
            _lyrics = null;
            _lyricStatusKey = "Media_SearchingLyrics";
            SetLyricLines(Pulse.Core.Localization.AppLocalization.Get("Media_SearchingLyrics"), string.Empty);
            OnPropertyChanged(nameof(HasLyrics));

            if (track is null || string.IsNullOrWhiteSpace(track.Title) || string.IsNullOrWhiteSpace(track.Artist))
            {
                _lyricStatusKey = "Media_NoLyrics";
            SetLyricLines(Pulse.Core.Localization.AppLocalization.Get("Media_NoLyrics"), string.Empty);
                return;
            }

            var lyrics = await _lyricsService.FindLyricsAsync(track.Title, track.Artist, track.Album, track.Duration, cts.Token);
            if (_disposed || cts.IsCancellationRequested || _lyricsLookupKey != lookupKey)
            {
                return;
            }

            _lyrics = lyrics;
            OnPropertyChanged(nameof(HasLyrics));
            UpdateActiveLyric(track.Position);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            CrashLogger.Write("MediaViewModel.UpdateLyricsAsync", ex);
        }
        finally
        {
            if (ReferenceEquals(_lyricsCts, cts))
            {
                _lyricsCts = null;
            }

            cts.Dispose();
        }
    }

    private void UpdateActiveLyric(TimeSpan position)
    {
        if (_lyrics is null)
        {
            _lyricStatusKey = "Media_NoLyrics";
            SetLyricLines(Pulse.Core.Localization.AppLocalization.Get("Media_NoLyrics"), string.Empty);
            return;
        }

        if (_lyrics.Lines.Count > 0)
        {
            var index = 0;
            for (var i = 0; i < _lyrics.Lines.Count; i++)
            {
                if (_lyrics.Lines[i].Time <= position)
                {
                    index = i;
                }
                else
                {
                    break;
                }
            }

            _lyricStatusKey = null;
            SetLyricLines(_lyrics.Lines[index].Text, index + 1 < _lyrics.Lines.Count ? _lyrics.Lines[index + 1].Text : string.Empty);
            return;
        }

        var plainLines = _lyrics.PlainLines;
        _lyricStatusKey = plainLines.Count > 0 ? null : "Media_LyricsFound";
        SetLyricLines(plainLines.Count > 0 ? plainLines[0] : Pulse.Core.Localization.AppLocalization.Get("Media_LyricsFound"), plainLines.Count > 1 ? plainLines[1] : string.Empty);
    }

    private void OnAppLanguageChanged(object? sender, string languageCode)
    {
        if (_disposed)
        {
            return;
        }

        if (_dispatcherQueue.HasThreadAccess)
        {
            NotifyLocalizationChanged();
        }
        else
        {
            _dispatcherQueue.TryEnqueue(NotifyLocalizationChanged);
        }
    }

    private void NotifyLocalizationChanged()
    {
        if (_disposed)
        {
            return;
        }

        OnPropertyChanged(nameof(CurrentTrackTitle));
        OnPropertyChanged(nameof(SeekStatus));
        if (_lyricStatusKey is not null)
        {
            SetLyricLines(Pulse.Core.Localization.AppLocalization.Get(_lyricStatusKey), string.Empty);
        }
    }

    private string? _lyricStatusKey = "Media_SearchingLyrics";

    private void SetLyricLines(string current, string next)
    {
        if (_currentLyricLine != current)
        {
            _currentLyricLine = current;
            OnPropertyChanged(nameof(CurrentLyricLine));
        }

        if (_nextLyricLine != next)
        {
            _nextLyricLine = next;
            OnPropertyChanged(nameof(NextLyricLine));
        }
    }

    private async Task UpdateArtworkAsync(byte[]? artwork)
    {
        var expectedKey = _lastArtworkKey;
        if (_disposed || artwork is null || artwork.Length == 0)
        {
            SetArtworkState(null, null, 0xFF007AFFu);
            return;
        }

        try
        {
            var processed = await DecodeAndProcessArtworkAsync(artwork);
            if (_disposed || !string.Equals(_lastArtworkKey, expectedKey, StringComparison.Ordinal))
            {
                return;
            }

            if (processed is null)
            {
                SetArtworkState(null, null, 0xFF007AFFu);
                return;
            }

            var expandedBitmap = CreateWriteableBitmap(processed.Value.ExpandedBgra, ArtworkBitmapProcessor.ExpandedTargetSizePx);
            var compactBitmap = CreateWriteableBitmap(processed.Value.CompactBgra, ArtworkBitmapProcessor.CompactTargetSizePx);
            SetArtworkState(expandedBitmap, compactBitmap, processed.Value.AccentArgb);
        }
        catch (Exception)
        {
            if (_disposed || !string.Equals(_lastArtworkKey, expectedKey, StringComparison.Ordinal))
            {
                return;
            }

            SetArtworkState(null, null, 0xFF007AFFu);
        }
    }

    private void SetArtworkState(ImageSource? expanded, ImageSource? compact, uint accentColor)
    {
        _artworkImage = expanded;
        _compactArtworkImage = compact;
        _artworkAccentColor = accentColor;
        OnPropertyChanged(nameof(ArtworkImage));
        OnPropertyChanged(nameof(CompactArtworkImage));
        OnPropertyChanged(nameof(HasArtwork));
        OnPropertyChanged(nameof(ArtworkFallbackVisibility));
        OnPropertyChanged(nameof(ArtworkAccentColor));
    }

    private static Task<(byte[] ExpandedBgra, byte[] CompactBgra, uint AccentArgb)?> DecodeAndProcessArtworkAsync(byte[] artwork)
    {
        return Task.Run(async () =>
        {
            using var memoryStream = new MemoryStream(artwork, writable: false);
            using var stream = memoryStream.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream).AsTask().ConfigureAwait(false);
            var (scaledW, scaledH) = ArtworkBitmapProcessor.ComputeDecodeDimensions(decoder.PixelWidth, decoder.PixelHeight);
            if (scaledW == 0 || scaledH == 0)
            {
                return null;
            }

            var transform = new BitmapTransform
            {
                ScaledWidth = scaledW,
                ScaledHeight = scaledH,
                InterpolationMode = BitmapInterpolationMode.Fant
            };
            var pixels = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Straight,
                transform,
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.DoNotColorManage).AsTask().ConfigureAwait(false);
            var straightPixels = pixels.DetachPixelData();

            var swappedAxes = decoder.OrientedPixelWidth != decoder.PixelWidth;
            var pixelW = (int)(swappedAxes ? scaledH : scaledW);
            var pixelH = (int)(swappedAxes ? scaledW : scaledH);
            if (pixelW <= 0 || pixelH <= 0 || straightPixels.Length < checked(pixelW * pixelH * 4))
            {
                return null;
            }

            var accent = ArtworkBitmapProcessor.ExtractAccentColorFromBgra8(straightPixels, pixelW, pixelH);
            var expandedBgra = ArtworkBitmapProcessor.CreateSoftEdgeSquarePremultipliedBgra8(
                straightPixels,
                pixelW,
                pixelH,
                ArtworkBitmapProcessor.ExpandedTargetSizePx,
                ArtworkBitmapProcessor.ExpandedCornerRadiusRatio,
                ArtworkBitmapProcessor.ExpandedFeatherRatio,
                ArtworkBitmapProcessor.ExpandedOuterInsetRatio);
            var compactBgra = ArtworkBitmapProcessor.CreateSoftEdgeSquarePremultipliedBgra8(
                straightPixels,
                pixelW,
                pixelH,
                ArtworkBitmapProcessor.CompactTargetSizePx,
                ArtworkBitmapProcessor.CompactCornerRadiusRatio,
                ArtworkBitmapProcessor.CompactFeatherRatio,
                ArtworkBitmapProcessor.CompactOuterInsetRatio);
            return ((byte[] ExpandedBgra, byte[] CompactBgra, uint AccentArgb)?)(expandedBgra, compactBgra, accent);
        });
    }

    private static WriteableBitmap CreateWriteableBitmap(byte[] premultipliedBgra, int size)
    {
        var bitmap = new WriteableBitmap(size, size);
        using var pixelStream = bitmap.PixelBuffer.AsStream();
        pixelStream.Write(premultipliedBgra, 0, premultipliedBgra.Length);
        bitmap.Invalidate();
        return bitmap;
    }

    private static string FormatTime(TimeSpan? value)
    {
        if (value is null || value < TimeSpan.Zero)
        {
            return "--:--";
        }

        return value.Value.TotalHours >= 1 ? value.Value.ToString(@"h\:mm\:ss") : value.Value.ToString(@"m\:ss");
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    public void SimulateDemoTrack(string title = "Blinding Lights", string artist = "The Weeknd", string album = "After Hours")
    {
        var track = new MediaTrack
        {
            SourceApplicationId = "Spotify",
            Title = title,
            Artist = artist,
            Album = album,
            Position = TimeSpan.FromSeconds(74),
            Duration = TimeSpan.FromSeconds(200),
            PlaybackStatus = PlaybackStatus.Playing,
            CanPause = true,
            CanPlay = true,
            CanNext = true,
            CanPrevious = true,
            CanSeek = true,
            Artwork = null
        };
        ApplyTrackUpdate(track);
        _artworkAccentColor = 0xFFFF0055u;
        OnPropertyChanged(nameof(ArtworkAccentColor));
        OnPropertyChanged(nameof(PositionLabel));
        OnPropertyChanged(nameof(DurationLabel));
        OnPropertyChanged(nameof(SeekPercent));
        OnPropertyChanged(nameof(HasTrack));
        OnPropertyChanged(nameof(IsPlaying));
    }

    public void ClearDemoTrack()
    {
        ApplyTrackUpdate(null);
        OnPropertyChanged(nameof(HasTrack));
        OnPropertyChanged(nameof(IsPlaying));
    }

    public void ToggleDemoTrack()
    {
        if (HasTrack)
        {
            ClearDemoTrack();
        }
        else
        {
            SimulateDemoTrack();
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
