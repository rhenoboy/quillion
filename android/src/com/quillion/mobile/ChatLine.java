package com.quillion.mobile;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URL;
import java.nio.charset.Charset;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;

import javax.net.ssl.SSLParameters;
import javax.net.ssl.SSLSocket;
import javax.net.ssl.SSLSocketFactory;

/**
 * The line to the chat server (chat/src/index.js), the same one Quillion on Windows uses. Nothing here runs until you sign
 * in to the chat, and it closes when the app goes away,
 * unless you want chat notifications (ChatHub).
 * Why not the WebSocket of the web page? The server refuses everything that comes from a web page, and the page would then
 * have to know your sign-in. Here it stays in the app. This class uses plain Java only, so android/test can try it on a PC.
 */
final class ChatLine {
    /** Called from the line's own threads. */
    interface Ear {
        void open();
        void closed();
        void text(String t);
        /** The sign-in is not valid any more. */
        void out();
    }

    static final String SERVER = "https://quillion-chat.quillion.workers.dev";
    private static final Charset UTF8 = Charset.forName("UTF-8");
    private static final int MAX = 4000000, QUIET = 30, DEAD = 75; // bytes, and seconds: say "ping" after QUIET, give up after DEAD
    private static final SecureRandom RND = new SecureRandom();

    private final String base, pass;
    private final Ear ear;
    private volatile boolean stopped;
    volatile boolean rest; // connect without being online for your friends (the app is in the background)
    private volatile Socket now;
    private volatile LinkedBlockingQueue<String> out;

    ChatLine(String base, String pass, Ear ear) { this.base = base; this.pass = pass; this.ear = ear; }

    /** Swaps the code from the bot for a sign-in. Gives the answer of the server: {"session":...} or {"error":...}. */
    static String signIn(String base, String code) throws IOException {
        HttpURLConnection c = (HttpURLConnection) new URL(base + "/login").openConnection();
        try {
            c.setRequestMethod("POST"); c.setDoOutput(true); c.setInstanceFollowRedirects(false);
            c.setConnectTimeout(15000); c.setReadTimeout(20000);
            c.setRequestProperty("Content-Type", "application/json"); c.setRequestProperty("User-Agent", "Quillion");
            OutputStream o = c.getOutputStream();
            o.write(("{\"code\":\"" + code.replaceAll("[^A-Za-z0-9_.\\-]", "") + "\"}").getBytes(UTF8)); // a code has nothing else in it
            o.close();
            InputStream in = c.getResponseCode() < 400 ? c.getInputStream() : c.getErrorStream();
            if (in == null) return "{}";
            ByteArrayOutputStream all = new ByteArrayOutputStream(); byte[] b = new byte[4096]; int n;
            while ((n = in.read(b)) > 0 && all.size() < 100000) all.write(b, 0, n);
            return new String(all.toByteArray(), UTF8);
        } finally { c.disconnect(); }
    }

    void start() {
        Thread t = new Thread(new Runnable() { @Override public void run() { loop(); } }, "Quillion chat");
        t.setDaemon(true); t.start();
    }

    /** Closing an encrypted line says goodbye over the network, and Android stops an app that does that on its main thread. */
    void stop() {
        stopped = true; synchronized (this) { notifyAll(); }
        final Socket s = now;
        if (s != null) new Thread(new Runnable() { @Override public void run() { hangUp(s); } }, "Quillion chat bye").start();
    }

    /** Says ping now, or tries again now when the line is lost. */
    void poke() { send("ping"); synchronized (this) { notifyAll(); } }

    /** false = there is no connection right now. */
    boolean send(String text) { LinkedBlockingQueue<String> q = out; return q != null && q.offer(text); }

    private static void hangUp(Socket s) { if (s != null) try { s.close(); } catch (IOException ignored) { } }

    /** Comes back by itself after a lost connection: after 1 second, then 2, 4... up to a minute. */
    private void loop() {
        int wait = 1;
        while (!stopped) {
            boolean refused = false, was = false;
            Socket s = null;
            try {
                s = connect(); now = s;
                if (stopped) return;
                DataInputStream in = new DataInputStream(new BufferedInputStream(s.getInputStream()));
                int status = shake(s, in);
                if (status == 101) {
                    wait = 1; was = true;
                    LinkedBlockingQueue<String> q = new LinkedBlockingQueue<String>(200);
                    Thread w = writer(s, q); out = q;
                    if (!stopped) ear.open();
                    try { refused = listen(s, in) == 4001; } finally { out = null; w.interrupt(); }
                } else refused = status == 401;
            } catch (Exception ignored) { // no internet, or the line broke
            } finally { hangUp(s); now = null; }
            if (stopped) return;
            if (was) ear.closed();
            if (refused) { stopped = true; ear.out(); return; }
            synchronized (this) { if (!stopped) try { wait(wait * 1000L); } catch (InterruptedException e) { return; } }
            wait = Math.min(60, wait * 2);
        }
    }

    private Socket connect() throws IOException {
        URL u = new URL(base);
        boolean safe = "https".equals(u.getProtocol());
        int port = u.getPort() > 0 ? u.getPort() : safe ? 443 : 80;
        Socket s = new Socket();
        try {
            s.connect(new InetSocketAddress(u.getHost(), port), 15000);
            s.setTcpNoDelay(true); s.setSoTimeout(15000);
            if (safe) {
                SSLSocket x = (SSLSocket) ((SSLSocketFactory) SSLSocketFactory.getDefault()).createSocket(s, u.getHost(), port, true);
                SSLParameters p = x.getSSLParameters();
                p.setEndpointIdentificationAlgorithm("HTTPS"); // without this Java does not look whose certificate it is
                x.setSSLParameters(p);
                s = x;
                x.startHandshake();
            }
            return s;
        } catch (IOException e) { hangUp(s); throw e; }
    }

    /** Asks the server to go on as a WebSocket. Gives the HTTP status, 101 is yes. */
    private int shake(Socket s, DataInputStream in) throws Exception {
        byte[] k = new byte[16]; RND.nextBytes(k);
        String key = base64(k);
        s.getOutputStream().write(("GET /live" + (rest ? "?rest=1" : "") + " HTTP/1.1\r\nHost: " + new URL(base).getAuthority() + "\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: "
            + key + "\r\nUser-Agent: Quillion\r\nAuthorization: Bearer " + pass.replaceAll("[^A-Za-z0-9_\\-]", "") + "\r\n\r\n").getBytes(UTF8));
        s.getOutputStream().flush();
        StringBuilder head = new StringBuilder();
        while (head.indexOf("\r\n\r\n") < 0) { if (head.length() > 16000) throw new IOException("odd answer"); head.append((char) in.readUnsignedByte()); }
        String[] lines = head.toString().split("\r\n"), first = lines[0].split(" ");
        int status = first.length > 1 ? Integer.parseInt(first[1]) : 0;
        if (status != 101) return status;
        String want = base64(MessageDigest.getInstance("SHA-1").digest((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").getBytes(UTF8)));
        for (String l : lines) if (l.toLowerCase(java.util.Locale.ROOT).startsWith("sec-websocket-accept:") && l.substring(21).trim().equals(want)) return 101;
        throw new IOException("not our server");
    }

    /** Reads until the line ends. Gives the reason the server gave, or 0. */
    private int listen(Socket s, DataInputStream in) throws IOException {
        s.setSoTimeout(DEAD * 1000); // the server answers every ping, so this much silence means the line is dead
        ByteArrayOutputStream all = new ByteArrayOutputStream();
        while (!stopped) {
            int a = in.readUnsignedByte(), b = in.readUnsignedByte(), op = a & 15;
            long len = b & 127;
            if (len == 126) len = in.readUnsignedShort(); else if (len == 127) len = in.readLong();
            if ((b & 128) != 0 || len < 0 || len + all.size() > MAX) throw new IOException("odd frame"); // a server never masks
            byte[] data = new byte[(int) len];
            in.readFully(data);
            if (op == 8) return data.length > 1 ? (data[0] & 255) << 8 | data[1] & 255 : 0;
            if (op == 9) { write(s, 10, data); continue; }
            if (op > 2) continue;
            all.write(data, 0, data.length);
            if ((a & 128) == 0) continue;
            String t = new String(all.toByteArray(), UTF8);
            all = new ByteArrayOutputStream(); // a big answer does not stay in memory
            if (!t.equals("pong") && !stopped) ear.text(t);
        }
        return 0;
    }

    private Thread writer(final Socket s, final LinkedBlockingQueue<String> q) {
        Thread t = new Thread(new Runnable() {
            @Override public void run() {
                try {
                    while (!stopped) { String x = q.poll(QUIET, TimeUnit.SECONDS); write(s, 1, (x == null ? "ping" : x).getBytes(UTF8)); }
                } catch (Exception e) { hangUp(s); } // the loop connects again
            }
        }, "Quillion chat out");
        t.setDaemon(true); t.start();
        return t;
    }

    private static void write(Socket s, int op, byte[] d) throws IOException {
        int n = d.length, h = n < 126 ? 2 : n < 65536 ? 4 : 10;
        byte[] f = new byte[h + 4 + n], mask = new byte[4];
        RND.nextBytes(mask);
        f[0] = (byte) (128 | op);
        f[1] = (byte) (128 | (h == 2 ? n : h == 4 ? 126 : 127));
        if (h == 4) { f[2] = (byte) (n >> 8); f[3] = (byte) n; }
        if (h == 10) for (int i = 0; i < 4; i++) f[6 + i] = (byte) (n >>> (24 - 8 * i));
        System.arraycopy(mask, 0, f, h, 4);
        for (int i = 0; i < n; i++) f[h + 4 + i] = (byte) (d[i] ^ mask[i & 3]);
        OutputStream o = s.getOutputStream();
        synchronized (s) { o.write(f); o.flush(); }
    }

    private static String base64(byte[] d) { // java.util.Base64 is there from Android 8, the oldest Android this app runs on
        return java.util.Base64.getEncoder().encodeToString(d);
    }
}
