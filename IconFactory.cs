using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BatteryTray;

public static class IconFactory
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    public static bool TaskbarLight()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
        }
        catch { return false; }
    }

    /// <summary>Icone da bandeja: simbolo do aparelho em cima, bateria preenchida com o numero embaixo.</summary>
    public static Icon Render(string type, int? pct, bool charging, bool stale, bool? lightTaskbar = null)
    {
        using var bmp = RenderBitmap(type, pct, charging, stale, 32, lightTaskbar);
        IntPtr h = bmp.GetHicon();
        try { using var tmp = Icon.FromHandle(h); return (Icon)tmp.Clone(); }
        finally { DestroyIcon(h); }
    }

    /// <summary>Mesmo desenho do icone, em qualquer tamanho (usado ao lado do relogio).</summary>
    public static Bitmap RenderBitmap(string type, int? pct, bool charging, bool stale, int size, bool? lightTaskbar = null)
    {
        bool light = lightTaskbar ?? TaskbarLight();
        float k = size / 32f;
        Color fg = light ? Color.FromArgb(30, 30, 30) : Color.White;
        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(k, k);

            // simbolo do aparelho ocupa o icone todo; a bateria fica por cima
            if (type == "Mouse")
            {
                g.TranslateTransform(-9f, -1.1f); // centralizado na bateria (centro x = 14)
                g.ScaleTransform(2.3f, 2.3f);
                DrawGlyph(g, type, fg, 1.35f);
            }
            else
            {
                g.TranslateTransform(3f, 0.4f); // centro x = 14, com folga acima da bateria
                g.ScaleTransform(1.1f, 1.1f);
                DrawGlyph(g, type, fg, 1.8f);
            }
            g.ResetTransform();
            g.ScaleTransform(k, k);

            var body = new RectangleF(2, 18f, 24, 13f);

            // margem: apaga o desenho do aparelho em volta da bateria (o mouse fica por baixo dela, de proposito)
            if (type != "Mouse")
            {
                var prevMode = g.CompositingMode;
                g.CompositingMode = CompositingMode.SourceCopy;
                using (var clear = new SolidBrush(Color.Transparent))
                using (var halo = RoundRect(RectangleF.Inflate(body, 2.2f, 2.2f), 6))
                {
                    g.FillPath(clear, halo);
                    g.FillRectangle(clear, 25f, 19.8f, 5.6f, 8.4f);
                }
                g.CompositingMode = prevMode;
            }

            if (charging)
            {
                var bolt = new[] { new PointF(29, 0), new PointF(24, 7.5f), new PointF(27.5f, 7.5f), new PointF(23.5f, 14.5f), new PointF(31.5f, 6), new PointF(28, 6), new PointF(31.5f, 0) };
                g.FillPolygon(Brushes.Gold, bolt);
            }

            // bateria
            using (var track = new SolidBrush(Color.FromArgb(light ? 75 : 45, light ? 75 : 45, light ? 75 : 45)))
            using (var path = RoundRect(body, 3))
            using (var pen = new Pen(fg, 1.8f))
            {
                g.FillPath(track, path);
                g.DrawPath(pen, path);
            }
            using (var nub = new SolidBrush(fg)) g.FillRectangle(nub, 26.8f, 22f, 2.4f, 5f);

            var inner = RectangleF.Inflate(body, -2.2f, -2.2f);
            if (pct != null)
            {
                Color fill = stale ? Color.FromArgb(130, 130, 130)
                    : pct > 50 ? Color.FromArgb(40, 165, 70)
                    : pct > 20 ? Color.FromArgb(225, 160, 20)
                    : Color.FromArgb(220, 55, 55);
                float w = Math.Max(1.5f, inner.Width * Math.Clamp(pct.Value, 0, 100) / 100f);
                using var br = new SolidBrush(fill);
                g.FillRectangle(br, inner.X, inner.Y, w, inner.Height);
            }

            string txt = pct == null ? "?" : pct.Value.ToString();
            float fs = txt.Length >= 3 ? 9f : 11.5f;
            using var f = new Font("Segoe UI", fs, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            var tr = new RectangleF(body.X, body.Y + 0.5f, body.Width, body.Height);
            g.DrawString(txt, f, Brushes.White, tr, sf);
        }
        return bmp;
    }

    /// <summary>Simbolo do aparelho para a lista da janela.</summary>
    public static Bitmap GlyphBitmap(string type, Color c)
    {
        var bmp = new Bitmap(40, 28);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(2, 2);
        DrawGlyph(g, type, c);
        return bmp;
    }

    // desenha numa caixa de 20x14
    static void DrawGlyph(Graphics g, string type, Color c, float lw = 1.7f)
    {
        using var pen = new Pen(c, lw) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var br = new SolidBrush(c);
        switch (type)
        {
            case "Mouse":
                using (var p = RoundRect(new RectangleF(5.2f, 0.9f, 9.6f, 12.3f), 4.8f)) g.DrawPath(pen, p);
                g.DrawLine(pen, 10, 1, 10, 6);
                g.DrawLine(pen, 5.2f, 6, 14.8f, 6);
                break;
            case "Teclado":
                using (var p = RoundRect(new RectangleF(0.9f, 2.4f, 18.2f, 10.6f), 2)) g.DrawPath(pen, p);
                for (int i = 0; i < 5; i++) g.FillRectangle(br, 3.3f + i * 3.1f, 4.9f, 2, 1.6f);
                for (int i = 0; i < 4; i++) g.FillRectangle(br, 4.8f + i * 3.1f, 7.5f, 2, 1.6f);
                g.FillRectangle(br, 5.5f, 10f, 9, 1.5f);
                break;
            case "Fone":
                g.DrawArc(pen, 2.8f, 1f, 14.4f, 13f, 180, 180);
                using (var l = RoundRect(new RectangleF(1f, 7.5f, 4.6f, 6.2f), 1.8f)) g.FillPath(br, l);
                using (var r = RoundRect(new RectangleF(14.4f, 7.5f, 4.6f, 6.2f), 1.8f)) g.FillPath(br, r);
                break;
            case "Controle":
                using (var p = RoundRect(new RectangleF(0.4f, 2.2f, 19.2f, 10.6f), 5.3f)) g.FillPath(br, p);
                var old = g.CompositingMode;
                g.CompositingMode = CompositingMode.SourceCopy;
                using (var t = new SolidBrush(Color.Transparent))
                {
                    g.FillRectangle(t, 3.4f, 6.6f, 3.6f, 1.2f);
                    g.FillRectangle(t, 4.6f, 5.4f, 1.2f, 3.6f);
                    g.FillEllipse(t, 13.4f, 5.3f, 2.2f, 2.2f);
                    g.FillEllipse(t, 15.8f, 7.6f, 2.2f, 2.2f);
                }
                g.CompositingMode = old;
                break;
            case "Notebook":
                g.DrawRectangle(pen, 3.7f, 1f, 12.6f, 8.2f);
                using (var p = RoundRect(new RectangleF(0.5f, 10.6f, 19f, 2.8f), 1.2f)) g.FillPath(br, p);
                break;
            default:
                g.FillEllipse(br, 3.5f, 1f, 13, 12);
                var o2 = g.CompositingMode;
                g.CompositingMode = CompositingMode.SourceCopy;
                using (var t = new SolidBrush(Color.Transparent)) g.FillEllipse(t, 8.2f, 5f, 3.6f, 3.6f);
                g.CompositingMode = o2;
                break;
        }
    }

    static GraphicsPath RoundRect(RectangleF r, float d)
    {
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
