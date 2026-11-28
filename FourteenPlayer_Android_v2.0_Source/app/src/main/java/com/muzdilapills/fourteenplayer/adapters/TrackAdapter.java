package com.muzdilapills.fourteenplayer.adapters;

import android.content.Context;
import android.view.LayoutInflater;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ImageView;
import android.widget.TextView;
import androidx.annotation.NonNull;
import androidx.core.content.ContextCompat;
import androidx.recyclerview.widget.RecyclerView;
import com.muzdilapills.fourteenplayer.FourteenApp;
import com.muzdilapills.fourteenplayer.R;
import com.muzdilapills.fourteenplayer.models.PlayerSettings;
import com.muzdilapills.fourteenplayer.models.TrackItem;
import com.muzdilapills.fourteenplayer.utils.IconAliasManager;
import java.util.ArrayList;
import java.util.List;

public class TrackAdapter extends RecyclerView.Adapter<TrackAdapter.TrackViewHolder> {

    public interface OnTrackClickListener {
        void onTrackClick(TrackItem track, int position);
        void onTrackOptionsClick(TrackItem track, int position, View anchor);
    }

    private final Context mContext;
    private final List<TrackItem> mOriginalTracks = new ArrayList<>();
    private final List<TrackItem> mFilteredTracks = new ArrayList<>();
    private int mPlayingIndex = -1;
    private boolean mIsPlaying = false;
    private OnTrackClickListener mListener;

    public TrackAdapter(Context context, OnTrackClickListener listener) {
        this.mContext = context;
        this.mListener = listener;
    }

    public void setTracks(List<TrackItem> tracks) {
        mOriginalTracks.clear();
        if (tracks != null) {
            mOriginalTracks.addAll(tracks);
        }
        mFilteredTracks.clear();
        mFilteredTracks.addAll(mOriginalTracks);
        notifyDataSetChanged();
    }

    public void filter(String query) {
        mFilteredTracks.clear();
        if (query == null || query.trim().isEmpty()) {
            mFilteredTracks.addAll(mOriginalTracks);
        } else {
            for (TrackItem t : mOriginalTracks) {
                if (t.matches(query)) {
                    mFilteredTracks.add(t);
                }
            }
        }
        notifyDataSetChanged();
    }

    public void setPlayingState(int playingIndex, boolean isPlaying) {
        this.mPlayingIndex = playingIndex;
        this.mIsPlaying = isPlaying;
        notifyDataSetChanged();
    }

    public List<TrackItem> getFilteredTracks() {
        return mFilteredTracks;
    }

    public List<TrackItem> getOriginalTracks() {
        return mOriginalTracks;
    }

    @NonNull
    @Override
    public TrackViewHolder onCreateViewHolder(@NonNull ViewGroup parent, int viewType) {
        View v = LayoutInflater.from(mContext).inflate(R.layout.item_track, parent, false);
        return new TrackViewHolder(v);
    }

    @Override
    public void onBindViewHolder(@NonNull TrackViewHolder holder, int position) {
        TrackItem track = mFilteredTracks.get(position);
        boolean isActive = (position == mPlayingIndex);

        holder.txtTrackTitle.setText(track.getTitle());
        holder.txtTrackArtist.setText(track.getArtist() + " • " + track.getAlbum());
        holder.txtTrackDuration.setText(track.getFormattedDuration());

        if (isActive) {
            holder.trackRoot.setBackground(ContextCompat.getDrawable(mContext, R.drawable.bg_track_active));
            holder.txtTrackIndex.setVisibility(View.GONE);
            holder.imgTrackPlayingIcon.setVisibility(View.VISIBLE);
            holder.imgTrackPlayingIcon.setImageResource(mIsPlaying ? R.drawable.ic_play : R.drawable.ic_pause);
            holder.imgTrackPlayingIcon.setColorFilter(ContextCompat.getColor(mContext, R.color.accent_emerald));
            holder.txtTrackTitle.setTextColor(ContextCompat.getColor(mContext, R.color.accent_emerald));
        } else {
            holder.trackRoot.setBackground(ContextCompat.getDrawable(mContext, R.drawable.bg_btn_flat));
            holder.imgTrackPlayingIcon.setVisibility(View.GONE);
            holder.txtTrackIndex.setVisibility(View.VISIBLE);
            holder.txtTrackIndex.setText(String.valueOf(position + 1));
            holder.txtTrackIndex.setTextColor(ContextCompat.getColor(mContext, R.color.text_secondary));
            holder.txtTrackTitle.setTextColor(ContextCompat.getColor(mContext, R.color.text_primary));
        }

        // Thumbnail
        PlayerSettings settings = FourteenApp.getInstance().getSettings();
        holder.imgTrackThumb.setImageResource(IconAliasManager.getCoverDrawable(settings.getPlayerIconStyle()));

        holder.itemView.setOnClickListener(v -> {
            if (mListener != null) {
                mListener.onTrackClick(track, position);
            }
        });

        holder.btnTrackOptions.setOnClickListener(v -> {
            if (mListener != null) {
                mListener.onTrackOptionsClick(track, position, holder.btnTrackOptions);
            }
        });
    }

    @Override
    public int getItemCount() {
        return mFilteredTracks.size();
    }

    static class TrackViewHolder extends RecyclerView.ViewHolder {
        View trackRoot;
        TextView txtTrackIndex;
        ImageView imgTrackPlayingIcon;
        ImageView imgTrackThumb;
        TextView txtTrackTitle;
        TextView txtTrackArtist;
        TextView txtTrackDuration;
        View btnTrackOptions;

        public TrackViewHolder(@NonNull View itemView) {
            super(itemView);
            trackRoot = itemView.findViewById(R.id.trackRoot);
            txtTrackIndex = itemView.findViewById(R.id.txtTrackIndex);
            imgTrackPlayingIcon = itemView.findViewById(R.id.imgTrackPlayingIcon);
            imgTrackThumb = itemView.findViewById(R.id.imgTrackThumb);
            txtTrackTitle = itemView.findViewById(R.id.txtTrackTitle);
            txtTrackArtist = itemView.findViewById(R.id.txtTrackArtist);
            txtTrackDuration = itemView.findViewById(R.id.txtTrackDuration);
            btnTrackOptions = itemView.findViewById(R.id.btnTrackOptions);
        }
    }
}
