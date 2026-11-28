using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SoundCloudExplode;
using SoundCloudExplode.Playlists;
using SoundCloudExplode.Search;
using SoundCloudExplode.Tracks;

namespace FourteenPlayer;

public class DownloadProgressInfo
{
    public string Message { get; set; } = "";
    public double ProgressPercentage { get; set; }
}

public enum SoundCloudSearchFilter
{
    All,
    Tracks,
    Albums,
    Playlists
}

public class SoundCloudSearchItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Url { get; set; } = "";
    public string KindLabel { get; set; } = "ТРЕК";
    public bool IsCollection { get; set; }
    public int TrackCount { get; set; }
    public TimeSpan Duration { get; set; }

    public string Subtitle
    {
        get
        {
            string dur = FormatDuration(Duration);
            if (IsCollection)
            {
                return TrackCount > 0
                    ? $"{Author} • {TrackCount} трек(ов) • {dur}"
                    : $"{Author} • {dur}";
            }
            return $"{Author} • {dur}";
        }
    }

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts <= TimeSpan.Zero) return "--:--";
        return ts.TotalHours >= 1
            ? ts.ToString(@"h\:mm\:ss")
            : ts.ToString(@"m\:ss");
    }
}

public static class SoundCloudDownloader
{
    private static SoundCloudClient? _client;
    private static readonly HttpClient _httpClient;

    static SoundCloudDownloader()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            MaxConnectionsPerServer = 8,
            AutomaticDecompression = DecompressionMethods.All
        };
        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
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

    public static string GetScMusicDirectory()
    {
        string baseDir = AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            baseDir = AppDomain.CurrentDomain.BaseDirectory;
        }

        string scMusicDir = Path.Combine(baseDir, "SCmusic");
        if (!Directory.Exists(scMusicDir))
        {
            Directory.CreateDirectory(scMusicDir);
        }
        return scMusicDir;
    }

    public static bool IsSoundCloudUrl(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return false;
        string trimmed = input.Trim();
        return trimmed.Contains("soundcloud.com", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("snd.sc/", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<List<SoundCloudSearchItem>> SearchAsync(
        string query,
        SoundCloudSearchFilter filter,
        int limit = 25,
        CancellationToken cancellationToken = default)
    {
        var results = new List<SoundCloudSearchItem>();
        if (string.IsNullOrWhiteSpace(query)) return results;

        var client = await GetClientAsync(cancellationToken);
        string cleanQuery = query.Trim();

        switch (filter)
        {
            case SoundCloudSearchFilter.Tracks:
                await foreach (var t in client.Search.GetTracksAsync(cleanQuery, 0, limit, cancellationToken))
                {
                    results.Add(MapTrack(t));
                    if (results.Count >= limit) break;
                }
                break;

            case SoundCloudSearchFilter.Albums:
                await foreach (var a in client.Search.GetAlbumsAsync(cleanQuery, 0, limit, cancellationToken))
                {
                    results.Add(MapPlaylist(a, forceAlbum: true));
                    if (results.Count >= limit) break;
                }
                break;

            case SoundCloudSearchFilter.Playlists:
                await foreach (var p in client.Search.GetPlaylistsWithoutAlbumsAsync(cleanQuery, 0, limit, cancellationToken))
                {
                    results.Add(MapPlaylist(p, forceAlbum: false));
                    if (results.Count >= limit) break;
                }
                break;

            default:
                await foreach (var item in client.Search.GetResultsAsync(cleanQuery, 0, limit * 2, cancellationToken))
                {
                    if (item is TrackSearchResult t)
                    {
                        results.Add(MapTrack(t));
                    }
                    else if (item is PlaylistSearchResult p)
                    {
                        results.Add(MapPlaylist(p, forceAlbum: p.IsAlbum));
                    }

                    if (results.Count >= limit) break;
                }
                break;
        }

        return results;
    }

    public static async Task<List<SoundCloudSearchItem>> GetCollectionTracksAsync(
        string collectionUrl,
        CancellationToken cancellationToken = default)
    {
        var client = await GetClientAsync(cancellationToken);
        var playlist = await client.Playlists.GetAsync(collectionUrl.Trim(), populateAllTracks: true, cancellationToken);
        var tracks = playlist.Tracks ?? new List<Track>();

        var result = new List<SoundCloudSearchItem>(tracks.Count);
        foreach (var t in tracks)
        {
            string url = t.PermalinkUrl?.ToString() ?? t.Uri?.ToString() ?? "";
            result.Add(new SoundCloudSearchItem
            {
                Id = t.Id.ToString(),
                Title = string.IsNullOrWhiteSpace(t.Title) ? "Без названия" : t.Title.Trim(),
                Author = string.IsNullOrWhiteSpace(t.User?.Username) ? "SoundCloud" : t.User.Username.Trim(),
                Url = url,
                KindLabel = "ТРЕК",
                IsCollection = false,
                Duration = TimeSpan.FromMilliseconds(t.Duration ?? 0)
            });
        }
        return result;
    }

    private static SoundCloudSearchItem MapTrack(TrackSearchResult t)
    {
        return new SoundCloudSearchItem
        {
            Id = t.Id.ToString(),
            Title = string.IsNullOrWhiteSpace(t.Title) ? "Без названия" : t.Title.Trim(),
            Author = string.IsNullOrWhiteSpace(t.User?.Username) ? "SoundCloud" : t.User.Username.Trim(),
            Url = !string.IsNullOrWhiteSpace(t.Url) ? t.Url : (t.PermalinkUrl?.ToString() ?? ""),
            KindLabel = "ТРЕК",
            IsCollection = false,
            Duration = TimeSpan.FromMilliseconds(t.Duration ?? 0)
        };
    }

    private static SoundCloudSearchItem MapPlaylist(PlaylistSearchResult p, bool forceAlbum)
    {
        bool isAlbum = forceAlbum || p.IsAlbum || string.Equals(p.SetType, "album", StringComparison.OrdinalIgnoreCase);
        return new SoundCloudSearchItem
        {
            Id = p.Id?.ToString() ?? "",
            Title = string.IsNullOrWhiteSpace(p.Title) ? "Без названия" : p.Title.Trim(),
            Author = string.IsNullOrWhiteSpace(p.User?.Username) ? "SoundCloud" : p.User.Username.Trim(),
            Url = !string.IsNullOrWhiteSpace(p.Url) ? p.Url : (p.PermalinkUrl?.ToString() ?? ""),
            KindLabel = isAlbum ? "АЛЬБОМ" : "ПЛЕЙЛИСТ",
            IsCollection = true,
            TrackCount = (int)(p.TrackCount ?? p.Tracks?.Count ?? 0),
            Duration = TimeSpan.FromMilliseconds(p.Duration)
        };
    }

    public static Task<List<string>> DownloadItemAsync(
        SoundCloudSearchItem item,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return DownloadAsync(item.Url, item.IsCollection, progress, cancellationToken);
    }

    public static Task<List<string>> DownloadAsync(
        string url,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        bool isSet = url.Contains("/sets/", StringComparison.OrdinalIgnoreCase);
        return DownloadAsync(url, isSet, progress, cancellationToken);
    }

    public static async Task<List<string>> DownloadAsync(
        string url,
        bool isCollection,
        IProgress<DownloadProgressInfo>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var downloadedFiles = new List<string>();
        string targetDir = GetScMusicDirectory();

        progress?.Report(new DownloadProgressInfo { Message = "Инициализация подключения к SoundCloud...", ProgressPercentage = 5 });
        var client = await GetClientAsync(cancellationToken);

        string cleanUrl = url.Trim();
        if (isCollection || cleanUrl.Contains("/sets/", StringComparison.OrdinalIgnoreCase))
        {
            progress?.Report(new DownloadProgressInfo { Message = "Получение информации об альбоме / плейлисте...", ProgressPercentage = 10 });
            var playlist = await client.Playlists.GetAsync(cleanUrl, populateAllTracks: true, cancellationToken);
            var tracks = playlist.Tracks?.ToList() ?? new List<Track>();

            if (tracks.Count == 0)
            {
                throw new InvalidOperationException("Альбом или плейлист SoundCloud пуст либо не содержит доступных треков.");
            }

            int total = tracks.Count;
            for (int i = 0; i < total; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var track = tracks[i];

                if (track.Media?.Transcodings == null || track.Media.Transcodings.Count == 0)
                {
                    string? trackUrl = track.PermalinkUrl?.ToString();
                    if (!string.IsNullOrWhiteSpace(trackUrl))
                    {
                        var fullTrack = await client.Tracks.GetAsync(trackUrl, cancellationToken);
                        if (fullTrack != null) track = fullTrack;
                    }
                }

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

                string filePath = await DownloadSingleTrackAsync(client, track, targetDir, trackProgress, cancellationToken);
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

            string filePath = await DownloadSingleTrackAsync(client, track, targetDir, trackProgress, cancellationToken);
            downloadedFiles.Add(filePath);
        }

        progress?.Report(new DownloadProgressInfo { Message = "Завершено!", ProgressPercentage = 100 });
        return downloadedFiles;
    }

    private static async Task<string> DownloadSingleTrackAsync(
        SoundCloudClient client,
        Track track,
        string targetDir,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        string? streamUrl = null;
        string? mimeType = null;
        bool isHls = true;

        if (track.Media?.Transcodings != null)
        {
            // Prefer progressive MP3 first (clean single file, exact duration, fast download), then HLS
            var ordered = track.Media.Transcodings
                .OrderByDescending(tr => string.Equals(tr.Format?.Protocol, "progressive", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(tr => tr.Format?.MimeType?.Contains("mpeg", StringComparison.OrdinalIgnoreCase) == true);

            foreach (var tr in ordered)
            {
                try
                {
                    string infoUrl = $"{tr.Url}?client_id={client.ClientId}";
                    var infoResp = await _httpClient.GetStringAsync(infoUrl, cancellationToken);
                    using var doc = JsonDocument.Parse(infoResp);
                    if (doc.RootElement.TryGetProperty("url", out var pUrl))
                    {
                        streamUrl = pUrl.GetString();
                        mimeType = tr.Format?.MimeType;
                        isHls = !string.Equals(tr.Format?.Protocol, "progressive", StringComparison.OrdinalIgnoreCase);
                        break;
                    }
                }
                catch { }
            }
        }

        if (string.IsNullOrEmpty(streamUrl))
        {
            throw new InvalidOperationException($"Не удалось получить аудио-поток для трека \"{track.Title}\". Возможно, трек заблокирован или защищен.");
        }

        string artist = track.User?.Username?.Trim() ?? "SoundCloud";
        string title = track.Title?.Trim() ?? "Track";
        string safeName = string.Join("_", $"{artist} - {title}".Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = $"Track_{track.Id}";

        bool isMp3 = mimeType != null && mimeType.Contains("mpeg", StringComparison.OrdinalIgnoreCase);
        string ext = isMp3 ? ".mp3" : ".m4a";
        string candidatePath = Path.Combine(targetDir, $"{safeName}{ext}");

        int counter = 1;
        while (File.Exists(candidatePath))
        {
            candidatePath = Path.Combine(targetDir, $"{safeName} ({counter}){ext}");
            counter++;
        }

        string tempPath = candidatePath + ".tmp";
        try
        {
            if (isHls)
            {
                var m3u8 = await _httpClient.GetStringAsync(streamUrl, cancellationToken);
                var lines = m3u8.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

                if (lines.Any(l => l.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase)))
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

                            // Strip duplicate ID3v2 timestamp tags between MP3 HLS segments
                            int offset = (isMp3 && count > 0) ? GetId3v2Size(segBytes) : 0;
                            if (offset < segBytes.Length)
                            {
                                await fs.WriteAsync(segBytes.AsMemory(offset), cancellationToken);
                            }

                            count++;
                            progress?.Report((double)count / segmentUrls.Count * 100.0);
                        }
                    }

                    // Patch mvhd/tkhd/mdhd duration inside fragmented MP4 (.m4a) so Windows reports real duration
                    if (!isMp3)
                    {
                        TimeSpan fallbackDur = TimeSpan.FromMilliseconds(track.Duration ?? 0);
                        PatchFragmentedMp4Duration(tempPath, fallbackDur);
                    }
                }
                else
                {
                    await DownloadStreamToFileAsync(streamUrl, tempPath, progress, cancellationToken);
                }
            }
            else
            {
                await DownloadStreamToFileAsync(streamUrl, tempPath, progress, cancellationToken);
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

    private static async Task DownloadStreamToFileAsync(
        string url,
        string destPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        using var resp = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        resp.EnsureSuccessStatusCode();

        long? totalBytes = resp.Content.Headers.ContentLength;
        using var input = await resp.Content.ReadAsStreamAsync(cancellationToken);
        using var output = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);

        byte[] buffer = new byte[65536];
        long totalRead = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalRead += read;
            if (totalBytes.HasValue && totalBytes.Value > 0)
            {
                progress?.Report(Math.Min(100.0, (double)totalRead / totalBytes.Value * 100.0));
            }
        }
        progress?.Report(100.0);
    }

    private static int GetId3v2Size(byte[] data)
    {
        if (data.Length < 10) return 0;
        if (data[0] != 'I' || data[1] != 'D' || data[2] != '3') return 0;
        int size = ((data[6] & 0x7F) << 21) |
                   ((data[7] & 0x7F) << 14) |
                   ((data[8] & 0x7F) << 7) |
                   (data[9] & 0x7F);
        int total = 10 + size;
        return total <= data.Length ? total : 0;
    }

    private static void PatchFragmentedMp4Duration(string filePath, TimeSpan fallbackDuration)
    {
        try
        {
            TimeSpan exact = MetadataHelper.TryGetMp4ExactDuration(filePath, out var sidxDur)
                ? sidxDur
                : fallbackDuration;

            if (exact <= TimeSpan.Zero) return;

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            long len = fs.Length;
            byte[] hdr = new byte[8];
            long pos = 0;

            while (pos + 8 <= len)
            {
                fs.Position = pos;
                if (fs.Read(hdr, 0, 8) < 8) break;
                uint boxSize = ReadUInt32BE(hdr, 0);
                if (boxSize < 8 || pos + boxSize > len) break;

                string type = Encoding.ASCII.GetString(hdr, 4, 4);
                if (type == "moov")
                {
                    byte[] moov = new byte[boxSize];
                    fs.Position = pos;
                    fs.ReadExactly(moov, 0, (int)boxSize);

                    uint movieTimescale = 1000;
                    PatchBoxRecursive(moov, 8, (int)boxSize, exact, ref movieTimescale);

                    fs.Position = pos;
                    fs.Write(moov, 0, moov.Length);
                    break;
                }

                pos += boxSize;
            }
        }
        catch { }
    }

    private static void PatchBoxRecursive(byte[] moov, int start, int end, TimeSpan exact, ref uint movieTimescale)
    {
        int p = start;
        while (p + 8 <= end)
        {
            uint sz = ReadUInt32BE(moov, p);
            if (sz < 8 || p + sz > end) break;
            string type = Encoding.ASCII.GetString(moov, p + 4, 4);

            if (type == "mvhd" && sz >= 32)
            {
                byte ver = moov[p + 8];
                if (ver == 0)
                {
                    uint ts = ReadUInt32BE(moov, p + 20);
                    if (ts > 0)
                    {
                        movieTimescale = ts;
                        uint dur = (uint)Math.Round(exact.TotalSeconds * ts);
                        WriteUInt32BE(moov, p + 24, dur);
                    }
                }
                else if (sz >= 44)
                {
                    uint ts = ReadUInt32BE(moov, p + 28);
                    if (ts > 0)
                    {
                        movieTimescale = ts;
                        ulong dur = (ulong)Math.Round(exact.TotalSeconds * ts);
                        WriteUInt64BE(moov, p + 32, dur);
                    }
                }
            }
            else if (type == "tkhd" && sz >= 36)
            {
                byte ver = moov[p + 8];
                if (ver == 0)
                {
                    uint dur = (uint)Math.Round(exact.TotalSeconds * movieTimescale);
                    WriteUInt32BE(moov, p + 28, dur);
                }
                else if (sz >= 48)
                {
                    ulong dur = (ulong)Math.Round(exact.TotalSeconds * movieTimescale);
                    WriteUInt64BE(moov, p + 36, dur);
                }
            }
            else if (type == "mdhd" && sz >= 32)
            {
                byte ver = moov[p + 8];
                if (ver == 0)
                {
                    uint ts = ReadUInt32BE(moov, p + 20);
                    if (ts > 0)
                    {
                        uint dur = (uint)Math.Round(exact.TotalSeconds * ts);
                        WriteUInt32BE(moov, p + 24, dur);
                    }
                }
                else if (sz >= 44)
                {
                    uint ts = ReadUInt32BE(moov, p + 28);
                    if (ts > 0)
                    {
                        ulong dur = (ulong)Math.Round(exact.TotalSeconds * ts);
                        WriteUInt64BE(moov, p + 32, dur);
                    }
                }
            }
            else if (type is "trak" or "mdia")
            {
                PatchBoxRecursive(moov, p + 8, p + (int)sz, exact, ref movieTimescale);
            }

            p += (int)sz;
        }
    }

    private static uint ReadUInt32BE(byte[] b, int off)
        => ((uint)b[off] << 24) | ((uint)b[off + 1] << 16) | ((uint)b[off + 2] << 8) | b[off + 3];

    private static void WriteUInt32BE(byte[] b, int off, uint v)
    {
        b[off] = (byte)(v >> 24);
        b[off + 1] = (byte)(v >> 16);
        b[off + 2] = (byte)(v >> 8);
        b[off + 3] = (byte)v;
    }

    private static void WriteUInt64BE(byte[] b, int off, ulong v)
    {
        WriteUInt32BE(b, off, (uint)(v >> 32));
        WriteUInt32BE(b, off + 4, (uint)v);
    }
}
