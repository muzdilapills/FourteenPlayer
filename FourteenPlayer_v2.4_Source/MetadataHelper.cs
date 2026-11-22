using System;
using System.IO;
using System.Text;

namespace FourteenPlayer;

public static class MetadataHelper
{
    private static readonly string[] SupportedExtensions = { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".wma", ".ogg" };

    public static bool IsSupportedAudioFile(string filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return false;
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        return Array.Exists(SupportedExtensions, e => e == ext);
    }

    public static TimeSpan GetAudioDuration(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            return TimeSpan.Zero;

        string ext = Path.GetExtension(filePath).ToLowerInvariant();

        try
        {
            if (ext is ".m4a" or ".mp4" or ".aac")
            {
                var dur = ParseM4aDuration(filePath);
                if (dur > TimeSpan.Zero && dur.TotalHours < 24) return dur;
            }
            else if (ext is ".wav")
            {
                var dur = ParseWavDuration(filePath);
                if (dur > TimeSpan.Zero && dur.TotalHours < 24) return dur;
            }
            else if (ext is ".flac")
            {
                var dur = ParseFlacDuration(filePath);
                if (dur > TimeSpan.Zero && dur.TotalHours < 24) return dur;
            }
        }
        catch { }

        // Fallback: Windows Shell COM object (handles MP3, WMA, etc.)
        try
        {
            Type? shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType != null)
            {
                dynamic? shell = Activator.CreateInstance(shellType);
                if (shell != null)
                {
                    string? dir = Path.GetDirectoryName(filePath);
                    string? name = Path.GetFileName(filePath);
                    if (!string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(name))
                    {
                        dynamic folder = shell.NameSpace(dir);
                        if (folder != null)
                        {
                            dynamic item = folder.ParseName(name);
                            if (item != null)
                            {
                                string durStr = folder.GetDetailsOf(item, 27);
                                if (!string.IsNullOrWhiteSpace(durStr) && TimeSpan.TryParse(durStr, out var td) && td > TimeSpan.Zero && td.TotalHours < 24)
                                {
                                    return td;
                                }
                            }
                        }
                    }
                }
            }
        }
        catch { }

        return TimeSpan.Zero;
    }

    private static TimeSpan ParseM4aDuration(string filePath)
    {
        try
        {
            byte[] fileBytes = File.ReadAllBytes(filePath);

            // Find timescale from mdhd
            uint timescale = 0;
            int mdhdIdx = IndexOfPattern(fileBytes, "mdhd"u8);
            if (mdhdIdx >= 4 && mdhdIdx + 28 <= fileBytes.Length)
            {
                byte version = fileBytes[mdhdIdx + 4];
                int tsOffset = version == 1 ? mdhdIdx + 4 + 1 + 3 + 16 : mdhdIdx + 4 + 1 + 3 + 8;
                timescale = ReadUInt32BE(fileBytes, tsOffset);
            }
            if (timescale == 0) timescale = 44100;

            // 1. Check for standard mvhd duration
            int mvhdIdx = IndexOfPattern(fileBytes, "mvhd"u8);
            if (mvhdIdx >= 4 && mvhdIdx + 28 <= fileBytes.Length)
            {
                byte version = fileBytes[mvhdIdx + 4];
                uint mvTimescale = version == 1 ? ReadUInt32BE(fileBytes, mvhdIdx + 4 + 1 + 3 + 16) : ReadUInt32BE(fileBytes, mvhdIdx + 4 + 1 + 3 + 8);
                ulong mvDuration = version == 1 ? ReadUInt64BE(fileBytes, mvhdIdx + 4 + 1 + 3 + 20) : ReadUInt32BE(fileBytes, mvhdIdx + 4 + 1 + 3 + 12);
                if (mvTimescale > 0 && mvDuration > 0 && mvDuration < 0xFFFFFFFF_FFFFFFFFul)
                {
                    double durSec = (double)mvDuration / mvTimescale;
                    if (durSec > 0 && durSec < 86400)
                    {
                        return TimeSpan.FromSeconds(durSec);
                    }
                }
            }

            // 2. Fragmented MP4 (HLS downloaded chunks from SoundCloud): sum sidx subsegment durations
            ulong totalSidxDuration = 0;
            int sidxIdx = 0;
            int sidxCount = 0;
            while ((sidxIdx = IndexOfPattern(fileBytes, "sidx"u8, sidxIdx)) != -1)
            {
                sidxCount++;
                int pos = sidxIdx + 4;
                if (pos + 28 > fileBytes.Length) break;
                byte version = fileBytes[pos];
                pos += 4; // version (1) + flags (3)
                pos += 4; // reference_ID
                uint sidxTimescale = ReadUInt32BE(fileBytes, pos); pos += 4;
                if (sidxTimescale > 0) timescale = sidxTimescale;
                pos += version == 1 ? 16 : 8; // earliestPts + firstOffset
                pos += 2; // reserved
                if (pos + 2 > fileBytes.Length) break;
                ushort refCount = ReadUInt16BE(fileBytes, pos); pos += 2;

                for (int r = 0; r < refCount; r++)
                {
                    if (pos + 12 > fileBytes.Length) break;
                    pos += 4; // reference_type (1) + reference_size (31)
                    uint subDur = ReadUInt32BE(fileBytes, pos); pos += 4;
                    pos += 4; // starts_with_SAP (1) + SAP_type (3) + SAP_delta_time (28)
                    totalSidxDuration += subDur;
                }

                sidxIdx += 4;
            }

            if (sidxCount > 0 && totalSidxDuration > 0 && timescale > 0)
            {
                return TimeSpan.FromSeconds((double)totalSidxDuration / timescale);
            }

            // 3. Fallback: last tfdt box
            int lastTfdt = -1;
            int searchPos = 0;
            while ((searchPos = IndexOfPattern(fileBytes, "tfdt"u8, searchPos)) != -1)
            {
                lastTfdt = searchPos;
                searchPos += 4;
            }

            if (lastTfdt >= 4 && lastTfdt + 12 <= fileBytes.Length)
            {
                byte version = fileBytes[lastTfdt + 4];
                ulong decodeTime = version == 1 ? ReadUInt64BE(fileBytes, lastTfdt + 8) : ReadUInt32BE(fileBytes, lastTfdt + 8);
                if (decodeTime > 0 && timescale > 0)
                {
                    return TimeSpan.FromSeconds((double)decodeTime / timescale);
                }
            }
        }
        catch { }

        return TimeSpan.Zero;
    }

    private static TimeSpan ParseWavDuration(string filePath)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            byte[] header = new byte[Math.Min(fs.Length, 1024)];
            int read = fs.Read(header, 0, header.Length);
            if (read < 44) return TimeSpan.Zero;

            int fmtIdx = IndexOfPattern(header, "fmt "u8);
            int dataIdx = IndexOfPattern(header, "data"u8);
            if (fmtIdx >= 0 && dataIdx >= 0 && fmtIdx + 16 <= header.Length && dataIdx + 8 <= header.Length)
            {
                uint byteRate = ReadUInt32LE(header, fmtIdx + 8);
                uint dataSize = ReadUInt32LE(header, dataIdx + 4);
                if (byteRate > 0 && dataSize > 0)
                {
                    return TimeSpan.FromSeconds((double)dataSize / byteRate);
                }
            }
        }
        catch { }
        return TimeSpan.Zero;
    }

    private static TimeSpan ParseFlacDuration(string filePath)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            byte[] header = new byte[42];
            int read = fs.Read(header, 0, header.Length);
            if (read >= 42 && header[0] == 'f' && header[1] == 'L' && header[2] == 'a' && header[3] == 'C')
            {
                uint sr = ((uint)header[18] << 12) | ((uint)header[19] << 4) | ((uint)header[20] >> 4);
                ulong totalSamples = (((ulong)header[20] & 0x0F) << 32) |
                                     ((ulong)header[21] << 24) |
                                     ((ulong)header[22] << 16) |
                                     ((ulong)header[23] << 8) |
                                     (ulong)header[24];
                if (sr > 0 && totalSamples > 0)
                {
                    return TimeSpan.FromSeconds((double)totalSamples / sr);
                }
            }
        }
        catch { }
        return TimeSpan.Zero;
    }

    private static int IndexOfPattern(byte[] src, ReadOnlySpan<byte> pattern, int start = 0)
    {
        for (int i = start; i <= src.Length - pattern.Length; i++)
        {
            if (src.AsSpan(i, pattern.Length).SequenceEqual(pattern))
                return i;
        }
        return -1;
    }

    private static uint ReadUInt32BE(byte[] b, int offset)
        => (uint)((b[offset] << 24) | (b[offset + 1] << 16) | (b[offset + 2] << 8) | b[offset + 3]);
    private static ulong ReadUInt64BE(byte[] b, int offset)
        => ((ulong)ReadUInt32BE(b, offset) << 32) | ReadUInt32BE(b, offset + 4);
    private static ushort ReadUInt16BE(byte[] b, int offset)
        => (ushort)((b[offset] << 8) | b[offset + 1]);
    private static uint ReadUInt32LE(byte[] b, int offset)
        => (uint)(b[offset] | (b[offset + 1] << 8) | (b[offset + 2] << 16) | (b[offset + 3] << 24));

    public static (string title, string artist, string album) ReadBasicTags(string filePath)
    {
        string fallbackTitle = Path.GetFileNameWithoutExtension(filePath);
        string fallbackArtist = "Неизвестный исполнитель";
        string fallbackAlbum = Path.GetFileName(Path.GetDirectoryName(filePath)) ?? "Неизвестный альбом";

        try
        {
            if (!File.Exists(filePath))
                return (fallbackTitle, fallbackArtist, fallbackAlbum);

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            
            // Try ID3v2 at start of MP3
            if (fs.Length > 10)
            {
                byte[] header = new byte[10];
                fs.ReadExactly(header, 0, 10);
                if (header[0] == 'I' && header[1] == 'D' && header[2] == '3')
                {
                    int tagSize = ((header[6] & 0x7F) << 21) |
                                  ((header[7] & 0x7F) << 14) |
                                  ((header[8] & 0x7F) << 7) |
                                  (header[9] & 0x7F);

                    if (tagSize > 0 && tagSize < 1000000 && (fs.Position + tagSize) <= fs.Length)
                    {
                        byte[] tagData = new byte[tagSize];
                        fs.ReadExactly(tagData, 0, tagSize);
                        
                        string title = ExtractId3v2Frame(tagData, "TIT2");
                        string artist = ExtractId3v2Frame(tagData, "TPE1");
                        string album = ExtractId3v2Frame(tagData, "TALB");

                        if (!string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(artist))
                        {
                            return (
                                string.IsNullOrWhiteSpace(title) ? fallbackTitle : title.Trim(),
                                string.IsNullOrWhiteSpace(artist) ? fallbackArtist : artist.Trim(),
                                string.IsNullOrWhiteSpace(album) ? fallbackAlbum : album.Trim()
                            );
                        }
                    }
                }
            }

            // Try ID3v1 at end of MP3 (128 bytes)
            if (fs.Length > 128)
            {
                fs.Seek(-128, SeekOrigin.End);
                byte[] id3v1 = new byte[128];
                fs.ReadExactly(id3v1, 0, 128);

                if (id3v1[0] == 'T' && id3v1[1] == 'A' && id3v1[2] == 'G')
                {
                    string title = Encoding.Default.GetString(id3v1, 3, 30).Trim('\0', ' ');
                    string artist = Encoding.Default.GetString(id3v1, 33, 30).Trim('\0', ' ');
                    string album = Encoding.Default.GetString(id3v1, 63, 30).Trim('\0', ' ');

                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        return (
                            title,
                            string.IsNullOrWhiteSpace(artist) ? fallbackArtist : artist,
                            string.IsNullOrWhiteSpace(album) ? fallbackAlbum : album
                        );
                    }
                }
            }
        }
        catch
        {
            // Ignore parsing errors, return filename
        }

        // Try splitting "Artist - Title.mp3" from filename
        if (fallbackTitle.Contains(" - "))
        {
            var parts = fallbackTitle.Split(new[] { " - " }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                return (parts[1].Trim(), parts[0].Trim(), fallbackAlbum);
            }
        }

        return (fallbackTitle, fallbackArtist, fallbackAlbum);
    }

    private static string ExtractId3v2Frame(byte[] data, string frameId)
    {
        byte[] target = Encoding.ASCII.GetBytes(frameId);
        for (int i = 0; i <= data.Length - 10; i++)
        {
            if (data[i] == target[0] && data[i + 1] == target[1] && data[i + 2] == target[2] && data[i + 3] == target[3])
            {
                int frameSize = (data[i + 4] << 24) | (data[i + 5] << 16) | (data[i + 6] << 8) | data[i + 7];
                // In some versions syncsafe integer
                if (frameSize > 0 && frameSize <= 500 && (i + 10 + frameSize) <= data.Length)
                {
                    int encodingByte = data[i + 10];
                    int contentOffset = i + 11;
                    int contentLength = frameSize - 1;
                    if (contentLength > 0)
                    {
                        try
                        {
                            return encodingByte switch
                            {
                                1 => Encoding.Unicode.GetString(data, contentOffset, contentLength).Trim('\0', ' '),
                                2 => Encoding.BigEndianUnicode.GetString(data, contentOffset, contentLength).Trim('\0', ' '),
                                3 => Encoding.UTF8.GetString(data, contentOffset, contentLength).Trim('\0', ' '),
                                _ => Encoding.Default.GetString(data, contentOffset, contentLength).Trim('\0', ' ')
                            };
                        }
                        catch { }
                    }
                }
            }
        }
        return "";
    }
}
