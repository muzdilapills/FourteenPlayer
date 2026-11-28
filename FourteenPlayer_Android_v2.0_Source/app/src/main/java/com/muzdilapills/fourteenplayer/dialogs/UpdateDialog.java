package com.muzdilapills.fourteenplayer.dialogs;

import android.app.Dialog;
import android.content.Context;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.net.Uri;
import android.view.View;
import android.view.Window;
import android.widget.LinearLayout;
import android.widget.TextView;
import androidx.annotation.NonNull;
import com.muzdilapills.fourteenplayer.R;
import com.muzdilapills.fourteenplayer.utils.UpdateChecker;

public class UpdateDialog extends Dialog {

    public UpdateDialog(@NonNull Context context, UpdateChecker.State state, UpdateChecker.UpdateInfo info, String currentVersion) {
        super(context);
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        setContentView(R.layout.dialog_update);

        if (getWindow() != null) {
            getWindow().setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            getWindow().setLayout(
                    (int) (context.getResources().getDisplayMetrics().widthPixels * 0.90),
                    LinearLayout.LayoutParams.WRAP_CONTENT
            );
        }

        TextView txtTitle = findViewById(R.id.txtUpdateDialogTitle);
        TextView txtDesc = findViewById(R.id.txtUpdateDialogDesc);
        View btnClose = findViewById(R.id.btnCloseUpdateDialog);
        TextView btnNo = findViewById(R.id.btnUpdateNo);
        TextView btnYes = findViewById(R.id.btnUpdateYes);

        btnClose.setOnClickListener(v -> dismiss());

        String displayVer = UpdateChecker.normalizeVersion(currentVersion);
        if (state == UpdateChecker.State.UPDATE_AVAILABLE && info != null) {
            txtTitle.setText("Доступно обновление (.apk)");
            String fileInfo = (info.apkName != null && !info.apkName.isEmpty()) ? " (" + info.apkName + ")" : "";
            txtDesc.setText("Найдена новая Android-версия " + info.latestTag + fileInfo + " на GitHub. Нажмите «ДА», чтобы скачать .apk, или «НЕТ», чтобы остаться на текущей (v" + displayVer + ").");
            btnNo.setVisibility(View.VISIBLE);
            btnNo.setText("НЕТ");
            btnNo.setOnClickListener(v -> dismiss());

            btnYes.setVisibility(View.VISIBLE);
            btnYes.setText("ДА");
            btnYes.setOnClickListener(v -> {
                dismiss();
                try {
                    String url = info.downloadUrl != null && !info.downloadUrl.isEmpty()
                            ? info.downloadUrl
                            : (info.htmlUrl != null && !info.htmlUrl.isEmpty() ? info.htmlUrl : UpdateChecker.GITHUB_RELEASES_PAGE);
                    Intent browserIntent = new Intent(Intent.ACTION_VIEW, Uri.parse(url));
                    browserIntent.setFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                    context.startActivity(browserIntent);
                } catch (Exception ignored) {}
            });
        } else if (state == UpdateChecker.State.UP_TO_DATE) {
            txtTitle.setText("Проверка обновления");
            txtDesc.setText("Все класс, у вас установлена последняя версия приложения для Android (v" + displayVer + ").");
            btnNo.setVisibility(View.GONE);
            btnYes.setVisibility(View.VISIBLE);
            btnYes.setText("ОК");
            btnYes.setOnClickListener(v -> dismiss());
        } else {
            txtTitle.setText("Проверка обновления");
            txtDesc.setText("Что-то пошло не так при проверке обновлений на GitHub. Проверьте интернет-соединение.");
            btnNo.setVisibility(View.GONE);
            btnYes.setVisibility(View.VISIBLE);
            btnYes.setText("ОК");
            btnYes.setOnClickListener(v -> dismiss());
        }
    }
}
