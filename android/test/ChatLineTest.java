package com.quillion.mobile;

import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.io.PrintStream;

/**
 * The real ChatLine on a PC, for chat.mjs: one line in = one order, one line out = one thing that happened.
 *   in <code> | start <session> | say <json> | stop        ->  in <answer> | open | closed | text <json> | out
 */
public final class ChatLineTest {
    static ChatLine line;

    public static void main(String[] a) throws Exception {
        final PrintStream o = new PrintStream(System.out, true, "UTF-8");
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
                    @Override public void open() { o.println("open"); }
                    @Override public void closed() { o.println("closed"); }
                    @Override public void text(String t) { o.println("text " + t); }
                    @Override public void out() { o.println("out"); }
                });
                line.start();
            } else if (what.equals("say")) { if (line == null || !line.send(v)) o.println("closed"); }
            else if (what.equals("stop") && line != null) { line.stop(); line = null; }
        }
    }
}
