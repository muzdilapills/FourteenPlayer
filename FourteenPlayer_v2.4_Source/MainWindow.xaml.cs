using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;
using WpfCursors = System.Windows.Input.Cursors;
using WpfBrushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;
using Drawing = System.Drawing;
using DrawingIcon = System.Drawing.SystemIcons;

namespace FourteenPlayer;

public partial class MainWindow : Window
{
        private readonly SmtcAudioEngine _audio;
    private readonly DiscordRpcManager _discordRpc;
    private readonly DispatcherTimer _playbackTimer = new();
    private readonly DispatcherTimer _perfTimer = new();

    private readonly ObservableCollection<TrackItem> _allTracks = new();
    private readonly ObservableCollection<TrackItem> _displayTracks = new();

    private Forms.NotifyIcon? _notifyIcon;
    private PlayerSettings _settings = new();

    private int _currentTrackIndex = -1;
    private bool _isPlaying = false;
    private bool _isDraggingSeek = false;
    private double _previousVolume = 0.7;
    private bool _isMuted = false;
    private bool _isShuffle = false;

    // Repeat Modes: 0 = Off, 1 = Repeat All (Список), 2 = Repeat Album (Альбом), 3 = Repeat One (Трек)
    private int _repeatMode = 1;
    private readonly Random _random = new();

    private bool _isExplicitExit = false;
    private bool _isInitialized = false;

    // Track being renamed
    private TrackItem? _renamingTrack;

    // Update Checker
    private enum UpdateCheckState { Checking, UpToDate, UpdateAvailable, Error }
    private UpdateCheckState _updateState = UpdateCheckState.Checking;
    private const string WebsiteReleasesUrl = "https://github.com/muzdilapills/FourteenPlayer/releases";
    private const string CurrentAppVersion = "2.4";
    private const string AuthorGithubUrl = "https://github.com/muzdilapills";
    private const string AuthorTelegramUrl = "https://t.me/muzdilapills";

    // Playlists state
    private PlaylistModel? _activePlaylist;
    private PlaylistModel? _editingPlaylist;
    private readonly ObservableCollection<SelectableTrackModel> _selectableTracks = new();
    private TrackItem? _trackToAddToPlaylist;
    private readonly ObservableCollection<AddToPlaylistEntry> _addToPlaylistEntries = new();

    // Playback Queue state
    private readonly List<int> _playbackQueue = new();
    private int _queueIndex = -1;
    private readonly ObservableCollection<QueueTrackItem> _queueDisplayItems = new();

    // CPU Performance tracking
    private readonly Stopwatch _cpuStopwatch = Stopwatch.StartNew();
    private TimeSpan _lastCpuTime = TimeSpan.Zero;
    private double _smoothedCpu = 0.0;

    public MainWindow()
    {
        _settings = PlayerSettings.Load();
        ApplyTheme();

        // Initialize Discord Rich Presence
        _discordRpc = new DiscordRpcManager(_settings.DiscordClientId)
        {
            IsEnabled = _settings.EnableDiscordRpc,
            HeadlineMode = _settings.DiscordHeadlineMode
        };

        // Initialize SmtcAudioEngine with callbacks
        _audio = new SmtcAudioEngine(
            onPlayPause: () => Dispatcher.Invoke(TogglePlayPause),
            onNext: () => Dispatcher.Invoke(PlayNextTrack),
            onPrev: () => Dispatcher.Invoke(PlayPreviousTrack),
            onStop: () => Dispatcher.Invoke(StopPlayback),
            onMediaOpened: (dur) => Dispatcher.Invoke(() => Player_MediaOpened(dur)),
            onMediaEnded: () => Dispatcher.Invoke(Player_MediaEnded),
            onMediaFailed: (err) => Dispatcher.Invoke(() => Player_MediaFailed(err))
        );

        InitializeComponent();

        try
        {
            var iconUri = new Uri("pack://application:,,,/app_icon.ico", UriKind.RelativeOrAbsolute);
            this.Icon = BitmapFrame.Create(iconUri);
        }
        catch { }

        PlaylistListBox.ItemsSource = _displayTracks;
        QueueListBox.ItemsSource = _queueDisplayItems;

        // Enable smooth dragging across entire slider track (both Seek and Volume)
        SliderDragHelper.EnableSmoothDrag(
            SeekSlider,
            onDragStarted: (val) =>
            {
                _isDraggingSeek = true;
            },
            onDrag: (val) =>
            {
                TxtCurrentTime.Text = FormatTime(TimeSpan.FromSeconds(val));
            },
            onDragCompleted: (val) =>
            {
                _isDraggingSeek = false;
                _audio.Position = TimeSpan.FromSeconds(val);
                if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
                {
                    var cur = _allTracks[_currentTrackIndex];
                    _discordRpc?.UpdatePlaying(cur.Title, cur.Artist, _audio.Position, cur.Duration);
                }
            });

        SliderDragHelper.EnableSmoothDrag(
            VolumeSlider,
            onDragStarted: (val) =>
            {
                if (_isMuted)
                {
                    _isMuted = false;
                }
            },
            onDrag: (val) =>
            {
                _audio.Volume = val;
                int percent = (int)Math.Round(val * 100);
                TxtVolumePercent.Text = $"{percent}%";
                // volume icon updated via ValueChanged
            },
            onDragCompleted: (val) =>
            {
                _previousVolume = val;
                SaveCurrentSettings();
            });

        // Configure Playback Timer (fast 100ms for smooth counter)
        _playbackTimer.Interval = TimeSpan.FromMilliseconds(100);
        _playbackTimer.Tick += PlaybackTimer_Tick;

        // Configure CPU Performance Monitor Timer (every 2.5s)
        _perfTimer.Interval = TimeSpan.FromMilliseconds(2500);
        _perfTimer.Tick += PerfTimer_Tick;
        _perfTimer.Start();

        // Initialize System Tray Icon
        InitSystemTray();

        // Initialize CPU measurement baseline
        try
        {
            using var proc = Process.GetCurrentProcess();
            _lastCpuTime = proc.TotalProcessorTime;
            _cpuStopwatch.Restart();
        }
        catch { }

        // Load Settings & Saved Playlist
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = PlayerSettings.Load();
        _discordRpc?.UpdateIdle();

        // Restore Volume
        _previousVolume = _settings.Volume > 0 ? _settings.Volume : 0.7;
        _isMuted = _settings.IsMuted;
        _isShuffle = _settings.IsShuffle;
        _repeatMode = Math.Clamp(_settings.RepeatMode, 0, 3);

        VolumeSlider.Value = _isMuted ? 0 : _previousVolume;
        ApplyVolume();

        UpdateShuffleButtonUI();
        UpdateRepeatButtonUI();

        // Restore Playlist
        if (_settings.PlaylistFiles.Count > 0)
        {
            var existingFiles = _settings.PlaylistFiles.Where(File.Exists).ToList();
            if (existingFiles.Count > 0)
            {
                AddFilesToPlaylist(existingFiles, autoPlay: false);

                if (_settings.LastTrackIndex >= 0 && _settings.LastTrackIndex < _allTracks.Count)
                {
                    SelectTrack(_settings.LastTrackIndex);
                }
            }
        }

        // Apply Custom Cover
        ApplyCustomCover(_settings.CustomCoverPath);
        if (!string.IsNullOrWhiteSpace(_settings.CustomCoverDiscordUrl))
        {
            _discordRpc?.SetCustomImage(_settings.CustomCoverDiscordUrl);
        }

        // Apply Personalization & Settings
        ChkEnablePlaylists.IsChecked = _settings.EnablePlaylists;
        ChkMinimizeToTray.IsChecked = _settings.MinimizeToTray;
        ChkShowPerfStats.IsChecked = _settings.ShowPerfStats;
        UpdatePerfStatsVisibility();
        TxtDiscordCoverUrl.Text = _settings.CustomCoverDiscordUrl;
        ApplyTheme();

        if (_settings.DiscordHeadlineMode == "Track")
            RbHeadlineTrack.IsChecked = true;
        else
            RbHeadlineApp.IsChecked = true;

        // Restore Playlists State
        if (_settings.EnablePlaylists && !string.IsNullOrWhiteSpace(_settings.ActivePlaylistName) && _settings.ActivePlaylistName != "Добавленное")
        {
            _activePlaylist = _settings.Playlists.FirstOrDefault(p => p.Name.Equals(_settings.ActivePlaylistName, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            _activePlaylist = null;
        }
        RenderPlaylistTabs();
        ApplyFilter();

        // Check Nickname: First time prompt or display
        if (string.IsNullOrWhiteSpace(_settings.Nickname))
        {
            ShowNicknamePrompt(isInitialSetup: true);
        }
        else
        {
            TxtHeaderNickname.Text = $" - {_settings.Nickname}";
            TxtAboutNickname.Text = _settings.Nickname;
        }

        UpdatePerformanceStats();

        // Start checking for updates in background
        _ = CheckForUpdatesAsync();

        _isInitialized = true;
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SaveCurrentSettings();

        if (!_isExplicitExit && _settings.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            if (_notifyIcon != null)
            {
                _notifyIcon.ShowBalloonTip(1500, "FourteenPlayer", "Приложение свернуто в трей. Музыка продолжает играть.", Forms.ToolTipIcon.Info);
            }
            return;
        }

        _playbackTimer.Stop();
        _perfTimer.Stop();

        _discordRpc?.Dispose();
        _audio.Dispose();

        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
    }

    private void SaveCurrentSettings()
    {
        _settings.Volume = _isMuted ? _previousVolume : VolumeSlider.Value;
        _settings.IsMuted = _isMuted;
        _settings.IsShuffle = _isShuffle;
        _settings.RepeatMode = _repeatMode;
        _settings.LastTrackIndex = _currentTrackIndex;
        _settings.PlaylistFiles = _allTracks.Select(t => t.FilePath).ToList();
        _settings.ActivePlaylistName = _activePlaylist?.Name ?? "Добавленное";
        _settings.Save();
    }

    #region Update Checker

    private async Task CheckForUpdatesAsync()
    {
        _updateState = UpdateCheckState.Checking;
        TxtStatusBarRight.Text = "Проверка обновления";
        TxtStatusBarRight.Foreground = (System.Windows.Application.Current?.Resources["TextSecondary"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x9C, 0xA3, 0xAF));
        BtnStatusUpdate.IsHitTestVisible = true;
        BtnStatusUpdate.Cursor = WpfCursors.Arrow;
        BtnStatusUpdate.ToolTip = "Идет проверка обновлений на GitHub...";

        try
        {
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(7);
            client.DefaultRequestHeaders.Add("User-Agent", "FourteenPlayer-Client");

            // Запрашиваем список релизов, чтобы учитывать только Windows-версии с .exe файлами (игнорируя Android APK)
            string apiUrl = "https://api.github.com/repos/muzdilapills/FourteenPlayer/releases?per_page=20";
            var response = await client.GetAsync(apiUrl);

            if (response.IsSuccessStatusCode)
            {
                string json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string? candidateTag = null;

                if (root.ValueKind == JsonValueKind.Array)
                {
                    foreach (var rel in root.EnumerateArray())
                    {
                        if (rel.TryGetProperty("draft", out var draftProp) && draftProp.GetBoolean())
                            continue;

                        // Проверяем наличие хотя бы одного .exe файла среди ассетов (для Windows)
                        bool hasExe = false;
                        if (rel.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var asset in assetsProp.EnumerateArray())
                            {
                                if (asset.TryGetProperty("name", out var assetNameProp))
                                {
                                    string assetName = assetNameProp.GetString() ?? "";
                                    if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                    {
                                        hasExe = true;
                                        break;
                                    }
                                }
                            }
                        }

                        // Учитываем только релизы, содержащие .exe (не учитываем чисто Android .apk релизы)
                        if (hasExe)
                        {
                            if (rel.TryGetProperty("tag_name", out var tagProp))
                            {
                                candidateTag = tagProp.GetString()?.Trim();
                            }
                            break; // Найден самый свежий релиз для Windows
                        }
                    }
                }

                bool hasNewer = !string.IsNullOrEmpty(candidateTag) && IsVersionNewer(candidateTag, CurrentAppVersion);

                Dispatcher.Invoke(() =>
                {
                    if (hasNewer && !string.IsNullOrEmpty(candidateTag))
                    {
                        _updateState = UpdateCheckState.UpdateAvailable;
                        TxtStatusBarRight.Text = "Вышло обновление!";
                        TxtStatusBarRight.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                        BtnStatusUpdate.IsHitTestVisible = true;
                        BtnStatusUpdate.Cursor = WpfCursors.Hand;
                        BtnStatusUpdate.ToolTip = $"Доступна новая версия {candidateTag}! Нажмите, чтобы открыть окно обновления.";

                        // Show update dialog with dynamic version info
                        TxtUpdateModalDesc.Text = $"Найдена новая версия {candidateTag} на GitHub. Нажмите «ДА», чтобы перейти на страницу релизов и скачать её, или «НЕТ», чтобы остаться на текущей (v{CurrentAppVersion}).";
                        UpdateModalOverlay.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        _updateState = UpdateCheckState.UpToDate;
                        TxtStatusBarRight.Text = "Все класс, у вас новая версия";
                        TxtStatusBarRight.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                        BtnStatusUpdate.IsHitTestVisible = false;
                        BtnStatusUpdate.Cursor = WpfCursors.Arrow;
                        BtnStatusUpdate.ToolTip = null;
                    }
                });
            }
            else
            {
                Dispatcher.Invoke(SetUpdateCheckError);
            }
        }
        catch
        {
            Dispatcher.Invoke(SetUpdateCheckError);
        }
    }

    private void SetUpdateCheckError()
    {
        _updateState = UpdateCheckState.Error;
        TxtStatusBarRight.Text = "Что-то пошло не так";
        TxtStatusBarRight.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
        BtnStatusUpdate.IsHitTestVisible = true;
        BtnStatusUpdate.Cursor = WpfCursors.Hand;
        BtnStatusUpdate.ToolTip = "Не удалось проверить обновление. Нажмите здесь, чтобы перезапустить приложение.";
    }

    private static bool IsVersionNewer(string remoteTag, string currentVer)
    {
        if (string.IsNullOrWhiteSpace(remoteTag)) return false;

        static Version? ParseNormVersion(string raw)
        {
            string s = raw.Trim().TrimStart('v', 'V');
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            int dotCount = s.Count(c => c == '.');
            if (dotCount == 0 && int.TryParse(s, out _)) s += ".0";
            return Version.TryParse(s, out var v) ? v : null;
        }

        var rVer = ParseNormVersion(remoteTag);
        var cVer = ParseNormVersion(currentVer);
        if (rVer != null && cVer != null)
        {
            return rVer > cVer;
        }

        return false;
    }

    private void BtnStatusUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_updateState == UpdateCheckState.UpdateAvailable)
        {
            UpdateModalOverlay.Visibility = Visibility.Visible;
        }
        else if (_updateState == UpdateCheckState.Error)
        {
            RestartApplication();
        }
    }

    private void BtnUpdateYes_Click(object sender, RoutedEventArgs e)
    {
        UpdateModalOverlay.Visibility = Visibility.Collapsed;
        OpenUrl(WebsiteReleasesUrl);
    }

    private void BtnUpdateNo_Click(object sender, RoutedEventArgs e)
    {
        DismissUpdateModal();
    }

    private void BtnCloseUpdateModal_Click(object sender, RoutedEventArgs e)
    {
        DismissUpdateModal();
    }

    private void UpdateModalBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DismissUpdateModal();
    }

    private void DismissUpdateModal()
    {
        UpdateModalOverlay.Visibility = Visibility.Collapsed;
        // Кнопка нет просто ну ничего не делает, но снизу текст о том что вышло обновление подсвечивается красным цветом
        TxtStatusBarRight.Text = "Вышло обновление!";
        TxtStatusBarRight.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
        BtnStatusUpdate.IsHitTestVisible = true;
        BtnStatusUpdate.Cursor = WpfCursors.Hand;
        BtnStatusUpdate.ToolTip = "Доступно обновление. Нажмите, чтобы открыть окно обновления.";
    }

    private void RestartApplication()
    {
        try
        {
            var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(exePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true
                });
            }

            _isExplicitExit = true;
            System.Windows.Application.Current.Shutdown();
        }
        catch { }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch { }
    }

    #endregion

    #region Settings & Version History & Rename Overlays

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        VersionHistoryOverlay.Visibility = Visibility.Collapsed;
        RenameModalOverlay.Visibility = Visibility.Collapsed;
        NicknameModalOverlay.Visibility = Visibility.Collapsed;
        CreatePlaylistModalOverlay.Visibility = Visibility.Collapsed;
        UpdateModalOverlay.Visibility = Visibility.Collapsed;
        SettingsOverlay.Visibility = Visibility.Visible;
        SwitchSettingsTab(_currentSettingsTab);

        if (TxtDiscordClientId != null)
            TxtDiscordClientId.Text = _settings.DiscordClientId;
        if (ChkEnableDiscordRpc != null)
            ChkEnableDiscordRpc.IsChecked = _settings.EnableDiscordRpc;
        if (TxtDiscordStatusMsg != null)
            TxtDiscordStatusMsg.Visibility = Visibility.Collapsed;

        if (ChkEnablePlaylists != null)
            ChkEnablePlaylists.IsChecked = _settings.EnablePlaylists;
        if (ChkMinimizeToTray != null)
            ChkMinimizeToTray.IsChecked = _settings.MinimizeToTray;

        if (RbHeadlineTrack != null && RbHeadlineApp != null)
        {
            if (_settings.DiscordHeadlineMode == "Track")
                RbHeadlineTrack.IsChecked = true;
            else
                RbHeadlineApp.IsChecked = true;
        }
        if (TxtDiscordCoverUrl != null)
            TxtDiscordCoverUrl.Text = _settings.CustomCoverDiscordUrl;
        if (TxtAboutNickname != null)
            TxtAboutNickname.Text = string.IsNullOrWhiteSpace(_settings.Nickname) ? "Гость" : _settings.Nickname;

        ApplyCustomCover(_settings.CustomCoverPath);
    }

    private void BtnCloseSettings_Click(object sender, RoutedEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
    }

    private void SettingsBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
    }

    private void BtnTabControls_Click(object sender, MouseButtonEventArgs e)
    {
        SwitchSettingsTab(0);
    }

    private void BtnTabPersonalization_Click(object sender, MouseButtonEventArgs e)
    {
        SwitchSettingsTab(1);
    }

    private void BtnTabDiscord_Click(object sender, MouseButtonEventArgs e)
    {
        SwitchSettingsTab(2);
    }

    private void BtnTabAbout_Click(object sender, MouseButtonEventArgs e)
    {
        SwitchSettingsTab(3);
    }

    private int _currentSettingsTab = 0;

    private void SwitchSettingsTab(int tabIndex)
    {
        _currentSettingsTab = tabIndex;
        if (TabContentControls == null || TabBorderControls == null) return;

        TabContentControls.Visibility = tabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        TabContentPersonalization.Visibility = tabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        TabContentDiscord.Visibility = tabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        TabContentAbout.Visibility = tabIndex == 3 ? Visibility.Visible : Visibility.Collapsed;

        var res = System.Windows.Application.Current?.Resources;
        var activeBg = (res?["BgActive"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x1C, 0x24, 0x36));
        var activeBorder = (res?["AccentColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
        var activeText = (res?["AccentColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
        var inactiveText = (res?["TextSecondary"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x9C, 0xA3, 0xAF));

        TabBorderControls.Background = tabIndex == 0 ? activeBg : WpfBrushes.Transparent;
        TabBorderControls.BorderBrush = tabIndex == 0 ? activeBorder : WpfBrushes.Transparent;
        TxtTabControls.Foreground = tabIndex == 0 ? activeText : inactiveText;

        TabBorderPersonalization.Background = tabIndex == 1 ? activeBg : WpfBrushes.Transparent;
        TabBorderPersonalization.BorderBrush = tabIndex == 1 ? activeBorder : WpfBrushes.Transparent;
        TxtTabPersonalization.Foreground = tabIndex == 1 ? activeText : inactiveText;

        TabBorderDiscord.Background = tabIndex == 2 ? activeBg : WpfBrushes.Transparent;
        TabBorderDiscord.BorderBrush = tabIndex == 2 ? activeBorder : WpfBrushes.Transparent;
        TxtTabDiscord.Foreground = tabIndex == 2 ? activeText : inactiveText;

        TabBorderAbout.Background = tabIndex == 3 ? activeBg : WpfBrushes.Transparent;
        TabBorderAbout.BorderBrush = tabIndex == 3 ? activeBorder : WpfBrushes.Transparent;
        TxtTabAbout.Foreground = tabIndex == 3 ? activeText : inactiveText;
    }

    private void BtnApplyDiscordId_Click(object sender, RoutedEventArgs e)
    {
        string newId = TxtDiscordClientId.Text.Trim();
        if (string.IsNullOrWhiteSpace(newId)) return;

        _settings.DiscordClientId = newId;
        _settings.Save();
        _discordRpc?.UpdateClientId(newId);

        if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
        {
            var cur = _allTracks[_currentTrackIndex];
            _discordRpc?.UpdatePlaying(cur.Title, cur.Artist, _audio.Position, cur.Duration);
        }

        TxtDiscordStatusMsg.Text = "✓ ID приложения Discord сохранен и применен!";
        TxtDiscordStatusMsg.Visibility = Visibility.Visible;
    }

    private void ChkEnableDiscordRpc_Changed(object sender, RoutedEventArgs e)
    {
        if (_settings == null) return;
        _settings.EnableDiscordRpc = ChkEnableDiscordRpc.IsChecked == true;
        _settings.Save();

        if (_discordRpc != null)
        {
            _discordRpc.IsEnabled = _settings.EnableDiscordRpc;
            if (!_settings.EnableDiscordRpc)
            {
                _discordRpc.Clear();
            }
            else if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
            {
                var cur = _allTracks[_currentTrackIndex];
                _discordRpc.UpdatePlaying(cur.Title, cur.Artist, _audio.Position, cur.Duration);
            }
        }
    }

    private void BtnOpenDiscordDev_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl("https://discord.com/developers/applications");
    }

    private void BtnWebsiteLink_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(WebsiteReleasesUrl);
    }

    private void BtnAuthorGithub_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(AuthorGithubUrl);
    }

    private void BtnAuthorTelegram_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(AuthorTelegramUrl);
    }

    #region Personalization & Cover Art

    private void ApplyCustomCover(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();

                ImgNowPlayingCover.Source = bitmap;
                if (ImgTitleBarLogo != null)
                    ImgTitleBarLogo.Source = bitmap;
                if (ImgPersonalizationCoverPreview != null)
                    ImgPersonalizationCoverPreview.Source = bitmap;
                if (TxtCoverFileName != null)
                    TxtCoverFileName.Text = Path.GetFileName(path);

                _ = _audio.UpdateCoverArtAsync(path);
            }
            else
            {
                var defaultUri = new Uri("pack://application:,,,/app_icon.png", UriKind.Absolute);
                var bitmap = new BitmapImage(defaultUri);
                ImgNowPlayingCover.Source = bitmap;
                if (ImgTitleBarLogo != null)
                    ImgTitleBarLogo.Source = bitmap;
                if (ImgPersonalizationCoverPreview != null)
                    ImgPersonalizationCoverPreview.Source = bitmap;
                if (TxtCoverFileName != null)
                    TxtCoverFileName.Text = "Используется стандартный аватар приложения";

                _ = _audio.UpdateCoverArtAsync(null);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ApplyCustomCover] Error: {ex.Message}");
        }
    }

    private static Task<string?> UploadCoverForDiscordAsync(string filePath)
    {
        return Task.Run(() =>
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "curl.exe",
                    Arguments = $"-s -F \"file=@{filePath}\" https://tmpfiles.org/api/v1/upload",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return null;

                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(8000);

                if (!string.IsNullOrWhiteSpace(output))
                {
                    using var doc = JsonDocument.Parse(output);
                    if (doc.RootElement.TryGetProperty("data", out var dataElem) &&
                        dataElem.TryGetProperty("url", out var urlElem))
                    {
                        string? rawUrl = urlElem.GetString();
                        if (!string.IsNullOrWhiteSpace(rawUrl))
                        {
                            return rawUrl.Replace("tmpfiles.org/", "tmpfiles.org/dl/");
                        }
                    }
                }
            }
            catch { }
            return null;
        });
    }

    private void BtnChooseCover_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите изображение для обложки треков",
            Filter = "Изображения (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|Все файлы (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                string targetDir = PlayerSettings.AppDataDirectory;
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

                string ext = Path.GetExtension(dlg.FileName);
                if (string.IsNullOrWhiteSpace(ext)) ext = ".png";

                string destFile = Path.Combine(targetDir, $"custom_cover{ext}");
                File.Copy(dlg.FileName, destFile, overwrite: true);

                _settings.CustomCoverPath = destFile;
                _settings.Save();

                // 1. Immediately apply to Player UI and Windows SMTC
                ApplyCustomCover(destFile);

                // 2. Update Discord RPC
                if (!string.IsNullOrWhiteSpace(_settings.CustomCoverDiscordUrl))
                {
                    _discordRpc?.SetCustomImage(_settings.CustomCoverDiscordUrl);
                }
                else
                {
                    _ = Task.Run(async () =>
                    {
                        string? url = await UploadCoverForDiscordAsync(destFile);
                        if (!string.IsNullOrWhiteSpace(url))
                        {
                            Dispatcher.Invoke(() =>
                            {
                                _settings.CustomCoverDiscordUrl = url;
                                _settings.Save();
                                if (TxtDiscordCoverUrl != null)
                                    TxtDiscordCoverUrl.Text = url;
                                _discordRpc?.SetCustomImage(url);
                            });
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, $"Не удалось установить обложку: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void BtnResetCover_Click(object sender, RoutedEventArgs e)
    {
        _settings.CustomCoverPath = "";
        _settings.CustomCoverDiscordUrl = "";
        _settings.Save();
        ApplyCustomCover(null);
        _discordRpc?.SetCustomImage(null);
        if (TxtDiscordCoverUrl != null)
            TxtDiscordCoverUrl.Text = "";
    }

    private void BtnApplyDiscordCoverUrl_Click(object sender, RoutedEventArgs e)
    {
        string raw = TxtDiscordCoverUrl.Text.Trim();
        string normalized = DiscordRpcManager.NormalizeImageUrl(raw);
        _settings.CustomCoverDiscordUrl = normalized;
        _settings.Save();
        TxtDiscordCoverUrl.Text = normalized;
        _discordRpc?.SetCustomImage(normalized);

        if (TxtDiscordCoverStatus != null)
        {
            TxtDiscordCoverStatus.Text = "Картинка Discord успешно обновлена!";
            TxtDiscordCoverStatus.Visibility = Visibility.Visible;
        }
    }

    private void BtnResetDiscordCoverUrl_Click(object sender, RoutedEventArgs e)
    {
        _settings.CustomCoverDiscordUrl = "";
        _settings.Save();
        _discordRpc?.SetCustomImage(null);
        if (TxtDiscordCoverUrl != null)
            TxtDiscordCoverUrl.Text = "";

        if (TxtDiscordCoverStatus != null)
        {
            TxtDiscordCoverStatus.Text = "Сброшено к официальному логотипу.";
            TxtDiscordCoverStatus.Visibility = Visibility.Visible;
        }
    }

    private void RbHeadline_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _settings == null || _discordRpc == null || RbHeadlineTrack == null) return;
        _settings.DiscordHeadlineMode = RbHeadlineTrack.IsChecked == true ? "Track" : "App";
        _settings.Save();
        _discordRpc.HeadlineMode = _settings.DiscordHeadlineMode;

        if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
        {
            var cur = _allTracks[_currentTrackIndex];
            if (cur != null && _audio != null)
                _discordRpc.UpdatePlaying(cur.Title, cur.Artist, _audio.Position, cur.Duration);
        }
        else if (!_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
        {
            var cur = _allTracks[_currentTrackIndex];
            if (cur != null)
                _discordRpc.UpdatePaused(cur.Title);
        }
    }

    private void ChkEnablePlaylists_Changed(object sender, RoutedEventArgs e)
    {
        if (_settings == null) return;
        _settings.EnablePlaylists = ChkEnablePlaylists.IsChecked == true;
        _settings.Save();
        RenderPlaylistTabs();
        ApplyFilter();
    }

    private void ChkMinimizeToTray_Changed(object sender, RoutedEventArgs e)
    {
        if (_settings == null) return;
        _settings.MinimizeToTray = ChkMinimizeToTray.IsChecked == true;
        _settings.Save();
    }

    private void ChkShowPerfStats_Changed(object sender, RoutedEventArgs e)
    {
        if (_settings == null) return;
        _settings.ShowPerfStats = ChkShowPerfStats.IsChecked == true;
        _settings.Save();
        UpdatePerfStatsVisibility();
    }

    private void UpdatePerfStatsVisibility()
    {
        if (PanelPerfStats != null)
        {
            PanelPerfStats.Visibility = (_settings?.ShowPerfStats ?? true) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    #endregion

    #region Nickname Management

    private void ShowNicknamePrompt(bool isInitialSetup)
    {
        TxtNicknameInput.Text = _settings.Nickname;
        TxtNicknameError.Visibility = Visibility.Collapsed;

        if (isInitialSetup)
        {
            TxtNicknameModalTitle.Text = "Добро пожаловать в FourteenPlayer!";
            TxtNicknameModalDesc.Text = "Придумайте никнейм для FourteenPlayer. Он сохранится в настройках и будет отображаться в шапке приложения.";
            BtnCloseNicknameModal.Visibility = Visibility.Collapsed;
            PnlInitialIconPrompt.Visibility = Visibility.Visible;
            PnlNicknameFooter.Visibility = Visibility.Collapsed;
        }
        else
        {
            TxtNicknameModalTitle.Text = "Смена никнейма";
            TxtNicknameModalDesc.Text = "Введите новый никнейм. Он будет отображаться в шапке приложения рядом с версией.";
            BtnCloseNicknameModal.Visibility = Visibility.Visible;
            PnlInitialIconPrompt.Visibility = Visibility.Collapsed;
            PnlNicknameFooter.Visibility = Visibility.Visible;
        }

        NicknameModalOverlay.Visibility = Visibility.Visible;
        TxtNicknameInput.Focus();
        TxtNicknameInput.SelectAll();
    }

    private void BtnInitialIconYes_Click(object sender, RoutedEventArgs e)
    {
        string nick = TxtNicknameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(nick))
        {
            TxtNicknameError.Text = "Пожалуйста, введите никнейм.";
            TxtNicknameError.Visibility = Visibility.Visible;
            return;
        }

        _settings.Nickname = nick;
        _settings.Save();

        TxtHeaderNickname.Text = $" - {nick}";
        TxtAboutNickname.Text = nick;
        NicknameModalOverlay.Visibility = Visibility.Collapsed;

        // "Да перекидывает тебя в настройки персонализация"
        BtnSettings_Click(this, new RoutedEventArgs());
        SwitchSettingsTab(1);
    }

    private void BtnInitialIconNo_Click(object sender, RoutedEventArgs e)
    {
        string nick = TxtNicknameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(nick))
        {
            TxtNicknameError.Text = "Пожалуйста, введите никнейм.";
            TxtNicknameError.Visibility = Visibility.Visible;
            return;
        }

        _settings.Nickname = nick;
        _settings.Save();

        TxtHeaderNickname.Text = $" - {nick}";
        TxtAboutNickname.Text = nick;
        NicknameModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void BtnChangeNickname_Click(object sender, RoutedEventArgs e)
    {
        ShowNicknamePrompt(isInitialSetup: false);
    }

    private void BtnSaveNickname_Click(object sender, RoutedEventArgs e)
    {
        string nick = TxtNicknameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(nick))
        {
            TxtNicknameError.Text = "Пожалуйста, введите никнейм.";
            TxtNicknameError.Visibility = Visibility.Visible;
            return;
        }

        _settings.Nickname = nick;
        _settings.Save();

        TxtHeaderNickname.Text = $" - {nick}";
        TxtAboutNickname.Text = nick;
        NicknameModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void BtnCancelNickname_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_settings.Nickname))
        {
            NicknameModalOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnCloseNicknameModal_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_settings.Nickname))
        {
            NicknameModalOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void NicknameBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_settings.Nickname))
        {
            NicknameModalOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void TxtNicknameInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (PnlInitialIconPrompt.Visibility == Visibility.Visible)
            {
                BtnInitialIconNo_Click(sender, e);
            }
            else
            {
                BtnSaveNickname_Click(sender, e);
            }
        }
        else if (e.Key == Key.Escape)
        {
            BtnCancelNickname_Click(sender, e);
        }
    }

    #endregion

    #region Playlists Management

    private List<TrackItem> GetCurrentPlaylistTracks()
    {
        if (!_settings.EnablePlaylists || _activePlaylist == null)
            return _allTracks.ToList();

        var paths = new HashSet<string>(_activePlaylist.TrackPaths, StringComparer.OrdinalIgnoreCase);
        return _allTracks.Where(t => paths.Contains(t.FilePath)).ToList();
    }

    private void RenderPlaylistTabs()
    {
        if (!_settings.EnablePlaylists)
        {
            PlaylistTabBar.Visibility = Visibility.Collapsed;
            BtnAddPlaylist.Visibility = Visibility.Collapsed;
            return;
        }

        PlaylistTabBar.Visibility = Visibility.Visible;
        BtnAddPlaylist.Visibility = Visibility.Visible;
        PanelPlaylistTabs.Children.Clear();

        // 1. "Добавленное" (all tracks) tab
        bool isAddedActive = _activePlaylist == null;
        var tabAdded = CreatePlaylistTabElement("Добавленное", isActive: isAddedActive, canClose: false);
        PanelPlaylistTabs.Children.Add(tabAdded);

        // 2. Open custom playlists
        foreach (var name in _settings.OpenPlaylistNames.ToList())
        {
            var pl = _settings.Playlists.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (pl != null)
            {
                bool isActive = _activePlaylist != null && _activePlaylist.Name.Equals(pl.Name, StringComparison.OrdinalIgnoreCase);
                var tab = CreatePlaylistTabElement(pl.Name, isActive: isActive, canClose: true);
                PanelPlaylistTabs.Children.Add(tab);
            }
        }
    }

    private UIElement CreatePlaylistTabElement(string name, bool isActive, bool canClose)
    {
        var res = System.Windows.Application.Current?.Resources;
        var activeBg = (res?["BgActive"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x1C, 0x24, 0x36));
        var inactiveBg = (res?["BgCardInner"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x14, 0x18, 0x24));
        var activeBorder = (res?["AccentColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
        var inactiveBorder = (res?["BorderColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x25, 0x2D, 0x3D));
        var activeText = (res?["AccentColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
        var inactiveText = (res?["TextSecondary"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x9C, 0xA3, 0xAF));
        var mutedText = (res?["TextMuted"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x6B, 0x72, 0x80));
        var menuBg = (res?["ModalBg"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x15, 0x19, 0x22));
        var menuBorder = (res?["BorderColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x25, 0x2D, 0x3D));
        var menuText = (res?["TextPrimary"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0xF3, 0xF4, 0xF6));

        var border = new Border
        {
            Background = isActive ? activeBg : inactiveBg,
            BorderBrush = isActive ? activeBorder : inactiveBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = WpfCursors.Hand,
            ToolTip = name == "Добавленное" ? "Все добавленные треки" : $"Плейлист: {name}"
        };

        var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var txtIcon = new TextBlock
        {
            Text = name == "Добавленное" ? "🎶 " : "🎵 ",
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        sp.Children.Add(txtIcon);

        var txtName = new TextBlock
        {
            Text = name,
            FontWeight = FontWeights.SemiBold,
            FontSize = 11,
            Foreground = isActive ? activeText : inactiveText,
            VerticalAlignment = VerticalAlignment.Center
        };
        sp.Children.Add(txtName);

        if (canClose)
        {
            var btnClose = new Border
            {
                Background = WpfBrushes.Transparent,
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(2),
                Cursor = WpfCursors.Hand,
                ToolTip = "Закрыть плейлист"
            };
            var txtClose = new TextBlock
            {
                Text = "✕",
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = mutedText
            };
            btnClose.MouseEnter += (s, e) => txtClose.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            btnClose.MouseLeave += (s, e) => txtClose.Foreground = mutedText;
            btnClose.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                ClosePlaylist(name);
            };
            btnClose.Child = txtClose;
            sp.Children.Add(btnClose);

            // Context menu for tab
            var contextMenu = new ContextMenu
            {
                Resources = this.Resources,
                Background = menuBg,
                BorderBrush = menuBorder,
                Foreground = menuText
            };
            var itemSettings = new MenuItem { Header = "⚙  Настройки плейлиста", Foreground = menuText };
            itemSettings.Click += (s, e) => OpenEditPlaylistModal(name);
            var itemClose = new MenuItem { Header = "✕  Закрыть вкладку", Foreground = menuText };
            itemClose.Click += (s, e) => ClosePlaylist(name);
            var itemDelete = new MenuItem { Header = "🗑  Удалить плейлист", Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44)) };
            itemDelete.Click += (s, e) => DeletePlaylist(name);
            contextMenu.Items.Add(itemSettings);
            contextMenu.Items.Add(itemClose);
            contextMenu.Items.Add(new Separator { Background = menuBorder });
            contextMenu.Items.Add(itemDelete);
            border.ContextMenu = contextMenu;
        }

        border.Child = sp;
        border.MouseLeftButtonDown += (s, e) =>
        {
            if (name == "Добавленное")
            {
                SwitchPlaylist(null);
            }
            else
            {
                var pl = _settings.Playlists.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                SwitchPlaylist(pl);
            }
        };

        return border;
    }

    private void SwitchPlaylist(PlaylistModel? playlist)
    {
        _activePlaylist = playlist;
        _settings.ActivePlaylistName = playlist?.Name ?? "Добавленное";
        _settings.Save();

        RenderPlaylistTabs();
        ApplyFilter();
    }

    private void ClosePlaylist(string name)
    {
        _settings.OpenPlaylistNames.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (_activePlaylist != null && _activePlaylist.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            _activePlaylist = null;
            _settings.ActivePlaylistName = "Добавленное";
        }
        _settings.Save();

        RenderPlaylistTabs();
        ApplyFilter();
    }

    private void DeletePlaylist(string name)
    {
        var result = System.Windows.MessageBox.Show(this, $"Удалить плейлист «{name}»? Сами треки останутся в плеере.", "Удаление плейлиста", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            _settings.Playlists.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            _settings.OpenPlaylistNames.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (_activePlaylist != null && _activePlaylist.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                _activePlaylist = null;
                _settings.ActivePlaylistName = "Добавленное";
            }
            _settings.Save();

            RenderPlaylistTabs();
            ApplyFilter();
        }
    }

    private void BtnAddPlaylist_Click(object sender, RoutedEventArgs e)
    {
        _editingPlaylist = null;
        TxtPlaylistModalTitle.Text = "Новый плейлист";
        BtnConfirmPlaylistModal.Content = "Создать плейлист";
        TxtNewPlaylistName.Text = "";
        TxtNewPlaylistError.Visibility = Visibility.Collapsed;

        _selectableTracks.Clear();
        foreach (var track in _allTracks)
        {
            _selectableTracks.Add(new SelectableTrackModel(track));
        }
        ListPlaylistTracksSelection.ItemsSource = _selectableTracks;

        CreatePlaylistModalOverlay.Visibility = Visibility.Visible;
        TxtNewPlaylistName.Focus();
    }

    private void OpenEditPlaylistModal(string name)
    {
        var pl = _settings.Playlists.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (pl == null) return;

        _editingPlaylist = pl;
        TxtPlaylistModalTitle.Text = "Настройки плейлиста";
        BtnConfirmPlaylistModal.Content = "Сохранить";
        TxtNewPlaylistName.Text = pl.Name;
        TxtNewPlaylistError.Visibility = Visibility.Collapsed;

        _selectableTracks.Clear();
        var paths = new HashSet<string>(pl.TrackPaths, StringComparer.OrdinalIgnoreCase);
        foreach (var track in _allTracks)
        {
            bool isChecked = paths.Contains(track.FilePath);
            _selectableTracks.Add(new SelectableTrackModel(track) { IsSelected = isChecked });
        }
        ListPlaylistTracksSelection.ItemsSource = _selectableTracks;

        CreatePlaylistModalOverlay.Visibility = Visibility.Visible;
        TxtNewPlaylistName.Focus();
    }

    private void BtnCloseCreatePlaylist_Click(object sender, RoutedEventArgs e)
    {
        CreatePlaylistModalOverlay.Visibility = Visibility.Collapsed;
        _editingPlaylist = null;
    }

    private void CreatePlaylistBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        CreatePlaylistModalOverlay.Visibility = Visibility.Collapsed;
        _editingPlaylist = null;
    }

    private void BtnPlaylistSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _selectableTracks) item.IsSelected = true;
    }

    private void BtnPlaylistUnselectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _selectableTracks) item.IsSelected = false;
    }

    private void BtnConfirmCreatePlaylist_Click(object sender, RoutedEventArgs e)
    {
        string name = TxtNewPlaylistName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            TxtNewPlaylistError.Text = "Пожалуйста, введите название плейлиста.";
            TxtNewPlaylistError.Visibility = Visibility.Visible;
            return;
        }

        if (name.Equals("Добавленное", StringComparison.OrdinalIgnoreCase))
        {
            TxtNewPlaylistError.Text = "Имя «Добавленное» зарезервировано.";
            TxtNewPlaylistError.Visibility = Visibility.Visible;
            return;
        }

        var chosenPaths = _selectableTracks.Where(s => s.IsSelected).Select(s => s.Track.FilePath).ToList();

        if (_editingPlaylist != null)
        {
            string oldName = _editingPlaylist.Name;
            if (!name.Equals(oldName, StringComparison.OrdinalIgnoreCase))
            {
                if (_settings.Playlists.Any(p => p != _editingPlaylist && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    TxtNewPlaylistError.Text = "Плейлист с таким названием уже существует.";
                    TxtNewPlaylistError.Visibility = Visibility.Visible;
                    return;
                }

                int idx = _settings.OpenPlaylistNames.FindIndex(n => n.Equals(oldName, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    _settings.OpenPlaylistNames[idx] = name;
                }

                if (_settings.ActivePlaylistName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                {
                    _settings.ActivePlaylistName = name;
                }

                _editingPlaylist.Name = name;
            }

            _editingPlaylist.TrackPaths = chosenPaths;
            _settings.Save();

            CreatePlaylistModalOverlay.Visibility = Visibility.Collapsed;
            _editingPlaylist = null;

            RenderPlaylistTabs();
            ApplyFilter();
            return;
        }

        if (_settings.Playlists.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            TxtNewPlaylistError.Text = "Плейлист с таким названием уже существует.";
            TxtNewPlaylistError.Visibility = Visibility.Visible;
            return;
        }

        var newPl = new PlaylistModel
        {
            Name = name,
            TrackPaths = chosenPaths
        };

        _settings.Playlists.Add(newPl);
        if (!_settings.OpenPlaylistNames.Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            _settings.OpenPlaylistNames.Add(name);
        }

        _activePlaylist = newPl;
        _settings.ActivePlaylistName = name;
        _settings.Save();

        CreatePlaylistModalOverlay.Visibility = Visibility.Collapsed;
        RenderPlaylistTabs();
        ApplyFilter();
    }

    private void BtnOpenSavedPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var res = System.Windows.Application.Current?.Resources;
        var menuBg = (res?["ModalBg"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x15, 0x19, 0x22));
        var menuBorder = (res?["BorderColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x25, 0x2D, 0x3D));
        var textPrimary = (res?["TextPrimary"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0xF3, 0xF4, 0xF6));
        var accentColor = (res?["AccentColor"] as Brush) ?? new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));

        var menu = new ContextMenu
        {
            Resources = this.Resources,
            Background = menuBg,
            BorderBrush = menuBorder,
            Foreground = textPrimary
        };

        var itemAll = new MenuItem
        {
            Header = $"🎶  Добавленное ({_allTracks.Count} треков)",
            FontWeight = _activePlaylist == null ? FontWeights.Bold : FontWeights.Normal,
            Foreground = _activePlaylist == null ? accentColor : textPrimary
        };
        itemAll.Click += (s, ev) => SwitchPlaylist(null);
        menu.Items.Add(itemAll);

        if (_settings.Playlists.Count > 0)
        {
            menu.Items.Add(new Separator { Background = menuBorder });

            foreach (var pl in _settings.Playlists)
            {
                bool isAct = _activePlaylist != null && _activePlaylist.Name.Equals(pl.Name, StringComparison.OrdinalIgnoreCase);
                var plItem = new MenuItem
                {
                    Header = $"🎵  {pl.Name} ({pl.TrackPaths.Count} треков)",
                    FontWeight = isAct ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = isAct ? accentColor : textPrimary
                };
                plItem.Click += (s, ev) =>
                {
                    if (!_settings.OpenPlaylistNames.Any(n => n.Equals(pl.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        _settings.OpenPlaylistNames.Add(pl.Name);
                    }
                    SwitchPlaylist(pl);
                };
                menu.Items.Add(plItem);
            }
        }

        menu.Items.Add(new Separator { Background = menuBorder });
        var itemNew = new MenuItem
        {
            Header = "+  Создать новый плейлист...",
            Foreground = accentColor
        };
        itemNew.Click += BtnAddPlaylist_Click;
        menu.Items.Add(itemNew);

        menu.PlacementTarget = BtnOpenSavedPlaylist;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    #endregion

    private void BtnVersionBadge_Click(object sender, RoutedEventArgs e)
    {
        SettingsOverlay.Visibility = Visibility.Collapsed;
        RenameModalOverlay.Visibility = Visibility.Collapsed;
        VersionHistoryOverlay.Visibility = Visibility.Visible;
    }

    private void BtnCloseVersionHistory_Click(object sender, RoutedEventArgs e)
    {
        VersionHistoryOverlay.Visibility = Visibility.Collapsed;
    }

    private void VersionHistoryBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        VersionHistoryOverlay.Visibility = Visibility.Collapsed;
    }

    #endregion

    #region Rename File on Disk Functionality

    private void BtnRenameTrack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.DataContext is TrackItem track)
        {
            OpenRenameDialog(track);
        }
    }

    private void ContextRename_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is TrackItem track)
        {
            OpenRenameDialog(track);
        }
    }

    private void OpenRenameDialog(TrackItem track)
    {
        if (string.IsNullOrEmpty(track.FilePath) || !File.Exists(track.FilePath))
        {
            Forms.MessageBox.Show("Файл не найден на диске: " + track.FilePath, "FourteenPlayer", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning);
            return;
        }

        _renamingTrack = track;
        string fileNameWithoutExt = Path.GetFileNameWithoutExtension(track.FilePath);
        string ext = Path.GetExtension(track.FilePath);

        TxtRenameInput.Text = fileNameWithoutExt;
        TxtRenameExtension.Text = ext;
        TxtRenameError.Text = "";

        SettingsOverlay.Visibility = Visibility.Collapsed;
        VersionHistoryOverlay.Visibility = Visibility.Collapsed;
        RenameModalOverlay.Visibility = Visibility.Visible;

        TxtRenameInput.Focus();
        TxtRenameInput.SelectAll();
    }

    private void BtnCloseRename_Click(object sender, RoutedEventArgs e)
    {
        RenameModalOverlay.Visibility = Visibility.Collapsed;
        _renamingTrack = null;
    }

    private void RenameBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        RenameModalOverlay.Visibility = Visibility.Collapsed;
        _renamingTrack = null;
    }

    private void TxtRenameInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            BtnSaveRename_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            BtnCloseRename_Click(sender, e);
            e.Handled = true;
        }
    }

    private void BtnSaveRename_Click(object sender, RoutedEventArgs e)
    {
        if (_renamingTrack == null)
        {
            RenameModalOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        string newName = TxtRenameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(newName))
        {
            TxtRenameError.Text = "Имя файла не может быть пустым.";
            return;
        }

        char[] invalidChars = Path.GetInvalidFileNameChars();
        if (newName.IndexOfAny(invalidChars) >= 0)
        {
            TxtRenameError.Text = "Имя содержит недопустимые символы: \\ / : * ? \" < > |";
            return;
        }

        string oldPath = _renamingTrack.FilePath;
        string ext = Path.GetExtension(oldPath);
        string dir = Path.GetDirectoryName(oldPath) ?? "";
        string newFileName = newName + ext;
        string newPath = Path.Combine(dir, newFileName);

        if (string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
        {
            _renamingTrack.Title = newName;
            RenameModalOverlay.Visibility = Visibility.Collapsed;
            _renamingTrack = null;
            return;
        }

        if (File.Exists(newPath))
        {
            TxtRenameError.Text = "Файл с таким именем уже существует в папке!";
            return;
        }

        try
        {
            int trackIndex = _allTracks.IndexOf(_renamingTrack);
            bool isCurrentTrack = (trackIndex == _currentTrackIndex);

            TimeSpan savedPosition = TimeSpan.Zero;
            bool wasPlaying = _isPlaying;

            if (isCurrentTrack)
            {
                savedPosition = _audio.Position;
                _audio.Stop();
            }

            File.Move(oldPath, newPath);

            _renamingTrack.FilePath = newPath;
            _renamingTrack.Title = newName;

            if (isCurrentTrack)
            {
                if (wasPlaying)
                {
                    _audio.OpenAndPlay(_renamingTrack);
                    _audio.Position = savedPosition;
                    _isPlaying = true;
                    TxtPlayPauseIcon.Text = "⏸";
                    _playbackTimer.Start();
                }
                else
                {
                    _audio.Open(_renamingTrack);
                    _audio.Position = savedPosition;
                }

                TxtNowPlayingTitle.Text = newName;
                UpdateTrayTooltip(newName);
            }

            SaveCurrentSettings();
            ApplyFilter();

            RenameModalOverlay.Visibility = Visibility.Collapsed;
            _renamingTrack = null;
        }
        catch (Exception ex)
        {
            TxtRenameError.Text = "Ошибка переименования: " + ex.Message;
        }
    }

    private void PlaylistListBox_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is not TrackItem)
        {
            e.Handled = true;
            return;
        }

        if (ContextRemoveFromPlaylist != null)
        {
            ContextRemoveFromPlaylist.Visibility = (_activePlaylist != null) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ContextPlay_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is TrackItem track)
        {
            int idx = _allTracks.IndexOf(track);
            if (idx >= 0) PlayTrack(idx);
        }
    }

    private void ContextAddToPlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is TrackItem track)
        {
            OpenAddToPlaylistModal(track);
        }
    }

    private void OpenAddToPlaylistModal(TrackItem track)
    {
        _trackToAddToPlaylist = track;
        TxtAddToPlaylistTrackInfo.Text = $"{track.Artist} - {track.Title}";

        _addToPlaylistEntries.Clear();
        if (_settings.Playlists.Count == 0)
        {
            PanelAddToPlaylistEmpty.Visibility = Visibility.Visible;
            ScrollAddToPlaylists.Visibility = Visibility.Collapsed;
        }
        else
        {
            PanelAddToPlaylistEmpty.Visibility = Visibility.Collapsed;
            ScrollAddToPlaylists.Visibility = Visibility.Visible;

            foreach (var pl in _settings.Playlists)
            {
                bool inPl = pl.TrackPaths.Any(p => p.Equals(track.FilePath, StringComparison.OrdinalIgnoreCase));
                _addToPlaylistEntries.Add(new AddToPlaylistEntry
                {
                    Playlist = pl,
                    IsInPlaylist = inPl
                });
            }
        }

        ListAddToPlaylists.ItemsSource = _addToPlaylistEntries;
        AddToPlaylistModalOverlay.Visibility = Visibility.Visible;
    }

    private void BtnAddTrackToSinglePlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is AddToPlaylistEntry entry && _trackToAddToPlaylist != null)
        {
            if (!entry.Playlist.TrackPaths.Any(p => p.Equals(_trackToAddToPlaylist.FilePath, StringComparison.OrdinalIgnoreCase)))
            {
                entry.Playlist.TrackPaths.Add(_trackToAddToPlaylist.FilePath);
                _settings.Save();
                entry.IsInPlaylist = true;

                if (_activePlaylist != null && string.Equals(_activePlaylist.Name, entry.Playlist.Name, StringComparison.OrdinalIgnoreCase))
                {
                    ApplyFilter();
                    UpdateTrackCountLabel();
                }
            }
        }
    }

    private void BtnNewPlaylistFromAddModal_Click(object sender, RoutedEventArgs e)
    {
        AddToPlaylistModalOverlay.Visibility = Visibility.Collapsed;
        BtnAddPlaylist_Click(sender, e);
    }

    private void BtnCloseAddToPlaylist_Click(object sender, RoutedEventArgs e)
    {
        AddToPlaylistModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void AddToPlaylistBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        AddToPlaylistModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void ContextOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is TrackItem track && File.Exists(track.FilePath))
        {
            try
            {
                Process.Start("explorer.exe", $"/select,\"{track.FilePath}\"");
            }
            catch { }
        }
    }

    private void ContextRemoveFromPlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (_activePlaylist != null && PlaylistListBox.SelectedItem is TrackItem track)
        {
            _activePlaylist.TrackPaths.RemoveAll(p => p.Equals(track.FilePath, StringComparison.OrdinalIgnoreCase));
            _settings.Save();
            ApplyFilter();
            UpdateTrackCountLabel();
        }
    }

    private void ContextRemove_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is TrackItem track)
        {
            RemoveTrack(track);
        }
    }

    #endregion

    #region System Tray Integration

    private void InitSystemTray()
    {
        try
        {
            Drawing.Icon? appTrayIcon = null;
            try
            {
                string iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "app_icon.ico");
                if (System.IO.File.Exists(iconPath))
                {
                    appTrayIcon = new Drawing.Icon(iconPath);
                }
                else
                {
                    var exePath = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exePath) && System.IO.File.Exists(exePath))
                    {
                        appTrayIcon = Drawing.Icon.ExtractAssociatedIcon(exePath);
                    }
                }
            }
            catch { }

            _notifyIcon = new Forms.NotifyIcon
            {
                Icon = appTrayIcon ?? DrawingIcon.Application,
                Text = "FourteenPlayer (SMTC)",
                Visible = true
            };

            var contextMenu = new Forms.ContextMenuStrip();
            contextMenu.Items.Add("🗔 Открыть Player", null, (s, e) => ShowAndRestoreWindow());
            contextMenu.Items.Add("🔔 Проверить оверлей Windows", null, (s, e) => _audio.TriggerWindowsOverlay());
            contextMenu.Items.Add(new Forms.ToolStripSeparator());
            contextMenu.Items.Add("❌ Выход", null, (s, e) => {
                _isExplicitExit = true;
                _discordRpc?.Dispose();
        _audio.Dispose();
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                    _notifyIcon = null;
                }
                Close();
                System.Windows.Application.Current.Shutdown();
            });

            _notifyIcon.ContextMenuStrip = contextMenu;
            _notifyIcon.DoubleClick += (s, e) => ShowAndRestoreWindow();
            _notifyIcon.Click += (s, e) => {
                if (e is Forms.MouseEventArgs me && me.Button == Forms.MouseButtons.Left)
                {
                    ShowAndRestoreWindow();
                }
            };
        }
        catch { }
    }

    private void ShowAndRestoreWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void UpdateTrayTooltip(string trackName)
    {
        if (_notifyIcon != null)
        {
            string text = $"FourteenPlayer: {trackName}";
            if (text.Length >= 64) text = text.Substring(0, 60) + "...";
            _notifyIcon.Text = text;
        }
    }

    #endregion

    #region Realtime CPU & Memory Monitor

    private void PerfTimer_Tick(object? sender, EventArgs e)
    {
        UpdatePerformanceStats();
    }

    private void UpdatePerformanceStats()
    {
        if (!(_settings?.ShowPerfStats ?? true)) return;
        try
        {
            using var proc = Process.GetCurrentProcess();
            var curCpuTime = proc.TotalProcessorTime;
            var elapsedMs = _cpuStopwatch.ElapsedMilliseconds;

            long memoryMB = proc.WorkingSet64 / (1024 * 1024);

            if (_lastCpuTime == TimeSpan.Zero)
            {
                _lastCpuTime = curCpuTime;
                _cpuStopwatch.Restart();
                TxtPerfStats.Text = $"⚡ ОЗУ: ~{memoryMB} МБ | ЦП: 0.0%";
                return;
            }

            if (elapsedMs < 500)
            {
                TxtPerfStats.Text = $"⚡ ОЗУ: ~{memoryMB} МБ | ЦП: {_smoothedCpu.ToString("0.0", CultureInfo.InvariantCulture)}%";
                return;
            }

            var cpuUsedMs = Math.Max(0.0, (curCpuTime - _lastCpuTime).TotalMilliseconds);
            _lastCpuTime = curCpuTime;
            _cpuStopwatch.Restart();

            var totalMsPassed = elapsedMs * Environment.ProcessorCount;
            double rawCpuPercent = totalMsPassed > 0 ? (cpuUsedMs / totalMsPassed) * 100.0 : 0.0;
            rawCpuPercent = Math.Clamp(rawCpuPercent, 0.0, 100.0);

            _smoothedCpu = _smoothedCpu == 0.0 ? rawCpuPercent : (_smoothedCpu * 0.3 + rawCpuPercent * 0.7);
            if (_smoothedCpu < 0.05) _smoothedCpu = 0.0;

            TxtPerfStats.Text = $"⚡ ОЗУ: ~{memoryMB} МБ | ЦП: {_smoothedCpu.ToString("0.0", CultureInfo.InvariantCulture)}%";
        }
        catch { }
    }

    #endregion

    #region Player Events

    private void Player_MediaOpened(TimeSpan duration)
    {
        ApplyVolume();

        // Fix bogus duration from MediaPlayer (e.g. 10675199 days on fragmented m4a) or <= 0
        if (duration <= TimeSpan.Zero || duration.TotalHours >= 24)
        {
            if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
            {
                var curTrack = _allTracks[_currentTrackIndex];
                if (curTrack.Duration > TimeSpan.Zero && curTrack.Duration.TotalHours < 24)
                {
                    duration = curTrack.Duration;
                }
                else
                {
                    duration = MetadataHelper.GetAudioDuration(curTrack.FilePath);
                }
            }
        }

        if (duration > TimeSpan.Zero && duration.TotalHours < 24)
        {
            SeekSlider.Maximum = Math.Max(1.0, duration.TotalSeconds);
            TxtTotalTime.Text = FormatTime(duration);

            if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
            {
                _allTracks[_currentTrackIndex].Duration = duration;
            }
        }

        if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
        {
            var cur = _allTracks[_currentTrackIndex];
            _audio.UpdateOverlay(cur, _isPlaying);
        }

        if (_isPlaying)
        {
            _audio.Play();
            _playbackTimer.Start();
            if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
            {
                var cur = _allTracks[_currentTrackIndex];
                _discordRpc?.UpdatePlaying(cur.Title, cur.Artist, _audio.Position, duration);
            }
        }
    }

    private void Player_MediaEnded()
    {
        if (_repeatMode == 3)
        {
            if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
            {
                PlayTrack(_currentTrackIndex, fromQueue: true);
            }
            return;
        }

        PlayNextTrack();
    }

    private void Player_MediaFailed(string errorMessage)
    {
        TxtNowPlayingArtist.Text = "Ошибка загрузки: " + errorMessage;
        _isPlaying = false;
        TxtPlayPauseIcon.Text = "▶";
        _playbackTimer.Stop();
        _audio.UpdateStatus(false);
        _discordRpc?.UpdateIdle();
    }

    private void PlaybackTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isDraggingSeek && _isPlaying)
        {
            var pos = _audio.Position;
            if (SeekSlider.Maximum > 0 && pos.TotalSeconds >= SeekSlider.Maximum)
            {
                SeekSlider.Value = SeekSlider.Maximum;
                TxtCurrentTime.Text = FormatTime(TimeSpan.FromSeconds(SeekSlider.Maximum));
                Player_MediaEnded();
                return;
            }

            SeekSlider.Value = Math.Min(SeekSlider.Maximum, pos.TotalSeconds);
            TxtCurrentTime.Text = FormatTime(pos);
        }
    }

    #endregion

    #region Playback Control Logic

    private void BuildPlaybackQueue(int startTrackIndex)
    {
        var pool = GetCurrentPlaylistTracks().Select(t => _allTracks.IndexOf(t)).Where(i => i >= 0).ToList();
        if (pool.Count == 0) pool = Enumerable.Range(0, _allTracks.Count).ToList();
        if (pool.Count == 0)
        {
            _playbackQueue.Clear();
            _queueIndex = -1;
            return;
        }

        _playbackQueue.Clear();
        if (_isShuffle)
        {
            // Requirement 2: Unified single queue without duplicates
            int first = pool.Contains(startTrackIndex) ? startTrackIndex : pool[0];
            _playbackQueue.Add(first);

            var remaining = pool.Where(i => i != first).ToList();
            for (int i = remaining.Count - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                (remaining[i], remaining[j]) = (remaining[j], remaining[i]);
            }
            _playbackQueue.AddRange(remaining);
            _queueIndex = 0;
        }
        else
        {
            _playbackQueue.AddRange(pool);
            _queueIndex = _playbackQueue.IndexOf(startTrackIndex);
            if (_queueIndex < 0) _queueIndex = 0;
        }

        if (QueueModalOverlay != null && QueueModalOverlay.Visibility == Visibility.Visible)
        {
            RefreshQueueUI();
        }
    }

    private void PlayTrack(int index, bool fromQueue = false)
    {
        if (index < 0 || index >= _allTracks.Count) return;

        if (!fromQueue)
        {
            BuildPlaybackQueue(index);
        }

        if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
        {
            _allTracks[_currentTrackIndex].IsPlaying = false;
        }

        _currentTrackIndex = index;
        var track = _allTracks[_currentTrackIndex];
        track.IsPlaying = true;

        TxtNowPlayingTitle.Text = track.Title;
        TxtNowPlayingArtist.Text = track.DisplaySubtitle;

        UpdateTrayTooltip(track.Title);

        _playbackTimer.Stop();
        SeekSlider.Value = 0;
        TxtCurrentTime.Text = "0:00";

        if (track.Duration > TimeSpan.Zero)
        {
            SeekSlider.Maximum = Math.Max(1.0, track.Duration.TotalSeconds);
            TxtTotalTime.Text = track.DurationString;
        }
        else
        {
            SeekSlider.Maximum = 100;
            TxtTotalTime.Text = "--:--";
        }

        try
        {
            ApplyVolume();
            _audio.OpenAndPlay(track);
            _isPlaying = true;
            TxtPlayPauseIcon.Text = "⏸";
            _playbackTimer.Start();
            _discordRpc?.UpdatePlaying(track.Title, track.Artist, TimeSpan.Zero, track.Duration);
        }
        catch (Exception ex)
        {
            TxtNowPlayingArtist.Text = "Не удалось открыть: " + ex.Message;
        }

        if (QueueModalOverlay != null && QueueModalOverlay.Visibility == Visibility.Visible)
        {
            RefreshQueueUI();
        }
    }

    private void SelectTrack(int index)
    {
        if (index < 0 || index >= _allTracks.Count) return;
        _currentTrackIndex = index;
        var track = _allTracks[_currentTrackIndex];
        TxtNowPlayingTitle.Text = track.Title;
        TxtNowPlayingArtist.Text = track.DisplaySubtitle;

        if (track.Duration > TimeSpan.Zero)
        {
            SeekSlider.Maximum = Math.Max(1.0, track.Duration.TotalSeconds);
            TxtTotalTime.Text = track.DurationString;
        }

        try
        {
            ApplyVolume();
            _audio.Open(track);
        }
        catch { }
    }

    private void TogglePlayPause()
    {
        if (_allTracks.Count == 0) return;

        if (_isPlaying)
        {
            _audio.Pause();
            _isPlaying = false;
            TxtPlayPauseIcon.Text = "▶";
            _playbackTimer.Stop();

            _discordRpc?.UpdatePaused();
        }
        else
        {
            if (_currentTrackIndex < 0)
            {
                PlayTrack(0);
            }
            else
            {
                _audio.Play();
                _isPlaying = true;
                TxtPlayPauseIcon.Text = "⏸";
                _playbackTimer.Start();

                var cur = _allTracks[_currentTrackIndex];
                _discordRpc?.UpdatePlaying(cur.Title, cur.Artist, _audio.Position, cur.Duration);
            }
        }
    }

    private void StopPlayback()
    {
        _audio.Stop();
        _isPlaying = false;
        TxtPlayPauseIcon.Text = "▶";
        SeekSlider.Value = 0;
        TxtCurrentTime.Text = "0:00";
        _playbackTimer.Stop();
        _discordRpc?.UpdateIdle();

        if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
        {
            _allTracks[_currentTrackIndex].IsPlaying = false;
        }
    }

    private void PlayNextTrack()
    {
        if (_allTracks.Count == 0) return;

        if (_repeatMode == 3 && _currentTrackIndex >= 0)
        {
            PlayTrack(_currentTrackIndex, fromQueue: true);
            return;
        }

        if (_repeatMode == 2 && _currentTrackIndex >= 0)
        {
            string currentAlbum = _allTracks[_currentTrackIndex].Album;
            var albumIndices = GetCurrentPlaylistTracks()
                .Select(t => _allTracks.IndexOf(t))
                .Where(idx => idx >= 0 && string.Equals(_allTracks[idx].Album, currentAlbum, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (albumIndices.Count > 1)
            {
                int posInAlbum = albumIndices.IndexOf(_currentTrackIndex);
                int nextIndex = albumIndices[(posInAlbum + 1) % albumIndices.Count];
                PlayTrack(nextIndex, fromQueue: false);
                return;
            }
        }

        if (_playbackQueue.Count == 0 || _queueIndex < 0 || _queueIndex >= _playbackQueue.Count)
        {
            BuildPlaybackQueue(_currentTrackIndex >= 0 ? _currentTrackIndex : 0);
        }

        if (_queueIndex + 1 < _playbackQueue.Count)
        {
            _queueIndex++;
            PlayTrack(_playbackQueue[_queueIndex], fromQueue: true);
        }
        else
        {
            // End of queue reached!
            if (_repeatMode == 1) // Режим повтора: Весь список треков
            {
                // Requirement 2: Do not repeat tracks; restart the EXACT same queue from the beginning!
                _queueIndex = 0;
                PlayTrack(_playbackQueue[0], fromQueue: true);
            }
            else
            {
                StopPlayback();
            }
        }
    }

    private void PlayPreviousTrack()
    {
        if (_allTracks.Count == 0) return;

        if (_audio.Position.TotalSeconds > 3)
        {
            _audio.Position = TimeSpan.Zero;
            SeekSlider.Value = 0;
            TxtCurrentTime.Text = "0:00";
            if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
            {
                var cur = _allTracks[_currentTrackIndex];
                _discordRpc?.UpdatePlaying(cur.Title, cur.Artist, TimeSpan.Zero, cur.Duration);
            }
            return;
        }

        if (_playbackQueue.Count == 0 || _queueIndex < 0)
        {
            BuildPlaybackQueue(_currentTrackIndex >= 0 ? _currentTrackIndex : 0);
        }

        if (_queueIndex > 0)
        {
            _queueIndex--;
            PlayTrack(_playbackQueue[_queueIndex], fromQueue: true);
        }
        else if (_repeatMode == 1 && _playbackQueue.Count > 0)
        {
            _queueIndex = _playbackQueue.Count - 1;
            PlayTrack(_playbackQueue[_queueIndex], fromQueue: true);
        }
    }

    private void RefreshQueueUI()
    {
        if (QueueModalOverlay == null || QueueModalOverlay.Visibility != Visibility.Visible) return;

        TxtQueueModeBadge.Text = _isShuffle ? "[Случайный порядок]" : "[По порядку]";

        if (_currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
        {
            var cur = _allTracks[_currentTrackIndex];
            TxtQueueNowPlayingTitle.Text = cur.Title;
            TxtQueueNowPlayingArtist.Text = cur.DisplaySubtitle;
            TxtQueueNowPlayingDuration.Text = cur.DurationString;
        }
        else
        {
            TxtQueueNowPlayingTitle.Text = "Ничего не воспроизводится";
            TxtQueueNowPlayingArtist.Text = "—";
            TxtQueueNowPlayingDuration.Text = "0:00";
        }

        _queueDisplayItems.Clear();

        if (_playbackQueue.Count > 0)
        {
            int displayNum = 1;

            // 1. Upcoming tracks in current queue pass
            for (int i = _queueIndex + 1; i < _playbackQueue.Count; i++)
            {
                int trackIdx = _playbackQueue[i];
                if (trackIdx >= 0 && trackIdx < _allTracks.Count)
                {
                    var tr = _allTracks[trackIdx];
                    _queueDisplayItems.Add(new QueueTrackItem
                    {
                        DisplayNumber = displayNum++,
                        Title = tr.Title,
                        Subtitle = tr.DisplaySubtitle,
                        Duration = tr.DurationString,
                        TrackIndex = trackIdx,
                        QueuePosition = i
                    });
                }
            }

            // 2. If Repeat All is enabled, show the restarted loop sequence
            if (_repeatMode == 1)
            {
                int loopEnd = Math.Min(_queueIndex, _playbackQueue.Count - 1);
                for (int i = 0; i <= loopEnd; i++)
                {
                    int trackIdx = _playbackQueue[i];
                    if (trackIdx >= 0 && trackIdx < _allTracks.Count && trackIdx != _currentTrackIndex)
                    {
                        var tr = _allTracks[trackIdx];
                        _queueDisplayItems.Add(new QueueTrackItem
                        {
                            DisplayNumber = displayNum++,
                            Title = tr.Title,
                            Subtitle = $"{tr.DisplaySubtitle} • 🔁 Повтор",
                            Duration = tr.DurationString,
                            TrackIndex = trackIdx,
                            QueuePosition = i
                        });
                    }
                }
            }
        }

        if (_queueDisplayItems.Count == 0)
        {
            TxtQueueEmpty.Visibility = Visibility.Visible;
            QueueListBox.Visibility = Visibility.Collapsed;
            TxtQueueStats.Text = "0 треков";
        }
        else
        {
            TxtQueueEmpty.Visibility = Visibility.Collapsed;
            QueueListBox.Visibility = Visibility.Visible;
            TxtQueueStats.Text = $"{_queueDisplayItems.Count} трек(ов)";
        }
    }

    private void BtnQueue_Click(object sender, RoutedEventArgs e)
    {
        if (QueueModalOverlay.Visibility == Visibility.Visible)
        {
            BtnCloseQueue_Click(sender, e);
        }
        else
        {
            QueueModalOverlay.Visibility = Visibility.Visible;
            BtnQueue.Tag = "Active";
            RefreshQueueUI();
        }
    }

    private void BtnCloseQueue_Click(object sender, RoutedEventArgs e)
    {
        QueueModalOverlay.Visibility = Visibility.Collapsed;
        BtnQueue.Tag = "Normal";
    }

    private void QueueBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        BtnCloseQueue_Click(sender, e);
    }

    private void QueueListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (QueueListBox.SelectedItem is QueueTrackItem item)
        {
            _queueIndex = item.QueuePosition;
            PlayTrack(item.TrackIndex, fromQueue: true);
        }
    }

    #region SoundCloud Downloader

    private void BtnSoundCloud_Click(object sender, RoutedEventArgs e)
    {
        SoundCloudModalOverlay.Visibility = Visibility.Visible;
        try
        {
            if (System.Windows.Clipboard.ContainsText())
            {
                string clip = System.Windows.Clipboard.GetText().Trim();
                if (clip.Contains("soundcloud.com", StringComparison.OrdinalIgnoreCase))
                {
                    TxtSoundCloudUrl.Text = clip;
                }
            }
        }
        catch { }

        TxtSoundCloudPlaceholder.Visibility = string.IsNullOrWhiteSpace(TxtSoundCloudUrl.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        TxtSoundCloudUrl.Focus();
        TxtSoundCloudUrl.SelectAll();
    }

    private void BtnCloseSoundCloud_Click(object sender, RoutedEventArgs e)
    {
        SoundCloudModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void SoundCloudBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        BtnCloseSoundCloud_Click(sender, e);
    }

    private void BtnPasteSoundCloud_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (System.Windows.Clipboard.ContainsText())
            {
                TxtSoundCloudUrl.Text = System.Windows.Clipboard.GetText().Trim();
            }
        }
        catch { }
    }

    private void TxtSoundCloudUrl_TextChanged(object sender, TextChangedEventArgs e)
    {
        TxtSoundCloudPlaceholder.Visibility = string.IsNullOrWhiteSpace(TxtSoundCloudUrl.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void TxtSoundCloudUrl_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            BtnDownloadSoundCloud_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private CancellationTokenSource? _soundCloudCts;

    private async void BtnDownloadSoundCloud_Click(object sender, RoutedEventArgs e)
    {
        string url = TxtSoundCloudUrl.Text.Trim();
        if (string.IsNullOrWhiteSpace(url) || !url.Contains("soundcloud.com", StringComparison.OrdinalIgnoreCase))
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Пожалуйста, введите корректную ссылку на трек или плейлист SoundCloud.";
            return;
        }

        BtnDownloadSoundCloud.IsEnabled = false;
        TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextSecondary");
        TxtSoundCloudStatus.Text = "Подключение к SoundCloud...";
        PbSoundCloud.Value = 0;

        _soundCloudCts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<DownloadProgressInfo>(info =>
            {
                Dispatcher.Invoke(() =>
                {
                    TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextSecondary");
                    TxtSoundCloudStatus.Text = info.Message;
                    PbSoundCloud.Value = info.ProgressPercentage;
                });
            });

            var downloadedFiles = await Task.Run(async () =>
            {
                return await SoundCloudDownloader.DownloadAsync(url, progress, _soundCloudCts.Token);
            });

            if (downloadedFiles.Count > 0)
            {
                // Add downloaded tracks to "Добавленное" (main library pool)
                AddFilesToPlaylist(downloadedFiles, autoPlay: false);
                SaveCurrentSettings();

                TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                TxtSoundCloudStatus.Text = downloadedFiles.Count == 1
                    ? $"✓ Скачано в Downloads: {Path.GetFileName(downloadedFiles[0])} и добавлено в «Добавленное»!"
                    : $"✓ Скачано {downloadedFiles.Count} трек(ов) в Downloads и добавлено в «Добавленное»!";
                PbSoundCloud.Value = 100;
                TxtSoundCloudUrl.Text = "";
            }
            else
            {
                TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
                TxtSoundCloudStatus.Text = "Не удалось загрузить трек(и).";
            }
        }
        catch (OperationCanceledException)
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Загрузка отменена.";
        }
        catch (Exception ex)
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Ошибка загрузки: " + ex.Message;
        }
        finally
        {
            BtnDownloadSoundCloud.IsEnabled = true;
            _soundCloudCts = null;
        }
    }

    #endregion

    #endregion

    #region Playlist & File Handling

    public void AddFilesToPlaylist(IEnumerable<string> filePaths, bool autoPlay = true)
    {
        bool wasEmpty = _allTracks.Count == 0;
        bool addedAny = false;

        foreach (var path in filePaths)
        {
            if (!MetadataHelper.IsSupportedAudioFile(path)) continue;
            if (_allTracks.Any(t => t.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;

            var (title, artist, album) = MetadataHelper.ReadBasicTags(path);
            var dur = MetadataHelper.GetAudioDuration(path);
            var item = new TrackItem
            {
                TrackNumber = _allTracks.Count + 1,
                FilePath = path,
                Title = title,
                Artist = artist,
                Album = album,
                Duration = dur
            };
            _allTracks.Add(item);
            addedAny = true;

            if (_activePlaylist != null && !_activePlaylist.TrackPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                _activePlaylist.TrackPaths.Add(path);
            }
        }

        if (addedAny)
        {
            ApplyFilter();
            UpdateTrackCountLabel();
            SaveCurrentSettings();
        }

        if (wasEmpty && autoPlay && _allTracks.Count > 0)
        {
            PlayTrack(0);
        }
        else if (_currentTrackIndex >= 0)
        {
            BuildPlaybackQueue(_currentTrackIndex);
            RefreshQueueUI();
        }
    }

    private void ApplyFilter()
    {
        string query = TxtSearch.Text.Trim();
        _displayTracks.Clear();

        var currentTracks = GetCurrentPlaylistTracks();
        var matches = string.IsNullOrEmpty(query)
            ? currentTracks
            : currentTracks.Where(t => t.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
                                 || t.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)
                                 || t.Album.Contains(query, StringComparison.OrdinalIgnoreCase));

        foreach (var track in matches)
        {
            _displayTracks.Add(track);
        }

        EmptyStatePanel.Visibility = currentTracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateTrackCountLabel();
    }

    private void UpdateTrackCountLabel()
    {
        var currentTracks = GetCurrentPlaylistTracks();
        TxtTrackCount.Text = $"{currentTracks.Count} треков";
    }

    private void ReorderTrackNumbers()
    {
        for (int i = 0; i < _allTracks.Count; i++)
        {
            _allTracks[i].TrackNumber = i + 1;
        }
    }

    private void RemoveTrack(TrackItem track)
    {
        int index = _allTracks.IndexOf(track);
        if (index == _currentTrackIndex)
        {
            StopPlayback();
        }

        _allTracks.Remove(track);
        if (_activePlaylist != null)
        {
            _activePlaylist.TrackPaths.RemoveAll(p => p.Equals(track.FilePath, StringComparison.OrdinalIgnoreCase));
        }

        ReorderTrackNumbers();
        ApplyFilter();
        UpdateTrackCountLabel();
        SaveCurrentSettings();

        if (_allTracks.Count > 0 && _currentTrackIndex >= 0)
        {
            if (_currentTrackIndex >= _allTracks.Count) _currentTrackIndex = _allTracks.Count - 1;
            BuildPlaybackQueue(_currentTrackIndex);
        }
        else if (_allTracks.Count == 0)
        {
            _playbackQueue.Clear();
            _queueIndex = -1;
        }
        RefreshQueueUI();
    }

    #endregion

    #region Realistic Button Active State Stylers

    private void UpdateShuffleButtonUI()
    {
        BtnShuffle.Tag = _isShuffle ? "Active" : "Normal";
        TxtShuffleIcon.Foreground = _isShuffle
            ? new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81))
            : new SolidColorBrush(MediaColor.FromRgb(0x9C, 0xA3, 0xAF));

        BtnShuffle.ToolTip = _isShuffle ? "Случайный порядок: ВКЛЮЧЕН" : "Случайный порядок: ВЫКЛЮЧЕН";
    }

    private void UpdateRepeatButtonUI()
    {
        switch (_repeatMode)
        {
            case 0:
                BtnRepeat.Tag = "Normal";
                TxtRepeatIcon.Text = "➡";
                TxtRepeatIcon.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x9C, 0xA3, 0xAF));
                BtnRepeat.ToolTip = "Режим повтора: Без повтора (по порядку)";
                break;
            case 1:
                BtnRepeat.Tag = "Active";
                TxtRepeatIcon.Text = "🔁";
                TxtRepeatIcon.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                BtnRepeat.ToolTip = "Режим повтора: Весь список треков";
                break;
            case 2:
                BtnRepeat.Tag = "Active";
                TxtRepeatIcon.Text = "💿";
                TxtRepeatIcon.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                BtnRepeat.ToolTip = "Режим повтора: Текущий альбом / папка";
                break;
            case 3:
                BtnRepeat.Tag = "Active";
                TxtRepeatIcon.Text = "🔂";
                TxtRepeatIcon.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                BtnRepeat.ToolTip = "Режим повтора: Один трек (зациклен)";
                break;
        }
    }

    #endregion

    #region UI Event Handlers

    private void BtnTestOverlay_Click(object sender, RoutedEventArgs e)
    {
        _audio.TriggerWindowsOverlay();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            DragMove();
        }
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BtnPlayPause_Click(object sender, RoutedEventArgs e) => TogglePlayPause();
    private void BtnStop_Click(object sender, RoutedEventArgs e) => StopPlayback();
    private void BtnNext_Click(object sender, RoutedEventArgs e) => PlayNextTrack();
    private void BtnPrev_Click(object sender, RoutedEventArgs e) => PlayPreviousTrack();

    private void BtnShuffle_Click(object sender, RoutedEventArgs e)
    {
        _isShuffle = !_isShuffle;
        UpdateShuffleButtonUI();
        if (_allTracks.Count > 0)
        {
            BuildPlaybackQueue(_currentTrackIndex >= 0 ? _currentTrackIndex : 0);
            RefreshQueueUI();
        }
    }

    private void BtnRepeat_Click(object sender, RoutedEventArgs e)
    {
        _repeatMode = (_repeatMode + 1) % 4;
        UpdateRepeatButtonUI();
        RefreshQueueUI();
    }

    private void ApplyVolume()
    {
        if (VolumeSlider != null)
        {
            _audio.Volume = _isMuted ? 0.0 : VolumeSlider.Value;
            _audio.IsMuted = _isMuted;
        }
    }

    private void BtnMute_Click(object sender, RoutedEventArgs e)
    {
        if (_isMuted)
        {
            _isMuted = false;
            VolumeSlider.Value = _previousVolume > 0.05 ? _previousVolume : 0.7;
            ApplyVolume();
            TxtVolumeIcon.Text = VolumeSlider.Value < 0.5 ? "🔉" : "🔊";
        }
        else
        {
            _isMuted = true;
            _previousVolume = VolumeSlider.Value > 0.05 ? VolumeSlider.Value : 0.7;
            VolumeSlider.Value = 0;
            ApplyVolume();
            TxtVolumeIcon.Text = "🔇";
        }
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int percent = (int)Math.Round(e.NewValue * 100);

        if (_audio != null)
        {
            if (percent == 0)
            {
                _isMuted = true;
                _audio.Volume = 0;
                _audio.IsMuted = true;
                if (TxtVolumeIcon != null) TxtVolumeIcon.Text = "🔇";
            }
            else
            {
                _isMuted = false;
                _audio.Volume = e.NewValue;
                _audio.IsMuted = false;
                if (TxtVolumeIcon != null) TxtVolumeIcon.Text = percent < 50 ? "🔉" : "🔊";
                _previousVolume = e.NewValue;
            }
        }

        if (TxtVolumePercent != null)
            TxtVolumePercent.Text = $"{percent}%";
    }

    private void VolumeControl_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        double step = e.Delta > 0 ? 0.05 : -0.05;
        VolumeSlider.Value = Math.Clamp(VolumeSlider.Value + step, 0.0, 1.0);
        _audio?.TriggerWindowsOverlay();
        e.Handled = true;
    }

    private void SeekSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSeek = true;
    }

    private void SeekSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSeek = false;
        if (_audio != null)
        {
            _audio.Position = TimeSpan.FromSeconds(SeekSlider.Value);
            if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
            {
                var cur = _allTracks[_currentTrackIndex];
                _discordRpc?.UpdatePlaying(cur.Title, cur.Artist, _audio.Position, cur.Duration);
            }
        }
    }

    private void SeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isDraggingSeek && TxtCurrentTime != null)
        {
            TxtCurrentTime.Text = FormatTime(TimeSpan.FromSeconds(e.NewValue));
        }
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtSearchPlaceholder != null)
            TxtSearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void BtnAddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Forms.OpenFileDialog
        {
            Title = "Выберите песни для воспроизведения",
            Filter = "Аудиофайлы (*.mp3;*.wav;*.flac;*.m4a;*.aac;*.wma;*.ogg)|*.mp3;*.wav;*.flac;*.m4a;*.aac;*.wma;*.ogg|Все файлы (*.*)|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog() == Forms.DialogResult.OK)
        {
            AddFilesToPlaylist(dialog.FileNames);
        }
    }

    private void BtnAddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Выберите папку с музыкой или альбом"
        };

        if (dialog.ShowDialog() == Forms.DialogResult.OK && Directory.Exists(dialog.SelectedPath))
        {
            try
            {
                var files = Directory.GetFiles(dialog.SelectedPath, "*.*", SearchOption.AllDirectories)
                    .Where(MetadataHelper.IsSupportedAudioFile);
                AddFilesToPlaylist(files);
            }
            catch (Exception ex)
            {
                Forms.MessageBox.Show("Ошибка при чтении папки: " + ex.Message);
            }
        }
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        if (_allTracks.Count == 0) return;
        ConfirmClearModalOverlay.Visibility = Visibility.Visible;
    }

    private void BtnConfirmClear_Click(object sender, RoutedEventArgs e)
    {
        ConfirmClearModalOverlay.Visibility = Visibility.Collapsed;
        ExecuteClearAllTracks();
    }

    private void BtnCancelClear_Click(object sender, RoutedEventArgs e)
    {
        ConfirmClearModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void ConfirmClearBackdrop_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        ConfirmClearModalOverlay.Visibility = Visibility.Collapsed;
    }

    private void ExecuteClearAllTracks()
    {
        StopPlayback();
        _allTracks.Clear();
        _displayTracks.Clear();
        _currentTrackIndex = -1;
        TxtNowPlayingTitle.Text = "Плейлист пуст";
        TxtNowPlayingArtist.Text = "Добавьте песни или альбомы для воспроизведения";
        EmptyStatePanel.Visibility = Visibility.Visible;
        UpdateTrackCountLabel();
        _audio.UpdateOverlay(null, false);
        _discordRpc?.UpdateIdle();
        SaveCurrentSettings();
    }

    private void BtnRemoveTrack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.DataContext is TrackItem track)
        {
            RemoveTrack(track);
        }
    }

    private void PlaylistListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is TrackItem track)
        {
            int index = _allTracks.IndexOf(track);
            if (index >= 0)
            {
                PlayTrack(index);
            }
        }
    }

    private void PlaylistListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PlaylistListBox.SelectedIndex >= 0 && !_isPlaying)
        {
            SelectTrack(PlaylistListBox.SelectedIndex);
        }
    }

    private void PlaylistListBox_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        DependencyObject? dep = e.OriginalSource as DependencyObject;
        while (dep != null && dep is not ListBoxItem && dep != PlaylistListBox)
        {
            dep = VisualTreeHelper.GetParent(dep);
        }
        if (dep is ListBoxItem item)
        {
            item.IsSelected = true;
        }
    }

    private void Playlist_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
        }
        else
        {
            e.Effects = System.Windows.DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Playlist_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            string[] items = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
            var filesToAdd = new List<string>();

            foreach (var item in items)
            {
                if (File.Exists(item))
                {
                    filesToAdd.Add(item);
                }
                else if (Directory.Exists(item))
                {
                    try
                    {
                        var files = Directory.GetFiles(item, "*.*", SearchOption.AllDirectories)
                            .Where(MetadataHelper.IsSupportedAudioFile);
                        filesToAdd.AddRange(files);
                    }
                    catch { }
                }
            }

            if (filesToAdd.Count > 0)
            {
                AddFilesToPlaylist(filesToAdd);
            }
        }
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (UpdateModalOverlay.Visibility == Visibility.Visible)
            {
                DismissUpdateModal();
                e.Handled = true;
                return;
            }
            if (NicknameModalOverlay.Visibility == Visibility.Visible)
            {
                BtnCancelNickname_Click(sender, e);
                e.Handled = true;
                return;
            }
            if (ConfirmClearModalOverlay.Visibility == Visibility.Visible)
            {
                ConfirmClearModalOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }
            if (AddToPlaylistModalOverlay.Visibility == Visibility.Visible)
            {
                BtnCloseAddToPlaylist_Click(sender, e);
                e.Handled = true;
                return;
            }
            if (CreatePlaylistModalOverlay.Visibility == Visibility.Visible)
            {
                BtnCloseCreatePlaylist_Click(sender, e);
                e.Handled = true;
                return;
            }
            if (RenameModalOverlay.Visibility == Visibility.Visible)
            {
                BtnCloseRename_Click(sender, e);
                e.Handled = true;
                return;
            }
            if (SettingsOverlay.Visibility == Visibility.Visible)
            {
                SettingsOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }
            if (VersionHistoryOverlay.Visibility == Visibility.Visible)
            {
                VersionHistoryOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }
            if (QueueModalOverlay.Visibility == Visibility.Visible)
            {
                BtnCloseQueue_Click(sender, e);
                e.Handled = true;
                return;
            }
            if (SoundCloudModalOverlay.Visibility == Visibility.Visible)
            {
                BtnCloseSoundCloud_Click(sender, e);
                e.Handled = true;
                return;
            }
        }

        if (TxtSearch.IsFocused || TxtRenameInput.IsFocused || TxtNicknameInput.IsFocused || TxtNewPlaylistName.IsFocused || TxtSoundCloudUrl.IsFocused || (TxtDiscordCoverUrl != null && TxtDiscordCoverUrl.IsFocused)) return;

        switch (e.Key)
        {
            case Key.Q:
                BtnQueue_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.F2:
                if (PlaylistListBox.SelectedItem is TrackItem cur)
                {
                    OpenRenameDialog(cur);
                    e.Handled = true;
                }
                break;
            case Key.Enter:
                if (PlaylistListBox.SelectedItem is TrackItem selectedTrack)
                {
                    int idx = _allTracks.IndexOf(selectedTrack);
                    if (idx >= 0)
                    {
                        PlayTrack(idx);
                        e.Handled = true;
                    }
                }
                break;
            case Key.Space:
                TogglePlayPause();
                e.Handled = true;
                break;
            case Key.Left:
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                {
                    PlayPreviousTrack();
                }
                else
                {
                    _audio.Position = TimeSpan.FromSeconds(Math.Max(0, _audio.Position.TotalSeconds - 5));
                    SeekSlider.Value = _audio.Position.TotalSeconds;
                    TxtCurrentTime.Text = FormatTime(_audio.Position);
                    if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
                    {
                        var trackToSync = _allTracks[_currentTrackIndex];
                        _discordRpc?.UpdatePlaying(trackToSync.Title, trackToSync.Artist, _audio.Position, trackToSync.Duration);
                    }
                }
                e.Handled = true;
                break;
            case Key.Right:
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                {
                    PlayNextTrack();
                }
                else
                {
                    _audio.Position = TimeSpan.FromSeconds(Math.Min(SeekSlider.Maximum, _audio.Position.TotalSeconds + 5));
                    SeekSlider.Value = _audio.Position.TotalSeconds;
                    TxtCurrentTime.Text = FormatTime(_audio.Position);
                    if (_isPlaying && _currentTrackIndex >= 0 && _currentTrackIndex < _allTracks.Count)
                    {
                        var trackToSync = _allTracks[_currentTrackIndex];
                        _discordRpc?.UpdatePlaying(trackToSync.Title, trackToSync.Artist, _audio.Position, trackToSync.Duration);
                    }
                }
                e.Handled = true;
                break;
            case Key.Up:
                VolumeSlider.Value = Math.Min(1.0, VolumeSlider.Value + 0.05);
                e.Handled = true;
                break;
            case Key.Down:
                VolumeSlider.Value = Math.Max(0.0, VolumeSlider.Value - 0.05);
                e.Handled = true;
                break;
            case Key.M:
                BtnMute_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.S:
                BtnShuffle_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.R:
                BtnRepeat_Click(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.Delete:
                if (PlaylistListBox.SelectedItem is TrackItem item)
                {
                    RemoveTrack(item);
                }
                e.Handled = true;
                break;
        }
    }

    #endregion

    private static string FormatTime(TimeSpan t)
    {
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }

    #region Theme Management

    private void ApplyTheme()
    {
        var res = System.Windows.Application.Current?.Resources;
        if (res == null) return;

        res["BgDark"] = new SolidColorBrush(MediaColor.FromRgb(0x0C, 0x0E, 0x14));
        res["BgHeader"] = new SolidColorBrush(MediaColor.FromRgb(0x13, 0x17, 0x22));
        res["BgCard"] = new SolidColorBrush(MediaColor.FromRgb(0x15, 0x19, 0x24));
        res["BgCardSub"] = new SolidColorBrush(MediaColor.FromRgb(0x16, 0x1C, 0x2A));
        res["BgCardInner"] = new SolidColorBrush(MediaColor.FromRgb(0x14, 0x17, 0x22));
        res["BgCardHover"] = new SolidColorBrush(MediaColor.FromRgb(0x1E, 0x23, 0x30));
        res["BgActive"] = new SolidColorBrush(MediaColor.FromRgb(0x25, 0x2D, 0x3D));
        res["BorderColor"] = new SolidColorBrush(MediaColor.FromRgb(0x25, 0x2C, 0x3C));
        res["BorderSubtle"] = new SolidColorBrush(MediaColor.FromRgb(0x1E, 0x28, 0x38));
        res["BorderCard"] = new SolidColorBrush(MediaColor.FromRgb(0x25, 0x32, 0x4A));
        res["TextPrimary"] = new SolidColorBrush(MediaColor.FromRgb(0xF9, 0xFA, 0xFB));
        res["TextSecondary"] = new SolidColorBrush(MediaColor.FromRgb(0x9C, 0xA3, 0xAF));
        res["TextMuted"] = new SolidColorBrush(MediaColor.FromRgb(0x6B, 0x72, 0x80));
        res["InputBg"] = new SolidColorBrush(MediaColor.FromRgb(0x18, 0x1D, 0x29));
        res["InputBorder"] = new SolidColorBrush(MediaColor.FromRgb(0x2F, 0x3A, 0x50));
        res["ModalBg"] = new SolidColorBrush(MediaColor.FromRgb(0x13, 0x17, 0x22));
        res["ModalHeaderBg"] = new SolidColorBrush(MediaColor.FromRgb(0x18, 0x1E, 0x2C));
        res["ModalFooterBg"] = new SolidColorBrush(MediaColor.FromRgb(0x16, 0x1A, 0x26));
        res["ModalBorder"] = new SolidColorBrush(MediaColor.FromRgb(0x28, 0x32, 0x46));
        res["ScrollThumb"] = new SolidColorBrush(MediaColor.FromRgb(0x37, 0x41, 0x51));
        res["TrackHoverBg"] = new SolidColorBrush(MediaColor.FromRgb(0x1E, 0x23, 0x30));
        res["TrackSelectedBg"] = new SolidColorBrush(MediaColor.FromRgb(0x18, 0x33, 0x29));
        res["BtnSurface"] = new SolidColorBrush(MediaColor.FromRgb(0x1E, 0x23, 0x30));
        res["BtnBorder"] = new SolidColorBrush(MediaColor.FromRgb(0x35, 0x3E, 0x52));

        SwitchSettingsTab(_currentSettingsTab);
        if (_settings != null && _settings.EnablePlaylists && PanelPlaylistTabs != null)
        {
            RenderPlaylistTabs();
        }
        if (TxtStatusBarRight != null && _updateState == UpdateCheckState.Checking)
        {
            TxtStatusBarRight.Foreground = res["TextSecondary"] as Brush;
        }
    }

    #endregion
}

public class SelectableTrackModel : System.ComponentModel.INotifyPropertyChanged
{
    private bool _isSelected = true;
    public TrackItem Track { get; }
    public string DisplayTitle => $"{Track.TrackNumber}. {Track.Title} - {Track.Artist}";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public SelectableTrackModel(TrackItem track)
    {
        Track = track;
    }
}

public class AddToPlaylistEntry : System.ComponentModel.INotifyPropertyChanged
{
    public PlaylistModel Playlist { get; set; } = null!;
    public string Name => Playlist.Name;
    public int TrackCount => Playlist.TrackPaths.Count;
    public string TrackCountDisplay => $"{TrackCount} треков";

    private bool _isInPlaylist;
    public bool IsInPlaylist
    {
        get => _isInPlaylist;
        set
        {
            if (_isInPlaylist != value)
            {
                _isInPlaylist = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsInPlaylist)));
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(ActionText)));
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsActionEnabled)));
            }
        }
    }

    public string ActionText => IsInPlaylist ? "✓ В плейлисте" : "＋ Добавить";
    public bool IsActionEnabled => !IsInPlaylist;

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

public class QueueTrackItem
{
    public int DisplayNumber { get; set; }
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Duration { get; set; } = "";
    public int TrackIndex { get; set; }
    public int QueuePosition { get; set; }
}
