package com.quillion.mobile;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

/**
 * Decides when a message is worth a notification. It hears everything the chat line hears. While the app is on your screen it
 * only remembers what you saw. Without Android in it, so android/test can try it on a PC.
 */
final class ChatNews {
    interface Out {
        void show(String friend, String name, List<String> lines);
        void hide(String friend);
        void send(String json);
    }

    static final int MINE = 900000000; // the page counts its questions from 1, ours start here
    private final Out out;
    private final Map<String, String> names = new HashMap<String, String>();
    private final Map<String, Long> told = new HashMap<String, Long>(); // the newest message of a friend that you know about
    private final Map<String, List<String>> lines = new HashMap<String, List<String>>(); // what is in the notification now

    ChatNews(Out out) { this.out = out; }

    /** The line is open and the app is not on the screen: who are my friends, and what did I miss? */
    synchronized void ask() { out.send("{\"op\":\"home\",\"n\":" + (MINE + 1) + "}"); }

    /** You opened the app: you see everything there. */
    synchronized void here() { for (String id : new ArrayList<String>(lines.keySet())) drop(id); }

    /** Gives true when this was an answer to a question of our own, so the page does not need it. */
    synchronized boolean heard(String text, boolean away) {
        try {
            JSONObject d = new JSONObject(text);
            String ev = d.optString("ev");
            if (ev.isEmpty()) { if (d.optJSONArray("friends") != null) friends(d.optJSONArray("friends"), away); return d.optInt("re") > MINE; }
            String id = d.optString("with").isEmpty() ? d.optString("id") : d.optString("with");
            if (ev.equals("message")) {
                JSONObject m = d.optJSONObject("m");
                if (m == null) return false;
                if (m.optString("by").equals(id)) got(id, m.optLong("id"), m.optString("text"), away); else drop(id); // you answered on your PC
            } else if (ev.equals("read") || ev.equals("erased")) drop(id);
            else if (ev.equals("friends") && away) ask();
        } catch (Exception ignored) { } // not for us
        return false;
    }

    private void friends(JSONArray l, boolean away) {
        for (int i = 0; i < l.length(); i++) {
            JSONObject f = l.optJSONObject(i);
            if (f == null) continue;
            String id = f.optString("id");
            names.put(id, f.optString("name"));
            JSONObject last = f.optJSONObject("last");
            if (last == null) continue;
            if (f.optInt("unread") > 0 && !last.optBoolean("mine") && !last.optBoolean("gone")) got(id, last.optLong("id"), last.optString("text"), away);
            else { told.put(id, Math.max(last.optLong("id"), known(id))); if (f.optInt("unread") == 0) drop(id); }
        }
    }

    private long known(String id) { Long n = told.get(id); return n == null ? 0 : n; }

    private void got(String id, long nr, String text, boolean away) {
        if (nr <= known(id)) return; // you know this one already
        told.put(id, nr);
        if (!away) return;
        List<String> l = lines.get(id);
        if (l == null) lines.put(id, l = new ArrayList<String>());
        l.add(text.matches(":c-[\\w-]{16}:") ? "Sticker" : text.matches(":q-[a-z]{2,8}:") ? "Sticker: " + text.substring(3, text.length() - 1) : text.length() > 200 ? text.substring(0, 200) : text);
        if (l.size() > 5) l.remove(0);
        String name = names.get(id);
        out.show(id, name == null || name.isEmpty() ? "Quillion" : name, new ArrayList<String>(l));
    }

    private void drop(String id) { if (lines.remove(id) != null) out.hide(id); }
}
