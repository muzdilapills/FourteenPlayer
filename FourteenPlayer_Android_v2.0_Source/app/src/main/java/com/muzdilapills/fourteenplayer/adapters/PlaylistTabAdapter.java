package com.muzdilapills.fourteenplayer.adapters;

import android.content.Context;
import android.view.LayoutInflater;
import android.view.View;
import android.view.ViewGroup;
import android.widget.TextView;
import androidx.annotation.NonNull;
import androidx.core.content.ContextCompat;
import androidx.recyclerview.widget.RecyclerView;
import com.muzdilapills.fourteenplayer.R;
import java.util.ArrayList;
import java.util.List;

public class PlaylistTabAdapter extends RecyclerView.Adapter<PlaylistTabAdapter.TabViewHolder> {

    public interface OnTabClickListener {
        void onTabSelected(String tabName, int position);
        void onTabClosed(String tabName, int position);
    }

    private final Context mContext;
    private final List<String> mTabs = new ArrayList<>();
    private String mSelectedTab = "Добавленное";
    private final OnTabClickListener mListener;

    public PlaylistTabAdapter(Context context, OnTabClickListener listener) {
        this.mContext = context;
        this.mListener = listener;
    }

    public void setTabs(List<String> tabs, String selectedTab) {
        mTabs.clear();
        if (tabs != null) mTabs.addAll(tabs);
        this.mSelectedTab = selectedTab;
        notifyDataSetChanged();
    }

    public void setSelectedTab(String tab) {
        this.mSelectedTab = tab;
        notifyDataSetChanged();
    }

    @NonNull
    @Override
    public TabViewHolder onCreateViewHolder(@NonNull ViewGroup parent, int viewType) {
        View v = LayoutInflater.from(mContext).inflate(R.layout.item_playlist_tab, parent, false);
        return new TabViewHolder(v);
    }

    @Override
    public void onBindViewHolder(@NonNull TabViewHolder holder, int position) {
        String name = mTabs.get(position);
        boolean isSelected = name.equals(mSelectedTab);

        holder.txtTabTitle.setText(name);

        if (isSelected) {
            holder.tabRoot.setBackground(ContextCompat.getDrawable(mContext, R.drawable.bg_btn_toggle_active));
            holder.txtTabTitle.setTextColor(ContextCompat.getColor(mContext, R.color.accent_emerald));
        } else {
            holder.tabRoot.setBackground(ContextCompat.getDrawable(mContext, R.drawable.bg_btn_flat));
            holder.txtTabTitle.setTextColor(ContextCompat.getColor(mContext, R.color.text_primary));
        }

        // Show close button for custom playlists (not for default "Добавленное")
        if (!"Добавленное".equals(name)) {
            holder.btnTabClose.setVisibility(View.VISIBLE);
            holder.btnTabClose.setOnClickListener(v -> {
                if (mListener != null) {
                    mListener.onTabClosed(name, position);
                }
            });
        } else {
            holder.btnTabClose.setVisibility(View.GONE);
        }

        holder.itemView.setOnClickListener(v -> {
            if (mListener != null) {
                mListener.onTabSelected(name, position);
            }
        });
    }

    @Override
    public int getItemCount() {
        return mTabs.size();
    }

    static class TabViewHolder extends RecyclerView.ViewHolder {
        View tabRoot;
        TextView txtTabTitle;
        View btnTabClose;

        public TabViewHolder(@NonNull View itemView) {
            super(itemView);
            tabRoot = itemView.findViewById(R.id.tabRoot);
            txtTabTitle = itemView.findViewById(R.id.txtTabTitle);
            btnTabClose = itemView.findViewById(R.id.btnTabClose);
        }
    }
}
