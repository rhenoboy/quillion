package com.quillion.mobile;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.BroadcastReceiver;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.SharedPreferences;
import android.content.pm.ServiceInfo;
import android.graphics.Color;
import android.graphics.PixelFormat;
import android.media.AudioManager;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.SystemClock;
import android.service.quicksettings.TileService;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowManager;
import android.widget.FrameLayout;
import android.widget.TextView;
import android.widget.Toast;

/**
 * Black screen: a black window over everything, as dark as the phone can go, while your game or download just goes on.
 * Black pixels of an OLED screen are off. It catches every touch, so nothing can be pressed by accident, and it never sends a
 * touch to another app: it does not play for you. Tap twice and it is gone, or press
 * Or "almost black": then you can still play. Android lets touches through a window of another app only when it is at most 80%
 * dark, so that is how dark it gets. Those touches go straight to the game, Quillion does not see them.
 * Going back: press a volume button twice if you chose that (then touching the screen does nothing at all, handy in a pocket).
 */
public class DarkService extends Service {
    static boolean running;
    private final Handler clock = new Handler(Looper.getMainLooper());
    private WindowManager wm;
    private FrameLayout black;
    private TextView words;
    private long started, lastTap;
    private int minutes, loud = -1;
    private boolean byVolume, play;
    private long lastVolume;

    /** Android tells every app that the volume changed, so no extra right is needed for the buttons. */
    private final BroadcastReceiver volume = new BroadcastReceiver() {
        @Override public void onReceive(Context c, Intent i) {
            if (i.getIntExtra("android.media.EXTRA_VOLUME_STREAM_TYPE", -1) != AudioManager.STREAM_MUSIC) return;
            int now = i.getIntExtra("android.media.EXTRA_VOLUME_STREAM_VALUE", -1), was = i.getIntExtra("android.media.EXTRA_PREV_VOLUME_STREAM_VALUE", -1);
            if (now == was) return;
            long at = SystemClock.uptimeMillis();
            if (at - lastVolume > 1500) { lastVolume = at; loud = was; return; }
            lastVolume = 0;
            int back = loud;
            stopSelf();
            if (back >= 0) try { ((AudioManager) getSystemService(AUDIO_SERVICE)).setStreamVolume(AudioManager.STREAM_MUSIC, back, 0); } catch (Exception ignored) { } // as loud as it was
        }
    };

    static SharedPreferences set(Context c) { return c.getSharedPreferences("dark", Context.MODE_PRIVATE); }
    static void start(Context c) { c.startForegroundService(new Intent(c, DarkService.class)); }

    private final Runnable hide = new Runnable() { @Override public void run() { if (words != null) words.setVisibility(View.INVISIBLE); } };
    private final Runnable look = new Runnable() {
        @Override public void run() {
            if (minutes > 0 && SystemClock.elapsedRealtime() - started >= minutes * 60000L) { stopSelf(); return; }
            Intent b = registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
            if (b != null && b.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) == 0 && b.getIntExtra(BatteryManager.EXTRA_LEVEL, 100) * 100 / Math.max(1, b.getIntExtra(BatteryManager.EXTRA_SCALE, 100)) < 20) { Toast.makeText(DarkService.this, "Black screen is off: your battery is under 20%", Toast.LENGTH_LONG).show(); stopSelf(); return; }
            clock.postDelayed(this, 30000);
        }
    };

    @Override public IBinder onBind(Intent i) { return null; }

    @Override public int onStartCommand(Intent intent, int flags, int id) {
        try { front(); } catch (Exception e) { stopSelf(); return START_NOT_STICKY; } // Android does not allow it right now
        if (intent == null || "stop".equals(intent.getAction())) { stopSelf(); return START_NOT_STICKY; }
        if (black != null) return START_NOT_STICKY;
        minutes = set(this).getInt("minutes", 0);
        play = set(this).getBoolean("play", false);
        byVolume = play || set(this).getBoolean("volume", false); // while playing every tap is for the game
        if (play) stopService(new Intent(this, CrosshairService.class)); // two windows of one app together would be too dark, and Android would stop your touches
        started = SystemClock.elapsedRealtime();
        try { cover(); } catch (Exception e) { stopSelf(); return START_NOT_STICKY; } // "Display over other apps" is off
        running = true; tile(this);
        if (byVolume) {
            IntentFilter f = new IntentFilter("android.media.VOLUME_CHANGED_ACTION");
            if (Build.VERSION.SDK_INT >= 33) registerReceiver(volume, f, Context.RECEIVER_EXPORTED); else registerReceiver(volume, f);
        }
        clock.post(look);
        return START_NOT_STICKY;
    }

    private void cover() {
        wm = (WindowManager) getSystemService(Context.WINDOW_SERVICE);
        black = new FrameLayout(this);
        black.setBackgroundColor(Color.BLACK);
        words = new TextView(this);
        words.setText(byVolume ? "Press a volume button twice to go back" : "Tap twice to go back"); words.setTextColor(0xFF8A929C); words.setTextSize(16); words.setGravity(Gravity.CENTER);
        black.addView(words, new FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT));
        black.setOnTouchListener(new View.OnTouchListener() {
            @Override public boolean onTouch(View v, MotionEvent e) {
                if (byVolume || e.getActionMasked() != MotionEvent.ACTION_DOWN) return true;
                long now = SystemClock.uptimeMillis();
                if (now - lastTap < 400) { stopSelf(); return true; }
                lastTap = now; say();
                return true;
            }
        });
        black.setSystemUiVisibility(View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
        WindowManager.LayoutParams lp = new WindowManager.LayoutParams(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.OPAQUE);
        lp.screenBrightness = 0.01f;
        if (play) { lp.flags |= WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE; lp.format = PixelFormat.TRANSLUCENT; lp.alpha = 0.8f; }
        if (Build.VERSION.SDK_INT >= 28) lp.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        wm.addView(black, lp);
        say();
    }

    /** How to get back, for a moment. */
    private void say() { words.setVisibility(View.VISIBLE); clock.removeCallbacks(hide); clock.postDelayed(hide, 4000); }

    private void front() {
        NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm.getNotificationChannel("dark") == null) nm.createNotificationChannel(new NotificationChannel("dark", "Black screen", NotificationManager.IMPORTANCE_LOW));
        PendingIntent stop = PendingIntent.getService(this, 8, new Intent(this, DarkService.class).setAction("stop"), PendingIntent.FLAG_IMMUTABLE);
        Notification n = new Notification.Builder(this, "dark").setSmallIcon(R.drawable.moon).setColor(0xFF6CB6FF).setContentTitle("Black screen is on").setContentText(set(this).getBoolean("play", false) || set(this).getBoolean("volume", false) ? "Press a volume button twice to go back" : "Tap twice on the screen to go back")
                .setOngoing(true).setContentIntent(stop).addAction(new Notification.Action.Builder(null, "Turn off", stop).build()).build();
        if (Build.VERSION.SDK_INT >= 34) startForeground(9, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE); else startForeground(9, n);
    }

    static void tile(Context c) { TileService.requestListeningState(c, new ComponentName(c, DarkTile.class)); }

    @Override public void onDestroy() {
        clock.removeCallbacksAndMessages(null);
        if (black != null && wm != null) try { wm.removeView(black); } catch (Exception ignored) { }
        black = null; words = null;
        if (byVolume && running) try { unregisterReceiver(volume); } catch (Exception ignored) { }
        running = false;
        tile(this);
        super.onDestroy();
    }
}
