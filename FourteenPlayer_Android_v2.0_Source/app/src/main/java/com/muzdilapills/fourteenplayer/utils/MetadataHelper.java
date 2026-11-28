package com.muzdilapills.fourteenplayer.utils;

import android.content.Context;
import android.database.Cursor;
import android.media.MediaMetadataRetriever;
import android.net.Uri;
import android.provider.OpenableColumns;
import com.muzdilapills.fourteenplayer.models.TrackItem;
import java.util.Locale;

public class MetadataHelper {

    public static TrackItem extractMetadata(Context context, Uri uri) {
        String fileName = getFileName(context, uri);
        String title = null;
        String artist = null;
        String album = null;
        long durationMs = 0;

        MediaMetadataRetriever mmr = new MediaMetadataRetriever();
        try {
            mmr.setDataSource(context, uri);
            title = mmr.extractMetadata(MediaMetadataRetriever.METADATA_KEY_TITLE);
            artist = mmr.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ARTIST);
            album = mmr.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ALBUM);
            String durStr = mmr.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION);
            if (durStr != null) {
                try {
                    durationMs = Long.parseLong(durStr);
                } catch (NumberFormatException ignored) {}
            }
        } catch (Exception e) {
            e.printStackTrace();
        } finally {
            try {
                mmr.release();
            } catch (Exception ignored) {}
        }

        if (title == null || title.trim().isEmpty()) {
            title = stripExtension(fileName);
        }
        if (artist == null || artist.trim().isEmpty()) {
            artist = "Неизвестный исполнитель";
        }
        if (album == null || album.trim().isEmpty()) {
            album = "Неизвестный альбом";
        }

        String formattedDuration = formatDuration(durationMs);
        return new TrackItem(uri.toString(), title, artist, album, durationMs, formattedDuration, fileName);
    }

    public static byte[] extractEmbeddedPicture(Context context, Uri uri) {
        MediaMetadataRetriever mmr = new MediaMetadataRetriever();
        try {
            mmr.setDataSource(context, uri);
            return mmr.getEmbeddedPicture();
        } catch (Exception e) {
            return null;
        } finally {
            try {
                mmr.release();
            } catch (Exception ignored) {}
        }
    }

    public static String formatDuration(long ms) {
        if (ms <= 0) return "0:00";
        long totalSeconds = ms / 1000;
        long hours = totalSeconds / 3600;
        long minutes = (totalSeconds % 3600) / 60;
        long seconds = totalSeconds % 60;

        if (hours > 0) {
            return String.format(Locale.getDefault(), "%d:%02d:%02d", hours, minutes, seconds);
        } else {
            return String.format(Locale.getDefault(), "%d:%02d", minutes, seconds);
        }
    }

    public static String getFileName(Context context, Uri uri) {
        String result = null;
        if ("content".equals(uri.getScheme())) {
            try (Cursor cursor = context.getContentResolver().query(uri, null, null, null, null)) {
                if (cursor != null && cursor.moveToFirst()) {
                    int nameIndex = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                    if (nameIndex != -1) {
                        result = cursor.getString(nameIndex);
                    }
                }
            } catch (Exception ignored) {}
        }
        if (result == null) {
            result = uri.getLastPathSegment();
        }
        if (result == null) {
            result = "track.mp3";
        }
        return result;
    }

    public static String stripExtension(String fileName) {
        if (fileName == null) return "Unknown Track";
        int lastDot = fileName.lastIndexOf('.');
        if (lastDot > 0) {
            return fileName.substring(0, lastDot);
        }
        return fileName;
    }
}
