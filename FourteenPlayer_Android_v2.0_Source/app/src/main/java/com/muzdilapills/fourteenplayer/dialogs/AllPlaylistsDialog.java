package com.muzdilapills.fourteenplayer.dialogs;

import android.app.Dialog;
import android.content.Context;
import android.graphics.Color;
import android.graphics.drawable.ColorDrawable;
import android.view.LayoutInflater;
import android.view.View;
import android.view.Window;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import androidx.annotation.NonNull;
import androidx.core.content.ContextCompat;
import com.muzdilapills.fourteenplayer.R;
import com.muzdilapills.fourteenplayer.models.PlayerSettings;
import com.muzdilapills.fourteenplayer.models.PlaylistModel;
import java.util.ArrayList;
import java.util.List;

public class AllPlaylistsDialog extends Dialog {

    public interface PlaylistActionListener {
        void onPlaylistSelected(String name);
        void onPlaylistDeleteRequested(String name);
        void onCreatePlaylistRequested();
    }

    private final Context mContext;
    private final PlayerSettings mSettings;
    private final PlaylistActionListener mListener;
    private final LinearLayout mContainer;

    public AllPlaylistsDialog(@NonNull Context context, PlayerSettings settings, PlaylistActionListener listener) {
        super(context);
        this.mContext = context;
        this.mSettings = settings;
        this.mListener = listener;

        requestWindowFeature(Window.FEATURE_NO_TITLE);
        setContentView(R.layout.dialog_all_playlists);

        if (getWindow() != null) {
            getWindow().setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            getWindow().setLayout(
                    (int) (context.getResources().getDisplayMetrics().widthPixels * 0.92),
                    LinearLayout.LayoutParams.WRAP_CONTENT
            );
        }

        mContainer = findViewById(R.id.panelAllPlaylistsContainer);

        findViewById(R.id.btnCloseAllPlaylists).setOnClickListener(v -> dismiss());
        findViewById(R.id.btnDoneAllPlaylists).setOnClickListener(v -> dismiss());
        findViewById(R.id.btnCreatePlaylistFromPage).setOnClickListener(v -> {
            dismiss();
            if (mListener != null) {
                mListener.onCreatePlaylistRequested();
            }
        });

        populatePlaylists();
    }

    public void populatePlaylists() {
        mContainer.removeAllViews();
        LayoutInflater inflater = LayoutInflater.from(mContext);
        String active = mSettings.getActivePlaylistName();

        List<String> names = new ArrayList<>();
        List<Integer> counts = new ArrayList<>();

        names.add("Добавленное");
        counts.add(mSettings.getAddedTracks().size());

        for (PlaylistModel pl : mSettings.getPlaylists()) {
            names.add(pl.getName());
            counts.add(pl.getTracks().size());
        }

        for (int i = 0; i < names.size(); i++) {
            final String name = names.get(i);
            final int count = counts.get(i);
            boolean isActive = name.equals(active) || ("Добавленное".equals(name) && (active == null || active.isEmpty()));

            View row = inflater.inflate(R.layout.item_playlist_list, mContainer, false);
            View root = row.findViewById(R.id.playlistCardRoot);
            ImageView icon = row.findViewById(R.id.imgPlaylistItemIcon);
            TextView txtName = row.findViewById(R.id.txtPlaylistItemName);
            TextView txtCount = row.findViewById(R.id.txtPlaylistItemCount);
            TextView txtBadge = row.findViewById(R.id.txtPlaylistItemActiveBadge);
            View btnDelete = row.findViewById(R.id.btnDeletePlaylistItem);

            txtName.setText(name);
            txtCount.setText(String.format(mContext.getString(R.string.track_count_format), count));

            if (isActive) {
                root.setBackground(ContextCompat.getDrawable(mContext, R.drawable.bg_track_active));
                txtName.setTextColor(ContextCompat.getColor(mContext, R.color.accent_emerald));
                icon.setColorFilter(ContextCompat.getColor(mContext, R.color.accent_emerald));
                txtBadge.setVisibility(View.VISIBLE);
            } else {
                root.setBackground(ContextCompat.getDrawable(mContext, R.drawable.bg_card_sub));
                txtName.setTextColor(ContextCompat.getColor(mContext, R.color.text_primary));
                icon.setColorFilter(ContextCompat.getColor(mContext, R.color.text_secondary));
                txtBadge.setVisibility(View.GONE);
            }

            if (!"Добавленное".equals(name)) {
                btnDelete.setVisibility(View.VISIBLE);
                btnDelete.setOnClickListener(v -> {
                    dismiss();
                    if (mListener != null) {
                        mListener.onPlaylistDeleteRequested(name);
                    }
                });
            } else {
                btnDelete.setVisibility(View.GONE);
            }

            row.setOnClickListener(v -> {
                dismiss();
                if (mListener != null) {
                    mListener.onPlaylistSelected(name);
                }
            });

            mContainer.addView(row);
        }
    }
}
