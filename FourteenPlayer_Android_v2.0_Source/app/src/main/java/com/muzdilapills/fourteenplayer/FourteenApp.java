package com.muzdilapills.fourteenplayer;

import android.app.Application;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.os.Build;
import com.muzdilapills.fourteenplayer.models.PlayerSettings;

public class FourteenApp extends Application {
    public static final String CHANNEL_ID = "fourteen_playback_channel";
    private static FourteenApp sInstance;
    private PlayerSettings mSettings;

    @Override
    public void onCreate() {
        super.onCreate();
        sInstance = this;
        mSettings = PlayerSettings.load(this);
        createNotificationChannel();
    }

    public static FourteenApp getInstance() {
        return sInstance;
    }

    public PlayerSettings getSettings() {
        if (mSettings == null) {
            mSettings = PlayerSettings.load(this);
        }
        return mSettings;
    }

    private void createNotificationChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            NotificationChannel channel = new NotificationChannel(
                    CHANNEL_ID,
                    getString(R.string.notification_channel_name),
                    NotificationManager.IMPORTANCE_LOW
            );
            channel.setDescription(getString(R.string.notification_channel_desc));
            channel.setShowBadge(false);
            channel.setLockscreenVisibility(android.app.Notification.VISIBILITY_PUBLIC);

            NotificationManager manager = getSystemService(NotificationManager.class);
            if (manager != null) {
                manager.createNotificationChannel(channel);
            }
        }
    }
}
