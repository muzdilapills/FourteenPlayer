package com.muzdilapills.fourteenplayer.models;

import java.io.Serializable;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

public class PlaylistModel implements Serializable {
    private String id;
    private String name;
    private List<TrackItem> tracks;

    public PlaylistModel() {
        this.id = UUID.randomUUID().toString();
        this.tracks = new ArrayList<>();
    }

    public PlaylistModel(String name) {
        this.id = UUID.randomUUID().toString();
        this.name = name;
        this.tracks = new ArrayList<>();
    }

    public String getId() { return id; }
    public void setId(String id) { this.id = id; }

    public String getName() { return name; }
    public void setName(String name) { this.name = name; }

    public List<TrackItem> getTracks() {
        if (tracks == null) tracks = new ArrayList<>();
        return tracks;
    }
    public void setTracks(List<TrackItem> tracks) { this.tracks = tracks; }
}
