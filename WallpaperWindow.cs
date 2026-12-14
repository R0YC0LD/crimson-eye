using System;
using System.Drawing;
using System.Windows.Forms;

namespace CrimsonEye {
public class WallpaperWindow : Form {
    public readonly EyeView View;
    public readonly bool Fullscreen, Saver;
    public readonly Rectangle ScreenBounds;

    public WallpaperWindow(EyeState state, bool fullscreen, bool saver = false) {
        Fullscreen = fullscreen;
        Saver = TopMost = saver;
        Text = "Crimson Eye";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = fullscreen && !saver;
        StartPosition = FormStartPosition.Manual;
        ScreenBounds = Screen.PrimaryScreen.Bounds;
        Bounds = ScreenBounds;
        BackColor = Color.Black;
        KeyPreview = true;
        View = new EyeView(state) { Dock = DockStyle.Fill };
        Controls.Add(View);
        KeyDown += (s, e) => { if (Fullscreen && e.KeyCode == Keys.Escape) Close(); };
    }

    protected override CreateParams CreateParams {
        get {
            CreateParams p = base.CreateParams;
            if (!Fullscreen) p.ExStyle |= 0x08000000 | 0x80;
            return p;
        }
    }

    public bool Attached { get { return IsHandleCreated && Native.HasLiveParent(Handle); } }

    public bool AttachToDesktop(out string result) {
        if (!Native.AttachToDesktop(Handle, out result)) return false;
        Show();
        Native.FitToScreen(Handle, ScreenBounds);
        return true;
    }
}
}
