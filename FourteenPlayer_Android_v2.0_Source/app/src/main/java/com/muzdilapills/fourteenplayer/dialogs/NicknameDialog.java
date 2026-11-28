package com.muzdilapills.fourteenplayer.dialogs;

import android.app.Dialog;
import android.content.Context;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.view.View;
import android.view.Window;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import androidx.annotation.NonNull;
import com.muzdilapills.fourteenplayer.FourteenApp;
import com.muzdilapills.fourteenplayer.R;

public class NicknameDialog extends Dialog {

    public interface OnNicknameConfirmListener {
        void onNicknameSet(String newNickname);
    }

    public NicknameDialog(@NonNull Context context, boolean isFirstRegistration, OnNicknameConfirmListener listener) {
        super(context);
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        setContentView(R.layout.dialog_nickname);

        if (getWindow() != null) {
            getWindow().setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            getWindow().setLayout(
                    (int) (context.getResources().getDisplayMetrics().widthPixels * 0.90),
                    LinearLayout.LayoutParams.WRAP_CONTENT
            );
        }

        TextView txtTitle = findViewById(R.id.txtNicknameDialogTitle);
        TextView txtDesc = findViewById(R.id.txtNicknameDialogDesc);
        View btnClose = findViewById(R.id.btnCloseNicknameDialog);
        View btnCancel = findViewById(R.id.btnCancelNickname);
        View btnConfirm = findViewById(R.id.btnConfirmNickname);
        EditText edtInput = findViewById(R.id.edtNicknameInput);

        String current = FourteenApp.getInstance().getSettings().getNickname();
        if (isFirstRegistration) {
            txtTitle.setText("Добро пожаловать в FourteenPlayer!");
            txtDesc.setText("Придумайте никнейм для FourteenPlayer. Он сохранится в настройках и будет отображаться в шапке приложения.");
            btnClose.setVisibility(View.GONE);
            btnCancel.setVisibility(View.GONE);
            setCancelable(false);
            edtInput.setText(current != null && !current.isEmpty() ? current : "Пользователь");
        } else {
            txtTitle.setText("Смена никнейма");
            txtDesc.setText("Введите новый никнейм. Он будет отображаться в шапке приложения рядом с версией.");
            btnClose.setVisibility(View.VISIBLE);
            btnCancel.setVisibility(View.VISIBLE);
            setCancelable(true);
            edtInput.setText(current);
        }

        edtInput.selectAll();

        btnClose.setOnClickListener(v -> dismiss());
        btnCancel.setOnClickListener(v -> dismiss());

        btnConfirm.setOnClickListener(v -> {
            String nick = edtInput.getText().toString().trim();
            if (nick.isEmpty()) {
                nick = "Пользователь";
            }
            if (listener != null) {
                listener.onNicknameSet(nick);
            }
            dismiss();
        });
    }

    public NicknameDialog(@NonNull Context context, OnNicknameConfirmListener listener) {
        this(context, false, listener);
    }
}
