package org.json;

import java.util.*;

/** Only for android/test: the few things of Android's own org.json that ChatNews uses, so it can run on a PC. */
public class JSONObject {
    final Map<String, Object> m;
    JSONObject(Map<String, Object> m) { this.m = m; }
    @SuppressWarnings("unchecked") public JSONObject(String t) { Object o = new Read(t).value(); if (!(o instanceof JSONObject)) throw new RuntimeException("not an object"); m = ((JSONObject) o).m; }
    public String optString(String k) { Object o = m.get(k); return o == null ? "" : String.valueOf(o); }
    public long optLong(String k) { Object o = m.get(k); return o instanceof Number ? ((Number) o).longValue() : 0; }
    public int optInt(String k) { return (int) optLong(k); }
    public boolean optBoolean(String k) { return Boolean.TRUE.equals(m.get(k)); }
    public JSONObject optJSONObject(String k) { Object o = m.get(k); return o instanceof JSONObject ? (JSONObject) o : null; }
    public JSONArray optJSONArray(String k) { Object o = m.get(k); return o instanceof JSONArray ? (JSONArray) o : null; }

    static class Read {
        final String t; int i;
        Read(String t) { this.t = t; }
        char next() { while (t.charAt(i) <= ' ') i++; return t.charAt(i); }
        Object value() {
            char c = next();
            if (c == '{') { i++; Map<String, Object> r = new HashMap<String, Object>(); while (next() != '}') { if (t.charAt(i) == ',') { i++; next(); } String k = string(); next(); i++; r.put(k, value()); } i++; return new JSONObject(r); }
            if (c == '[') { i++; List<Object> r = new ArrayList<Object>(); while (next() != ']') { if (t.charAt(i) == ',') i++; r.add(value()); } i++; return new JSONArray(r); }
            if (c == '"') return string();
            int s = i; while (i < t.length() && ",]} \n".indexOf(t.charAt(i)) < 0) i++;
            String x = t.substring(s, i); if (x.equals("true")) return true; if (x.equals("false")) return false; if (x.equals("null")) return null; return x.matches("-?\\d+") ? (Object) Long.valueOf(x) : Double.valueOf(x);
        }
        String string() {
            next(); i++; StringBuilder b = new StringBuilder();
            for (char c; (c = t.charAt(i++)) != '"'; ) { if (c != '\\') { b.append(c); continue; } c = t.charAt(i++); if (c == 'u') { b.append((char) Integer.parseInt(t.substring(i, i + 4), 16)); i += 4; } else b.append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c == 'b' ? '\b' : c == 'f' ? '\f' : c); }
            return b.toString();
        }
    }
}
