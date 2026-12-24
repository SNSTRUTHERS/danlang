using System.Buffers.Binary;
using System.IO.Compression;

// Pictures: files' bytes as surfaces, and a surface as a PNG's.  They come from anywhere: nothing in a header is believed before
// it's been checked, against the others and the bytes there are, and a picture's memory is asked for only then
public static class Pictures
{
    public sealed class BadPicture : Exception { public BadPicture(string why) : base(why) {} }

    private const long MostPixels = 1 << 25;                // (32 million: 96 MB of them)
    private static readonly byte[] PngStart = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    // A picture's pixels, what can be seen through on a colour; a BadPicture, if it's none that's known
    public static Surface Read(ReadOnlySpan<byte> b, Rgb on) {
        if (b.StartsWith(PngStart)) return ReadPng(b, on);
        if (b.Length >= 32 && b[0] == 'B' && b[1] == 'M' && b[2] == 'X') return ReadBmx(b);
        throw new BadPicture("it isn't a picture that can be shown");
    }
    private static Surface Make(long w, long h) =>
        w * h <= MostPixels && Surface.Fits(w, h) ? new Surface((int)w, (int)h) : throw new BadPicture("it's too big");

    // The Commander X16's BMX: "BMX", its version (1), bits a pixel, those as the VERA has them (0-3), width and height, how many
    // colours (0: 256), the first's entry, where the pixels are, how they're compressed (0: they aren't), the border's colour, 16
    // zeros; the colours, $GB $0R each; and the pixels, a row after another, whole bytes, the first in a byte's high bits.  A
    // pixel of 8 bits says its colour's entry, one of fewer the entry less the last multiple of 16.  Black, if it has none
    private static Surface ReadBmx(ReadOnlySpan<byte> b) {
        if (b[3] != 1) throw new BadPicture("it isn't a BMX picture of version 1");
        if (b[14] != 0) throw new BadPicture("it's compressed");
        int bits = b[4], w = b[6] | b[7] << 8, h = b[8] | b[9] << 8, count = b[10] == 0 ? 256 : b[10], start = b[11], from = b[12] | b[13] << 8;
        if (b[5] > 3 || bits != 1 << b[5] || w == 0 || h == 0 || w * bits % 8 != 0 || start + count > 256 || from < 32 + 2 * count)
            throw new BadPicture("its header is wrong");
        int row = w * bits / 8;
        if (from + (long)row * h > b.Length) throw new BadPicture("it's cut short");
        var s = Make(w, h);
        var colours = b.Slice(32, 2 * count);
        int first = bits == 8 ? start : start & 15, mask = (1 << bits) - 1;
        for (int y = 0, at = 0; y < h; y++) {
            var line = b.Slice(from + y * row, row);
            for (int x = 0; x < w; x++, at += 3) {
                int bit = x * bits, i = (line[bit >> 3] >> (8 - bits - (bit & 7)) & mask) - first;
                if (i < 0 || i >= count) continue;
                s.Pixels[at] = (byte)((colours[2 * i + 1] & 15) * 17);
                s.Pixels[at + 1] = (byte)((colours[2 * i] >> 4) * 17);
                s.Pixels[at + 2] = (byte)((colours[2 * i] & 15) * 17);
            }
        }
        return s;
    }

    private static readonly (int X, int Y, int Dx, int Dy)[] Whole = { (0, 0, 1, 1) };
    private static readonly (int X, int Y, int Dx, int Dy)[] Laced = {
        (0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2) };

    // PNG: every kind there is.  (Its chunks' sums aren't looked at)
    private static Surface ReadPng(ReadOnlySpan<byte> b, Rgb on) {
        ReadOnlySpan<byte> head = default, colours = default, clear = default;
        var data = new MemoryStream();
        for (int at = 8; ;) {
            if (at + 12 > b.Length) throw new BadPicture("it's cut short");
            long n = BinaryPrimitives.ReadUInt32BigEndian(b[at..]);
            if (at + 12 + n > b.Length) throw new BadPicture("it's cut short");
            var type = BinaryPrimitives.ReadUInt32BigEndian(b[(at + 4)..]);
            var d = b.Slice(at + 8, (int)n);
            if (type == 0x49484452 && head.IsEmpty) head = d;           // IHDR
            else if (type == 0x504C5445) colours = d;                   // PLTE
            else if (type == 0x74524E53) clear = d;                     // tRNS
            else if (type == 0x49444154) data.Write(d);                 // IDAT
            else if (type == 0x49454E44) break;                         // IEND
            at += 12 + (int)n;
        }
        if (head.Length != 13) throw new BadPicture("its header is wrong");
        long w = BinaryPrimitives.ReadUInt32BigEndian(head), h = BinaryPrimitives.ReadUInt32BigEndian(head[4..]);
        int bits = head[8], kind = head[9];
        int samples = kind switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        var right = kind switch { 0 => bits is 1 or 2 or 4 or 8 or 16, 3 => bits is 1 or 2 or 4 or 8, _ => bits is 8 or 16 };
        if (w == 0 || h == 0 || samples == 0 || !right || head[10] != 0 || head[11] != 0 || head[12] > 1 || (kind == 3 && colours.Length < 3))
            throw new BadPicture("its header is wrong");
        var s = Make(w, h);
        int top = bits == 16 ? 255 : (1 << bits) - 1, step = Math.Max(1, samples * bits / 8);
        // (a colour that can be seen through, for those that say it in tRNS: its samples)
        int[]? gone = kind == 0 && clear.Length >= 2 ? new[] { clear[0] << 8 | clear[1] }
            : kind == 2 && clear.Length >= 6 ? new[] { clear[0] << 8 | clear[1], clear[2] << 8 | clear[3], clear[4] << 8 | clear[5] } : null;
        data.Position = 0;
        using var z = new ZLibStream(data, CompressionMode.Decompress);
        Span<int> v = stackalloc int[4];
        foreach (var (x0, y0, dx, dy) in head[12] == 1 ? Laced : Whole) {
            int cols = (int)((w - x0 + dx - 1) / dx), rows = (int)((h - y0 + dy - 1) / dy);
            if (cols <= 0 || rows <= 0) continue;
            int size = (int)(((long)cols * samples * bits + 7) / 8);
            byte[] before = new byte[size], line = new byte[size];
            for (int r = 0; r < rows; r++) {
                var filter = Take(z, line);
                Unfilter(filter, line, before, step);
                for (int c = 0; c < cols; c++) {
                    for (int k = 0; k < samples; k++) {
                        int bit = (c * samples + k) * bits;
                        v[k] = bits == 16 ? line[bit >> 3] << 8 | line[(bit >> 3) + 1] : line[bit >> 3] >> (8 - bits - (bit & 7)) & top;
                    }
                    var seen = 255;
                    if (gone != null) {
                        var same = true;
                        for (int k = 0; k < samples; k++) same &= v[k] == gone[k];
                        if (same) seen = 0;
                    }
                    if (bits == 16) for (int k = 0; k < samples; k++) v[k] >>= 8;
                    int red, green, blue;
                    if (kind == 3) {
                        var i = v[0];
                        if (3 * i + 2 >= colours.Length) throw new BadPicture("it's damaged");
                        (red, green, blue) = (colours[3 * i], colours[3 * i + 1], colours[3 * i + 2]);
                        if (i < clear.Length) seen = clear[i];
                    }
                    else {
                        red = v[0] * 255 / top;
                        (green, blue) = kind is 2 or 6 ? (v[1], v[2]) : (red, red);
                        if (kind is 4 or 6) seen = v[samples - 1];
                    }
                    if (seen < 255) {
                        red = (red * seen + on.R * (255 - seen) + 127) / 255;
                        green = (green * seen + on.G * (255 - seen) + 127) / 255;
                        blue = (blue * seen + on.B * (255 - seen) + 127) / 255;
                    }
                    var at = ((y0 + r * dy) * s.Width + x0 + c * dx) * 3;
                    (s.Pixels[at], s.Pixels[at + 1], s.Pixels[at + 2]) = ((byte)red, (byte)green, (byte)blue);
                }
                (before, line) = (line, before);
            }
        }
        return s;
    }
    // A row's filter, and its bytes
    private static int Take(Stream z, byte[] line) {
        try {
            var filter = z.ReadByte();
            if (filter < 0 || z.ReadAtLeast(line, line.Length, false) < line.Length) throw new BadPicture("it's cut short");
            return filter;
        }
        catch (InvalidDataException) { throw new BadPicture("it's damaged"); }
    }
    private static void Unfilter(int filter, byte[] line, byte[] before, int step) {
        if (filter > 4) throw new BadPicture("it's damaged");
        for (int i = 0; i < line.Length && filter != 0; i++) {
            int a = i >= step ? line[i - step] : 0, b = before[i], c = i >= step ? before[i - step] : 0, p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            line[i] += (byte)(filter switch { 1 => a, 2 => b, 3 => (a + b) >> 1, _ => pa <= pb && pa <= pc ? a : pb <= pc ? b : c });
        }
    }

    // A surface as a PNG's bytes
    public static byte[] Png(Surface s) {
        var data = new MemoryStream();
        using (var z = new ZLibStream(data, CompressionLevel.Optimal, true))
            for (int y = 0; y < s.Height; y++) {
                z.WriteByte(0);
                z.Write(s.Pixels, y * s.Width * 3, s.Width * 3);
            }
        var b = new MemoryStream();
        b.Write(PngStart);
        var head = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(head, (uint)s.Width);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(4), (uint)s.Height);
        (head[8], head[9]) = (8, 2);
        Chunk(b, "IHDR", head);
        Chunk(b, "IDAT", data.ToArray());
        Chunk(b, "IEND", Array.Empty<byte>());
        return b.ToArray();
    }
    private static void Chunk(Stream to, string type, byte[] data) {
        var b = new byte[data.Length + 12];
        BinaryPrimitives.WriteUInt32BigEndian(b, (uint)data.Length);
        for (int i = 0; i < 4; i++) b[4 + i] = (byte)type[i];
        data.CopyTo(b, 8);
        uint sum = 0xFFFFFFFF;
        foreach (var x in b.AsSpan(4, data.Length + 4)) {
            sum ^= x;
            for (int k = 0; k < 8; k++) sum = (sum & 1) != 0 ? 0xEDB88320 ^ (sum >> 1) : sum >> 1;
        }
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(data.Length + 8), ~sum);
        to.Write(b);
    }
}
