package com.quillion.mobile;

import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.SystemClock;

import java.util.List;

/**
 * Has the one chat line of this app. The page listens while the app is on your screen. When it goes away the line closes,
 * unless you turned on notifications: then it rests. Your friends do not see you as online for that, and the server only
 * says something when there is a message. No push service of Google or anyone else is used.
 */
final class ChatHub {
    private static final String MSG = "chat messages";
    private static ChatLine line;
    private static boolean open;
    private static ChatLine.Ear page; // null = the app is not on the screen
    private static Context app;
    private static ChatNews news;

    private ChatHub() { }

    static SharedPreferences set(Context c) { return c.getSharedPreferences("chat", Context.MODE_PRIVATE); }
    static boolean wanted(Context c) { return set(c).getBoolean("news", false); }

    /** The app is on the screen. */
    static synchronized void here(Context c, ChatLine.Ear ear) {
        init(c); page = ear; news.here();
        if (line == null) connect(); else { rest(false); if (open) ear.open(); }
    }

    /** The app went away. */
    static synchronized void away(Context c) {
        init(c); page = null;
        if (!wanted(c) || line == null) { stop(); return; }
        rest(true);
        if (open) news.ask();
        alarm();
    }

    /** The service runs again after Android stopped it. */
    static synchronized void back(Context c) { init(c); if (line == null && page == null && wanted(c)) { connect(); alarm(); } }

    /** Notifications were turned off: without the app on the screen there is nothing left to do. */
    static synchronized void quiet() { if (page == null) stop(); }

    static synchronized void stop() { if (line != null) line.stop(); line = null; open = false; }
    static synchronized boolean send(String json) { return line != null && open && line.send(json); }

    /** Now and then while the phone sleeps: is the line still there? */
    static synchronized void poke(Context c) { init(c); if (page != null || !wanted(c)) return; if (line == null) connect(); else line.poke(); alarm(); }

    private static void init(Context c) {
        if (app != null) return;
        app = c.getApplicationContext();
        news = new ChatNews(new ChatNews.Out() {
            @Override public void show(String friend, String name, List<String> lines) { note(friend, name, lines); }
            @Override public void hide(String friend) { man().cancel(friend, 9); }
            @Override public void send(String json) { ChatHub.send(json); }
        });
    }

    private static void rest(boolean on) { line.rest = on; if (open) line.send("{\"op\":\"rest\",\"on\":" + on + ",\"n\":" + (ChatNews.MINE + 2) + "}"); }

    private static void connect() {
        String pass = new ChatPass(app).get();
        if (pass == null) { if (page != null) page.out(); return; }
        final ChatLine[] me = new ChatLine[1]; // an old line that is still closing must not talk through the new one
        me[0] = line = new ChatLine(ChatLine.SERVER, pass, new ChatLine.Ear() {
            @Override public void open() { synchronized (ChatHub.class) { if (line != me[0]) return; open = true; if (page != null) page.open(); else news.ask(); } }
            @Override public void closed() { synchronized (ChatHub.class) { if (line != me[0]) return; open = false; if (page != null) page.closed(); } }
            @Override public void text(String t) { synchronized (ChatHub.class) { if (line != me[0]) return; if (!news.heard(t, page == null) && page != null) page.text(t); } }
            @Override public void out() {
                synchronized (ChatHub.class) {
                    if (line != me[0]) return;
                    line = null; open = false; new ChatPass(app).forget(); app.stopService(new Intent(app, ChatService.class));
                    if (page != null) page.out();
                }
            }
        });
        line.rest = page == null;
        line.start();
    }

    // ------------------------------------------------------------ notifications
    private static NotificationManager man() { return (NotificationManager) app.getSystemService(Context.NOTIFICATION_SERVICE); }

    private static void note(String friend, String name, List<String> lines) {
        NotificationManager nm = man();
        if (nm.getNotificationChannel(MSG) == null) nm.createNotificationChannel(new NotificationChannel(MSG, "Chat messages", NotificationManager.IMPORTANCE_HIGH));
        Intent i = new Intent(app, MainActivity.class).setData(Uri.parse("quillion:" + friend)).putExtra("chat", friend).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        PendingIntent open = PendingIntent.getActivity(app, 3, i, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        String hidden = lines.size() == 1 ? "New message" : lines.size() + " new messages";
        Notification plain = new Notification.Builder(app, MSG).setSmallIcon(android.R.drawable.stat_notify_chat).setContentTitle("Quillion").setContentText(hidden).build();
        Notification.Builder b = new Notification.Builder(app, MSG).setSmallIcon(android.R.drawable.stat_notify_chat).setColor(0xFF6CB6FF).setContentIntent(open).setAutoCancel(true)
            .setCategory(Notification.CATEGORY_MESSAGE).setVisibility(Notification.VISIBILITY_PRIVATE).setPublicVersion(plain); // for a lock screen that hides private things
        if (set(app).getBoolean("text", true)) {
            Notification.InboxStyle all = new Notification.InboxStyle();
            for (String l : lines) all.addLine(l);
            b.setContentTitle(name).setContentText(lines.get(lines.size() - 1)).setStyle(all);
        } else b.setContentTitle("Quillion").setContentText(hidden);
        nm.notify(friend, 9, b.build());
    }

    private static void alarm() {
        AlarmManager am = (AlarmManager) app.getSystemService(Context.ALARM_SERVICE);
        PendingIntent p = PendingIntent.getBroadcast(app, 4, new Intent(app, ChatPoke.class), PendingIntent.FLAG_IMMUTABLE);
        am.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, SystemClock.elapsedRealtime() + 10 * 60000, p);
    }
}
