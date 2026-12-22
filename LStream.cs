using System.Net.Sockets;
using System.Text;
using System.Numerics;

// A stream: a file opened with 'open', or the console's stdin, stdout and stderr.  Text is bytes, a character each;
// a line ends at LF (a CR before it is dropped).  The console's streams go through Console.In and Console.Out, so a
// program's reads and the REPL's share one buffer
public class LStream
{
    public LStream(Stream s) => _stm = s;
    private LStream(int console) => _console = console;

    // A connection, or a listener for them (NetBuiltins.cs); wait: the milliseconds a read of a connection waits
    public LStream(Socket s, bool listener, int wait) {
        if (listener) _listener = s;
        else {
            s.NoDelay = true;
            s.SendTimeout = wait;
            _stm = new NetworkStream(s, true);
            _connection = s;
            _wait = wait;
        }
    }
    private readonly Socket? _connection, _listener;
    private readonly int _wait;
    public Socket? Listener => _closed ? null : _listener;
    public Socket? Socket => _closed ? null : _connection ?? _listener;

    // A connection's next bytes waited for, up to its time; Ctrl-C and a closed scope's limits end it
    private void Await() {
        if (_connection == null) return;
        var until = Environment.TickCount64 + _wait;
        while (!_connection.Poll(50000, SelectMode.SelectRead)) {
            if (LVal.Interrupted) {
                LVal.Poll();
                throw new IOException("interrupted");
            }
            if (Environment.TickCount64 >= until) throw new TimeoutException();
        }
    }

    public static readonly LStream StdIn = new LStream(1);
    public static readonly LStream StdOut = new LStream(2);
    public static readonly LStream StdErr = new LStream(3);

    private Stream? _stm;
    private int _console;   // 1 stdin, 2 stdout, 3 stderr (Console's, as they are when used): 0 a file
    private TextReader? _in => _console == 1 ? CookedIn() : null;
    private static TextReader CookedIn() {
        ConsoleMode.Cooked();           // (a read of the console's input: its lines edited again, if key made it raw)
        return Console.In;
    }
    private TextWriter? _out => _console == 2 ? Console.Out : _console == 3 ? Console.Error : null;
    private bool _closed;

    public bool IsInput => !_closed && (_in != null || (_stm?.CanRead ?? false));
    public bool IsOutput => !_closed && (_out != null || (_stm?.CanWrite ?? false));
    public bool IsBidirectional => IsInput && IsOutput;
    public bool IsSeekable => !_closed && (_stm?.CanSeek ?? false);
    public LVal Length => IsSeekable ? LVal.Number(new BigInteger(_stm!.Length)) : LVal.Err("Cannot get the length of a non-seekable stream");
    public LVal Position => IsSeekable ? LVal.Number(new BigInteger(_stm!.Position)) : LVal.Err("Cannot get the position of a non-seekable stream");

    public LVal Close() {
        if (_stm == null && _listener == null) return LVal.Err("Cannot close the console's streams");
        if (!_closed) {
            _stm?.Close();
            _listener?.Close();
            _closed = true;
        }
        return LVal.NIL();
    }

    public LVal SetPosition(LVal byteOffset) {
        if (IsSeekable)
        {
            if (!byteOffset.IsNum) return LVal.Err("Invalid parameter 'byteOffset': is not a number");
            if (byteOffset.NumVal!.CompareTo(Num.Zero) < 0) return LVal.Err("Cannot seek before beginning of stream");
            if (byteOffset.NumVal!.CompareTo(Length.NumVal) > 0) return LVal.Err("Cannot seek past end of stream");
            var offset = (long)byteOffset.NumVal!.ToInt().num;
            _stm!.Position = offset;
            return LVal.Number(new BigInteger(offset));
        }
        return LVal.Err("Cannot seek on a non-seekable stream");
    }

    // Up to n bytes into b at at: how many, or NIL at the end (when n isn't 0)
    public LVal ReadInto(byte[] b, int at, int n) {
        if (!IsInput) return LVal.Err("Cannot read from this stream");
        int got = 0;
        while (got < n) {
            int k;
            if (_in != null) {
                var c = _in.Read();
                if (c < 0) break;
                b[at + got] = (byte)c;
                k = 1;
            }
            else {
                Await();
                k = _stm!.Read(b, at + got, n - got);
            }
            if (k <= 0) break;
            got += k;
        }
        return got == 0 && n > 0 ? LVal.NIL() : LVal.Number(got);
    }

    // A byte (0-255), or NIL at the end
    public LVal ReadByte() {
        if (!IsInput) return LVal.Err("Cannot read from this stream");
        Await();
        var b = _in != null ? _in.Read() : _stm!.ReadByte();
        return b < 0 ? LVal.NIL() : LVal.Number(b);
    }

    // A line, without its end, or NIL at the end
    public LVal ReadLine() {
        if (!IsInput) return LVal.Err("Cannot read from this stream");
        if (_in != null) {
            var s = _in.ReadLine();
            return s == null ? LVal.NIL() : LVal.Str(s);
        }

        var bytes = new List<byte>();
        int b;
        while (true) {
            Await();
            b = _stm!.ReadByte();
            if (b < 0 || b == '\n') break;
            bytes.Add((byte)b);
        }
        if (b < 0 && bytes.Count == 0) return LVal.NIL();
        if (bytes.Count > 0 && bytes[^1] == '\r') bytes.RemoveAt(bytes.Count - 1);
        return LVal.Str(Encoding.Latin1.GetString(bytes.ToArray()));
    }

    // The rest of the stream, as a string ("" at the end)
    public LVal ReadAll() {
        if (!IsInput) return LVal.Err("Cannot read from this stream");
        if (_in != null) return LVal.Str(_in.ReadToEnd());
        var ms = new MemoryStream();
        if (_connection == null) _stm!.CopyTo(ms);
        else {
            var part = new byte[8192];
            while (true) {
                Await();
                var k = _stm!.Read(part, 0, part.Length);
                if (k <= 0) break;
                ms.Write(part, 0, k);
            }
        }
        return LVal.Str(Encoding.Latin1.GetString(ms.ToArray()));
    }

    public LVal Write(string s) {
        if (!IsOutput) return LVal.Err("Cannot write this stream");
        if (_out != null) {
            _out.Write(s);
            _out.Flush();
        }
        else {
            var bytes = Encoding.Latin1.GetBytes(s);
            _stm!.Write(bytes, 0, bytes.Length);
            _stm.Flush();
        }
        return LVal.NIL();
    }

    // Bytes as they are: a string's characters, each one byte (0-255)
    // n bytes of b from at, written
    public LVal WriteBytes(byte[] b, int at, int n) {
        if (!IsOutput) return LVal.Err("Cannot write this stream");
        if (_out != null) {
            _out.Write(System.Text.Encoding.Latin1.GetString(b, at, n));
            _out.Flush();
        }
        else {
            _stm!.Write(b, at, n);
            _stm.Flush();
        }
        return LVal.NIL();
    }

    public LVal WriteBytes(string s) {
        if (!IsOutput) return LVal.Err("Cannot write this stream");
        if (_out != null) {
            _out.Write(s);
            _out.Flush();
        }
        else {
            var bytes = s.Select(c => (byte)c).ToArray();
            _stm!.Write(bytes, 0, bytes.Length);
            _stm.Flush();
        }
        return LVal.NIL();
    }
}
