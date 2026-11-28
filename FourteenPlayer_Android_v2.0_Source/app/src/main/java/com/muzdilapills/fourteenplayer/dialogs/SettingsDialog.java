package com.muzdilapills.fourteenplayer.dialogs;

import android.app.Activity;
import android.app.Dialog;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.net.Uri;
import android.view.View;
import android.view.Window;
import android.widget.CheckBox;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import androidx.annotation.NonNull;
import androidx.core.content.ContextCompat;
import com.muzdilapills.fourteenplayer.FourteenApp;
import com.muzdilapills.fourteenplayer.R;
import com.muzdilapills.fourteenplayer.models.PlayerSettings;
import com.muzdilapills.fourteenplayer.utils.IconAliasManager;
import com.muzdilapills.fourteenplayer.utils.UpdateChecker;

public class SettingsDialog extends Dialog {

    public interface OnSettingsChangeListener {
        void onPlaylistsVisibilityChanged(boolean visible);
        void onPlayerIconChanged(String styleKey);
        void onPickCustomCoverRequested();
        void onPerfStatsToggled(boolean enabled);
        void onNicknameChanged(String newNickname);
    }

    public interface SettingsListener extends OnSettingsChangeListener {}

    private final Activity mActivity;
    private final OnSettingsChangeListener mListener;
    private final PlayerSettings mSettings;

    private ScrollView mPanelPersonalization;
    private ScrollView mPanelControls;
    private ScrollView mPanelAbout;

    private TextView mTabBtnPersonalization;
    private TextView mTabBtnControls;
    private TextView mTabBtnAbout;

    private ImageView mImgPlayerIconPreview;
    private TextView mTxtPlayerCoverStatus;
    private TextView mTxtSettingsCurrentNickname;
    private TextView mTxtSettingsUpdateStatus;

    private CheckBox mChkEnablePlaylists;
    private CheckBox mChkShowPerfStats;

    private TextView mTxtAboutNickname;

    public SettingsDialog(@NonNull Activity activity, OnSettingsChangeListener listener) {
        super(activity);
        mActivity = activity;
        mListener = listener;
        mSettings = FourteenApp.getInstance().getSettings();

        requestWindowFeature(Window.FEATURE_NO_TITLE);
        setContentView(R.layout.dialog_settings);

        if (getWindow() != null) {
            getWindow().setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            getWindow().setLayout(
                    (int) (activity.getResources().getDisplayMetrics().widthPixels * 0.94),
                    (int) (activity.getResources().getDisplayMetrics().heightPixels * 0.85)
            );
        }

        initViews();
        setupTabs();
        populatePersonalization();
        populateAbout();
    }

    private void initViews() {
        mPanelPersonalization = findViewById(R.id.panelTabPersonalization);
        mPanelControls = findViewById(R.id.panelTabControls);
        mPanelAbout = findViewById(R.id.panelTabAbout);

        mTabBtnPersonalization = findViewById(R.id.tabBtnPersonalization);
        mTabBtnControls = findViewById(R.id.tabBtnControls);
        mTabBtnAbout = findViewById(R.id.tabBtnAbout);

        mImgPlayerIconPreview = findViewById(R.id.imgPlayerIconPreview);
        mTxtPlayerCoverStatus = findViewById(R.id.txtPlayerCoverStatus);
        mTxtSettingsCurrentNickname = findViewById(R.id.txtSettingsCurrentNickname);
        mTxtSettingsUpdateStatus = findViewById(R.id.txtSettingsUpdateStatus);

        mChkEnablePlaylists = findViewById(R.id.chkEnablePlaylists);
        mChkShowPerfStats = findViewById(R.id.chkShowPerfStats);

        mTxtAboutNickname = findViewById(R.id.txtAboutNicknameDisplay);

        findViewById(R.id.btnCloseSettings).setOnClickListener(v -> dismiss());
        findViewById(R.id.btnSettingsDone).setOnClickListener(v -> dismiss());

        // Custom Cover Gallery Picker
        findViewById(R.id.btnPickCustomCover).setOnClickListener(v -> {
            if (mListener != null) {
                mListener.onPickCustomCoverRequested();
            }
        });

        // Reset Player Cover to default
        findViewById(R.id.btnResetPlayerCover).setOnClickListener(v -> {
            mSettings.setCustomCoverUri("");
            mSettings.setPlayerIconStyle(IconAliasManager.KEY_DEFAULT);
            mSettings.save(mActivity);
            updatePlayerCoverPreview();
            if (mListener != null) {
                mListener.onPlayerIconChanged(IconAliasManager.KEY_DEFAULT);
            }
            Toast.makeText(mActivity, "Установлена стандартная изумрудная обложка FourteenPlayer", Toast.LENGTH_SHORT).show();
        });

        // Nickname change button in Settings
        View btnChangeNick = findViewById(R.id.btnChangeNicknameSettings);
        if (btnChangeNick != null) {
            btnChangeNick.setOnClickListener(v -> {
                new NicknameDialog(mActivity, false, newNick -> {
                    mSettings.setNickname(newNick);
                    mSettings.save(mActivity);
                    if (mTxtSettingsCurrentNickname != null) {
                        mTxtSettingsCurrentNickname.setText(newNick);
                    }
                    if (mTxtAboutNickname != null) {
                        mTxtAboutNickname.setText(newNick);
                    }
                    if (mListener != null) {
                        mListener.onNicknameChanged(newNick);
                    }
                    Toast.makeText(mActivity, "Никнейм изменен на: " + newNick, Toast.LENGTH_SHORT).show();
                }).show();
            });
        }

        // Check for updates button in Settings
        View btnCheckUpdate = findViewById(R.id.btnCheckUpdateSettings);
        if (btnCheckUpdate != null) {
            btnCheckUpdate.setOnClickListener(v -> {
                if (mTxtSettingsUpdateStatus != null) {
                    mTxtSettingsUpdateStatus.setText("Проверка обновления...");
                    mTxtSettingsUpdateStatus.setTextColor(ContextCompat.getColor(mActivity, R.color.text_secondary));
                }
                UpdateChecker.checkForUpdatesAsync(mActivity.getString(R.string.app_update_tag), (state, info, message) -> {
                    if (mTxtSettingsUpdateStatus != null) {
                        mTxtSettingsUpdateStatus.setText(message);
                        if (state == UpdateChecker.State.UPDATE_AVAILABLE || state == UpdateChecker.State.UP_TO_DATE) {
                            mTxtSettingsUpdateStatus.setTextColor(ContextCompat.getColor(mActivity, R.color.accent_emerald));
                        } else {
                            mTxtSettingsUpdateStatus.setTextColor(ContextCompat.getColor(mActivity, R.color.text_secondary));
                        }
                    }
                    new UpdateDialog(mActivity, state, info, mActivity.getString(R.string.app_update_tag)).show();
                });
            });
        }

        // Toggles
        mChkEnablePlaylists.setChecked(mSettings.isEnablePlaylists());
        mChkEnablePlaylists.setOnCheckedChangeListener((btn, checked) -> {
            mSettings.setEnablePlaylists(checked);
            mSettings.save(mActivity);
            if (mListener != null) mListener.onPlaylistsVisibilityChanged(checked);
        });

        mChkShowPerfStats.setChecked(mSettings.isShowPerfStats());
        mChkShowPerfStats.setOnCheckedChangeListener((btn, checked) -> {
            mSettings.setShowPerfStats(checked);
            mSettings.save(mActivity);
            if (mListener != null) mListener.onPerfStatsToggled(checked);
        });
    }

    private void setupTabs() {
        mTabBtnPersonalization.setOnClickListener(v -> selectTab(0));
        mTabBtnControls.setOnClickListener(v -> selectTab(1));
        mTabBtnAbout.setOnClickListener(v -> selectTab(2));
        selectTab(0);
    }

    private void selectTab(int index) {
        mTabBtnPersonalization.setTextColor(ContextCompat.getColor(mActivity, index == 0 ? R.color.accent_emerald : R.color.text_secondary));
        mTabBtnControls.setTextColor(ContextCompat.getColor(mActivity, index == 1 ? R.color.accent_emerald : R.color.text_secondary));
        mTabBtnAbout.setTextColor(ContextCompat.getColor(mActivity, index == 2 ? R.color.accent_emerald : R.color.text_secondary));

        mPanelPersonalization.setVisibility(index == 0 ? View.VISIBLE : View.GONE);
        mPanelControls.setVisibility(index == 1 ? View.VISIBLE : View.GONE);
        mPanelAbout.setVisibility(index == 2 ? View.VISIBLE : View.GONE);
    }

    private void populatePersonalization() {
        updatePlayerCoverPreview();
        String nick = mSettings.getNickname();
        if (mTxtSettingsCurrentNickname != null) {
            mTxtSettingsCurrentNickname.setText(nick == null || nick.isEmpty() ? "Не задан" : nick);
        }
    }

    public void updatePlayerCoverPreview() {
        if (mSettings.getCustomCoverUri() != null && !mSettings.getCustomCoverUri().isEmpty()) {
            try {
                mImgPlayerIconPreview.setImageURI(Uri.parse(mSettings.getCustomCoverUri()));
                mTxtPlayerCoverStatus.setText("Пользовательская обложка из галереи");
                return;
            } catch (Exception ignored) {}
        }
        int res = IconAliasManager.getCoverDrawable(mSettings.getPlayerIconStyle());
        mImgPlayerIconPreview.setImageResource(res);
        mTxtPlayerCoverStatus.setText("Изумрудный Неон (по умолчанию)");
    }

    private void populateAbout() {
        String nick = mSettings.getNickname();
        if (mTxtAboutNickname != null) {
            mTxtAboutNickname.setText(nick == null || nick.isEmpty() ? "Гость" : nick);
        }

        View btnChangeNick = findViewById(R.id.btnAboutChangeNick);
        if (btnChangeNick != null) {
            btnChangeNick.setOnClickListener(v -> {
                new NicknameDialog(mActivity, false, newNick -> {
                    mSettings.setNickname(newNick);
                    mSettings.save(mActivity);
                    if (mTxtAboutNickname != null) mTxtAboutNickname.setText(newNick);
                    if (mTxtSettingsCurrentNickname != null) mTxtSettingsCurrentNickname.setText(newNick);
                    if (mListener != null) mListener.onNicknameChanged(newNick);
                }).show();
            });
        }

        View linkReleases = findViewById(R.id.linkReleases);
        if (linkReleases != null) {
            linkReleases.setOnClickListener(v -> openBrowser(mActivity.getString(R.string.link_github_releases)));
        }
        View linkAuthor = findViewById(R.id.linkAuthor);
        if (linkAuthor != null) {
            linkAuthor.setOnClickListener(v -> openBrowser(mActivity.getString(R.string.link_github_author)));
        }
        View linkTelegram = findViewById(R.id.linkTelegram);
        if (linkTelegram != null) {
            linkTelegram.setOnClickListener(v -> openBrowser(mActivity.getString(R.string.link_telegram_channel)));
        }
    }

    private void openBrowser(String url) {
        try {
            Intent intent = new Intent(Intent.ACTION_VIEW, Uri.parse(url));
            mActivity.startActivity(intent);
        } catch (Exception ignored) {}
    }
}
