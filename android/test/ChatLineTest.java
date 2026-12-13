package com.quillion.mobile;

import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.io.PrintStream;

/**
 * The real ChatLine on a PC, for chat.mjs: one line in = one order, one line out = one thing that happened.
 *   in <code> | start <session> | say <json> | stop        ->  in <answer> | open | closed | text <json> | out
 *   away | here (is the app on the screen?)                ->  show <friend> <name>|<line>|<line> | hide <friend>
 */
public final class ChatLineTest {
    static ChatLine line;
    static volatile boolean away;
    static ChatNews news;

    public static void main(String[] a) throws Exception {
        final PrintStream o = new PrintStream(System.out, true, "UTF-8");
        news = new ChatNews(new ChatNews.Out() {
            @Override public void show(String f, String n, java.util.List<String> l) { StringBuilder b = new StringBuilder("show " + f + " " + n); for (String x : l) b.append('|').append(x); o.println(b); }
            @Override public void hide(String f) { o.println("hide " + f); }
            @Override public void send(String j) { line.send(j); }
        });
        BufferedReader r = new BufferedReader(new InputStreamReader(System.in, "UTF-8"));
        for (String l; (l = r.readLine()) != null; ) {
            int i = l.indexOf(' ');
            String what = i < 0 ? l : l.substring(0, i), v = i < 0 ? "" : l.substring(i + 1);
            if (what.equals("in")) {
                String t;
                try { t = ChatLine.signIn(a[0], v); } catch (Exception e) { t = "{\"error\":\"No connection. Check your internet and try again.\"}"; }
                o.println("in " + t);
            } else if (what.equals("start")) {
                if (line != null) line.stop();
                line = new ChatLine(a[0], v, new ChatLine.Ear() {
                    @Override public void open() { o.println("open"); if (away) news.ask(); }
                    @Override public void closed() { o.println("closed"); }
                    @Override public void text(String t) { if (!news.heard(t, away)) o.println("text " + t); }
                    @Override public void out() { o.println("out"); }
                });
                line.rest = away;
                line.start();
            } else if (what.equals("say")) { if (line == null || !line.send(v)) o.println("closed"); }
            else if (what.equals("away") || what.equals("here")) { away = what.equals("away"); if (!away) news.here(); if (line != null) { line.rest = away; line.send("{\"op\":\"rest\",\"on\":" + away + ",\"n\":" + (ChatNews.MINE + 2) + "}"); if (away) news.ask(); } }
            else if (what.equals("stop") && line != null) { line.stop(); line = null; }
        }
    }
}
