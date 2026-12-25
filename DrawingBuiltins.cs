using System.Numerics;

// Drawing: surfaces (Drawing.cs), pictures (Pictures.cs) and windows (Windows.cs), as danlang has them (reference.md, section 4)

// A value of the host's, which danlang only holds and hands back: the same as itself alone.  Kind is its type-of
public abstract class LThing
{
    public abstract string Kind { get; }
}

// A window that's open, or has been
public sealed class LWindow : LThing
{
    public IWindow? Open;
    public override string Kind => "window";
    public override string ToString() => "<window>";
    public LWindow(IWindow w) => Open = w;
}

public partial class Builtins
{
    // A place on a surface, or a size: a number, the whole one at it or before it
    private const int Far = 1000000;
    private static int Place(LVal v) {
        if (!IsReal(v)) throw new LArgException($"A place is a number, not {v.ToStr()}");
        BigInteger n;
        if (!v.IsPlainInt(out n)) {
            var r = Rat.ToRat(v.NumVal!);
            n = BigInteger.DivRem(r.num, r.den, out var over);
            if (over.Sign < 0) n--;
        }
        if (n < -Far || n > Far) throw new LArgException($"{n} is too far to draw at", "range");
        return (int)n;
    }
    private static int Least(LVal v, int least, string what) {
        var n = Place(v);
        if (n < least) throw new LArgException($"{what} is at least {least}", "range");
        return n;
    }

    // A colour: {red green blue}, 0-255 each; "#rrggbb"; or a number, one of a terminal's 256
    private static Rgb ColourArg(LVal v) {
        static bool Byte(LVal x, out byte b) {
            var right = x.IsPlainInt(out var n) && n >= 0 && n <= 255;
            b = right ? (byte)(int)n : (byte)0;
            return right;
        }
        if (Byte(v, out var one)) return Rgb.OfNumber(one);
        if (v.IsQExpr && v.Count == 3 && Byte(v[0], out var r) && Byte(v[1], out var g) && Byte(v[2], out var b)) return new Rgb(r, g, b);
        if (v.IsStr && v.StrVal.Length == 7 && v.StrVal[0] == '#' && v.StrVal.Skip(1).All(Uri.IsHexDigit)) {
            var n = Convert.ToInt32(v.StrVal[1..], 16);
            return new Rgb((byte)(n >> 16), (byte)(n >> 8), (byte)n);
        }
        throw new LArgException($"A colour is {{red green blue}}, \"#rrggbb\" or a number from 0 to 255, not {v.ToStr()}");
    }
    private static LVal Numbers(params int[] ns) {
        var l = LVal.Qexpr();
        foreach (var n in ns) l.Add(LVal.Number(n));
        return l;
    }
    private static LVal Colour(Rgb c) => Numbers(c.R, c.G, c.B);
    private static byte[] BytesArg(LVal v, string fn) =>
        v.IsBuffer ? v.BufferValue! : v.IsStr && v.StrVal.All(c => c < 256) ? System.Text.Encoding.Latin1.GetBytes(v.StrVal)
            : throw new LArgException($"'{fn}' expects a file's bytes, a string or a buffer");

    // (a class of its own, so that it isn't made as danlang starts)
    private static class Styles
    {
        public static readonly Dictionary<string, Surface.Style> All = new() {
            ["bold"] = Surface.Style.Bold, ["dim"] = Surface.Style.Dim, ["italic"] = Surface.Style.Italic, ["underline"] = Surface.Style.Underline,
            ["blink"] = Surface.Style.Blink, ["reverse"] = Surface.Style.Reverse, ["hidden"] = Surface.Style.Hidden, ["strike"] = Surface.Style.Strike,
        };
    }
    private static Surface.Style StyleArg(LVal v) {
        if (!v.IsQExpr && !v.IsNIL) throw new LArgException($"A text's attributes are a list of atoms, not {v.ToStr()}");
        var style = Surface.Style.None;
        foreach (var x in (IEnumerable<LVal>?)v.Cells ?? Array.Empty<LVal>())
            style |= x.IsAtom && Styles.All.TryGetValue(x.SymVal, out var s) ? s : throw new LArgException($"Text has no attribute {x.ToStr()}");
        return style;
    }

    // An event as danlang has it, {:kind ...}, and back
    private static LVal EventOf(WindowEvent e) {
        var kind = LVal.Qexpr().Add(LVal.Atom(e.Kind.ToString().ToLowerInvariant()));
        switch (e.Kind) {
            case WindowEventKind.Key: return kind.Add(e.Text.Length == 1 ? LVal.Char(e.Text[0]) : LVal.Atom(e.Text));
            case WindowEventKind.Text: return kind.Add(LVal.Str(e.Text));
            case WindowEventKind.Close: return kind;
            default:
                kind.Add(LVal.Number(e.X)).Add(LVal.Number(e.Y));
                return e.Kind is WindowEventKind.Mouse or WindowEventKind.Size ? kind : kind.Add(LVal.Number(e.N));
        }
    }
    private static WindowEvent EventArg(LVal v) {
        var bad = new LArgException($"{v.ToStr()} isn't a window's event");
        if (!v.IsQExpr || v.Count == 0 || !v[0].IsAtom || !Enum.TryParse<WindowEventKind>(v[0].SymVal, true, out var kind)) throw bad;
        var n = v.Count - 1;
        switch (kind) {
            case WindowEventKind.Key: return n == 1 && (v[1].IsChar || v[1].IsAtom) ? new WindowEvent(kind, Text: v[1].Text) : throw bad;
            case WindowEventKind.Text: return n == 1 && v[1].IsStr ? new WindowEvent(kind, Text: v[1].StrVal) : throw bad;
            case WindowEventKind.Close: return n == 0 ? new WindowEvent(kind) : throw bad;
        }
        if (n != (kind is WindowEventKind.Mouse or WindowEventKind.Size ? 2 : 3)) throw bad;
        var e = new WindowEvent(kind, Place(v[1]), Place(v[2]), n == 3 ? Place(v[3]) : 0);
        return kind == WindowEventKind.Size && !Surface.Fits(e.X, e.Y) ? throw bad : e;
    }

    private static void AddDrawingBuiltins(LEnv e) {
        // One whose first argument is a surface, or a window that's open
        void OnSurface(string name, Func<Surface, LVal[], LVal> op) =>
            AddBuiltin(e, name, (e, a) => SysOp(e, a, name, x => x[0].ThingValue is Surface s ? op(s, x) : throw new LArgException($"'{name}' expects a surface first")));
        void Drawn(string name, Action<Surface, LVal[]> op) => OnSurface(name, (s, x) => { op(s, x); return LVal.NIL(); });
        void OnWindow(string name, Func<IWindow, LVal[], LVal> op) =>
            AddBuiltin(e, name, (e, a) => SysOp(e, a, name, x => x[0].ThingValue is not LWindow w ? throw new LArgException($"'{name}' expects a window first")
                : w.Open == null ? LVal.Err("The window is closed", "badf") : InWindow(() => op(w.Open, x))));
        static LVal InWindow(Func<LVal> f) {
            try { return f(); }
            catch (WindowException bad) { return LVal.Err($"The window: {FromHost(bad.Message)}", "io"); }
        }

        AddBuiltin(e, "surface", (e, a) => SysOp(e, a, "surface", x => {
            int w = Place(x[0]), h = Place(x[1]);
            if (!x[0].IsPlainInt(out _) || !x[1].IsPlainInt(out _) || !Surface.Fits(w, h)) return LVal.Err($"There can't be a surface of {x[0].ToStr()} by {x[1].ToStr()}", "range");
            var c = x.Length > 2 ? ColourArg(x[2]) : default;
            Limits.Bytes(w * (double)h * 3);
            var s = new Surface(w, h);
            if (c != default) s.Clear(c);
            return LVal.Thing(s);
        }));
        OnSurface("surface-size", (s, x) => Numbers(s.Width, s.Height));
        OnSurface("surface-pixel", (s, x) => s.At(Place(x[1]), Place(x[2])) is Rgb c ? Colour(c) : LVal.NIL());
        OnSurface("surface-bytes", (s, x) => LVal.Buffer((byte[])s.Pixels.Clone()));
        OnSurface("surface-pen", (s, x) => {
            var was = Colour(s.Pen);
            if (x.Length > 1) s.Pen = ColourArg(x[1]);
            return was;
        });
        OnSurface("surface-clip", (s, x) => {
            var c = s.Clip;
            if (x.Length > 1) {
                if (x.Length < 5) throw new LArgException("'surface-clip' expects a place and a size: x y width height");
                s.SetClip(Place(x[1]), Place(x[2]), Least(x[3], 0, "A width"), Least(x[4], 0, "A height"));
            }
            return Numbers(c.X, c.Y, c.W, c.H);
        });
        Drawn("surface-clear", (s, x) => s.Clear(x.Length > 1 ? ColourArg(x[1]) : default));
        Drawn("surface-plot", (s, x) => s.Plot(Place(x[1]), Place(x[2])));
        Drawn("surface-line", (s, x) => s.Line(Place(x[1]), Place(x[2]), Place(x[3]), Place(x[4])));
        Drawn("surface-box", (s, x) => s.Box(Place(x[1]), Place(x[2]), Place(x[3]), Place(x[4])));
        Drawn("surface-bar", (s, x) => s.Bar(Place(x[1]), Place(x[2]), Place(x[3]), Place(x[4])));
        Drawn("surface-circle", (s, x) => s.Circle(Place(x[1]), Place(x[2]), Least(x[3], 0, "A radius"), false));
        Drawn("surface-disc", (s, x) => s.Circle(Place(x[1]), Place(x[2]), Least(x[3], 0, "A radius"), true));
        Drawn("surface-text", (s, x) => s.Text(Place(x[1]), Place(x[2]), x[3].ToDisplay(), x.Length > 4 ? Math.Min(Least(x[4], 1, "A scale"), 4096) : 1));
        // (surface-cells s x y w h text attributes ink paper)
        Drawn("surface-cells", (s, x) => {
            int w = Least(x[3], 1, "A cell's width"), h = Least(x[4], 1, "A cell's height");
            var text = x[5].ToDisplay();
            if (text.Length > Far) text = text[..Far];
            // (what's left of the clip's right edge is all that can be seen, and w times its length isn't a number too large)
            int from = Place(x[1]), most = (int)Math.Max(0, (Math.Max(0L, s.Width - (long)from) + w - 1) / w);
            s.Cells(from, Place(x[2]), w, h, text.Length > most ? text[..most] : text, StyleArg(x[6]), ColourArg(x[7]), ColourArg(x[8]));
        });
        // (surface-edge s x y w h sides [two])
        Drawn("surface-edge", (s, x) => s.Edge(Place(x[1]), Place(x[2]), Least(x[3], 1, "A cell's width"), Least(x[4], 1, "A cell's height"), Place(x[5]), x.Length > 6 && !x[6].IsNIL));
        // (surface-draw s other x y [w h])
        Drawn("surface-draw", (s, x) => {
            if (x[1].ThingValue is not Surface o) throw new LArgException("'surface-draw' expects a surface to draw");
            if (x.Length == 5) throw new LArgException("'surface-draw' expects a height with a width");
            s.Draw(o, Place(x[2]), Place(x[3]), x.Length > 4 ? Least(x[4], 0, "A width") : o.Width, x.Length > 4 ? Least(x[5], 0, "A height") : o.Height);
        });

        AddBuiltin(e, "picture", (e, a) => SysOp(e, a, "picture", x => {
            try { return LVal.Thing(Pictures.Read(BytesArg(x[0], "picture"), x.Length > 1 ? ColourArg(x[1]) : default)); }
            catch (Pictures.BadPicture bad) { return LVal.Err(bad.Message, "inval"); }
        }));
        OnSurface("surface-png", (s, x) => LVal.Buffer(Pictures.Png(s)));

        AddBuiltin(e, "window", (e, a) => SysOp(e, a, "window", x => {
            int w = Place(x[0]), h = Place(x[1]);
            if (!Surface.Fits(w, h)) return LVal.Err($"There can't be a window of {w} by {h}", "range");
            try { return LVal.Thing(new LWindow(WindowSystem.Open(w, h, ToHost(x[2].ToDisplay())))); }
            catch (WindowException bad) { return LVal.Err($"danlang can't open a window here: {FromHost(bad.Message)}", "nosys"); }
        }));
        OnWindow("window-size", (w, x) => { var (width, height) = MainThread.Do(() => w.Size); return Numbers(width, height); });
        OnWindow("window-show", (w, x) => {
            if (x[1].ThingValue is not Surface s) throw new LArgException("'window-show' expects a surface to show");
            MainThread.Do(() => { w.Show(s.Pixels, s.Width, s.Height); return 0; });
            return LVal.NIL();
        });
        // (waited for a little at a time, so that Ctrl-C is seen)
        OnWindow("window-event", (w, x) => {
            long left = 0;
            if (x.Length > 1) {
                if (!IsReal(x[1]) || x[1].NumVal!.CompareTo(Num.Zero) < 0) throw new LArgException("'window-event' expects a number of seconds");
                var r = Rat.ToRat(x[1].NumVal!);
                left = (long)BigInteger.Min(r.num * 1000 / r.den, long.MaxValue / 4);
            }
            var end = _clock.ElapsedMilliseconds + left;
            while (true) {
                var wait = (int)Math.Clamp(end - _clock.ElapsedMilliseconds, 0, 50);
                if (MainThread.Do(() => w.Next(wait)) is WindowEvent got) return EventOf(got);
                LVal.Poll();
                if (LVal.CheckInterrupt() is LVal stop) return stop;
                if (_clock.ElapsedMilliseconds >= end) return LVal.NIL();
            }
        });
        AddBuiltin(e, "window-close", (e, a) => SysOp(e, a, "window-close", x => {
            if (x[0].ThingValue is not LWindow w) throw new LArgException("'window-close' expects a window");
            if (w.Open is IWindow it) MainThread.Do(() => { it.Close(); return 0; });
            w.Open = null;
            return LVal.NIL();
        }));
        // (for tests: something happens in it, as if its reader had done it; and what it's showing)
        static ITriedWindow Tried(IWindow w, string name) => w as ITriedWindow ?? throw new LArgException($"'{name}' isn't for this kind of window");
        OnWindow("window-feed", (w, x) => {
            var it = Tried(w, "window-feed");
            var e = EventArg(x[1]);
            MainThread.Do(() => { it.Feed(e); return 0; });
            return LVal.NIL();
        });
        OnWindow("window-frame", (w, x) => {
            var it = Tried(w, "window-frame");
            return MainThread.Do(() => it.Frame?.Copy()) is Surface s ? LVal.Thing(s) : LVal.NIL();
        });
    }
}
