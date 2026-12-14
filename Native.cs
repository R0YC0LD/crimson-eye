using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace CrimsonEye {
static class Native {
    public const int HWND_BROADCAST = 0xffff;
    public static readonly int ControlMessage = RegisterWindowMessage("CrimsonEye.Control.v2");
    public static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct PowerThrottling { public uint Version, ControlMask, StateMask; }
    [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte Line, BatteryFlag, Percent, Saver; public int LifeTime, FullLifeTime; }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string c, string title);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint relation);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetParent(IntPtr h, IntPtr parent);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr h, int index, int val);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT rect);
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, uint flags);
    [DllImport("user32.dll")] public static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetWindowBounds(IntPtr h, int attribute, out RECT value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string list);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint objectId, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object accessible);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int kind, ref PowerThrottling state, int size);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);

    static readonly StringBuilder className = new StringBuilder(64);

    static string Class(IntPtr h) {
        className.Length = 0;
        GetClassName(h, className, className.Capacity);
        return className.ToString();
    }

    static bool IsDesktop(string c) { return c == "Progman" || c == "WorkerW"; }

    public static void UseDarkTitle(IntPtr h) { int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); }

    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);

    // Son fare veya klavye hareketinin sistem saati.
    public static uint LastInputTime() {
        var info = new LastInput { Size = 8 };
        return GetLastInputInfo(ref info) ? info.Time : (uint)Environment.TickCount;
    }

    public static double IdleSeconds() { return unchecked((uint)Environment.TickCount - LastInputTime()) / 1000.0; }

    [DllImport("powrprof.dll")] static extern int CallNtPowerInformation(int level, IntPtr input, int inputSize, out uint output, int outputSize);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);

    // Video oynatan program ekranı açık tutmak ister; tam ekran oyun ve sunum da ayrıca sorulur.
    public static bool ScreenInUse() {
        const int ExecutionState = 16, DisplayRequired = 2, FullscreenApp = 2, Presentation = 4;
        uint wanted; int state;
        if (CallNtPowerInformation(ExecutionState, IntPtr.Zero, 0, out wanted, 4) == 0 && (wanted & DisplayRequired) != 0) return true;
        return SHQueryUserNotificationState(out state) == 0 && state >= FullscreenApp && state <= Presentation;
    }

    static readonly StringBuilder caption = new StringBuilder(64);

    // Bildirimin yalnızca penceresi tanınır; içeriği okunmaz, bu yüzden Windows izni gerekmez.
    public static bool IsNotification(IntPtr h, out Point at) {
        at = Point.Empty;
        if (Class(h) != "Windows.UI.Core.CoreWindow") return false;
        caption.Length = 0;
        GetWindowText(h, caption, caption.Capacity);
        string name = caption.ToString();
        RECT r;
        if ((name != "Yeni bildirim" && name != "New notification") || !GetWindowRect(h, out r)) return false;
        at = new Point((r.Left + r.Right) / 2, r.Bottom - 80);
        return true;
    }

    public static void UseDarkScrollbars(IntPtr h) { SetWindowTheme(h, "DarkMode_Explorer", null); }

    public static IntPtr WatchDisplayPower(IntPtr window) {
        var consoleDisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        return RegisterPowerSettingNotification(window, ref consoleDisplayState, 0);
    }

    public static void ReadPower(out bool battery, out bool saver) {
        PowerStatus status;
        bool known = GetSystemPowerStatus(out status);
        battery = known && status.Line == 0;
        saver = known && status.Saver == 1;
    }

    // Windows'un verimlilik modu: süreç düşük saat hızında ve mümkünse verimli çekirdeklerde çalışır.
    public static void PreferEfficiency(bool on) {
        var state = new PowerThrottling { Version = 1, ControlMask = 1, StateMask = on ? 1u : 0u };
        SetProcessInformation(GetCurrentProcess(), 4, ref state, Marshal.SizeOf(typeof(PowerThrottling)));
    }

    const int Columns = 32, Rows = 18;
    static readonly bool[] hidden = new bool[Columns * Rows];
    static readonly EnumProc coverStep = Cover;
    static Rectangle coverArea;
    static int openPoints;

    // Çalışma alanının ne kadarında masaüstü görünüyor (0-1). Pencereler bir nokta ızgarası üzerinde işaretlenir.
    public static float VisibleShare(Rectangle area) {
        coverArea = area;
        openPoints = hidden.Length;
        Array.Clear(hidden, 0, hidden.Length);
        EnumWindows(coverStep, IntPtr.Zero);
        return openPoints / (float)hidden.Length;
    }

    static bool Cover(IntPtr h, IntPtr l) {
        if (!IsWindowVisible(h) || IsIconic(h)) return true;
        const int Transparent = 0x20, ToolWindow = 0x80, Topmost = 8, Layered = 0x80000, NoRedirection = 0x200000, NoActivate = 0x08000000;
        int style = GetWindowLong(h, -20);
        if ((style & Transparent) != 0) return true;
        // Ekranı kaplayan saydam katmanlar (kayıt, oyun içi panel vb.) masaüstünü örtmüş sayılmaz.
        if ((style & NoRedirection) != 0 && (style & (Topmost | ToolWindow | NoActivate)) != 0) return true;
        if ((style & Layered) != 0) {
            uint key, flags; byte alpha;
            if (!GetLayeredWindowAttributes(h, out key, out alpha, out flags) || (flags & 1) != 0 || ((flags & 2) != 0 && alpha < 255)) return true;
        }
        int cloaked;
        if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
        RECT r;
        if (DwmGetWindowBounds(h, 9, out r, 16) != 0 && !GetWindowRect(h, out r)) return true;
        if (r.Right - r.Left < 80 || r.Bottom - r.Top < 60 || IsDesktop(Class(h))) return true;
        for (int row = 0; row < Rows; row++) {
            int y = coverArea.Top + (2 * row + 1) * coverArea.Height / (2 * Rows);
            if (y < r.Top || y >= r.Bottom) continue;
            for (int column = 0; column < Columns; column++) {
                int x = coverArea.Left + (2 * column + 1) * coverArea.Width / (2 * Columns), i = row * Columns + column;
                if (hidden[i] || x < r.Left || x >= r.Right) continue;
                hidden[i] = true;
                openPoints--;
            }
        }
        return openPoints > 0;
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int xd, int yd, int wd, int hd, IntPtr src, int xs, int ys, int ws, int hs, uint rop);
    [DllImport("gdi32.dll")] static extern int GetPixel(IntPtr dc, int x, int y);

    // Ekranda görünen ortalama parlaklık (0-1): masaüstünü küçük bir tampona küçültüp ışığı ölçer.
    // Yalnızca tek bir ortalama sayı okunur; görüntü tutulmaz, kaydedilmez.
    // Dizüstü ekranın donanım parlaklığı (0-100). Okunamazsa -1 (örn. harici monitör).
    public static int MonitorBrightness() {
        try {
            using (var search = new System.Management.ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                foreach (System.Management.ManagementObject row in search.Get())
                    return Convert.ToInt32(row["CurrentBrightness"]);
        } catch { }
        return -1;
    }

    public static float ScreenLight(out float cx, out float cy) {
        const int W = 12, H = 7;
        cx = 0; cy = 0;
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return .5f;
        IntPtr mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, W, H);
        IntPtr old = SelectObject(mem, bmp);
        SetStretchBltMode(mem, 4);
        StretchBlt(mem, 0, 0, W, H, screen, 0, 0, GetSystemMetrics(0), GetSystemMetrics(1), 0x00CC0020);
        double sum = 0, wsum = 0, wx = 0, wy = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) {
                int c = GetPixel(mem, x, y);
                if (c == -1) continue;
                double lum = (0.299 * (c & 0xFF) + 0.587 * ((c >> 8) & 0xFF) + 0.114 * ((c >> 16) & 0xFF)) / 255.0;
                sum += lum;
                double w = lum * lum * lum;
                wsum += w; wx += w * (x + 0.5) / W; wy += w * (y + 0.5) / H;
            }
        SelectObject(mem, old);
        DeleteObject(bmp);
        DeleteDC(mem);
        ReleaseDC(IntPtr.Zero, screen);
        if (wsum > 1e-4) { cx = (float)(wx / wsum) * 2 - 1; cy = 1 - (float)(wy / wsum) * 2; }
        return (float)(sum / (W * H));
    }

    public static bool IsEmptyDesktop(Point at) {
        IntPtr h = WindowFromPoint(new POINT { X = at.X, Y = at.Y });
        return h != IntPtr.Zero && IsDesktop(Class(GetAncestor(h, 2))) && !DesktopIconAt(at);
    }

    static IntPtr FindIconView() {
        IntPtr view = FindWindowEx(FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
        if (view == IntPtr.Zero)
            EnumWindows((top, l) => { view = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null); return view == IntPtr.Zero; }, IntPtr.Zero);
        return FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
    }

    public static bool DesktopIconAt(Point at) {
        IntPtr list = FindIconView();
        if (list == IntPtr.Zero || !IsWindowVisible(list)) return false;
        var iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
        object found;
        if (AccessibleObjectFromWindow(list, 0xFFFFFFFC, ref iid, out found) != 0 || found == null) return false;
        try {
            object hit = ((Accessibility.IAccessible)found).accHitTest(at.X, at.Y);
            return hit is int && (int)hit > 0;
        } catch (COMException) { return false; }
        finally { Marshal.ReleaseComObject(found); }
    }

    public static bool HasLiveParent(IntPtr h) { IntPtr parent = GetParent(h); return parent != IntPtr.Zero && IsWindow(parent); }

    public static void FitToScreen(IntPtr h, Rectangle screen) {
        var origin = new POINT { X = screen.Left, Y = screen.Top };
        ScreenToClient(GetParent(h), ref origin);
        SetWindowPos(h, IntPtr.Zero, origin.X, origin.Y, screen.Width, screen.Height, 0x0010 | 0x0004);
    }

    public static bool AttachToDesktop(IntPtr h, out string result) {
        IntPtr progman = FindWindow("Progman", null), reply;
        if (progman == IntPtr.Zero) { result = "Progman yok"; return false; }
        SendMessageTimeout(progman, 0x052c, IntPtr.Zero, IntPtr.Zero, 2, 1000, out reply);
        IntPtr worker = IntPtr.Zero, icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        // Yeni Windows 11'de simgeler ve duvar kâğıdı Progman'ın içindedir. Simgelerin hemen altına girilir;
        // WorkerW'nin içine girilirse başka bir duvar kâğıdı programının altında kalınabiliyor.
        if (icons != IntPtr.Zero) worker = progman;
        else EnumWindows((top, l) => {
            if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero) return true;
            worker = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
            return false;
        }, IntPtr.Zero);
        if (worker == IntPtr.Zero) { result = "WorkerW yok"; return false; }
        SetWindowLong(h, -16, (GetWindowLong(h, -16) & ~unchecked((int)0x80000000)) | 0x40000000);
        SetParent(h, worker);
        if (GetParent(h) != worker) { result = "SetParent hatası " + Marshal.GetLastWin32Error(); return false; }
        KeepBelowIcons(h);
        result = Class(worker);
        return true;
    }

    // Aynı katmandaki başka bir pencere öne geçtiyse yerini geri alır; değişiklik yaptıysa true döner.
    public static bool KeepBelowIcons(IntPtr h) {
        IntPtr parent = GetParent(h), icons = FindWindowEx(parent, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (GetWindow(h, 3) == icons) return false;
        return SetWindowPos(h, icons, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0020);
    }
}
}
