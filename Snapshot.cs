using System.Security.Cryptography;
using System.Text;

// A paused run (Machine.cs) as text, and back: the steps it has still to do, with all they reach, as (freeze k) writes
// one and (thaw text scope) reads it:
//
//   (run {thing ...} {step ...})
//
// The things, numbered from 1, are what's shared, so that it still is when it's gone on with:
//   (env N T|NIL {name value} ...)      a call's or a let's variables, inside those of thing N (0: the globals); T: a call's
//   (hash {key value} ...)              a hash
//   (code item ...)                     a list of code, as it was written, but for ("value" x): a value in it
// A step is {:kind code env item value ...}: a frame's (Machine.cs), its code and scope by number, the innermost first.
// A value is as in Wire.cs, and
//   (at N)  hash N        (in N C)  the list C, which remembers the scope N        (sym name [N])  (sexpr C [N])
//   (the name)  the global function of that name (a built-in, one it was given, or its own): the scope it's thawed into
//               must have one, and it's that one it gets       (bound (the name) value ...)  some of its arguments given
//   (fun|fexpr {names} C N {name value} ...)  a function      (rest {step ...})  another run's       (error "text" :code)
// Whoever has the text can write what they like in it: it can only do what code in the scope could (its things are of the
// scope, and its functions what the scope has by name), but that's more than going on: seal it, if that matters
public partial class Builtins {
    private static bool HasCode(LVal v) {
        if (v.IsSym || v.IsSExpr) return true;
        if (!v.IsQExpr) return false;
        LVal.Deeper();
        foreach (var x in v.Cells!) if (HasCode(x)) { LVal.Shallower(); return true; }
        LVal.Shallower();
        return false;
    }

    private sealed class RunWriter {
        private LEnv? _root;
        private readonly Dictionary<object, int> _at = new(ReferenceEqualityComparer.Instance);
        private readonly List<object> _things = new();
        private Dictionary<object, string>? _names;         // (the global functions' names)

        public string Write(Frame[] frames) {
            var steps = new StringBuilder();
            Steps(steps, frames);
            var things = new StringBuilder("(run {");
            for (int i = 0; i < _things.Count; i++) {       // (one's own may add more)
                if (i > 0) things.Append(' ');
                Thing(things, _things[i]);
                if (things.Length + steps.Length > WireMost) LVal.Stop("'freeze': it's too big to send", "range");
            }
            return things.Append("} ").Append(steps).Append(')').ToString();
        }

        private void Steps(StringBuilder s, Frame[] frames) {
            s.Append('{');
            for (int i = 0; i < frames.Length; i++) {
                var f = frames[i];
                LVal.Poll();
                if (s.Length > WireMost) LVal.Stop("'freeze': it's too big to send", "range");
                s.Append(i > 0 ? " {:" : "{:").Append(f.What.ToString().ToLowerInvariant());
                s.Append($" {Code(f.Code)} {Env(f.Env)} {f.I}");
                for (int k = 0; k < f.Vals.Length && !(f.What == Frame.Do.Call && k >= f.I); k++) Value(s.Append(' '), f.Vals[k]);
                s.Append('}');
            }
            s.Append('}');
        }

        private int Number(object thing, object key) {
            if (_at.TryGetValue(key, out var n)) return n;
            _things.Add(thing);
            return _at[key] = _things.Count;
        }
        private int Code(LVal code) => Number(code, code.Cells!);
        private int Env(LEnv env) {
            var chain = new Stack<LEnv>();
            var x = env;
            for (; !x.IsGlobal && !_at.ContainsKey(x); x = x.Parent!) chain.Push(x);
            if (x.IsGlobal) {
                _root ??= x;
                if (!ReferenceEquals(x, _root)) LVal.Stop("'freeze': it has a function from outside the scope", "inval");
            }
            foreach (var y in chain) Number(y, y);          // (the outer ones first: each inside one already there)
            return env.IsGlobal ? 0 : _at[env];
        }

        private void Thing(StringBuilder s, object thing) {
            if (thing is LHash h) {
                s.Append("(hash");
                foreach (var (key, value) in h.Items()) {
                    Value(s.Append(" {"), key);
                    Value(s.Append(' '), value);
                    s.Append('}');
                }
            }
            else if (thing is LEnv env) {
                s.Append($"(env {Env(env.Parent!)} {(env.IsCall ? "T" : "NIL")}");
                foreach (var kv in env.Entries) {
                    Literal(s.Append(" {"), LVal.Sym(kv.Key.Text));
                    Value(s.Append(' '), kv.Value);
                    s.Append('}');
                }
            }
            else {
                s.Append("(code");
                foreach (var x in ((LVal)thing).Cells!) Item(s.Append(' '), x);
            }
            s.Append(')');
        }

        private static void Literal(StringBuilder s, LVal v) {
            if (WriteLiteral(s, v) is LVal bad) LVal.Stop(bad.ErrVal, bad.ErrCode ?? "inval");
        }

        // An item of a code's list
        private void Item(StringBuilder s, LVal v) {
            var list = v.IsSExpr || (v.IsQExpr && (v.Scope == null || !HasCode(v)));
            if (list && v.Count == 0) s.Append("NIL");
            else if (list) {
                if (v.IsSExpr && v[0].IsStr && v[0].StrVal == "value") LVal.Stop($"'freeze': it can't be sent: {ClosedScope.Short(v)}", "inval");
                LVal.Deeper();
                s.Append(v.IsSExpr ? '(' : '{');
                for (int i = 0; i < v.Count; i++) Item(i > 0 ? s.Append(' ') : s, v[i]);
                s.Append(v.IsSExpr ? ')' : '}');
                LVal.Shallower();
            }
            else if (v.IsSym || (v.ValType == LVal.LE.CHAR && CharReads(v)) || v.ValType is LVal.LE.NUM or LVal.LE.STR or LVal.LE.ATOM or LVal.LE.T) CodeLiteral(s, v);
            else {
                Value(s.Append("(\"value\" "), v);
                s.Append(')');
            }
        }
        private static void CodeLiteral(StringBuilder s, LVal v) {
            if (v.ValType == LVal.LE.CHAR) s.Append(v.ToStr());
            else Literal(s, v);
        }

        private void Value(StringBuilder s, LVal v) {
            var where = v.Scope != null && (v.IsSym || HasCode(v)) ? Env(v.Scope) : -1;
            switch (v.ValType) {
                case LVal.LE.SYM:
                    Literal(s.Append("(sym "), v);
                    s.Append(where < 0 ? ")" : $" {where})");
                    return;
                case LVal.LE.SEXPR: s.Append($"(sexpr {Code(v)}{(where < 0 ? "" : " " + where)})"); return;
                case LVal.LE.QEXPR when v.Count > 0:
                    if (where >= 0) { s.Append($"(in {where} {Code(v)})"); return; }
                    LVal.Deeper();
                    s.Append('{');
                    for (int i = 0; i < v.Count; i++) Value(i > 0 ? s.Append(' ') : s, v[i]);
                    s.Append('}');
                    LVal.Shallower();
                    return;
                case LVal.LE.HASH: s.Append($"(at {Number(v.HashValue!, v.HashValue!)})"); return;
                case LVal.LE.ERR:
                    Literal(s.Append("(error "), LVal.Str(v.ErrVal));
                    Literal(s.Append(' '), v.ErrCode != null ? LVal.Atom(v.ErrCode) : LVal.NIL());
                    s.Append(')');
                    return;
                case LVal.LE.FUN: Function(s, v); return;
                case LVal.LE.QEXPR: s.Append("NIL"); return;
                default: Literal(s, v); return;
            }
        }

        private void Function(StringBuilder s, LVal f) {
            var fi = f.Fn!;
            if (Named(fi) is string known) { s.Append($"(the {known})"); return; }
            LVal.Deeper();
            if (fi.Rest != null) {
                s.Append("(rest ");
                Steps(s, fi.Rest);
            }
            else if (fi.BuiltinVal != null) {
                if (Named(fi.BuiltinVal) is not string name) {
                    LVal.Stop(fi.Inner != null ? "'freeze': it has a function from outside the scope" : $"'freeze': a built-in can't be sent: {f.BuiltinName}", "inval");
                    return;
                }
                s.Append($"(bound (the {name})");
                foreach (var v in fi.Bound ?? new List<LVal>()) Value(s.Append(' '), v);
            }
            else {
                s.Append(fi.IsFexpr ? "(fexpr " : "(fun ");
                if (fi.Formals!.Count == 0) s.Append("NIL");
                else Item(s, LVal.Qexpr(fi.Formals.Cells!));
                s.Append($" {Code(fi.Body!)} {Env(fi.Closure!)}");
                if (fi.Env != null) foreach (var kv in fi.Env.Entries) {
                    Literal(s.Append(" {"), LVal.Sym(kv.Key.Text));
                    Value(s.Append(' '), kv.Value);
                    s.Append('}');
                }
            }
            s.Append(')');
            LVal.Shallower();
        }

        // The name a global function goes by (its own FunInfo's, or a built-in's code's)
        private string? Named(object key) {
            if (_names == null) {
                if (_root == null) return null;
                _names = new(ReferenceEqualityComparer.Instance);
                foreach (var kv in _root.Entries) {
                    if (kv.Value.Fn is not LVal.FunInfo fi || fi.Rest != null) continue;
                    var s = new StringBuilder();
                    if (WriteLiteral(s, LVal.Sym(kv.Key.Text)) != null) continue;
                    foreach (var k in fi.BuiltinVal != null && fi.Bound == null ? new object[] { fi, fi.BuiltinVal } : new object[] { fi })
                        if (!_names.TryGetValue(k, out _) || kv.Key.Text == fi.BuiltinName) _names[k] = s.ToString();
                }
            }
            return _names.TryGetValue(key, out var name) ? name : null;
        }
    }

    private sealed class RunReader {
        private readonly LEnv _global;
        private readonly LVal[] _texts;
        private readonly object?[] _things;         // an LEnv, an LHash or a code's list, made (null: a code's not yet)
        private readonly bool[] _making;

        private const string Bad = "'thaw': it isn't a run that was frozen";
        private static bool Head(LVal x, string name) => x.IsSExpr && x.Count > 0 && x[0].IsSym && x[0].SymVal == name;
        private static void Must(bool ok) { if (!ok) LVal.Stop(Bad, "inval"); }

        public static LVal Read(LVal x, ClosedScope scope) {
            Must(x.Count == 3 && x[1].IsQExpr && x[2].IsQExpr);
            var r = new RunReader(x[1], scope.Env);
            return RestOf(r.Steps(x[2]));
        }

        private RunReader(LVal things, LEnv global) {
            _global = global;
            _texts = things.Cells!.ToArray();
            _things = new object?[_texts.Length];
            _making = new bool[_texts.Length];
            // (the scopes and hashes first, empty: what's in one may be in a function that's in it)
            for (int i = 0; i < _texts.Length; i++) {
                var t = _texts[i];
                if (Head(t, "env")) {
                    Must(t.Count >= 3 && (t[2].IsT || t[2].IsNIL));
                    var parent = Whole(t[1]);
                    Must(parent <= i);              // (inside one before it: never in itself)
                    _things[i] = new LEnv(Env(parent)) { IsCall = t[2].IsT };
                }
                else if (Head(t, "hash")) _things[i] = new LHash();
                else Must(Head(t, "code"));
            }
            for (int i = 0; i < _texts.Length; i++) {
                LVal.Poll();
                if (_things[i] is not (LEnv or LHash)) continue;
                foreach (var p in _texts[i].Cells!.Skip(_things[i] is LEnv ? 3 : 1)) {
                    Must(p.IsQExpr && p.Count == 2);
                    if (_things[i] is LEnv env) {
                        Must(p[0].IsSym);
                        env.Put(p[0].SymName, Value(p[1]));
                    }
                    else {
                        var key = Value(p[0]);
                        Must(LHash.IsKey(key));
                        var r = ((LHash)_things[i]!).Put(key, Value(p[1]));
                        if (r.IsErr) LVal.Stop(r.ErrVal, r.ErrCode ?? "inval");
                    }
                }
            }
        }

        private static int Whole(LVal x) {
            Must(x.IsPlainInt(out var n) && n >= 0 && n < 1 << 30);
            return (int)n;
        }
        private object? Made(int n) {
            Must(n >= 1 && n <= _things.Length);
            return _things[n - 1];
        }
        private LEnv Env(int n) {
            if (n == 0) return _global;
            var env = Made(n) as LEnv;
            Must(env != null);
            return env!;
        }
        private LVal Code(LVal number) {
            var n = Whole(number);
            if (Made(n) is LVal made) return made;
            var t = _texts[n - 1];
            Must(Head(t, "code") && !_making[n - 1]);
            _making[n - 1] = true;
            var l = new LList(t.Count - 1);
            foreach (var x in t.Cells!.Skip(1)) l.Add(Item(x));
            var code = LVal.Qexpr(l);
            _things[n - 1] = code;
            return code;
        }
        private LVal Item(LVal x) {
            if (!x.IsQExpr && !x.IsSExpr) return x;
            if (x.IsSExpr && x.Count > 0 && x[0].IsStr && x[0].StrVal == "value") {
                Must(x.Count == 2);
                return Value(x[1]);
            }
            LVal.Deeper();
            var l = new LList(x.Count);
            foreach (var y in x.Cells!) l.Add(Item(y));
            LVal.Shallower();
            var v = x.IsSExpr ? LVal.Sexpr() : LVal.Qexpr(l);
            if (x.IsSExpr) v.Cells = l;
            return v;
        }

        private LVal Value(LVal x) {
            if (x.IsQExpr) {
                if (x.Count == 0) return LVal.NIL();
                LVal.Deeper();
                var l = new LList(x.Count);
                foreach (var y in x.Cells!) l.Add(Value(y));
                LVal.Shallower();
                return LVal.Qexpr(l);
            }
            Must(!x.IsSym);
            if (!x.IsSExpr) return x;
            Must(x.Count > 1 && x[0].IsSym);
            LVal.Deeper();
            var v = Made(x, x.Count);
            LVal.Shallower();
            return v;
        }
        private LVal Made(LVal x, int n) {
            switch (x[0].SymVal) {
                case "char" when n == 2: {
                    var code = Whole(x[1]);
                    Must(code < 256);
                    return LVal.Char((char)code);
                }
                case "at" when n == 2: {
                    var h = Made(Whole(x[1])) as LHash;
                    Must(h != null);
                    return LVal.Hash(h!);
                }
                case "in" when n == 3: return Code(x[2]).ScopedIn(Env(Whole(x[1])));
                case "sym" when n is 2 or 3 && x[1].IsSym: return n == 2 ? x[1] : x[1].ScopedIn(Env(Whole(x[2])));
                case "sexpr" when n is 2 or 3: {
                    var v = LVal.Sexpr();
                    v.Cells = new LList(Code(x[1]).Cells!);
                    return n == 2 ? v : v.ScopedIn(Env(Whole(x[2])));
                }
                case "error" when n == 3 && x[1].IsStr && (x[2].IsNIL || x[2].ValType == LVal.LE.ATOM):
                    return x[2].IsNIL ? LVal.Err(x[1].StrVal) : LVal.Err(x[1].StrVal, x[2].SymVal);
                case "the" when n == 2 && x[1].IsSym: {
                    var v = _global.Get(x[1].SymName);
                    if (v.IsErr) LVal.Stop(v.ErrVal, v.ErrCode ?? "inval");
                    return v;
                }
                case "bound" when Head(x[1], "the"): {
                    var f = Value(x[1]);
                    Must(f.IsFun && f.BuiltinVal != null);
                    f = f.Copy();
                    f.Bound = (f.Bound ?? new List<LVal>()).Concat(x.Cells!.Skip(2).Select(Value)).ToList();
                    return f.Freeze();
                }
                case "fun" or "fexpr" when n >= 4 && x[1].IsQExpr && x[1].Cells!.All(c => c.IsSym): {
                    var f = LVal.Lambda(x[1], Code(x[2]), Env(Whole(x[3])));
                    f.IsFexpr = x[0].SymVal == "fexpr";
                    foreach (var p in x.Cells!.Skip(4)) {
                        Must(p.IsQExpr && p.Count == 2 && p[0].IsSym);
                        f.Env!.Put(p[0].SymName, Value(p[1]));
                    }
                    return f.Freeze();
                }
                case "rest" when n == 2 && x[1].IsQExpr: return RestOf(Steps(x[1]));
            }
            Must(false);
            return LVal.NIL();
        }

        private static readonly Dictionary<string, Frame.Do> _kinds =
            Enum.GetValues<Frame.Do>().Where(d => d != Frame.Do.Prompt).ToDictionary(d => d.ToString().ToLowerInvariant());
        private Frame[] Steps(LVal x) {
            var frames = new Frame[x.Count];
            for (int i = 0; i < frames.Length; i++) {
                LVal.Poll();
                var s = x[i];
                Must(s.IsQExpr && s.Count >= 4 && s[0].ValType == LVal.LE.ATOM);
                Must(_kinds.TryGetValue(s[0].SymVal.TrimStart(':'), out var what));
                var (code, item) = (Code(s[1]), Whole(s[3]));
                var vals = s.Cells!.Skip(4).Select(Value).ToArray();
                if (what == Frame.Do.Call) {
                    Must(item < code.Count && vals.Length == item);
                    Array.Resize(ref vals, code.Count);
                }
                frames[i] = new Frame(what, code, Env(Whole(s[2])), item, vals, null);
                Must(frames[i].Sound());
            }
            return frames;
        }
    }

    // ---- Text sealed with a key, so that it's known again: (new-key) makes one, (seal text key) gives the text with its
    // seal before it, and (unseal sealed key) the text, or an error, if any of it was changed or it's another key's.
    // Anyone can read it, and send it again.  The seal is HMAC-SHA256's, of the text and the key as UTF-8: hylang's is the
    // same
    private static LVal NewKey(LEnv e, LVal a) => LVal.Str(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    private const int SealLength = 64;
    private static string SealOf(string text, string key) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(text)));
    private static LVal Seal(LEnv e, LVal a) {
        if (!a[0].IsStr || !a[1].IsStr) return LVal.Err("'seal' expects a text and a key");
        if (a[1].StrVal.Length < 16) return LVal.Err("'seal': its key is too short (new-key makes one)", "inval");
        return LVal.Str(SealOf(a[0].StrVal, a[1].StrVal) + a[0].StrVal);
    }
    private static LVal Unseal(LEnv e, LVal a) {
        if (!a[0].IsStr || !a[1].IsStr) return LVal.Err("'unseal' expects a sealed text and a key");
        var s = a[0].StrVal;
        if (s.Length >= SealLength && a[1].StrVal.Length >= 16) {
            var text = s[SealLength..];
            if (CryptographicOperations.FixedTimeEquals(Encoding.Unicode.GetBytes(SealOf(text, a[1].StrVal)), Encoding.Unicode.GetBytes(s[..SealLength])))
                return LVal.Str(text);
        }
        return LVal.Err("'unseal': it isn't as it was sealed", "perm");
    }
}
