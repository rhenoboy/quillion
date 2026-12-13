package com.quillion.mobile;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** Wakes the chat line for a few seconds, about every 10 minutes while the phone sleeps (only with chat notifications on). */
public class ChatPoke extends BroadcastReceiver {
    @Override public void onReceive(Context c, Intent i) {
        ChatHub.poke(c);
        final PendingResult r = goAsync(); // keeps the phone awake until a lost line is back and the missed messages are in
        new Thread(new Runnable() {
            @Override public void run() { try { Thread.sleep(8000); } catch (InterruptedException ignored) { } finally { r.finish(); } }
        }, "Quillion chat poke").start();
    }
}
