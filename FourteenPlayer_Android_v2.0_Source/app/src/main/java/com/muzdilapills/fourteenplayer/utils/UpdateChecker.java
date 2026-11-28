package com.muzdilapills.fourteenplayer.utils;

import android.os.Handler;
import android.os.Looper;
import org.json.JSONArray;
import org.json.JSONObject;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.Locale;

public class UpdateChecker {

    public static final String GITHUB_API_URL = "https://api.github.com/repos/muzdilapills/FourteenPlayer/releases?per_page=30";
    public static final String GITHUB_RELEASES_PAGE = "https://github.com/muzdilapills/FourteenPlayer/releases";

    public enum State {
        CHECKING,
        UP_TO_DATE,
        UPDATE_AVAILABLE,
        ERROR
    }

    public static class UpdateInfo {
        public final String latestTag;
        public final String apkName;
        public final String downloadUrl;
        public final String htmlUrl;
        public final String releaseNotes;
        public final boolean isNewer;

        public UpdateInfo(String latestTag, String apkName, String downloadUrl, String htmlUrl, String releaseNotes, boolean isNewer) {
            this.latestTag = latestTag;
            this.apkName = apkName;
            this.downloadUrl = downloadUrl;
            this.htmlUrl = htmlUrl;
            this.releaseNotes = releaseNotes;
            this.isNewer = isNewer;
        }
    }

    public interface UpdateCheckCallback {
        void onStatusChanged(State state, UpdateInfo info, String message);
    }

    public static void checkForUpdatesAsync(String currentVersion, UpdateCheckCallback callback) {
        Handler mainHandler = new Handler(Looper.getMainLooper());
        mainHandler.post(() -> {
            if (callback != null) {
                callback.onStatusChanged(State.CHECKING, null, "Проверка обновления");
            }
        });

        new Thread(() -> {
            HttpURLConnection conn = null;
            try {
                URL url = new URL(GITHUB_API_URL);
                conn = (HttpURLConnection) url.openConnection();
                conn.setRequestMethod("GET");
                conn.setConnectTimeout(8000);
                conn.setReadTimeout(8000);
                conn.setRequestProperty("User-Agent", "FourteenPlayer-Android");
                conn.setRequestProperty("Accept", "application/vnd.github.v3+json");

                int code = conn.getResponseCode();
                if (code == 200) {
                    BufferedReader reader = new BufferedReader(new InputStreamReader(conn.getInputStream()));
                    StringBuilder sb = new StringBuilder();
                    String line;
                    while ((line = reader.readLine()) != null) {
                        sb.append(line);
                    }
                    reader.close();

                    JSONArray releases = new JSONArray(sb.toString());
                    UpdateInfo bestAndroidRelease = findLatestApkRelease(releases, currentVersion);

                    mainHandler.post(() -> {
                        if (callback != null) {
                            if (bestAndroidRelease != null && bestAndroidRelease.isNewer) {
                                callback.onStatusChanged(State.UPDATE_AVAILABLE, bestAndroidRelease, "Вышло обновление!");
                            } else {
                                callback.onStatusChanged(State.UP_TO_DATE, bestAndroidRelease, "Все класс, у вас новая версия");
                            }
                        }
                    });
                } else {
                    mainHandler.post(() -> {
                        if (callback != null) {
                            callback.onStatusChanged(State.ERROR, null, "Что-то пошло не так");
                        }
                    });
                }
            } catch (Exception e) {
                e.printStackTrace();
                mainHandler.post(() -> {
                    if (callback != null) {
                        callback.onStatusChanged(State.ERROR, null, "Что-то пошло не так");
                    }
                });
            } finally {
                if (conn != null) {
                    conn.disconnect();
                }
            }
        }).start();
    }

    private static UpdateInfo findLatestApkRelease(JSONArray releases, String currentVersion) {
        UpdateInfo best = null;
        for (int i = 0; i < releases.length(); i++) {
            JSONObject release = releases.optJSONObject(i);
            if (release == null || release.optBoolean("draft", false)) {
                continue;
            }

            // Only releases containing at least one .apk asset count as Android releases
            JSONArray assets = release.optJSONArray("assets");
            if (assets == null || assets.length() == 0) {
                continue;
            }

            String apkName = null;
            String apkDownloadUrl = null;
            for (int j = 0; j < assets.length(); j++) {
                JSONObject asset = assets.optJSONObject(j);
                if (asset == null) continue;
                String name = asset.optString("name", "");
                if (name.toLowerCase(Locale.ROOT).endsWith(".apk")) {
                    apkName = name;
                    apkDownloadUrl = asset.optString("browser_download_url", "");
                    break;
                }
            }

            if (apkName == null) {
                continue; // Windows release (.exe / .zip) - ignore
            }

            String tagName = release.optString("tag_name", "");
            String htmlUrl = release.optString("html_url", GITHUB_RELEASES_PAGE);
            String body = release.optString("body", "");
            String effectiveUrl = (apkDownloadUrl != null && !apkDownloadUrl.isEmpty()) ? apkDownloadUrl : htmlUrl;

            if (best == null || compareVersions(tagName, best.latestTag) > 0) {
                boolean isNewer = isVersionNewer(tagName, currentVersion);
                best = new UpdateInfo(tagName, apkName, effectiveUrl, htmlUrl, body, isNewer);
            }
        }
        return best;
    }

    public static String normalizeVersion(String raw) {
        if (raw == null) return "";
        String clean = raw.trim().toLowerCase(Locale.ROOT);
        clean = clean.replaceFirst("^(android[-_]?v?|a|v)", "");
        return clean;
    }

    public static boolean isVersionNewer(String remoteTag, String currentVersion) {
        return compareVersions(remoteTag, currentVersion) > 0;
    }

    public static int compareVersions(String versionA, String versionB) {
        String cleanA = normalizeVersion(versionA);
        String cleanB = normalizeVersion(versionB);
        if (cleanA.isEmpty() && cleanB.isEmpty()) return 0;
        if (cleanA.isEmpty()) return -1;
        if (cleanB.isEmpty()) return 1;

        try {
            String[] aParts = cleanA.split("[.-]");
            String[] bParts = cleanB.split("[.-]");
            int len = Math.max(aParts.length, bParts.length);

            for (int i = 0; i < len; i++) {
                int aVal = i < aParts.length ? parseNumber(aParts[i]) : 0;
                int bVal = i < bParts.length ? parseNumber(bParts[i]) : 0;
                if (aVal > bVal) return 1;
                if (aVal < bVal) return -1;
            }
        } catch (Exception e) {
            return cleanA.compareToIgnoreCase(cleanB);
        }
        return 0;
    }

    private static int parseNumber(String s) {
        try {
            String digits = s.replaceAll("[^0-9]", "");
            return digits.isEmpty() ? 0 : Integer.parseInt(digits);
        } catch (Exception e) {
            return 0;
        }
    }
}
