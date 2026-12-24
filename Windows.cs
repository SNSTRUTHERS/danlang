using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

// Windows: what danlang needs of one, and nothing of who gives it.  A backend is an IWindow, and a line in WindowSystem.Backends
// that opens one; whatever library it's made with is loaded by that line, so not before a program opens a window.

// What happens in a window.  A key that types something is Text, not Key: Key's are those that don't (danlang's names for them,
// "up", "f1" ...) and the control characters (Enter "\r", Tab "\t", Esc, Backspace "\b", Ctrl-A "\x01" ...)
public enum WindowEventKind { Key, Text, Mouse, Press, Release, Wheel, Size, Close }
//   Key, Text: Text (the text as danlang has it: its UTF-8's bytes, a character each).  Mouse: X Y, a pixel.  Press, Release: X Y
//   and N the button (1 left, 2 middle, 4 right).  Wheel: X Y and N, the turns (more than 0: away from its reader).  Size: X Y
public readonly record struct WindowEvent(WindowEventKind Kind, int X = 0, int Y = 0, int N = 0, string Text = "");

// Why a window can't be opened, or shown in
public sealed class WindowException : Exception { public WindowException(string message) : base(message) {} }

// All of it's called on the process's main thread (MainThread), one call at a time; what can't be done is a WindowException
public interface IWindow
{
    (int Width, int Height) Size { get; }               // of what's drawn on, in pixels, as Mouse has them
    void Show(byte[] rgb, int width, int height);       // a frame, 3 bytes a pixel, its top left the window's (its own to keep only till this returns)
    WindowEvent? Next(int milliseconds);                // the oldest event not yet given, waited for so long at most; null: none
    void Close();
}

// One that tests can use too: an event as if it had happened, and what's in the window (null: nothing shown yet)
public interface ITriedWindow : IWindow
{
    void Feed(WindowEvent e);
    Surface? Frame { get; }
}

public static class WindowSystem
{
    // Each backend by its name, which $DANLANG_WINDOW can have; without that, sdl.  "none" is never it
    private static readonly Dictionary<string, Func<int, int, string, IWindow>> Backends = new() {
        ["sdl"] = SdlOpen,
        ["none"] = (w, h, title) => new NoWindow(w, h),
    };
    private const string Usual = "sdl";

    // (apart, and not made part of another, so that SDL's bindings are only looked for when it's called)
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IWindow SdlOpen(int width, int height, string title) => SdlWindow.Open(width, height, title);

    public static IWindow Open(int width, int height, string title) {
        var name = Environment.GetEnvironmentVariable("DANLANG_WINDOW");
        if (string.IsNullOrEmpty(name)) name = Usual;
        if (!Backends.TryGetValue(name, out var open)) throw new WindowException($"there's no '{name}' ($DANLANG_WINDOW)");
        try { return MainThread.Do(() => open(width, height, title)); }
        // (the library isn't there, or isn't for this system)
        catch (Exception x) when (x is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or FileNotFoundException or FileLoadException or TypeInitializationException) {
            throw new WindowException($"the library '{name}' can't be loaded");
        }
    }
}

// A window that isn't there, for tests: its events are those fed to it, and the last frame shown can be had
public sealed class NoWindow : ITriedWindow
{
    private readonly Queue<WindowEvent> _events = new();
    public (int Width, int Height) Size { get; private set; }
    public Surface? Frame { get; private set; }

    public NoWindow(int width, int height) => Size = (width, height);
    public void Feed(WindowEvent e) => _events.Enqueue(e);
    public void Show(byte[] rgb, int width, int height) {
        if (Frame == null || Frame.Width != width || Frame.Height != height) Frame = new Surface(width, height);
        rgb.CopyTo(Frame.Pixels, 0);
    }
    public WindowEvent? Next(int milliseconds) {
        if (!_events.TryDequeue(out var e)) {
            Thread.Sleep(milliseconds);
            return null;
        }
        if (e.Kind == WindowEventKind.Size) Size = (e.X, e.Y);
        return e;
    }
    public void Close() {}
}

// The process's first thread, which some systems (macOS) want for a window, and all that happens in it.  danlang's program runs on
// another, with a larger stack (Program.cs), and meanwhile this one does what that asks it to
public static class MainThread
{
    private static BlockingCollection<Action>? _work;

    // Done there again and again while there's nothing else to do (a window is still the system's to move and redraw while the
    // program is at something), and once at the end, whatever that was; null: nothing, and it only waits
    public static Action? Idle, AtEnd;

    // danlang's thread run, till it ends
    public static void Serve(ThreadStart run, int stack) {
        var work = _work = new BlockingCollection<Action>();
        var t = new Thread(() => {
            try { run(); }
            finally { work.CompleteAdding(); }
        }, stack);
        t.Start();
        while (!work.IsCompleted) {
            if (work.TryTake(out var f, Idle == null ? Timeout.Infinite : 20)) f();
            else Idle?.Invoke();
        }
        AtEnd?.Invoke();
        t.Join();
    }

    // f's value, done there; an exception, if it's one
    public static T Do<T>(Func<T> f) {
        T value = default!;
        ExceptionDispatchInfo? failed = null;
        using var done = new ManualResetEventSlim();
        _work!.Add(() => {
            try { value = f(); }
            catch (Exception x) { failed = ExceptionDispatchInfo.Capture(x); }
            done.Set();
        });
        done.Wait();
        failed?.Throw();
        return value;
    }
}
