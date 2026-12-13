package com.quillion.mobile;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.Build;
import android.os.IBinder;

/**
 * Keeps the chat line (ChatHub) alive while the app is not on your screen. Only when you turned on chat notifications.
 * Android wants a small notification for that all the time, so you always see that it runs, with a button to turn it off.
 */
public class ChatService extends Service {
    private static final String ON = "chat on";

    static void start(Context c) { c.startForegroundService(new Intent(c, ChatService.class)); }

    @Override public IBinder onBind(Intent i) { return null; }

    @Override public int onStartCommand(Intent intent, int flags, int id) {
        try { front(); } catch (Exception e) { stopSelf(); return START_NOT_STICKY; } // Android does not allow it right now
        boolean off = intent != null && "off".equals(intent.getAction());
        if (off) { ChatHub.set(this).edit().putBoolean("news", false).apply(); ChatHub.quiet(); }
        if (off || !ChatHub.wanted(this)) { stopForeground(true); stopSelf(); return START_NOT_STICKY; }
        ChatHub.back(this);
        return START_STICKY;
    }

    private void front() {
        NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm.getNotificationChannel(ON) == null) nm.createNotificationChannel(new NotificationChannel(ON, "Chat is on", NotificationManager.IMPORTANCE_MIN));
        PendingIntent open = PendingIntent.getActivity(this, 5, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        PendingIntent off = PendingIntent.getService(this, 6, new Intent(this, ChatService.class).setAction("off"), PendingIntent.FLAG_IMMUTABLE);
        Notification n = new Notification.Builder(this, ON).setSmallIcon(android.R.drawable.stat_notify_chat).setColor(0xFF6CB6FF)
            .setContentTitle("Quillion chat is on").setContentText("You hear it when a friend writes").setContentIntent(open).setOngoing(true)
            .addAction(new Notification.Action.Builder(null, "Turn off", off).build()).build();
        if (Build.VERSION.SDK_INT >= 34) startForeground(8, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE); else startForeground(8, n);
    }
}
