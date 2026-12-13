package com.quillion.mobile;

import android.content.Intent;
import android.provider.Settings;
import android.service.quicksettings.Tile;
import android.service.quicksettings.TileService;

/** The fast button: swipe down in your game and tap "Black screen". */
public class DarkTile extends TileService {
    @Override public void onStartListening() {
        Tile t = getQsTile();
        if (t == null) return;
        t.setState(DarkService.running ? Tile.STATE_ACTIVE : Tile.STATE_INACTIVE);
        t.updateTile();
    }

    @Override public void onClick() {
        if (DarkService.running) { stopService(new Intent(this, DarkService.class)); return; }
        if (!Settings.canDrawOverlays(this)) return; // the app asks for this first
        try { DarkService.start(this); } catch (Exception ignored) { }
    }
}
