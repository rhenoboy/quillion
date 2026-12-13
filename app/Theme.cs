// Quillion - theme engine. Every colour in the UI is a DynamicResource, so a new look applies instantly.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Pulse
{
    class AccentPreset
    {
        public string Name, A1, A2;
        public AccentPreset(string n, string a1, string a2) { Name = n; A1 = a1; A2 = a2; }
    }

    static class Theme
    {
        public static readonly AccentPreset[] Accents =
        {
            new AccentPreset("Sky",     "#6CB6FF", "#3E7FC4"),
            new AccentPreset("Crimson", "#FF2E4D", "#A50E2A"),
            new AccentPreset("Ember",   "#FF7A1A", "#C2301A"),
            new AccentPreset("Sakura",  "#FF5CA8", "#B02C7E"),
            new AccentPreset("Violet",  "#8B7CFF", "#4F6BFF"),
            new AccentPreset("Ocean",   "#4F9BFF", "#2348C8"),
            new AccentPreset("Cyan",    "#2DE1FC", "#0E86B0"),
            new AccentPreset("Toxic",   "#A3E635", "#1F9D55"),
            new AccentPreset("Gold",    "#FACC15", "#D9730B"),
            new AccentPreset("Mono",    "#ECECF1", "#7C7C88"),
        };

        /// name, description
        public static readonly string[][] Looks =
        {
            new[] { "Quillion", "Calm and flat, with one colour" },
            new[] { "Glass",  "Frosted see-through panels over a glowing background" },
            new[] { "Neon",   "Glass with glowing coloured edges" },
            new[] { "Solid",  "Clean, flat dark panels" },
            new[] { "AMOLED", "Pure black, easy on the eyes and on OLED screens" },
            new[] { "Terminal", "Old-school computer screen: glowing letters, scanlines" },
            new[] { "Pop", "Bright and loud: thick outlines, bold colour blocks" },
            new[] { "Blueprint", "A technical drawing: blue grid paper, white ink" },
        };

        public static Color Acc1 = C("#FF2E4D"), Acc2 = C("#A50E2A");
        public static string Look = "Quillion";

        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        public static Color A(Color c, byte alpha) { return Color.FromArgb(alpha, c.R, c.G, c.B); }
        public static Color Lerp(Color a, Color b, double t)
        {
            return Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }
        public static double Luma(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }

        public static bool TryParse(string hex, out Color c)
        {
            c = Colors.Black;
            if (string.IsNullOrEmpty(hex)) return false;
            hex = hex.Trim();
            if (!hex.StartsWith("#")) hex = "#" + hex;
            if (hex.Length != 7) return false;
            int v;
            if (!int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        /// Accent pair from a preset name or a custom "#RRGGBB".
        public static void ResolveAccent(string value, out Color a1, out Color a2)
        {
            foreach (var p in Accents)
                if (string.Equals(p.Name, value, StringComparison.OrdinalIgnoreCase)) { a1 = C(p.A1); a2 = C(p.A2); return; }
            Color c;
            if (TryParse(value, out c)) { a1 = c; a2 = Lerp(c, Colors.Black, 0.42); return; }
            a1 = C(Accents[0].A1); a2 = C(Accents[0].A2);
        }

        static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static SolidColorBrush B(string hex) { return B(C(hex)); }
        static LinearGradientBrush G(Color a, Color b, double angle45 = 1)
        {
            var g = new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, angle45));
            g.Freeze();
            return g;
        }

        /// Top-to-bottom gradient: light falls on the top edge, like glass.
        static LinearGradientBrush GV(Color top, Color bottom) { var g = new LinearGradientBrush(top, bottom, 90); g.Freeze(); return g; }

        public static void Apply(ResourceDictionary r, string look, Color a1, Color a2, bool sharp)
        {
            Look = look; Acc1 = a1; Acc2 = a2;
            Fill(r, look, a1, a2, sharp);
        }

        /// Looks that show the soft coloured glow behind the panels.
        public static bool Glows(string look) { return look == "Glass" || look == "Neon" || look == "Solid"; }
        public static bool IsLight(string look) { return look == "Pop"; }

        /// A repeating pattern drawn under everything: grid lines, scanlines or dots.
        static Brush Pattern(Color bg, Color ink, double cell, string kind)
        {
            var g = new GeometryGroup();
            if (kind == "dots") g.Children.Add(new EllipseGeometry(new Point(cell / 2, cell / 2), 1.3, 1.3));
            else
            {
                g.Children.Add(new RectangleGeometry(new Rect(0, 0, cell, 1)));
                if (kind == "grid") g.Children.Add(new RectangleGeometry(new Rect(0, 0, 1, cell)));
            }
            var dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(B(bg), null, new RectangleGeometry(new Rect(0, 0, cell, cell))));
            dg.Children.Add(new GeometryDrawing(B(ink), null, g));
            var db = new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, cell, cell), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
            db.Freeze();
            return db;
        }

        static void Set(ResourceDictionary r, string keys, params object[] values)
        {
            var k = keys.Split(' ');
            for (int i = 0; i < k.Length; i++) r[k[i]] = values[i] is Color ? B((Color)values[i]) : values[i];
        }

        /// Fills every colour, font and shape resource of a look (also used for the little previews in Settings).
        public static void Fill(ResourceDictionary r, string look, Color a1, Color a2, bool sharp)
        {
            Color white = Colors.White, black = Colors.Black;
            const string surf = "Base Side Bar CardBg CardBorder Inset Line GhostBg GhostBorder GhostHover GhostPressed NavHover Track Thumb HeroBg HeroBorder HeroTrack";
            const string text = "Text Title SubText Muted HeroSub HeroText";
            string head = "Segoe UI Variable Display, Segoe UI", body = "Segoe UI Variable Text, Segoe UI";
            double rc = sharp ? 4 : 16, rh = sharp ? 4 : 20, rb = sharp ? 3 : 10, rr = sharp ? 3 : 11, rs = sharp ? 2 : 6, thick = 1;
            Brush grad = G(a1, a2, 1); Color accText = Lerp(a1, white, 0.3), onAcc = Luma(a1) > 0.62 ? C("#111114") : white, cap = C("#1FFFFFFF");

            switch (look)
            {
                case "Quillion": // the look of the website: ink, flat surfaces, thin lines, and colour only where it means something
                {
                    Color card = C("#171B21"), key = C("#262E38");
                    Set(r, surf, B("#101317"), C("#0C0F12"), C("#0C0F12"), B(card), B(card),
                        C("#1F252D"), C("#262D36"), key, key, C("#313B47"), C("#1E252D"), C("#181D23"),
                        C("#2A323C"), C("#3A4450"), B(Colors.Transparent), B(Colors.Transparent), C("#2A323C"));
                    Set(r, text, C("#EEF1F5"), C("#EEF1F5"), C("#AEB7C3"), C("#84909D"), C("#AEB7C3"), C("#EEF1F5"));
                    rc = sharp ? 2 : 12; rb = sharp ? 2 : 8; rr = sharp ? 2 : 8; thick = 0;
                    grad = B(a1);
                    break;
                }
                case "Terminal": // old-school phosphor screen: one colour glowing on black, scanlines, monospace, square
                {
                    Color bg = C("#030503");
                    Set(r, surf, Pattern(bg, A(a1, 0x0C), 3, "lines"), Lerp(bg, a1, 0.03), Lerp(bg, a1, 0.03), B(Lerp(bg, a1, 0.05)), B(A(a1, 0x66)),
                        Lerp(bg, a1, 0.07), A(a1, 0x33), Lerp(bg, a1, 0.08), A(a1, 0x70), Lerp(bg, a1, 0.18), Lerp(bg, a1, 0.04), Lerp(bg, a1, 0.11),
                        Lerp(bg, a1, 0.16), A(a1, 0x80), B(Lerp(bg, a1, 0.10)), B(a1), A(a1, 0x33));
                    Set(r, text, Lerp(a1, white, 0.62), Lerp(a1, white, 0.4), Lerp(a1, white, 0.25), A(a1, 0x90), Lerp(a1, white, 0.45), Lerp(a1, white, 0.7));
                    head = body = "Consolas, Courier New";
                    rc = rh = rb = rr = rs = 0; grad = B(a1); onAcc = black; accText = Lerp(a1, white, 0.35);
                    break;
                }
                case "Pop": // bright and loud: cream paper, halftone dots, thick black outlines, solid colour blocks
                {
                    Color bg = C("#FFF3E0"), ink = C("#141414");
                    Set(r, surf, Pattern(bg, A(ink, 0x16), 16, "dots"), Lerp(bg, a1, 0.07), Lerp(bg, a1, 0.07), B(white), B(ink),
                        C("#FFF8EE"), A(ink, 0x24), white, ink, Lerp(white, a1, 0.14), Lerp(white, a1, 0.26), A(ink, 0x0F),
                        C("#E9DFCF"), A(ink, 0x70), B(ink), B(ink), A(white, 0x2A)); // the hero is a solid black block: colour buttons pop on it
                    Set(r, text, ink, ink, C("#4A4640"), C("#7A7265"), A(white, 0xEE), white);
                    head = "Bahnschrift, Segoe UI"; thick = 2; rc = sharp ? 2 : 14; rh = sharp ? 2 : 18;
                    accText = Lerp(a1, black, 0.12); cap = A(ink, 0x16);
                    break;
                }
                case "Blueprint": // a technical drawing: blue paper with a fine grid, see-through cards, white ink
                {
                    Color bg = C("#0B2A55");
                    Set(r, surf, Pattern(bg, A(white, 0x11), 24, "grid"), A(Lerp(bg, black, 0.3), 0xE6), A(Lerp(bg, black, 0.3), 0xD0), B(A(white, 0x07)), B(A(white, 0x60)),
                        A(white, 0x0A), A(white, 0x1E), A(white, 0x10), A(white, 0x55), A(white, 0x1E), A(white, 0x08), A(white, 0x12),
                        A(white, 0x22), A(white, 0x55), B(A(white, 0x0E)), B(a1), A(white, 0x28));
                    Set(r, text, C("#EAF2FF"), white, C("#A9C1E6"), C("#7894C2"), C("#D8E6FF"), white);
                    head = "Consolas, Courier New"; rc = rh = 3; rb = rr = 2; rs = 1; accText = Lerp(a1, white, 0.45);
                    break;
                }
                case "Glass":
                case "Neon":
                {
                    bool neon = look == "Neon";
                    Set(r, surf, B(Lerp(C("#060608"), a1, 0.03)), A(Lerp(C("#0B0B0F"), a1, 0.04), 0xB8), A(C("#0A0A0D"), 0xA0), GV(C("#15FFFFFF"), C("#09FFFFFF")),
                        neon ? (Brush)GV(A(a1, 0x70), A(a1, 0x28)) : GV(C("#33FFFFFF"), C("#0AFFFFFF")),
                        C("#0BFFFFFF"), C("#14FFFFFF"), C("#12FFFFFF"), C("#1FFFFFFF"), C("#1CFFFFFF"), C("#08FFFFFF"), C("#0FFFFFFF"),
                        C("#1AFFFFFF"), C("#33FFFFFF"), G(A(a1, neon ? (byte)0x52 : (byte)0x3C), A(a2, 0x10), 1), B(A(a1, neon ? (byte)0xA0 : (byte)0x55)), C("#1FFFFFFF"));
                    Set(r, text, C("#F3F3F6"), neon ? Lerp(a1, white, 0.55) : C("#DCDCE4"), C("#A3A3B0"), C("#70707D"), A(Lerp(a1, white, 0.72), 0xE0), white);
                    break;
                }
                default: // Solid and AMOLED
                {
                    bool am = look == "AMOLED";
                    Color bg = am ? black : C("#0D0D11"), card = am ? C("#0A0A0C") : C("#16161B");
                    Set(r, surf, B(bg), am ? black : C("#111115"), am ? black : C("#0F0F13"), GV(Lerp(card, white, am ? 0.02 : 0.035), card),
                        GV(am ? C("#222228") : C("#2E2E37"), am ? C("#141418") : C("#1F1F26")),
                        am ? C("#111114") : C("#1C1C22"), am ? C("#141418") : C("#1E1E25"), am ? C("#121215") : C("#202027"), am ? C("#24242A") : C("#2C2C35"),
                        am ? C("#1A1A1F") : C("#2A2A33"), am ? C("#0C0C0E") : C("#1A1A20"), am ? C("#0F0F12") : C("#1A1A20"), am ? C("#1C1C21") : C("#26262E"), C("#3A3A44"),
                        G(Lerp(a1, card, am ? 0.82 : 0.74), am ? C("#050506") : C("#141418"), 1), B(Lerp(a1, card, am ? 0.7 : 0.6)), A(white, 0x1C));
                    Set(r, text, C("#F3F3F6"), C("#DCDCE4"), C("#A3A3B0"), C("#70707D"), A(Lerp(a1, white, 0.72), 0xE0), white);
                    break;
                }
            }

            // ---- accent
            Set(r, "Accent Accent2 AccentGrad AccentSoft AccentLine AccentText OnAccent CapHover", a1, a2, grad, A(a1, 0x2A), A(a1, 0xA0), accText, onAcc, cap);
            var nav = new LinearGradientBrush(A(a1, 0x30), A(a1, 0x06), new Point(0, 0.5), new Point(1, 0.5)); nav.Freeze();
            r["NavActive"] = nav;
            // ---- chosen buttons, tabs, and lists: the Quillion look is quieter and draws lists with thin lines
            bool calm = look == "Quillion";
            Set(r, "OnBg OnLine OnText TabBg TabLine TabPillBg TabPillLine TabOn",
                calm ? (Brush)B(Lerp(C("#171B21"), a1, 0.20)) : grad, calm ? Lerp(C("#171B21"), a1, 0.55) : A(a1, 0xA0), calm ? Lerp(a1, white, 0.35) : onAcc,
                calm ? B(Colors.Transparent) : r["Inset"], calm ? B(Colors.Transparent) : r["Line"], calm ? (Brush)B("#262E38") : grad, calm ? C("#262E38") : A(a1, 0xA0), calm ? C("#EEF1F5") : onAcc);
            if (calm) r["NavActive"] = B("#20262E");
            r["RowBg"] = calm ? B(Colors.Transparent) : r["CardBg"]; r["RowLine"] = calm ? r["Line"] : r["CardBorder"]; r["RowThick"] = calm ? new Thickness(0, 0, 0, 1) : new Thickness(thick);
            r["RowRadius"] = new CornerRadius(calm ? 0 : rc); r["RowPad"] = calm ? new Thickness(12, 14, 12, 14) : new Thickness(18, 14, 18, 14); r["RowGap"] = calm ? new Thickness(-12, 0, -12, 0) : new Thickness(0, 0, 0, 10);
            r["SubBg"] = calm ? B(Colors.Transparent) : r["Inset"]; r["SubThick"] = new Thickness(0, 0, 0, calm ? 1 : 0); r["SubRadius"] = new CornerRadius(calm ? 0 : rr);
            r["SubGap"] = calm ? new Thickness(0) : new Thickness(0, 0, 0, 8); r["SubPad"] = calm ? new Thickness(0, 11, 0, 11) : new Thickness(14, 10, 14, 10);
            r["HeroPad"] = calm ? new Thickness(0, 4, 0, 12) : new Thickness(26, 22, 26, 22);
            // ---- type + shape
            r["HeadFont"] = new FontFamily(head); r["BodyFont"] = new FontFamily(body);
            r["CardThick"] = new Thickness(thick);
            r["RCard"] = new CornerRadius(rc); r["RHero"] = new CornerRadius(rh); r["RBtn"] = new CornerRadius(rb);
            r["RRow"] = new CornerRadius(rr); r["RSmall"] = new CornerRadius(rs);
        }
        /// Hover light-up brushes (strength 0..1).
        public static void ApplyHover(ResourceDictionary r, double strength)
        {
            byte bg = (byte)(6 + 26 * strength), line = (byte)(70 + 170 * strength);
            r["HoverBg"] = B(Lerp(A(IsLight(Look) ? Colors.Black : Colors.White, bg), A(Acc1, bg), 0.45));
            r["HoverBorder"] = B(A(Acc1, line));
        }
    }
}
