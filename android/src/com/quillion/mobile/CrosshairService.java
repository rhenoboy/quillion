package com.quillion.mobile;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.graphics.PixelFormat;
import android.os.Build;
import android.os.IBinder;
import android.view.Gravity;
import android.view.WindowManager;

/**
 * Keeps the crosshair on top of other apps while you play. The window can't be touched, so every tap goes
 * to the game - Quillion never reads or changes the game itself. A notification with "Stop" stays while it runs.
 */
public class CrosshairService extends Service {
    static boolean running;
    private CrosshairView view;
    private WindowManager wm;
    private WindowManager.LayoutParams lp;

    @Override public IBinder onBind(Intent i) { return null; }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        if (intent != null && "stop".equals(intent.getAction())) { stopSelf(); return START_NOT_STICKY; }
        startInForeground();
        String look = intent != null ? intent.getStringExtra("look") : null;
        float dp = getResources().getDisplayMetrics().density;
        int offX = intent != null ? intent.getIntExtra("offX", 0) : 0, offY = intent != null ? intent.getIntExtra("offY", 0) : 0;
        if (view == null) {
            wm = (WindowManager) getSystemService(Context.WINDOW_SERVICE);
            view = new CrosshairView(this);
            int box = Math.round(200 * dp);
            lp = new WindowManager.LayoutParams(box, box, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
                    WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE
                            | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS,
                    PixelFormat.TRANSLUCENT);
            lp.gravity = Gravity.CENTER;
            if (Build.VERSION.SDK_INT >= 28) lp.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
            if (Build.VERSION.SDK_INT >= 31) lp.alpha = 0.8f; // Android 12+ only lets touches pass through windows up to 80% opaque
            lp.x = Math.round(offX * dp); lp.y = Math.round(offY * dp);
            try { wm.addView(view, lp); } catch (Exception e) { stopSelf(); return START_NOT_STICKY; }
        } else {
            lp.x = Math.round(offX * dp); lp.y = Math.round(offY * dp);
            try { wm.updateViewLayout(view, lp); } catch (Exception ignored) { }
        }
        if (look != null) view.apply(look);
        running = true;
        return START_NOT_STICKY;
    }

    private void startInForeground() {
        NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
        if (Build.VERSION.SDK_INT >= 26 && nm.getNotificationChannel("crosshair") == null)
            nm.createNotificationChannel(new NotificationChannel("crosshair", "Crosshair", NotificationManager.IMPORTANCE_LOW));
        Intent stop = new Intent(this, CrosshairService.class).setAction("stop");
        PendingIntent stopPi = PendingIntent.getService(this, 1, stop, PendingIntent.FLAG_IMMUTABLE);
        PendingIntent open = PendingIntent.getActivity(this, 2, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        Notification n = new Notification.Builder(this, "crosshair")
                .setSmallIcon(android.R.drawable.ic_menu_mylocation)
                .setContentTitle("Quillion crosshair is on")
                .setContentText("Tap Stop to hide it.")
                .setContentIntent(open)
                .setOngoing(true)
                .addAction(new Notification.Action.Builder(null, "Stop", stopPi).build())
                .build();
        if (Build.VERSION.SDK_INT >= 34) startForeground(7, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE);
        else startForeground(7, n);
    }

    @Override public void onDestroy() {
        running = false;
        if (view != null && wm != null) { try { wm.removeView(view); } catch (Exception ignored) { } }
        view = null;
        super.onDestroy();
    }
}
