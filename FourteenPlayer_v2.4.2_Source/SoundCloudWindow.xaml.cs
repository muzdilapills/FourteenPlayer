using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using Brush = System.Windows.Media.Brush;

namespace FourteenPlayer;

public partial class SoundCloudWindow : Window
{
    private readonly ObservableCollection<SoundCloudSearchItem> _scSearchResults = new();
    private List<SoundCloudSearchItem> _scCachedSearchResults = new();
    private SoundCloudSearchFilter _scFilter = SoundCloudSearchFilter.All;
    private SoundCloudSearchItem? _scActiveCollection;
    private CancellationTokenSource? _soundCloudCts;
    private bool _scIsBusy = false;
    private bool _forceClose = false;

    public event Action<List<string>>? TracksDownloaded;

    public SoundCloudWindow()
    {
        InitializeComponent();
        SoundCloudResultsList.ItemsSource = _scSearchResults;
    }

    public void FocusInputAndPrefillFromClipboard()
    {
        try
        {
            if (System.Windows.Clipboard.ContainsText())
            {
                string clip = System.Windows.Clipboard.GetText().Trim();
                if (SoundCloudDownloader.IsSoundCloudUrl(clip))
                {
                    TxtSoundCloudUrl.Text = clip;
                }
            }
        }
        catch { }

        UpdateSoundCloudInputState();
        TxtSoundCloudUrl.Focus();
        TxtSoundCloudUrl.SelectAll();
    }

    public void ForceClose()
    {
        _forceClose = true;
        _soundCloudCts?.Cancel();
        Close();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_forceClose)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            RootBorder.Margin = new Thickness(7);
            TxtMaximizeIcon.Text = "❐";
        }
        else
        {
            RootBorder.Margin = new Thickness(0);
            TxtMaximizeIcon.Text = "□";
        }
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
    }

    private void BtnMaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void TxtZapretHint_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://t.me/muzdilapills",
                UseShellExecute = true
            });
        }
        catch { }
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
        UpdateSoundCloudInputState();
    }

    private void UpdateSoundCloudInputState()
    {
        string text = TxtSoundCloudUrl.Text.Trim();
        TxtSoundCloudPlaceholder.Visibility = string.IsNullOrWhiteSpace(text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        BtnDownloadSoundCloud.Visibility = SoundCloudDownloader.IsSoundCloudUrl(text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void TxtSoundCloudUrl_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (SoundCloudDownloader.IsSoundCloudUrl(TxtSoundCloudUrl.Text))
            {
                BtnDownloadSoundCloud_Click(sender, new RoutedEventArgs());
            }
            else
            {
                BtnSearchSoundCloud_Click(sender, new RoutedEventArgs());
            }
            e.Handled = true;
        }
    }

    private void BtnScFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton btn || btn.Tag is not string tag) return;

        _scFilter = tag switch
        {
            "Tracks" => SoundCloudSearchFilter.Tracks,
            "Albums" => SoundCloudSearchFilter.Albums,
            "Playlists" => SoundCloudSearchFilter.Playlists,
            _ => SoundCloudSearchFilter.All
        };

        UpdateScFilterButtonsUI();

        if (!string.IsNullOrWhiteSpace(TxtSoundCloudUrl.Text) && !SoundCloudDownloader.IsSoundCloudUrl(TxtSoundCloudUrl.Text))
        {
            BtnSearchSoundCloud_Click(sender, new RoutedEventArgs());
        }
    }

    private void UpdateScFilterButtonsUI()
    {
        var activeStyle = (Style)FindResource("ScFlatBtn");
        var normalStyle = (Style)FindResource("ScTitleBtn");

        BtnScFilterAll.Style = _scFilter == SoundCloudSearchFilter.All ? activeStyle : normalStyle;
        BtnScFilterTracks.Style = _scFilter == SoundCloudSearchFilter.Tracks ? activeStyle : normalStyle;
        BtnScFilterAlbums.Style = _scFilter == SoundCloudSearchFilter.Albums ? activeStyle : normalStyle;
        BtnScFilterPlaylists.Style = _scFilter == SoundCloudSearchFilter.Playlists ? activeStyle : normalStyle;

        var accent = (Brush)FindResource("AccentColor");
        BtnScFilterAll.BorderBrush = _scFilter == SoundCloudSearchFilter.All ? accent : WpfBrushes.Transparent;
        BtnScFilterTracks.BorderBrush = _scFilter == SoundCloudSearchFilter.Tracks ? accent : WpfBrushes.Transparent;
        BtnScFilterAlbums.BorderBrush = _scFilter == SoundCloudSearchFilter.Albums ? accent : WpfBrushes.Transparent;
        BtnScFilterPlaylists.BorderBrush = _scFilter == SoundCloudSearchFilter.Playlists ? accent : WpfBrushes.Transparent;
    }

    private void SetScBusy(bool isBusy)
    {
        _scIsBusy = isBusy;
        BtnSearchSoundCloud.IsEnabled = !isBusy;
        BtnDownloadSoundCloud.IsEnabled = !isBusy;
        BtnScDownloadCollection.IsEnabled = !isBusy;
        BtnScBackToSearch.IsEnabled = !isBusy;
        BtnCancelSoundCloudDownload.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void BtnSearchSoundCloud_Click(object sender, RoutedEventArgs e)
    {
        if (_scIsBusy) return;

        string query = TxtSoundCloudUrl.Text.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Введите название трека, альбома или исполнителя.";
            return;
        }

        if (SoundCloudDownloader.IsSoundCloudUrl(query))
        {
            BtnDownloadSoundCloud_Click(sender, e);
            return;
        }

        SetScBusy(true);
        _scActiveCollection = null;
        ScCollectionHeader.Visibility = Visibility.Collapsed;
        TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextSecondary");
        TxtSoundCloudStatus.Text = $"Поиск «{query}» в SoundCloud...";
        PbSoundCloud.IsIndeterminate = true;

        _soundCloudCts?.Cancel();
        _soundCloudCts = new CancellationTokenSource();

        try
        {
            var found = await Task.Run(async () =>
                await SoundCloudDownloader.SearchAsync(query, _scFilter, 25, _soundCloudCts.Token));

            _scCachedSearchResults = found;
            _scSearchResults.Clear();
            foreach (var item in found)
            {
                _scSearchResults.Add(item);
            }

            TxtScResultsHint.Visibility = _scSearchResults.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_scSearchResults.Count == 0)
            {
                TxtScResultsHint.Text = "Ничего не найдено. Попробуйте другой запрос или вкладку фильтра.";
                TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextMuted");
                TxtSoundCloudStatus.Text = "Результатов не найдено.";
            }
            else
            {
                TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                TxtSoundCloudStatus.Text = $"Найдено результатов: {_scSearchResults.Count}. Нажмите «Скачать» или «Открыть» для альбома.";
            }
        }
        catch (OperationCanceledException)
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Поиск отменён.";
        }
        catch (Exception ex)
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Ошибка поиска: " + ex.Message;
        }
        finally
        {
            PbSoundCloud.IsIndeterminate = false;
            PbSoundCloud.Value = 0;
            SetScBusy(false);
            _soundCloudCts = null;
        }
    }

    private async void BtnScOpenItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is SoundCloudSearchItem item && item.IsCollection)
        {
            await OpenSoundCloudCollectionAsync(item);
        }
    }

    private async void SoundCloudResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SoundCloudResultsList.SelectedItem is SoundCloudSearchItem item)
        {
            if (item.IsCollection)
            {
                await OpenSoundCloudCollectionAsync(item);
            }
            else
            {
                await ExecuteSoundCloudDownloadAsync(() =>
                    SoundCloudDownloader.DownloadItemAsync(item, CreateScProgress(), _soundCloudCts!.Token));
            }
        }
    }

    private async Task OpenSoundCloudCollectionAsync(SoundCloudSearchItem collectionItem)
    {
        if (_scIsBusy || string.IsNullOrWhiteSpace(collectionItem.Url)) return;

        SetScBusy(true);
        TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextSecondary");
        TxtSoundCloudStatus.Text = $"Загрузка треков из «{collectionItem.Title}»...";
        PbSoundCloud.IsIndeterminate = true;

        _soundCloudCts?.Cancel();
        _soundCloudCts = new CancellationTokenSource();

        try
        {
            var tracks = await Task.Run(async () =>
                await SoundCloudDownloader.GetCollectionTracksAsync(collectionItem.Url, _soundCloudCts.Token));

            _scActiveCollection = collectionItem;
            TxtScCollectionTitle.Text = $"{collectionItem.KindLabel}: {collectionItem.Title} ({tracks.Count})";
            ScCollectionHeader.Visibility = Visibility.Visible;

            _scSearchResults.Clear();
            foreach (var t in tracks)
            {
                _scSearchResults.Add(t);
            }

            TxtScResultsHint.Visibility = _scSearchResults.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_scSearchResults.Count == 0)
            {
                TxtScResultsHint.Text = "В этом альбоме/плейлисте нет доступных треков.";
            }

            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
            TxtSoundCloudStatus.Text = $"Открыто: {collectionItem.Title} ({tracks.Count} треков). Скачивайте по одному или «Скачать всё».";
        }
        catch (OperationCanceledException)
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Загрузка списка отменена.";
        }
        catch (Exception ex)
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Не удалось открыть альбом/плейлист: " + ex.Message;
        }
        finally
        {
            PbSoundCloud.IsIndeterminate = false;
            PbSoundCloud.Value = 0;
            SetScBusy(false);
            _soundCloudCts = null;
        }
    }

    private void BtnScBackToSearch_Click(object sender, RoutedEventArgs e)
    {
        if (_scIsBusy) return;
        _scActiveCollection = null;
        ScCollectionHeader.Visibility = Visibility.Collapsed;
        _scSearchResults.Clear();
        foreach (var item in _scCachedSearchResults)
        {
            _scSearchResults.Add(item);
        }
        TxtScResultsHint.Visibility = _scSearchResults.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextMuted");
        TxtSoundCloudStatus.Text = "Возврат к результатам поиска.";
    }

    private async void BtnScDownloadCollection_Click(object sender, RoutedEventArgs e)
    {
        if (_scActiveCollection == null) return;
        var item = _scActiveCollection;
        await ExecuteSoundCloudDownloadAsync(() =>
            SoundCloudDownloader.DownloadItemAsync(item, CreateScProgress(), _soundCloudCts!.Token));
    }

    private async void BtnScDownloadItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton btn && btn.Tag is SoundCloudSearchItem item)
        {
            await ExecuteSoundCloudDownloadAsync(() =>
                SoundCloudDownloader.DownloadItemAsync(item, CreateScProgress(), _soundCloudCts!.Token));
        }
    }

    private async void BtnDownloadSoundCloud_Click(object sender, RoutedEventArgs e)
    {
        string url = TxtSoundCloudUrl.Text.Trim();
        if (!SoundCloudDownloader.IsSoundCloudUrl(url))
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Пожалуйста, введите корректную ссылку на трек или плейлист SoundCloud.";
            return;
        }

        await ExecuteSoundCloudDownloadAsync(() =>
            SoundCloudDownloader.DownloadAsync(url, CreateScProgress(), _soundCloudCts!.Token), clearUrlOnSuccess: true);
    }

    private void BtnCancelSoundCloudDownload_Click(object sender, RoutedEventArgs e)
    {
        _soundCloudCts?.Cancel();
    }

    private IProgress<DownloadProgressInfo> CreateScProgress()
    {
        return new Progress<DownloadProgressInfo>(info =>
        {
            Dispatcher.Invoke(() =>
            {
                TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextSecondary");
                TxtSoundCloudStatus.Text = info.Message;
                PbSoundCloud.Value = info.ProgressPercentage;
            });
        });
    }

    private async Task ExecuteSoundCloudDownloadAsync(Func<Task<List<string>>> downloadAction, bool clearUrlOnSuccess = false)
    {
        if (_scIsBusy) return;

        SetScBusy(true);
        TxtSoundCloudStatus.Foreground = (Brush)FindResource("TextSecondary");
        TxtSoundCloudStatus.Text = "Подключение к SoundCloud...";
        PbSoundCloud.IsIndeterminate = false;
        PbSoundCloud.Value = 0;

        _soundCloudCts = new CancellationTokenSource();

        try
        {
            var downloadedFiles = await Task.Run(downloadAction);

            if (downloadedFiles.Count > 0)
            {
                TracksDownloaded?.Invoke(downloadedFiles);

                TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0x10, 0xB9, 0x81));
                TxtSoundCloudStatus.Text = downloadedFiles.Count == 1
                    ? $"✓ Скачано в SCmusic: {Path.GetFileName(downloadedFiles[0])} и добавлено в «Добавленное»!"
                    : $"✓ Скачано {downloadedFiles.Count} трек(ов) в SCmusic и добавлено в «Добавленное»!";
                PbSoundCloud.Value = 100;
                if (clearUrlOnSuccess)
                {
                    TxtSoundCloudUrl.Text = "";
                }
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
            TxtSoundCloudStatus.Text = "Операция отменена.";
        }
        catch (Exception ex)
        {
            TxtSoundCloudStatus.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xEF, 0x44, 0x44));
            TxtSoundCloudStatus.Text = "Ошибка загрузки: " + ex.Message;
        }
        finally
        {
            SetScBusy(false);
            _soundCloudCts = null;
        }
    }
}
