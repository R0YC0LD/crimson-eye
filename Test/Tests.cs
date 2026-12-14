using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CrimsonEye {
static class Tests {
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static int failed;

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

    static void Check(string name, bool ok, object detail = null) {
        if (!ok) failed++;
        Console.WriteLine((ok ? "gecti  " : "KALDI  ") + name + (detail == null ? "" : "  [" + detail + "]"));
    }

    static void Pump(double seconds) {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < seconds) { Application.DoEvents(); Thread.Sleep(2); }
    }

    static Form Surface(EyeView view, int width, int height) {
        var form = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(width, height) };
        view.Size = form.ClientSize;
        form.Controls.Add(view);
        IntPtr handle = view.Handle;
        return form;
    }

    static void SettingsAreForgiving() {
        var s = new Settings();
        s.Read(new[] {"Mode=bozuk", "Scale=9999", "Tears=belki", "Glitch=12", "Yabanci=1", "satir"});
        Check("bozuk ayar satırı diğerlerini etkilemiyor", s.Mode == 0 && s.Scale == 140 && s.Tears && s.Glitch == 12);
    }

    static void Titles() {
        Check("Türkçe başlık", MediaArtwork.Display("Işığın peşinde") == "IŞIĞIN PEŞİNDE", MediaArtwork.Display("Işığın peşinde"));
        Check("İngilizce başlık", MediaArtwork.Display("Midnight city") == "MIDNIGHT CITY");
        Check("Kore ve Kiril harfleri korunuyor", MediaArtwork.Display("봄날 Весна") == "봄날 ВЕСНА");
        Check("bozuk Unicode hataya yol açmıyor", MediaArtwork.Display("a\ud800") != null);
    }

    static void Stages() {
        var state = new EyeState(new Settings());
        var screen = new Rectangle(0, 0, 1920, 1080);
        state.Click();
        for (int i = 0; i < 20; i++) state.Update(.016f, new Point(960, 540), screen);
        Check("tıklama evreyi ilerletiyor", state.Stage == 1, state.Stage);
        state.Click(); state.Click(); state.Update(.016f, Point.Empty, screen);
        Check("son evreden sonra başa dönüyor", LastStageWraps());
        Check("üç hızlı tık bozulma başlatıyor", state.Storm > 0);
        for (int i = 0; i < 300; i++) state.Update(.016f, Point.Empty, screen);
        Check("bozulma kendiliğinden bitiyor", state.Storm == 0);
    }

    static bool LastStageWraps() {
        var state = new EyeState(new Settings { Stage = EyeState.StageCount - 1 });
        state.Click();
        for (int i = 0; i < 20; i++) state.Update(.016f, Point.Empty, new Rectangle(0, 0, 100, 100));
        return state.Stage == 0;
    }

    static void SleepAndWake() {
        var state = new EyeState(new Settings { SleepMinutes = 1 });
        var screen = new Rectangle(0, 0, 1920, 1080);
        state.Idle = 50;
        for (int i = 0; i < 100; i++) state.Update(.1f, Point.Empty, screen);
        bool awake = !state.Sleeping;
        state.Idle = 61;
        for (int i = 0; i < 100; i++) state.Update(.1f, Point.Empty, screen);
        Check("boşta kalınca uyuyor", awake && state.Sleeping && state.Closed > .99f, state.Closed);
        state.AudioLevel = .5f;
        for (int i = 0; i < 10; i++) state.Update(.1f, Point.Empty, screen);
        Check("müzik başlayınca uyanıyor", !state.Sleeping && state.Sleepiness == 0);
        state.AudioLevel = 0;
        for (int i = 0; i < 100; i++) state.Update(.1f, Point.Empty, screen);
        state.Idle = 0;
        state.Update(.1f, new Point(5, 5), screen);
        Check("fareye dokununca gözünü açıyor", state.Wide > .5f);
    }

    static void Run(EyeState state, float seconds, Action<float> each = null) {
        for (float t = 0; t < seconds; t += .02f) { if (each != null) each(t); state.Update(.02f, new Point(500, 500), new Rectangle(0, 0, 1000, 1000)); }
    }

    static void PlayBeats(EyeState state, float perSecond, float level) {
        Run(state, 25, t => state.UpdateAudio(new AudioFrame { Level = level, Bass = level, Beat = .6f, BeatSerial = (long)(t * perSecond) + 1 }, .02f));
    }

    static void Moods() {
        var noon = new DateTime(2026, 1, 1, 14, 0, 0);
        var lively = new EyeState(new Settings { Squint = false }) { Now = () => noon };
        PlayBeats(lively, 3, .8f);
        var slow = new EyeState(new Settings { Squint = false }) { Now = () => noon };
        PlayBeats(slow, .5f, .3f);
        Check("hareketli ve sakin müzik ayrılıyor", lively.Excited > .8f && lively.Calm < .1f && slow.Calm > .8f && slow.Excited < .1f, lively.Excited.ToString("F2") + " / " + slow.Calm.ToString("F2"));
        var starting = new EyeState(new Settings()) { Now = () => noon };
        Run(starting, 5, t => starting.UpdateAudio(new AudioFrame { Level = .7f }, .02f));
        Check("şarkı başlar başlamaz sakin sanılmıyor", starting.Calm == 0);
        Check("sakin müzikte kapak iniyor, hareketlide göz açılıyor", slow.Closed > .12f && lively.Openness > .3f);
        Run(lively, 30, t => lively.UpdateAudio(new AudioFrame(), .02f));
        Check("müzik bitince duygu sönüyor", lively.Excited < .05f && lively.Calm < .05f);
        Check("gece yorgunluğu", EyeState.Night(14) == 0 && EyeState.Night(22.9f) == 0 && EyeState.Night(0) > .4f && EyeState.Night(3) == 1 && EyeState.Night(7) == 0);
        bool smooth = true;
        for (float h = 0; h < 24; h += .05f) if (Math.Abs(EyeState.Night(h) - EyeState.Night((h + .05f) % 24)) > .06f) smooth = false;
        Check("yorgunluk saatle birden sıçramıyor", smooth);
        var off = new EyeState(new Settings { Emotions = false }) { Now = () => noon.AddHours(13) };
        PlayBeats(off, 3, .8f);
        Check("duygular kapatılabiliyor", off.Excited == 0 && off.Calm == 0 && off.Tired == 0);
    }

    static void Notices() {
        var screen = new Rectangle(0, 0, 1000, 1000);
        var state = new EyeState(new Settings { SleepMinutes = 1, Wander = false }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        Run(state, 2);
        state.Notice(new Point(950, 900), screen);
        Run(state, .7f);
        bool looked = state.X > .8f && state.Y < -.7f && state.Alert > .9f;
        Run(state, 4);
        Check("bildirime bakıp geri dönüyor", looked && Math.Abs(state.X) < .1f && state.Alert == 0, state.X);
        state.Idle = 61;
        Run(state, 12);
        bool asleep = state.Sleeping;
        state.Notice(new Point(950, 900), screen);
        Run(state, .8f);
        bool woke = state.Sleepiness == 0 && state.Closed < .6f;
        Run(state, 16);
        Check("uykuda bildirimle uyanıp yeniden dalıyor", asleep && woke && state.Sleeping);
    }

    static void Showcases() {
        var state = new EyeState(new Settings { SleepMinutes = 1, Stage = 2 }) { Idle = 600 };
        state.Showcase(true);
        Check("gösteri karanlıkta kapalı gözle başlıyor", state.Fade == 0 && state.Closed == 1);
        Run(state, 4);
        bool open = state.Fade == 1 && !state.Sleeping && state.Sleepiness == 0;
        Run(state, 45);
        bool moved = state.Stage != 2 && state.S.Stage == 2 && state.HomeStage == 2;
        state.Showcase(false);
        Run(state, 1);
        Check("gösteride evreler değişiyor, bitince eski evreye dönüyor", open && moved && state.Stage == 2 && state.S.Stage == 2, state.Stage);
    }

    static float Pup(float light) {
        var s = new EyeState(new Settings { Wander = false, Squint = false, Music = false }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        s.LightTarget = light;
        Run(s, 5);
        return s.Pupil;
    }

    static void LightPupil() {
        float dark = Pup(0f), bright = Pup(1f);
        Check("karanlıkta göz bebeği büyür", dark > bright + .02f, dark - bright);
    }

    static void Touch() {
        var screen = new Rectangle(0, 0, 1000, 1000);
        var s = new EyeState(new Settings { Wander = false, Squint = false, Scale = 100 }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        Run(s, 1);
        float resting = s.Pupil;
        s.Poke(new Point(500, 500), screen);
        Run(s, .12f);
        Check("dokununca irkilip bebek büyüyor", s.Pupil > resting + .03f, s.Pupil - resting);
        s.Poke(new Point(880, 500), screen);
        Run(s, .25f);
        Check("tıklanan yöne bakıyor", s.X > .3f, s.X);
    }

    static void DarkEye() {
        var screen = new Rectangle(0, 0, 1000, 1000);
        var s = new EyeState(new Settings { Wander = false, Sleep = false, Squint = false }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        s.DarkCloseTarget = 1;
        for (int i = 0; i < 60; i++) s.Update(.03f, new Point(850, 500), screen);
        Check("en düşük parlaklıkta göz kapanıyor", s.Closed > .95f, s.Closed);
        Check("kapalıyken bakış kapak altında hareket ediyor", s.X > .5f, s.X);
    }

    static void CursorFollow() {
        var screen = new Rectangle(0, 0, 1000, 1000);
        var s = new EyeState(new Settings { Wander = false, Restless = false, Stares = false, CursorFollow = true, Sleep = false, Touch = false, Squint = false }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        for (int i = 0; i < 40; i++) s.Update(.05f, new Point(900 + i % 2, 500), screen);
        Check("imleci takip: göz imlece gider", s.X > .6f, s.X);
    }

    static void Restless() {
        var screen = new Rectangle(0, 0, 1000, 1000);
        var s = new EyeState(new Settings { Wander = false, Restless = true, CursorFollow = false, Stares = false, Sleep = false, Touch = false, Squint = false }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        float maxX = 0, maxU = 0;
        for (int i = 0; i < 300; i++) { s.Update(.05f, new Point(500, 500), screen); maxX = Math.Max(maxX, Math.Abs(s.X)); maxU = Math.Max(maxU, s.Unease); }
        Check("tedirgin: kenara kaçamak bakış", maxX > .4f, maxX);
        Check("tedirgin: ara sıra kısık an", maxU > .5f, maxU);
    }

    static void SuddenStare() {
        var screen = new Rectangle(0, 0, 1000, 1000);
        var s = new EyeState(new Settings { Wander = false, Restless = false, CursorFollow = false, Stares = true, Sleep = false, Touch = false, Squint = false }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        float best = 0, gx = 9, gy = 9;
        for (int i = 0; i < 460; i++) { s.Update(.1f, new Point(820, 300), screen); if (s.Stare > best) { best = s.Stare; gx = s.X; gy = s.Y; } }
        Check("ani bakış tetikleniyor", best > .9f, best);
        Check("ani bakış ekranın ortasına kilitlenir", Math.Abs(gx) < .08f && Math.Abs(gy) < .08f, Math.Abs(gx) + Math.Abs(gy));
    }

    static void LightDir() {
        var s = new EyeState(new Settings { Wander = false }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        s.LightXTarget = 1; s.LightYTarget = -1;
        Run(s, 5);
        Check("yansıma ışığın yönüne kayıyor", s.LightX > .8f && s.LightY < -.8f, s.LightX);
    }

    static void HoverIntent() {
        var screen = new Rectangle(0, 0, 1000, 1000);
        var s = new EyeState(new Settings { Wander = true, Squint = false, Scale = 100 }) { Now = () => new DateTime(2026, 1, 1, 14, 0, 0) };
        for (int i = 0; i < 100; i++) s.Update(.03f, new Point(500 + (i % 2), 500), screen);
        Check("üzerine gelince dikkat yükseliyor", s.Attention > .6f, s.Attention);
        for (int i = 0; i < 200; i++) s.Update(.03f, new Point(5, 5), screen);
        Check("uzaklaşınca dikkat düşüyor", s.Attention < .1f, s.Attention);
    }

    static void Song() {
        var state = new EyeState(new Settings());
        var track = new MediaTrack { Title = "a", Artist = "b", Revision = 1, Playing = true, Position = 30, Duration = 120 };
        Check("süre halkası", Math.Abs(track.Progress - .25f) < .01f && new MediaTrack().Progress == -1);
        for (int i = 0; i < 60; i++) { state.UpdateMedia(track, .05f); state.Update(.05f, Point.Empty, new Rectangle(0, 0, 10, 10)); }
        bool shown = state.MediaOpacity > .95f;
        var stopped = new MediaTrack { Title = "a", Artist = "b", Revision = 1, Position = 30, Duration = 120 };
        for (int i = 0; i < 60; i++) { state.UpdateMedia(stopped, .05f); state.Update(.05f, Point.Empty, new Rectangle(0, 0, 10, 10)); }
        bool dimmed = Math.Abs(state.MediaOpacity - .45f) < .03f;
        for (int i = 0; i < 480; i++) { state.UpdateMedia(stopped, .05f); state.Update(.05f, Point.Empty, new Rectangle(0, 0, 10, 10)); }
        Check("duraklatılan şarkı soluyor, sonra kayboluyor", shown && dimmed && state.Track == null);
        using (var cover = new Bitmap(64, 64)) {
            using (Graphics g = Graphics.FromImage(cover)) { g.Clear(Color.FromArgb(30, 30, 34)); g.FillRectangle(Brushes.SteelBlue, 0, 0, 40, 64); }
            float[] c = SpotifyMedia.Dominant(cover);
            Check("kapak rengi", c[2] > .99f && c[0] < c[1] && c[1] < c[2], c[0].ToString("F2") + " " + c[1].ToString("F2") + " " + c[2].ToString("F2"));
        }
        foreach (string title in new[]{"", "A", "Supercalifragilisticexpialidocious", "봄날", "Symphony No. 9 in D minor, Op. 125 \"Choral\": IV. Finale - Presto - Allegro assai"})
            using (Bitmap text = MediaArtwork.Compose(new MediaTrack { Title = title, Artist = "Uzun Bir Sanatçı Adı, İkinci Sanatçı, Üçüncü Sanatçı" })) {
                bool outside = false;
                for (int y = 0; y < text.Height; y += 2) for (int x = 0; x < text.Width; x += 2)
                    if (text.GetPixel(x, y).R > 60 && Math.Sqrt((x - 256) * (x - 256) + (y - 256) * (y - 256)) > 250) outside = true;
                Check("yazı göz bebeğinden taşmıyor", !outside, title.Length > 20 ? title.Substring(0, 20) : title);
            }
    }

    static void DeviceLoss() {
        var view = new EyeView(new EyeState(new Settings()));
        using (Surface(view, 640, 360)) {
            view.Render();
            long before = view.Frames;
            D3D.Present lost = (self, interval, flags) => unchecked((int)0x887A0005);
            typeof(EyeView).GetField("present", Hidden).SetValue(view, lost);
            view.Render();
            bool released = !view.HoldsDevice && view.Frames == before;
            Thread.Sleep(1100);
            view.Render();
            Check("ekran kartı kaybından sonra çizim geri geliyor", before == 1 && released && view.HoldsDevice && view.Frames == before + 1);
        }
    }

    static void Desktop() {
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        float before = Native.VisibleShare(area);
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 50; i++) Native.VisibleShare(area);
        Check("görünürlük ölçümü ucuz", watch.Elapsed.TotalMilliseconds / 50 < 5, (watch.Elapsed.TotalMilliseconds / 50).ToString("F2") + " ms, görünen " + before.ToString("F2"));
        int icons = 0, empty = 0;
        for (int y = area.Top + 20; y < area.Bottom; y += 40)
            for (int x = area.Left + 20; x < area.Right; x += 40)
                if (Native.DesktopIconAt(new Point(x, y))) icons++; else empty++;
        Check("simge ve boş alan ayırt ediliyor", icons > 0 && empty > 0, icons + " simge noktası, " + empty + " boş");
    }

    static void HostWindow(string folder) {
        using (var host = new WallpaperHost()) {
            IntPtr handle = host.Handle;
            Check("Windows kapanışına izin veriliyor", SendMessage(handle, 0x11, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero);
            typeof(WallpaperHost).GetField("clock", Hidden).SetValue(host, new FrameClock(host, () => { }));
            host.ShowSettings();
            var window = (SettingsWindow)typeof(WallpaperHost).GetField("settings", Hidden).GetValue(host);
            window.WindowState = FormWindowState.Minimized;
            Native.PostMessage((IntPtr)Native.HWND_BROADCAST, Native.ControlMessage, new IntPtr((int)HostCommand.ShowSettings), IntPtr.Zero);
            Pump(.5);
            Check("ikinci kopyanın komutu ulaşıyor", window.WindowState == FormWindowState.Normal);
            MethodInfo tick = typeof(WallpaperHost).GetMethod("Tick", Hidden);
            typeof(WallpaperHost).GetField("wallpaperWanted", Hidden).SetValue(host, false);
            Check("ayarlar açıkken de kapanışa izin veriliyor", SendMessage(window.Handle, 0x11, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero);
            for (int page = 0; page < 4; page++) {
                window.ShowPage(page);
                for (int i = 0; i < 45; i++) { tick.Invoke(host, null); Pump(.03); }
                using (var image = new Bitmap(window.Width, window.Height))
                using (Graphics g = Graphics.FromImage(image)) {
                    IntPtr dc = g.GetHdc();
                    PrintWindow(window.Handle, dc, 2);
                    g.ReleaseHdc(dc);
                    image.Save(Path.Combine(folder, "ayar-" + page + ".png"));
                }
            }
            typeof(WallpaperHost).GetField("wallpaperWanted", Hidden).SetValue(host, true);
            tick.Invoke(host, null);
            var wall = (WallpaperWindow)typeof(WallpaperHost).GetField("wallpaper", Hidden).GetValue(host);
            Check("duvar kâğıdı yerleşince ilk kare çiziliyor", wall != null && wall.View.Frames >= 1);
            long drawn = wall.View.Frames;
            Check("simgelerin hemen altında", !Native.KeepBelowIcons(wall.Handle));
            for (int i = 0; i < 24; i++) {
                typeof(WallpaperHost).GetField("checkAt", Hidden).SetValue(host, double.MaxValue);
                typeof(WallpaperHost).GetField("visibleShare", Hidden).SetValue(host, .5f);
                tick.Invoke(host, null);
                Pump(.05);
            }
            Check("ayarlar açıkken masaüstü de çiziliyor", wall.View.Frames >= drawn + 5, wall.View.Frames - drawn);
            typeof(WallpaperHost).GetField("screenInUse", Hidden).SetValue(host, (Func<bool>)(() => false));
            typeof(WallpaperHost).GetField("idleSeconds", Hidden).SetValue(host, (Func<double>)(() => host.S.SaverMinutes * 60 - 1));
            tick.Invoke(host, null);
            bool early = typeof(WallpaperHost).GetField("fullscreen", Hidden).GetValue(host) != null;
            typeof(WallpaperHost).GetField("idleSeconds", Hidden).SetValue(host, (Func<double>)(() => host.S.SaverMinutes * 60));
            typeof(WallpaperHost).GetField("saverCheckAt", Hidden).SetValue(host, 0.0);
            tick.Invoke(host, null);
            Check("ekran koruyucu süre dolunca kendiliğinden başlıyor", !early && typeof(WallpaperHost).GetField("fullscreen", Hidden).GetValue(host) != null);
            var saver = (WallpaperWindow)typeof(WallpaperHost).GetField("fullscreen", Hidden).GetValue(host);
            // Ölçüm sırasında gerçek fare hareketi koruyucuyu kapatmasın diye kapanma dondurulur.
            typeof(WallpaperHost).GetField("saverArmedAt", Hidden).SetValue(host, double.MaxValue);
            for (int i = 0; i < 12; i++) { tick.Invoke(host, null); Pump(.03); }
            Check("ekran koruyucu ekranı kaplıyor", saver != null && saver.TopMost && saver.Bounds == Screen.PrimaryScreen.Bounds && saver.View.Frames > 5 && host.Mode == "ekran koruyucu", host.Mode);
            typeof(WallpaperHost).GetField("saverArmedAt", Hidden).SetValue(host, 0.0);
            typeof(WallpaperHost).GetField("saverInput", Hidden).SetValue(host, Native.LastInputTime() - 1);
            tick.Invoke(host, null);
            Check("fare veya klavye koruyucuyu kapatıyor", saver.IsDisposed && typeof(WallpaperHost).GetField("fullscreen", Hidden).GetValue(host) == null && !host.Eye.Showcasing && host.Mode == "önizleme", host.Mode);
            EyeView preview = window.Preview;
            window.Close();
            Check("ayarlar kapanınca önizleme kaynağı bırakılıyor", !preview.HoldsDevice && typeof(WallpaperHost).GetField("settings", Hidden).GetValue(host) == null);
        }
    }

    static void Shot(string path, Settings settings, MediaTrack track, Action<EyeState> change, int width = 1920, int height = 1080) {
        var state = new EyeState(settings) { Time = 9.5f, Now = () => new DateTime(2026, 12, 11, 14, 38, 24, 500) };
        var screen = new Rectangle(0, 0, 1000, 1000);
        for (int i = 0; i < 100; i++) { state.UpdateMedia(track, .016f); state.Update(.016f, new Point(540, 470), screen); }
        state.Blink = 0;
        if (change != null) change(state);
        var view = new EyeView(state);
        using (Surface(view, width, height)) view.SavePng(path);
    }

    static void Render(string folder) {
        string[] names = {"0", "1", "2", "3", "4", "5", "6", "7", "8", "9"};
        for (int stage = 0; stage < EyeState.StageCount; stage++)
            Shot(Path.Combine(folder, "evre-" + names[stage] + ".png"), new Settings { Stage = stage, Theme = stage % 5, Squint = false, Wander = false, Density = 60, Scale = 86 }, null, null);
        Shot(Path.Combine(folder, "kapali-sol.png"), new Settings { Stage = 0, Theme = 0, Squint = false, Wander = false, Density = 60, Scale = 86 }, null, st => { st.DarkClose = 1; st.X = -.85f; });
        Shot(Path.Combine(folder, "kapali-orta.png"), new Settings { Stage = 0, Theme = 0, Squint = false, Wander = false, Density = 60, Scale = 86 }, null, st => { st.DarkClose = 1; st.X = 0f; });
        Shot(Path.Combine(folder, "kapali-sag.png"), new Settings { Stage = 0, Theme = 0, Squint = false, Wander = false, Density = 60, Scale = 86 }, null, st => { st.DarkClose = 1; st.X = .85f; });
        Shot(Path.Combine(folder, "isik-sag.png"), new Settings { Stage = 0, Theme = 0, Squint = false, Wander = false, Density = 60, Scale = 86 }, null, st => st.LightX = .9f);
        Shot(Path.Combine(folder, "isik-sol.png"), new Settings { Stage = 0, Theme = 0, Squint = false, Wander = false, Density = 60, Scale = 86 }, null, st => st.LightX = -.9f);
        var song = new MediaTrack { Title = "Işığın Peşinde Yürüyen Gölge", Artist = "Şebnem Ferah", Revision = 1, Playing = true, Position = 80, Duration = 210 };
        Shot(Path.Combine(folder, "sarki.png"), new Settings { Squint = false, Density = 60, Scale = 86 }, song, s => { s.AudioLevel = .6f; s.MusicAmount = .75f; for (int i = 0; i < 24; i++) s.Spectrum[i] = .35f + .5f * (float)Math.Abs(Math.Sin(i * 1.3)); });
        for (int stage = 1; stage < EyeState.StageCount; stage++)
            Shot(Path.Combine(folder, "sarki-" + stage + ".png"), new Settings { Stage = stage, Theme = stage % 5, Squint = false, Wander = false, Density = 60, Scale = 80, SpotifySize = stage == 2 ? 100 : 80 }, song, null);
        foreach (int side in new[] { -1, 1 })
            Shot(Path.Combine(folder, "derinlik" + side + ".png"), new Settings { Stage = 3, Squint = false, Density = 60, Scale = 86 }, null, s => { s.X = s.ViewX = side * .8f; s.Y = s.ViewY = side * -.4f; });
        Shot(Path.Combine(folder, "yorgun.png"), new Settings { Squint = false, Density = 60, Scale = 86 }, null, s => s.Tired = 1);
        Shot(Path.Combine(folder, "bildirim.png"), new Settings { Squint = false, Density = 60, Scale = 86 }, null, s => {
            s.Notice(new Point(850, 820), new Rectangle(0, 0, 1000, 1000));
            for (int i = 0; i < 40; i++) s.Update(.016f, new Point(540, 470), new Rectangle(0, 0, 1000, 1000));
        });
        Shot(Path.Combine(folder, "uyku.png"), new Settings { Squint = false, Density = 60, Scale = 86 }, null, s => { s.Sleepiness = 1; s.Breath = .5f; });
        Shot(Path.Combine(folder, "bakis.png"), new Settings { Squint = false, Density = 60, Scale = 86 }, null, s => { s.X = .8f; s.Y = .6f; s.Blink = .35f; });
        Shot(Path.Combine(folder, "stare.png"), new Settings { Squint = false, Wander = false, Density = 60, Scale = 86 }, null, s => { s.X = 0; s.Y = 0; s.ViewX = 0; s.ViewY = 0; s.Stare = 1; });
    }

    [STAThread]
    static int Main(string[] args) {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Directory.CreateDirectory(Program.DataDir);
        if (args.Length > 1) { Render(args[0]); return 0; }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Action[] all = { SettingsAreForgiving, Titles, Stages, SleepAndWake, Moods, Notices, Showcases, LightPupil, LightDir, DarkEye, CursorFollow, Restless, SuddenStare, Touch, HoverIntent, Song, DeviceLoss, Desktop, () => HostWindow(args[0]), () => Render(args[0]) };
        foreach (Action test in all)
            try { test(); } catch (Exception e) { Check(test.Method.Name, false, e); }
        Console.WriteLine(failed == 0 ? "Hepsi geçti" : failed + " test kaldı");
        return failed;
    }
}
}
