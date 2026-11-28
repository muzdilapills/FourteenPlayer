package com.muzdilapills.fourteenplayer.utils;

import android.content.Context;
import com.muzdilapills.fourteenplayer.R;

public class IconAliasManager {

    public static final String KEY_DEFAULT = "emerald";

    public static int getCoverDrawable(String key) {
        return R.drawable.ic_cover_emerald;
    }

    public static int getDefaultCoverDrawable() {
        return R.drawable.ic_cover_emerald;
    }

    public static boolean applyLauncherIcon(Context context, String targetKey) {
        // Only default icon is enabled
        return true;
    }
}
