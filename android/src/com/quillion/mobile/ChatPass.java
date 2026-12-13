package com.quillion.mobile;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;

import java.security.KeyStore;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/**
 * Keeps your chat sign-in on this phone. It is encrypted with a key that lives in Android's own key store and never leaves
 * the phone, so a copy of the app's files is worth nothing. The web page never gets to see it.
 */
final class ChatPass {
    private static final String NAME = "quillion chat", HOW = "AES/GCM/NoPadding";
    private final SharedPreferences box;

    ChatPass(Context c) { box = c.getSharedPreferences("chat", Context.MODE_PRIVATE); }

    private static SecretKey key(boolean make) throws Exception {
        KeyStore ks = KeyStore.getInstance("AndroidKeyStore");
        ks.load(null);
        SecretKey k = (SecretKey) ks.getKey(NAME, null);
        if (k != null || !make) return k;
        KeyGenerator g = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        g.init(new KeyGenParameterSpec.Builder(NAME, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return g.generateKey();
    }

    boolean keep(String pass) {
        try {
            Cipher c = Cipher.getInstance(HOW);
            c.init(Cipher.ENCRYPT_MODE, key(true));
            byte[] d = c.doFinal(pass.getBytes("UTF-8"));
            return box.edit().putString("iv", Base64.encodeToString(c.getIV(), Base64.NO_WRAP)).putString("pass", Base64.encodeToString(d, Base64.NO_WRAP)).commit();
        } catch (Exception e) { forget(); return false; }
    }

    /** null = not signed in, or the key is gone (then you sign in again). */
    String get() {
        String iv = box.getString("iv", null), d = box.getString("pass", null);
        if (iv == null || d == null) return null;
        try {
            Cipher c = Cipher.getInstance(HOW);
            c.init(Cipher.DECRYPT_MODE, key(false), new GCMParameterSpec(128, Base64.decode(iv, Base64.NO_WRAP)));
            return new String(c.doFinal(Base64.decode(d, Base64.NO_WRAP)), "UTF-8");
        } catch (Exception e) { forget(); return null; }
    }

    void forget() { box.edit().clear().commit(); }
}
