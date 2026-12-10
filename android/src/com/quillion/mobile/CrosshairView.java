package com.quillion.mobile;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Path;
import android.view.View;

import org.json.JSONObject;

/** Draws the crosshair - the same styles as Quillion on PC. Sizes are in dp. */
public class CrosshairView extends View {
    String style = "cross";
    int color = Color.parseColor("#3DDC84");
    float size = 12, thick = 2, gap = 4, opacity = 100, rotation = 0;
    boolean outline = true;
    private final float dp;
    private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG), edge = new Paint(Paint.ANTI_ALIAS_FLAG);

    public CrosshairView(Context c) {
        super(c);
        dp = c.getResources().getDisplayMetrics().density;
    }

    /** Reads a look from JSON: {"style","color","size","thick","gap","outline","opacity","rotation"}. */
    public void apply(String json) {
        try {
            JSONObject o = new JSONObject(json);
            style = o.optString("style", style);
            try { color = Color.parseColor(o.optString("color", "#3DDC84")); } catch (Exception ignored) { }
            size = (float) o.optDouble("size", size);
            thick = (float) o.optDouble("thick", thick);
            gap = (float) o.optDouble("gap", gap);
            outline = o.optBoolean("outline", outline);
            opacity = (float) o.optDouble("opacity", opacity);
            rotation = (float) o.optDouble("rotation", rotation);
        } catch (Exception ignored) { }
        invalidate();
    }

    @Override protected void onDraw(Canvas c) {
        float cx = getWidth() / 2f, cy = getHeight() / 2f;
        int alpha = Math.max(25, Math.min(255, Math.round(opacity * 2.55f)));
        fill.setColor(color); fill.setAlpha(alpha); fill.setStyle(Paint.Style.FILL);
        edge.setColor(Color.BLACK); edge.setAlpha(Math.round(alpha * 0.86f)); edge.setStyle(Paint.Style.FILL);
        float t = thick * dp, s = size * dp, g = gap * dp, h = t / 2f, o = dp; // o = outline width
        c.save();
        c.rotate(rotation + ("x".equals(style) ? 45 : 0), cx, cy);
        switch (style) {
            case "dot":
                dot(c, cx, cy, Math.max(2 * dp, t * 2) / 2f, o);
                break;
            case "circle":
                ring(c, cx, cy, s, t, o);
                dot(c, cx, cy, Math.max(2 * dp, t) / 2f, o);
                break;
            case "ring":
                ring(c, cx, cy, s, t, o);
                break;
            case "square":
                strokeRect(c, cx - s, cy - s, cx + s, cy + s, t, o);
                dot(c, cx, cy, Math.max(2 * dp, t) / 2f, o);
                break;
            case "chevron": {
                Path p = new Path();
                p.moveTo(cx - s, cy + g + s * 0.8f); p.lineTo(cx, cy + g); p.lineTo(cx + s, cy + g + s * 0.8f);
                Paint ps = new Paint(Paint.ANTI_ALIAS_FLAG);
                ps.setStyle(Paint.Style.STROKE); ps.setStrokeJoin(Paint.Join.ROUND); ps.setStrokeCap(Paint.Cap.ROUND);
                if (outline) { ps.setColor(edge.getColor()); ps.setAlpha(edge.getAlpha()); ps.setStrokeWidth(t + 2 * o); c.drawPath(p, ps); }
                ps.setColor(color); ps.setAlpha(alpha); ps.setStrokeWidth(t); c.drawPath(p, ps);
                break;
            }
            default: // cross, crossdot, t, x
                if (!"t".equals(style)) bar(c, cx - h, cy - g - s, cx + h, cy - g, o); // up
                bar(c, cx - h, cy + g, cx + h, cy + g + s, o);                       // down
                bar(c, cx - g - s, cy - h, cx - g, cy + h, o);                       // left
                bar(c, cx + g, cy - h, cx + g + s, cy + h, o);                       // right
                if ("crossdot".equals(style)) dot(c, cx, cy, Math.max(2 * dp, t) / 2f, o);
                break;
        }
        c.restore();
    }

    private void bar(Canvas c, float l, float t, float r, float b, float o) {
        if (outline) c.drawRect(l - o, t - o, r + o, b + o, edge);
        c.drawRect(l, t, r, b, fill);
    }

    private void dot(Canvas c, float cx, float cy, float r, float o) {
        if (outline) c.drawCircle(cx, cy, r + o, edge);
        c.drawCircle(cx, cy, r, fill);
    }

    private void ring(Canvas c, float cx, float cy, float r, float t, float o) {
        Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        p.setStyle(Paint.Style.STROKE);
        if (outline) { p.setColor(edge.getColor()); p.setAlpha(edge.getAlpha()); p.setStrokeWidth(t + 2 * o); c.drawCircle(cx, cy, r, p); }
        p.setColor(fill.getColor()); p.setAlpha(fill.getAlpha()); p.setStrokeWidth(t); c.drawCircle(cx, cy, r, p);
    }

    private void strokeRect(Canvas c, float l, float t, float r, float b, float w, float o) {
        Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        p.setStyle(Paint.Style.STROKE);
        if (outline) { p.setColor(edge.getColor()); p.setAlpha(edge.getAlpha()); p.setStrokeWidth(w + 2 * o); c.drawRect(l, t, r, b, p); }
        p.setColor(fill.getColor()); p.setAlpha(fill.getAlpha()); p.setStrokeWidth(w); c.drawRect(l, t, r, b, p);
    }
}
