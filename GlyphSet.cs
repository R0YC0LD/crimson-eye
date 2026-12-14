using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace CrimsonEye {
// Karakter dokusunu hücre boyutunda çizer ve 2x3 parlaklık örneğine şekilce en yakın karakteri
// bulan tabloyu hazırlar. Sıra ASCII sırasıdır: 0 boşluk, 94 "~".
static class GlyphSet {
    public const int Count = 95, Levels = 6, TableSide = 216;
    // Düz alanda üst üste dizilince dikey çizgi izlenimi veren karakterler geri planda tutulur.
    const string Streaky = "|!Il1:;i[]";
    static byte[] table;

    static Bitmap Draw(int width, int height) {
        var image = new Bitmap(width * Count, height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(image))
        using (var family = new FontFamily("Consolas"))
        using (var format = new StringFormat(StringFormat.GenericTypographic)) {
            g.Clear(Color.Black);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float em = Math.Min(height * 1.02f, width / .55f), baseline = height * .78f;
            float top = baseline - em * family.GetCellAscent(FontStyle.Bold) / family.GetEmHeight(FontStyle.Bold);
            for (int i = 1; i < Count; i++)
                using (var path = new GraphicsPath()) {
                    path.AddString(((char)(32 + i)).ToString(), family, (int)FontStyle.Bold, em, new PointF(i * width + (width - em * .55f) / 2, top), format);
                    g.SetClip(new Rectangle(i * width, 0, width, height));
                    g.FillPath(Brushes.White, path);
                }
        }
        return image;
    }

    public static byte[] Pixels(int width, int height) { using (Bitmap image = Draw(width, height)) return Read(image); }

    static byte[] Read(Bitmap image) {
        BitmapData bits = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try {
            var pixels = new byte[image.Width * image.Height * 4];
            Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
            return pixels;
        } finally { image.UnlockBits(bits); }
    }

    public static byte[] Table { get { return table ?? (table = BuildTable()); } }

    static byte[] BuildTable() {
        const int width = 20, height = 36;
        byte[] pixels = Pixels(width, height);
        var shape = new float[Count * 6];
        float peak = 0;
        for (int i = 0; i < Count; i++) {
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) shape[i * 6 + y / 12 * 2 + x / 10] += pixels[(y * width * Count + i * width + x) * 4] / 255f;
            for (int part = 0; part < 6; part++) peak = Math.Max(peak, shape[i * 6 + part]);
        }
        // En dolu bölge bile yarıyı zor geçer; üst değer biraz kırpılır ki parlak alanlar tek karaktere yığılmasın.
        for (int i = 0; i < shape.Length; i++) shape[i] = Math.Min(1, shape[i] / (peak * .86f));

        var pixelsOut = new byte[TableSide * TableSide * 4];
        var wanted = new float[6];
        for (int index = 0; index < TableSide * TableSide; index++) {
            for (int part = 5, rest = index; part >= 0; part--) { wanted[part] = rest % Levels / (Levels - 1f); rest /= Levels; }
            int first = 0, second = 0, third = 0;
            float d1 = float.MaxValue, d2 = d1, d3 = d1, cover = 0;
            for (int i = 0; i < Count; i++) {
                float distance = Streaky.IndexOf((char)(32 + i)) >= 0 ? .09f : 0;
                for (int part = 0; part < 6; part++) { float d = wanted[part] - shape[i * 6 + part]; distance += d * d; }
                if (distance < d1) { d3 = d2; third = second; d2 = d1; second = first; d1 = distance; first = i; }
                else if (distance < d2) { d3 = d2; third = second; d2 = distance; second = i; }
                else if (distance < d3) { d3 = distance; third = i; }
            }
            // Benzer üç aday saklanır; düz alanlarda aynı karakter yan yana dizilmez.
            if (index == 0 || d2 > d1 + .14f) second = first;
            if (index == 0 || d3 > d1 + .20f) third = first;
            for (int part = 0; part < 6; part++) cover += shape[first * 6 + part] / 6;
            pixelsOut[index * 4 + 2] = (byte)first;
            pixelsOut[index * 4 + 1] = (byte)second;
            pixelsOut[index * 4] = (byte)third;
            pixelsOut[index * 4 + 3] = (byte)(cover * 255);
        }
        return pixelsOut;
    }
}
}
