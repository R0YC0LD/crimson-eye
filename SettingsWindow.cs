using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CrimsonEye {
// Yalnızca açıkken var olan ayar penceresi. Kapanınca önizleme ve ekran kartı kaynakları bırakılır.
public class SettingsWindow : Form {
    static readonly float Scaling = ReadScaling();
    static readonly int FieldWidth = Px(280);
    public static readonly string[] Stages = {"Crimson Eye", "Uyanış", "Gözcü", "Kızıl Mühür", "Crimson Eclipse", "Ejder", "Kara Delik"};

    readonly WallpaperHost host;
    readonly Settings S;
    readonly List<Action> refreshers = new List<Action>();
    readonly List<RadioButton> tabs = new List<RadioButton>();
    readonly Panel pages;
    readonly FlowLayoutPanel tabRow;
    readonly Label status, musicStatus;
    readonly MusicMeter meter;
    bool refreshing;

    public readonly EyeView Preview;

    public SettingsWindow(WallpaperHost host, Icon icon) {
        this.host = host;
        S = host.S;
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.None;
        Text = "Crimson Eye";
        Icon = icon;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Palette.Ground;
        ForeColor = Palette.Text;
        ClientSize = new Size(Px(1000), Px(640));
        MinimumSize = new Size(Px(760), Px(520));
        StartPosition = FormStartPosition.CenterScreen;

        var side = new Panel { Dock = DockStyle.Right, Width = Px(336), BackColor = Palette.Panel };
        tabRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(52), Padding = Pad(20, 14, 0, 0), WrapContents = false };
        pages = new Panel { Dock = DockStyle.Fill };
        side.Controls.Add(pages);
        side.Controls.Add(tabRow);

        FlowLayoutPanel eye = AddPage("Göz");
        AddChoice(eye, "Evre", StageOptions(), () => S.Mode, v => S.Mode = v);
        AddChoice(eye, "Renk", new[] {"Kırmızı", "Mor", "Camgöbeği", "Altın", "Yeşil", "Çalan şarkının kapağından"}, () => S.Theme, v => S.Theme = v);
        AddSlider(eye, "Göz boyutu", 60, 140, () => S.Scale, v => S.Scale = v);
        AddSlider(eye, "Karakter boyutu", 60, 160, () => S.Density, v => S.Density = v);
        AddSlider(eye, "İmleci takip hızı", 10, 100, () => S.Speed, v => S.Speed = v);
        AddSlider(eye, "Bozulma efekti (3 hızlı tık)", 0, 100, () => S.Glitch, v => S.Glitch = v);
        AddCheck(eye, "Kan gözyaşları", () => S.Tears, v => S.Tears = v);
        AddCheck(eye, "Göz üstündeki yara izi", () => S.Scar, v => S.Scar = v);
        AddCheck(eye, "İmleç yaklaşınca kısılsın", () => S.Squint, v => S.Squint = v);
        AddCheck(eye, "Arka planda akan karakterler", () => S.Noise, v => S.Noise = v);

        FlowLayoutPanel life = AddPage("Davranış");
        AddCheck(life, "Müziğe ve saate göre duygu göstersin", () => S.Emotions, v => S.Emotions = v);
        AddCheck(life, "Bildirim gelince oraya baksın", () => S.Notices, v => S.Notices = v);
        AddCheck(life, "Boşta kalınca etrafa baksın", () => S.Wander, v => S.Wander = v);
        AddCheck(life, "Fare imlecini takip etsin", () => S.CursorFollow, v => S.CursorFollow = v);
        AddCheck(life, "Tedirgin bakışlar (kaçamak, kısık an)", () => S.Restless, v => S.Restless = v);
        AddCheck(life, "Ara sıra ekranın ortasına ani bakış", () => S.Stares, v => S.Stares = v);
        AddCheck(life, "Ekran ışığına tepki (bebek ve yansıma)", () => S.LightPupil, v => S.LightPupil = v);
        AddCheck(life, "Dokununca tepki versin", () => S.Touch, v => S.Touch = v);
        AddCheck(life, "En düşük parlaklıkta göz kapansın", () => S.DarkSleep, v => S.DarkSleep = v);
        AddCheck(life, "Bilgisayar boştayken uyusun", () => S.Sleep, v => S.Sleep = v);
        AddSlider(life, "Uykuya dalma süresi", 1, 30, () => S.SleepMinutes, v => S.SleepMinutes = v, "{0} dakika");
        AddCheck(life, "Şarkı yokken göz bebeğinde saat", () => S.Clock, v => S.Clock = v);
        AddCheck(life, "Masaüstüne tıklayınca evre değişsin", () => S.DesktopClick, v => S.DesktopClick = v);
        AddCheck(life, "Ekran koruyucu olarak açılsın", () => S.Saver, v => S.Saver = v);
        AddSlider(life, "Ekran koruyucu süresi", 1, 60, () => S.SaverMinutes, v => S.SaverMinutes = v, "{0} dakika");
        AddButton(life, "Ekran koruyucuyu dene", 190, host.TrySaver).Margin = Pad(0, 10, 0, 0);
        AddNote(life, "Video, oyun ve sunum açıkken ekran koruyucu başlamaz. Fare veya klavyeyle kapanır.\nGöz müzik çalarken uyumaz.", 84);

        FlowLayoutPanel music = AddPage("Müzik");
        AddCheck(music, "Müziğe tepki versin", () => S.Music, v => S.Music = v);
        AddChoice(music, "Tepki tarzı", new[] {"Sakin", "Dengeli", "Güçlü"}, () => S.MusicStyle, v => S.MusicStyle = v);
        AddSlider(music, "Tepki gücü", 0, 100, () => S.MusicPower, v => S.MusicPower = v);
        AddSlider(music, "Ses hassasiyeti", 25, 200, () => S.MusicSensitivity, v => S.MusicSensitivity = v);
        meter = new MusicMeter(host.Eye) { Width = FieldWidth, Height = Px(66), Margin = Pad(0, 14, 0, 6) };
        music.Controls.Add(meter);
        AddCheck(music, "Spotify'da çalanı göz bebeğine yaz", () => S.SpotifyPanel, v => S.SpotifyPanel = v);
        AddCheck(music, "Şarkının süresini halkayla göster", () => S.SongProgress, v => S.SongProgress = v);
        AddCheck(music, "Tarayıcı ve diğer oynatıcıları da göster", () => S.OtherPlayers, v => S.OtherPlayers = v);
        AddSlider(music, "Yazı boyutu", 80, 120, () => S.SpotifySize, v => S.SpotifySize = v);
        musicStatus = AddNote(music, "", 60);

        FlowLayoutPanel power = AddPage("Çalışma");
        AddChoice(power, "Güç kullanımı", new[] {"Düşük (20 kare/sn)", "Dengeli (30 kare/sn)", "Akıcı (60 kare/sn)"}, () => S.Power, v => { S.Power = v; host.ApplyPowerLevel(); });
        AddNote(power, "Hareket ve müzik yokken kare hızı düşer.\nPilde bir kademe düşük çalışır.\nMasaüstü görünmüyorsa çizim durur.", 72);
        AddCheck(power, "Windows açılınca arka planda başlasın", () => Startup.Enabled, host.SetStartup);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(64), Padding = Pad(20, 12, 0, 0), WrapContents = false };
        Button apply = AddButton(actions, "Ekrana uygula", 150, host.ApplyToDesktop);
        apply.BackColor = apply.FlatAppearance.BorderColor = Palette.Accent;
        apply.ForeColor = Color.White;
        Button remove = AddButton(actions, "Duvar kâğıdını kaldır", 170, () => { host.SetWallpaper(false); ReadFromSettings(); });
        AddButton(actions, "Sonraki evre", 120, host.Eye.Click);
        AddButton(actions, "Tam ekran", 110, host.ShowFullscreen);
        refreshers.Add(() => remove.Enabled = host.WallpaperOn);

        status = new Label { Dock = DockStyle.Bottom, Height = Px(30), Padding = Pad(20, 6, 0, 0), ForeColor = Palette.Muted, AutoEllipsis = true };
        Preview = new EyeView(host.Eye) { Dock = DockStyle.Fill };
        Preview.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) host.Eye.Click(); };

        Controls.Add(Preview);
        Controls.Add(status);
        Controls.Add(actions);
        Controls.Add(side);
        tabs[0].Checked = true;
        ReadFromSettings();
        ResumeLayout(true);
    }

    static float ReadScaling() { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96; }
    static int Px(int size) { return (int)Math.Round(size * Scaling); }
    static Padding Pad(int left, int top, int right, int bottom) { return new Padding(Px(left), Px(top), Px(right), Px(bottom)); }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        Native.UseDarkTitle(Handle);
    }

    static string[] StageOptions() {
        var options = new string[Stages.Length + 1];
        options[0] = "Tıkladıkça değişsin";
        for (int i = 0; i < Stages.Length; i++) options[i + 1] = (i + 1) + ". " + Stages[i];
        return options;
    }

    public void ReadFromSettings() {
        refreshing = true;
        foreach (Action refresh in refreshers) refresh();
        refreshing = false;
    }

    public void ShowPage(int index) { tabs[index].Checked = true; }

    public void ShowStatus() {
        int stage = host.Eye.Stage;
        status.Text = (stage + 1) + ". " + Stages[stage] + "   " + Math.Round(host.MeasuredFps) + " kare/sn" + (host.OnBattery ? "   pilde" : "") + "   " + Preview.GpuName;
        if (!musicStatus.Visible) return;
        MediaTrack track = host.Spotify.Track;
        musicStatus.Text = S.SpotifyPanel && track != null ? track.Title + "\n" + track.Artist : S.Music ? host.Audio.Status + "\n" + host.Audio.DeviceName : "";
    }

    public void ShowLevels() { if (meter.Visible) meter.Invalidate(); }

    FlowLayoutPanel AddPage(string name) {
        var page = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = Pad(20, 4, 0, 16), Visible = false };
        var tab = new RadioButton { Text = name, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, Width = Px(72), Height = Px(32), TextAlign = ContentAlignment.MiddleCenter, Margin = Pad(0, 0, 4, 0), Cursor = Cursors.Hand, ForeColor = Palette.Muted };
        tab.FlatAppearance.BorderSize = 0;
        tab.FlatAppearance.CheckedBackColor = Palette.Field;
        tab.FlatAppearance.MouseOverBackColor = Palette.Field;
        tab.CheckedChanged += (s, e) => { page.Visible = tab.Checked; tab.ForeColor = tab.Checked ? Palette.Text : Palette.Muted; };
        page.HandleCreated += (s, e) => Native.UseDarkScrollbars(page.Handle);
        tabs.Add(tab);
        tabRow.Controls.Add(tab);
        pages.Controls.Add(page);
        return page;
    }

    static Button AddButton(Control parent, string text, int width, Action action) {
        var button = new Button { Text = text, Width = Px(width), Height = Px(38), FlatStyle = FlatStyle.Flat, BackColor = Palette.Field, Cursor = Cursors.Hand, Margin = Pad(0, 0, 8, 0) };
        button.FlatAppearance.BorderColor = Palette.Line;
        button.Click += (s, e) => action();
        parent.Controls.Add(button);
        return button;
    }

    static Label AddNote(Control page, string text, int height) {
        var note = new Label { Text = text, Width = FieldWidth, Height = Px(height), ForeColor = Palette.Muted, Margin = Pad(-3, 12, 0, 4), UseMnemonic = false };
        page.Controls.Add(note);
        return note;
    }

    void AddChoice(Control page, string name, string[] options, Func<int> get, Action<int> set) {
        page.Controls.Add(new Label { Text = name, Width = FieldWidth, Height = Px(20), Margin = Pad(-3, 12, 0, 2) });
        var box = new ChoiceBox { Width = FieldWidth, Margin = Padding.Empty, AccessibleName = name };
        box.Items.AddRange(options);
        box.SelectedIndexChanged += (s, e) => { if (!refreshing) { set(box.SelectedIndex); S.Save(); } };
        // Sayfa kaydırılırken tekerlek seçimi değiştirmesin.
        box.MouseWheel += (s, e) => { if (!box.DroppedDown) ((HandledMouseEventArgs)e).Handled = true; };
        page.Controls.Add(box);
        refreshers.Add(() => box.SelectedIndex = get());
    }

    void AddSlider(Control page, string name, int minimum, int maximum, Func<int> get, Action<int> set, string unit = "%{0}") {
        var label = new Label { Width = FieldWidth, Height = Px(20), Margin = Pad(-3, 12, 0, 0) };
        var slider = new Slider(minimum, maximum, get()) { Width = FieldWidth, Height = Px(24), Margin = Padding.Empty, AccessibleName = name };
        Action caption = () => label.Text = name + "  " + string.Format(unit, slider.Value);
        slider.ValueChanged += (s, e) => { caption(); if (!refreshing) set(slider.Value); };
        slider.Committed += (s, e) => S.Save();
        page.Controls.Add(label);
        page.Controls.Add(slider);
        refreshers.Add(() => { slider.Value = get(); caption(); });
    }

    void AddCheck(Control page, string name, Func<bool> get, Action<bool> set) {
        var box = new TickBox { Text = name, Width = FieldWidth, Height = Px(26), Margin = Pad(0, 8, 0, 0), Cursor = Cursors.Hand };
        box.CheckedChanged += (s, e) => { if (!refreshing) { set(box.Checked); S.Save(); } };
        page.Controls.Add(box);
        refreshers.Add(() => box.Checked = get());
    }
}
}
