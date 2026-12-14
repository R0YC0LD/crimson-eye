using System;
using System.Drawing;
using System.Windows.Forms;

namespace CrimsonEye {
static class Palette {
    public static readonly Color Ground = Color.FromArgb(14, 13, 15), Panel = Color.FromArgb(23, 21, 24), Field = Color.FromArgb(36, 33, 37),
        Line = Color.FromArgb(58, 52, 58), Text = Color.FromArgb(231, 226, 226), Muted = Color.FromArgb(160, 152, 156), Accent = Color.FromArgb(196, 52, 72);
}

sealed class Slider : Control {
    readonly int minimum, maximum;
    int value;
    public event EventHandler ValueChanged, Committed;

    public Slider(int minimum, int maximum, int value) {
        this.minimum = minimum;
        this.maximum = maximum;
        this.value = value;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider;
        AccessibleDescription = value.ToString();
    }

    public int Value {
        get { return value; }
        set {
            int next = Math.Max(minimum, Math.Min(maximum, value));
            if (next == this.value) return;
            this.value = next;
            AccessibleDescription = next.ToString();
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    int Thumb { get { return Height / 2; } }

    void Drag(int x) { Value = minimum + (int)Math.Round((x - Thumb / 2.0) / Math.Max(1, Width - Thumb) * (maximum - minimum)); }
    void Commit() { if (Committed != null) Committed(this, EventArgs.Empty); }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) Drag(e.X); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Drag(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Commit(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override bool IsInputKey(Keys key) {
        return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        switch (e.KeyCode) {
            case Keys.Left: case Keys.Down: Value -= 1; break;
            case Keys.Right: case Keys.Up: Value += 1; break;
            case Keys.PageDown: Value -= 10; break;
            case Keys.PageUp: Value += 10; break;
            case Keys.Home: Value = minimum; break;
            case Keys.End: Value = maximum; break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e) { Commit(); base.OnKeyUp(e); }

    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        int middle = Height / 2, bar = Math.Max(3, Height / 7), x = (int)((value - minimum) / (float)(maximum - minimum) * (Width - Thumb));
        using (var track = new SolidBrush(Palette.Line)) g.FillRectangle(track, 0, middle - bar / 2, Width, bar);
        using (var filled = new SolidBrush(Palette.Accent)) g.FillRectangle(filled, 0, middle - bar / 2, x + Thumb / 2, bar);
        using (var knob = new SolidBrush(Palette.Text)) g.FillRectangle(knob, x + Thumb / 4, middle - Thumb / 2, Thumb / 2, Thumb);
        if (Focused) ControlPaint.DrawFocusRectangle(g, ClientRectangle, Palette.Text, BackColor);
    }
}

sealed class ChoiceBox : ComboBox {
    const int WM_PAINT = 0x0F;

    public ChoiceBox() {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        BackColor = Palette.Field;
        ForeColor = Palette.Text;
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    // Sistem açılır düğmeyi ve kenarlığı açık renkte çiziyor; üstleri paletle boyanır.
    protected override void WndProc(ref Message m) {
        base.WndProc(ref m);
        if (m.Msg != WM_PAINT) return;
        int button = SystemInformation.VerticalScrollBarWidth + 2, middle = Width - button / 2 - 2, arrow = Math.Max(3, Height / 7);
        using (Graphics g = Graphics.FromHwnd(Handle))
        using (var field = new SolidBrush(Palette.Field))
        using (var mark = new SolidBrush(Palette.Muted))
        using (var edge = new Pen(Focused ? Palette.Muted : Palette.Line)) {
            g.FillRectangle(field, Width - button - 2, 1, button + 1, Height - 2);
            g.FillPolygon(mark, new[] {new Point(middle - arrow, Height / 2 - arrow / 2), new Point(middle + arrow, Height / 2 - arrow / 2), new Point(middle, Height / 2 + arrow / 2 + 1)});
            g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        }
    }
}

sealed class TickBox : CheckBox {
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        int side = Height * 5 / 8, top = (Height - side) / 2;
        using (var fill = new SolidBrush(Checked ? Palette.Accent : Palette.Field)) g.FillRectangle(fill, 0, top, side, side);
        using (var edge = new Pen(Checked ? Palette.Accent : Palette.Muted)) g.DrawRectangle(edge, 0, top, side - 1, side - 1);
        if (Checked) {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var mark = new Pen(Palette.Text, Math.Max(1.5f, side / 9f)))
                g.DrawLines(mark, new[] {new PointF(side * .22f, top + side * .52f), new PointF(side * .42f, top + side * .72f), new PointF(side * .78f, top + side * .28f)});
        }
        var text = new Rectangle(side + side / 2, 0, Width - side - side / 2, Height);
        TextRenderer.DrawText(g, Text, Font, text, Enabled ? ForeColor : Palette.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, text, Palette.Text, BackColor);
    }
}

// Bas, orta ve tiz düzeyleri.
sealed class MusicMeter : Control {
    static readonly string[] Names = {"Bas", "Orta", "Tiz"};
    readonly EyeState eye;

    public MusicMeter(EyeState eye) {
        this.eye = eye;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
        float[] levels = {eye.AudioBass, eye.AudioMid, eye.AudioHigh};
        int row = Height / 3, label = Width / 5;
        using (var track = new SolidBrush(Palette.Line))
        using (var filled = new SolidBrush(Palette.Accent))
            for (int i = 0; i < 3; i++) {
                int y = i * row + row / 2 - 2;
                TextRenderer.DrawText(e.Graphics, Names[i], Font, new Rectangle(0, i * row, label, row), Palette.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                e.Graphics.FillRectangle(track, label, y, Width - label, 4);
                e.Graphics.FillRectangle(filled, label, y, (Width - label) * Math.Max(0, Math.Min(1, levels[i])), 4);
            }
    }
}
}
