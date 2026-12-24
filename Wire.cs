using System.Text;

// Values as text, to send and to keep: (freeze x) writes one and (thaw text [scope]) reads it, and neither runs any of
// it, whoever wrote it.  Data is as danlang writes it: NIL, T, numbers (decimal, whatever the base), atoms, characters,
// strings and lists of them; a character with no name that can be read is (char code), a hash (hash {key value} ...), and a function (fn {names} {code} {name value} ...), with
// the variables of the calls it was made in that its code names (a {name} alone: itself).  A function is thawed only
// into a scope (new-scope's), where it runs; any other code is refused
public partial class Builtins {
    private const int WireMost = 4 << 20;       // (characters: the most a value's text may be)

    private static LVal Freeze(LEnv e, LVal a) {
        var s = new StringBuilder();
        return WriteValue(s, a[0], e.Root.Closed) ?? LVal.Str(s.ToString());
    }

    // v's text put on s: null, or the error.  inside: it's asked for in a closed scope, where a function from outside it
    // may be called, and not looked into (its text would be the program's code, and its variables)
    private static LVal? WriteValue(StringBuilder s, LVal v, bool inside) {
        if (s.Length > WireMost) return LVal.Err("'freeze': it's too big to send", "range");
        switch (v.ValType) {
            case LVal.LE.SYM:
            case LVal.LE.SEXPR: return LVal.Err($"'freeze': code isn't data: {ClosedScope.Short(v)}");
            case LVal.LE.QEXPR: {
                if (v.Count == 0) { s.Append("NIL"); return null; }
                LVal.Deeper();
                s.Append('{');
                for (int i = 0; i < v.Count; i++) {
                    if (i > 0) s.Append(' ');
                    if (WriteValue(s, v[i], inside) is LVal bad) return Up(bad);
                }
                s.Append('}');
                return Up(null);
            }
            case LVal.LE.HASH:
                LVal.Deeper();
                s.Append("(hash");
                foreach (var (key, value) in v.HashValue!.Items()) {
                    s.Append(" {");
                    if (WriteValue(s, key, inside) is LVal bad1) return Up(bad1);
                    s.Append(' ');
                    if (WriteValue(s, value, inside) is LVal bad2) return Up(bad2);
                    s.Append('}');
                }
                s.Append(')');
                return Up(null);
            case LVal.LE.FUN: return WriteFunction(s, v, inside);
            default: return WriteLiteral(s, v);
        }
    }
    private static LVal? Up(LVal? x) {
        LVal.Shallower();
        return x;
    }

    private static LVal? WriteLiteral(StringBuilder s, LVal v) {
        switch (v.ValType) {
            case LVal.LE.NUM: s.Append(NumberParser.Display(v.NumVal!, NumberFormat.Decimal)); return null;
            case LVal.LE.CHAR when v.StrVal[0] is < ' ' or > '~': s.Append($"(char {(int)v.StrVal[0]})"); return null;
            case LVal.LE.T: case LVal.LE.STR: case LVal.LE.CHAR: s.Append(v.ToStr()); return null;
            case LVal.LE.ATOM: case LVal.LE.SYM: {
                var name = v.ToStr();
                var back = Parser.Tokenize(new StringReader(name)).ToList();
                if (back.Any(t => t.type is Parser.Token.Type.Error or Parser.Token.Type.More)
                    || LVal.ReadExprFromTokens(back) is not LVal x || x.Count != 1 || x[0].ValType != v.ValType || x[0].SymVal != v.SymVal)
                    return LVal.Err($"'freeze': it has a name that can't be written: {name}");
                s.Append(name);
                return null;
            }
            case LVal.LE.BUFFER: return LVal.Err("'freeze': a buffer can't be sent");
            case LVal.LE.STREAM: return LVal.Err("'freeze': a stream can't be sent");
            case LVal.LE.THING: return LVal.Err($"'freeze': a {v.ThingValue!.Kind} can't be sent");
            default: return LVal.Err($"'freeze': it can't be sent: {ClosedScope.Short(v)}");
        }
    }

    // Whether the reader has a character as it's written
    private static bool CharReads(LVal v) {
        var back = Parser.Tokenize(new StringReader(v.ToStr())).ToList();
        return !back.Any(t => t.type is Parser.Token.Type.Error or Parser.Token.Type.More)
            && LVal.ReadExprFromTokens(back) is LVal x && x.Count == 1 && x[0].ValType == LVal.LE.CHAR && x[0].StrVal == v.StrVal;
    }

    private static LVal? WriteCode(StringBuilder s, LVal v) {
        if (v.ValType == LVal.LE.CHAR && CharReads(v)) {        // (in code (char n) would be a call)
            s.Append(v.ToStr());
            return null;
        }
        if (!v.IsQExpr && !v.IsSExpr) return WriteLiteral(s, v);
        if (v.Count == 0) { s.Append("NIL"); return null; }
        LVal.Deeper();
        s.Append(v.IsQExpr ? '{' : '(');
        for (int i = 0; i < v.Count; i++) {
            if (i > 0) s.Append(' ');
            if (WriteCode(s, v[i]) is LVal bad) return Up(bad);
        }
        s.Append(v.IsQExpr ? '}' : ')');
        return Up(null);
    }

    private static LVal? WriteFunction(StringBuilder s, LVal f, bool inside) {
        if (f.Fn!.Inner != null && inside) return LVal.Err("'freeze': it has a function from outside the scope", "perm");
        if (f.Fn!.Inner != null) f = f.Fn.Inner;        // (one passed out of a scope: itself)
        if (f.Fn!.Rest != null) {
            s.Append(new RunWriter().Write(f.Fn.Rest));
            return null;
        }
        if (f.BuiltinVal != null) return LVal.Err($"'freeze': a built-in can't be sent: {f.BuiltinName}");
        if (f.IsFexpr) return LVal.Err("'freeze': an fexpr can't be sent");
        LVal.Deeper();
        s.Append("(fn ");
        if (WriteCode(s, f.Formals!) is LVal bad1) return Up(bad1);
        s.Append(' ');
        if (WriteCode(s, f.Body!) is LVal bad2) return Up(bad2);
        var seen = new HashSet<Name>(f.Formals!.Cells!.Select(x => x.SymName));
        var names = new List<Name>();
        void Names(LVal v) {
            if (v.IsSym) { if (!v.SymVal.StartsWith('&') && seen.Add(v.SymName)) names.Add(v.SymName); }
            else if (v.IsQExpr || v.IsSExpr) {
                LVal.Deeper();
                foreach (var x in v.Cells!) Names(x);
                LVal.Shallower();
            }
        }
        Names(f.Body!);
        foreach (var name in names) {
            LVal? v = null;
            if (f.Env == null || !f.Env.TryGetLocal(name, out v)) {
                v = null;
                for (var env = f.Closure; env != null && !env.IsGlobal; env = env.Parent) if (env.TryGetLocal(name, out v)) break;
            }
            if (v == null) continue;
            s.Append(" {").Append(name.Text);
            if (!(v.IsFun && v.Body != null && ReferenceEquals(v.Body, f.Body) && ReferenceEquals(v.Closure, f.Closure))) {
                s.Append(' ');
                if (WriteValue(s, v, inside) is LVal bad) return Up(bad);
            }
            s.Append('}');
        }
        s.Append(')');
        return Up(null);
    }

    private static LVal Thaw(LEnv e, LVal a) {
        if (!a[0].IsStr) return LVal.Err("'thaw' expects a string");
        ClosedScope? scope = null;
        if (a.Count > 1) {
            scope = a[1].IsFun ? a[1].Fn!.Scope : null;
            if (scope == null) return LVal.Err("'thaw' expects a scope (new-scope's) after the text");
        }
        List<Parser.Token> tokens;
        var format = NumberFormat.Current;
        try {
            NumberFormat.Current = NumberFormat.Decimal;        // (whatever the program's base is)
            tokens = Parser.Tokenize(new StringReader(a[0].StrVal)).ToList();
        }
        finally {
            NumberFormat.Current = format;
        }
        var bad = tokens.FirstOrDefault(t => t.type is Parser.Token.Type.Error or Parser.Token.Type.More);
        if (bad != null) return LVal.Err($"'thaw': {(bad.type == Parser.Token.Type.More ? $"missing {bad.parens}" : bad.str)}");
        var x = LVal.ReadExprFromTokens(tokens)!;
        if (x.IsErr) return x;
        if (x.Count != 1) return LVal.Err("'thaw' expects one value's text");
        var v = Thawed(x[0], scope);
        return v.IsErr || scope == null ? v : scope.ToProgram(v);
    }

    private static LVal Thawed(LVal x, ClosedScope? scope) {
        switch (x.ValType) {
            case LVal.LE.QEXPR: {
                if (x.Count == 0) return LVal.NIL();
                LVal.Deeper();
                var l = new LList(x.Count);
                foreach (var item in x.Cells!) {
                    var v = Thawed(item, scope);
                    if (v.IsErr) return Up(v)!;
                    l.Add(v);
                }
                LVal.Shallower();
                return LVal.Qexpr(l);
            }
            case LVal.LE.SEXPR when x.Count > 0 && x[0].IsSym && x[0].SymVal == "hash": {
                LVal.Deeper();
                var h = new LHash();
                foreach (var entry in x.Cells!.Skip(1)) {
                    if (!entry.IsQExpr || entry.Count != 2) return Up(LVal.Err("'thaw': a hash's entries are {key value}"))!;
                    LVal k = Thawed(entry[0], scope), v = k.IsErr ? k : Thawed(entry[1], scope);
                    if (!v.IsErr) v = LHash.IsKey(k) ? h.Put(k, v) : LVal.Err($"'thaw': it can't be a hash's key: {ClosedScope.Short(k)}");
                    if (v.IsErr) return Up(v)!;
                }
                LVal.Shallower();
                return LVal.Hash(h);
            }
            case LVal.LE.SEXPR when x.Count == 2 && x[0].IsSym && x[0].SymVal == "char" && x[1].IsPlainInt(out var n) && n >= 0 && n < 256:
                return LVal.Char((char)(int)n);
            case LVal.LE.SYM:
            case LVal.LE.SEXPR:
                if (scope == null) return LVal.Err($"'thaw': there's code in it, and no scope to put it in: {ClosedScope.Short(x)}");
                if (!x.IsSym && x.Count > 0 && x[0].IsSym && x[0].SymVal == "fn") return ThawedFunction(x, scope);
                if (!x.IsSym && x.Count > 0 && x[0].IsSym && x[0].SymVal == "run") return RunReader.Read(x, scope);
                return LVal.Err($"'thaw': there's code in it that isn't a function: {ClosedScope.Short(x)}");
            default: return x;
        }
    }

    private static LVal ThawedFunction(LVal x, ClosedScope scope) {
        if (x.Count < 3 || !x[1].IsQExpr || x[1].Cells!.Any(c => !c.IsSym) || !x[2].IsQExpr
            || x.Cells!.Skip(3).Any(p => !p.IsQExpr || p.Count is not (1 or 2) || !p[0].IsSym))
            return LVal.Err("'thaw': a function is (fn {names} {code} {name value} ...)");
        LVal.Deeper();
        var env = new LEnv(scope.Env);
        var f = LVal.Lambda(x[1], x[2], env).Freeze();
        foreach (var p in x.Cells!.Skip(3)) {
            var v = p.Count == 1 ? f : Thawed(p[1], scope);
            if (v.IsErr) return Up(v)!;
            env.Put(p[0].SymName, v);
        }
        LVal.Shallower();
        return f;
    }
}
