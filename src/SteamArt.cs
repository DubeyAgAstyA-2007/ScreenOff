// Steam library tile pictures for ScreenOff, and finding its entry in Steam's shortcuts.vdf.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;

public static class SteamArt
{
    public static readonly string[] Suffixes = { "p.png", ".png", "_hero.png", "_logo.png" };

    static readonly Color BgTop = Color.FromArgb(10, 11, 16);
    static readonly Color BgBottom = Color.FromArgb(26, 28, 38);
    static readonly Color Ink = Color.FromArgb(232, 234, 240);
    static readonly Color MutedInk = Color.FromArgb(160, 165, 180);
    static readonly Color Night = Color.FromArgb(10, 11, 16);

    const int MaxVdfDepth = 64;

    public static uint FindAppId(byte[] vdf, string exeName)
    {
        string exe;
        return FindAppId(vdf, exeName, out exe);
    }

    // exe: the entry's saved Exe value (quoted path), so a moved ScreenOff can be spotted.
    public static uint FindAppId(byte[] vdf, string exeName, out string exe)
    {
        exe = null;
        if (vdf == null || vdf.Length == 0 || string.IsNullOrEmpty(exeName))
            return 0;

        int pos = 0;
        while (pos < vdf.Length)
        {
            byte type = vdf[pos++];
            if (type == 0x08)
                break;

            string key;
            if (!ReadCString(vdf, ref pos, out key))
                return 0;

            if (type == 0x00)
            {
                if (string.Equals(key, "shortcuts", StringComparison.OrdinalIgnoreCase))
                {
                    uint found;
                    bool foundMatch;
                    if (!ParseShortcuts(vdf, ref pos, exeName, out found, out foundMatch, out exe))
                        return 0;
                    if (foundMatch)
                        return found;
                }
                else
                {
                    if (!SkipObject(vdf, ref pos, 1))
                        return 0;
                }
            }
            else if (type == 0x01)
            {
                string ignored;
                if (!ReadCString(vdf, ref pos, out ignored))
                    return 0;
            }
            else if (type == 0x02)
            {
                uint ignored;
                if (!ReadUInt32(vdf, ref pos, out ignored))
                    return 0;
            }
            else
            {
                return 0;
            }
        }
        return 0;
    }

    public static Bitmap Draw(int kind, Color accent)
    {
        int w;
        int h;
        switch (kind)
        {
            case 0: w = 600; h = 900; break;
            case 1: w = 920; h = 430; break;
            case 2: w = 1920; h = 620; break;
            case 3: w = 640; h = 360; break;
            default: throw new ArgumentOutOfRangeException("kind");
        }

        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            if (kind == 3)
            {
                g.Clear(Color.Transparent);
            }
            else
            {
                var bgRect = new RectangleF(0, 0, w, h);
                using (var bg = new LinearGradientBrush(RectangleF.Inflate(bgRect, 1, 1), BgTop, BgBottom, 90f)) // inflated: no wrap line at the edges
                    g.FillRectangle(bg, bgRect);
            }

            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                if (kind == 0)
                {
                    float lw = 300f;
                    float lh = 215f;
                    float lx = (w - lw) * 0.5f;
                    float ly = 210f;
                    DrawGlow(g, lx + lw * 0.5f, ly + lh * 0.45f, lw * 0.72f, lh * 0.75f, accent);
                    DrawLaptop(g, lx, ly, lw, lh, accent);

                    sf.Alignment = StringAlignment.Center;
                    using (var titleFont = FitFont(g, "Segoe UI Semibold", FontStyle.Regular, "ScreenOff", w * 0.84f, 76f, sf))
                    using (var titleBrush = new SolidBrush(Ink))
                    {
                        float titleY = 495f;
                        g.DrawString("ScreenOff", titleFont, titleBrush, w * 0.5f, titleY, sf);
                        SizeF titleSize = g.MeasureString("ScreenOff", titleFont, w, sf);
                        using (var subFont = FitFont(g, "Segoe UI", FontStyle.Regular, "Laptop screen off for Remote Play", w * 0.84f, 24f, sf))
                        using (var subBrush = new SolidBrush(MutedInk))
                        {
                            g.DrawString("Laptop screen off for Remote Play", subFont, subBrush, w * 0.5f, titleY + titleSize.Height + 18f, sf);
                        }
                    }
                }
                else if (kind == 1)
                {
                    float lw = 240f;
                    float lh = 172f;
                    float lx = 65f;
                    float ly = (h - lh) * 0.5f;
                    DrawGlow(g, lx + lw * 0.5f, ly + lh * 0.45f, lw * 0.75f, lh * 0.8f, accent);
                    DrawLaptop(g, lx, ly, lw, lh, accent);

                    float textCenterX = 605f;
                    sf.Alignment = StringAlignment.Center;
                    using (var titleFont = FitFont(g, "Segoe UI Semibold", FontStyle.Regular, "ScreenOff", 500f, 88f, sf))
                    using (var titleBrush = new SolidBrush(Ink))
                    {
                        SizeF titleSize = g.MeasureString("ScreenOff", titleFont, 520, sf);
                        g.DrawString("ScreenOff", titleFont, titleBrush, textCenterX, (h - titleSize.Height) * 0.5f, sf);
                    }
                }
                else if (kind == 2)
                {
                    float lw = 380f;
                    float lh = 272f;
                    float lx = 1560f - lw * 0.5f;
                    float ly = (h - lh) * 0.5f;
                    DrawGlow(g, lx + lw * 0.5f, ly + lh * 0.45f, lw * 0.85f, lh * 0.9f, accent);
                    DrawLaptop(g, lx, ly, lw, lh, accent);
                }
                else
                {
                    float lw = 104f;
                    float lh = 74f;
                    float gap = 24f;
                    float maxTitleW = w * 0.88f - lw - gap;
                    sf.Alignment = StringAlignment.Near;
                    using (var titleFont = FitFont(g, "Segoe UI Semibold", FontStyle.Regular, "ScreenOff", maxTitleW, 96f, sf))
                    using (var titleBrush = new SolidBrush(Ink))
                    {
                        SizeF titleSize = g.MeasureString("ScreenOff", titleFont, w, sf);
                        float totalW = lw + gap + titleSize.Width;
                        float startX = (w - totalW) * 0.5f;
                        float ly = (h - lh) * 0.5f;
                        float titleY = (h - titleSize.Height) * 0.5f;

                        DrawLaptop(g, startX, ly, lw, lh, accent);
                        g.DrawString("ScreenOff", titleFont, titleBrush, startX + lw + gap, titleY, sf);
                    }
                }
            }
        }
        return bmp;
    }

    public static int Save(string gridDir, uint appId, Color accent)
    {
        if (string.IsNullOrEmpty(gridDir))
            return 0;

        try
        {
            if (!Directory.Exists(gridDir))
                Directory.CreateDirectory(gridDir);
        }
        catch (Exception) // no access: art is optional, never break the window over it
        {
            return 0;
        }

        int written = 0;
        string prefix = appId.ToString(CultureInfo.InvariantCulture);
        for (int k = 0; k < Suffixes.Length; k++)
        {
            string path = Path.Combine(gridDir, prefix + Suffixes[k]);
            if (File.Exists(path))
                continue;

            try
            {
                using (var bmp = Draw(k, accent))
                using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                {
                    bmp.Save(fs, ImageFormat.Png);
                    written++;
                }
            }
            catch (Exception) // locked, no access or GDI+ failure: skip this picture
            {
            }
        }
        return written;
    }

    static bool ParseShortcuts(byte[] vdf, ref int pos, string exeName, out uint appId, out bool foundMatch, out string exe)
    {
        exe = null;
        appId = 0;
        foundMatch = false;
        while (pos < vdf.Length)
        {
            byte type = vdf[pos++];
            if (type == 0x08)
                return true;

            string key;
            if (!ReadCString(vdf, ref pos, out key))
                return false;

            if (type == 0x00)
            {
                uint entryId;
                bool matched;
                if (!ParseEntry(vdf, ref pos, exeName, out entryId, out matched, out exe))
                    return false;
                if (matched)
                {
                    appId = entryId;
                    foundMatch = true;
                    return true;
                }
            }
            else if (type == 0x01)
            {
                string ignored;
                if (!ReadCString(vdf, ref pos, out ignored))
                    return false;
            }
            else if (type == 0x02)
            {
                uint ignored;
                if (!ReadUInt32(vdf, ref pos, out ignored))
                    return false;
            }
            else
            {
                return false;
            }
        }
        return false;
    }

    static bool ParseEntry(byte[] vdf, ref int pos, string exeName, out uint appId, out bool matched, out string exe)
    {
        exe = null;
        appId = 0;
        matched = false;
        while (pos < vdf.Length)
        {
            byte type = vdf[pos++];
            if (type == 0x08)
                return true;

            string key;
            if (!ReadCString(vdf, ref pos, out key))
                return false;

            if (type == 0x00)
            {
                if (!SkipObject(vdf, ref pos, 3))
                    return false;
            }
            else if (type == 0x01)
            {
                string val;
                if (!ReadCString(vdf, ref pos, out val))
                    return false;
                if (string.Equals(key, "exe", StringComparison.OrdinalIgnoreCase) && ExeMatches(val, exeName))
                {
                    matched = true;
                    exe = val;
                }
            }
            else if (type == 0x02)
            {
                uint num;
                if (!ReadUInt32(vdf, ref pos, out num))
                    return false;
                if (string.Equals(key, "appid", StringComparison.OrdinalIgnoreCase))
                    appId = num;
            }
            else
            {
                return false;
            }
        }
        return false;
    }

    static bool ExeMatches(string rawExe, string exeName)
    {
        if (string.IsNullOrEmpty(rawExe))
            return false;
        string trimmed = rawExe.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
            trimmed = trimmed.Substring(1, trimmed.Length - 2);
        else
            trimmed = trimmed.Trim('"');

        string fileName;
        try
        {
            fileName = Path.GetFileName(trimmed);
        }
        catch (ArgumentException)
        {
            return false;
        }
        return string.Equals(fileName, exeName, StringComparison.OrdinalIgnoreCase);
    }

    static bool SkipObject(byte[] vdf, ref int pos, int depth)
    {
        if (depth > MaxVdfDepth)
            return false;
        while (pos < vdf.Length)
        {
            byte type = vdf[pos++];
            if (type == 0x08)
                return true;

            string key;
            if (!ReadCString(vdf, ref pos, out key))
                return false;

            if (type == 0x00)
            {
                if (!SkipObject(vdf, ref pos, depth + 1))
                    return false;
            }
            else if (type == 0x01)
            {
                string ignored;
                if (!ReadCString(vdf, ref pos, out ignored))
                    return false;
            }
            else if (type == 0x02)
            {
                uint ignored;
                if (!ReadUInt32(vdf, ref pos, out ignored))
                    return false;
            }
            else
            {
                return false;
            }
        }
        return false;
    }

    static bool ReadCString(byte[] vdf, ref int pos, out string value)
    {
        value = null;
        int start = pos;
        while (pos < vdf.Length && vdf[pos] != 0)
            pos++;
        if (pos >= vdf.Length)
            return false;
        value = Encoding.UTF8.GetString(vdf, start, pos - start);
        pos++;
        return true;
    }

    static bool ReadUInt32(byte[] vdf, ref int pos, out uint value)
    {
        value = 0;
        if (pos + 4 > vdf.Length)
            return false;
        value = (uint)(vdf[pos]
            | (vdf[pos + 1] << 8)
            | (vdf[pos + 2] << 16)
            | (vdf[pos + 3] << 24));
        pos += 4;
        return true;
    }

    // Soft radial fade from the accent to transparent, no visible rings.
    static void DrawGlow(Graphics g, float cx, float cy, float rx, float ry, Color accent)
    {
        float w = rx * 3.6f, h = ry * 3.6f;
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(cx - w * 0.5f, cy - h * 0.5f, w, h);
            using (var b = new PathGradientBrush(path))
            {
                b.CenterColor = Color.FromArgb(70, accent);
                b.SurroundColors = new[] { Color.FromArgb(0, accent) };
                g.FillPath(b, path);
            }
        }
    }

    static void DrawLaptop(Graphics g, float x, float y, float w, float h, Color accent)
    {
        var bezel = new RectangleF(x + w * 0.1f, y, w * 0.8f, h * 0.78f);
        float bezelRadius = Math.Max(3f, h * 0.06f);
        using (var path = RoundRect(bezel, bezelRadius))
        using (var b = new SolidBrush(Ink))
            g.FillPath(b, path);

        float pad = Math.Max(2f, w * 0.045f);
        var screen = RectangleF.Inflate(bezel, -pad, -pad);
        float screenRadius = Math.Max(1.5f, bezelRadius * 0.5f);
        using (var path = RoundRect(screen, screenRadius))
        using (var b = new SolidBrush(Night))
            g.FillPath(b, path);

        var baseBar = new RectangleF(x, y + h * 0.84f, w, h * 0.12f);
        float baseRadius = Math.Max(1.5f, h * 0.03f);
        using (var path = RoundRect(baseBar, baseRadius))
        using (var b = new SolidBrush(Ink))
            g.FillPath(b, path);

        float d = screen.Height * 0.55f;
        float cx = screen.X + screen.Width * 0.5f - d * 0.5f;
        float cy = screen.Y + screen.Height * 0.5f - d * 0.5f;
        using (var b = new SolidBrush(accent))
            g.FillEllipse(b, cx, cy, d, d);
        using (var b = new SolidBrush(Night))
            g.FillEllipse(b, cx + d * 0.32f, cy - d * 0.12f, d * 0.9f, d * 0.9f);
    }

    static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180f, 90f);
        path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
        path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    static Font FitFont(Graphics g, string family, FontStyle style, string text, float maxWidth, float startSize, StringFormat sf)
    {
        var font = new Font(family, startSize, style, GraphicsUnit.Pixel);
        SizeF sz = g.MeasureString(text, font, 10000, sf);
        if (sz.Width <= maxWidth || sz.Width <= 0f)
            return font;

        float scaled = Math.Max(6f, startSize * (maxWidth / sz.Width) * 0.96f);
        font.Dispose();
        return new Font(family, scaled, style, GraphicsUnit.Pixel);
    }
}
