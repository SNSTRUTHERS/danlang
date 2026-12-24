using System.Reflection;

// A drawing surface: pixels of 24 bits, and what's drawn on them, with a pen (a colour) and a clip (a rectangle: nothing's
// drawn outside it).  A place is a pixel's column and row, from the top left, 0 0; a line's ends and a rectangle's corners are
// part of it, as they are for the Hydra's video.hl.  DrawingBuiltins.cs has danlang's words for these
public sealed class Surface : LThing
{
    public const int MostSide = 32767, MostBytes = 1 << 30;
    public readonly int Width, Height;
    public readonly byte[] Pixels;              // red, green and blue, a row after another
    public Rgb Pen = new(255, 255, 255);
    private int _x0, _y0, _x1, _y1;             // the clip: from, and to (not in it)

    public override string Kind => "surface";
    public override string ToString() => $"<surface {Width} x {Height}>";

    public Surface(int width, int height) {
        Width = width;
        Height = height;
        Pixels = new byte[width * height * 3];
        Unclip();
    }
    // Whether there can be one so large
    public static bool Fits(long width, long height) => width is > 0 and <= MostSide && height is > 0 and <= MostSide && width * height * 3 <= MostBytes;

    public Surface Copy() {
        var s = new Surface(Width, Height);
        Pixels.CopyTo(s.Pixels, 0);
        return s;
    }

    public (int X, int Y, int W, int H) Clip => (_x0, _y0, _x1 - _x0, _y1 - _y0);
    public void SetClip(int x, int y, int w, int h) {
        _x0 = Math.Clamp(x, 0, Width);
        _y0 = Math.Clamp(y, 0, Height);
        _x1 = Math.Clamp(x + w, _x0, Width);
        _y1 = Math.Clamp(y + h, _y0, Height);
    }
    public void Unclip() => (_x0, _y0, _x1, _y1) = (0, 0, Width, Height);

    public Rgb? At(int x, int y) {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return null;
        var i = (y * Width + x) * 3;
        return new Rgb(Pixels[i], Pixels[i + 1], Pixels[i + 2]);
    }

    public void Plot(int x, int y, Rgb c) {
        if (x < _x0 || y < _y0 || x >= _x1 || y >= _y1) return;
        var i = (y * Width + x) * 3;
        Pixels[i] = c.R;
        Pixels[i + 1] = c.G;
        Pixels[i + 2] = c.B;
    }
    public void Plot(int x, int y) => Plot(x, y, Pen);

    // w by h pixels from x y, filled
    public void Fill(int x, int y, int w, int h, Rgb c) {
        int x0 = Math.Max(x, _x0), x1 = Math.Min(x + w, _x1), y0 = Math.Max(y, _y0), y1 = Math.Min(y + h, _y1);
        if (x0 >= x1) return;
        for (int row = y0; row < y1; row++) {
            var line = Pixels.AsSpan((row * Width + x0) * 3, (x1 - x0) * 3);
            if (c.R == c.G && c.G == c.B) line.Fill(c.R);
            else for (int i = 0; i < line.Length; i += 3) (line[i], line[i + 1], line[i + 2]) = (c.R, c.G, c.B);
        }
    }
    public void Clear(Rgb c) => Fill(_x0, _y0, _x1 - _x0, _y1 - _y0, c);

    public void Bar(int x0, int y0, int x1, int y1) =>
        Fill(Math.Min(x0, x1), Math.Min(y0, y1), Math.Abs(x1 - x0) + 1, Math.Abs(y1 - y0) + 1, Pen);
    public void Box(int x0, int y0, int x1, int y1) {
        Bar(x0, y0, x1, y0);
        Bar(x0, y1, x1, y1);
        Bar(x0, y0, x0, y1);
        Bar(x1, y0, x1, y1);
    }
    public void Line(int x0, int y0, int x1, int y1) {
        int dx = Math.Abs(x1 - x0), dy = Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, over = dx - dy;
        while (true) {
            Plot(x0, y0);
            if (x0 == x1 && y0 == y1) return;
            var twice = 2 * over;
            if (twice > -dy) { over -= dy; x0 += sx; }
            if (twice < dx) { over += dx; y0 += sy; }
        }
    }
    // Round x y, r pixels from it: its edge, or all of it
    public void Circle(int x, int y, int r, bool filled) {
        int a = 0, b = r, d = 1 - r;
        while (a <= b) {
            foreach (var (p, q) in new[] { (a, b), (b, a) }) {
                if (filled) {
                    Bar(x - p, y - q, x + p, y - q);
                    Bar(x - p, y + q, x + p, y + q);
                }
                else {
                    Plot(x - p, y - q); Plot(x + p, y - q);
                    Plot(x - p, y + q); Plot(x + p, y + q);
                }
            }
            if (d < 0) d += 2 * a + 3;
            else { d += 2 * (a - b) + 5; b--; }
            a++;
        }
    }

    // ---- Text

    // Text in the pen's colour alone, each letter 8 pixels by 8, each of those scale by scale
    public void Text(int x, int y, string s, int scale) {
        foreach (var c in s) {
            if (x >= _x1) return;
            if (x + 8 * scale > _x0)
                for (int row = 0; row < 8; row++)
                    for (int col = 0; col < 8; col++)
                        if (Font.Has(c, col, row)) Fill(x + col * scale, y + row * scale, scale, scale, Pen);
            x += 8 * scale;
        }
    }

    [Flags]
    public enum Style { None = 0, Bold = 1, Dim = 2, Italic = 4, Underline = 8, Blink = 16, Reverse = 32, Hidden = 64, Strike = 128 }

    // Text in cells w by h, each letter its cell's size, on its paper.  Hidden is the paper alone (what blinks is that half the
    // time, by whoever draws it: here it's as it is when it's seen)
    public void Cells(int x, int y, int w, int h, string s, Style style, Rgb ink, Rgb paper) {
        if (style.HasFlag(Style.Reverse)) (ink, paper) = (paper, ink);
        Fill(x, y, w * s.Length, h, paper);
        if (style.HasFlag(Style.Hidden)) return;
        if (style.HasFlag(Style.Dim)) ink = new Rgb((byte)((ink.R + paper.R) / 2), (byte)((ink.G + paper.G) / 2), (byte)((ink.B + paper.B) / 2));
        bool bold = style.HasFlag(Style.Bold), italic = style.HasFlag(Style.Italic);
        int one = Math.Max(1, w / 8), thick = Thick(h);
        for (int n = 0; n < s.Length; n++) {
            int left = x + n * w;
            if (left >= _x1) break;
            if (left + w <= _x0 || s[n] == ' ') continue;
            for (int py = Math.Max(0, _y0 - y); py < h && y + py < _y1; py++) {
                int row = py * 8 / h, by = !italic ? 0 : row < 2 ? one : row > 5 ? -one : 0;
                for (int px = 0; px < w; px++)
                    if (On(s[n], px - by, row, w) || (bold && On(s[n], px - by - one, row, w))) Plot(left + px, y + py, ink);
            }
        }
        if (style.HasFlag(Style.Underline)) Fill(x, y + h - thick, w * s.Length, thick, ink);
        if (style.HasFlag(Style.Strike)) Fill(x, y + (h - thick) / 2, w * s.Length, thick, ink);
    }
    private static bool On(char c, int px, int row, int w) => px >= 0 && px < w && Font.Has(c, px * 8 / w, row);
    private static int Thick(int h) => Math.Max(1, h / 16);     // (a line's, in a cell h high)

    // A line, or two, from a cell's middle to each side it's for (1 up, 2 right, 4 down, 8 left), in the pen's colour: cells
    // with these next to each other are an edge with nothing between
    public void Edge(int x, int y, int w, int h, int sides, bool two) {
        int t = Thick(h), cx = (w - t) / 2, cy = (h - t) / 2;
        // whether px py is in an arm, by pixels wider than a line on each side
        bool In(int px, int py, int by) {
            bool across = py >= cy - by && py < cy + t + by, down = px >= cx - by && px < cx + t + by;
            return (across && (((sides & 2) != 0 && px >= cx - by) || ((sides & 8) != 0 && px < cx + t + by)))
                || (down && (((sides & 4) != 0 && py >= cy - by) || ((sides & 1) != 0 && py < cy + t + by)));
        }
        for (int py = Math.Max(0, _y0 - y); py < h && y + py < _y1; py++)
            for (int px = Math.Max(0, _x0 - x); px < w && x + px < _x1; px++)
                if (two ? In(px, py, t) && !In(px, py, 0) : In(px, py, 0)) Plot(x + px, y + py, Pen);
    }

    // Another surface drawn at x y, w by h (its own size, or its pixels nearest to those)
    public void Draw(Surface s, int x, int y, int w, int h) {
        if (s == this) s = Copy();
        int from = Math.Max(0, _x0 - x), to = Math.Min(w, _x1 - x);
        if (from >= to) return;
        for (int py = Math.Max(0, _y0 - y); py < h && y + py < _y1; py++) {
            int row = (int)((long)py * s.Height / h) * s.Width, at = ((y + py) * Width + x + from) * 3;
            if (w == s.Width) {
                Array.Copy(s.Pixels, (row + from) * 3, Pixels, at, (to - from) * 3);
                continue;
            }
            for (int px = from; px < to; px++, at += 3) {
                var i = (row + (int)((long)px * s.Width / w)) * 3;
                Pixels[at] = s.Pixels[i];
                Pixels[at + 1] = s.Pixels[i + 1];
                Pixels[at + 2] = s.Pixels[i + 2];
            }
        }
    }
}

// A colour
public readonly record struct Rgb(byte R, byte G, byte B)
{
    private static readonly byte[] First = {     // a terminal's first 16 (lib/looks.dl's looks.16)
        0, 0, 0, 205, 0, 0, 0, 205, 0, 205, 205, 0, 0, 0, 238, 205, 0, 205, 0, 205, 205, 229, 229, 229,
        127, 127, 127, 255, 0, 0, 0, 255, 0, 255, 255, 0, 92, 92, 255, 255, 0, 255, 0, 255, 255, 255, 255, 255 };

    // One of a terminal's 256: those 16, a cube of 6 x 6 x 6, and 24 greys
    public static Rgb OfNumber(int n) {
        if (n < 16) return new Rgb(First[n * 3], First[n * 3 + 1], First[n * 3 + 2]);
        if (n >= 232) return new Rgb((byte)(8 + 10 * (n - 232)), (byte)(8 + 10 * (n - 232)), (byte)(8 + 10 * (n - 232)));
        static byte Step(int i) => (byte)(i == 0 ? 0 : 55 + 40 * i);
        n -= 16;
        return new Rgb(Step(n / 36), Step(n / 6 % 6), Step(n % 6));
    }
}

// The letters, 8 pixels by 8 each, 8 bytes, the first pixel in a byte's high bit: lib/font.fnt, in the program itself.  They're
// the Hydra's console's: the Commander X16 ROM's ISO-8859-15 (PXLfont, which its LICENSE.md has as in the public domain), with
// the DEC line drawing of the Hydra's tools/decfont.js as 0-31.  danlang's letters are Latin-1, so the eight that ISO-8859-15 has
// others for are these
internal static class Font
{
    private static readonly (int Code, string Rows)[] Own = {
        (0xA4, "........ .##..##. ..####.. .##..##. ..####.. .##..##. ........ ........"),    // the currency sign
        (0xA6, "...##... ...##... ...##... ........ ...##... ...##... ...##... ........"),    // a broken bar
        (0xA8, ".##..##. ........ ........ ........ ........ ........ ........ ........"),    // two dots
        (0xB4, "....##.. ...##... ........ ........ ........ ........ ........ ........"),    // an acute accent
        (0xB8, "........ ........ ........ ........ ........ ....##.. ...##... ........"),    // a cedilla
        (0xBC, "##....#. .#...#.. .#..#... .#.#..#. ..#.#.#. .#..#### #.....#. ........"),    // a quarter
        (0xBD, "##....#. .#...#.. .#..#... .#.#.##. ..#....# .#....#. #....### ........"),    // a half
        (0xBE, "###...#. .##..#.. ..#.#... ###.#.#. ...#.#.# ..#.#### .#.....# ........"),    // three quarters
    };

    private static readonly byte[] Bits = Read();       // (made with those, so after them)
    public static bool Has(char c, int col, int row) => (Bits[(c < 256 ? c : '?') * 8 + row] & (0x80 >> col)) != 0;

    private static byte[] Read() {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("font.fnt")!;
        var bits = new byte[2048];
        s.ReadExactly(bits);
        foreach (var (code, rows) in Own) {
            var r = rows.Split(' ');
            for (int i = 0; i < 8; i++) bits[code * 8 + i] = (byte)r[i].Aggregate(0, (n, c) => n * 2 + (c == '#' ? 1 : 0));
        }
        return bits;
    }
}
