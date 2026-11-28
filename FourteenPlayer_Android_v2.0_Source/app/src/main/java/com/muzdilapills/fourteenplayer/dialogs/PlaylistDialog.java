package com.muzdilapills.fourteenplayer.dialogs;

import android.app.Dialog;
import android.content.Context;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.view.Window;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import androidx.annotation.NonNull;
import com.muzdilapills.fourteenplayer.R;

public class PlaylistDialog extends Dialog {

    public interface OnPlaylistConfirmListener {
        void onPlaylistCreated(String playlistName);
    }

    public PlaylistDialog(@NonNull Context context, OnPlaylistConfirmListener listener) {
        super(context);
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        setContentView(R.layout.dialog_playlist);

        if (getWindow() != null) {
            getWindow().setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            getWindow().setLayout(
                    (int) (context.getResources().getDisplayMetrics().widthPixels * 0.90),
                    LinearLayout.LayoutParams.WRAP_CONTENT
            );
        }

        EditText editName = findViewById(R.id.editPlaylistName);

        findViewById(R.id.btnCancelPlaylist).setOnClickListener(v -> dismiss());

        findViewById(R.id.btnConfirmPlaylist).setOnClickListener(v -> {
            String name = editName.getText().toString().trim();
            if (!name.isEmpty()) {
                if (listener != null) {
                    listener.onPlaylistCreated(name);
                }
                dismiss();
            }
        });
    }
}
