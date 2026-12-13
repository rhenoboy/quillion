package com.quillion.mobile;

import android.Manifest;
import android.app.Activity;
import android.app.ActivityManager;
import android.app.AppOpsManager;
import android.app.usage.StorageStats;
import android.app.usage.StorageStatsManager;
import android.app.usage.UsageStats;
import android.app.usage.UsageStatsManager;
import android.os.storage.StorageManager;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.drawable.Drawable;
import android.net.ConnectivityManager;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.Uri;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.os.PowerManager;
import android.os.StatFs;
import android.os.SystemClock;
import android.provider.Settings;
import android.util.Base64;
import android.view.Display;
import android.webkit.JavascriptInterface;
import android.webkit.WebChromeClient;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;

/** Quillion Mobile: the screens are a web page (assets/index.html); this class gives that page the phone's tools. */
public class MainActivity extends Activity {
    static final int UNINSTALL = 7, PICTURE = 8;
    private android.webkit.ValueCallback<Uri[]> filePick;
    private WebView web;
    private ChatPass chatPass;
    private String chatFrom = ""; // the friend of the notification you tapped

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().setStatusBarColor(0xFF101317);
        getWindow().setNavigationBarColor(0xFF0C0F12);
        chatPass = new ChatPass(this);
        from(getIntent());
        web = new WebView(this);
        web.setBackgroundColor(0xFF101317);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(true); // only for the one picture you pick yourself
        web.setWebViewClient(new WebViewClient() {
            // links to the web open in the browser, not inside the app
            @Override public boolean shouldOverrideUrlLoading(WebView v, String url) {
                if (url.startsWith("file:///android_asset/")) return false;
                openUrl(url);
                return true;
            }
        });
        web.setWebChromeClient(new WebChromeClient() {
            /** "Add your own sticker": Android's own window to pick one picture. Quillion only gets that one. */
            @Override public boolean onShowFileChooser(WebView v, android.webkit.ValueCallback<Uri[]> cb, FileChooserParams p) {
                if (filePick != null) filePick.onReceiveValue(null);
                filePick = cb;
                try { startActivityForResult(new Intent(Intent.ACTION_GET_CONTENT).addCategory(Intent.CATEGORY_OPENABLE).setType("image/*"), PICTURE); return true; }
                catch (Exception e) { filePick = null; return false; }
            }
        });
        web.addJavascriptInterface(new Bridge(), "Q");
        web.loadUrl("file:///android_asset/index.html");
        setContentView(web);
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[] { Manifest.permission.POST_NOTIFICATIONS }, 1);
    }

    /** The app goes away: the chat line closes, or rests when you want notifications. The page opens it again in onResume. */
    @Override protected void onStop() {
        super.onStop();
        ChatHub.away(this);
        if (web != null) web.evaluateJavascript("window.qChatStopped && qChatStopped()", null);
    }

    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); from(i); }

    private void from(Intent i) { String id = i == null ? null : i.getStringExtra("chat"); if (id != null && id.matches("\\d{15,22}")) chatFrom = id; }

    /** Tells the page what happened in the chat. The text goes over as one quoted piece, so it can never be read as code. */
    void chatTell(final String what, final String text) {
        runOnUiThread(new Runnable() { @Override public void run() { if (web != null) web.evaluateJavascript("window.qChat && qChat('" + what + "', " + JSONObject.quote(text) + ")", null); } });
    }

    private final ChatLine.Ear chatEar = new ChatLine.Ear() {
        @Override public void open() { chatTell("open", ""); }
        @Override public void closed() { chatTell("closed", ""); }
        @Override public void text(String t) { chatTell("text", t); }
        @Override public void out() { chatTell("out", ""); }
    };

    @Override protected void onResume() {
        super.onResume();
        if (web != null) web.evaluateJavascript("window.qResume && qResume()", null);
    }

    /** The answer to "Uninstall this app?", so the page can go on with the next one. */
    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (request == PICTURE && filePick != null) { Uri u = result == RESULT_OK && data != null ? data.getData() : null; filePick.onReceiveValue(u == null ? null : new Uri[] { u }); filePick = null; }
        if (request == UNINSTALL && web != null) web.evaluateJavascript("window.qRemoved && qRemoved(" + (result == RESULT_OK) + ")", null);
    }

    @Override public void onBackPressed() {
        web.evaluateJavascript("window.qBack ? qBack() : false", new android.webkit.ValueCallback<String>() {
            @Override public void onReceiveValue(String v) { if (!"true".equals(v)) finish(); }
        });
    }

    void openUrl(String url) {
        try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url))); } catch (Exception ignored) { }
    }

    /** Everything the page can ask the phone. Each method returns plain text or JSON. */
    class Bridge {
        @JavascriptInterface public String version() {
            try { PackageInfo p = getPackageManager().getPackageInfo(getPackageName(), 0); return p.versionName; } catch (Exception e) { return "?"; }
        }

        @JavascriptInterface public String device() {
            JSONObject o = new JSONObject();
            try {
                o.put("model", Build.MANUFACTURER + " " + Build.MODEL);
                o.put("android", Build.VERSION.RELEASE);
                o.put("sdk", Build.VERSION.SDK_INT);
                o.put("cores", Runtime.getRuntime().availableProcessors());
                ActivityManager am = (ActivityManager) getSystemService(Context.ACTIVITY_SERVICE);
                ActivityManager.MemoryInfo mi = new ActivityManager.MemoryInfo();
                am.getMemoryInfo(mi);
                o.put("ramTotal", mi.totalMem); o.put("ramFree", mi.availMem); o.put("ramLow", mi.lowMemory);
                StatFs fs = new StatFs(Environment.getDataDirectory().getPath());
                o.put("diskTotal", fs.getTotalBytes()); o.put("diskFree", fs.getAvailableBytes());
                Intent bat = registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
                if (bat != null) {
                    int lvl = bat.getIntExtra(BatteryManager.EXTRA_LEVEL, -1), scale = bat.getIntExtra(BatteryManager.EXTRA_SCALE, 100);
                    o.put("battery", lvl >= 0 ? Math.round(lvl * 100f / scale) : -1);
                    int st = bat.getIntExtra(BatteryManager.EXTRA_STATUS, -1);
                    o.put("charging", st == BatteryManager.BATTERY_STATUS_CHARGING || st == BatteryManager.BATTERY_STATUS_FULL);
                    o.put("batteryTemp", bat.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) / 10.0);
                }
                PowerManager pm = (PowerManager) getSystemService(Context.POWER_SERVICE);
                o.put("powerSave", pm.isPowerSaveMode());
                if (Build.VERSION.SDK_INT >= 29) o.put("thermal", pm.getCurrentThermalStatus());
                Display d = getWindowManager().getDefaultDisplay();
                o.put("hz", Math.round(d.getRefreshRate()));
                float max = 0;
                for (Display.Mode m : d.getSupportedModes()) max = Math.max(max, m.getRefreshRate());
                o.put("hzMax", Math.round(max));
                o.put("uptime", SystemClock.elapsedRealtime());
                o.put("anim", Math.round(Settings.Global.getFloat(getContentResolver(), Settings.Global.WINDOW_ANIMATION_SCALE, 1f) * 100) / 100.0);
                o.put("overlay", Settings.canDrawOverlays(MainActivity.this));
                o.put("crosshair", CrosshairService.running);
            } catch (Exception ignored) { }
            return o.toString();
        }

        /** Is Private DNS on right now? Read only: Android lets nobody but you change it. Nothing leaves the phone. */
        @JavascriptInterface public String dns() {
            JSONObject o = new JSONObject();
            try {
                ConnectivityManager cm = (ConnectivityManager) getSystemService(Context.CONNECTIVITY_SERVICE);
                Network n = cm.getActiveNetwork();
                LinkProperties lp = n == null ? null : cm.getLinkProperties(n);
                NetworkCapabilities nc = n == null ? null : cm.getNetworkCapabilities(n);
                boolean known = Build.VERSION.SDK_INT >= 28 && lp != null;
                o.put("known", known);
                o.put("vpn", nc != null && nc.hasTransport(NetworkCapabilities.TRANSPORT_VPN));
                if (known) {
                    String host = lp.getPrivateDnsServerName();
                    o.put("on", lp.isPrivateDnsActive());
                    o.put("host", host == null ? "" : host);
                }
            } catch (Exception ignored) { }
            return o.toString();
        }

        @JavascriptInterface public boolean copy(String text) {
            try { ((ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("Quillion", text)); return true; }
            catch (Exception e) { return false; }
        }

        /** Apps with a home-screen icon; games first. */
        @JavascriptInterface public String apps() {
            JSONArray arr = new JSONArray();
            PackageManager pm = getPackageManager();
            Intent main = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
            List<ResolveInfo> list = pm.queryIntentActivities(main, 0);
            for (ResolveInfo r : list) {
                try {
                    ApplicationInfo ai = r.activityInfo.applicationInfo;
                    if (ai.packageName.equals(getPackageName())) continue;
                    boolean game = ai.category == ApplicationInfo.CATEGORY_GAME || (ai.flags & ApplicationInfo.FLAG_IS_GAME) != 0;
                    JSONObject o = new JSONObject();
                    o.put("name", String.valueOf(r.loadLabel(pm)));
                    o.put("pkg", ai.packageName);
                    o.put("game", game);
                    arr.put(o);
                } catch (Exception ignored) { }
            }
            return arr.toString();
        }

        /** An app's icon as a small PNG (data URL), loaded when its tile is shown. */
        @JavascriptInterface public String icon(String pkg) {
            try {
                Drawable d = getPackageManager().getApplicationIcon(pkg);
                Bitmap bmp = Bitmap.createBitmap(96, 96, Bitmap.Config.ARGB_8888);
                Canvas c = new Canvas(bmp);
                d.setBounds(0, 0, 96, 96);
                d.draw(c);
                ByteArrayOutputStream out = new ByteArrayOutputStream();
                bmp.compress(Bitmap.CompressFormat.PNG, 90, out);
                bmp.recycle();
                return "data:image/png;base64," + Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP);
            } catch (Exception e) { return ""; }
        }

        @JavascriptInterface public boolean launch(String pkg) {
            Intent i = getPackageManager().getLaunchIntentForPackage(pkg);
            if (i == null) return false;
            startActivity(i);
            return true;
        }

        /** Boost & play: Android lets an app close other apps that are resting in the background - nothing more. */
        @JavascriptInterface public String boostAndLaunch(String pkg) {
            ActivityManager am = (ActivityManager) getSystemService(Context.ACTIVITY_SERVICE);
            ActivityManager.MemoryInfo before = new ActivityManager.MemoryInfo();
            am.getMemoryInfo(before);
            int n = 0;
            PackageManager pm = getPackageManager();
            for (ApplicationInfo ai : pm.getInstalledApplications(0)) {
                if (ai.packageName.equals(pkg) || ai.packageName.equals(getPackageName()) || (ai.flags & ApplicationInfo.FLAG_SYSTEM) != 0) continue;
                try { am.killBackgroundProcesses(ai.packageName); n++; } catch (Exception ignored) { }
            }
            ActivityManager.MemoryInfo after = new ActivityManager.MemoryInfo();
            am.getMemoryInfo(after);
            long freed = Math.max(0, after.availMem - before.availMem);
            launch(pkg);
            return "{\"apps\":" + n + ",\"freed\":" + freed + "}";
        }

        /** Opens the right page of the phone's own settings. */
        @JavascriptInterface public boolean settings(String which) {
            String action;
            switch (which) {
                case "battery": action = Settings.ACTION_BATTERY_SAVER_SETTINGS; break;
                case "batteryopt": action = Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS; break;
                case "storage": action = Settings.ACTION_INTERNAL_STORAGE_SETTINGS; break;
                case "display": action = Settings.ACTION_DISPLAY_SETTINGS; break;
                case "developer": action = Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS; break;
                case "dnd": action = "android.settings.ZEN_MODE_SETTINGS"; break;
                case "apps": action = Settings.ACTION_MANAGE_APPLICATIONS_SETTINGS; break;
                case "network": action = Settings.ACTION_WIRELESS_SETTINGS; break; // Private DNS is in here
                case "update": action = "android.settings.SYSTEM_UPDATE_SETTINGS"; break;
                default: action = Settings.ACTION_SETTINGS;
            }
            try { startActivity(new Intent(action)); return true; }
            catch (Exception e) { try { startActivity(new Intent(Settings.ACTION_SETTINGS)); } catch (Exception ignored) { } return false; }
        }

        @JavascriptInterface public void appInfo(String pkg) {
            try { startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + pkg))); } catch (Exception ignored) { }
        }

        @JavascriptInterface public boolean canOverlay() { return Settings.canDrawOverlays(MainActivity.this); }

        @JavascriptInterface public void askOverlay() {
            try { startActivity(new Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:" + getPackageName()))); } catch (Exception ignored) { }
        }

        /** Shows (or updates) the crosshair over other apps. look = JSON, offsets in dp. */
        @JavascriptInterface public boolean crosshair(String look, int offX, int offY) {
            if (!Settings.canDrawOverlays(MainActivity.this)) return false;
            if (DarkService.running && darkPlay()) stopService(new Intent(MainActivity.this, DarkService.class)); // together they are too dark to touch through
            Intent i = new Intent(MainActivity.this, CrosshairService.class).putExtra("look", look).putExtra("offX", offX).putExtra("offY", offY);
            startForegroundService(i);
            return true;
        }

        @JavascriptInterface public void crosshairOff() { stopService(new Intent(MainActivity.this, CrosshairService.class)); }

        @JavascriptInterface public boolean crosshairOn() { return CrosshairService.running; }

        @JavascriptInterface public void open(String url) { openUrl(url); }

        // ------------------------------------------------------------ black screen
        @JavascriptInterface public boolean dark() {
            if (!Settings.canDrawOverlays(MainActivity.this)) return false;
            DarkService.start(MainActivity.this);
            return true;
        }

        @JavascriptInterface public int darkTime() { return DarkService.set(MainActivity.this).getInt("minutes", 0); }
        @JavascriptInterface public boolean darkPlay() { return DarkService.set(MainActivity.this).getBoolean("play", false); }
        @JavascriptInterface public void darkPlaySet(boolean on) { DarkService.set(MainActivity.this).edit().putBoolean("play", on).apply(); }
        @JavascriptInterface public boolean darkVolume() { return DarkService.set(MainActivity.this).getBoolean("volume", false); }
        @JavascriptInterface public void darkVolumeSet(boolean on) { DarkService.set(MainActivity.this).edit().putBoolean("volume", on).apply(); }
        @JavascriptInterface public void darkTimeSet(int minutes) { DarkService.set(MainActivity.this).edit().putInt("minutes", Math.max(0, Math.min(720, minutes))).apply(); }

        /** Android 13 and newer can ask "Add this button?". false = you add it yourself. */
        @JavascriptInterface public boolean darkTile() {
            if (Build.VERSION.SDK_INT < 33) return false;
            runOnUiThread(new Runnable() {
                @Override public void run() {
                    try {
                        ((android.app.StatusBarManager) getSystemService(android.app.StatusBarManager.class)).requestAddTileService(new android.content.ComponentName(MainActivity.this, DarkTile.class), "Black screen",
                            android.graphics.drawable.Icon.createWithResource(MainActivity.this, R.drawable.moon), getMainExecutor(), new java.util.function.Consumer<Integer>() { @Override public void accept(Integer r) { } });
                    } catch (Exception ignored) { }
                }
            });
            return true;
        }

        // ------------------------------------------------------------ chat (assets/chat.js). The page never gets the sign-in itself
        @JavascriptInterface public boolean chatOn() { return chatPass.get() != null; }

        @JavascriptInterface public void chatIn(final String code) {
            new Thread(new Runnable() {
                @Override public void run() {
                    String say;
                    try {
                        JSONObject d = new JSONObject(ChatLine.signIn(ChatLine.SERVER, code));
                        String pass = d.optString("session");
                        if (pass.isEmpty()) say = new JSONObject().put("error", d.optString("error", "That did not work. Try it again.")).toString();
                        else if (!chatPass.keep(pass)) say = "{\"error\":\"This phone could not save your sign-in safely, so you are not signed in.\"}";
                        else say = "{\"ok\":true}";
                    } catch (Exception e) { say = "{\"error\":\"No connection. Check your internet and try again.\"}"; }
                    chatTell("in", say);
                }
            }, "Quillion chat sign-in").start();
        }

        @JavascriptInterface public void chatGo() { ChatHub.here(MainActivity.this, chatEar); if (ChatHub.wanted(MainActivity.this)) ChatService.start(MainActivity.this); }

        @JavascriptInterface public void chatSay(String json) {
            if (!ChatHub.send(json)) chatTell("closed", "");
        }

        @JavascriptInterface public void chatForget() { ChatHub.stop(); chatPass.forget(); stopService(new Intent(MainActivity.this, ChatService.class)); }

        /** Which conversation to open, after you tapped a notification. Only once. */
        @JavascriptInterface public String chatFrom() { String id = chatFrom; chatFrom = ""; return id; }

        /** Chat notifications: on, the text in it, if Android allows them, and if the chat may stay awake. */
        @JavascriptInterface public String chatNews() {
            JSONObject o = new JSONObject();
            try {
                o.put("on", ChatHub.wanted(MainActivity.this)); o.put("text", ChatHub.set(MainActivity.this).getBoolean("text", true));
                o.put("allowed", ((android.app.NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE)).areNotificationsEnabled());
                o.put("awake", ((PowerManager) getSystemService(Context.POWER_SERVICE)).isIgnoringBatteryOptimizations(getPackageName()));
            } catch (Exception ignored) { }
            return o.toString();
        }

        @JavascriptInterface public void chatNewsSet(boolean on, boolean text) {
            ChatHub.set(MainActivity.this).edit().putBoolean("news", on).putBoolean("text", text).commit();
            if (on) ChatService.start(MainActivity.this); else stopService(new Intent(MainActivity.this, ChatService.class));
        }

        /** Android's own questions: may Quillion show notifications, and may it stay awake. You answer them. */
        @JavascriptInterface public void chatAsk(String what) {
            try {
                if (what.equals("awake")) startActivity(new Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + getPackageName())));
                else startActivity(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, getPackageName()));
            } catch (Exception ignored) { }
        }

        // ------------------------------------------------------------ free up space: apps you can remove
        /** "Usage access" lets Quillion see each app's real size and when you last used it (you turn it on yourself). */
        @JavascriptInterface public boolean canUsage() {
            try {
                AppOpsManager ops = (AppOpsManager) getSystemService(Context.APP_OPS_SERVICE);
                int mode = Build.VERSION.SDK_INT >= 29
                    ? ops.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, android.os.Process.myUid(), getPackageName())
                    : ops.checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, android.os.Process.myUid(), getPackageName());
                return mode == AppOpsManager.MODE_ALLOWED;
            } catch (Exception e) { return false; }
        }

        @JavascriptInterface public void askUsage() {
            try { startActivity(new Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS, Uri.parse("package:" + getPackageName()))); }
            catch (Exception e) { try { startActivity(new Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS)); } catch (Exception ignored) { } }
        }

        /** Every app you installed yourself (system apps can't be removed): name, size, last used, installed. */
        @JavascriptInterface public String storage() {
            JSONArray arr = new JSONArray();
            PackageManager pm = getPackageManager();
            boolean usage = canUsage();
            Map<String, Long> lastUsed = new HashMap<String, Long>();
            if (usage) {
                try {
                    UsageStatsManager um = (UsageStatsManager) getSystemService(Context.USAGE_STATS_SERVICE);
                    long now = System.currentTimeMillis();
                    Map<String, UsageStats> stats = um.queryAndAggregateUsageStats(now - 365L * 86400000L, now);
                    for (Map.Entry<String, UsageStats> e : stats.entrySet()) lastUsed.put(e.getKey(), e.getValue().getLastTimeUsed());
                } catch (Exception ignored) { }
            }
            StorageStatsManager ssm = usage ? (StorageStatsManager) getSystemService(Context.STORAGE_STATS_SERVICE) : null;
            Intent main = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
            HashSet<String> seen = new HashSet<String>();
            for (ResolveInfo r : pm.queryIntentActivities(main, 0)) {
                try {
                    ApplicationInfo ai = r.activityInfo.applicationInfo;
                    if (!seen.add(ai.packageName) || ai.packageName.equals(getPackageName())) continue;
                    if ((ai.flags & ApplicationInfo.FLAG_SYSTEM) != 0) continue; // comes with the phone - can't be removed
                    long size = 0, data = -1;
                    if (ssm != null) {
                        try {
                            StorageStats st = ssm.queryStatsForPackage(StorageManager.UUID_DEFAULT, ai.packageName, android.os.Process.myUserHandle());
                            size = st.getAppBytes() + st.getDataBytes() + st.getCacheBytes();
                            data = st.getDataBytes() + st.getCacheBytes();
                        } catch (Exception ignored) { }
                    }
                    if (size == 0) { // without usage access: the size of the app files only
                        size = new File(ai.sourceDir).length();
                        if (ai.splitSourceDirs != null) for (String s : ai.splitSourceDirs) size += new File(s).length();
                    }
                    PackageInfo pi = pm.getPackageInfo(ai.packageName, 0);
                    JSONObject o = new JSONObject();
                    o.put("name", String.valueOf(r.loadLabel(pm)));
                    o.put("pkg", ai.packageName);
                    o.put("game", ai.category == ApplicationInfo.CATEGORY_GAME || (ai.flags & ApplicationInfo.FLAG_IS_GAME) != 0);
                    o.put("size", size);
                    o.put("data", data);
                    Long lu = lastUsed.get(ai.packageName);
                    o.put("used", lu != null ? lu : 0);
                    o.put("installed", pi.firstInstallTime);
                    arr.put(o);
                } catch (Exception ignored) { }
            }
            try {
                JSONObject out = new JSONObject();
                out.put("usage", usage);
                out.put("apps", arr);
                return out.toString();
            } catch (Exception e) { return "{\"usage\":false,\"apps\":[]}"; }
        }

        @JavascriptInterface public boolean installed(String pkg) {
            try { getPackageManager().getPackageInfo(pkg, 0); return true; } catch (Exception e) { return false; }
        }

        /** Opens Android's own "Uninstall this app?" question - you always confirm it yourself. */
        @JavascriptInterface public void uninstall(String pkg) {
            try { startActivityForResult(new Intent(Intent.ACTION_UNINSTALL_PACKAGE, Uri.parse("package:" + pkg)).putExtra(Intent.EXTRA_RETURN_RESULT, true), UNINSTALL); }
            catch (Exception e) { try { startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + pkg))); } catch (Exception ignored) { } }
        }
    }
}
