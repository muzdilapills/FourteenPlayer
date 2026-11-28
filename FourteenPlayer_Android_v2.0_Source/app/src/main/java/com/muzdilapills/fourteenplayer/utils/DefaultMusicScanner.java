package com.muzdilapills.fourteenplayer.utils;

import android.content.ContentUris;
import android.content.Context;
import android.database.Cursor;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;
import com.muzdilapills.fourteenplayer.models.TrackItem;
import java.io.File;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

public class DefaultMusicScanner {

    public interface ScanCallback {
        void onScanComplete(List<TrackItem> tracks);
    }

    public static void scanDefaultMusicAsync(Context context, ScanCallback callback) {
        new Thread(() -> {
            List<TrackItem> tracks = scanDefaultMusicSync(context);
            if (callback != null) {
                callback.onScanComplete(tracks);
            }
        }).start();
    }

    public static List<TrackItem> scanDefaultMusicSync(Context context) {
        List<TrackItem> tracks = new ArrayList<>();
        Set<String> seenPaths = new HashSet<>();

        // 1. Scan Android System MediaStore (Default Music Collection)
        try {
            Uri collection = Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q
                    ? MediaStore.Audio.Media.getContentUri(MediaStore.VOLUME_EXTERNAL)
                    : MediaStore.Audio.Media.EXTERNAL_CONTENT_URI;

            String[] projection = new String[] {
                    MediaStore.Audio.Media._ID,
                    MediaStore.Audio.Media.TITLE,
                    MediaStore.Audio.Media.ARTIST,
                    MediaStore.Audio.Media.ALBUM,
                    MediaStore.Audio.Media.DURATION,
                    MediaStore.Audio.Media.DATA
            };

            String selection = MediaStore.Audio.Media.IS_MUSIC + " != 0";
            String sortOrder = MediaStore.Audio.Media.TITLE + " ASC";

            try (Cursor cursor = context.getContentResolver().query(collection, projection, selection, null, sortOrder)) {
                if (cursor != null) {
                    int idCol = cursor.getColumnIndexOrThrow(MediaStore.Audio.Media._ID);
                    int titleCol = cursor.getColumnIndexOrThrow(MediaStore.Audio.Media.TITLE);
                    int artistCol = cursor.getColumnIndexOrThrow(MediaStore.Audio.Media.ARTIST);
                    int albumCol = cursor.getColumnIndexOrThrow(MediaStore.Audio.Media.ALBUM);
                    int durCol = cursor.getColumnIndexOrThrow(MediaStore.Audio.Media.DURATION);
                    int dataCol = cursor.getColumnIndex(MediaStore.Audio.Media.DATA);

                    while (cursor.moveToNext()) {
                        long id = cursor.getLong(idCol);
                        String title = cursor.getString(titleCol);
                        String artist = cursor.getString(artistCol);
                        String album = cursor.getString(albumCol);
                        long duration = cursor.getLong(durCol);
                        String data = dataCol >= 0 ? cursor.getString(dataCol) : null;

                        Uri contentUri = ContentUris.withAppendedId(MediaStore.Audio.Media.EXTERNAL_CONTENT_URI, id);

                        if (artist == null || artist.equalsIgnoreCase("<unknown>")) {
                            artist = "Неизвестный исполнитель";
                        }
                        if (title == null || title.trim().isEmpty()) {
                            title = "Трек " + (tracks.size() + 1);
                        }
                        if (album == null || album.equalsIgnoreCase("<unknown>")) {
                            album = "FourteenPlayer";
                        }

                        String trackKey = (data != null ? data : contentUri.toString()).toLowerCase();
                        if (!seenPaths.contains(trackKey)) {
                            seenPaths.add(trackKey);
                            TrackItem item = new TrackItem(title, artist, album, duration, contentUri, data != null ? data : contentUri.toString());
                            tracks.add(item);
                        }
                    }
                }
            }
        } catch (Exception e) {
            e.printStackTrace();
        }

        // 2. Scan standard public Music directory if any files are missing in MediaStore
        try {
            File musicDir = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_MUSIC);
            if (musicDir != null && musicDir.exists() && musicDir.isDirectory()) {
                scanLocalDirectory(context, musicDir, tracks, seenPaths);
            }
        } catch (Exception e) {
            e.printStackTrace();
        }

        return tracks;
    }

    private static void scanLocalDirectory(Context context, File dir, List<TrackItem> tracks, Set<String> seenPaths) {
        File[] files = dir.listFiles();
        if (files == null) return;

        for (File f : files) {
            if (f.isDirectory() && !f.getName().startsWith(".")) {
                scanLocalDirectory(context, f, tracks, seenPaths);
            } else if (f.isFile() && isAudioFile(f.getName())) {
                String pathKey = f.getAbsolutePath().toLowerCase();
                if (!seenPaths.contains(pathKey)) {
                    seenPaths.add(pathKey);
                    Uri fileUri = Uri.fromFile(f);
                    TrackItem item = MetadataHelper.extractMetadata(context, fileUri);
                    if (item.getTitle() == null || item.getTitle().isEmpty()) {
                        item.setTitle(f.getName());
                    }
                    tracks.add(item);
                }
            }
        }
    }

    private static boolean isAudioFile(String name) {
        if (name == null) return false;
        String lower = name.toLowerCase();
        return lower.endsWith(".mp3") || lower.endsWith(".flac") || lower.endsWith(".wav")
                || lower.endsWith(".m4a") || lower.endsWith(".ogg") || lower.endsWith(".aac")
                || lower.endsWith(".opus");
    }
}
