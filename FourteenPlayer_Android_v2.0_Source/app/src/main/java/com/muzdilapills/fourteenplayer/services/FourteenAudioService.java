package com.muzdilapills.fourteenplayer.services;

import android.app.Notification;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.media.AudioAttributes;
import android.media.AudioFocusRequest;
import android.media.AudioManager;
import android.media.MediaPlayer;
import android.net.Uri;
import android.os.Binder;
import android.os.Build;
import android.os.IBinder;
import android.support.v4.media.MediaMetadataCompat;
import android.support.v4.media.session.MediaSessionCompat;
import android.support.v4.media.session.PlaybackStateCompat;
import androidx.core.app.NotificationCompat;
import com.muzdilapills.fourteenplayer.FourteenApp;
import com.muzdilapills.fourteenplayer.MainActivity;
import com.muzdilapills.fourteenplayer.R;
import com.muzdilapills.fourteenplayer.models.PlayerSettings;
import com.muzdilapills.fourteenplayer.models.TrackItem;
import com.muzdilapills.fourteenplayer.utils.IconAliasManager;
import com.muzdilapills.fourteenplayer.utils.MetadataHelper;
import com.muzdilapills.fourteenplayer.widget.FourteenAppWidgetProvider;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Random;

public class FourteenAudioService extends Service implements
        MediaPlayer.OnCompletionListener,
        MediaPlayer.OnErrorListener,
        MediaPlayer.OnPreparedListener,
        AudioManager.OnAudioFocusChangeListener {

    public static final String ACTION_PLAY = "com.muzdilapills.fourteenplayer.ACTION_PLAY";
    public static final String ACTION_PAUSE = "com.muzdilapills.fourteenplayer.ACTION_PAUSE";
    public static final String ACTION_TOGGLE = "com.muzdilapills.fourteenplayer.ACTION_TOGGLE";
    public static final String ACTION_PREV = "com.muzdilapills.fourteenplayer.ACTION_PREV";
    public static final String ACTION_NEXT = "com.muzdilapills.fourteenplayer.ACTION_NEXT";
    public static final String ACTION_STOP = "com.muzdilapills.fourteenplayer.ACTION_STOP";
    public static final String ACTION_SEEK = "com.muzdilapills.fourteenplayer.ACTION_SEEK";
    public static final String EXTRA_SEEK_MS = "extra_seek_ms";

    public static final int NOTIFICATION_ID = 1414;

    public interface PlaybackCallback {
        void onTrackChanged(TrackItem track, int index);
        void onPlaybackStateChanged(boolean isPlaying);
        void onProgressUpdate(int currentMs, int totalMs);
    }

    private final IBinder mBinder = new LocalBinder();
    private MediaPlayer mMediaPlayer;
    private MediaSessionCompat mMediaSession;
    private AudioManager mAudioManager;
    private AudioFocusRequest mFocusRequest;

    private final List<TrackItem> mPlaylist = new ArrayList<>();
    private final List<Integer> mShuffleOrder = new ArrayList<>();
    private int mCurrentIndex = -1;
    private int mShuffleIndex = -1;
    private boolean mIsPrepared = false;
    private PlaybackCallback mCallback;

    public class LocalBinder extends Binder {
        public FourteenAudioService getService() {
            return FourteenAudioService.this;
        }
    }

    @Override
    public void onCreate() {
        super.onCreate();
        mAudioManager = (AudioManager) getSystemService(Context.AUDIO_SERVICE);
        initMediaSession();
    }

    public void setCallback(PlaybackCallback callback) {
        this.mCallback = callback;
    }

    private void initMediaSession() {
        mMediaSession = new MediaSessionCompat(this, "FourteenPlayerSession");
        mMediaSession.setCallback(new MediaSessionCompat.Callback() {
            @Override
            public void onPlay() { resume(); }
            @Override
            public void onPause() { pause(); }
            @Override
            public void onSkipToNext() { playNext(); }
            @Override
            public void onSkipToPrevious() { playPrev(); }
            @Override
            public void onStop() { stop(); }
            @Override
            public void onSeekTo(long pos) { seekTo((int) pos); }
        });
        mMediaSession.setActive(true);
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        if (intent != null && intent.getAction() != null) {
            String action = intent.getAction();
            switch (action) {
                case ACTION_TOGGLE:
                    togglePlayPause();
                    break;
                case ACTION_PLAY:
                    resume();
                    break;
                case ACTION_PAUSE:
                    pause();
                    break;
                case ACTION_NEXT:
                    playNext();
                    break;
                case ACTION_PREV:
                    playPrev();
                    break;
                case ACTION_STOP:
                    stop();
                    break;
                case ACTION_SEEK:
                    int pos = intent.getIntExtra(EXTRA_SEEK_MS, 0);
                    seekTo(pos);
                    break;
            }
        }
        return START_NOT_STICKY;
    }

    public void setPlaylist(List<TrackItem> tracks, int startIndex) {
        mPlaylist.clear();
        if (tracks != null) {
            mPlaylist.addAll(tracks);
        }
        rebuildShuffleOrder();
        if (startIndex >= 0 && startIndex < mPlaylist.size()) {
            playTrackAtIndex(startIndex);
        }
    }

    public List<TrackItem> getPlaylist() {
        return mPlaylist;
    }

    public TrackItem getCurrentTrack() {
        if (mCurrentIndex >= 0 && mCurrentIndex < mPlaylist.size()) {
            return mPlaylist.get(mCurrentIndex);
        }
        return null;
    }

    public int getCurrentIndex() {
        return mCurrentIndex;
    }

    public void playTrackAtIndex(int index) {
        if (index < 0 || index >= mPlaylist.size()) return;
        mCurrentIndex = index;
        TrackItem track = mPlaylist.get(index);

        releaseMediaPlayer();
        requestAudioFocus();

        try {
            mMediaPlayer = new MediaPlayer();
            mMediaPlayer.setAudioAttributes(new AudioAttributes.Builder()
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .build());
            mMediaPlayer.setDataSource(this, track.getUri());
            mMediaPlayer.setOnPreparedListener(this);
            mMediaPlayer.setOnCompletionListener(this);
            mMediaPlayer.setOnErrorListener(this);
            applyVolume();
            mMediaPlayer.prepareAsync();
        } catch (Exception e) {
            e.printStackTrace();
        }

        updateNotification();
        updateMediaSessionMetadata(track);
        if (mCallback != null) {
            mCallback.onTrackChanged(track, mCurrentIndex);
        }

        FourteenAppWidgetProvider.updateAllWidgets(this, track, isPlaying());
    }

    public void togglePlayPause() {
        if (isPlaying()) {
            pause();
        } else {
            resume();
        }
    }

    public void resume() {
        if (mMediaPlayer != null && mIsPrepared) {
            requestAudioFocus();
            mMediaPlayer.start();
            updateMediaSessionPlaybackState(PlaybackStateCompat.STATE_PLAYING);
            updateNotification();
            if (mCallback != null) mCallback.onPlaybackStateChanged(true);
            FourteenAppWidgetProvider.updateAllWidgets(this, getCurrentTrack(), true);
        } else if (mCurrentIndex >= 0 && mCurrentIndex < mPlaylist.size()) {
            playTrackAtIndex(mCurrentIndex);
        } else if (!mPlaylist.isEmpty()) {
            playTrackAtIndex(0);
        }
    }

    public void pause() {
        if (mMediaPlayer != null && mMediaPlayer.isPlaying()) {
            mMediaPlayer.pause();
            updateMediaSessionPlaybackState(PlaybackStateCompat.STATE_PAUSED);
            updateNotification();
            if (mCallback != null) mCallback.onPlaybackStateChanged(false);
            FourteenAppWidgetProvider.updateAllWidgets(this, getCurrentTrack(), false);
        }
    }

    public void stop() {
        if (mMediaPlayer != null) {
            mMediaPlayer.stop();
            mIsPrepared = false;
            updateMediaSessionPlaybackState(PlaybackStateCompat.STATE_STOPPED);
            if (mCallback != null) mCallback.onPlaybackStateChanged(false);
            FourteenAppWidgetProvider.updateAllWidgets(this, null, false);
        }
        stopForeground(true);
    }

    public void playNext() {
        if (mPlaylist.isEmpty()) return;
        PlayerSettings settings = FourteenApp.getInstance().getSettings();

        if (settings.isShuffle()) {
            if (mShuffleOrder.isEmpty()) rebuildShuffleOrder();
            mShuffleIndex = (mShuffleIndex + 1) % mShuffleOrder.size();
            playTrackAtIndex(mShuffleOrder.get(mShuffleIndex));
        } else {
            int nextIndex = mCurrentIndex + 1;
            if (nextIndex >= mPlaylist.size()) {
                if (settings.getRepeatMode() == 1) { // Repeat list
                    nextIndex = 0;
                } else if (settings.getRepeatMode() == 0) { // Off
                    stop();
                    return;
                }
            }
            playTrackAtIndex(nextIndex);
        }
    }

    public void playPrev() {
        if (mPlaylist.isEmpty()) return;
        // If current position > 3 seconds, replay current track from start
        if (getCurrentPosition() > 3000) {
            seekTo(0);
            return;
        }

        PlayerSettings settings = FourteenApp.getInstance().getSettings();
        if (settings.isShuffle()) {
            if (mShuffleOrder.isEmpty()) rebuildShuffleOrder();
            mShuffleIndex = (mShuffleIndex - 1 + mShuffleOrder.size()) % mShuffleOrder.size();
            playTrackAtIndex(mShuffleOrder.get(mShuffleIndex));
        } else {
            int prevIndex = mCurrentIndex - 1;
            if (prevIndex < 0) {
                prevIndex = mPlaylist.size() - 1;
            }
            playTrackAtIndex(prevIndex);
        }
    }

    public void seekTo(int ms) {
        if (mMediaPlayer != null && mIsPrepared) {
            mMediaPlayer.seekTo(ms);
            updateMediaSessionPlaybackState(isPlaying() ? PlaybackStateCompat.STATE_PLAYING : PlaybackStateCompat.STATE_PAUSED);
        }
    }

    public boolean isPlaying() {
        return mMediaPlayer != null && mIsPrepared && mMediaPlayer.isPlaying();
    }

    public int getCurrentPosition() {
        if (mMediaPlayer != null && mIsPrepared) {
            try {
                return mMediaPlayer.getCurrentPosition();
            } catch (Exception ignored) {}
        }
        return 0;
    }

    public int getDuration() {
        if (mMediaPlayer != null && mIsPrepared) {
            try {
                return mMediaPlayer.getDuration();
            } catch (Exception ignored) {}
        }
        return 0;
    }

    public void applyVolume() {
        if (mMediaPlayer == null) return;
        // System STREAM_MUSIC volume controls actual phone output loudness
        mMediaPlayer.setVolume(1.0f, 1.0f);
    }

    private void rebuildShuffleOrder() {
        mShuffleOrder.clear();
        for (int i = 0; i < mPlaylist.size(); i++) {
            mShuffleOrder.add(i);
        }
        Collections.shuffle(mShuffleOrder, new Random());
        mShuffleIndex = 0;
    }

    @Override
    public void onPrepared(MediaPlayer mp) {
        mIsPrepared = true;
        mp.start();
        updateMediaSessionPlaybackState(PlaybackStateCompat.STATE_PLAYING);
        updateNotification();
        if (mCallback != null) mCallback.onPlaybackStateChanged(true);
        FourteenAppWidgetProvider.updateAllWidgets(this, getCurrentTrack(), true);
    }

    @Override
    public void onCompletion(MediaPlayer mp) {
        PlayerSettings settings = FourteenApp.getInstance().getSettings();
        if (settings.getRepeatMode() == 2) { // Repeat single track
            seekTo(0);
            resume();
        } else {
            playNext();
        }
    }

    @Override
    public boolean onError(MediaPlayer mp, int what, int extra) {
        mIsPrepared = false;
        playNext();
        return true;
    }

    private void updateMediaSessionMetadata(TrackItem track) {
        if (mMediaSession == null || track == null) return;
        Bitmap coverBitmap = getTrackOrPlayerCover(track);

        MediaMetadataCompat.Builder builder = new MediaMetadataCompat.Builder()
                .putString(MediaMetadataCompat.METADATA_KEY_TITLE, track.getTitle())
                .putString(MediaMetadataCompat.METADATA_KEY_ARTIST, track.getArtist())
                .putString(MediaMetadataCompat.METADATA_KEY_ALBUM, track.getAlbum())
                .putLong(MediaMetadataCompat.METADATA_KEY_DURATION, track.getDurationMs());

        if (coverBitmap != null) {
            builder.putBitmap(MediaMetadataCompat.METADATA_KEY_ALBUM_ART, coverBitmap);
            builder.putBitmap(MediaMetadataCompat.METADATA_KEY_DISPLAY_ICON, coverBitmap);
        }
        mMediaSession.setMetadata(builder.build());
    }

    private void updateMediaSessionPlaybackState(int state) {
        if (mMediaSession == null) return;
        long actions = PlaybackStateCompat.ACTION_PLAY
                | PlaybackStateCompat.ACTION_PAUSE
                | PlaybackStateCompat.ACTION_SKIP_TO_NEXT
                | PlaybackStateCompat.ACTION_SKIP_TO_PREVIOUS
                | PlaybackStateCompat.ACTION_STOP
                | PlaybackStateCompat.ACTION_SEEK_TO;

        mMediaSession.setPlaybackState(new PlaybackStateCompat.Builder()
                .setActions(actions)
                .setState(state, getCurrentPosition(), 1.0f)
                .build());
    }

    private Bitmap getTrackOrPlayerCover(TrackItem track) {
        // First check embedded album art
        if (track != null && track.getUri() != null) {
            byte[] raw = MetadataHelper.extractEmbeddedPicture(this, track.getUri());
            if (raw != null && raw.length > 0) {
                try {
                    return BitmapFactory.decodeByteArray(raw, 0, raw.length);
                } catch (Exception ignored) {}
            }
        }

        // Custom chosen cover if any
        PlayerSettings settings = FourteenApp.getInstance().getSettings();
        if (settings.getCustomCoverUri() != null && !settings.getCustomCoverUri().isEmpty()) {
            try {
                return BitmapFactory.decodeStream(getContentResolver().openInputStream(Uri.parse(settings.getCustomCoverUri())));
            } catch (Exception ignored) {}
        }

        // Selected player style cover
        int resId = IconAliasManager.getCoverDrawable(settings.getPlayerIconStyle());
        return BitmapFactory.decodeResource(getResources(), resId);
    }

    private void updateNotification() {
        TrackItem track = getCurrentTrack();
        if (track == null) return;

        Intent contentIntent = new Intent(this, MainActivity.class);
        contentIntent.setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP);
        PendingIntent pContent = PendingIntent.getActivity(this, 0, contentIntent, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);

        PendingIntent pPrev = PendingIntent.getService(this, 1, new Intent(this, FourteenAudioService.class).setAction(ACTION_PREV), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        PendingIntent pToggle = PendingIntent.getService(this, 2, new Intent(this, FourteenAudioService.class).setAction(ACTION_TOGGLE), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        PendingIntent pNext = PendingIntent.getService(this, 3, new Intent(this, FourteenAudioService.class).setAction(ACTION_NEXT), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        PendingIntent pStop = PendingIntent.getService(this, 4, new Intent(this, FourteenAudioService.class).setAction(ACTION_STOP), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);

        Bitmap cover = getTrackOrPlayerCover(track);
        int playPauseIcon = isPlaying() ? android.R.drawable.ic_media_pause : android.R.drawable.ic_media_play;
        String playPauseTitle = isPlaying() ? "Пауза" : "Играть";

        NotificationCompat.Builder nb = new NotificationCompat.Builder(this, FourteenApp.CHANNEL_ID)
                .setSmallIcon(R.drawable.app_icon)
                .setContentTitle(track.getTitle())
                .setContentText(track.getArtist() + " • FourteenPlayer")
                .setSubText(track.getAlbum())
                .setLargeIcon(cover)
                .setContentIntent(pContent)
                .setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
                .setOngoing(isPlaying())
                .addAction(android.R.drawable.ic_media_previous, "Назад", pPrev)
                .addAction(playPauseIcon, playPauseTitle, pToggle)
                .addAction(android.R.drawable.ic_media_next, "Вперед", pNext)
                .addAction(android.R.drawable.ic_menu_close_clear_cancel, "Стоп", pStop)
                .setStyle(new androidx.media.app.NotificationCompat.MediaStyle()
                        .setMediaSession(mMediaSession.getSessionToken())
                        .setShowActionsInCompactView(0, 1, 2));

        Notification notification = nb.build();
        startForeground(NOTIFICATION_ID, notification);
    }

    private void requestAudioFocus() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            mFocusRequest = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN)
                    .setAudioAttributes(new AudioAttributes.Builder()
                            .setUsage(AudioAttributes.USAGE_MEDIA)
                            .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                            .build())
                    .setOnAudioFocusChangeListener(this)
                    .build();
            mAudioManager.requestAudioFocus(mFocusRequest);
        } else {
            mAudioManager.requestAudioFocus(this, AudioManager.STREAM_MUSIC, AudioManager.AUDIOFOCUS_GAIN);
        }
    }

    @Override
    public void onAudioFocusChange(int focusChange) {
        switch (focusChange) {
            case AudioManager.AUDIOFOCUS_LOSS:
            case AudioManager.AUDIOFOCUS_LOSS_TRANSIENT:
                pause();
                break;
            case AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK:
                if (mMediaPlayer != null) mMediaPlayer.setVolume(0.2f, 0.2f);
                break;
            case AudioManager.AUDIOFOCUS_GAIN:
                applyVolume();
                resume();
                break;
        }
    }

    private void releaseMediaPlayer() {
        if (mMediaPlayer != null) {
            try {
                mMediaPlayer.reset();
                mMediaPlayer.release();
            } catch (Exception ignored) {}
            mMediaPlayer = null;
            mIsPrepared = false;
        }
    }

    @Override
    public IBinder onBind(Intent intent) {
        return mBinder;
    }

    @Override
    public void onDestroy() {
        releaseMediaPlayer();
        if (mMediaSession != null) {
            mMediaSession.release();
        }
        super.onDestroy();
    }
}
