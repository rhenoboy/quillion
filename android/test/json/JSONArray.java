package org.json;

import java.util.List;

/** Only for android/test, see JSONObject. */
public class JSONArray {
    final List<Object> l;
    JSONArray(List<Object> l) { this.l = l; }
    public int length() { return l.size(); }
    public JSONObject optJSONObject(int i) { Object o = l.get(i); return o instanceof JSONObject ? (JSONObject) o : null; }
}
