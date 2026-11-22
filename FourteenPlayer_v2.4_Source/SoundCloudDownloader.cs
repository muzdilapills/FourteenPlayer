using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SoundCloudExplode;
using SoundCloudExplode.Tracks;

namespace FourteenPlayer;

public class DownloadProgressInfo
{
    public string Message { get; set; } = "";
    public double ProgressPercentage { get; set; }
}

public static class SoundCloudDownloader
{
    private static SoundCloudClient? _client;
    private static readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(60)
    };

    static SoundCloudDownloader()
    {
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    }

    private static async Task<SoundCloudClient> GetClientAsync(CancellationToken cancellationToken = default)
    {
        if (_client == null || !_client.IsInitialized)
        {
            _client = new SoundCloudClient();
            await _client.InitializeAsync(cancellationToken);
        }
        return _client;
    }

    public static string GetSystemDownloadsDirectory()
    {
        string? userShellDownloads = null;
        try
        {
            userShellDownloads = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                "{374DE290-123F-4565-9164-39C4925E467B}",
                null) as string;

            if (!string.IsNullOrEmpty(userShellDownloads))
            {
                userShellDownloads = Environment.ExpandEnvironmentVariables(userShellDownloads);
            }
        }
        catch { }

        if (!string.IsNullOrEmpty(userShellDownloads) && Directory.Exists(userShellDownloads))
        {
            return userShellDownloads;
        }

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string defaultDownloads = Path.Combine(userProfile, "Downloads");
        if (!Directory.Exists(defaultDownloads))
        {
            Directory.CreateDirectory(defaultDownloads);
        }
        return defaultDownloads;
    }

    public static async Task<List<string>> DownloadAsync(
        string url,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var downloadedFiles = new List<string>();
        string downloadsDir = GetSystemDownloadsDirectory();

        progress?.Report(new DownloadProgressInfo { Message = "Инициализация подключения к SoundCloud...", ProgressPercentage = 5 });
        var client = await GetClientAsync(cancellationToken);

        string cleanUrl = url.Trim();
        if (cleanUrl.Contains("/sets/", StringComparison.OrdinalIgnoreCase))
        {
            progress?.Report(new DownloadProgressInfo { Message = "Получение информации о плейлисте...", ProgressPercentage = 10 });
            var playlist = await client.Playlists.GetAsync(cleanUrl, populateAllTracks: true, cancellationToken);
            var tracks = playlist.Tracks?.ToList() ?? new List<Track>();

            if (tracks.Count == 0)
            {
                throw new InvalidOperationException("Плейлист SoundCloud пуст или не содержит доступных треков.");
            }

            int total = tracks.Count;
            for (int i = 0; i < total; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var track = tracks[i];
                double basePct = 10.0 + ((double)i / total) * 85.0;
                double nextPct = 10.0 + ((double)(i + 1) / total) * 85.0;

                progress?.Report(new DownloadProgressInfo
                {
                    Message = $"Скачивание ({i + 1}/{total}): {track.Title}...",
                    ProgressPercentage = basePct
                });

                var trackProgress = new Progress<double>(p =>
                {
                    double currentPct = basePct + (p / 100.0) * (nextPct - basePct);
                    progress?.Report(new DownloadProgressInfo
                    {
                        Message = $"Скачивание ({i + 1}/{total}): {track.Title} ({(int)p}%)...",
                        ProgressPercentage = currentPct
                    });
                });

                string filePath = await DownloadSingleTrackAsync(client, track, downloadsDir, trackProgress, cancellationToken);
                downloadedFiles.Add(filePath);
            }
        }
        else
        {
            progress?.Report(new DownloadProgressInfo { Message = "Получение информации о треке...", ProgressPercentage = 15 });
            var track = await client.Tracks.GetAsync(cleanUrl, cancellationToken);
            if (track == null)
            {
                throw new InvalidOperationException("Не удалось получить информацию о треке SoundCloud.");
            }

            var trackProgress = new Progress<double>(p =>
            {
                double currentPct = 15.0 + (p / 100.0) * 80.0;
                progress?.Report(new DownloadProgressInfo
                {
                    Message = $"Скачивание: {track.Title} ({(int)p}%)...",
                    ProgressPercentage = currentPct
                });
            });

            string filePath = await DownloadSingleTrackAsync(client, track, downloadsDir, trackProgress, cancellationToken);
            downloadedFiles.Add(filePath);
        }

        progress?.Report(new DownloadProgressInfo { Message = "Завершено!", ProgressPercentage = 100 });
        return downloadedFiles;
    }

    private static async Task<string> DownloadSingleTrackAsync(
        SoundCloudClient client,
        Track track,
        string downloadsDir,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        string? playlistUrl = null;
        string? mimeType = null;

        if (track.Media?.Transcodings != null)
        {
            foreach (var tr in track.Media.Transcodings)
            {
                try
                {
                    string infoUrl = $"{tr.Url}?client_id={client.ClientId}";
                    var infoResp = await _httpClient.GetStringAsync(infoUrl, cancellationToken);
                    using var doc = JsonDocument.Parse(infoResp);
                    if (doc.RootElement.TryGetProperty("url", out var pUrl))
                    {
                        playlistUrl = pUrl.GetString();
                        mimeType = tr.Format?.MimeType;
                        break;
                    }
                }
                catch { }
            }
        }

        if (string.IsNullOrEmpty(playlistUrl))
        {
            throw new InvalidOperationException($"Не удалось получить аудио-поток для трека \"{track.Title}\". Возможно, трек заблокирован или защищен.");
        }

        string artist = track.User?.Username?.Trim() ?? "SoundCloud";
        string title = track.Title?.Trim() ?? "Track";
        string safeName = string.Join("_", $"{artist} - {title}".Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = $"Track_{track.Id}";

        bool isMp3 = mimeType != null && mimeType.Contains("mpeg", StringComparison.OrdinalIgnoreCase);
        string ext = isMp3 ? ".mp3" : ".m4a";
        string candidatePath = Path.Combine(downloadsDir, $"{safeName}{ext}");

        int counter = 1;
        while (File.Exists(candidatePath))
        {
            candidatePath = Path.Combine(downloadsDir, $"{safeName} ({counter}){ext}");
            counter++;
        }

        var m3u8 = await _httpClient.GetStringAsync(playlistUrl, cancellationToken);
        var lines = m3u8.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        string tempPath = candidatePath + ".tmp";
        try
        {
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                var mapLine = lines.FirstOrDefault(l => l.StartsWith("#EXT-X-MAP:URI=\"", StringComparison.OrdinalIgnoreCase));
                if (mapLine != null)
                {
                    int start = mapLine.IndexOf('"') + 1;
                    int end = mapLine.LastIndexOf('"');
                    if (start > 0 && end > start)
                    {
                        string initUrl = mapLine.Substring(start, end - start);
                        var initBytes = await _httpClient.GetByteArrayAsync(initUrl, cancellationToken);
                        await fs.WriteAsync(initBytes, cancellationToken);
                    }
                }

                var segmentUrls = lines
                    .Where(l => !l.StartsWith("#") && (l.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || l.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                if (segmentUrls.Count == 0)
                {
                    throw new InvalidOperationException("Аудио-сегменты не найдены в потоке SoundCloud.");
                }

                int count = 0;
                foreach (var segUrl in segmentUrls)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var segBytes = await _httpClient.GetByteArrayAsync(segUrl, cancellationToken);
                    await fs.WriteAsync(segBytes, cancellationToken);
                    count++;
                    progress?.Report((double)count / segmentUrls.Count * 100.0);
                }
            }

            if (File.Exists(candidatePath)) File.Delete(candidatePath);
            File.Move(tempPath, candidatePath);
            return candidatePath;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }
}
