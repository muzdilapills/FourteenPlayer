package com.muzdilapills.fourteenplayer.widget;

import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.widget.RemoteViews;
import com.muzdilapills.fourteenplayer.FourteenApp;
import com.muzdilapills.fourteenplayer.MainActivity;
import com.muzdilapills.fourteenplayer.R;
import com.muzdilapills.fourteenplayer.models.PlayerSettings;
import com.muzdilapills.fourteenplayer.models.TrackItem;
import com.muzdilapills.fourteenplayer.services.FourteenAudioService;
import com.muzdilapills.fourteenplayer.utils.IconAliasManager;
import com.muzdilapills.fourteenplayer.utils.MetadataHelper;

public class FourteenAppWidgetProvider extends AppWidgetProvider {

    public static final String ACTION_UPDATE_WIDGET = "com.muzdilapills.fourteenplayer.UPDATE_WIDGET";

    @Override
    public void onUpdate(Context context, AppWidgetManager appWidgetManager, int[] appWidgetIds) {
        for (int appWidgetId : appWidgetIds) {
            updateAppWidget(context, appWidgetManager, appWidgetId, null, false);
        }
    }

    public static void updateAppWidget(Context context, AppWidgetManager appWidgetManager, int appWidgetId, TrackItem track, boolean isPlaying) {
        RemoteViews views = new RemoteViews(context.getPackageName(), R.layout.layout_widget_player);

        // Click on widget opens MainActivity
        Intent intent = new Intent(context, MainActivity.class);
        intent.setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP);
        PendingIntent pOpen = PendingIntent.getActivity(context, 0, intent, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        views.setOnClickPendingIntent(R.id.widgetInfoContainer, pOpen);
        views.setOnClickPendingIntent(R.id.widgetCoverContainer, pOpen);

        // Prev, Toggle, Next
        PendingIntent pPrev = PendingIntent.getService(context, 10, new Intent(context, FourteenAudioService.class).setAction(FourteenAudioService.ACTION_PREV), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        PendingIntent pToggle = PendingIntent.getService(context, 11, new Intent(context, FourteenAudioService.class).setAction(FourteenAudioService.ACTION_TOGGLE), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        PendingIntent pNext = PendingIntent.getService(context, 12, new Intent(context, FourteenAudioService.class).setAction(FourteenAudioService.ACTION_NEXT), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);

        views.setOnClickPendingIntent(R.id.widgetBtnPrev, pPrev);
        views.setOnClickPendingIntent(R.id.widgetBtnPlayPause, pToggle);
        views.setOnClickPendingIntent(R.id.widgetBtnNext, pNext);

        if (track != null) {
            views.setTextViewText(R.id.widgetTxtTitle, track.getTitle());
            views.setTextViewText(R.id.widgetTxtArtist, track.getArtist() + " • " + track.getAlbum());
            views.setImageViewResource(R.id.widgetBtnPlayPause, isPlaying ? android.R.drawable.ic_media_pause : android.R.drawable.ic_media_play);

            Bitmap art = null;
            if (track.getUri() != null) {
                byte[] raw = MetadataHelper.extractEmbeddedPicture(context, track.getUri());
                if (raw != null) {
                    try {
                        art = BitmapFactory.decodeByteArray(raw, 0, raw.length);
                    } catch (Exception ignored) {}
                }
            }
            if (art != null) {
                views.setImageViewBitmap(R.id.widgetImgCover, art);
            } else {
                PlayerSettings settings = FourteenApp.getInstance().getSettings();
                views.setImageViewResource(R.id.widgetImgCover, IconAliasManager.getCoverDrawable(settings.getPlayerIconStyle()));
            }
        } else {
            views.setTextViewText(R.id.widgetTxtTitle, context.getString(R.string.playback_ready_title));
            views.setTextViewText(R.id.widgetTxtArtist, context.getString(R.string.playback_ready_subtitle));
            views.setImageViewResource(R.id.widgetBtnPlayPause, android.R.drawable.ic_media_play);
            PlayerSettings settings = FourteenApp.getInstance().getSettings();
            views.setImageViewResource(R.id.widgetImgCover, IconAliasManager.getCoverDrawable(settings.getPlayerIconStyle()));
        }

        appWidgetManager.updateAppWidget(appWidgetId, views);
    }

    public static void updateAllWidgets(Context context, TrackItem track, boolean isPlaying) {
        AppWidgetManager manager = AppWidgetManager.getInstance(context);
        ComponentName cn = new ComponentName(context, FourteenAppWidgetProvider.class);
        int[] ids = manager.getAppWidgetIds(cn);
        for (int id : ids) {
            updateAppWidget(context, manager, id, track, isPlaying);
        }
    }
}
