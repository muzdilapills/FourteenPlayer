package com.muzdilapills.fourteenplayer.models;

import android.net.Uri;
import java.io.Serializable;
import java.util.UUID;

public class TrackItem implements Serializable {
    private String id;
    private String uriString;
    private String title;
    private String artist;
    private String album;
    private long durationMs;
    private String formattedDuration;
    private String fileName;

    public TrackItem() {
        this.id = UUID.randomUUID().toString();
    }

    public TrackItem(String uriString, String title, String artist, String album, long durationMs, String formattedDuration, String fileName) {
        this.id = UUID.randomUUID().toString();
        this.uriString = uriString;
        this.title = (title != null && !title.trim().isEmpty()) ? title : fileName;
        this.artist = (artist != null && !artist.trim().isEmpty()) ? artist : "Неизвестный исполнитель";
        this.album = (album != null && !album.trim().isEmpty()) ? album : "Неизвестный альбом";
        this.durationMs = durationMs;
        this.formattedDuration = formattedDuration;
        this.fileName = fileName;
    }

    public TrackItem(String title, String artist, String album, long durationMs, Uri uri, String filePath) {
        this.id = UUID.randomUUID().toString();
        this.uriString = uri != null ? uri.toString() : filePath;
        this.title = (title != null && !title.trim().isEmpty()) ? title : (filePath != null ? filePath : "Трек");
        this.artist = (artist != null && !artist.trim().isEmpty()) ? artist : "Неизвестный исполнитель";
        this.album = (album != null && !album.trim().isEmpty()) ? album : "Неизвестный альбом";
        this.durationMs = durationMs;
        this.formattedDuration = com.muzdilapills.fourteenplayer.utils.MetadataHelper.formatDuration(durationMs);
        this.fileName = filePath;
    }

    public String getFilePath() {
        return fileName != null ? fileName : uriString;
    }

    public String getId() { return id; }
    public void setId(String id) { this.id = id; }

    public String getUriString() { return uriString; }
    public void setUriString(String uriString) { this.uriString = uriString; }
    public Uri getUri() { return uriString != null ? Uri.parse(uriString) : null; }

    public String getTitle() { return title; }
    public void setTitle(String title) { this.title = title; }

    public String getArtist() { return artist; }
    public void setArtist(String artist) { this.artist = artist; }

    public String getAlbum() { return album; }
    public void setAlbum(String album) { this.album = album; }

    public long getDurationMs() { return durationMs; }
    public void setDurationMs(long durationMs) { this.durationMs = durationMs; }

    public String getFormattedDuration() { return formattedDuration; }
    public void setFormattedDuration(String formattedDuration) { this.formattedDuration = formattedDuration; }

    public String getFileName() { return fileName; }
    public void setFileName(String fileName) { this.fileName = fileName; }

    public boolean matches(String query) {
        if (query == null || query.trim().isEmpty()) return true;
        String q = query.toLowerCase().trim();
        return (title != null && title.toLowerCase().contains(q))
                || (artist != null && artist.toLowerCase().contains(q))
                || (album != null && album.toLowerCase().contains(q))
                || (fileName != null && fileName.toLowerCase().contains(q));
    }
}
