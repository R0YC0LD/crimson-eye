using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace CrimsonEye {
// Göz bebeğine yazılacak iki metni (parça ve sanatçı ya da saat ve tarih) 512x512 dokuya çizer.
static class MediaArtwork {
    public const int Size = 512;
    public static readonly CultureInfo Turkish = new CultureInfo("tr-TR");

    public static byte[] Pixels(MediaTrack track) {
        using (Bitmap bitmap = Compose(track)) {
            var data = bitmap.LockBits(new Rectangle(0, 0, Size, Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                var pixels = new byte[Size * Size * 4];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                return pixels;
            } finally { bitmap.UnlockBits(data); }
        }
    }

    // "i" harfinin büyüğü dile bağlı; Türkçeye özgü bir harf geçiyorsa Türkçe kuralı kullanılır.
    public static string Display(string value) {
        string text = value ?? "";
        try { text = text.Normalize(NormalizationForm.FormC); } catch (ArgumentException) { }
        return text.ToUpper(text.IndexOfAny("ğĞşŞıİ".ToCharArray()) >= 0 ? Turkish : CultureInfo.InvariantCulture);
    }

    // Daire içinde verilen yükseklikteki kullanılabilir genişlik.
    static float Chord(float y, float height) {
        float radius = Size * .455f, far = Math.Max(Math.Abs(y - Size / 2f), Math.Abs(y + height - Size / 2f));
        return far >= radius ? 0 : 2 * (float)Math.Sqrt(radius * radius - far * far);
    }

    // Sözcükleri en çok "lines" satıra böler; sığmıyorsa null.
    static List<string> Wrap(Graphics g, Font font, string text, float width, int lines) {
        var result = new List<string>();
        string line = "";
        foreach (string word in text.Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries)) {
            string longer = line.Length == 0 ? word : line + " " + word;
            if (Width(g, font, longer) <= width) { line = longer; continue; }
            if (line.Length == 0 || Width(g, font, word) > width) return null;
            result.Add(line);
            line = word;
        }
        result.Add(line);
        return result.Count <= lines ? result : null;
    }

    static float Width(Graphics g, Font font, string text) { return g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width; }

    static string Shorten(Graphics g, Font font, string text, float width) {
        if (Width(g, font, text) <= width) return text;
        int[] starts = StringInfo.ParseCombiningCharacters(text);
        for (int i = starts.Length - 1; i > 0; i--) {
            string cut = text.Substring(0, starts[i]).TrimEnd() + "...";
            if (Width(g, font, cut) <= width) return cut;
        }
        return "...";
    }

    static void Centered(Graphics g, Font font, string text, float top, int shade) {
        using (var ink = new SolidBrush(Color.FromArgb(shade, shade, shade)))
            g.DrawString(text, font, ink, new PointF((Size - Width(g, font, text)) / 2, top), StringFormat.GenericTypographic);
    }

    public static Bitmap Compose(MediaTrack track) {
        var bitmap = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap)) {
            g.Clear(Color.Black);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            string title = Display(track.Title), artist = Display(track.Artist);
            int size = title.Length <= 5 ? 118 : 74, smallest = 38;
            List<string> lines = null;
            for (; size >= smallest && lines == null; size -= 2)
                using (var font = new Font("Consolas", size, FontStyle.Bold, GraphicsUnit.Pixel)) {
                    int most = size > 58 ? 2 : 3;
                    float block = size * 1.08f * most;
                    lines = Wrap(g, font, title, Chord(Size * .46f - block / 2, block), most);
                }
            size = Math.Max(smallest, size + 2);
            float step = size * 1.08f;
            using (var font = new Font("Consolas", size, FontStyle.Bold, GraphicsUnit.Pixel)) {
                if (lines == null) lines = new List<string> { Shorten(g, font, title, Chord(Size * .46f - step / 2, step)) };
                float top = Size * .46f - step * lines.Count / 2;
                foreach (string line in lines) { Centered(g, font, line, top, 255); top += step; }
                if (artist.Length == 0) return bitmap;
                top += 10;
                int small = 40;
                for (; small > 28; small -= 2)
                    using (var trial = new Font("Consolas", small, FontStyle.Regular, GraphicsUnit.Pixel)) if (Width(g, trial, artist) <= Chord(top, small * 1.1f)) break;
                using (var light = new Font("Consolas", small, FontStyle.Regular, GraphicsUnit.Pixel)) Centered(g, light, Shorten(g, light, artist, Chord(top, small * 1.1f)), top, 175);
            }
        }
        return bitmap;
    }
}
}
