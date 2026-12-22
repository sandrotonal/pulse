using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Pulse.Core.Events;
using Pulse.Core.Interfaces;
using Pulse.Core.Models;
using Pulse.Core.Services;
using Pulse.Core.Services.Weather;
using Pulse.Services.Glass;
using Pulse.Services.System;

namespace Pulse.ViewModels;

public sealed partial class IslandViewModel : INotifyPropertyChanged, IDisposable
{
    public const int PageCount = 5;
    public int VisiblePageCount => IsDeveloperWorkspaceEnabled ? 5 : 4;

    private readonly MediaViewModel _media;
    private readonly IEventRouter _eventRouter;
    private readonly IFocusTimerService _focusTimer;
    private readonly ISystemEventService _systemEvents;
    private readonly IFileOperationService _fileOperations;
    private readonly IDropShelfService _dropShelf;
    private readonly ISystemControlService? _systemControl;
    private readonly ISettingsService? _settingsService;
    private readonly IWeatherService? _weatherService;
    private readonly ILocationService? _locationService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer? _idleClockTimer;
    private readonly DispatcherQueueTimer? _idleWeatherTimer;
    private readonly DispatcherQueueTimer? _shelfStatusTimer;
    private readonly bool _ownsDropShelf;
    private bool _isDragHovering;
    private bool _isShelfZipping;
    private string _shelfStatusBanner = string.Empty;
    private int _shelfStatusGeneration;
    private int _quickLookReadGeneration;

    private IslandEvent? _activeEvent;
    private bool _systemMuted;
    private int _batteryPercent = -1;
    private bool _batteryIsCharging;
    private bool _batteryIsLow;
    private bool _batteryOnAc;

    private GeoLocation? _idleLocation;
    private WeatherSnapshot? _idleWeather;
    private bool _idleWeatherStale;
    private bool _idleWeatherInFlight;
    private bool _idleWeatherRefreshPending;
    private CancellationTokenSource? _idleWeatherCts;
    private int _idleWeatherGeneration;
    private DateTimeOffset _nextIdleWeatherAttemptUtc = DateTimeOffset.MinValue;
    private string _lastIdleLocationKey = string.Empty;
    private bool _lastShowIdleWeather;
    private bool _idleMonitoringStarted;
    private bool _powerEventsSubscribed;
    private bool _isSessionLocked;
    private volatile bool _disposed;

    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush BatteryChargingDarkBrush = MakeBrush(0xFF30D158u);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush BatteryChargingLightBrush = MakeBrush(0xFF1E7E34u);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush BatteryLowDarkBrush = MakeBrush(0xFFFF453Au);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush BatteryLowLightBrush = MakeBrush(0xFFD70015u);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush BatteryNeutralDarkBrush = MakeBrush(0xFFFFFFFFu);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush BatteryNeutralLightBrush = MakeBrush(0xFF141518u);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush FocusLightActiveBrush = MakeBrush(0x33000000u);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush FocusLightInactiveBrush = MakeBrush(0x0F000000u);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush FocusDarkActiveBrush = MakeBrush(0x40FFFFFFu);
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush FocusDarkInactiveBrush = MakeBrush(0x14FFFFFFu);

    public IslandViewModel(
        MediaViewModel media,
        IEventRouter eventRouter,
        IFocusTimerService focusTimer,
        ISystemEventService systemEvents,
        IFileOperationService fileOperations,
        DispatcherQueue dispatcherQueue,
        ISystemControlService? systemControl = null,
        ISettingsService? settingsService = null,
        IWeatherService? weatherService = null,
        ILocationService? locationService = null,
        IDropShelfService? dropShelf = null,
        ILocalGitWatcherService? localGitWatcher = null,
        IGitHubWorkspaceService? gitHubWorkspace = null)
    {
        _media = media ?? throw new ArgumentNullException(nameof(media));
        _eventRouter = eventRouter ?? throw new ArgumentNullException(nameof(eventRouter));
        _focusTimer = focusTimer ?? throw new ArgumentNullException(nameof(focusTimer));
        _systemEvents = systemEvents ?? throw new ArgumentNullException(nameof(systemEvents));
        _fileOperations = fileOperations ?? throw new ArgumentNullException(nameof(fileOperations));
        _dispatcherQueue = dispatcherQueue ?? throw new ArgumentNullException(nameof(dispatcherQueue));
        _systemControl = systemControl;
        _settingsService = settingsService;
        _weatherService = weatherService;
        _locationService = locationService;
        if (dropShelf is not null)
        {
            _dropShelf = dropShelf;
            _ownsDropShelf = false;
        }
        else
        {
            _dropShelf = new DropShelfService();
            _ownsDropShelf = true;
        }
        _dropShelf.ItemsChanged += OnDropShelfItemsChanged;

        if (_settingsService is not null)
        {
            _settingsService.SettingsChanged += OnIdleSettingsChanged;
            Pulse.Core.Localization.AppLocalization.LanguageChanged += OnAppLanguageChanged;

            _idleClockTimer = dispatcherQueue.CreateTimer();
            _idleClockTimer.IsRepeating = false;
            _idleClockTimer.Tick += OnIdleClockTick;

            _idleWeatherTimer = dispatcherQueue.CreateTimer();
            _idleWeatherTimer.IsRepeating = false;
            _idleWeatherTimer.Tick += OnIdleWeatherTick;
        }

        if (dispatcherQueue is not null)
        {
            _shelfStatusTimer = dispatcherQueue.CreateTimer();
            _shelfStatusTimer.IsRepeating = false;
            _shelfStatusTimer.Interval = TimeSpan.FromMilliseconds(1800);
            _shelfStatusTimer.Tick += OnShelfStatusTimerTick;
        }

        _media.PropertyChanged += OnMediaPropertyChanged;
        _eventRouter.ActiveEventChanged += OnActiveEventChanged;
        _focusTimer.Tick += OnFocusTimerTick;
        _focusTimer.SessionCompleted += OnFocusSessionCompleted;

        _customFocusMinutes = Math.Clamp(_settingsService?.Current.FocusCustomMinutes ?? 45, 1, 180);

        StartFocusTimerCommand = new RelayCommand(() =>
        {
            _focusTimer.Start(DefaultFocusDuration, DefaultBreakDuration);
            ApplyFocusAutoDnd(enteringFocus: true);
            NotifySplitStateChanged();
        });
        ToggleFocusTimerCommand = new RelayCommand(() =>
        {
            if (_focusTimer.IsRunning)
            {
                _focusTimer.Pause();
            }
            else if (_focusTimer.State == FocusTimerState.Completed)
            {
                // Completed sessions restart as a fresh work session instead of doing nothing.
                _focusTimer.Restart();
                ApplyFocusAutoDnd(enteringFocus: true);
            }
            else
            {
                _focusTimer.Resume();
                ApplyFocusAutoDnd(enteringFocus: !_focusTimer.IsBreak);
            }
            NotifyFocusTick();
            NotifySplitStateChanged();
        });
        ResetFocusTimerCommand = new RelayCommand(() =>
        {
            _focusTimer.Reset();
            ApplyFocusAutoDnd(enteringFocus: false);
            NotifyFocusTick();
            NotifySplitStateChanged();
        });
        SkipFocusSessionCommand = new RelayCommand(() =>
        {
            _focusTimer.SkipToNextSession();
            ApplyFocusAutoDnd(enteringFocus: !_focusTimer.IsBreak && _focusTimer.IsRunning);
            NotifyFocusTick();
            NotifySplitStateChanged();
        });

        ToggleDemoTrackCommand = new RelayCommand(() =>
        {
            _media.ToggleDemoTrack();
            NotifySplitStateChanged();
        });

        ToggleSplitIslandDemoCommand = new RelayCommand(() =>
        {
            if (!_isSplitDemoForced && !IsSplitModeActive)
            {
                if (!_media.HasTrack)
                {
                    _media.SimulateDemoTrack();
                }
                if (!_focusTimer.IsRunning && _focusTimer.State != FocusTimerState.Running)
                {
                    _focusTimer.Start(DefaultFocusDuration, DefaultBreakDuration);
                }
                _isSplitDemoForced = true;
                _media.Collapse();
            }
            else
            {
                _isSplitDemoForced = false;
                _focusTimer.Reset();
                _media.ClearDemoTrack();
                _media.Collapse();
            }
            NotifySplitStateChanged();
        });

        // Real system audio controls (endpoint volume) — subscribe immediately and
        // query WASAPI asynchronously so window startup is never blocked on boot.
        if (_systemControl is not null)
        {
            _systemControl.AudioStateChanged += OnSystemAudioStateChanged;
        }
        SystemToggleMuteCommand = new RelayCommand(ToggleSystemMute);
        ToggleMicMuteCommand = new RelayCommand(ToggleMicMute);
        OpenSoundSwitcherCommand = new RelayCommand(() => _systemControl?.OpenSoundFlyout());
        OpenSoundSettingsCommand = new RelayCommand(() => _systemControl?.OpenSoundSettings());

        CopyAllShelfCommand = new AsyncCommand(async () =>
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                var paths = _dropShelf.GetExistingPaths();
                if (paths.Count == 0)
                {
                    return;
                }

                var copied = await ShelfShellService.CopyPathsToClipboardAsync(paths);
                if (copied)
                {
                    ShowShelfStatus(paths.Count == 1
                        ? Pulse.Core.Localization.AppLocalization.Get("Shelf_CopiedToClipboard")
                        : Pulse.Core.Localization.AppLocalization.Format("Shelf_ItemsCopiedFmt", paths.Count));
                }
            }
            catch (Exception ex)
            {
                CrashLogger.Write("IslandViewModel.CopyAllShelfCommand", ex);
            }
        });

        ZipShelfCommand = new AsyncCommand(async () =>
        {
            if (_disposed || _isShelfZipping || _dropShelf.Items.Count == 0)
            {
                return;
            }

            _isShelfZipping = true;
            ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_ZipPreparing"));
            try
            {
                var zip = await _dropShelf.CreateZipArchiveAsync();
                if (zip is not null)
                {
                    _ = await ShelfShellService.CopyPathsToClipboardAsync([zip.FilePath]);
                    ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_ZipReady"));
                }
                else
                {
                    ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_ZipFailed"));
                }
            }
            catch (Exception ex)
            {
                CrashLogger.Write("IslandViewModel.ZipShelfCommand", ex);
                ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_ZipError"));
            }
            finally
            {
                _isShelfZipping = false;
            }
        });

        ClearShelfCommand = new RelayCommand(() =>
        {
            if (_disposed)
            {
                return;
            }

            _dropShelf.Clear();
            ShowShelfStatus(string.Empty);
        });

        PasteToShelfCommand = new AsyncCommand(async () =>
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                var added = await ShelfShellService.PasteFromClipboardAsync(_dropShelf);
                ShowShelfStatus(added > 0
                    ? (added == 1 ? Pulse.Core.Localization.AppLocalization.Get("Shelf_AddedFromClipboard") : Pulse.Core.Localization.AppLocalization.Format("Shelf_ItemsAddedFmt", added))
                    : Pulse.Core.Localization.AppLocalization.Get("Shelf_ClipboardEmpty"));
            }
            catch (Exception ex)
            {
                CrashLogger.Write("IslandViewModel.PasteToShelfCommand", ex);
            }
        });

        TakeScreenshotCommand = new AsyncCommand(async () =>
        {
            if (_disposed || _systemControl is null)
            {
                return;
            }

            var path = await _systemControl.CaptureScreenshotAsync();
            if (!_disposed && !string.IsNullOrEmpty(path))
            {
                _systemEvents.ReportScreenshotSaved(path);
                if (_dropShelf is not null && (_settingsService?.Current.AutoAddScreenshotsToShelf ?? true))
                {
                    _ = _dropShelf.AddPath(path);
                }
            }
        });

        DismissActiveEventCommand = new RelayCommand(() =>
        {
            if (_activeEvent is not null && _activeEvent.CanDismiss)
            {
                _eventRouter.Dismiss(_activeEvent.Id);
            }
        });

        // Demo test commands for interactive verification
        TestBatteryNotificationCommand = new RelayCommand(() => _systemEvents.ReportBatteryStatus(15, false, true));
        TestBluetoothNotificationCommand = new RelayCommand(() => _systemEvents.ReportBluetoothStatus("AirPods Pro", true));
        TestScreenshotNotificationCommand = new RelayCommand(() => _systemEvents.ReportScreenshotSaved(@"C:\Screenshots\Ekran_01.png"));
        TestFileProgressCommand = new RelayCommand(() =>
        {
            var opId = "demo_file_" + Guid.NewGuid().ToString("N")[..6];
            _ = Task.Run(async () =>
            {
                try
                {
                    for (int pct = 10; pct <= 100; pct += 20)
                    {
                        _fileOperations.ReportProgress(opId, "PulseSetup_x64.msix", pct, 100);
                        await Task.Delay(400);
                    }
                    _fileOperations.ReportCompleted(opId, "PulseSetup_x64.msix", @"C:\Downloads\PulseSetup_x64.msix");
                }
                catch
                {
                    // Ignore demo task failures
                }
            });
        });

        // Presets for Focus Timer (keyed so the UI can highlight the active preset)
        SetFocusTimer25Command = new RelayCommand(() => StartFocusPreset("25", TimeSpan.FromMinutes(25), DefaultBreakDuration));
        SetFocusTimer50Command = new RelayCommand(() => StartFocusPreset("50", TimeSpan.FromMinutes(50), DefaultBreakDuration));
        SetBreakTimer5Command = new RelayCommand(() => StartFocusPreset("5", TimeSpan.FromMinutes(5), DefaultBreakDuration));
        SetBreakTimer15Command = new RelayCommand(() => StartFocusPreset("15", TimeSpan.FromMinutes(15), DefaultBreakDuration));
        ToggleCustomFocusEditorCommand = new RelayCommand(() => IsCustomFocusEditing = !IsCustomFocusEditing);
        CustomFocusPlusCommand = new RelayCommand(() => AdjustAndPersistCustomFocusMinutes(CustomFocusMinutes + 5));
        CustomFocusMinusCommand = new RelayCommand(() => AdjustAndPersistCustomFocusMinutes(CustomFocusMinutes - 5));
        StartCustomFocusCommand = new RelayCommand(() =>
        {
            IsCustomFocusEditing = false;
            StartFocusPreset("custom", TimeSpan.FromMinutes(CustomFocusMinutes), DefaultBreakDuration);
        });

        _activeEvent = _eventRouter.CurrentActiveEvent;
        RefreshBattery();
        SubscribePowerEvents();
        StartSystemPolling();
        InitializeDeveloperWorkspace(localGitWatcher, gitHubWorkspace);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private int _selectedPageIndex;
    public int SelectedPageIndex
    {
        get => _selectedPageIndex;
        set
        {
            var clamped = Math.Clamp(value, 0, VisiblePageCount - 1);
            if (_selectedPageIndex != clamped)
            {
                _selectedPageIndex = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsMediaPageSelected));
                OnPropertyChanged(nameof(IsFocusPageSelected));
                OnPropertyChanged(nameof(IsSystemPageSelected));
                OnPropertyChanged(nameof(IsShelfPageSelected));
                OnPropertyChanged(nameof(IsDevPageSelected));
                OnPropertyChanged(nameof(MediaPageVisibility));
                OnPropertyChanged(nameof(SpotifyBadgeVisibility));
                OnPropertyChanged(nameof(GenericMediaBadgeVisibility));
                OnPropertyChanged(nameof(FocusPageVisibility));
                OnPropertyChanged(nameof(SystemPageVisibility));
                OnPropertyChanged(nameof(ShelfPageVisibility));
                OnPropertyChanged(nameof(DevPageVisibility));
                OnPropertyChanged(nameof(ExpandedHeaderTitle));

                if (clamped == 2)
                {
                    RefreshBattery();
                    RefreshSystemAudio();
                }
                else if (clamped == 4)
                {
                    OnDeveloperPanelOpened();
                }
            }
        }
    }

    public bool IsMediaPageSelected => _selectedPageIndex == 0;
    public bool IsFocusPageSelected => _selectedPageIndex == 1;
    public bool IsSystemPageSelected => _selectedPageIndex == 2;
    public bool IsShelfPageSelected => _selectedPageIndex == 3;
    public bool IsDevPageSelected => _selectedPageIndex == 4 && IsDeveloperWorkspaceEnabled;
    public Microsoft.UI.Xaml.Visibility MediaPageVisibility => SelectedPageIndex == 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility SpotifyBadgeVisibility => (MediaPageVisibility == Microsoft.UI.Xaml.Visibility.Visible && IsSpotify)
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility GenericMediaBadgeVisibility => (MediaPageVisibility == Microsoft.UI.Xaml.Visibility.Visible && !IsSpotify)
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility FocusPageVisibility => SelectedPageIndex == 1 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility SystemPageVisibility => SelectedPageIndex == 2 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility ShelfPageVisibility => SelectedPageIndex == 3 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility DevPageVisibility => SelectedPageIndex == 4 && IsDeveloperWorkspaceEnabled ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public string ExpandedHeaderTitle => _selectedPageIndex switch
    {
        1 => Pulse.Core.Localization.AppLocalization.Get("Island_PageFocus"),
        2 => Pulse.Core.Localization.AppLocalization.Get("Island_PageSystem"),
        3 => HasShelfItems ? Pulse.Core.Localization.AppLocalization.Format("Island_PageShelfCountFmt", ShelfCount) : Pulse.Core.Localization.AppLocalization.Get("Island_PageShelf"),
        4 => string.IsNullOrWhiteSpace(DevRepoHeaderTitle) ? "Git & GitHub" : DevRepoHeaderTitle,
        _ => AppDisplayName
    };

    public void NextPage() => SelectedPageIndex = (SelectedPageIndex + 1) % VisiblePageCount;
    public void PreviousPage() => SelectedPageIndex = (SelectedPageIndex - 1 + VisiblePageCount) % VisiblePageCount;
    public void SelectPage(int index) => SelectedPageIndex = index;

    // ---- Drop Shelf ("Raf") State & Commands ----

    public IDropShelfService DropShelf => _dropShelf;
    public ObservableCollection<ShelfItemViewModel> ShelfItems { get; } = new();
    public int ShelfCount => ShelfItems.Count;
    public bool HasShelfItems => ShelfItems.Count > 0;
    public string ShelfCountText => ShelfCount.ToString(CultureInfo.InvariantCulture);
    public Visibility ShelfEmptyVisibility => !HasShelfItems && !IsQuickLookOpen && !IsQuickNoteOpen ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ShelfPopulatedVisibility => HasShelfItems && !IsQuickLookOpen && !IsQuickNoteOpen ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CompactShelfBadgeVisibility => HasShelfItems && !IsExpanded ? Visibility.Visible : Visibility.Collapsed;

    public bool IsDragHovering
    {
        get => _isDragHovering;
        set
        {
            if (_isDragHovering != value)
            {
                _isDragHovering = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShelfDropPromptText));
                OnPropertyChanged(nameof(ShelfDragOverlayVisibility));
            }
        }
    }

    public Visibility ShelfDragOverlayVisibility => _isDragHovering ? Visibility.Visible : Visibility.Collapsed;

    public string ShelfDropPromptText => _isDragHovering
        ? Pulse.Core.Localization.AppLocalization.Get("Shelf_DropToAdd")
        : Pulse.Core.Localization.AppLocalization.Get("Shelf_DropHint");

    public string ShelfTotalSummary
    {
        get
        {
            if (ShelfItems.Count == 0)
            {
                return string.Empty;
            }

            long totalBytes = 0;
            foreach (var item in ShelfItems)
            {
                totalBytes += item.Model.FileSizeBytes;
            }

            var countLabel = Pulse.Core.Localization.AppLocalization.Format("Shelf_ItemCountFmt", ShelfItems.Count);
            return totalBytes > 0 ? $"{countLabel} · {ShelfItem.FormatByteSize(totalBytes)}" : countLabel;
        }
    }

    public string ShelfStatusBanner => _shelfStatusBanner;
    public Visibility ShelfStatusBannerVisibility => string.IsNullOrWhiteSpace(_shelfStatusBanner)
        ? Visibility.Collapsed
        : Visibility.Visible;
    public Visibility ShelfSummaryVisibility => ShelfStatusBannerVisibility == Visibility.Visible
        ? Visibility.Collapsed
        : Visibility.Visible;

    public AsyncCommand CopyAllShelfCommand { get; }
    public AsyncCommand ZipShelfCommand { get; }
    public RelayCommand ClearShelfCommand { get; }
    public AsyncCommand PasteToShelfCommand { get; }

    public void AddShelfPaths(IEnumerable<string> paths)
    {
        if (_disposed || paths is null)
        {
            return;
        }

        var added = 0;
        foreach (var path in paths)
        {
            if (!string.IsNullOrWhiteSpace(path) && _dropShelf.AddPath(path) is not null)
            {
                added++;
            }
        }

        if (added > 0)
        {
            ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Format("Shelf_ItemsAddedFmt", added));
        }
    }

    private bool? _dndBeforeFocus;

    private void ApplyFocusAutoDnd(bool enteringFocus)
    {
        if (_disposed || _settingsService is null)
        {
            return;
        }

        if (enteringFocus)
        {
            if (_settingsService.Current.FocusAutoDoNotDisturb && !_settingsService.Current.DoNotDisturb)
            {
                _dndBeforeFocus ??= false;
                _ = SetDoNotDisturbAsync(true);
            }
        }
        else if (_dndBeforeFocus is false)
        {
            _dndBeforeFocus = null;
            _ = SetDoNotDisturbAsync(false);
        }
    }

    private ShelfItemViewModel? _quickLookItem;
    private string _quickLookTextPreview = string.Empty;

    public ShelfItemViewModel? QuickLookItem
    {
        get => _quickLookItem;
        private set
        {
            if (!ReferenceEquals(_quickLookItem, value))
            {
                _quickLookItem = value;
                OnPropertyChanged(nameof(QuickLookItem));
                OnPropertyChanged(nameof(IsQuickLookOpen));
                OnPropertyChanged(nameof(ShelfPopulatedVisibility));
                OnPropertyChanged(nameof(QuickLookOverlayVisibility));
                OnPropertyChanged(nameof(QuickLookImageVisibility));
                OnPropertyChanged(nameof(QuickLookTextVisibility));
                OnPropertyChanged(nameof(QuickLookGenericVisibility));
            }
        }
    }

    public bool IsQuickLookOpen => _quickLookItem is not null;
    public Visibility QuickLookOverlayVisibility => IsQuickLookOpen ? Visibility.Visible : Visibility.Collapsed;
    public Visibility QuickLookImageVisibility => _quickLookItem?.IsImage == true ? Visibility.Visible : Visibility.Collapsed;
    public Visibility QuickLookTextVisibility => _quickLookItem is { IsImage: false } && !string.IsNullOrEmpty(_quickLookTextPreview)
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility QuickLookGenericVisibility => _quickLookItem is not null && QuickLookImageVisibility == Visibility.Collapsed && QuickLookTextVisibility == Visibility.Collapsed
        ? Visibility.Visible
        : Visibility.Collapsed;
    public string QuickLookTextPreview
    {
        get => _quickLookTextPreview;
        private set
        {
            if (!string.Equals(_quickLookTextPreview, value, StringComparison.Ordinal))
            {
                _quickLookTextPreview = value;
                OnPropertyChanged(nameof(QuickLookTextPreview));
                OnPropertyChanged(nameof(QuickLookTextVisibility));
                OnPropertyChanged(nameof(QuickLookGenericVisibility));
            }
        }
    }

    private bool _isQuickNoteOpen;
    private string _quickNoteText = string.Empty;

    public bool IsQuickNoteOpen
    {
        get => _isQuickNoteOpen;
        private set
        {
            if (_isQuickNoteOpen != value)
            {
                _isQuickNoteOpen = value;
                OnPropertyChanged(nameof(IsQuickNoteOpen));
                OnPropertyChanged(nameof(QuickNoteOverlayVisibility));
                OnPropertyChanged(nameof(ShelfEmptyVisibility));
                OnPropertyChanged(nameof(ShelfPopulatedVisibility));
            }
        }
    }

    public Visibility QuickNoteOverlayVisibility => _isQuickNoteOpen ? Visibility.Visible : Visibility.Collapsed;

    public string QuickNoteText
    {
        get => _quickNoteText;
        set
        {
            if (!string.Equals(_quickNoteText, value, StringComparison.Ordinal))
            {
                _quickNoteText = value;
                OnPropertyChanged(nameof(QuickNoteText));
            }
        }
    }

    public void OpenQuickNote()
    {
        if (_disposed) return;
        CloseQuickLook();
        QuickNoteText = string.Empty;
        IsQuickNoteOpen = true;
    }

    public void CloseQuickNote()
    {
        IsQuickNoteOpen = false;
        QuickNoteText = string.Empty;
    }

    public async Task SubmitQuickNoteAsync()
    {
        if (_disposed) return;
        var text = QuickNoteText.Trim();
        CloseQuickNote();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        try
        {
            var staged = await _dropShelf.StageTextAsync(text);
            if (!_disposed && staged is not null)
            {
                ShowShelfStatus("Not rafa eklendi");
            }
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.SubmitQuickNoteAsync", ex);
            ShowShelfStatus("Not eklenemedi");
        }
    }

    private static readonly HashSet<string> PreviewableTextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".json", ".cs", ".ts", ".tsx", ".js", ".jsx", ".py",
        ".xml", ".xaml", ".html", ".css", ".sql", ".log", ".csv", ".yml",
        ".yaml", ".ps1", ".ini", ".cfg", ".toml", ".env"
    };

    public void OpenQuickLook(ShelfItemViewModel? item)
    {
        if (_disposed || item is null)
        {
            return;
        }

        var generation = Interlocked.Increment(ref _quickLookReadGeneration);
        QuickLookTextPreview = string.Empty;
        QuickLookItem = item;

        if (!item.IsImage && item.Model.Kind != ShelfItemKind.Folder)
        {
            var ext = Path.GetExtension(item.FilePath);
            if (PreviewableTextExtensions.Contains(ext))
            {
                _ = LoadQuickLookTextPreviewAsync(item, generation);
            }
        }
    }

    private async Task LoadQuickLookTextPreviewAsync(ShelfItemViewModel item, int generation)
    {
        try
        {
            var preview = await Task.Run(() =>
            {
                if (!File.Exists(item.FilePath))
                {
                    return string.Empty;
                }

                using var reader = new StreamReader(item.FilePath, detectEncodingFromByteOrderMarks: true);
                var buffer = new char[1200];
                var read = reader.ReadBlock(buffer, 0, buffer.Length);
                if (read <= 0)
                {
                    return string.Empty;
                }

                var text = new string(buffer, 0, read).TrimEnd();
                if (!reader.EndOfStream)
                {
                    text += "\n…";
                }
                return text;
            }).ConfigureAwait(false);

            if (_disposed || generation != Volatile.Read(ref _quickLookReadGeneration))
            {
                return;
            }

            ApplyOnUi(() =>
            {
                if (!_disposed &&
                    generation == Volatile.Read(ref _quickLookReadGeneration) &&
                    ReferenceEquals(_quickLookItem, item))
                {
                    QuickLookTextPreview = preview;
                }
            });
        }
        catch
        {
            // Keep generic preview fallback when file cannot be read.
        }
    }

    public void CloseQuickLook()
    {
        Interlocked.Increment(ref _quickLookReadGeneration);
        QuickLookTextPreview = string.Empty;
        QuickLookItem = null;
    }

    public void RemoveShelfItem(string itemId)
    {
        if (!_disposed && !string.IsNullOrWhiteSpace(itemId))
        {
            _dropShelf.Remove(itemId);
        }
    }

    public void TogglePinShelfItem(string itemId)
    {
        if (_disposed || string.IsNullOrWhiteSpace(itemId))
        {
            return;
        }

        if (_dropShelf.TogglePin(itemId))
        {
            var pinned = _dropShelf.Items.FirstOrDefault(i => i.Id == itemId)?.IsPinned ?? false;
            ShowShelfStatus(pinned ? Pulse.Core.Localization.AppLocalization.Get("Shelf_Pinned") : Pulse.Core.Localization.AppLocalization.Get("Shelf_Unpinned"));
        }
    }

    public async Task<bool> CopyOcrTextFromImageAsync(string filePath)
    {
        if (_disposed || string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        try
        {
            var extracted = await ShelfShellService.ExtractTextFromImageAsync(filePath);
            if (_disposed)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(extracted))
            {
                ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_OcrNoText"));
                return false;
            }

            if (ShelfShellService.CopyTextToClipboard(extracted))
            {
                ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_OcrCopied"));
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.CopyOcrTextFromImageAsync", ex);
            ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_OcrError"));
            return false;
        }
    }

    public void OpenShelfItemInExplorer(string filePath)
    {
        if (_disposed || string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        _ = _systemControl?.TryOpenPath(filePath);
    }

    public async Task CopySingleShelfItemAsync(string filePath)
    {
        if (_disposed || string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        try
        {
            var ok = await ShelfShellService.CopyPathsToClipboardAsync([filePath]);
            if (ok)
            {
                ShowShelfStatus(Pulse.Core.Localization.AppLocalization.Get("Shelf_CopiedToClipboard"));
            }
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.CopySingleShelfItemAsync", ex);
        }
    }

    public IReadOnlyList<string> GetShelfExistingPaths() => _dropShelf.GetExistingPaths();

    private void OnDropShelfItemsChanged(object? sender, EventArgs e)
    {
        ApplyOnUi(SyncShelfItems);
    }

    private void SyncShelfItems()
    {
        if (_disposed)
        {
            return;
        }

        var snapshot = _dropShelf.Items;
        var isLight = DesktopFrostService.ResolveIsLightTheme(_media.Theme);

        // Preserve existing ShelfItemViewModels incrementally so thumbnails don't re-decode on pin/add/remove.
        var existingById = new Dictionary<string, ShelfItemViewModel>(ShelfItems.Count, StringComparer.Ordinal);
        foreach (var vm in ShelfItems)
        {
            existingById[vm.Id] = vm;
        }

        var targetIds = new HashSet<string>(snapshot.Select(i => i.Id), StringComparer.Ordinal);
        for (int i = ShelfItems.Count - 1; i >= 0; i--)
        {
            if (!targetIds.Contains(ShelfItems[i].Id))
            {
                ShelfItems.RemoveAt(i);
            }
        }

        for (int targetIndex = 0; targetIndex < snapshot.Count; targetIndex++)
        {
            var model = snapshot[targetIndex];
            if (existingById.TryGetValue(model.Id, out var existing))
            {
                existing.UpdateModel(model);
                existing.RefreshTheme(isLight);
                var currentIndex = ShelfItems.IndexOf(existing);
                if (currentIndex >= 0 && currentIndex != targetIndex)
                {
                    ShelfItems.Move(currentIndex, targetIndex);
                }
            }
            else
            {
                ShelfItems.Insert(targetIndex, new ShelfItemViewModel(model, isLight));
            }
        }

        if (_quickLookItem is not null && !targetIds.Contains(_quickLookItem.Id))
        {
            CloseQuickLook();
        }

        OnPropertyChanged(nameof(ShelfCount));
        OnPropertyChanged(nameof(HasShelfItems));
        OnPropertyChanged(nameof(ShelfCountText));
        OnPropertyChanged(nameof(ShelfTotalSummary));
        OnPropertyChanged(nameof(ShelfEmptyVisibility));
        OnPropertyChanged(nameof(ShelfPopulatedVisibility));
        OnPropertyChanged(nameof(CompactShelfBadgeVisibility));
        OnPropertyChanged(nameof(ExpandedHeaderTitle));
        NotifySplitStateChanged();
    }

    private void OnShelfStatusTimerTick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();
        if (_disposed)
        {
            return;
        }

        _shelfStatusBanner = string.Empty;
        OnPropertyChanged(nameof(ShelfStatusBanner));
        OnPropertyChanged(nameof(ShelfStatusBannerVisibility));
        OnPropertyChanged(nameof(ShelfSummaryVisibility));
    }

    private void ShowShelfStatus(string message)
    {
        var gen = Interlocked.Increment(ref _shelfStatusGeneration);
        ApplyOnUi(() =>
        {
            if (_disposed)
            {
                return;
            }

            _shelfStatusBanner = message;
            OnPropertyChanged(nameof(ShelfStatusBanner));
            OnPropertyChanged(nameof(ShelfStatusBannerVisibility));
            OnPropertyChanged(nameof(ShelfSummaryVisibility));

            if (string.IsNullOrWhiteSpace(message))
            {
                _shelfStatusTimer?.Stop();
                return;
            }

            if (_shelfStatusTimer is not null)
            {
                _shelfStatusTimer.Stop();
                _shelfStatusTimer.Start();
            }
        });
    }

    private int _masterVolume;
    public int MasterVolume
    {
        get => _masterVolume;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (_masterVolume != clamped)
            {
                _masterVolume = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(MasterVolumeLabel));
                _systemControl?.SetMasterVolume(clamped);
            }
        }
    }
    public string MasterVolumeLabel => $"%{_masterVolume}";

    public bool IsSystemMuted => _systemMuted;
    public string SystemMuteGlyph => _systemMuted ? "\uE74F" : "\uE995";

    public RelayCommand SystemToggleMuteCommand { get; }

    private bool _micMuted;
    public bool IsMicMuted => _micMuted;
    public string MicMuteGlyph => _micMuted ? "\uF781" : "\uE720";
    public string MicMuteToolTip => _micMuted
        ? Pulse.Core.Localization.AppLocalization.Get("Island_MicOffTooltip")
        : Pulse.Core.Localization.AppLocalization.Get("Island_MicOnTooltip");
    public Visibility MicMutedDotVisibility => _micMuted ? Visibility.Visible : Visibility.Collapsed;
    public RelayCommand ToggleMicMuteCommand { get; }

    private void ToggleMicMute()
    {
        if (_disposed || _systemControl is null)
        {
            return;
        }

        try
        {
            _micMuted = _systemControl.ToggleMicMute();
            OnPropertyChanged(nameof(IsMicMuted));
            OnPropertyChanged(nameof(MicMuteGlyph));
            OnPropertyChanged(nameof(MicMuteToolTip));
            OnPropertyChanged(nameof(MicMutedDotVisibility));
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.ToggleMicMute", ex);
        }
    }

    private void ToggleSystemMute()
    {
        var targetMuted = !_systemMuted;
        try
        {
            _systemControl?.SetMute(targetMuted);
            _systemMuted = targetMuted;
            OnPropertyChanged(nameof(IsSystemMuted));
            OnPropertyChanged(nameof(SystemMuteGlyph));
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.ToggleSystemMute", ex);
        }
    }

    private string _activeAudioDeviceName = Pulse.Core.Localization.AppLocalization.Get("System_Speaker");
    private string _activeAudioDeviceGlyph = "\uE7F5";
    private bool _areHeadphonesConnected;
    private string? _headphoneDeviceName;

    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush HeadphoneConnectedDarkBrush = new(Windows.UI.Color.FromArgb(255, 48, 209, 88));   // iOS Emerald Green #30D158
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush HeadphoneConnectedLightBrush = new(Windows.UI.Color.FromArgb(255, 52, 199, 89));  // iOS Green Light
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush HeadphoneDisconnectedDarkBrush = new(Windows.UI.Color.FromArgb(255, 175, 175, 180)); // Crisp Clear Silver #AFAFB4
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush HeadphoneDisconnectedLightBrush = new(Windows.UI.Color.FromArgb(255, 100, 100, 105)); // Crisp Slate Gray

    public string ActiveAudioDeviceName => _activeAudioDeviceName;

    public string ActiveAudioDeviceShortName => AudioDeviceResolver.FormatShortName(_activeAudioDeviceName);

    public string ActiveAudioDeviceGlyph => _activeAudioDeviceGlyph;

    public bool IsHeadphonesConnected => _areHeadphonesConnected;

    public string HeadphoneBadgeGlyph => "\uE7F6";

    public double HeadphoneIconOpacity => _areHeadphonesConnected ? 1.0 : 0.80;

    public Microsoft.UI.Xaml.Visibility HeadphoneHaloVisibility => _areHeadphonesConnected
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Media.SolidColorBrush HeadphoneStatusBrush
    {
        get
        {
            var isLight = DesktopFrostService.ResolveIsLightTheme(_media.Theme);
            return _areHeadphonesConnected
                ? (isLight ? HeadphoneConnectedLightBrush : HeadphoneConnectedDarkBrush)
                : (isLight ? HeadphoneDisconnectedLightBrush : HeadphoneDisconnectedDarkBrush);
        }
    }

    public string HeadphoneStatusTooltip => _areHeadphonesConnected
        ? (!string.IsNullOrWhiteSpace(_headphoneDeviceName)
            ? Pulse.Core.Localization.AppLocalization.Format("Island_HeadphoneConnectedNamedFmt", _headphoneDeviceName)
            : Pulse.Core.Localization.AppLocalization.Get("Island_HeadphoneConnected"))
        : Pulse.Core.Localization.AppLocalization.Get("Island_HeadphoneDisconnected");

    public void NotifyHeadphoneStateChanged()
    {
        OnPropertyChanged(nameof(IsHeadphonesConnected));
        OnPropertyChanged(nameof(HeadphoneBadgeGlyph));
        OnPropertyChanged(nameof(HeadphoneIconOpacity));
        OnPropertyChanged(nameof(HeadphoneStatusBrush));
        OnPropertyChanged(nameof(HeadphoneStatusTooltip));
        OnPropertyChanged(nameof(HeadphoneHaloVisibility));
    }

    public RelayCommand OpenSoundSwitcherCommand { get; }
    public RelayCommand OpenSoundSettingsCommand { get; }

    public bool HasBattery => _batteryPercent >= 0;
    public int BatteryPercent => _batteryPercent;
    public bool BatteryIsCharging => _batteryIsCharging;
    public string BatterySummary => _batteryIsCharging
        ? Pulse.Core.Localization.AppLocalization.Format("Island_BatteryChargingFmt", _batteryPercent)
        : Pulse.Core.Localization.AppLocalization.Format("Island_BatteryLevelFmt", _batteryPercent);
    public string BatteryGlyph => _batteryIsCharging
        ? "\uEBAA"
        : (_batteryIsLow ? "\uEBA0" : "\uEBA2");
    public Microsoft.UI.Xaml.Visibility BatteryVisibility => HasBattery
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility BatteryStatusVisibility => _batteryIsCharging || _batteryIsLow
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility BatteryChargingVisibility => _batteryIsCharging
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Media.SolidColorBrush BatteryStatusBrush
    {
        get
        {
            var isLight = DesktopFrostService.ResolveIsLightTheme(_media.Theme);
            return _batteryIsCharging
                ? (isLight ? BatteryChargingLightBrush : BatteryChargingDarkBrush)
                : (isLight ? BatteryLowLightBrush : BatteryLowDarkBrush);
        }
    }

    public Microsoft.UI.Xaml.Media.SolidColorBrush BatteryIconBrush
    {
        get
        {
            if (_batteryIsCharging || _batteryIsLow)
            {
                return BatteryStatusBrush;
            }

            return DesktopFrostService.ResolveIsLightTheme(_media.Theme)
                ? BatteryNeutralLightBrush
                : BatteryNeutralDarkBrush;
        }
    }

    private void RefreshBattery(bool notify = false)
    {
        var status = _systemControl?.GetBatteryStatus();
        if (status is null)
        {
            if (_batteryPercent >= 0)
            {
                _batteryPercent = -1;
                NotifyBatteryChanged();
            }
            return;
        }

        var (percent, isCharging, isLow, isOnAc) = status.Value;
        if (_batteryPercent != percent || _batteryIsCharging != isCharging || _batteryIsLow != isLow || _batteryOnAc != isOnAc)
        {
            var wasPrimed = _batteryPercent >= 0;
            var wasLow = _batteryIsLow;
            var wasOnAc = _batteryOnAc;
            _batteryPercent = percent;
            _batteryIsCharging = isCharging;
            _batteryIsLow = isLow;
            _batteryOnAc = isOnAc;
            NotifyBatteryChanged();

            if (notify && wasPrimed)
            {
                if (!wasOnAc && isOnAc)
                {
                    // Plugging in must be visible even when the battery is full and Windows
                    // reports the pack as idle rather than charging.
                    _systemEvents.ReportPowerConnected(percent);
                }
                else if (!wasLow && isLow)
                {
                    _systemEvents.ReportBatteryStatus(percent, isCharging, true);
                }
            }
        }
    }

    private void NotifyBatteryChanged()
    {
        OnPropertyChanged(nameof(HasBattery));
        OnPropertyChanged(nameof(BatteryPercent));
        OnPropertyChanged(nameof(BatteryIsCharging));
        OnPropertyChanged(nameof(BatterySummary));
        OnPropertyChanged(nameof(BatteryGlyph));
        OnPropertyChanged(nameof(BatteryVisibility));
        OnPropertyChanged(nameof(BatteryStatusVisibility));
        OnPropertyChanged(nameof(BatteryChargingVisibility));
        OnPropertyChanged(nameof(BatteryStatusBrush));
        OnPropertyChanged(nameof(BatteryIconBrush));
    }

    public MediaViewModel Media => _media;
    public IEventRouter EventRouter => _eventRouter;
    public IFocusTimerService FocusTimer => _focusTimer;
    public ISystemEventService SystemEvents => _systemEvents;
    public IFileOperationService FileOperations => _fileOperations;

    // Commands
    public RelayCommand StartFocusTimerCommand { get; }
    public RelayCommand ToggleFocusTimerCommand { get; }
    public RelayCommand ResetFocusTimerCommand { get; }
    public RelayCommand SkipFocusSessionCommand { get; }
    public RelayCommand DismissActiveEventCommand { get; }
    public RelayCommand SetFocusTimer25Command { get; }
    public RelayCommand SetFocusTimer50Command { get; }
    public RelayCommand SetBreakTimer5Command { get; }
    public RelayCommand SetBreakTimer15Command { get; }
    public RelayCommand StartCustomFocusCommand { get; }
    public RelayCommand ToggleCustomFocusEditorCommand { get; }
    public RelayCommand CustomFocusPlusCommand { get; }
    public RelayCommand CustomFocusMinusCommand { get; }
    public AsyncCommand TakeScreenshotCommand { get; }
    public RelayCommand TestBatteryNotificationCommand { get; }
    public RelayCommand TestBluetoothNotificationCommand { get; }
    public RelayCommand TestScreenshotNotificationCommand { get; }
    public RelayCommand TestFileProgressCommand { get; }
    public RelayCommand ToggleDemoTrackCommand { get; }
    public RelayCommand ToggleSplitIslandDemoCommand { get; }

    private bool _isSplitDemoForced;
    public bool IsSplitDemoForced
    {
        get => _isSplitDemoForced;
        set
        {
            if (_isSplitDemoForced != value)
            {
                _isSplitDemoForced = value;
                OnPropertyChanged();
                NotifySplitStateChanged();
            }
        }
    }

    // Active Event Context
    public IslandEvent? ActiveEvent => _activeEvent;

    public bool IsNotificationActive => _activeEvent is SystemNotificationEvent;
    public bool IsDeveloperActivityBannerActive => !IsNotificationActive && !HasTrack && !IsFocusTimerActive && !IsFileOperationActive && _activeEvent is DeveloperActivityEvent;
    public string NotificationTitle => _activeEvent switch
    {
        SystemNotificationEvent n => n.Title,
        DeveloperActivityEvent d => d.Title,
        _ => string.Empty
    };
    public string NotificationSubtitle => _activeEvent switch
    {
        SystemNotificationEvent n => n.Subtitle,
        DeveloperActivityEvent d => d.Subtitle,
        _ => string.Empty
    };
    public string NotificationGlyph => _activeEvent switch
    {
        SystemNotificationEvent n => n.IconGlyph,
        DeveloperActivityEvent d => d.IconGlyph,
        _ => "\uE7E7"
    };
    public bool IsNotificationWarning => _activeEvent?.Priority == EventPriority.Warning;

    public bool IsFocusTimerActive => _activeEvent is FocusTimerEvent || _focusTimer.IsRunning || (_focusTimer.State == FocusTimerState.Paused && _focusTimer.RemainingTime > TimeSpan.Zero && _focusTimer.RemainingTime < _focusTimer.TotalDuration);
    public string FocusTimerText
    {
        get
        {
            // The router's active event is a snapshot; the service is the only source that
            // advances every second, so the display must read it directly.
            var remaining = _focusTimer.RemainingTime;
            return $"{(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}";
        }
    }
    public string FocusTimerModeText => _focusTimer.State == FocusTimerState.Completed
        ? (_focusTimer.IsBreak ? Pulse.Core.Localization.AppLocalization.Get("Island_BreakFinished") : Pulse.Core.Localization.AppLocalization.Get("Island_FocusCompleted"))
        : (_focusTimer.IsBreak ? Pulse.Core.Localization.AppLocalization.Get("Island_FocusModeBreak") : Pulse.Core.Localization.AppLocalization.Get("Island_FocusModeWork"));
    public bool FocusTimerIsRunning => _focusTimer.IsRunning;
    public string FocusPlayPauseGlyph => _focusTimer.IsRunning ? "\uE769" : "\uE768";

    private string _focusPresetKey = "25";
    private double _customFocusMinutes = 45;
    private bool _isCustomFocusEditing;

    /// <summary>Minutes used by the tap-the-clock custom start (1-180).</summary>
    public double CustomFocusMinutes
    {
        get => _customFocusMinutes;
        set
        {
            var clamped = Math.Clamp(value, 1, 180);
            if (Math.Abs(_customFocusMinutes - clamped) < 0.001) return;
            _customFocusMinutes = clamped;
            OnPropertyChanged(nameof(CustomFocusMinutes));
            OnPropertyChanged(nameof(CustomFocusMinutesLabel));
        }
    }

    public string CustomFocusMinutesLabel => Pulse.Core.Localization.AppLocalization.Format("Island_MinutesShortFmt", (int)Math.Round(_customFocusMinutes));

    public bool IsCustomFocusEditing
    {
        get => _isCustomFocusEditing;
        set
        {
            if (_isCustomFocusEditing == value) return;
            _isCustomFocusEditing = value;
            OnPropertyChanged(nameof(IsCustomFocusEditing));
            OnPropertyChanged(nameof(CustomEditorVisibility));
            OnPropertyChanged(nameof(PresetsVisibility));
        }
    }

    public Microsoft.UI.Xaml.Visibility CustomEditorVisibility =>
        IsCustomFocusEditing ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility PresetsVisibility =>
        IsCustomFocusEditing ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
    public double FocusProgress => _focusTimer.TotalDuration.TotalSeconds <= 0
        ? 0
        : Math.Clamp(1.0 - (_focusTimer.RemainingTime.TotalSeconds / _focusTimer.TotalDuration.TotalSeconds), 0, 1);
    public bool PreserveFocusPanel => _focusTimer.IsRunning && _selectedPageIndex == 1;

    private TimeSpan DefaultFocusDuration => TimeSpan.FromMinutes(Math.Clamp(_settingsService?.Current.FocusDefaultMinutes ?? 25, 1, 180));
    private TimeSpan DefaultBreakDuration => TimeSpan.FromMinutes(Math.Clamp(_settingsService?.Current.FocusBreakMinutes ?? 5, 1, 60));

    private void AdjustAndPersistCustomFocusMinutes(double minutes)
    {
        var prev = _customFocusMinutes;
        CustomFocusMinutes = minutes;
        if (Math.Abs(_customFocusMinutes - prev) >= 0.5 && _settingsService is not null && !_disposed)
        {
            _ = PersistCustomFocusMinutesAsync((int)Math.Round(_customFocusMinutes));
        }
    }

    private async Task PersistCustomFocusMinutesAsync(int minutes)
    {
        if (_settingsService is null || _disposed)
        {
            return;
        }

        try
        {
            await _settingsService.SaveAsync(_settingsService.Current with { FocusCustomMinutes = minutes });
            await _settingsService.FlushAsync();
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.PersistCustomFocusMinutesAsync", ex);
        }
    }

    private void StartFocusPreset(string key, TimeSpan focus, TimeSpan breakTime)
    {
        _focusPresetKey = key;
        NotifyFocusBrushes();
        _focusTimer.Start(focus, breakTime);
        ApplyFocusAutoDnd(enteringFocus: true);
        OnPropertyChanged(nameof(PreserveFocusPanel));
        NotifySplitStateChanged();
    }

    public Microsoft.UI.Xaml.Media.SolidColorBrush FocusPreset25Brush => FocusTipBrush("25");
    public Microsoft.UI.Xaml.Media.SolidColorBrush FocusPreset50Brush => FocusTipBrush("50");
    public Microsoft.UI.Xaml.Media.SolidColorBrush BreakPreset5Brush => FocusTipBrush("5");
    public Microsoft.UI.Xaml.Media.SolidColorBrush BreakPreset15Brush => FocusTipBrush("15");

    private Microsoft.UI.Xaml.Media.SolidColorBrush FocusTipBrush(string key)
    {
        var isActive = key == _focusPresetKey;
        var isLight = DesktopFrostService.ResolveIsLightTheme(_media.Theme);

        // Keep the focus panel monochrome so it reads as part of the same glass surface.
        return isLight
            ? (isActive ? FocusLightActiveBrush : FocusLightInactiveBrush)
            : (isActive ? FocusDarkActiveBrush : FocusDarkInactiveBrush);
    }

    public void RefreshThemeResources()
    {
        NotifyFocusBrushes();
        var isLight = DesktopFrostService.ResolveIsLightTheme(_media.Theme);
        foreach (var item in ShelfItems)
        {
            item.RefreshTheme(isLight);
        }
        OnPropertyChanged(nameof(BatteryStatusBrush));
        OnPropertyChanged(nameof(BatteryIconBrush));
        OnPropertyChanged(nameof(HeadphoneStatusBrush));
    }

    private static Microsoft.UI.Xaml.Media.SolidColorBrush MakeBrush(uint value)
    {
        var color = Windows.UI.Color.FromArgb((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return new Microsoft.UI.Xaml.Media.SolidColorBrush(color);
    }

    private void NotifyFocusBrushes()
    {
        OnPropertyChanged(nameof(FocusPreset25Brush));
        OnPropertyChanged(nameof(FocusPreset50Brush));
        OnPropertyChanged(nameof(BreakPreset5Brush));
        OnPropertyChanged(nameof(BreakPreset15Brush));
        OnPropertyChanged(nameof(FocusProgress));
    }

    public bool IsFileOperationActive => _activeEvent is FileOperationEvent;
    public string FileOperationName => (_activeEvent as FileOperationEvent)?.FileName ?? string.Empty;
    public double FileOperationProgress => (_activeEvent as FileOperationEvent)?.ProgressPercentage ?? 0.0;
    public string FileOperationStatusText
    {
        get
        {
            if (_activeEvent is not FileOperationEvent evt) return string.Empty;
            return evt.Status switch
            {
                FileOperationStatus.InProgress => Pulse.Core.Localization.AppLocalization.Format("Island_FileProgressFmt", Math.Round(evt.ProgressPercentage)),
                FileOperationStatus.Completed => Pulse.Core.Localization.AppLocalization.Get("Island_FileCompleted"),
                FileOperationStatus.Failed => evt.ErrorMessage ?? Pulse.Core.Localization.AppLocalization.Get("Island_FileFailed"),
                _ => string.Empty
            };
        }
    }

    public bool IsMediaActive => !IsNotificationActive && !IsFocusTimerActive && !IsFileOperationActive && (_media.HasTrack || _isSplitDemoForced || _activeEvent is MediaEvent);

    public bool IsSplitModeActive => IslandPresentationPolicy.ShouldUseSplitMode(
        IsCompact,
        _isSplitDemoForced,
        HasTrack,
        IsFocusTimerActive,
        IsNotificationActive,
        IsFileOperationActive,
        HasShelfItems,
        HasDeveloperLiveSplitBadge);
    public Microsoft.UI.Xaml.Visibility SplitModeVisibility => IsSplitModeActive ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public string DetachedGlyph => IsFocusTimerActive
        ? "\uE916"
        : (IsNotificationActive
            ? NotificationGlyph
            : (_isSplitDemoForced
                ? "\uE916"
                : (HasShelfItems
                    ? "\uE896"
                    : (HasDeveloperLiveSplitBadge ? DeveloperSplitGlyph : "\uE896"))));

    public string DetachedBadgeText => IsFocusTimerActive
        ? FocusTimerText
        : (IsNotificationActive
            ? "!"
            : (_isSplitDemoForced
                ? "25:00"
                : (HasShelfItems
                    ? ShelfCountText
                    : (HasDeveloperLiveSplitBadge ? DeveloperSplitBadgeText : $"{FileOperationProgress:F0}%"))));

    public string DetachedToolTip => IsFocusTimerActive
        ? Pulse.Core.Localization.AppLocalization.Get("Island_PageFocus")
        : (IsNotificationActive
            ? NotificationTitle
            : (_isSplitDemoForced
                ? Pulse.Core.Localization.AppLocalization.Get("Island_FocusDemo")
                : (HasShelfItems
                    ? Pulse.Core.Localization.AppLocalization.Format("Island_DropShelfSummaryFmt", ShelfTotalSummary)
                    : (HasDeveloperLiveSplitBadge ? DeveloperSplitToolTip : FileOperationName))));

    public void OnDetachedPillClicked()
    {
        if (IsFocusTimerActive || _isSplitDemoForced)
        {
            SelectedPageIndex = 1;
        }
        else if (IsNotificationActive)
        {
            SelectedPageIndex = _activeEvent?.Category == EventCategory.Developer && IsDeveloperWorkspaceEnabled ? 4 : 2;
        }
        else if (HasShelfItems)
        {
            SelectedPageIndex = 3;
        }
        else if (HasDeveloperLiveSplitBadge && IsDeveloperWorkspaceEnabled)
        {
            SelectedPageIndex = 4;
        }
        else if (IsFileOperationActive)
        {
            SelectedPageIndex = 2;
        }
        ToggleExpanded();
    }

    public Microsoft.UI.Xaml.Visibility NotificationVisibility => (!IsSplitModeActive && (IsNotificationActive || IsDeveloperActivityBannerActive)) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility FocusTimerVisibility => (!IsSplitModeActive && !IsNotificationActive && IsFocusTimerActive) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility FileOperationVisibility => (!IsSplitModeActive && !IsNotificationActive && !IsFocusTimerActive && IsFileOperationActive) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility TrackContentVisibility => ((HasTrack || _isSplitDemoForced) && (!IsNotificationActive && !IsFocusTimerActive && !IsFileOperationActive || IsSplitModeActive) && ShowsCompactContent) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility CustomIdleVisibility => (!HasTrack && !_isSplitDemoForced && !IsNotificationActive && !IsDeveloperActivityBannerActive && !IsFocusTimerActive && !IsFileOperationActive && CurrentIslandState is (IslandState.Idle or IslandState.Hover or IslandState.Collapsing)) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    private bool ShowIdleClock => _settingsService?.Current.ShowIdleClock ?? true;
    private bool ShowIdleDate => _settingsService?.Current.ShowIdleDate ?? true;
    private bool ShowIdleWeather => _settingsService?.Current.ShowIdleWeather ?? true;
    private bool Use24HourClockSetting => _settingsService?.Current.Use24HourClock ?? true;
    private string TemperatureUnitSetting => _settingsService?.Current.TemperatureUnit ?? "C";

    public string IdleClockText => WeatherFormatter.FormatClock(DateTimeOffset.Now, Use24HourClockSetting);
    public string IdleDateText => WeatherFormatter.FormatDate(DateTimeOffset.Now);

    public string IdleWeatherGlyph => _idleWeather is null
        ? "\uE753"
        : WeatherCodeMapper.Map(_idleWeather.WeatherCode, _idleWeather.IsDay).Glyph;

    public WeatherIconKind IdleWeatherIconKind => _idleWeather is null
        ? WeatherIconKind.Cloudy
        : WeatherCodeMapper.Map(_idleWeather.WeatherCode, _idleWeather.IsDay).IconKind;

    public string IdleWeatherTemperature => _idleWeather is null
        ? (string.Equals(TemperatureUnitSetting, "F", StringComparison.OrdinalIgnoreCase) ? "--°F" : "--°")
        : WeatherFormatter.FormatTemperature(_idleWeather.TemperatureC, TemperatureUnitSetting);

    public string IdleWeatherCity => _idleLocation?.City ?? string.Empty;

    public string IdleWeatherTooltip
    {
        get
        {
            if (_idleWeather is null)
            {
                return string.Empty;
            }

            var visual = WeatherCodeMapper.Map(_idleWeather.WeatherCode, _idleWeather.IsDay);
            return WeatherFormatter.FormatTooltip(
                _idleLocation?.City ?? "Konum",
                visual.Description,
                _idleWeather.TemperatureC,
                _idleWeather.ApparentTemperatureC,
                _idleWeatherStale,
                _idleWeather.RetrievedAtUtc,
                TemperatureUnitSetting,
                Use24HourClockSetting);
        }
    }

    public double IdleWeatherOpacity => _idleWeatherStale ? 0.65 : 1.0;

    public Microsoft.UI.Xaml.Visibility IdleClockVisibility =>
        ShowIdleClock ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility IdleDateVisibility =>
        ShowIdleDate ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility IdleClockStackVisibility =>
        ShowIdleClock || ShowIdleDate ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility IdleWeatherVisibility =>
        ShowIdleWeather && _idleWeather is not null
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility IdleDividerVisibility =>
        ShowIdleWeather && _idleWeather is not null && (ShowIdleClock || ShowIdleDate)
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility IdleSmartVisibility =>
        ShowIdleClock || ShowIdleDate || (ShowIdleWeather && _idleWeather is not null)
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility IdleBrandVisibility =>
        IdleSmartVisibility == Microsoft.UI.Xaml.Visibility.Visible
            ? Microsoft.UI.Xaml.Visibility.Collapsed
            : Microsoft.UI.Xaml.Visibility.Visible;

    /// <summary>Starts the idle clock and weather loops once the island window is visible.</summary>
    public void StartIdleMonitoring()
    {
        if (_disposed || _idleMonitoringStarted || _settingsService is null)
        {
            return;
        }

        _idleMonitoringStarted = true;
        _lastIdleLocationKey = BuildIdleLocationKey(_settingsService.Current);
        _lastShowIdleWeather = _settingsService.Current.ShowIdleWeather;

        NotifyIdleClock();
        NotifyIdleWeather();
        RefreshIdlePresentation();
    }

    // Delegated Media ViewModel properties for unified XAML binding compatibility
    public MediaTrack? CurrentTrack => _media.CurrentTrack;
    public string CurrentTrackTitle => _media.CurrentTrackTitle;
    public bool HasTrack => _media.HasTrack;
    public bool IsPlaying => _media.IsPlaying;
    public string AppDisplayName => _media.AppDisplayName;
    public string AppBadgeText => _media.AppBadgeText;
    public bool IsSpotify => _media.IsSpotify;
    public IslandState CurrentIslandState => _media.CurrentIslandState;
    public bool IsIdle => _media.IsIdle;
    public bool IsExpanded => _media.IsExpanded;
    public bool IsCompact => _media.IsCompact;
    public bool ShowsCompactContent => _media.ShowsCompactContent;
    public bool IsCollapsing => CurrentIslandState == IslandState.Collapsing;
    public bool ShowSeekControls => _media.ShowSeekControls;
    public bool NotificationsPaused => _media.NotificationsPaused;
    public Microsoft.UI.Xaml.Visibility IdleVisibility => _media.IdleVisibility;
    public Microsoft.UI.Xaml.Visibility CompactVisibility => _media.CompactVisibility;
    public Microsoft.UI.Xaml.Visibility ExpandedVisibility => _media.ExpandedVisibility;
    public Microsoft.UI.Xaml.Visibility SeekPanelVisibility => _media.SeekPanelVisibility;
    public bool AutoCollapse => _media.AutoCollapse;
    public bool EnableHoverExpand => _media.EnableHoverExpand;
    public int HoverExpandDelayMs => _media.HoverExpandDelayMs;
    public bool AutoHideOnFullscreen => _media.AutoHideOnFullscreen;
    public bool DynamicColorTint => _media.DynamicColorTint;
    public bool ShowEqualizer => _media.ShowEqualizer;
    public bool UseTransparency => _media.UseTransparency;
    public int TransparencyLevel => _media.TransparencyLevel;
    public int ArtworkTintStrength => _media.ArtworkTintStrength;
    public int MotionSpeed => _media.MotionSpeed;
    public int TopOffset => _media.TopOffset;
    public double IslandScale => _media.IslandScale;
    public string AnimationIntensity => _media.AnimationIntensity;
    public string Theme => _media.Theme;
    public string PreferredMonitorDeviceName => _media.PreferredMonitorDeviceName;
    public int HorizontalOffset => _media.HorizontalOffset;
    public int AutoCollapseDelayMs => _media.AutoCollapseDelayMs;
    public string CompactClickAction => _media.CompactClickAction;
    public string HoverAction => _media.HoverAction;
    public bool Use24HourClock => _media.Use24HourClock;
    public string TemperatureUnit => _media.TemperatureUnit;
    public bool ShowLyrics => _media.ShowLyrics;
    public int FocusDefaultMinutes => _media.FocusDefaultMinutes;
    public int FocusBreakMinutes => _media.FocusBreakMinutes;
    public int FocusCustomMinutes => _media.FocusCustomMinutes;
    public bool EnableGlobalHotkeys => _media.EnableGlobalHotkeys;
    public bool ScreenshotNotifications => _media.ScreenshotNotifications;
    public bool DoNotDisturb => _media.DoNotDisturb;
    public bool CanTogglePlayback => _media.CanTogglePlayback;
    public bool CanGoNext => _media.CanGoNext;
    public bool CanGoPrevious => _media.CanGoPrevious;
    public Microsoft.UI.Xaml.Media.ImageSource? ArtworkImage => _media.ArtworkImage;
    public Microsoft.UI.Xaml.Media.ImageSource? CompactArtworkImage => _media.CompactArtworkImage;
    public bool HasArtwork => _media.HasArtwork;
    public Microsoft.UI.Xaml.Visibility ArtworkFallbackVisibility => _media.ArtworkFallbackVisibility;
    public uint ArtworkAccentColor => _media.ArtworkAccentColor;
    public bool HasLyrics => _media.HasLyrics;
    public Microsoft.UI.Xaml.Visibility LyricsVisibility => ShowLyrics && HasLyrics
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;
    public string CurrentLyricLine => _media.CurrentLyricLine;
    public string NextLyricLine => _media.NextLyricLine;
    public bool IsScrubbing => _media.IsScrubbing;
    public string PlaybackLabel => _media.PlaybackLabel;
    public string PlayPauseGlyph => _media.PlayPauseGlyph;
    public string PositionLabel => _media.PositionLabel;
    public string DurationLabel => _media.DurationLabel;
    public double SeekPercent => _media.SeekPercent;
    public string SeekStatus => _media.SeekStatus;
    public Microsoft.UI.Xaml.Visibility SeekControlsVisibility => _media.SeekControlsVisibility;
    public AsyncCommand PreviousCommand => _media.PreviousCommand;
    public AsyncCommand PlayPauseCommand => _media.PlayPauseCommand;
    public AsyncCommand NextCommand => _media.NextCommand;
    public AsyncCommand SeekBackwardCommand => _media.SeekBackwardCommand;
    public AsyncCommand SeekForwardCommand => _media.SeekForwardCommand;
    public RelayCommand ToggleShuffleCommand => _media.ToggleShuffleCommand;
    public RelayCommand ToggleFavoriteCommand => _media.ToggleFavoriteCommand;
    public bool IsShuffleEnabled => _media.IsShuffleEnabled;
    public bool IsFavorite => _media.IsFavorite;
    public string FavoriteGlyph => _media.FavoriteGlyph;
    public Microsoft.UI.Xaml.Media.SolidColorBrush ShuffleBrush => _media.ShuffleBrush;
    public Microsoft.UI.Xaml.Media.SolidColorBrush FavoriteBrush => _media.FavoriteBrush;

    // Delegated actions
    public void OnPointerEntered() => _media.OnPointerEntered();
    public void OnPointerExited() => _media.OnPointerExited();
    public void ToggleExpanded() => _media.ToggleExpanded();
    public void Collapse()
    {
        CloseQuickLook();
        CloseQuickNote();
        _media.Collapse();
    }
    public void CompleteCollapse() => _media.CompleteCollapse();
    public void BeginScrub(double percent) => _media.BeginScrub(percent);
    public void UpdateScrub(double percent) => _media.UpdateScrub(percent);
    public Task EndScrubAsync(double percent) => _media.EndScrubAsync(percent);

    /// <summary>Launches (or foregrounds) the app that is currently providing the media session.</summary>
    public void ActivateMediaSourceApp()
    {
        var appId = _media.SourceAppUserModelId;
        if (!string.IsNullOrWhiteSpace(appId))
        {
            _systemControl?.TryActivateApp(appId);
        }
    }

    /// <summary>Opens the destination related to the active event (screenshot file, download folder...).</summary>
    public bool ActivateActiveEventTarget()
    {
        var target = _activeEvent switch
        {
            SystemNotificationEvent notification => notification.LaunchTarget,
            DeveloperActivityEvent devEvent => devEvent.LaunchTarget,
            FileOperationEvent fileOperation => fileOperation.DestinationPath,
            _ => null
        };

        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        _systemControl?.TryOpenPath(target);
        return true;
    }

    public async Task SetDoNotDisturbAsync(bool enabled)
    {
        if (_settingsService is null || _disposed)
        {
            return;
        }

        try
        {
            await _settingsService.SaveAsync(_settingsService.Current with { DoNotDisturb = enabled });
            await _settingsService.FlushAsync();
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.SetDoNotDisturbAsync", ex);
        }
    }

    private void OnActiveEventChanged(object? sender, IslandEvent? newEvent)
    {
        ApplyOnUi(() => ApplyActiveEvent(newEvent));
    }

    private void ApplyActiveEvent(IslandEvent? newEvent)
    {
        var prevEvent = _activeEvent;
        _activeEvent = newEvent;
        OnPropertyChanged(nameof(ActiveEvent));

        bool stateChanged = (prevEvent is null) != (newEvent is null) ||
                            (prevEvent?.GetType() != newEvent?.GetType()) ||
                            (prevEvent is FocusTimerEvent pF && newEvent is FocusTimerEvent nF && pF.State != nF.State) ||
                            (prevEvent is FileOperationEvent pO && newEvent is FileOperationEvent nO && pO.Status != nO.Status) ||
                            (prevEvent is DeveloperActivityEvent pD && newEvent is DeveloperActivityEvent nD && pD.ActivityKind != nD.ActivityKind);

        if (stateChanged)
        {
            OnPropertyChanged(nameof(IsNotificationActive));
            OnPropertyChanged(nameof(IsDeveloperActivityBannerActive));
            OnPropertyChanged(nameof(IsFocusTimerActive));
            OnPropertyChanged(nameof(IsFileOperationActive));
            OnPropertyChanged(nameof(IsMediaActive));
            OnPropertyChanged(nameof(NotificationVisibility));
            OnPropertyChanged(nameof(FocusTimerVisibility));
            OnPropertyChanged(nameof(FileOperationVisibility));
            OnPropertyChanged(nameof(TrackContentVisibility));
            OnPropertyChanged(nameof(CustomIdleVisibility));
            NotifySplitStateChanged();
        }

        OnPropertyChanged(nameof(NotificationTitle));
        OnPropertyChanged(nameof(NotificationSubtitle));
        OnPropertyChanged(nameof(NotificationGlyph));
        OnPropertyChanged(nameof(IsNotificationWarning));
        OnPropertyChanged(nameof(FocusTimerText));
        OnPropertyChanged(nameof(FocusTimerModeText));
        OnPropertyChanged(nameof(FocusTimerIsRunning));
        OnPropertyChanged(nameof(FocusPlayPauseGlyph));
        OnPropertyChanged(nameof(FileOperationName));
        OnPropertyChanged(nameof(FileOperationProgress));
        OnPropertyChanged(nameof(FileOperationStatusText));
        OnPropertyChanged(nameof(DetachedGlyph));
        OnPropertyChanged(nameof(DetachedBadgeText));
        OnPropertyChanged(nameof(DetachedToolTip));
    }

    private void OnFocusSessionCompleted(object? sender, FocusTimerEvent e)
    {
        // Raised from the timer thread; PropertyChanged must run on the UI thread.
        ApplyOnUi(CompleteFocusSession);
    }

    private void CompleteFocusSession()
    {
        ApplyFocusAutoDnd(enteringFocus: false);
        NotifyFocusTick();
        NotifySplitStateChanged();

        if (_settingsService is null || _settingsService.Current.FocusCompletionSound)
        {
            try
            {
                // Windows' own asterisk sound: respects the OS sound scheme and mute state.
                MessageBeep(MB_ICONASTERISK);
            }
            catch
            {
                // Audio device may be unavailable; the visual completion still shows.
            }
        }
    }

    private const uint MB_ICONASTERISK = 0x00000040;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool MessageBeep(uint uType);

    private void OnFocusTimerTick(object? sender, FocusTimerEvent e)
    {
        ApplyOnUi(NotifyFocusTick);
    }

    private void NotifyFocusTick()
    {
        OnPropertyChanged(nameof(FocusTimerText));
        OnPropertyChanged(nameof(FocusTimerModeText));
        OnPropertyChanged(nameof(FocusTimerIsRunning));
        OnPropertyChanged(nameof(FocusPlayPauseGlyph));
        OnPropertyChanged(nameof(FocusProgress));
        OnPropertyChanged(nameof(PreserveFocusPanel));
        OnPropertyChanged(nameof(DetachedBadgeText));
        OnPropertyChanged(nameof(IsFocusTimerActive));
        OnPropertyChanged(nameof(FocusTimerVisibility));
    }

    private bool _lastSplitModeActive;

    private void NotifySplitStateChanged()
    {
        var isSplitNow = IsSplitModeActive;
        if (_lastSplitModeActive != isSplitNow)
        {
            _lastSplitModeActive = isSplitNow;
            OnPropertyChanged(nameof(IsSplitModeActive));
            OnPropertyChanged(nameof(SplitModeVisibility));
        }

        OnPropertyChanged(nameof(DetachedGlyph));
        OnPropertyChanged(nameof(DetachedBadgeText));
        OnPropertyChanged(nameof(DetachedToolTip));
        OnPropertyChanged(nameof(TrackContentVisibility));
        OnPropertyChanged(nameof(NotificationVisibility));
        OnPropertyChanged(nameof(FocusTimerVisibility));
        OnPropertyChanged(nameof(FileOperationVisibility));
        OnPropertyChanged(nameof(CustomIdleVisibility));
        OnPropertyChanged(nameof(IsMediaActive));
        RefreshIdlePresentation();
    }

    private bool IsIdleContentVisible => CustomIdleVisibility == Microsoft.UI.Xaml.Visibility.Visible;

    private void RefreshIdlePresentation()
    {
        if (_disposed)
        {
            return;
        }

        OnPropertyChanged(nameof(CustomIdleVisibility));
        OnPropertyChanged(nameof(IdleClockText));
        OnPropertyChanged(nameof(IdleDateText));
        OnPropertyChanged(nameof(IdleClockVisibility));
        OnPropertyChanged(nameof(IdleDateVisibility));
        OnPropertyChanged(nameof(IdleClockStackVisibility));
        OnPropertyChanged(nameof(IdleWeatherVisibility));
        OnPropertyChanged(nameof(IdleDividerVisibility));
        OnPropertyChanged(nameof(IdleSmartVisibility));
        OnPropertyChanged(nameof(IdleBrandVisibility));
        NotifyIdleWeather();
        UpdateIdleTimers();
    }

    private void NotifyIdleClock()
    {
        OnPropertyChanged(nameof(IdleClockText));
        OnPropertyChanged(nameof(IdleDateText));
    }

    private void NotifyIdleWeather()
    {
        OnPropertyChanged(nameof(IdleWeatherGlyph));
        OnPropertyChanged(nameof(IdleWeatherIconKind));
        OnPropertyChanged(nameof(IdleWeatherTemperature));
        OnPropertyChanged(nameof(IdleWeatherCity));
        OnPropertyChanged(nameof(IdleWeatherTooltip));
        OnPropertyChanged(nameof(IdleWeatherOpacity));
        OnPropertyChanged(nameof(IdleWeatherVisibility));
        OnPropertyChanged(nameof(IdleDividerVisibility));
        OnPropertyChanged(nameof(IdleSmartVisibility));
        OnPropertyChanged(nameof(IdleBrandVisibility));
    }

    private void UpdateIdleTimers()
    {
        if (_disposed)
        {
            return;
        }

        if (!IsIdleContentVisible || IsBackgroundPollingPaused)
        {
            _idleClockTimer?.Stop();
            _idleWeatherTimer?.Stop();
            return;
        }

        if (ShowIdleClock || ShowIdleDate)
        {
            ScheduleIdleClockTimer();
        }
        else
        {
            _idleClockTimer?.Stop();
        }

        if (ShowIdleWeather && _weatherService is not null && _locationService is not null)
        {
            var now = DateTimeOffset.UtcNow;
            if (now >= _nextIdleWeatherAttemptUtc)
            {
                _ = RefreshIdleWeatherAsync(force: false);
            }
            else if (_idleWeatherTimer is not null && !_idleWeatherTimer.IsRunning)
            {
                ScheduleIdleWeatherTimer(_nextIdleWeatherAttemptUtc - now);
            }
        }
        else
        {
            _idleWeatherTimer?.Stop();
        }
    }

    private void ScheduleIdleClockTimer()
    {
        if (_disposed || _idleClockTimer is null || !IsIdleContentVisible)
        {
            return;
        }

        var now = DateTimeOffset.Now;
        var nextMinute = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Offset)
            .AddMinutes(1);
        var delay = nextMinute - now + TimeSpan.FromMilliseconds(50);
        if (delay < TimeSpan.FromMilliseconds(100))
        {
            delay = TimeSpan.FromMilliseconds(100);
        }

        _idleClockTimer.Stop();
        _idleClockTimer.Interval = delay;
        _idleClockTimer.Start();
    }

    private void ScheduleIdleWeatherTimer(TimeSpan delay)
    {
        if (_disposed || _idleWeatherTimer is null || !IsIdleContentVisible || !ShowIdleWeather)
        {
            return;
        }

        if (delay < TimeSpan.FromSeconds(1))
        {
            delay = TimeSpan.FromSeconds(1);
        }
        else if (delay > TimeSpan.FromMinutes(15))
        {
            delay = TimeSpan.FromMinutes(15);
        }

        _idleWeatherTimer.Stop();
        _idleWeatherTimer.Interval = delay;
        _idleWeatherTimer.Start();
    }

    private void OnIdleClockTick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();
        if (_disposed)
        {
            return;
        }

        NotifyIdleClock();
        if (IsIdleContentVisible)
        {
            ScheduleIdleClockTimer();
        }
    }

    private void OnIdleWeatherTick(DispatcherQueueTimer sender, object args)
    {
        sender.Stop();
        if (_disposed)
        {
            return;
        }

        _ = RefreshIdleWeatherAsync(force: true);
    }

    private void OnIdleSettingsChanged(object? sender, AppSettings settings)
    {
        ApplyOnUi(() => ApplyIdleSettings(settings));
    }

    private void ApplyIdleSettings(AppSettings settings)
    {
        if (_disposed)
        {
            return;
        }

        var locationKey = BuildIdleLocationKey(settings);
        if (!string.Equals(_lastIdleLocationKey, locationKey, StringComparison.Ordinal))
        {
            _lastIdleLocationKey = locationKey;
            _idleLocation = null;
            _idleWeather = null;
            _idleWeatherStale = false;
            _nextIdleWeatherAttemptUtc = DateTimeOffset.MinValue;
            try { _idleWeatherCts?.Cancel(); } catch (ObjectDisposedException) { }
            _idleWeatherRefreshPending = true;
        }

        if (_lastShowIdleWeather != settings.ShowIdleWeather)
        {
            _lastShowIdleWeather = settings.ShowIdleWeather;
            if (settings.ShowIdleWeather)
            {
                _nextIdleWeatherAttemptUtc = DateTimeOffset.MinValue;
            }
        }

        if (Math.Abs(_customFocusMinutes - Math.Clamp(settings.FocusCustomMinutes, 1, 180)) >= 0.5)
        {
            CustomFocusMinutes = settings.FocusCustomMinutes;
        }

        NotifyIdleClock();
        NotifyIdleWeather();
        RefreshIdlePresentation();
        OnDeveloperSettingsChanged(settings);
    }

    private static string BuildIdleLocationKey(AppSettings settings) =>
        $"{settings.IdleLocationSource}|{settings.IdleLocationCity}|{settings.IdleLocationLatitude?.ToString(CultureInfo.InvariantCulture)}|{settings.IdleLocationLongitude?.ToString(CultureInfo.InvariantCulture)}";

    private async Task RefreshIdleWeatherAsync(bool force)
    {
        if (_disposed ||
            _weatherService is null ||
            _locationService is null ||
            _settingsService is null ||
            !IsIdleContentVisible)
        {
            return;
        }

        if (_idleWeatherInFlight)
        {
            _idleWeatherRefreshPending = true;
            return;
        }

        _idleWeatherInFlight = true;
        try
        {
            await FetchIdleWeatherOnceAsync(force).ConfigureAwait(true);
        }
        catch
        {
            // Idle weather is best-effort; the clock and date must never be affected.
        }
        finally
        {
            ApplyOnUi(() =>
            {
                if (_disposed)
                {
                    return;
                }

                _idleWeatherInFlight = false;
                if (_idleWeatherRefreshPending)
                {
                    _idleWeatherRefreshPending = false;
                    if (IsIdleContentVisible)
                    {
                        _ = RefreshIdleWeatherAsync(force: true);
                    }
                }
            });
        }
    }

    private async Task FetchIdleWeatherOnceAsync(bool force)
    {
        if (_disposed || _weatherService is null || _locationService is null || _settingsService is null)
        {
            return;
        }

        var settings = _settingsService.Current;
        if (!settings.ShowIdleWeather)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (!force && now < _nextIdleWeatherAttemptUtc)
        {
            ScheduleIdleWeatherTimer(_nextIdleWeatherAttemptUtc - now);
            return;
        }

        var generation = ++_idleWeatherGeneration;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        _idleWeatherCts = cts;

        GeoLocation? location = null;
        var result = WeatherResult.Empty;
        var failed = false;

        try
        {
            var manual = settings.IdleLocationSource == "Manual";
            location = await _locationService.ResolveAsync(
                manual,
                settings.IdleLocationCity,
                settings.IdleLocationLatitude,
                settings.IdleLocationLongitude,
                cts.Token).ConfigureAwait(true);

            if (cts.IsCancellationRequested || generation != _idleWeatherGeneration)
            {
                return;
            }

            if (location is null)
            {
                failed = true;
            }
            else
            {
                result = await _weatherService.GetAsync(location, cts.Token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
            // A timeout should be retried later. Settings changes and disposal also
            // cancel the request, but those paths schedule their own replacement.
            if (!_disposed &&
                ReferenceEquals(_idleWeatherCts, cts) &&
                !_idleWeatherRefreshPending &&
                generation == _idleWeatherGeneration)
            {
                ApplyOnUi(() => ApplyIdleWeatherResult(generation, location, WeatherResult.Empty, failed: true));
            }
            return;
        }
        catch
        {
            failed = true;
        }
        finally
        {
            if (ReferenceEquals(_idleWeatherCts, cts))
            {
                _idleWeatherCts = null;
            }
        }

        ApplyOnUi(() => ApplyIdleWeatherResult(generation, location, result, failed));
    }

    private void ApplyIdleWeatherResult(
        int generation,
        GeoLocation? location,
        WeatherResult result,
        bool failed)
    {
        if (_disposed || generation != _idleWeatherGeneration)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (failed || location is null || result.Snapshot is null)
        {
            if (location is null)
            {
                _idleLocation = null;
                _idleWeather = null;
                _idleWeatherStale = false;
            }
            else if (_idleWeather is not null &&
                     now - _idleWeather.RetrievedAtUtc <= TimeSpan.FromHours(6))
            {
                _idleWeatherStale = true;
            }
            else
            {
                _idleLocation = location;
                _idleWeather = null;
                _idleWeatherStale = false;
            }

            _nextIdleWeatherAttemptUtc = now + TimeSpan.FromMinutes(2);
            NotifyIdleWeather();
            if (IsIdleContentVisible)
            {
                ScheduleIdleWeatherTimer(TimeSpan.FromMinutes(2));
            }

            return;
        }

        _idleLocation = location;
        _idleWeather = result.Snapshot;
        _idleWeatherStale = result.IsStale;
        _nextIdleWeatherAttemptUtc = now + TimeSpan.FromMinutes(15);
        NotifyIdleWeather();
        if (IsIdleContentVisible)
        {
            ScheduleIdleWeatherTimer(TimeSpan.FromMinutes(15));
        }
    }

    private void ApplyOnUi(Action action)
    {
        if (_disposed)
        {
            return;
        }

        if (_dispatcherQueue.HasThreadAccess)
        {
            action();
        }
        else
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (!_disposed)
                {
                    action();
                }
            });
        }
    }

    private DispatcherTimer? _systemPollTimer;

    private void SubscribePowerEvents()
    {
        if (_systemControl is null || _powerEventsSubscribed)
        {
            return;
        }

        try
        {
            global::Windows.System.Power.PowerManager.BatteryStatusChanged += OnPowerManagerChanged;
            global::Windows.System.Power.PowerManager.RemainingChargePercentChanged += OnPowerManagerChanged;
            global::Windows.System.Power.PowerManager.PowerSupplyStatusChanged += OnPowerManagerChanged;
            _powerEventsSubscribed = true;
        }
        catch
        {
            // PowerManager events may be unavailable on desktop SKUs without battery telemetry.
        }
    }

    private void UnsubscribePowerEvents()
    {
        if (!_powerEventsSubscribed)
        {
            return;
        }

        _powerEventsSubscribed = false;
        try
        {
            global::Windows.System.Power.PowerManager.BatteryStatusChanged -= OnPowerManagerChanged;
            global::Windows.System.Power.PowerManager.RemainingChargePercentChanged -= OnPowerManagerChanged;
            global::Windows.System.Power.PowerManager.PowerSupplyStatusChanged -= OnPowerManagerChanged;
        }
        catch
        {
        }
    }

    private void OnPowerManagerChanged(object? sender, object e)
    {
        ApplyOnUi(() => RefreshBattery(notify: true));
    }

    private bool _isPresentationHidden;
    private bool IsBackgroundPollingPaused => _isSessionLocked || _isPresentationHidden;

    public void SetSessionLocked(bool isLocked)
    {
        if (_disposed || _isSessionLocked == isLocked)
        {
            return;
        }

        var wasPaused = IsBackgroundPollingPaused;
        _isSessionLocked = isLocked;
        ApplyBackgroundPollingPauseState(wasPaused);
    }

    public void SetPresentationHidden(bool isHidden)
    {
        if (_disposed || _isPresentationHidden == isHidden)
        {
            return;
        }

        var wasPaused = IsBackgroundPollingPaused;
        _isPresentationHidden = isHidden;
        ApplyBackgroundPollingPauseState(wasPaused);
    }

    private void ApplyBackgroundPollingPauseState(bool wasPaused)
    {
        var paused = IsBackgroundPollingPaused;
        Media.SetPresentationPaused(paused);
        if (wasPaused == paused)
        {
            return;
        }

        SetDeveloperSessionLocked(paused);
        if (paused)
        {
            _systemPollTimer?.Stop();
            _idleClockTimer?.Stop();
            _idleWeatherTimer?.Stop();
        }
        else
        {
            if (_systemPollTimer is not null && !_systemPollTimer.IsEnabled)
            {
                _systemPollTimer.Start();
            }

            RefreshIdlePresentation();
            _ = RefreshExternalStatesAsync();
        }
    }

    private void StartSystemPolling()
    {
        if (_systemControl is null)
        {
            return;
        }

        // PowerManager events + WASAPI callbacks deliver immediate updates; slow fallback poll catches silent endpoint drift.
        _systemPollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _systemPollTimer.Tick += OnSystemPollTick;
        _systemPollTimer.Start();
    }

    private int _systemPollInFlight;

    private void OnSystemPollTick(object? sender, object e) => PollSystemState();

    private void PollSystemState()
    {
        if (_disposed || IsBackgroundPollingPaused || _systemControl is null)
        {
            return;
        }

        RefreshBattery(notify: true);

        if (Interlocked.CompareExchange(ref _systemPollInFlight, 1, 0) != 0)
        {
            return;
        }

        var control = _systemControl;
        _ = Task.Run(() =>
        {
            try
            {
                if (_disposed || IsBackgroundPollingPaused)
                {
                    return;
                }

                var volume = control.GetMasterVolume();
                var muted = control.IsMuted();
                var micMuted = control.IsMicMuted();

                ApplyOnUi(() =>
                {
                    if (_disposed || _isSessionLocked)
                    {
                        return;
                    }

                    if (volume != _masterVolume || muted != _systemMuted)
                    {
                        // Changed outside the island (hardware keys, other apps) — mirror it and show a HUD capsule.
                        _masterVolume = volume;
                        _systemMuted = muted;
                        OnPropertyChanged(nameof(MasterVolume));
                        OnPropertyChanged(nameof(MasterVolumeLabel));
                        OnPropertyChanged(nameof(IsSystemMuted));
                        OnPropertyChanged(nameof(SystemMuteGlyph));
                        _systemEvents.ReportAudioStatus(volume, muted);
                    }

                    if (micMuted != _micMuted)
                    {
                        _micMuted = micMuted;
                        OnPropertyChanged(nameof(IsMicMuted));
                        OnPropertyChanged(nameof(MicMuteGlyph));
                        OnPropertyChanged(nameof(MicMuteToolTip));
                        OnPropertyChanged(nameof(MicMutedDotVisibility));
                    }
                });
            }
            catch
            {
                // endpoint may be temporarily unavailable; next tick retries
            }
            finally
            {
                Interlocked.Exchange(ref _systemPollInFlight, 0);
            }
        });
    }

    /// <summary>Refreshes battery, system audio endpoint, and SMTC media session state after returning from fullscreen or display shifts.</summary>
    public async Task RefreshExternalStatesAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            RefreshBattery(notify: false);
            RefreshSystemAudio();
            await _media.RefreshSessionAsync();
        }
        catch (Exception ex)
        {
            CrashLogger.Write("IslandViewModel.RefreshExternalStatesAsync", ex);
        }
    }

    private void OnSystemAudioStateChanged(object? sender, AudioStateChangedEventArgs e)
    {
        ApplyOnUi(() =>
        {
            if (_disposed)
            {
                return;
            }

            var changed = _masterVolume != e.VolumePercent || _systemMuted != e.IsMuted;
            _masterVolume = e.VolumePercent;
            _systemMuted = e.IsMuted;

            if (changed)
            {
                OnPropertyChanged(nameof(MasterVolume));
                OnPropertyChanged(nameof(MasterVolumeLabel));
                OnPropertyChanged(nameof(IsSystemMuted));
                OnPropertyChanged(nameof(SystemMuteGlyph));
            }

            if (e.IsDeviceSwitch)
            {
                var newName = !string.IsNullOrEmpty(e.DeviceName) ? e.DeviceName : (_systemControl?.GetActiveAudioDevice().Name ?? Pulse.Core.Localization.AppLocalization.Get("System_Speaker"));
                var newGlyph = !string.IsNullOrEmpty(e.DeviceGlyph) ? e.DeviceGlyph : (_systemControl?.GetActiveAudioDevice().Glyph ?? "\uE7F5");

                if (_activeAudioDeviceName != newName || _activeAudioDeviceGlyph != newGlyph)
                {
                    _activeAudioDeviceName = newName;
                    _activeAudioDeviceGlyph = newGlyph;
                    OnPropertyChanged(nameof(ActiveAudioDeviceName));
                    OnPropertyChanged(nameof(ActiveAudioDeviceShortName));
                    OnPropertyChanged(nameof(ActiveAudioDeviceGlyph));
                    _systemEvents.ReportAudioEndpointChanged(newName, newGlyph);
                }

                if (_areHeadphonesConnected != e.AreHeadphonesConnected || _headphoneDeviceName != e.HeadphoneDeviceName)
                {
                    _areHeadphonesConnected = e.AreHeadphonesConnected;
                    _headphoneDeviceName = e.HeadphoneDeviceName;
                    NotifyHeadphoneStateChanged();
                }
            }

            if (!e.IsSelfOriginated && changed && !e.IsDeviceSwitch)
            {
                _systemEvents.ReportAudioStatus(e.VolumePercent, e.IsMuted);
            }
        });
    }

    /// <summary>Re-reads endpoint volume, active audio device, and headphone state off the UI thread.</summary>
    public void RefreshSystemAudio()
    {
        var control = _systemControl;
        if (control is null || _disposed)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                var volume = control.GetMasterVolume();
                var muted = control.IsMuted();
                var micMuted = control.IsMicMuted();
                var (devName, devGlyph) = control.GetActiveAudioDevice();
                var (hpConn, hpName) = control.GetHeadphoneStatus();

                ApplyOnUi(() =>
                {
                    if (_disposed)
                    {
                        return;
                    }

                    if (_masterVolume != volume)
                    {
                        _masterVolume = volume;
                        OnPropertyChanged(nameof(MasterVolume));
                        OnPropertyChanged(nameof(MasterVolumeLabel));
                    }

                    if (_systemMuted != muted)
                    {
                        _systemMuted = muted;
                        OnPropertyChanged(nameof(IsSystemMuted));
                        OnPropertyChanged(nameof(SystemMuteGlyph));
                    }

                    if (_micMuted != micMuted)
                    {
                        _micMuted = micMuted;
                        OnPropertyChanged(nameof(IsMicMuted));
                        OnPropertyChanged(nameof(MicMuteGlyph));
                        OnPropertyChanged(nameof(MicMuteToolTip));
                        OnPropertyChanged(nameof(MicMutedDotVisibility));
                    }

                    if (_activeAudioDeviceName != devName || _activeAudioDeviceGlyph != devGlyph)
                    {
                        _activeAudioDeviceName = devName;
                        _activeAudioDeviceGlyph = devGlyph;
                        OnPropertyChanged(nameof(ActiveAudioDeviceName));
                        OnPropertyChanged(nameof(ActiveAudioDeviceShortName));
                        OnPropertyChanged(nameof(ActiveAudioDeviceGlyph));
                    }

                    if (_areHeadphonesConnected != hpConn || _headphoneDeviceName != hpName)
                    {
                        _areHeadphonesConnected = hpConn;
                        _headphoneDeviceName = hpName;
                        NotifyHeadphoneStateChanged();
                    }
                });
            }
            catch (Exception ex)
            {
                CrashLogger.Write("IslandViewModel.RefreshSystemAudio", ex);
            }
        });
    }

    private void OnMediaPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName))
        {
            OnPropertyChanged(string.Empty);
            return;
        }

        OnPropertyChanged(e.PropertyName);

        if (e.PropertyName is nameof(MediaViewModel.HasLyrics) or nameof(MediaViewModel.ShowLyrics))
        {
            OnPropertyChanged(nameof(LyricsVisibility));
        }
        else if (e.PropertyName == nameof(MediaViewModel.IsSpotify))
        {
            OnPropertyChanged(nameof(SpotifyBadgeVisibility));
            OnPropertyChanged(nameof(GenericMediaBadgeVisibility));
        }
        else if (e.PropertyName == nameof(MediaViewModel.HasTrack) || e.PropertyName == nameof(MediaViewModel.CurrentTrack))
        {
            OnPropertyChanged(nameof(IsMediaActive));
            OnPropertyChanged(nameof(TrackContentVisibility));
            OnPropertyChanged(nameof(CustomIdleVisibility));
            OnPropertyChanged(nameof(SpotifyBadgeVisibility));
            OnPropertyChanged(nameof(GenericMediaBadgeVisibility));
            NotifySplitStateChanged();
        }
        else if (e.PropertyName is nameof(MediaViewModel.CurrentIslandState) or nameof(MediaViewModel.IsExpanded) or nameof(MediaViewModel.CompactVisibility) or nameof(MediaViewModel.IdleVisibility))
        {
            OnPropertyChanged(nameof(TrackContentVisibility));
            OnPropertyChanged(nameof(CustomIdleVisibility));
            OnPropertyChanged(nameof(CompactShelfBadgeVisibility));
            NotifySplitStateChanged();
        }
        else if (e.PropertyName is nameof(MediaViewModel.Theme) or nameof(MediaViewModel.ArtworkAccentColor) or nameof(MediaViewModel.DynamicColorTint))
        {
            RefreshThemeResources();
            OnPropertyChanged(nameof(ArtworkAccentColor));
            OnPropertyChanged(nameof(DynamicColorTint));
        }
        else if (e.PropertyName is nameof(MediaViewModel.ArtworkImage) or nameof(MediaViewModel.CompactArtworkImage) or nameof(MediaViewModel.HasArtwork))
        {
            OnPropertyChanged(nameof(ArtworkImage));
            OnPropertyChanged(nameof(CompactArtworkImage));
            OnPropertyChanged(nameof(HasArtwork));
            OnPropertyChanged(nameof(ArtworkFallbackVisibility));
            OnPropertyChanged(nameof(ArtworkAccentColor));
        }
        else if (e.PropertyName == nameof(MediaViewModel.FocusCustomMinutes) && _settingsService is not null)
        {
            CustomFocusMinutes = _settingsService.Current.FocusCustomMinutes;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void OnAppLanguageChanged(object? sender, string languageCode)
    {
        ApplyOnUi(() =>
        {
            if (_disposed) return;
            RefreshIdlePresentation();
            NotifyDeveloperPropertiesChanged();
            foreach (var item in ShelfItems)
            {
                item.RefreshLocalization();
            }

            OnPropertyChanged(nameof(CurrentTrackTitle));
            OnPropertyChanged(nameof(ExpandedHeaderTitle));
            OnPropertyChanged(nameof(ShelfDropPromptText));
            OnPropertyChanged(nameof(ShelfTotalSummary));
            OnPropertyChanged(nameof(MicMuteToolTip));
            OnPropertyChanged(nameof(HeadphoneStatusTooltip));
            OnPropertyChanged(nameof(BatterySummary));
            OnPropertyChanged(nameof(FocusTimerModeText));
            OnPropertyChanged(nameof(CustomFocusMinutesLabel));
            OnPropertyChanged(nameof(DetachedToolTip));
            OnPropertyChanged(nameof(ActiveAudioDeviceName));
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnsubscribePowerEvents();
        _systemPollTimer?.Stop();
        if (_systemPollTimer is not null)
        {
            _systemPollTimer.Tick -= OnSystemPollTick;
        }
        _systemPollTimer = null;

        _idleClockTimer?.Stop();
        if (_idleClockTimer is not null)
        {
            _idleClockTimer.Tick -= OnIdleClockTick;
        }

        _idleWeatherTimer?.Stop();
        if (_idleWeatherTimer is not null)
        {
            _idleWeatherTimer.Tick -= OnIdleWeatherTick;
        }

        _shelfStatusTimer?.Stop();
        if (_shelfStatusTimer is not null)
        {
            _shelfStatusTimer.Tick -= OnShelfStatusTimerTick;
        }

        try { _idleWeatherCts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _idleWeatherCts?.Dispose(); } catch (ObjectDisposedException) { }
        _idleWeatherCts = null;

        if (_settingsService is not null)
        {
            _settingsService.SettingsChanged -= OnIdleSettingsChanged;
            Pulse.Core.Localization.AppLocalization.LanguageChanged -= OnAppLanguageChanged;
        }

        if (_systemControl is not null)
        {
            _systemControl.AudioStateChanged -= OnSystemAudioStateChanged;
        }

        _media.PropertyChanged -= OnMediaPropertyChanged;
        _eventRouter.ActiveEventChanged -= OnActiveEventChanged;
        _focusTimer.Tick -= OnFocusTimerTick;
        _focusTimer.SessionCompleted -= OnFocusSessionCompleted;
        _dropShelf.ItemsChanged -= OnDropShelfItemsChanged;
        if (_ownsDropShelf)
        {
            _dropShelf.Dispose();
        }
        _focusTimer.Dispose();
        _systemEvents.Dispose();
        _fileOperations.Dispose();
        DisposeDeveloperWorkspace();
    }
}
