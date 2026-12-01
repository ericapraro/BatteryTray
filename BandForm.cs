using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BatteryTray;

public record BandItem(string Type, int? Pct, bool Charging, bool Stale);

/// <summary>Janela sem borda, com transparencia por pixel, colada na barra de tarefas ao lado do relogio/bandeja.</summary>
public class BandForm : Form
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct BLEND { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLEND pblend, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

    /// <summary>Barra de tarefas principal e as de cada monitor extra.</summary>
    public static List<IntPtr> Taskbars()
    {
        var list = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            var sb = new System.Text.StringBuilder(64);
            GetClassName(h, sb, 64);
            var c = sb.ToString();
            if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

    static readonly IntPtr HWND_TOPMOST = new(-1);
    const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

    readonly Action _onClick;
    readonly Action<Point> _onRightClick;
    string _key = "";
    bool _shown;

    public BandForm(Action onClick, Action<Point> onRightClick)
    {
        _onClick = onClick;
        _onRightClick = onRightClick;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; // LAYERED | TOOLWINDOW | NOACTIVATE | TOPMOST
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x202) _onClick();                       // WM_LBUTTONUP
        else if (m.Msg == 0x205) _onRightClick(Cursor.Position); // WM_RBUTTONUP
        base.WndProc(ref m);
    }

    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);

    /// <summary>Monitor onde a janela em primeiro plano esta em tela cheia (jogo, video), ou zero.</summary>
    static IntPtr FullscreenMonitor()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || !GetWindowRect(fg, out var r)) return IntPtr.Zero;
        var sb = new System.Text.StringBuilder(64);
        GetClassName(fg, sb, 64);
        var cls = sb.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return IntPtr.Zero;
        var mon = MonitorFromWindow(fg, 2);
        var mi = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (mon == IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return IntPtr.Zero;
        bool covers = r.L <= mi.Monitor.L && r.T <= mi.Monitor.T && r.R >= mi.Monitor.R && r.B >= mi.Monitor.B;
        return covers ? mon : IntPtr.Zero;
    }

    public void HideBand()
    {
        if (_shown && IsHandleCreated) ShowWindow(Handle, 0);
        _shown = false;
    }

    public void Sync(IntPtr tray, List<BandItem> items)
    {
        if (items.Count == 0 || !IsWindowVisible(tray) || !GetWindowRect(tray, out var tr)) { HideBand(); return; }
        var fs = FullscreenMonitor(); // tela cheia esconde so no monitor onde esta
        if (fs != IntPtr.Zero && fs == MonitorFromWindow(tray, 2)) { HideBand(); return; }
        int th = tr.B - tr.T, tw = tr.R - tr.L;
        if (th <= 0 || tw < th) { HideBand(); return; } // so barra horizontal

        RECT nr;
        var notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify != IntPtr.Zero && GetWindowRect(notify, out var r2) && r2.R > r2.L) nr = r2;
        else
        {
            // barra de monitor extra: so tem relogio (+ sino) no canto direito
            int dpi = (int)GetDpiForWindow(tray); if (dpi <= 0) dpi = 96;
            nr = new RECT { L = tr.R - (int)(130 * dpi / 96.0), T = tr.T, R = tr.R, B = tr.B };
        }

        int size = Math.Clamp((int)Math.Round(th * 0.58), 20, 48);
        int gap = Math.Max(2, size / 8);
        int w = items.Count * size + (items.Count - 1) * gap;
        int x = nr.L - w - 2;
        int y = tr.T + (th - size) / 2;

        bool light = IconFactory.TaskbarLight();
        string key = $"{size}|{light}|{string.Join(";", items)}";
        if (!IsHandleCreated) _ = Handle;

        if (key != _key || !_shown)
        {
            using var canvas = new Bitmap(w, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(canvas))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    using var bm = IconFactory.RenderBitmap(it.Type, it.Pct, it.Charging, it.Stale, size, light);
                    g.DrawImage(bm, i * (size + gap), 0, size, size);
                }
            }
            Apply(canvas, x, y);
            _key = key;
        }

        SetWindowPos(Handle, HWND_TOPMOST, x, y, w, size, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        _shown = true;
    }

    void Apply(Bitmap bmp, int x, int y)
    {
        // alpha pre-multiplicado, como o UpdateLayeredWindow espera
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var buf = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            for (int i = 0; i < buf.Length; i += 4)
            {
                int a = buf[i + 3];
                buf[i] = (byte)(buf[i] * a / 255);
                buf[i + 1] = (byte)(buf[i + 1] * a / 255);
                buf[i + 2] = (byte)(buf[i + 2] * a / 255);
            }
            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
        }
        finally { bmp.UnlockBits(data); }

        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(mem, hbmp);
        try
        {
            var size = new SIZE { W = bmp.Width, H = bmp.Height };
            var src = new POINT();
            var dst = new POINT { X = x, Y = y };
            var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(hbmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
