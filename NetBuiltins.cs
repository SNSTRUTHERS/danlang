using System.Net;
using System.Net.Sockets;

// The network, as streams: a connection is one, read and written as a file is.  A listener is on this machine alone
// (127.0.0.1): nothing here is ready to be another's to call
public partial class Builtins {
    private const int WaitSeconds = 10;     // (the longest a connection, or a read of one, waits)

    // A socket's failure as an error, or null: another's
    internal static LVal? NetErr(Exception ex, string? name) {
        var s = ex as SocketException ?? ex.InnerException as SocketException;
        if (s == null) return ex is TimeoutException ? SysErr("timedout", name) : null;
        return SysErr(s.SocketErrorCode switch {
            SocketError.ConnectionRefused => "refused",
            SocketError.TimedOut => "timedout",
            SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => "nohost",
            SocketError.AddressAlreadyInUse => "busy",
            _ => "io"
        }, name);
    }

    private static int PortOf(LVal v, int least) {
        var n = IntOf(v, "A port");
        if (n < least || n > 65535) throw new LArgException($"A port is a number from {least} to 65535");
        return (int)n;
    }

    // An argument that's a time, in milliseconds
    private static int WaitOf(LVal[] x, int i, int otherwise) {
        if (x.Length <= i) return otherwise;
        if (!x[i].IsNum || x[i].NumVal!.CompareTo(Num.Zero) < 0) throw new LArgException("A time to wait is a number of seconds");
        var r = Rat.ToRat(x[i].NumVal!);
        return (int)System.Numerics.BigInteger.Min(r.num * 1000 / r.den, 86400000);
    }

    // The sockets of these that have something to read (or a connection to accept), waited for up to ms; Ctrl-C and a
    // closed scope's limits end the wait
    private static List<Socket> Ready(List<Socket> all, int ms) {
        var until = Environment.TickCount64 + ms;
        while (true) {
            var left = Math.Max(0, until - Environment.TickCount64);
            var some = new List<Socket>(all);
            Socket.Select(some, null, null, (int)Math.Min(left, 50) * 1000);
            if (some.Count > 0 || left == 0 || LVal.Interrupted) return some;
        }
    }

    private static void AddNetBuiltins(LEnv e) {
        // (dial host port [seconds]): a connection to it, a stream
        AddBuiltin(e, "dial", (e, a) => {
            var name = a.Count > 0 && a[0].IsStr ? a[0].StrVal : null;
            return SysOp(e, a, "dial", x => {
                if (!x[0].IsStr) return LVal.Err("'dial' expects a host's name, a string");
                var port = PortOf(x[1], 1);
                var ms = WaitOf(x, 2, WaitSeconds * 1000);
                Exception? why = null;
                foreach (var ip in Dns.GetHostAddresses(ToHost(name!)).OrderBy(i => i.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)) {
                    var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    try {
                        using var stop = new CancellationTokenSource(ms);
                        s.ConnectAsync(new IPEndPoint(ip, port), stop.Token).AsTask().GetAwaiter().GetResult();
                        return LVal.Stream(new LStream(s, false, WaitSeconds * 1000));
                    }
                    catch (OperationCanceledException) { s.Dispose(); why ??= new TimeoutException(); }
                    catch (SocketException ex) { s.Dispose(); why ??= ex; }
                }
                throw why ?? new SocketException((int)SocketError.HostNotFound);
            });
        });
        // (announce port): a listener for this machine's connections, a stream to accept
        AddBuiltin(e, "announce", (e, a) => SysOp(e, a, "announce", x => {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
            try {
                s.Bind(new IPEndPoint(IPAddress.Loopback, PortOf(x[0], 1)));
                s.Listen(16);
            }
            catch { s.Dispose(); throw; }
            return LVal.Stream(new LStream(s, true, 0));
        }));
        // (accept listener [seconds]): the next connection to it, a stream; NIL: none in that time (waits as long as it takes)
        AddBuiltin(e, "accept", (e, a) => SysOp(e, a, "accept", x => {
            if (!x[0].IsStream || x[0].StreamValue!.Listener is not Socket s) return LVal.Err("'accept' expects a listener (announce)");
            if (Ready(new List<Socket> { s }, WaitOf(x, 1, int.MaxValue)).Count == 0) return LVal.NIL();
            return LVal.Stream(new LStream(s.Accept(), false, WaitSeconds * 1000));
        }));
        // (ready streams [seconds]): the connections and listeners of a list that have something to read (or have ended),
        // or to accept, once one has; NIL: none in that time (0)
        AddBuiltin(e, "ready", (e, a) => SysOp(e, a, "ready", x => {
            if (!x[0].IsQExpr || x[0].Cells!.Any(v => !v.IsStream || v.StreamValue!.Socket == null))
                return LVal.Err("'ready' expects a list of connections and listeners, open ones");
            var found = LVal.Qexpr();
            if (x[0].Count == 0) return found;
            var some = Ready(x[0].Cells!.Select(v => v.StreamValue!.Socket!).ToList(), WaitOf(x, 1, 0));
            foreach (var v in x[0].Cells!) if (some.Contains(v.StreamValue!.Socket!)) found.Add(v);
            return found;
        }));
    }
}
