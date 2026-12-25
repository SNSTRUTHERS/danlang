using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

// Windows (Windows.cs) with SDL 3, by ppy's bindings, which bring its library for Windows, Linux and macOS.  Nothing here is
// touched, so none of that is loaded, before WindowSystem opens one.  All of it runs on the process's first thread (MainThread)
//
// What's drawn is shown larger on a screen with small pixels, by a whole number (so each letter's pixels stay square and alike):
// the screen's own scale, rounded, or less where the window wouldn't fit it; or $DANLANG_WINDOW_SCALE.  A window's size and its
// events are in the pixels drawn, not the screen's
public sealed unsafe class SdlWindow : ITriedWindow
{
    private static readonly Dictionary<SDL_WindowID, SdlWindow> All = new();
    private static bool _ready;

    private readonly SDL_Window* _window;
    private readonly SDL_WindowID _id;
    private readonly LinkedList<WindowEvent> _events = new();
    private readonly List<IntPtr> _fed = new();
    private SDL_Surface* _frame;            // the last shown
    private int _scale = 1;
    public (int Width, int Height) Size { get; private set; }

    public static IWindow Open(int width, int height, string title) {
        Ready();
        return new SdlWindow(width, height, title);
    }

    private static WindowException Failed() => new(SDL_GetError() is string why && why.Length > 0 ? why : "SDL can't");
    private static void Need(bool done) { if (!done) throw Failed(); }

    private static void Ready() {
        if (_ready) return;
        // (Ctrl-C stays danlang's; the last window closed doesn't end anything)
        SDL_SetHint(SDL_HINT_NO_SIGNAL_HANDLERS, "1"u8);
        SDL_SetHint(SDL_HINT_QUIT_ON_LAST_WINDOW_CLOSE, "0"u8);
        // (what setenv sets isn't in a C library's environment, but on Windows)
        if (Environment.GetEnvironmentVariable("SDL_VIDEO_DRIVER") is string driver && driver.Length > 0) SDL_SetHint(SDL_HINT_VIDEO_DRIVER, driver);
        SDL_SetMainReady();
        Need(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO));
        _ready = true;
        MainThread.Idle = Take;
        MainThread.AtEnd = () => {
            foreach (var w in All.Values.ToList()) w.Close();
            SDL_Quit();
        };
    }

    private SdlWindow(int width, int height, string title) {
        // (hidden till it has its size, and something in it)
        _window = SDL_CreateWindow(title, width, height, SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
        if (_window == null) throw Failed();
        _id = SDL_GetWindowID(_window);
        All[_id] = this;
        try {
            _scale = ScaleFor(width, height);
            Resize(width, height);
            SDL_SetWindowPosition(_window, (int)SDL_WINDOWPOS_CENTERED, (int)SDL_WINDOWPOS_CENTERED);
            Sized();
            Draw();
            Need(SDL_ShowWindow(_window));
            Draw();
            SDL_StartTextInput(_window);
            Take();
            Sized();
            _events.Clear();        // (what opening it made happen)
        }
        catch {
            Close();
            throw;
        }
    }

    // ---- Its size

    private int ScaleFor(int width, int height) {
        if (int.TryParse(Environment.GetEnvironmentVariable("DANLANG_WINDOW_SCALE"), out var asked) && asked is >= 1 and <= 16) return asked;
        var scale = Math.Max(1, (int)Math.Round(SDL_GetWindowDisplayScale(_window), MidpointRounding.AwayFromZero));
        SDL_Rect room;
        var density = Density;
        if (SDL_GetDisplayUsableBounds(SDL_GetDisplayForWindow(_window), &room))
            while (scale > 1 && (width * (float)scale > room.w * density || height * (float)scale > room.h * density)) scale--;
        return scale;
    }
    // Pixels in one of the system's units for a window's size and the mouse: 1, but on a Mac and Wayland
    private float Density => SDL_GetWindowPixelDensity(_window) is var d && d > 0 ? d : 1;
    private void Resize(int width, int height) {
        SDL_SetWindowSize(_window, (int)Math.Ceiling(width * (float)_scale / Density), (int)Math.Ceiling(height * (float)_scale / Density));
        SDL_SyncWindow(_window);
    }
    // Its size as it is now, and whether that's another
    private bool Sized() {
        int w, h;
        if (!SDL_GetWindowSizeInPixels(_window, &w, &h)) return false;
        var size = (Math.Max(1, w / _scale), Math.Max(1, h / _scale));
        if (size == Size) return false;
        Size = size;
        return true;
    }

    // ---- What it shows

    public void Show(byte[] rgb, int width, int height) {
        // (no more of it than there's window for)
        int w = Math.Min(width, Size.Width), h = Math.Min(height, Size.Height);
        if (_frame == null || _frame->w != w || _frame->h != h) {
            if (_frame != null) SDL_DestroySurface(_frame);
            _frame = SDL_CreateSurface(w, h, SDL_PixelFormat.SDL_PIXELFORMAT_RGB24);
            if (_frame == null) throw Failed();
        }
        for (var y = 0; y < h; y++) Marshal.Copy(rgb, 3 * width * y, _frame->pixels + y * _frame->pitch, 3 * w);
        Draw();
    }
    private void Draw() {
        var there = SDL_GetWindowSurface(_window);
        if (there == null) throw Failed();
        Need(SDL_ClearSurface(there, 0, 0, 0, 1));
        if (_frame != null) {
            var to = new SDL_Rect { x = 0, y = 0, w = _frame->w * _scale, h = _frame->h * _scale };
            Need(SDL_BlitSurfaceScaled(_frame, null, there, &to, SDL_ScaleMode.SDL_SCALEMODE_NEAREST));
        }
        Need(SDL_UpdateWindowSurface(_window));
    }
    // What's in it, a pixel of the screen's each
    public Surface? Frame {
        get {
            if (_frame == null) return null;
            var there = SDL_GetWindowSurface(_window);
            if (there == null) throw Failed();
            var copy = SDL_ConvertSurface(there, SDL_PixelFormat.SDL_PIXELFORMAT_RGB24);
            if (copy == null) throw Failed();
            var s = new Surface(copy->w, copy->h);
            for (var y = 0; y < s.Height; y++) Marshal.Copy(copy->pixels + y * copy->pitch, s.Pixels, 3 * s.Width * y, 3 * s.Width);
            SDL_DestroySurface(copy);
            return s;
        }
    }

    // ---- What happens in it

    public WindowEvent? Next(int milliseconds) {
        var end = Environment.TickCount64 + milliseconds;
        while (true) {
            Take();
            if (_events.First is { } first) {
                _events.RemoveFirst();
                return first.Value;
            }
            var left = end - Environment.TickCount64;
            if (left <= 0) return null;
            SDL_Event e;
            if (SDL_WaitEventTimeout(&e, (int)left)) Give(e);
        }
    }

    // All that's happened, each window given its own
    private static void Take() {
        SDL_Event e;
        while (SDL_PollEvent(&e)) Give(e);
    }
    private static void Give(in SDL_Event e) {
        if (e.Type == SDL_EventType.SDL_EVENT_QUIT) {       // (the system's: a Mac's Quit, the session's end)
            foreach (var w in All.Values) w.Add(new WindowEvent(WindowEventKind.Close));
            return;
        }
        var id = e.Type switch {
            SDL_EventType.SDL_EVENT_KEY_DOWN => e.key.windowID,
            SDL_EventType.SDL_EVENT_TEXT_INPUT => e.text.windowID,
            SDL_EventType.SDL_EVENT_MOUSE_MOTION => e.motion.windowID,
            SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP => e.button.windowID,
            SDL_EventType.SDL_EVENT_MOUSE_WHEEL => e.wheel.windowID,
            >= SDL_EventType.SDL_EVENT_WINDOW_FIRST and <= SDL_EventType.SDL_EVENT_WINDOW_LAST => e.window.windowID,
            _ => default
        };
        if (All.TryGetValue(id, out var it)) it.Happened(e);
    }
    private void Happened(in SDL_Event e) {
        switch (e.Type) {
            case SDL_EventType.SDL_EVENT_KEY_DOWN:
                if (KeyOf(e.key.key, e.key.mod) is string key) Add(new WindowEvent(WindowEventKind.Key, Text: key));
                break;
            case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                var text = new string((e.text.GetText() ?? "").Where(c => c >= ' ' && c != '\x7f').ToArray());
                if (text.Length > 0) Add(new WindowEvent(WindowEventKind.Text, Text: Builtins.FromHost(text)));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                Add(At(WindowEventKind.Mouse, e.motion.x, e.motion.y));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                var button = e.button.button switch { 1 => 1, 2 => 2, 3 => 4, _ => 0 };
                if (button != 0) Add(At(e.Type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN ? WindowEventKind.Press : WindowEventKind.Release, e.button.x, e.button.y, button));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:       // (a touchpad's parts of a turn: SDL adds them up)
                if (e.wheel.integer_y != 0) Add(At(WindowEventKind.Wheel, e.wheel.mouse_x, e.wheel.mouse_y, e.wheel.integer_y));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED:
                _scale = ScaleFor(Size.Width, Size.Height);
                Changed();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
                Changed();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
                Again();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                Add(new WindowEvent(WindowEventKind.Close));
                break;
        }
    }
    private void Changed() {
        if (Sized()) Add(new WindowEvent(WindowEventKind.Size, Size.Width, Size.Height));
        Again();
    }
    // (the last frame, till the program shows another; if it can't be, that one's Show will say)
    private void Again() { try { Draw(); } catch (WindowException) { } }
    private WindowEvent At(WindowEventKind kind, float x, float y, int n = 0) {
        var by = Density / _scale;
        return new WindowEvent(kind, Math.Clamp((int)(x * by), 0, Size.Width - 1), Math.Clamp((int)(y * by), 0, Size.Height - 1), n);
    }
    // (of the mouse's moves, and of sizes, one after another, only the last matters)
    private void Add(WindowEvent e) {
        if (e.Kind is WindowEventKind.Mouse or WindowEventKind.Size && _events.Last?.Value.Kind == e.Kind) _events.RemoveLast();
        _events.AddLast(e);
    }

    // ---- Keys, by danlang's names (SystemBuiltins.cs has the terminal's)

    private static readonly (SDL_Keycode Key, string Name)[] Keys = {
        (SDL_Keycode.SDLK_RETURN, "\r"), (SDL_Keycode.SDLK_KP_ENTER, "\r"), (SDL_Keycode.SDLK_TAB, "\t"), (SDL_Keycode.SDLK_ESCAPE, "\x1b"),
        (SDL_Keycode.SDLK_BACKSPACE, "\b"), (SDL_Keycode.SDLK_LEFT_TAB, "backtab"),
        (SDL_Keycode.SDLK_UP, "up"), (SDL_Keycode.SDLK_DOWN, "down"), (SDL_Keycode.SDLK_LEFT, "left"), (SDL_Keycode.SDLK_RIGHT, "right"),
        (SDL_Keycode.SDLK_HOME, "home"), (SDL_Keycode.SDLK_END, "end"), (SDL_Keycode.SDLK_INSERT, "ins"), (SDL_Keycode.SDLK_DELETE, "del"),
        (SDL_Keycode.SDLK_PAGEUP, "pgup"), (SDL_Keycode.SDLK_PAGEDOWN, "pgdn"),
        (SDL_Keycode.SDLK_F1, "f1"), (SDL_Keycode.SDLK_F2, "f2"), (SDL_Keycode.SDLK_F3, "f3"), (SDL_Keycode.SDLK_F4, "f4"),
        (SDL_Keycode.SDLK_F5, "f5"), (SDL_Keycode.SDLK_F6, "f6"), (SDL_Keycode.SDLK_F7, "f7"), (SDL_Keycode.SDLK_F8, "f8"),
        (SDL_Keycode.SDLK_F9, "f9"), (SDL_Keycode.SDLK_F10, "f10"), (SDL_Keycode.SDLK_F11, "f11"), (SDL_Keycode.SDLK_F12, "f12"),
    };
    // null: it isn't one, or it types something, which comes as text
    private static string? KeyOf(SDL_Keycode key, SDL_Keymod mod) {
        bool ctrl = (mod & SDL_Keymod.SDL_KMOD_CTRL) != 0, alt = (mod & SDL_Keymod.SDL_KMOD_ALT) != 0;
        if (key == SDL_Keycode.SDLK_TAB && (mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0) return "backtab";
        foreach (var k in Keys)
            if (k.Key == key) return alt && k.Name[0] == 'f' ? null : k.Name;       // (Alt-F4 is the system's)
        // (Ctrl and Alt together are how some keyboards type @ and the like)
        var c = (uint)key;
        return ctrl && !alt && (c is >= 'a' and <= 'z' || c is '[' or '\\' or ']') ? ((char)(c & 31)).ToString() : null;
    }

    // ---- For tests: an event put in SDL's own queue, as the system would have, or the window made another size

    public void Feed(WindowEvent e) {
        if (e.Kind == WindowEventKind.Size) {
            Resize(e.X, e.Y);
            return;
        }
        var by = _scale / Density;
        float x = (e.X + 0.5f) * by, y = (e.Y + 0.5f) * by;
        SDL_Event it = default;
        switch (e.Kind) {
            case WindowEventKind.Key:
                it.type = (uint)SDL_EventType.SDL_EVENT_KEY_DOWN;
                it.key.windowID = _id;
                it.key.down = true;
                var known = Keys.FirstOrDefault(k => k.Name == e.Text);
                if (known.Name != null) it.key.key = known.Key;
                else if (e.Text.Length == 1 && e.Text[0] is > '\0' and < ' ') {
                    it.key.key = (SDL_Keycode)(e.Text[0] + (e.Text[0] > 26 ? 64 : 96));
                    it.key.mod = SDL_Keymod.SDL_KMOD_LCTRL;
                }
                else throw new WindowException($"there's no key '{e.Text}'");
                break;
            case WindowEventKind.Text:
                it.type = (uint)SDL_EventType.SDL_EVENT_TEXT_INPUT;
                it.text.windowID = _id;
                var text = Marshal.StringToCoTaskMemUTF8(Builtins.ToHost(e.Text));
                _fed.Add(text);
                it.text.text = (byte*)text;
                break;
            case WindowEventKind.Mouse:
                it.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_MOTION;
                (it.motion.windowID, it.motion.x, it.motion.y) = (_id, x, y);
                break;
            case WindowEventKind.Press:
            case WindowEventKind.Release:
                it.type = (uint)(e.Kind == WindowEventKind.Press ? SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN : SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP);
                (it.button.windowID, it.button.x, it.button.y) = (_id, x, y);
                it.button.button = (byte)(e.N == 4 ? 3 : e.N);
                break;
            case WindowEventKind.Wheel:
                it.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL;
                (it.wheel.windowID, it.wheel.mouse_x, it.wheel.mouse_y) = (_id, x, y);
                (it.wheel.y, it.wheel.integer_y) = (e.N, e.N);
                break;
            case WindowEventKind.Close:
                it.type = (uint)SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED;
                it.window.windowID = _id;
                break;
        }
        Need(SDL_PushEvent(&it));
    }

    public void Close() {
        if (!All.Remove(_id)) return;
        Take();                                     // (nothing that points at _fed left in SDL's queue)
        if (_frame != null) SDL_DestroySurface(_frame);
        _frame = null;
        SDL_DestroyWindow(_window);
        foreach (var p in _fed) Marshal.FreeCoTaskMem(p);
        _fed.Clear();
        if (All.Count == 0) SDL_PumpEvents();       // (it goes from the screen now, though the program goes on)
    }
}
