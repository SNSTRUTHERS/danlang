using System.Diagnostics;

// Closed scopes: a global scope of its own for code that isn't the program's (a page's), with only the names it's given
// ((new-scope names [options])), and what a run in one may take: a time and a memory.
//
// Code in a closed scope reaches what its names give it, and nothing else:
//   * its globals are its own (def, fun and set! end there), and a name it wasn't given is unbound;
//   * a list from outside, which remembers the scope it was written in, doesn't run there: in a closed scope a list runs
//     in a scope of its own globals' or where it's run (LVal.ScopeFor), so code joined to such a list stays inside;
//   * the library is loaded in the scope itself, a copy of its own (:library), so what of it evals code (cond, unpack,
//     repeat ...) does it there;
//   * exit is an error there;
//   * Ctrl-C stops the run, whatever it catches with try, as a limit does.
// What passes between the two (the values of {name value} and of a call, either way, and what comes back) is data, or a
// function, and never code: a list or an expression with a symbol in it is refused, as the program's own code might run
// it in its scope without meaning to (a cond whose value it is, say).  A hash is a copy.  A function runs where it was
// made, whoever calls it: the program's in the program's scope, the scope's own in the scope, within its limits

// The time and the memory a run in a closed scope may take: a thread of its own looks at them, so what runs pays nothing
// for them; past one, the next call, loop step or part of a value (LVal.Poll) is the error, and every one after it till
// the run has ended (try can catch it, and go no further)
public static class Limits {
    private sealed class Run {
        public Run? Outer;
        public long Until = long.MaxValue;      // (Stopwatch's ticks)
        public string Time = "";
        public long Most = long.MaxValue;       // (bytes in use, by the collector's count)
        public string Memory = "";
        public long Room = long.MaxValue;       // (bytes: the most one built-in may make)
        public long Look;                       // (in use when it's next worth a collection, to count what's live)
    }

    private static readonly object _lock = new();
    private static Run? _run;
    private static Thread? _watch;
    private static readonly ManualResetEventSlim _wake = new(false);

    // What one built-in may make in such a run, asked before it starts (the limits stop a run between calls, not in one):
    // a number of so many bits (many of them a multiplication or a printing of minutes), or so many bytes
    private const long MostBits = 1 << 20;
    private static volatile bool _active;
    private static long _room = long.MaxValue;
    private static string _full = "";
    public static void Number(System.Numerics.BigInteger a, System.Numerics.BigInteger b) {
        if (_active) Bits((double)a.GetBitLength() + b.GetBitLength());
    }
    public static System.Numerics.BigInteger Times(System.Numerics.BigInteger a, System.Numerics.BigInteger b) {
        Number(a, b);
        return a * b;
    }
    public static void Bits(double bits) {
        if (_active && bits > MostBits) LVal.Stop($"Out of range: a number of more than {MostBits} bits", "range");
    }
    public static void Bytes(double n) {
        if (!_active || n <= _room) return;
        lock (_lock) Stop(_full, "nomem");          // (a limit past, as the watch's are)
        LVal.Stop(_full, "nomem");
    }

    // The limit that's past, if one is (or Ctrl-C's error, in a closed scope): its error's message and code
    public static volatile string? Over;
    public static string OverCode = "";

    // Ctrl-C in a closed scope: its error, and that again at each call till the last of the runs it came in has ended, as
    // firm as a limit (else code there could catch it with try, and never be stopped).  Outside one, nothing
    private static int _inside;                 // (the runs in closed scopes going on, one in another)
    public static LVal Interrupted(LVal err) {
        if (_inside > 0) lock (_lock) {
            if (Over == null) Stop(err.ErrVal!, "intr");
        }
        return err;
    }

    // f run in ms milliseconds and most bytes in use (0: no limit of its own), size more (as the error says it) than as
    // the scope was made; inside another run, in what that has left
    public static LVal In(int ms, long most, long size, string said, Func<LVal> f) {
        _inside++;
        try {
            return ms == 0 && most == 0 ? f() : Limited(ms, most, size, said, f);
        }
        finally {
            if (--_inside == 0) lock (_lock) {
                if (Over != null && OverCode == "intr") {
                    Over = null;
                    LVal.Interrupted = false;
                }
            }
        }
    }
    private static LVal Limited(int ms, long most, long size, string said, Func<LVal> f) {
        var run = new Run();
        lock (_lock) {
            run.Outer = _run;
            if (_run != null) (run.Until, run.Time, run.Most, run.Memory) = (_run.Until, _run.Time, _run.Most, _run.Memory);
            var until = Stopwatch.GetTimestamp() + ms * Stopwatch.Frequency / 1000;
            if (ms > 0 && until < run.Until) (run.Until, run.Time) = (until, $"Out of time: more than {ms} ms");
            if (most > 0 && most < run.Most) (run.Most, run.Memory) = (most, $"Out of memory: more than {said}");
            run.Look = run.Most;
            run.Room = most > 0 ? Math.Min(size, _room) : _room;
            Set(run);
            if (_watch == null) {
                _watch = new Thread(Watch) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
                _watch.Start();
            }
            _wake.Set();
        }
        try {
            return f();
        }
        finally {
            lock (_lock) {
                // (a limit the run it's in is past too stops that as well: else one that goes on running others in it,
                // each stopped in its place, never would be)
                Set(run.Outer);
                if (Over != null && OverCode != "intr") {
                    if (_run != null && Stopwatch.GetTimestamp() >= _run.Until) Stop(_run.Time, "time");
                    else if (_run == null || OverCode != "nomem" || _run.Most > run.Most) {
                        Over = null;
                        LVal.Interrupted = false;
                    }
                }
                if (_run == null) _wake.Reset();
            }
        }
    }

    private static void Set(Run? run) {
        _run = run;
        _active = run != null;
        _room = run?.Room ?? long.MaxValue;
        _full = run?.Memory ?? "";
    }

    private static void Watch() {
        while (true) {
            _wake.Wait();
            lock (_lock) {
                if (_run != null && Over == null) {
                    if (Stopwatch.GetTimestamp() >= _run.Until) Stop(_run.Time, "time");
                    else if (_run.Most != long.MaxValue && GC.GetTotalMemory(false) > _run.Look) {
                        GC.Collect();
                        var live = GC.GetTotalMemory(false);
                        if (live > _run.Most) Stop(_run.Memory, "nomem");
                        else _run.Look = live + Math.Max(_run.Most - live, 16 << 20);
                    }
                }
            }
            Thread.Sleep(2);
        }
    }

    private static void Stop(string message, string code) {
        OverCode = code;
        Over = message;
        LVal.Interrupted = true;
    }
}

public partial class Builtins {
    // (new-scope names [options]): a closed scope, a function: (scope code) runs a list's expressions in it in turn, as
    // load does a file's (the last's value), and (scope f x...) calls a function with values, both within its limits.
    // names: a name is given its value here; {name value}, the value (evaluated here).  options, a hash: :library (not NIL: the library is loaded there, a copy of its own), :ms (the milliseconds a
    // run may take), :mb or :kb (the megabytes, or the kilobytes, in use, above what there were as the scope was made; both: the smaller)
    private static LVal NewScope(LEnv e, LVal a) {
        var names = a[0];
        if (!names.IsQExpr) return LVal.Err("'new-scope' expects a list of names");
        var ms = 0;
        var size = 0L;                  // (:mb or :kb, in bytes, and as the error says it)
        var said = "";
        var library = false;
        if (a.Count > 1) {
            if (!a[1].IsHash) return LVal.Err("'new-scope' expects a hash of options after the names");
            foreach (var entry in a[1].HashValue!.ToQexpr().Cells!) {
                var key = entry[0].ToStr();
                var v = entry[1];
                if (key == ":library") library = !v.IsNIL;
                else if (key == ":ms" || key == ":mb" || key == ":kb") {
                    if (!v.IsPlainInt(out var n) || n < 1 || n > 1000000) return LVal.Err($"'new-scope': {key} is a number from 1 to 1000000");
                    if (key == ":ms") ms = (int)n;
                    else {
                        var bytes = (long)n << (key == ":mb" ? 20 : 10);
                        if (size == 0 || bytes < size) (size, said) = (bytes, $"{n} {(key == ":mb" ? "MB" : "KB")}");
                    }
                }
                else return LVal.Err($"'new-scope': there's no option {key}");
            }
        }

        var env = new LEnv { IsGlobal = true, Closed = true };
        var own = new List<(Name, LVal)>();
        foreach (var x in names.Cells!) {
            if (x.IsSym) {
                var v = e.Get(x.SymName);
                if (v.IsErr) return v;
                own.Add((x.SymName, v));
            }
            else if (x.IsQExpr && x.Count == 2 && x[0].IsSym) {
                var v = x[1].Eval(names.ScopeFor(e));
                if (v.IsErr) return v;
                own.Add((x[0].SymName, v));
            }
            else return LVal.Err("'new-scope' expects names, or {name value}");
        }
        var closed = new ClosedScope(env, e.Root, ms, size, said);
        LVal? Give() {
            foreach (var (name, v) in own) {
                var given = closed.ToScope(v);
                if (given.IsErr) return LVal.ErrFrom(given, $"'new-scope': {name.Text}: {given.ErrVal}");
                env.Put(name, given);
            }
            return null;
        }
        if (Give() is LVal bad) return bad;
        if (library) {
            var r = Load(env, LVal.Sexpr().Add(LVal.Str("globals")));
            if (r.IsErr) return r;
            Give();                 // (its names come before the library's own)
        }
        if (size > 0) {
            GC.Collect();
            closed.Most = GC.GetTotalMemory(false) + size;
        }
        var scope = LVal.Builtin((_, args) => {
            var x = args[0];
            if (x.IsFun) return closed.Call(x, args.Cells!.Skip(1).ToArray());
            if (!x.IsQExpr || args.Count != 1) return LVal.Err("A scope runs a list of expressions, or a function with its arguments");
            return closed.Run(() => {
                var last = LVal.NIL();
                foreach (var item in x.Cells!) {
                    last = item.Eval(env);
                    if (last.IsErr) break;
                }
                return last;
            });
        });
        scope.BuiltinName = "scope";
        scope.MinArgs = 1;
        scope.Fn!.Scope = closed;
        return scope;
    }
}

// A closed scope, and what passes between it and the program
public sealed class ClosedScope {
    public readonly LEnv Env;
    private readonly LEnv _home;            // (the program's global scope)
    private readonly int _ms;
    private readonly long _size;            // (the memory a run may add, in bytes, and as the error says it)
    private readonly string _said;
    public long Most;                       // (the bytes in use a run may have: 0, no limit)
    public ClosedScope(LEnv env, LEnv home, int ms, long size, string said) => (Env, _home, _ms, _size, _said) = (env, home, ms, size, said);

    // f run within the scope's limits, its value the program's (exit, the value, means nothing outside)
    public LVal Run(Func<LVal> f) => Limits.In(_ms, Most, _size, _said, () => {
        var v = f();
        return v.IsErr ? v : v.IsExit ? LVal.NIL() : ToProgram(v);
    });

    // A function called in the scope with the program's values
    public LVal Call(LVal f, LVal[] args) {
        var own = f.Fn!.Inner != null && f.Fn.InnerOf == this ? f.Fn.Inner : f;
        if (!(own.Fn!.Rest != null && args.Length == 1 && args[0].IsErr) && Pass(args, ToScope) is LVal bad) return bad;
        return Run(() => Builtins.Apply(Env, own, args));
    }
    private static LVal? Pass(LVal[] args, Func<LVal, LVal> to) {
        for (int i = 0; i < args.Length; i++) {
            args[i] = to(args[i]);
            if (args[i].IsErr) return args[i];
        }
        return null;
    }

    // A value of the program's as the scope has it, and one of the scope's as the program does
    public LVal ToScope(LVal v) => Across(v, f => {
        if (f.Fn!.InnerOf == this) return f.Fn.Inner!;
        if (f.BuiltinVal != null && f.Fn.Bound == null) return f;           // (a built-in runs where it's called)
        return Outside(f, null, (e, a) => {
            var args = a.Cells!.ToArray();
            if (Pass(args, ToProgram) is LVal bad) return bad;
            var r = Builtins.Apply(_home, f, args);
            return r.IsErr ? r : ToScope(r);
        });
    });
    public LVal ToProgram(LVal v) => Across(v, f => {
        if (f.Fn!.Inner != null && f.Fn.InnerOf == null) return f.Fn.Inner;
        return Outside(f, this, (e, a) => Call(f, a.Cells!.ToArray()));
    });
    private static LVal Outside(LVal f, ClosedScope? of, Func<LEnv, LVal, LVal> call) {
        var g = LVal.Builtin(call);
        g.BuiltinName = f.BuiltinName ?? "function";
        g.MinArgs = 0;
        g.TakesErrors = f.TakesErrors;          // (a paused run's: it may be given one)
        g.Fn!.Inner = f;
        g.Fn.InnerOf = of;
        return g;
    }

    private static LVal Across(LVal v, Func<LVal, LVal> function) {
        switch (v.ValType) {
            case LVal.LE.SYM:
            case LVal.LE.SEXPR: return LVal.Err($"Code can't pass into a scope or out of it: {Short(v)}", "inval");
            case LVal.LE.FUN: return v.IsFexpr ? LVal.Err("An fexpr can't pass into a scope or out of it", "inval") : function(v);
            case LVal.LE.QEXPR: {
                if (v.Count == 0) return LVal.NIL();
                LVal.Deeper();
                LList? changed = null;                  // (a list with nothing to change is the same one)
                for (int i = 0; i < v.Count; i++) {
                    var x = Across(v[i], function);
                    if (x.IsErr) {
                        LVal.Shallower();
                        return x;
                    }
                    if (changed == null && !ReferenceEquals(x, v[i])) {
                        changed = new LList(v.Count);
                        for (int k = 0; k < i; k++) changed.Add(v[k]);
                    }
                    changed?.Add(x);
                }
                LVal.Shallower();
                return changed == null ? v : LVal.Qexpr(changed);
            }
            case LVal.LE.HASH: {
                LVal.Deeper();
                var h = new LHash();
                foreach (var (key, value) in v.HashValue!.Items()) {
                    var x = Across(value, function);
                    if (!x.IsErr) x = h.Put(key, x);
                    if (x.IsErr) {
                        LVal.Shallower();
                        return x;
                    }
                }
                LVal.Shallower();
                return LVal.Hash(h);
            }
            default: return v;
        }
    }
    internal static string Short(LVal v) {
        var s = v.ToStr();
        return s.Length > 60 ? s[..60] + "..." : s;
    }
}
