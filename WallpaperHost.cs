using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CrimsonEye {
// Görünmeyen ana pencere: tepsi simgesi, kare döngüsü ve duvar kâğıdının yaşam süresi buradadır.
public class WallpaperHost : Form {
    const int WM_POWERBROADCAST = 0x218, PBT_POWERSETTINGCHANGE = 0x8013;
    const float CoveredShare = 0.03f;
    const double MouseHold = 3, ReleaseAfter = 45;

    // Güç düzeyine göre hareketli ve durgun hedef kare hızları.
    static readonly int[][] Rates = { new[]{20, 8}, new[]{30, 15}, new[]{60, 30} };
    static readonly int[] SaverRate = {15, 5};

    public readonly Settings S = Settings.Load();
    public readonly EyeState Eye;

    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly Native.WinEventProc windowEvent, windowShown;
    readonly Icon icon;
    readonly NotifyIcon tray;
    readonly ToolStripMenuItem pauseItem, musicItem, startupItem, wallpaperItem;
    readonly SystemAudio audio = new SystemAudio();
    readonly SpotifyMedia spotify = new SpotifyMedia();
    FrameClock clock;
    WallpaperWindow wallpaper, fullscreen;
    SettingsWindow settings;
    EyeView ratedView;
    IntPtr foregroundHook, minimizeHook, shownHook, displayPower, beforeSaver;
    uint saverInput;
    Func<double> idleSeconds = Native.IdleSeconds;
    Func<bool> screenInUse = Native.ScreenInUse;
    double saverArmedAt, saverCheckAt, lightAt, brightAt;
    float sampledLight = .5f, sampledLightX, sampledLightY;
    int monitorBright = 100;

    bool wallpaperWanted = true, paused, locked, displayOff, battery, batterySaver, mouseWasDown, pressOnDesktop, quitting;
    float visibleShare = 1;
    double last, attachAt, checkAt, powerAt, alertUntil, movedAt, hiddenSince = -1, rateAt;
    long rateFrames;
    Point lastMouse, pressAt;

    public string Mode { get; private set; }
    public double MeasuredFps { get; private set; }
    public SystemAudio Audio { get { return audio; } }
    public SpotifyMedia Spotify { get { return spotify; } }
    public bool WallpaperOn { get { return wallpaperWanted; } }
    public bool OnBattery { get { return battery; } }

    bool SaverOpen { get { return fullscreen != null && fullscreen.Saver; } }
    bool PreviewOpen { get { return !SaverOpen && settings != null && settings.WindowState != FormWindowState.Minimized; } }

    EyeView ActiveView {
        get { return PreviewOpen ? settings.Preview : fullscreen != null ? fullscreen.View : wallpaper != null ? wallpaper.View : null; }
    }

    public WallpaperHost() {
        Mode = "başlıyor";
        Text = "Crimson Eye";
        Eye = new EyeState(S);
        using (Stream stream = GetType().Assembly.GetManifestResourceStream("eye.ico")) icon = new Icon(stream);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Ayarlar", null, (s, e) => ShowSettings());
        menu.Items.Add("Sonraki evre", null, (s, e) => { Eye.Click(); clock.Wake(); });
        menu.Items.Add(new ToolStripSeparator());
        pauseItem = AddToggle(menu, "Duraklat", on => { paused = on; clock.Wake(); });
        wallpaperItem = AddToggle(menu, "Duvar kâğıdı açık", SetWallpaper);
        musicItem = AddToggle(menu, "Müziğe tepki", on => { S.Music = on; S.Save(); });
        menu.Items.Add(new ToolStripMenuItem("Evre", null, StageItems()));
        startupItem = AddToggle(menu, "Windows ile başlat", SetStartup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (s, e) => Quit());
        menu.Opening += (s, e) => {
            pauseItem.Checked = paused;
            wallpaperItem.Checked = wallpaperWanted;
            musicItem.Checked = S.Music;
            startupItem.Checked = Startup.Enabled;
        };
        tray = new NotifyIcon { Text = "Crimson Eye", Icon = icon, ContextMenuStrip = menu };
        tray.DoubleClick += (s, e) => ShowSettings();
        windowEvent = OnWindowEvent;
        windowShown = OnWindowShown;
    }

    ToolStripItem[] StageItems() {
        var items = new ToolStripItem[EyeState.StageCount];
        for (int i = 0; i < items.Length; i++) {
            int stage = i;
            items[i] = new ToolStripMenuItem(SettingsWindow.Stages[i], null, (s, e) => { S.Mode = 0; Eye.GoTo(stage); S.Save(); clock.Wake(); if (settings != null) settings.ReadFromSettings(); });
        }
        return items;
    }

    ToolStripMenuItem AddToggle(ContextMenuStrip menu, string text, Action<bool> set) {
        var item = new ToolStripMenuItem(text);
        item.Click += (s, e) => { set(!item.Checked); if (settings != null) settings.ReadFromSettings(); };
        menu.Items.Add(item);
        return item;
    }

    // ShowInTaskbar kapatılmamalı: pencere sahipli olur ve yayın mesajları (ikinci kopyanın komutları) ulaşmaz.
    protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

    public void Start() {
        IntPtr handle = Handle;
        tray.Visible = true;
        displayPower = Native.WatchDisplayPower(handle);
        foregroundHook = Native.SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, windowEvent, 0, 0, 0);
        minimizeHook = Native.SetWinEventHook(0x0016, 0x0017, IntPtr.Zero, windowEvent, 0, 0, 0);
        shownHook = Native.SetWinEventHook(0x8018, 0x8018, IntPtr.Zero, windowShown, 0, 0, 0);
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        ApplyPowerLevel();
        if (S.AutoStart && !Startup.Enabled) SetStartup(true);
        clock = new FrameClock(this, Tick);
        clock.Start();
        Program.Log("Başladı, sürüm " + ProductVersion);
    }

    // Öne gelen veya küçültülen pencere masaüstünü açmış ya da örtmüş olabilir.
    void OnWindowEvent(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time) {
        checkAt = 0;
        alertUntil = watch.Elapsed.TotalSeconds + 1.5;
        if (clock != null && Mode == "örtülü") clock.Wake();
    }

    // Masaüstü görünmüyorken gelen bildirim sonradan oynatılmaz.
    void OnWindowShown(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time) {
        Point at;
        if (objectId != 0 || hiddenSince >= 0 || clock == null || !Native.IsNotification(window, out at)) return;
        Eye.Notice(at, Screen.PrimaryScreen.Bounds);
        movedAt = watch.Elapsed.TotalSeconds;
        clock.Wake();
    }

    void OnSessionSwitch(object sender, SessionSwitchEventArgs e) {
        if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
        else if (e.Reason == SessionSwitchReason.SessionUnlock) { locked = false; clock.Wake(); }
    }

    void OnDisplayChanged(object sender, EventArgs e) {
        if (wallpaper != null && wallpaper.ScreenBounds != Screen.PrimaryScreen.Bounds) Detach(0.6);
        checkAt = 0;
    }

    protected override void WndProc(ref Message m) {
        if (m.Msg == Native.ControlMessage) { Run((HostCommand)m.WParam.ToInt32()); return; }
        if (m.Msg == Native.TaskbarCreated && clock != null) Detach(1);
        if (m.Msg == WM_POWERBROADCAST && m.WParam.ToInt32() == PBT_POWERSETTINGCHANGE) {
            displayOff = Marshal.ReadInt32(m.LParam, 20) == 0;
            if (!displayOff && clock != null) clock.Wake();
        }
        base.WndProc(ref m);
    }

    void Run(HostCommand command) {
        switch (command) {
            case HostCommand.ShowSettings: ShowSettings(); break;
            case HostCommand.Pause: paused = true; break;
            case HostCommand.Resume: paused = false; clock.Wake(); break;
            case HostCommand.WriteState: WriteState(); break;
            case HostCommand.Saver: TrySaver(); break;
            case HostCommand.Quit: Quit(); break;
        }
    }

    public void ApplyPowerLevel() { Native.PreferEfficiency(S.Power < 2); }

    public void SetStartup(bool on) {
        S.AutoStart = on;
        S.Save();
        try { Startup.Set(on); } catch (Exception e) { Program.Log("Otomatik başlatma: " + e.Message); }
    }

    // Duvar kâğıdını açar, açılışta başlamayı etkinleştirir ve pencereyi kapatıp arka planda sürer.
    public void ApplyToDesktop() {
        SetStartup(true);
        SetWallpaper(true);
        if (wallpaper == null) Attach(watch.Elapsed.TotalSeconds);
        bool applied = wallpaper != null;
        tray.ShowBalloonTip(4000, "Crimson Eye", applied ? "Duvar kâğıdı uygulandı. Saatin yanındaki simgeden ayarlara dönebilirsin." : "Masaüstü henüz hazır değil, birkaç saniye içinde yeniden denenecek.", ToolTipIcon.None);
        if (settings != null) settings.Close();
    }

    public void SetWallpaper(bool on) {
        wallpaperWanted = on;
        if (on) { paused = false; attachAt = 0; } else Detach(0);
        clock.Wake();
    }

    void Detach(double delay) {
        attachAt = watch.Elapsed.TotalSeconds + delay;
        if (wallpaper == null) return;
        WallpaperWindow old = wallpaper;
        wallpaper = null;
        old.Dispose();
    }

    void Attach(double now) {
        var window = new WallpaperWindow(Eye, false);
        string result;
        if (window.AttachToDesktop(out result)) {
            wallpaper = window;
            checkAt = 0;
            // İlk kare hemen çizilir; masaüstü örtülüyken de boş pencere kalmasın.
            window.View.Render();
            Size size = window.Size;
            Program.Log("Masaüstüne yerleşti: " + result + " " + size.Width + "x" + size.Height);
        } else {
            window.Dispose();
            attachAt = now + 2;
            Program.Log("Masaüstü katmanı bekleniyor: " + result);
        }
    }

    public void ShowSettings() {
        if (fullscreen != null) fullscreen.Close();
        if (settings == null) {
            settings = new SettingsWindow(this, icon);
            settings.FormClosed += OnSettingsClosed;
            settings.Show();
        }
        if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
        settings.Activate();
        clock.Wake();
    }

    void OnSettingsClosed(object sender, FormClosedEventArgs e) {
        settings = null;
        S.Save();
        checkAt = 0;
        if (quitting) return;
        // Pencere seyrek açılır; açıkken kullandığı bellek hemen geri verilsin.
        BeginInvoke((Action)CollectMemory);
    }

    static void CollectMemory() {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    public void ShowFullscreen() {
        if (fullscreen != null) return;
        fullscreen = new WallpaperWindow(Eye, true);
        fullscreen.FormClosed += (s, e) => { fullscreen = null; checkAt = 0; clock.Wake(); };
        fullscreen.Show();
        fullscreen.Activate();
        if (settings != null) settings.Close();
    }

    // Düğmeye basan elin fareden çekilmesi gösteriyi hemen kapatmasın diye kısa bir pay bırakılır.
    public void TrySaver() { if (fullscreen == null) OpenSaver(1.5); }

    void OpenSaver(double grace) {
        beforeSaver = Native.GetForegroundWindow();
        saverArmedAt = watch.Elapsed.TotalSeconds + grace;
        saverInput = Native.LastInputTime();
        Eye.Showcase(true);
        fullscreen = new WallpaperWindow(Eye, true, true);
        fullscreen.FormClosed += OnSaverClosed;
        fullscreen.Show();
        Native.SetForegroundWindow(fullscreen.Handle);
        Cursor.Hide();
        clock.Wake();
    }

    void OnSaverClosed(object sender, FormClosedEventArgs e) {
        fullscreen = null;
        Cursor.Show();
        Eye.Showcase(false);
        // Koruyucuyu kapatan tıklama masaüstüne sayılmaz.
        Native.GetAsyncKeyState(MouseKey);
        mouseWasDown = true;
        pressOnDesktop = false;
        checkAt = 0;
        if (quitting) return;
        Native.SetForegroundWindow(beforeSaver);
        clock.Wake();
    }

    void UpdateSaver(double now) {
        if (SaverOpen) {
            uint input = Native.LastInputTime();
            if (now < saverArmedAt) saverInput = input;
            else if (input != saverInput || locked) fullscreen.Close();
            return;
        }
        if (!S.Saver || paused || locked || displayOff || fullscreen != null || now < saverCheckAt) return;
        saverCheckAt = now + 1;
        if (idleSeconds() >= S.SaverMinutes * 60 && !screenInUse()) OpenSaver(.3);
    }

    void Tick() {
        double now = watch.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(0.15, now - last);
        last = now;
        UpdateSaver(now);
        if (wallpaper != null && !wallpaper.Attached) Detach(0.5);
        if (wallpaperWanted && wallpaper == null && now >= attachAt) Attach(now);
        ReadSurroundings(now);

        EyeView view = ActiveView;
        bool preview = PreviewOpen, onDesktop = !preview && fullscreen == null;
        string reason = locked ? "kilitli" : displayOff ? "ekran kapalı" : !onDesktop ? null
            : paused ? "duraklatıldı" : view == null ? "kapalı" : visibleShare <= CoveredShare ? "örtülü" : null;
        if (reason != null) { Sleep(now, reason); return; }

        Mode = preview ? "önizleme" : onDesktop ? "masaüstü" : SaverOpen ? "ekran koruyucu" : "tam ekran";
        hiddenSince = -1;
        Point mouse = Cursor.Position;
        if (mouse != lastMouse) { movedAt = now; lastMouse = mouse; }
        audio.SetActive(S.Music && S.MusicPower > 0);
        spotify.SetActive(S.SpotifyPanel || S.Theme == 5, S.OtherPlayers);
        Eye.UpdateAudio(audio.Read(Eye.SpectrumTarget), dt);
        Eye.UpdateMedia(spotify.Track, dt);
        ReadClick(mouse, preview, now);
        Eye.Idle = Native.IdleSeconds();
        if (now >= lightAt) { lightAt = now + .3; if (S.LightPupil) sampledLight = Native.ScreenLight(out sampledLightX, out sampledLightY); }
        Eye.LightTarget = S.LightPupil ? sampledLight : .5f;
        Eye.LightXTarget = S.LightPupil ? sampledLightX : 0;
        Eye.LightYTarget = S.LightPupil ? sampledLightY : 0;
        if (now >= brightAt) { brightAt = now + 2; if (S.DarkSleep) monitorBright = Native.MonitorBrightness(); }
        Eye.DarkCloseTarget = S.DarkSleep && monitorBright >= 0 ? Math.Max(0, Math.Min(1, 1 - (monitorBright - 2) / 12f)) : 0;
        Eye.Update(dt, mouse, preview ? view.RectangleToScreen(view.ClientRectangle) : Screen.PrimaryScreen.Bounds);
        bool lively = Eye.Animating || now - movedAt < MouseHold || (S.Music && Eye.MusicAmount > 0 && Eye.AudioLevel > .035f);
        clock.FramesPerSecond = TargetRate(lively);

        view.Render();
        // Ayarlar açıkken duvar kâğıdı da güncel kalır.
        if (preview && wallpaper != null && !paused && visibleShare > CoveredShare) wallpaper.View.Render();
        if (wallpaper != null && wallpaper.View.HoldsDevice && !wallpaper.Visible) wallpaper.Show();
        if (preview) settings.ShowLevels();
        MeasureRate(now, view);
    }

    void MeasureRate(double now, EyeView view) {
        if (view == ratedView && now - rateAt < 1) return;
        MeasuredFps = view == ratedView ? (view.Frames - rateFrames) / (now - rateAt) : 0;
        ratedView = view;
        rateFrames = view.Frames;
        rateAt = now;
        if (settings != null) settings.ShowStatus();
    }

    int TargetRate(bool lively) {
        if (Eye.Sleeping) return 8;
        int[] rate = batterySaver ? SaverRate : Rates[battery ? Math.Max(0, S.Power - 1) : S.Power];
        return rate[lively ? 0 : 1];
    }

    void Sleep(double now, string reason) {
        Mode = reason;
        MeasuredFps = 0;
        ratedView = null;
        audio.SetActive(false);
        spotify.SetActive(false, false);
        Native.GetAsyncKeyState(MouseKey);
        mouseWasDown = pressOnDesktop = false;
        clock.FramesPerSecond = now < alertUntil ? 10 : 1;
        if (hiddenSince < 0) hiddenSince = now;
        // Uzun süre görünmüyorsa ekran kartı belleği de bırakılır; altta sabit duvar kâğıdı kalır.
        if (now - hiddenSince > ReleaseAfter && wallpaper != null && wallpaper.View.HoldsDevice) {
            wallpaper.Hide();
            wallpaper.View.ReleaseDevice();
            CollectMemory();
        }
    }

    void ReadSurroundings(double now) {
        if (now >= powerAt) { powerAt = now + 5; Native.ReadPower(out battery, out batterySaver); }
        if (now < checkAt || wallpaper == null || fullscreen != null) return;
        checkAt = now + (now < alertUntil ? 0.1 : 1);
        if (Native.KeepBelowIcons(wallpaper.Handle)) Program.Log("Başka bir duvar kâğıdının üstüne alındı");
        visibleShare = Native.VisibleShare(Screen.PrimaryScreen.WorkingArea);
    }

    static int MouseKey { get { return SystemInformation.MouseButtonsSwapped ? 2 : 1; } }

    // Masaüstündeki tıklamalar Explorer'a gittiği için düğme durumu okunur.
    // Simgeye basmak ve sürükleyerek seçim yapmak evreyi değiştirmez.
    void ReadClick(Point mouse, bool preview, double now) {
        short key = Native.GetAsyncKeyState(MouseKey);
        if (preview || (fullscreen == null && !S.DesktopClick)) { mouseWasDown = pressOnDesktop = false; return; }
        bool down = (key & 0x8000) != 0, tapped = !down && !mouseWasDown && (key & 1) != 0;
        if ((down && !mouseWasDown) || tapped) {
            pressAt = mouse;
            pressOnDesktop = fullscreen != null || Native.IsEmptyDesktop(mouse);
        }
        if (!down && (mouseWasDown || tapped)) {
            Size drag = SystemInformation.DragSize;
            if (pressOnDesktop && Math.Abs(mouse.X - pressAt.X) <= drag.Width && Math.Abs(mouse.Y - pressAt.Y) <= drag.Height) { Eye.Poke(pressAt, Screen.PrimaryScreen.Bounds); Eye.Click(); movedAt = now; }
            pressOnDesktop = false;
        }
        mouseWasDown = down;
    }

    void WriteState() {
        EyeView view = ActiveView;
        string[] lines = {
            "surum=" + ProductVersion, "durum=" + Mode, "guc=" + S.Power, "pil=" + battery,
            "hedefFps=" + clock.FramesPerSecond,
            "olculenFps=" + MeasuredFps.ToString("F1", CultureInfo.InvariantCulture),
            "gorunenPay=" + visibleShare.ToString("F3", CultureInfo.InvariantCulture),
            "gpu=" + (view == null ? "" : view.GpuName),
            "gpuMs=" + (view == null ? 0 : view.GpuMilliseconds).ToString("F3", CultureInfo.InvariantCulture),
            "kare=" + (view == null ? 0 : view.Frames), "evre=" + Eye.Stage,
            "duygu=" + string.Format(CultureInfo.InvariantCulture, "hareketli {0:F2} sakin {1:F2} yorgun {2:F2} vurus {3:F2} ses {4:F2}", Eye.Excited, Eye.Calm, Eye.Tired, Eye.BeatPace, Eye.Loudness),
            "ses=" + audio.Status, "spotify=" + spotify.Status, "parlaklik=" + monitorBright
        };
        try { File.WriteAllLines(Path.Combine(Program.DataDir, "runtime-state.txt"), lines); } catch (IOException) { }
    }

    public void Quit() {
        if (quitting) return;
        quitting = true;
        S.Stage = Eye.HomeStage;
        S.Save();
        Application.Exit();
    }

    // Windows kapanırken yalnızca ayarlar kaydedilir, kapanış engellenmez.
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (e.CloseReason == CloseReason.WindowsShutDown) S.Save();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing) {
        if (disposing && clock != null) {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            Native.UnhookWinEvent(foregroundHook);
            Native.UnhookWinEvent(minimizeHook);
            Native.UnhookWinEvent(shownHook);
            Native.UnregisterPowerSettingNotification(displayPower);
            clock.Dispose();
            clock = null;
            audio.Dispose();
            spotify.Dispose();
            if (wallpaper != null) wallpaper.Dispose();
            tray.Visible = false;
            tray.Dispose();
            icon.Dispose();
        }
        base.Dispose(disposing);
    }
}
}
