using System.ComponentModel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pulse.Core.Services;
using Pulse.Services.Glass;
using Pulse.Services.System;
using Pulse.ViewModels;
using Windows.Graphics;

namespace Pulse.Views.Settings;

public sealed partial class SettingsWindow : Window
{
    private readonly IntPtr _hwnd;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        SettingsRoot.DataContext = viewModel;
        Title = Pulse.Core.Localization.AppLocalization.Get("Settings_WindowTitle");
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        FitToWorkArea();
        ConfigureTitleBarChrome();

        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }
        }
        catch
        {
            // Non-fatal if icon asset is unavailable.
        }

        ApplyTheme(viewModel.ThemeIndex);

        viewModel.PropertyChanged += OnSettingsPropertyChanged;
        SettingsRoot.ActualThemeChanged += OnActualThemeChanged;

        async void OnActivatedOnce(object sender, WindowActivatedEventArgs args)
        {
            Activated -= OnActivatedOnce;
            try
            {
                await viewModel.InitializeAsync();
                ApplyTheme(viewModel.ThemeIndex);
            }
            catch (Exception ex)
            {
                CrashLogger.Write("SettingsWindow.Activated", ex);
            }
        }

        Activated += OnActivatedOnce;
        Closed += (_, _) =>
        {
            Activated -= OnActivatedOnce;
            viewModel.PropertyChanged -= OnSettingsPropertyChanged;
            SettingsRoot.ActualThemeChanged -= OnActualThemeChanged;
            _ = FlushAndDisposeAsync(viewModel);
        };
    }

    private void ConfigureTitleBarChrome()
    {
        if (!AppWindowTitleBar.IsCustomizationSupported())
        {
            TitleBarDragRegion.Visibility = Visibility.Collapsed;
            return;
        }

        var titleBar = AppWindow.TitleBar;
        titleBar.ExtendsContentIntoTitleBar = true;
        titleBar.BackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.InactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        SetTitleBar(TitleBarDragRegion);
    }

    private static async Task FlushAndDisposeAsync(SettingsViewModel viewModel)
    {
        try
        {
            await viewModel.FlushPendingSaveAsync();
        }
        catch (Exception ex)
        {
            CrashLogger.Write("SettingsWindow.FlushAndDisposeAsync", ex);
        }
        finally
        {
            viewModel.Dispose();
        }
    }

    private void FitToWorkArea()
    {
        var dpiScale = Win32WindowHelper.GetEffectiveDpiScale(_hwnd);
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var margin = (int)Math.Round(16 * dpiScale);

        // Keep the footer on-screen even at 125%/150% scaling or when Windows
        // restores the window lower than the primary work area.
        var width = Math.Min(
            (int)Math.Round(520 * dpiScale),
            Math.Max(1, workArea.Width - margin * 2));
        var height = Math.Min(
            (int)Math.Round(700 * dpiScale),
            Math.Max(1, workArea.Height - margin * 2));

        var x = workArea.X + (workArea.Width - width) / 2;
        var islandClearance = (int)Math.Round(66 * dpiScale);
        var centeredY = workArea.Y + Math.Max(margin, (workArea.Height - height) / 2);
        // Push slightly below the top notch strip when vertical headroom allows live compact preview above.
        var y = (workArea.Height - islandClearance - margin >= height)
            ? Math.Max(centeredY, workArea.Y + islandClearance)
            : centeredY;
        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is not SettingsViewModel viewModel)
        {
            return;
        }

        if (args.PropertyName == nameof(SettingsViewModel.ThemeIndex))
        {
            ApplyTheme(viewModel.ThemeIndex);
        }
        else if (args.PropertyName == nameof(SettingsViewModel.LanguageIndex))
        {
            Title = Pulse.Core.Localization.AppLocalization.Get("Settings_WindowTitle");
            UpdateLanguageToggleVisuals();
        }
        else if (args.PropertyName is nameof(SettingsViewModel.StatusMessage) or nameof(SettingsViewModel.IsStatusError)
                 or nameof(SettingsViewModel.LocationStatusMessage) or nameof(SettingsViewModel.IsLocationError))
        {
            UpdateStatusTextBrushes(viewModel);
        }
    }

    private void UpdateStatusTextBrushes(SettingsViewModel viewModel)
    {
        if (StatusMessageText is not null)
        {
            var key = viewModel.IsStatusError ? "SettingsWarning" : "SettingsAccent";
            if (SettingsRoot.Resources.TryGetValue(key, out var obj) && obj is Microsoft.UI.Xaml.Media.Brush brush)
            {
                StatusMessageText.Foreground = brush;
            }
        }

        if (LocationStatusText is not null)
        {
            var key = viewModel.IsLocationError ? "SettingsWarning" : "SettingsSecondary";
            if (SettingsRoot.Resources.TryGetValue(key, out var obj) && obj is Microsoft.UI.Xaml.Media.Brush brush)
            {
                LocationStatusText.Foreground = brush;
            }
        }
    }

    private void OnLocationCityKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter &&
            SettingsRoot.DataContext is SettingsViewModel viewModel &&
            viewModel.ApplyLocationCommand.CanExecute(null))
        {
            e.Handled = true;
            viewModel.ApplyLocationCommand.Execute(null);
        }
    }

    private async void OnAddLocalRepoClick(object sender, RoutedEventArgs e)
    {
        if (SettingsRoot.DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        const uint noMoveNoSizeNoActivate = 0x0001 | 0x0002 | 0x0010;
        var hwndTopMost = new IntPtr(-1);
        var hwndNoTopMost = new IntPtr(-2);
        try
        {
            if (_hwnd != IntPtr.Zero)
            {
                _ = Win32WindowHelper.SetWindowPos(_hwnd, hwndNoTopMost, 0, 0, 0, 0, noMoveNoSizeNoActivate);
            }

            var picker = new Windows.Storage.Pickers.FolderPicker();
            picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null && !string.IsNullOrWhiteSpace(folder.Path))
            {
                viewModel.AddLocalRepository(folder.Path);
            }
        }
        catch (Exception ex)
        {
            CrashLogger.Write("SettingsWindow.OnAddLocalRepoClick", ex);
        }
        finally
        {
            if (_hwnd != IntPtr.Zero)
            {
                _ = Win32WindowHelper.SetWindowPos(_hwnd, hwndTopMost, 0, 0, 0, 0, noMoveNoSizeNoActivate);
            }
        }
    }

    private void OnRemoveLocalRepoClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe &&
            fe.Tag is string path &&
            SettingsRoot.DataContext is SettingsViewModel viewModel)
        {
            viewModel.RemoveLocalRepository(path);
        }
    }

    private void OnNewGitHubRepoKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter &&
            SettingsRoot.DataContext is SettingsViewModel viewModel &&
            viewModel.AddGitHubRepositoryCommand.CanExecute(null))
        {
            e.Handled = true;
            viewModel.AddGitHubRepositoryCommand.Execute(null);
        }
    }

    private void OnRemoveGitHubRepoClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe &&
            fe.Tag is string slug &&
            SettingsRoot.DataContext is SettingsViewModel viewModel)
        {
            viewModel.RemoveGitHubRepository(slug);
        }
    }

    private void OnSaveGitHubTokenClick(object sender, RoutedEventArgs e)
    {
        if (SettingsRoot.DataContext is SettingsViewModel viewModel && GitHubTokenPasswordBox is not null)
        {
            viewModel.SaveGitHubToken(GitHubTokenPasswordBox.Password);
            GitHubTokenPasswordBox.Password = string.Empty;
        }
    }

    private void OnClearGitHubTokenClick(object sender, RoutedEventArgs e)
    {
        if (SettingsRoot.DataContext is SettingsViewModel viewModel)
        {
            if (GitHubTokenPasswordBox is not null)
            {
                GitHubTokenPasswordBox.Password = string.Empty;
            }
            viewModel.ClearGitHubToken();
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || SettingsRoot.DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        button.IsEnabled = false;
        try
        {
            await viewModel.SaveNowAsync();
        }
        catch (Exception ex)
        {
            CrashLogger.Write("SettingsWindow.OnSaveClick", ex);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void OnRestoreDefaultsClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || SettingsRoot.DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        if (SettingsRoot.XamlRoot is null)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = SettingsRoot.XamlRoot,
            RequestedTheme = SettingsRoot.ActualTheme,
            Title = Pulse.Core.Localization.AppLocalization.Get("Settings_ResetDialogTitle"),
            Content = Pulse.Core.Localization.AppLocalization.Get("Settings_ResetDialogContent"),
            PrimaryButtonText = Pulse.Core.Localization.AppLocalization.Get("Island_Reset"),
            CloseButtonText = Pulse.Core.Localization.AppLocalization.Get("Settings_ResetDialogCancel"),
            DefaultButton = ContentDialogButton.Primary
        };

        button.IsEnabled = false;
        try
        {
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            await viewModel.RestoreDefaultsAsync();
        }
        catch (Exception ex)
        {
            CrashLogger.Write("SettingsWindow.OnRestoreDefaultsClick", ex);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void ApplyTheme(int themeIndex)
    {
        var requestedTheme = themeIndex switch
        {
            1 => ElementTheme.Dark,
            2 => ElementTheme.Light,
            _ => ElementTheme.Default
        };

        // ResolveLight state cleanly from OS when System (0) is chosen so scalars & caption chrome stay synced.
        var isLight = themeIndex switch
        {
            1 => false,
            2 => true,
            _ => DesktopFrostService.IsSystemLightTheme()
        };

        var accent = isLight ? 0xFF1E7E34u : 0xFF30D158u;
        SettingsRoot.Resources["SystemAccentColor"] = DesktopFrostService.ToColor(accent);
        SettingsRoot.Resources["SystemAccentColorLight1"] = DesktopFrostService.ToColor(LiquidGlassEngine.BlendRgb(accent, 0xFFFFFFFFu, 0.25));
        SettingsRoot.Resources["SystemAccentColorLight2"] = DesktopFrostService.ToColor(LiquidGlassEngine.BlendRgb(accent, 0xFFFFFFFFu, 0.45));
        SettingsRoot.Resources["SystemAccentColorLight3"] = DesktopFrostService.ToColor(LiquidGlassEngine.BlendRgb(accent, 0xFFFFFFFFu, 0.65));
        SettingsRoot.Resources["SystemAccentColorDark1"] = DesktopFrostService.ToColor(LiquidGlassEngine.BlendRgb(accent, 0xFF000000u, 0.25));
        SettingsRoot.Resources["SystemAccentColorDark2"] = DesktopFrostService.ToColor(LiquidGlassEngine.BlendRgb(accent, 0xFF000000u, 0.45));
        SettingsRoot.Resources["SystemAccentColorDark3"] = DesktopFrostService.ToColor(LiquidGlassEngine.BlendRgb(accent, 0xFF000000u, 0.65));

        // Flip RequestedTheme AFTER ThemeDictionaries/SystemAccentColor are ready so WinUI's
        // native ThemeResource engine walks all bindings cleanly in a single pass.
        if (SettingsRoot.RequestedTheme != requestedTheme)
        {
            SettingsRoot.RequestedTheme = requestedTheme;
        }

        UpdateTitleBarChrome(isLight);
        UpdateLanguageToggleVisuals();
    }

    private void OnQuickLanguageTrClick(object sender, RoutedEventArgs e)
    {
        if (SettingsRoot.DataContext is SettingsViewModel viewModel)
        {
            viewModel.LanguageIndex = 1;
            UpdateLanguageToggleVisuals();
        }
    }

    private void OnQuickLanguageEnClick(object sender, RoutedEventArgs e)
    {
        if (SettingsRoot.DataContext is SettingsViewModel viewModel)
        {
            viewModel.LanguageIndex = 2;
            UpdateLanguageToggleVisuals();
        }
    }

    private void UpdateLanguageToggleVisuals()
    {
        if (LangTrButton is null || LangEnButton is null)
        {
            return;
        }

        var isTurkish = string.Equals(
            Pulse.Core.Localization.AppLocalization.CurrentLanguageCode,
            Pulse.Core.Localization.AppLocalization.TurkishLanguage,
            StringComparison.Ordinal);

        var activeBg = SettingsRoot.Resources.TryGetValue("SettingsButtonBackground", out var bgObj) && bgObj is Microsoft.UI.Xaml.Media.Brush b1
            ? b1
            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var activeFg = SettingsRoot.Resources.TryGetValue("SettingsAccent", out var fgObj) && fgObj is Microsoft.UI.Xaml.Media.Brush b2
            ? b2
            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
        var inactiveFg = SettingsRoot.Resources.TryGetValue("SettingsSecondary", out var inObj) && inObj is Microsoft.UI.Xaml.Media.Brush b3
            ? b3
            : activeFg;
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);

        LangTrButton.Background = isTurkish ? activeBg : transparent;
        LangTrButton.Foreground = isTurkish ? activeFg : inactiveFg;
        LangEnButton.Background = isTurkish ? transparent : activeBg;
        LangEnButton.Foreground = isTurkish ? inactiveFg : activeFg;
    }

    private void UpdateTitleBarChrome(bool isLight)
    {
        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            var titleBar = AppWindow.TitleBar;
            titleBar.BackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.InactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.ButtonForegroundColor = DesktopFrostService.ToColor(isLight ? 0xFF1C1C1Eu : 0xFFF5F5F7u);
            titleBar.ButtonInactiveForegroundColor = DesktopFrostService.ToColor(isLight ? 0xFF5A5A60u : 0xFFA6AAB4u);
            titleBar.ButtonHoverBackgroundColor = DesktopFrostService.ToColor(isLight ? 0x1A000000u : 0x1FFFFFFFu);
            titleBar.ButtonHoverForegroundColor = DesktopFrostService.ToColor(isLight ? 0xFF000000u : 0xFFFFFFFFu);
            titleBar.ButtonPressedBackgroundColor = DesktopFrostService.ToColor(isLight ? 0x29000000u : 0x33FFFFFFu);
            titleBar.ButtonPressedForegroundColor = DesktopFrostService.ToColor(isLight ? 0xFF000000u : 0xFFFFFFFFu);
        }

        Win32WindowHelper.TrySetImmersiveDarkMode(_hwnd, !isLight);
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        if (SettingsRoot.RequestedTheme == ElementTheme.Default)
        {
            ApplyTheme(0);
        }
    }

    public Task<bool> ExportSnapshotAsync(string outputPath)
        => DesktopFrostService.RenderElementToPngAsync(SettingsRoot, outputPath);
}
