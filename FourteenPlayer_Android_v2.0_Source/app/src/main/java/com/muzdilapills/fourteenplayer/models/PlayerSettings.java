package com.muzdilapills.fourteenplayer.models;

import android.content.Context;
import android.content.SharedPreferences;
import org.json.JSONArray;
import org.json.JSONObject;
import java.util.ArrayList;
import java.util.List;

public class PlayerSettings {
    private static final String PREF_NAME = "fourteen_player_settings";
    private static final String KEY_SETTINGS_JSON = "settings_json";

    private float volume = 0.7f;
    private boolean isMuted = false;
    private boolean isShuffle = false;
    private int repeatMode = 1; // 0: Off, 1: Repeat List, 2: Repeat Track
    private int lastTrackIndex = 0;
    private String nickname = "";
    private String customCoverUri = "";
    private String playerIconStyle = "emerald";
    private String launcherIconStyle = "emerald";
    private boolean enablePlaylists = true;
    private boolean showPerfStats = true;
    private String activePlaylistName = "Добавленное";
    private List<PlaylistModel> playlists = new ArrayList<>();
    private List<TrackItem> addedTracks = new ArrayList<>();

    public PlayerSettings() {}

    public float getVolume() { return volume; }
    public void setVolume(float volume) { this.volume = volume; }

    public boolean isMuted() { return isMuted; }
    public void setMuted(boolean muted) { isMuted = muted; }

    public boolean isShuffle() { return isShuffle; }
    public void setShuffle(boolean shuffle) { isShuffle = shuffle; }

    public int getRepeatMode() { return repeatMode; }
    public void setRepeatMode(int repeatMode) { this.repeatMode = repeatMode; }

    public int getLastTrackIndex() { return lastTrackIndex; }
    public void setLastTrackIndex(int lastTrackIndex) { this.lastTrackIndex = lastTrackIndex; }

    public String getNickname() { return nickname; }
    public void setNickname(String nickname) { this.nickname = nickname; }
    public boolean isRegistered() { return nickname != null && !nickname.trim().isEmpty(); }

    public String getCustomCoverUri() { return customCoverUri; }
    public void setCustomCoverUri(String customCoverUri) { this.customCoverUri = customCoverUri; }

    public String getPlayerIconStyle() { return playerIconStyle; }
    public void setPlayerIconStyle(String playerIconStyle) { this.playerIconStyle = playerIconStyle; }

    public String getLauncherIconStyle() { return launcherIconStyle; }
    public void setLauncherIconStyle(String launcherIconStyle) { this.launcherIconStyle = launcherIconStyle; }

    public boolean isEnablePlaylists() { return enablePlaylists; }
    public void setEnablePlaylists(boolean enablePlaylists) { this.enablePlaylists = enablePlaylists; }

    public boolean isShowPerfStats() { return showPerfStats; }
    public void setShowPerfStats(boolean showPerfStats) { this.showPerfStats = showPerfStats; }

    public String getActivePlaylistName() { return activePlaylistName; }
    public void setActivePlaylistName(String activePlaylistName) { this.activePlaylistName = activePlaylistName; }

    public List<PlaylistModel> getPlaylists() {
        if (playlists == null) playlists = new ArrayList<>();
        return playlists;
    }
    public void setPlaylists(List<PlaylistModel> playlists) { this.playlists = playlists; }

    public List<TrackItem> getAddedTracks() {
        if (addedTracks == null) addedTracks = new ArrayList<>();
        return addedTracks;
    }
    public void setAddedTracks(List<TrackItem> addedTracks) { this.addedTracks = addedTracks; }

    public void save(Context context) {
        try {
            JSONObject json = new JSONObject();
            json.put("volume", (double) volume);
            json.put("isMuted", isMuted);
            json.put("isShuffle", isShuffle);
            json.put("repeatMode", repeatMode);
            json.put("lastTrackIndex", lastTrackIndex);
            json.put("nickname", nickname);
            json.put("customCoverUri", customCoverUri);
            json.put("playerIconStyle", playerIconStyle);
            json.put("launcherIconStyle", launcherIconStyle);
            json.put("enablePlaylists", enablePlaylists);
            json.put("showPerfStats", showPerfStats);
            json.put("activePlaylistName", activePlaylistName);

            // Serialize added tracks
            JSONArray addedArr = new JSONArray();
            for (TrackItem t : getAddedTracks()) {
                JSONObject tj = new JSONObject();
                tj.put("id", t.getId());
                tj.put("uriString", t.getUriString());
                tj.put("title", t.getTitle());
                tj.put("artist", t.getArtist());
                tj.put("album", t.getAlbum());
                tj.put("durationMs", t.getDurationMs());
                tj.put("formattedDuration", t.getFormattedDuration());
                tj.put("fileName", t.getFileName());
                addedArr.put(tj);
            }
            json.put("addedTracks", addedArr);

            // Serialize custom playlists
            JSONArray plArr = new JSONArray();
            for (PlaylistModel pl : getPlaylists()) {
                JSONObject plObj = new JSONObject();
                plObj.put("id", pl.getId());
                plObj.put("name", pl.getName());
                JSONArray plTracks = new JSONArray();
                for (TrackItem t : pl.getTracks()) {
                    JSONObject tj = new JSONObject();
                    tj.put("id", t.getId());
                    tj.put("uriString", t.getUriString());
                    tj.put("title", t.getTitle());
                    tj.put("artist", t.getArtist());
                    tj.put("album", t.getAlbum());
                    tj.put("durationMs", t.getDurationMs());
                    tj.put("formattedDuration", t.getFormattedDuration());
                    tj.put("fileName", t.getFileName());
                    plTracks.put(tj);
                }
                plObj.put("tracks", plTracks);
                plArr.put(plObj);
            }
            json.put("playlists", plArr);

            SharedPreferences sp = context.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE);
            sp.edit().putString(KEY_SETTINGS_JSON, json.toString()).apply();
        } catch (Exception e) {
            e.printStackTrace();
        }
    }

    public static PlayerSettings load(Context context) {
        PlayerSettings settings = new PlayerSettings();
        try {
            SharedPreferences sp = context.getSharedPreferences(PREF_NAME, Context.MODE_PRIVATE);
            String raw = sp.getString(KEY_SETTINGS_JSON, null);
            if (raw != null) {
                JSONObject json = new JSONObject(raw);
                settings.volume = (float) json.optDouble("volume", 0.7);
                settings.isMuted = json.optBoolean("isMuted", false);
                settings.isShuffle = json.optBoolean("isShuffle", false);
                settings.repeatMode = json.optInt("repeatMode", 1);
                settings.lastTrackIndex = json.optInt("lastTrackIndex", 0);
                settings.nickname = json.optString("nickname", "");
                settings.customCoverUri = json.optString("customCoverUri", "");
                settings.playerIconStyle = json.optString("playerIconStyle", "emerald");
                settings.launcherIconStyle = json.optString("launcherIconStyle", "emerald");
                settings.enablePlaylists = json.optBoolean("enablePlaylists", true);
                settings.showPerfStats = json.optBoolean("showPerfStats", true);
                settings.activePlaylistName = json.optString("activePlaylistName", "Добавленное");

                JSONArray addedArr = json.optJSONArray("addedTracks");
                if (addedArr != null) {
                    for (int i = 0; i < addedArr.length(); i++) {
                        JSONObject tj = addedArr.getJSONObject(i);
                        TrackItem t = new TrackItem(
                                tj.optString("uriString"),
                                tj.optString("title"),
                                tj.optString("artist"),
                                tj.optString("album"),
                                tj.optLong("durationMs"),
                                tj.optString("formattedDuration"),
                                tj.optString("fileName")
                        );
                        t.setId(tj.optString("id", t.getId()));
                        settings.addedTracks.add(t);
                    }
                }

                JSONArray plArr = json.optJSONArray("playlists");
                if (plArr != null) {
                    for (int i = 0; i < plArr.length(); i++) {
                        JSONObject plObj = plArr.getJSONObject(i);
                        PlaylistModel pl = new PlaylistModel(plObj.optString("name"));
                        pl.setId(plObj.optString("id", pl.getId()));
                        JSONArray plTracks = plObj.optJSONArray("tracks");
                        if (plTracks != null) {
                            for (int j = 0; j < plTracks.length(); j++) {
                                JSONObject tj = plTracks.getJSONObject(j);
                                TrackItem t = new TrackItem(
                                        tj.optString("uriString"),
                                        tj.optString("title"),
                                        tj.optString("artist"),
                                        tj.optString("album"),
                                        tj.optLong("durationMs"),
                                        tj.optString("formattedDuration"),
                                        tj.optString("fileName")
                                );
                                t.setId(tj.optString("id", t.getId()));
                                pl.getTracks().add(t);
                            }
                        }
                        settings.playlists.add(pl);
                    }
                }
            }
        } catch (Exception e) {
            e.printStackTrace();
        }
        return settings;
    }
}
