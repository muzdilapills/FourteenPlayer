package com.muzdilapills.fourteenplayer;

import android.Manifest;
import android.app.Activity;
import android.app.PictureInPictureParams;
import android.content.BroadcastReceiver;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.ServiceConnection;
import android.content.pm.PackageManager;
import android.database.ContentObserver;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.media.AudioManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.provider.Settings;
import android.text.Editable;
import android.text.TextWatcher;
import android.util.Rational;
import android.view.KeyEvent;
import android.view.View;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.PopupMenu;
import android.widget.SeekBar;
import android.widget.TextView;
import android.widget.Toast;
import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.annotation.NonNull;
import androidx.appcompat.app.AlertDialog;
import androidx.appcompat.app.AppCompatActivity;
import androidx.core.app.ActivityCompat;
import androidx.core.content.ContextCompat;
import androidx.documentfile.provider.DocumentFile;
import androidx.recyclerview.widget.LinearLayoutManager;
import androidx.recyclerview.widget.RecyclerView;
import com.muzdilapills.fourteenplayer.adapters.TrackAdapter;
import com.muzdilapills.fourteenplayer.dialogs.AllPlaylistsDialog;
import com.muzdilapills.fourteenplayer.dialogs.NicknameDialog;
import com.muzdilapills.fourteenplayer.dialogs.PlaylistDialog;
import com.muzdilapills.fourteenplayer.dialogs.RenameDialog;
import com.muzdilapills.fourteenplayer.dialogs.SettingsDialog;
import com.muzdilapills.fourteenplayer.dialogs.UpdateDialog;
import com.muzdilapills.fourteenplayer.dialogs.VersionHistoryDialog;
import com.muzdilapills.fourteenplayer.models.PlayerSettings;
import com.muzdilapills.fourteenplayer.models.PlaylistModel;
import com.muzdilapills.fourteenplayer.models.TrackItem;
import com.muzdilapills.fourteenplayer.services.FourteenAudioService;
import com.muzdilapills.fourteenplayer.utils.DefaultMusicScanner;
import com.muzdilapills.fourteenplayer.utils.IconAliasManager;
import com.muzdilapills.fourteenplayer.utils.MetadataHelper;
import com.muzdilapills.fourteenplayer.utils.UpdateChecker;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

public class MainActivity extends AppCompatActivity implements
        FourteenAudioService.PlaybackCallback,
        TrackAdapter.OnTrackClickListener {

    // Views
    private ImageView mImgHeaderLogo;
    private View mBtnHeaderNickname;
    private TextView mTxtHeaderNickname;
    private FrameLayout mBtnSettings;

    private ImageView mImgNowPlayingCover;
    private TextView mTxtNowPlayingTitle;
    private TextView mTxtNowPlayingArtist;
    private SeekBar mSeekSlider;
    private TextView mTxtCurrentTime;
    private TextView mTxtTotalTime;

    private FrameLayout mBtnShuffle;
    private ImageView mImgShuffleIcon;
    private FrameLayout mBtnPrev;
    private FrameLayout mBtnPlayPause;
    private ImageView mImgPlayPauseIcon;
    private FrameLayout mBtnStop;
    private FrameLayout mBtnNext;
    private FrameLayout mBtnRepeat;
    private ImageView mImgRepeatIcon;

    private FrameLayout mBtnMute;
    private ImageView mImgMuteIcon;
    private SeekBar mVolumeSlider;
    private TextView mTxtVolumePercent;

    private EditText mTxtSearch;
    private TextView mBtnAddFiles;
    private TextView mBtnAddFolder;
    private View mBtnScanDefaultMusic;
    private TextView mBtnAddPlaylist;
    private TextView mBtnClear;
    private TextView mTxtTrackCount;
    private LinearLayout mPlaylistBarContainer;
    private View mPlaylistTabBar;
    private LinearLayout mPanelPlaylistTabs;
    private View mBtnAllPlaylists;

    private RecyclerView mRecyclerTracks;
    private TextView mTxtEmptyPlaylist;

    private View mStatusBar;
    private TextView mTxtStatusStats;
    private TextView mTxtStatusBarUpdate;
    private TextView mTxtStatusPlayingIndicator;

    // Adapters & Service
    private TrackAdapter mTrackAdapter;
    private FourteenAudioService mAudioService;
    private boolean mIsBound = false;
    private PlayerSettings mSettings;

    // System Volume Sync
    private AudioManager mAudioManager;
    private boolean mIsUserAdjustingVolume = false;
    private int mLastNonZeroVolumeIdx = 7;

    private final BroadcastReceiver mVolumeReceiver = new BroadcastReceiver() {
        @Override
        public void onReceive(Context context, Intent intent) {
            syncSystemVolumeUI();
        }
    };

    private ContentObserver mVolumeObserver;

    // Progress updates handler
    private final Handler mProgressHandler = new Handler(Looper.getMainLooper());
    private boolean mIsUserSeeking = false;

    // Pickers
    private ActivityResultLauncher<Intent> mPickAudioLauncher;
    private ActivityResultLauncher<Intent> mPickFolderLauncher;
    private ActivityResultLauncher<Intent> mPickCoverLauncher;

    private final ServiceConnection mConnection = new ServiceConnection() {
        @Override
        public void onServiceConnected(ComponentName name, IBinder service) {
            FourteenAudioService.LocalBinder binder = (FourteenAudioService.LocalBinder) service;
            mAudioService = binder.getService();
            mIsBound = true;
            mAudioService.setCallback(MainActivity.this);

            // Sync with current service state
            if (mAudioService.getCurrentTrack() != null) {
                onTrackChanged(mAudioService.getCurrentTrack(), mAudioService.getCurrentIndex());
                onPlaybackStateChanged(mAudioService.isPlaying());
            } else {
                syncPlaylistToService();
            }
        }

        @Override
        public void onServiceDisconnected(ComponentName name) {
            mIsBound = false;
            mAudioService = null;
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_main);

        mSettings = FourteenApp.getInstance().getSettings();
        mAudioManager = (AudioManager) getSystemService(Context.AUDIO_SERVICE);
        setVolumeControlStream(AudioManager.STREAM_MUSIC);

        if (mAudioManager != null) {
            int maxVol = Math.max(1, mAudioManager.getStreamMaxVolume(AudioManager.STREAM_MUSIC));
            int curVol = mAudioManager.getStreamVolume(AudioManager.STREAM_MUSIC);
            mLastNonZeroVolumeIdx = curVol > 0 ? curVol : Math.max(1, maxVol / 2);
        }

        initPickers();
        initViews();
        setupRecyclerView();
        setupListeners();
        registerVolumeListeners();
        applySettingsUI();
        loadActivePlaylistTracks();
        requestNecessaryPermissions();

        // Start & bind Audio Service
        Intent serviceIntent = new Intent(this, FourteenAudioService.class);
        startService(serviceIntent);
        bindService(serviceIntent, mConnection, Context.BIND_AUTO_CREATE);

        startProgressUpdates();
        startStatsMonitor();

        // Registration prompt on first entry if nickname not set
        if (!mSettings.isRegistered()) {
            promptFirstRegistration();
        }

        // Automatic update check in background (only .apk releases)
        checkForUpdates(false);
    }

    private void registerVolumeListeners() {
        try {
            IntentFilter filter = new IntentFilter("android.media.VOLUME_CHANGED_ACTION");
            ContextCompat.registerReceiver(this, mVolumeReceiver, filter, ContextCompat.RECEIVER_EXPORTED);
        } catch (Exception ignored) {}

        mVolumeObserver = new ContentObserver(new Handler(Looper.getMainLooper())) {
            @Override
            public void onChange(boolean selfChange) {
                super.onChange(selfChange);
                syncSystemVolumeUI();
            }
        };
        try {
            getContentResolver().registerContentObserver(Settings.System.CONTENT_URI, true, mVolumeObserver);
        } catch (Exception ignored) {}
    }

    private void initPickers() {
        // Multi-select audio files picker
        mPickAudioLauncher = registerForActivityResult(
                new ActivityResultContracts.StartActivityForResult(),
                result -> {
                    if (result.getResultCode() == Activity.RESULT_OK && result.getData() != null) {
                        Intent data = result.getData();
                        List<Uri> uris = new ArrayList<>();
                        if (data.getClipData() != null) {
                            int count = data.getClipData().getItemCount();
                            for (int i = 0; i < count; i++) {
                                uris.add(data.getClipData().getItemAt(i).getUri());
                            }
                        } else if (data.getData() != null) {
                            uris.add(data.getData());
                        }
                        addUrisToPlaylist(uris);
                    }
                }
        );

        // Entire directory picker (SAF DocumentTree)
        mPickFolderLauncher = registerForActivityResult(
                new ActivityResultContracts.StartActivityForResult(),
                result -> {
                    if (result.getResultCode() == Activity.RESULT_OK && result.getData() != null && result.getData().getData() != null) {
                        Uri treeUri = result.getData().getData();
                        getContentResolver().takePersistableUriPermission(
                                treeUri,
                                Intent.FLAG_GRANT_READ_URI_PERMISSION
                        );
                        scanFolderAsync(treeUri);
                    }
                }
        );

        // Custom Cover Art picker
        mPickCoverLauncher = registerForActivityResult(
                new ActivityResultContracts.StartActivityForResult(),
                result -> {
                    if (result.getResultCode() == Activity.RESULT_OK && result.getData() != null && result.getData().getData() != null) {
                        Uri coverUri = result.getData().getData();
                        getContentResolver().takePersistableUriPermission(
                                coverUri,
                                Intent.FLAG_GRANT_READ_URI_PERMISSION
                        );
                        mSettings.setCustomCoverUri(coverUri.toString());
                        mSettings.save(this);
                        updateCoverImage();
                        Toast.makeText(this, "Пользовательская обложка успешно установлена", Toast.LENGTH_SHORT).show();
                    }
                }
        );
    }

    private void initViews() {
        mImgHeaderLogo = findViewById(R.id.imgHeaderLogo);
        mBtnHeaderNickname = findViewById(R.id.btnHeaderNickname);
        mTxtHeaderNickname = findViewById(R.id.txtHeaderNickname);
        mBtnSettings = findViewById(R.id.btnSettings);

        mImgNowPlayingCover = findViewById(R.id.imgNowPlayingCover);
        mTxtNowPlayingTitle = findViewById(R.id.txtNowPlayingTitle);
        mTxtNowPlayingArtist = findViewById(R.id.txtNowPlayingArtist);
        mSeekSlider = findViewById(R.id.seekSlider);
        mTxtCurrentTime = findViewById(R.id.txtCurrentTime);
        mTxtTotalTime = findViewById(R.id.txtTotalTime);

        mBtnShuffle = findViewById(R.id.btnShuffle);
        mImgShuffleIcon = findViewById(R.id.imgShuffleIcon);
        mBtnPrev = findViewById(R.id.btnPrev);
        mBtnPlayPause = findViewById(R.id.btnPlayPause);
        mImgPlayPauseIcon = findViewById(R.id.imgPlayPauseIcon);
        mBtnStop = findViewById(R.id.btnStop);
        mBtnNext = findViewById(R.id.btnNext);
        mBtnRepeat = findViewById(R.id.btnRepeat);
        mImgRepeatIcon = findViewById(R.id.imgRepeatIcon);

        mBtnMute = findViewById(R.id.btnMute);
        mImgMuteIcon = findViewById(R.id.imgMuteIcon);
        mVolumeSlider = findViewById(R.id.volumeSlider);
        mTxtVolumePercent = findViewById(R.id.txtVolumePercent);

        mTxtSearch = findViewById(R.id.txtSearch);
        mBtnAddFiles = findViewById(R.id.btnAddFiles);
        mBtnAddFolder = findViewById(R.id.btnAddFolder);
        mBtnScanDefaultMusic = findViewById(R.id.btnScanDefaultMusic);
        mBtnAddPlaylist = findViewById(R.id.btnAddPlaylist);
        mBtnClear = findViewById(R.id.btnClear);
        mTxtTrackCount = findViewById(R.id.txtTrackCount);
        mPlaylistBarContainer = findViewById(R.id.playlistBarContainer);
        mPlaylistTabBar = findViewById(R.id.playlistTabBar);
        mPanelPlaylistTabs = findViewById(R.id.panelPlaylistTabs);
        mBtnAllPlaylists = findViewById(R.id.btnAllPlaylists);

        mRecyclerTracks = findViewById(R.id.recyclerTracks);
        mTxtEmptyPlaylist = findViewById(R.id.txtEmptyPlaylist);

        mStatusBar = findViewById(R.id.statusBar);
        mTxtStatusStats = findViewById(R.id.txtStatusStats);
        mTxtStatusBarUpdate = findViewById(R.id.txtStatusBarUpdate);
        mTxtStatusPlayingIndicator = findViewById(R.id.txtStatusPlayingIndicator);

        mTxtNowPlayingTitle.setSelected(true); // Enable marquee
    }

    private void setupRecyclerView() {
        mTrackAdapter = new TrackAdapter(this, this);
        mRecyclerTracks.setLayoutManager(new LinearLayoutManager(this));
        mRecyclerTracks.setAdapter(mTrackAdapter);
    }

    private void setupListeners() {
        // Play / Pause
        mBtnPlayPause.setOnClickListener(v -> {
            if (mAudioService != null) {
                mAudioService.togglePlayPause();
            }
        });

        // Prev & Next & Stop
        mBtnPrev.setOnClickListener(v -> {
            if (mAudioService != null) mAudioService.playPrev();
        });

        mBtnNext.setOnClickListener(v -> {
            if (mAudioService != null) mAudioService.playNext();
        });

        mBtnStop.setOnClickListener(v -> {
            if (mAudioService != null) mAudioService.stop();
        });

        // Shuffle Toggle
        mBtnShuffle.setOnClickListener(v -> {
            boolean nextState = !mSettings.isShuffle();
            mSettings.setShuffle(nextState);
            mSettings.save(this);
            updateShuffleButtonUI();
        });

        // Repeat Mode Cycle (0: Off -> 1: Repeat List -> 2: Repeat Track -> 0)
        mBtnRepeat.setOnClickListener(v -> {
            int nextMode = (mSettings.getRepeatMode() + 1) % 3;
            mSettings.setRepeatMode(nextMode);
            mSettings.save(this);
            updateRepeatButtonUI();
        });

        // Seekbar
        mSeekSlider.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override
            public void onProgressChanged(SeekBar seekBar, int progress, boolean fromUser) {
                if (fromUser && mAudioService != null) {
                    int total = mAudioService.getDuration();
                    int targetMs = (int) ((progress / 100.0) * total);
                    mTxtCurrentTime.setText(MetadataHelper.formatDuration(targetMs));
                }
            }

            @Override
            public void onStartTrackingTouch(SeekBar seekBar) {
                mIsUserSeeking = true;
            }

            @Override
            public void onStopTrackingTouch(SeekBar seekBar) {
                mIsUserSeeking = false;
                if (mAudioService != null) {
                    int total = mAudioService.getDuration();
                    int targetMs = (int) ((seekBar.getProgress() / 100.0) * total);
                    mAudioService.seekTo(targetMs);
                }
            }
        });

        // System Phone Volume Slider
        mVolumeSlider.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override
            public void onProgressChanged(SeekBar seekBar, int progress, boolean fromUser) {
                if (fromUser && mAudioManager != null) {
                    int maxVol = Math.max(1, mAudioManager.getStreamMaxVolume(AudioManager.STREAM_MUSIC));
                    int targetIdx = Math.round((progress / 100.0f) * maxVol);
                    if (progress > 0 && targetIdx == 0) targetIdx = 1;
                    int currentIdx = mAudioManager.getStreamVolume(AudioManager.STREAM_MUSIC);
                    if (targetIdx != currentIdx) {
                        mAudioManager.setStreamVolume(AudioManager.STREAM_MUSIC, targetIdx, 0);
                    }
                    if (targetIdx > 0) {
                        mLastNonZeroVolumeIdx = targetIdx;
                    }
                    updateVolumeDisplay(progress, targetIdx == 0);
                }
            }

            @Override
            public void onStartTrackingTouch(SeekBar seekBar) {
                mIsUserAdjustingVolume = true;
            }

            @Override
            public void onStopTrackingTouch(SeekBar seekBar) {
                mIsUserAdjustingVolume = false;
                syncSystemVolumeUI();
            }
        });

        // System Mute / Unmute Button
        mBtnMute.setOnClickListener(v -> {
            if (mAudioManager == null) return;
            int maxVol = Math.max(1, mAudioManager.getStreamMaxVolume(AudioManager.STREAM_MUSIC));
            int currentIdx = mAudioManager.getStreamVolume(AudioManager.STREAM_MUSIC);
            if (currentIdx > 0) {
                mLastNonZeroVolumeIdx = currentIdx;
                mAudioManager.setStreamVolume(AudioManager.STREAM_MUSIC, 0, 0);
            } else {
                int restoreIdx = mLastNonZeroVolumeIdx > 0 ? Math.min(mLastNonZeroVolumeIdx, maxVol) : Math.max(1, maxVol / 2);
                mAudioManager.setStreamVolume(AudioManager.STREAM_MUSIC, restoreIdx, 0);
            }
            syncSystemVolumeUI();
        });

        // Search Filter
        mTxtSearch.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence s, int start, int before, int count) {
                mTrackAdapter.filter(s.toString());
                updateEmptyState();
            }
            @Override public void afterTextChanged(Editable s) {}
        });

        // Toolbar Buttons
        mBtnAddFiles.setOnClickListener(v -> openAudioFilesPicker());
        mBtnAddFolder.setOnClickListener(v -> openFolderPicker());
        if (mBtnScanDefaultMusic != null) {
            mBtnScanDefaultMusic.setOnClickListener(v -> loadDefaultMusicAsync(true));
        }
        mBtnAddPlaylist.setOnClickListener(v -> openCreatePlaylistDialog());
        mBtnClear.setOnClickListener(v -> confirmClearPlaylist());

        // Playlists Overflow Button ("Плейлисты")
        mBtnAllPlaylists.setOnClickListener(v -> openAllPlaylistsDialog());
        mPlaylistBarContainer.addOnLayoutChangeListener((v, left, top, right, bottom, oldLeft, oldTop, oldRight, oldBottom) -> {
            if ((right - left) != (oldRight - oldLeft)) {
                updatePlaylistsOverflowButtonVisibility();
            }
        });

        // Header Buttons & Nickname & Version Badge
        mBtnSettings.setOnClickListener(v -> openSettingsDialog());
        mBtnHeaderNickname.setOnClickListener(v -> promptNicknameChange());
        findViewById(R.id.btnVersionBadge).setOnClickListener(v -> new VersionHistoryDialog(this).show());
        if (mTxtStatusBarUpdate != null) {
            mTxtStatusBarUpdate.setOnClickListener(v -> checkForUpdates(true));
        }
    }

    @Override
    protected void onResume() {
        super.onResume();
        syncSystemVolumeUI();
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) {
            syncSystemVolumeUI();
        }
    }

    @Override
    public boolean dispatchKeyEvent(KeyEvent event) {
        int keyCode = event.getKeyCode();
        if (keyCode == KeyEvent.KEYCODE_VOLUME_UP || keyCode == KeyEvent.KEYCODE_VOLUME_DOWN || keyCode == KeyEvent.KEYCODE_VOLUME_MUTE) {
            mProgressHandler.post(this::syncSystemVolumeUI);
        }
        return super.dispatchKeyEvent(event);
    }

    private void applySettingsUI() {
        updateCoverImage();
        updateShuffleButtonUI();
        updateRepeatButtonUI();
        syncSystemVolumeUI();
        String nick = mSettings.getNickname();
        mTxtHeaderNickname.setText(nick == null || nick.isEmpty() ? "Регистрация" : nick);
        mPlaylistBarContainer.setVisibility(mSettings.isEnablePlaylists() ? View.VISIBLE : View.GONE);
        mStatusBar.setVisibility(mSettings.isShowPerfStats() ? View.VISIBLE : View.GONE);
        rebuildPlaylistTabs();
    }

    private void updateCoverImage() {
        if (mSettings.getCustomCoverUri() != null && !mSettings.getCustomCoverUri().isEmpty()) {
            try {
                mImgNowPlayingCover.setImageURI(Uri.parse(mSettings.getCustomCoverUri()));
                mImgHeaderLogo.setImageURI(Uri.parse(mSettings.getCustomCoverUri()));
                return;
            } catch (Exception ignored) {}
        }
        int resId = IconAliasManager.getCoverDrawable(mSettings.getPlayerIconStyle());
        mImgNowPlayingCover.setImageResource(resId);
        mImgHeaderLogo.setImageResource(resId);
    }

    private void updateShuffleButtonUI() {
        boolean active = mSettings.isShuffle();
        mBtnShuffle.setBackground(ContextCompat.getDrawable(this, active ? R.drawable.bg_btn_toggle_active : R.drawable.bg_btn_toggle_inactive));
        mImgShuffleIcon.setColorFilter(ContextCompat.getColor(this, active ? R.color.accent_emerald : R.color.text_secondary));
    }

    private void updateRepeatButtonUI() {
        int mode = mSettings.getRepeatMode();
        if (mode == 1) { // Repeat list
            mBtnRepeat.setBackground(ContextCompat.getDrawable(this, R.drawable.bg_btn_toggle_active));
            mImgRepeatIcon.setImageResource(R.drawable.ic_repeat);
            mImgRepeatIcon.setColorFilter(ContextCompat.getColor(this, R.color.accent_emerald));
        } else if (mode == 2) { // Repeat single track
            mBtnRepeat.setBackground(ContextCompat.getDrawable(this, R.drawable.bg_btn_toggle_active));
            mImgRepeatIcon.setImageResource(R.drawable.ic_repeat_one);
            mImgRepeatIcon.setColorFilter(ContextCompat.getColor(this, R.color.accent_emerald));
        } else { // Off
            mBtnRepeat.setBackground(ContextCompat.getDrawable(this, R.drawable.bg_btn_toggle_inactive));
            mImgRepeatIcon.setImageResource(R.drawable.ic_repeat_off);
            mImgRepeatIcon.setColorFilter(ContextCompat.getColor(this, R.color.text_secondary));
        }
    }

    private void syncSystemVolumeUI() {
        if (mAudioManager == null || mIsUserAdjustingVolume) return;
        int maxVol = Math.max(1, mAudioManager.getStreamMaxVolume(AudioManager.STREAM_MUSIC));
        int curVol = mAudioManager.getStreamVolume(AudioManager.STREAM_MUSIC);
        if (curVol > 0) {
            mLastNonZeroVolumeIdx = curVol;
        }
        int pct = Math.round((curVol * 100.0f) / maxVol);
        mVolumeSlider.setProgress(pct);
        updateVolumeDisplay(pct, curVol == 0);
    }

    private void updateVolumeDisplay(int pct, boolean isMuted) {
        mTxtVolumePercent.setText(pct + "%");
        if (isMuted || pct == 0) {
            mImgMuteIcon.setImageResource(R.drawable.ic_volume_mute);
            mImgMuteIcon.setColorFilter(ContextCompat.getColor(this, R.color.text_secondary));
        } else if (pct > 50) {
            mImgMuteIcon.setImageResource(R.drawable.ic_volume_high);
            mImgMuteIcon.setColorFilter(ContextCompat.getColor(this, R.color.accent_emerald));
        } else {
            mImgMuteIcon.setImageResource(R.drawable.ic_volume_low);
            mImgMuteIcon.setColorFilter(ContextCompat.getColor(this, R.color.accent_emerald));
        }
    }

    private void loadActivePlaylistTracks() {
        List<TrackItem> tracks;
        String active = mSettings.getActivePlaylistName();
        if ("Добавленное".equals(active) || active.isEmpty()) {
            tracks = mSettings.getAddedTracks();
        } else {
            tracks = getTracksForPlaylist(active);
        }
        mTrackAdapter.setTracks(tracks);
        updateTrackCountLabel();
        updateEmptyState();
        syncPlaylistToService();
    }

    private List<TrackItem> getTracksForPlaylist(String name) {
        for (PlaylistModel p : mSettings.getPlaylists()) {
            if (p.getName().equals(name)) {
                return p.getTracks();
            }
        }
        return new ArrayList<>();
    }

    private void syncPlaylistToService() {
        if (mAudioService != null) {
            mAudioService.setPlaylist(mTrackAdapter.getOriginalTracks(), mSettings.getLastTrackIndex());
        }
    }

    private void updateTrackCountLabel() {
        int count = mTrackAdapter.getItemCount();
        mTxtTrackCount.setText(String.format(getString(R.string.track_count_format), count));
    }

    private void updateEmptyState() {
        boolean isEmpty = mTrackAdapter.getItemCount() == 0;
        mTxtEmptyPlaylist.setVisibility(isEmpty ? View.VISIBLE : View.GONE);
    }

    private void rebuildPlaylistTabs() {
        mPanelPlaylistTabs.removeAllViews();
        List<String> tabNames = new ArrayList<>();
        tabNames.add("Добавленное");
        for (PlaylistModel pl : mSettings.getPlaylists()) {
            tabNames.add(pl.getName());
        }

        String active = mSettings.getActivePlaylistName();

        for (String name : tabNames) {
            View tabView = getLayoutInflater().inflate(R.layout.item_playlist_tab, mPanelPlaylistTabs, false);
            TextView title = tabView.findViewById(R.id.txtTabTitle);
            View close = tabView.findViewById(R.id.btnTabClose);

            title.setText(name);
            boolean isSelected = name.equals(active);

            if (isSelected) {
                tabView.setBackground(ContextCompat.getDrawable(this, R.drawable.bg_btn_toggle_active));
                title.setTextColor(ContextCompat.getColor(this, R.color.accent_emerald));
            } else {
                tabView.setBackground(ContextCompat.getDrawable(this, R.drawable.bg_btn_flat));
                title.setTextColor(ContextCompat.getColor(this, R.color.text_primary));
            }

            if (!"Добавленное".equals(name)) {
                close.setVisibility(View.VISIBLE);
                close.setOnClickListener(v -> deletePlaylist(name));
            } else {
                close.setVisibility(View.GONE);
            }

            tabView.setOnClickListener(v -> selectPlaylist(name));
            mPanelPlaylistTabs.addView(tabView);
        }

        mPlaylistBarContainer.post(this::updatePlaylistsOverflowButtonVisibility);
    }

    private void updatePlaylistsOverflowButtonVisibility() {
        if (mPlaylistBarContainer == null || mPanelPlaylistTabs == null || mBtnAllPlaylists == null) return;
        int containerWidth = mPlaylistBarContainer.getWidth() - mPlaylistBarContainer.getPaddingLeft() - mPlaylistBarContainer.getPaddingRight();
        if (containerWidth <= 0) return;

        mPanelPlaylistTabs.measure(
                View.MeasureSpec.makeMeasureSpec(0, View.MeasureSpec.UNSPECIFIED),
                View.MeasureSpec.makeMeasureSpec(0, View.MeasureSpec.UNSPECIFIED)
        );
        int tabsWidth = mPanelPlaylistTabs.getMeasuredWidth();
        mBtnAllPlaylists.setVisibility(tabsWidth > containerWidth ? View.VISIBLE : View.GONE);
    }

    private void selectPlaylist(String name) {
        mSettings.setActivePlaylistName(name);
        mSettings.save(this);
        rebuildPlaylistTabs();
        loadActivePlaylistTracks();
    }

    private void openAllPlaylistsDialog() {
        new AllPlaylistsDialog(this, mSettings, new AllPlaylistsDialog.PlaylistActionListener() {
            @Override
            public void onPlaylistSelected(String name) {
                selectPlaylist(name);
            }

            @Override
            public void onPlaylistDeleteRequested(String name) {
                deletePlaylist(name);
            }

            @Override
            public void onCreatePlaylistRequested() {
                openCreatePlaylistDialog();
            }
        }).show();
    }

    private void deletePlaylist(String name) {
        new AlertDialog.Builder(this)
                .setTitle("Удалить плейлист?")
                .setMessage("Вы действительно хотите удалить плейлист «" + name + "»?")
                .setPositiveButton("Удалить", (dialog, which) -> {
                    mSettings.getPlaylists().removeIf(p -> p.getName().equals(name));
                    if (name.equals(mSettings.getActivePlaylistName())) {
                        mSettings.setActivePlaylistName("Добавленное");
                    }
                    mSettings.save(this);
                    rebuildPlaylistTabs();
                    loadActivePlaylistTracks();
                })
                .setNegativeButton("Отмена", null)
                .show();
    }

    private void openAudioFilesPicker() {
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType("audio/*");
        intent.putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
        mPickAudioLauncher.launch(intent);
    }

    private void openFolderPicker() {
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE);
        mPickFolderLauncher.launch(intent);
    }

    private void addUrisToPlaylist(List<Uri> uris) {
        if (uris == null || uris.isEmpty()) return;
        List<TrackItem> currentList = getCurrentActiveTrackList();

        for (Uri u : uris) {
            TrackItem t = MetadataHelper.extractMetadata(this, u);
            currentList.add(t);
        }

        mSettings.save(this);
        loadActivePlaylistTracks();
        Toast.makeText(this, "Добавлено " + uris.size() + " треков", Toast.LENGTH_SHORT).show();
    }

    private void scanFolderAsync(Uri treeUri) {
        Toast.makeText(this, "Сканирование папки...", Toast.LENGTH_SHORT).show();
        new Thread(() -> {
            DocumentFile root = DocumentFile.fromTreeUri(this, treeUri);
            List<TrackItem> found = new ArrayList<>();
            scanDocumentFile(root, found);

            runOnUiThread(() -> {
                List<TrackItem> currentList = getCurrentActiveTrackList();
                currentList.addAll(found);
                mSettings.save(this);
                loadActivePlaylistTracks();
                Toast.makeText(this, "Найдено и добавлено " + found.size() + " аудиофайлов", Toast.LENGTH_SHORT).show();
            });
        }).start();
    }

    private void scanDocumentFile(DocumentFile dir, List<TrackItem> results) {
        if (dir == null || !dir.isDirectory()) return;
        DocumentFile[] files = dir.listFiles();
        for (DocumentFile f : files) {
            if (f.isDirectory()) {
                scanDocumentFile(f, results);
            } else if (f.isFile()) {
                String type = f.getType();
                String name = f.getName();
                if ((type != null && type.startsWith("audio/")) || (name != null && isAudioFileName(name))) {
                    TrackItem item = MetadataHelper.extractMetadata(this, f.getUri());
                    results.add(item);
                }
            }
        }
    }

    private boolean isAudioFileName(String name) {
        String lower = name.toLowerCase();
        return lower.endsWith(".mp3") || lower.endsWith(".wav") || lower.endsWith(".flac")
                || lower.endsWith(".m4a") || lower.endsWith(".aac") || lower.endsWith(".ogg")
                || lower.endsWith(".wma") || lower.endsWith(".opus");
    }

    private List<TrackItem> getCurrentActiveTrackList() {
        String active = mSettings.getActivePlaylistName();
        if ("Добавленное".equals(active) || active.isEmpty()) {
            return mSettings.getAddedTracks();
        } else {
            for (PlaylistModel p : mSettings.getPlaylists()) {
                if (p.getName().equals(active)) {
                    return p.getTracks();
                }
            }
        }
        return mSettings.getAddedTracks();
    }

    private void openCreatePlaylistDialog() {
        new PlaylistDialog(this, name -> {
            PlaylistModel pl = new PlaylistModel(name);
            mSettings.getPlaylists().add(pl);
            mSettings.setActivePlaylistName(name);
            mSettings.save(this);
            rebuildPlaylistTabs();
            loadActivePlaylistTracks();
            Toast.makeText(this, "Плейлист «" + name + "» создан", Toast.LENGTH_SHORT).show();
        }).show();
    }

    private void confirmClearPlaylist() {
        new AlertDialog.Builder(this)
                .setTitle(R.string.dialog_confirm_clear_title)
                .setMessage(R.string.dialog_confirm_clear_msg)
                .setPositiveButton("Очистить", (dialog, which) -> {
                    getCurrentActiveTrackList().clear();
                    mSettings.save(this);
                    loadActivePlaylistTracks();
                    if (mAudioService != null) mAudioService.stop();
                })
                .setNegativeButton("Отмена", null)
                .show();
    }

    private void openSettingsDialog() {
        new SettingsDialog(this, new SettingsDialog.OnSettingsChangeListener() {
            @Override
            public void onPlayerIconChanged(String styleKey) {
                updateCoverImage();
                if (mTrackAdapter != null) mTrackAdapter.notifyDataSetChanged();
            }

            @Override
            public void onPickCustomCoverRequested() {
                Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                intent.addCategory(Intent.CATEGORY_OPENABLE);
                intent.setType("image/*");
                mPickCoverLauncher.launch(intent);
            }

            @Override
            public void onPlaylistsVisibilityChanged(boolean visible) {
                mPlaylistBarContainer.setVisibility(visible ? View.VISIBLE : View.GONE);
                if (visible) {
                    mPlaylistBarContainer.post(() -> updatePlaylistsOverflowButtonVisibility());
                }
            }

            @Override
            public void onPerfStatsToggled(boolean enabled) {
                mStatusBar.setVisibility(enabled ? View.VISIBLE : View.GONE);
            }

            @Override
            public void onNicknameChanged(String newNick) {
                mTxtHeaderNickname.setText(newNick);
            }
        }).show();
    }

    @Override
    public void onTrackClick(TrackItem track, int position) {
        if (mAudioService != null) {
            mAudioService.playTrackAtIndex(position);
        }
    }

    @Override
    public void onTrackOptionsClick(TrackItem track, int position, View anchor) {
        PopupMenu menu = new PopupMenu(this, anchor);
        menu.getMenu().add(0, 1, 0, "Воспроизвести");
        menu.getMenu().add(0, 2, 1, "Добавить в плейлист");
        menu.getMenu().add(0, 3, 2, "Переименовать трек");
        menu.getMenu().add(0, 4, 3, "Удалить из списка");

        menu.setOnMenuItemClickListener(item -> {
            switch (item.getItemId()) {
                case 1:
                    onTrackClick(track, position);
                    return true;
                case 2:
                    showAddToPlaylistDialog(track);
                    return true;
                case 3:
                    new RenameDialog(this, track, newTitle -> {
                        track.setTitle(newTitle);
                        mSettings.save(this);
                        mTrackAdapter.notifyItemChanged(position);
                        if (mAudioService != null && mAudioService.getCurrentIndex() == position) {
                            mTxtNowPlayingTitle.setText(newTitle);
                        }
                    }).show();
                    return true;
                case 4:
                    getCurrentActiveTrackList().remove(track);
                    mSettings.save(this);
                    loadActivePlaylistTracks();
                    return true;
            }
            return false;
        });
        menu.show();
    }

    private void showAddToPlaylistDialog(TrackItem track) {
        List<PlaylistModel> pls = mSettings.getPlaylists();
        if (pls.isEmpty()) {
            Toast.makeText(this, "Сначала создайте плейлист кнопкой «+ Плейлист»", Toast.LENGTH_SHORT).show();
            return;
        }

        String[] names = new String[pls.size()];
        for (int i = 0; i < pls.size(); i++) names[i] = pls.get(i).getName();

        new AlertDialog.Builder(this)
                .setTitle("Добавить «" + track.getTitle() + "» в плейлист:")
                .setItems(names, (dialog, which) -> {
                    pls.get(which).getTracks().add(track);
                    mSettings.save(this);
                    Toast.makeText(this, "Трек добавлен в «" + names[which] + "»", Toast.LENGTH_SHORT).show();
                })
                .setNegativeButton("Отмена", null)
                .show();
    }

    @Override
    public void onTrackChanged(TrackItem track, int index) {
        runOnUiThread(() -> {
            if (track != null) {
                mTxtNowPlayingTitle.setText(track.getTitle());
                mTxtNowPlayingArtist.setText(track.getArtist() + " • " + track.getAlbum());
                mTxtTotalTime.setText(track.getFormattedDuration());
                mTrackAdapter.setPlayingState(index, true);

                // Embedded art or player cover
                Bitmap art = null;
                if (track.getUri() != null) {
                    byte[] raw = MetadataHelper.extractEmbeddedPicture(this, track.getUri());
                    if (raw != null) {
                        try {
                            art = BitmapFactory.decodeByteArray(raw, 0, raw.length);
                        } catch (Exception ignored) {}
                    }
                }
                if (art != null) {
                    mImgNowPlayingCover.setImageBitmap(art);
                } else {
                    updateCoverImage();
                }
            }
            mTxtStatusPlayingIndicator.setText("● ВОСПРОИЗВЕДЕНИЕ");
            mTxtStatusPlayingIndicator.setTextColor(ContextCompat.getColor(this, R.color.accent_emerald));
        });
    }

    @Override
    public void onPlaybackStateChanged(boolean isPlaying) {
        runOnUiThread(() -> {
            mImgPlayPauseIcon.setImageResource(isPlaying ? R.drawable.ic_pause : R.drawable.ic_play);
            mTrackAdapter.setPlayingState(mAudioService != null ? mAudioService.getCurrentIndex() : -1, isPlaying);
            mTxtStatusPlayingIndicator.setText(isPlaying ? "● ВОСПРОИЗВЕДЕНИЕ" : "● НА ПАУЗЕ");
            mTxtStatusPlayingIndicator.setTextColor(ContextCompat.getColor(this, isPlaying ? R.color.accent_emerald : R.color.text_secondary));
        });
    }

    @Override
    public void onProgressUpdate(int currentMs, int totalMs) {
        // Handled by periodic loop
    }

    private void startProgressUpdates() {
        mProgressHandler.postDelayed(new Runnable() {
            @Override
            public void run() {
                if (mAudioService != null && mAudioService.isPlaying() && !mIsUserSeeking) {
                    int pos = mAudioService.getCurrentPosition();
                    int dur = mAudioService.getDuration();
                    if (dur > 0) {
                        int progress = (int) ((pos * 100.0) / dur);
                        mSeekSlider.setProgress(progress);
                        mTxtCurrentTime.setText(MetadataHelper.formatDuration(pos));
                        mTxtTotalTime.setText(MetadataHelper.formatDuration(dur));
                    }
                }
                mProgressHandler.postDelayed(this, 500);
            }
        }, 500);
    }

    private void startStatsMonitor() {
        Handler statsHandler = new Handler(Looper.getMainLooper());
        statsHandler.postDelayed(new Runnable() {
            @Override
            public void run() {
                long totalMem = Runtime.getRuntime().totalMemory();
                long freeMem = Runtime.getRuntime().freeMemory();
                long usedMemMb = (totalMem - freeMem) / (1024 * 1024);
                mTxtStatusStats.setText(String.format(getString(R.string.status_bar_format), usedMemMb));
                statsHandler.postDelayed(this, 3000);
            }
        }, 1000);
    }

    @Override
    protected void onUserLeaveHint() {
        super.onUserLeaveHint();
        // Enter Picture-in-Picture on Android 8.0+ when playback is running!
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && mAudioService != null && mAudioService.isPlaying()) {
            try {
                PictureInPictureParams params = new PictureInPictureParams.Builder()
                        .setAspectRatio(new Rational(16, 9))
                        .build();
                enterPictureInPictureMode(params);
            } catch (Exception ignored) {}
        }
    }

    private void promptFirstRegistration() {
        new NicknameDialog(this, true, newNick -> {
            mSettings.setNickname(newNick);
            mSettings.save(this);
            mTxtHeaderNickname.setText(newNick);
            Toast.makeText(this, "Добро пожаловать в FourteenPlayer, " + newNick + "!", Toast.LENGTH_SHORT).show();
        }).show();
    }

    private void promptNicknameChange() {
        new NicknameDialog(this, false, newNick -> {
            mSettings.setNickname(newNick);
            mSettings.save(this);
            mTxtHeaderNickname.setText(newNick);
            Toast.makeText(this, "Никнейм изменен на: " + newNick, Toast.LENGTH_SHORT).show();
        }).show();
    }

    private void checkForUpdates(boolean showDialog) {
        if (mTxtStatusBarUpdate != null) {
            mTxtStatusBarUpdate.setText("Проверка обновления");
            mTxtStatusBarUpdate.setTextColor(ContextCompat.getColor(this, R.color.text_secondary));
        }
        String currentUpdateTag = getString(R.string.app_update_tag);
        UpdateChecker.checkForUpdatesAsync(currentUpdateTag, (state, info, message) -> {
            if (mTxtStatusBarUpdate != null) {
                mTxtStatusBarUpdate.setText(message);
                if (state == UpdateChecker.State.UPDATE_AVAILABLE || state == UpdateChecker.State.UP_TO_DATE) {
                    mTxtStatusBarUpdate.setTextColor(ContextCompat.getColor(this, R.color.accent_emerald));
                } else {
                    mTxtStatusBarUpdate.setTextColor(ContextCompat.getColor(this, R.color.text_secondary));
                }
            }
            if (showDialog || state == UpdateChecker.State.UPDATE_AVAILABLE) {
                new UpdateDialog(this, state, info, currentUpdateTag).show();
            }
        });
    }

    public void loadDefaultMusicAsync(boolean notifyToast) {
        if (notifyToast) {
            Toast.makeText(this, "Сканирование папки музыки по умолчанию...", Toast.LENGTH_SHORT).show();
        }
        DefaultMusicScanner.scanDefaultMusicAsync(this, tracks -> {
            runOnUiThread(() -> {
                if (tracks != null && !tracks.isEmpty()) {
                    List<TrackItem> current = getCurrentActiveTrackList();
                    int addedCount = 0;
                    Set<String> existing = new HashSet<>();
                    for (TrackItem t : current) {
                        String key = (t.getFilePath() != null ? t.getFilePath() : (t.getTitle() + t.getArtist())).toLowerCase();
                        existing.add(key);
                    }
                    for (TrackItem t : tracks) {
                        String key = (t.getFilePath() != null ? t.getFilePath() : (t.getTitle() + t.getArtist())).toLowerCase();
                        if (!existing.contains(key)) {
                            current.add(t);
                            existing.add(key);
                            addedCount++;
                        }
                    }
                    if (addedCount > 0) {
                        mSettings.save(this);
                        loadActivePlaylistTracks();
                        if (notifyToast) {
                            Toast.makeText(this, "Добавлено " + addedCount + " треков из памяти телефона", Toast.LENGTH_SHORT).show();
                        }
                    } else if (notifyToast) {
                        Toast.makeText(this, "Все найденные треки уже в плейлисте (" + tracks.size() + ")", Toast.LENGTH_SHORT).show();
                    }
                } else if (notifyToast) {
                    Toast.makeText(this, "Музыка в стандартной папке устройства не найдена", Toast.LENGTH_SHORT).show();
                }
            });
        });
    }

    private void requestNecessaryPermissions() {
        List<String> needed = new ArrayList<>();
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            if (ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
                needed.add(Manifest.permission.POST_NOTIFICATIONS);
            }
            if (ContextCompat.checkSelfPermission(this, Manifest.permission.READ_MEDIA_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                needed.add(Manifest.permission.READ_MEDIA_AUDIO);
            }
        } else {
            if (ContextCompat.checkSelfPermission(this, Manifest.permission.READ_EXTERNAL_STORAGE) != PackageManager.PERMISSION_GRANTED) {
                needed.add(Manifest.permission.READ_EXTERNAL_STORAGE);
            }
        }

        if (!needed.isEmpty()) {
            ActivityCompat.requestPermissions(this, needed.toArray(new String[0]), 101);
        } else {
            // Permissions already granted, populate default tracks if playlist is empty
            if (getCurrentActiveTrackList().isEmpty()) {
                loadDefaultMusicAsync(false);
            }
        }
    }

    @Override
    public void onRequestPermissionsResult(int requestCode, @NonNull String[] permissions, @NonNull int[] grantResults) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == 101) {
            if (getCurrentActiveTrackList().isEmpty()) {
                loadDefaultMusicAsync(false);
            }
        }
    }

    @Override
    protected void onDestroy() {
        mProgressHandler.removeCallbacksAndMessages(null);
        try {
            unregisterReceiver(mVolumeReceiver);
        } catch (Exception ignored) {}
        if (mVolumeObserver != null) {
            try {
                getContentResolver().unregisterContentObserver(mVolumeObserver);
            } catch (Exception ignored) {}
        }
        if (mIsBound) {
            unbindService(mConnection);
            mIsBound = false;
        }
        super.onDestroy();
    }
}
