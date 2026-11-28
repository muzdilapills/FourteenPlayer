package com.muzdilapills.fourteenplayer.dialogs;

import android.app.Dialog;
import android.content.Context;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.view.Window;
import android.widget.LinearLayout;
import androidx.annotation.NonNull;
import com.muzdilapills.fourteenplayer.R;

public class VersionHistoryDialog extends Dialog {

    public VersionHistoryDialog(@NonNull Context context) {
        super(context);
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        setContentView(R.layout.dialog_version_history);

        if (getWindow() != null) {
            getWindow().setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            getWindow().setLayout(
                    (int) (context.getResources().getDisplayMetrics().widthPixels * 0.92),
                    LinearLayout.LayoutParams.WRAP_CONTENT
            );
        }

        findViewById(R.id.btnCloseVersionHistory).setOnClickListener(v -> dismiss());
        findViewById(R.id.btnCloseVersionHistoryFooter).setOnClickListener(v -> dismiss());
    }
}
