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
import com.muzdilapills.fourteenplayer.models.TrackItem;

public class RenameDialog extends Dialog {

    public interface OnRenameConfirmListener {
        void onTrackRenamed(String newTitle);
    }

    public RenameDialog(@NonNull Context context, TrackItem track, OnRenameConfirmListener listener) {
        super(context);
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        setContentView(R.layout.dialog_rename);

        if (getWindow() != null) {
            getWindow().setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            getWindow().setLayout(
                    (int) (context.getResources().getDisplayMetrics().widthPixels * 0.90),
                    LinearLayout.LayoutParams.WRAP_CONTENT
            );
        }

        TextView txtCurrent = findViewById(R.id.txtRenameCurrent);
        EditText editTitle = findViewById(R.id.editRenameTrack);

        txtCurrent.setText("Текущее: " + track.getTitle());
        editTitle.setText(track.getTitle());
        editTitle.selectAll();

        findViewById(R.id.btnCancelRename).setOnClickListener(v -> dismiss());

        findViewById(R.id.btnConfirmRename).setOnClickListener(v -> {
            String newTitle = editTitle.getText().toString().trim();
            if (!newTitle.isEmpty()) {
                if (listener != null) {
                    listener.onTrackRenamed(newTitle);
                }
                dismiss();
            }
        });
    }
}
