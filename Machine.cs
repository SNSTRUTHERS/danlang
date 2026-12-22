// The other evaluator: a run whose work still to do is data, not the host's stack, so it can be stopped part-way and gone
// on with later, as often as it's wanted, or sent (Wire.cs).  (prompt body...) runs its body on it; (pause f) in the body
// stops there and calls f with the rest of the run up to the prompt, a function of the value pause is to have: f's value
// is the prompt's.  (rest v) goes on from there, in a prompt again, to its value (or the next pause's f's).
//
// It gives the evaluator's own values and errors (Compiler.cs, and the special forms in Builtins.cs: the regression
// tests run on it too, with DANLANG_MACHINE set), a few times slower.  A built-in that calls a function (sort) runs it the
// other way, in which nothing can pause; map, filter and those like them are steps of its own (Over)

// A step of the work still to do: what's to be done with the value that comes next.  Never changed once it's made: a run
// gone on with twice has the same ones
public sealed class Frame {
    public enum Do { Prompt, Call, If, Do, And, Or, While, Let, LetBody, Each, Dotimes, Try, Handler, Ship, Def, Eval, Over }
    public readonly Do What;
    public readonly LVal Code;          // the form's own list, its name first
    public readonly LEnv Env;           // the scope it's in
    public readonly int I;              // the item of it whose value comes next
    public readonly LVal[] Vals;        // what it has so far
    public readonly Frame? Next;
    public readonly int Depth;
    public Frame(Do what, LVal code, LEnv env, int i, LVal[] vals, Frame? next) {
        (What, Code, Env, I, Vals, Next) = (what, code, env, i, vals, next);
        Depth = next == null ? 1 : next.Depth + 1;
    }
    public Frame Onto(Frame? next) => new(What, Code, Env, I, Vals, next);

    // Whether it's one the machine could have made (one that's been thawed: Snapshot.cs)
    public bool Sound() {
        int n = Code.Count, v = Vals.Length;
        bool Loop(int item) => What == Do.Each ? Vals[item].IsQExpr || Vals[item].IsStr : Vals[item].IsNum;
        switch (What) {
            case Do.Call: return I < n && v == n;
            case Do.If: return n >= 3 && v == 0;
            case Do.Do: return I < n && v == 0;
            case Do.And: case Do.Or: return I >= 1 && I < n && v == 0;
            case Do.While: return I >= 1 && I < n && v == 1;
            case Do.Let: return n >= 3 && v == 0 && !Env.IsGlobal && Code[1].IsQExpr && I < Code[1].Count && Code[1][I].IsQExpr
                && Code[1][I].Count == 2 && Code[1][I][0].IsSym;
            case Do.LetBody: return I >= 1 && I < n && v == 0;
            case Do.Each: case Do.Dotimes: {
                if (n < 3) return false;
                var byName = Code[1].IsQExpr;
                if (byName ? Code[1].Count != 2 || !Code[1][0].IsSym : n != 3) return false;
                return I == 1 ? v == 0 : I == 2 ? !byName && v == 1
                    : v == 3 && Loop(0) && Vals[2].IsSmallInt(out var at) && at >= 0 && I <= n && (byName ? !Env.IsGlobal : Vals[1].IsFun);
            }
            case Do.Try: return n >= 2 && v == 0;
            case Do.Handler: return v == 1;
            case Do.Ship: return n >= 3 && v == 0 && Code.Cells!.Skip(2).All(c => c.IsQExpr && c.Count > 0);
            case Do.Def: return v == (I == 1 ? 1 : 2) && I >= 1 && I < n && Vals[0].IsStr && Vals[0].StrVal is "def" or "set" or "set!"
                && (I == 1 || (Vals[1].IsQExpr && Vals[1].Count == n - 2 && Vals[1].Cells!.All(s => s.IsSym)));
            case Do.Eval: return v == 0;
            case Do.Over: return n == 1 && v == 3 && Code[0].IsSym && Machine.Overs.Contains(Code[0].SymVal) && Vals[0].IsFun
                && Vals[1].IsQExpr && I < Vals[1].Count && (Code[0].SymVal != "count" || Vals[2].IsNum)
                && (Code[0].SymVal is not ("map" or "filter") || Vals[2].IsQExpr);
        }
        return false;
    }
}

public sealed class Machine {
    private const int MaxDepth = 300000;        // (steps waiting, some two or three to a call)
    private static readonly LVal[] None = Array.Empty<LVal>();
    public static readonly bool Always = Environment.GetEnvironmentVariable("DANLANG_MACHINE") == "1";

    private Frame? _k;          // the work still to do
    private LVal? _expr;        // what's to be evaluated next, in _env; null: _value is the last one's
    private LEnv _env = null!;
    private LVal _value = null!;

    // x evaluated in e
    public static LVal Eval(LVal x, LEnv e) => new Machine { _expr = x, _env = e }.Go();

    // (prompt body...), from outside
    public static LVal Prompt(LEnv e, LVal body) {
        var m = new Machine { _k = new Frame(Frame.Do.Prompt, LVal.NIL(), e, 0, None, null) };
        m.Body(Listed(body), e, 0);
        return m.Go();
    }
    private static LVal Listed(LVal a) => LVal.Qexpr(a.Cells!);

    // The rest of a run (frames, the innermost first) gone on with, v the value it waited for
    public static LVal Resume(Frame[] frames, LVal v) {
        var m = new Machine { _value = v };
        m.Push(frames, LVal.NIL());
        return m.Go();
    }
    private void Push(Frame[] frames, LVal nothing) {
        Add(new Frame(Frame.Do.Prompt, nothing, Builtins.Home, 0, None, _k));
        for (int i = frames.Length - 1; i >= 0; i--) Add(frames[i].Onto(_k));
    }

    private LVal Go() {
        while (true) {
            var intr = LVal.CheckInterrupt();
            if (intr != null) (_expr, _value) = (null, intr);
            try {
                if (_expr != null) {
                    var x = _expr;
                    _expr = null;
                    if (x.IsSExpr) Call(x, _env);
                    else _value = x.Eval(_env);
                }
                else if (_k == null) return _value;
                else {
                    var f = _k;
                    _k = f.Next;
                    Step(f, _value);
                }
            }
            catch (ExitException) { throw; }
            catch (Exception ex) {
                (_expr, _value) = (null, LVal.ErrOf(ex));
            }
        }
    }

    private void Wait(Frame.Do what, LVal code, LEnv e, int i, LVal[] vals) => Add(new Frame(what, code, e, i, vals, _k));
    private void Add(Frame f) {
        if (f.Depth > MaxDepth) LVal.Stop($"Too deep: more than {MaxDepth} steps waiting", "range");
        _k = f;
    }
    private void Next(LVal x, LEnv e) => (_expr, _env) = (x, e);
    private void Done(LVal v) => (_expr, _value) = (null, v);

    // A value run as code: a list's items as a call (in the scope it remembers), anything else evaluated
    private void Run(LVal x, LEnv e) {
        if (!x.IsQExpr) Next(x, e);
        else Call(x, x.ScopeFor(e));
    }

    // A list's items as a call, from the first
    private void Call(LVal code, LEnv e) {
        if (code.Count == 0) Done(LVal.EvalCode(e, code));
        else Items(code, e, 0, new LVal[code.Count]);
    }

    // A call's items' values from the i'th on: those with nothing to run in them at once, for another a frame waits
    private void Items(LVal code, LEnv e, int i, LVal[] vals) {
        for (; i < code.Count; i++) {
            var x = code[i];
            if (x.IsSExpr) {
                Wait(Frame.Do.Call, code, e, i, vals);
                Next(x, e);
                return;
            }
            if (!Item(code, e, i, vals, x.Eval(e))) return;
        }
        Apply(vals[0], vals[1..], e);
    }

    // The i'th item's value: whether the call goes on to the next (if not, what's next is settled)
    private bool Item(LVal code, LEnv e, int i, LVal[] vals, LVal v) {
        if (i == 0) {
            if (!v.IsFun) {
                if (v.IsErr || code.Count == 1) { Done(v); return false; }
                if (v.IsExit) { Done(LVal.EvalSExpr(e, code)!); return false; }
                if (!v.IsHash && !v.IsBuffer) {
                    Done(LVal.Err($"S-Expression starts with incorrect type. Got {LVal.LEName(v.ValType)}, Expected {LVal.LEName(LVal.LE.FUN)}."));
                    return false;
                }
            }
            else if (v.IsSpecial) { Special(v, code, e); return false; }
            else if (v.IsFexpr) {
                var args = new LVal[code.Count - 1];
                for (int k = 0; k < args.Length; k++) args[k] = code[k + 1].ScopedIn(e);
                Apply(v, args, e);
                return false;
            }
        }
        else if (v.IsErr && !(vals[0].IsFun && (vals[0].TakesErrors || vals[0].Fn!.Rest != null))) { Done(v); return false; }
        vals[i] = v;
        return true;
    }

    // f called with values
    private void Apply(LVal f, LVal[] args, LEnv e) {
        if (f.IsHash) {
            if (args[0].IsErr) { Done(args[0]); return; }
            var value = f.HashValue!.Get(args[0]);
            if (value.IsFun) Apply(LVal.Method(value, f), args[1..], e);
            else if (!value.IsErr && args.Length > 1) Done(LVal.Err($"{args[0].ToStr()} isn't a method: its value isn't a function"));
            else Done(value);
            return;
        }
        if (f.IsBuffer) {
            Done(args.Length > 1 ? LVal.Err("A buffer is called with an index: (b i)") : Builtins.BufferGet(f, args[0]));
            return;
        }
        if (!f.IsFun) { Done(Builtins.Apply(e, f, args)); return; }
        var fi = f.Fn!;
        if (fi.BuiltinVal != null) {
            if (fi.Bound != null) args = fi.Bound.Concat(args).ToArray();
            if (fi.Rest != null && args.Length == 1) {
                Push(fi.Rest, LVal.NIL());
                Done(args[0]);
            }
            else if (fi.BuiltinVal == Builtins.PauseFn && args.Length == 1 && args[0].IsFun) Pause(args[0], e);
            else if (!OverList(f, args, e)) {
                if (fi.Bound != null) (f = f.Copy()).Bound = null;
                Done(LVal.ApplyBuiltin(e, f, args.ToList()));
            }
            return;
        }
        var v = LVal.BindArgs(f, args.ToList(), out var scope);
        if (v != null) Done(v);
        else Call(fi.Body!, scope);
    }

    // The steps up to the nearest prompt taken off, and f called with them as a function
    private void Pause(LVal f, LEnv e) {
        var frames = new List<Frame>();
        var k = _k;
        for (; k != null && k.What != Frame.Do.Prompt; k = k.Next) frames.Add(k.Onto(null));
        if (k == null) { Done(LVal.Err(Builtins.NoPrompt)); return; }
        _k = k.Next;
        Apply(f, new[] { Builtins.RestOf(frames.ToArray()) }, e);
    }

    // The built-ins that call a function with each of a list's items, so that it can pause in them: Vals the function, the
    // list and what's come of it so far, I how many items are done (foldr's from the end)
    internal static readonly HashSet<string> Overs = new() { "map", "filter", "foldl", "foldr", "any?", "all?", "find", "count" };
    private bool OverList(LVal f, LVal[] args, LEnv e) {
        var fi = f.Fn!;
        if (fi.BuiltinName == null || !Overs.Contains(fi.BuiltinName) || args.Length != fi.MinArgs || !args[0].IsFun || !args[^1].IsQExpr) return false;
        Over(LVal.Qexpr(new LList(1) { LVal.Sym(fi.BuiltinName) }), e, 0, args[0], args[^1],
            args.Length == 3 ? args[1] : fi.BuiltinName == "count" ? LVal.Number(0) : LVal.NIL());
        return true;
    }
    private void Over(LVal code, LEnv e, int i, LVal f, LVal l, LVal acc) {
        var name = code[0].SymVal;
        if (i == l.Count) {
            if (name is "map" or "filter" && acc.Count > 1) {
                var all = new LList(acc.Count);
                for (int k = acc.Count - 1; k >= 0; k--) all.Add(acc[k]);
                acc = LVal.Qexpr(all);
            }
            Done(name == "all?" ? LVal.T() : name is "any?" or "find" ? LVal.NIL() : acc);
            return;
        }
        Wait(Frame.Do.Over, code, e, i, new[] { f, l, acc });
        Apply(f, name == "foldl" ? new[] { acc, l[i] } : name == "foldr" ? new[] { l[l.Count - 1 - i], acc } : new[] { l[i] }, e);
    }
    private void OverStep(Frame s, LVal v) {
        var (f, l, acc) = (s.Vals[0], s.Vals[1], s.Vals[2]);
        LVal With(LVal x) => LVal.Qexpr(acc.IsNIL ? new LList(1) { x } : acc.Cells!.Prepend(x));     // (the last first)
        if (v.IsErr) { Done(v); return; }
        switch (s.Code[0].SymVal) {
            case "map": acc = With(v); break;
            case "filter": if (!v.IsNIL) acc = With(l[s.I]); break;
            case "count": if (!v.IsNIL) acc = LVal.Number(acc.NumVal! + LVal.Number(1).NumVal!); break;
            case "any?": if (!v.IsNIL) { Done(LVal.T()); return; } break;
            case "all?": if (v.IsNIL) { Done(LVal.NIL()); return; } break;
            case "find": if (!v.IsNIL) { Done(l[s.I]); return; } break;
            default: acc = v; break;
        }
        Over(s.Code, s.Env, s.I + 1, f, l, acc);
    }

    // ---- The special forms

    private void Special(LVal f, LVal code, LEnv e) {
        var fi = f.Fn!;
        int n = code.Count - 1;
        if (n > fi.MaxArgs) { Done(LVal.TooMany(f, n)); return; }
        switch (fi.BuiltinName) {
            case "if" when n >= 2: Wait(Frame.Do.If, code, e, 1, None); Next(code[1], e); return;
            case "do": Body(code, e, 1); return;
            case "prompt":
                Wait(Frame.Do.Prompt, LVal.NIL(), e, 0, None);
                Body(code, e, 1);
                return;
            case "and": case "or":
                if (n == 0) { Done(fi.BuiltinName == "and" ? LVal.T() : LVal.NIL()); return; }
                Wait(fi.BuiltinName == "and" ? Frame.Do.And : Frame.Do.Or, code, e, 1, None);
                Next(code[1], e);
                return;
            case "while" when n >= 1: Wait(Frame.Do.While, code, e, 1, new[] { LVal.NIL() }); Run(code[1], e); return;
            case "let" when n >= 1: {
                var scope = new LEnv(e);
                if (n == 1) { Let(code, scope, 1); return; }
                if (!code[1].IsQExpr) { Done(LVal.Err("'let' expects a list of bindings first")); return; }
                Bindings(code, scope, 0);
                return;
            }
            case "each" when n >= 2: case "dotimes" when n >= 2: Loop(code, e, fi.BuiltinName == "each"); return;
            case "try" when n >= 1: Wait(Frame.Do.Try, code, e, 1, None); Run(code[1], e); return;
            case "<=>" when n >= 2:
                if (code.Cells!.Skip(2).Any(c => !c.IsQExpr)) break;        // (its error)
                Wait(Frame.Do.Ship, code, e, 1, None);
                Next(code[1], e);
                return;
            case "eval" when n == 1: Wait(Frame.Do.Eval, code, e, 1, None); Next(code[1], e); return;
            case "def": case "set": case "set!":
                if (n < 1) break;
                if (code[1].IsSExpr) { Wait(Frame.Do.Def, code, e, 1, new[] { LVal.Str(fi.BuiltinName) }); Next(code[1], e); }
                else Names(code, e, LVal.Str(fi.BuiltinName), code[1]);
                return;
        }
        Done(LVal.CallSpecial(e, f, code.Cells!.Skip(1)));      // (nothing in it to run, or its own error)
    }

    // The items from i on in turn, the last's value
    private void Body(LVal code, LEnv e, int i) {
        if (i >= code.Count) { Done(LVal.NIL()); return; }
        if (i < code.Count - 1) Wait(Frame.Do.Do, code, e, i, None);
        Next(code[i], e);
    }

    // let's bindings from the i'th on, and then its body; its items from i on
    private void Bindings(LVal code, LEnv scope, int i) {
        for (; i < code[1].Count; i++) {
            var b = code[1][i];
            if (!b.IsQExpr || b.Count < 1 || b.Count > 2 || !b[0].IsSym) { Done(LVal.Err("A 'let' binding is {name value}")); return; }
            if (b.Count == 2) {
                Wait(Frame.Do.Let, code, scope, i, None);
                Next(b[1], scope);
                return;
            }
            scope.Put(b[0].SymName, LVal.NIL());
        }
        Let(code, scope, 2);
    }
    private void Let(LVal code, LEnv scope, int i) {
        if (i < code.Count - 1) Wait(Frame.Do.LetBody, code, scope, i, None);
        Run(code[i], scope);
    }

    // each and dotimes: {name x} and a body, or a function and a list (a number and a function); Vals the list or the
    // number, the function or NIL, and how many are done
    private void Loop(LVal code, LEnv e, bool each) {
        var name = each ? "each" : "dotimes";
        var spec = code[1];
        if (spec.IsQExpr) {
            if (spec.Count != 2 || !spec[0].IsSym) { Done(LVal.Err($"'{name}' expects {{name value}} or a function first")); return; }
            spec = spec[1];
        }
        else if (code.Count != 3) { Done(LVal.Err(each ? "'each' expects a function and a list" : "'dotimes' expects a Number and a function")); return; }
        Wait(each ? Frame.Do.Each : Frame.Do.Dotimes, code, e, 1, None);
        Next(spec, e);
    }
    private void LoopFrom(Frame f, LVal v) {
        var each = f.What == Frame.Do.Each;
        var (code, e) = (f.Code, f.Env);
        if (v.IsErr) { Done(v); return; }
        var byName = code[1].IsQExpr;
        LVal over, call;
        var at = 0L;
        var item = f.I;             // (1: over what, or the function; 2: the other; 3 on: the body's, or the call's)
        if (item == 1 || item == 2) {
            var isFunction = !byName && item == (each ? 1 : 2);
            if (isFunction && !v.IsFun) {
                Done(LVal.Err(each ? "First 'each' parameter must be a function or {name list}" : "Second 'dotimes' parameter must be a function"));
                return;
            }
            if (!isFunction && each) {
                if (!v.IsQExpr && !v.IsStr) { Done(LVal.Err("'each' expects a list or a String")); return; }
            }
            if (!byName && item == 1) {
                Wait(f.What, code, e, 2, new[] { v });
                Next(code[2], e);
                return;
            }
            over = byName ? v : each ? v : f.Vals[0];
            call = byName ? LVal.NIL() : each ? f.Vals[0] : v;
            if (!each) {
                over = Builtins.Whole(over, "dotimes", "a count", out var count);
                if (over.IsErr) { Done(over); return; }
                over = LVal.Number(count);
            }
        }
        else {
            (over, call) = (f.Vals[0], f.Vals[1]);
            f.Vals[2].IsSmallInt(out at);
            if (byName && item < code.Count) {
                Wait(f.What, code, e, item + 1, f.Vals);
                Run(code[item], e);
                return;
            }
            at++;
            if (byName) e = e.Parent!;
        }
        if (each ? at >= (over.IsStr ? over.StrVal.Length : over.Count) : over.NumVal!.CompareTo(LVal.Number(at).NumVal!) <= 0) {
            Done(LVal.NIL());
            return;
        }
        var x = !each ? LVal.Number(at) : over.IsStr ? LVal.Char(over.StrVal[(int)at]) : over[(int)at];
        var vals = new[] { over, call, LVal.Number(at) };
        if (!byName) {
            Wait(f.What, code, e, 3, vals);
            Apply(call, new[] { x }, e);
            return;
        }
        var scope = new LEnv(e);
        scope.Put(code[1][0].SymName, x);
        Wait(f.What, code, scope, 3, vals);
        Run(code[2], scope);
    }

    // def, set and set!: the names, and their values from the first on, each bound as it comes (an error too, as the
    // forms have it); Vals the form's name and the names
    private void Names(LVal code, LEnv e, LVal form, LVal syms) {
        int n = code.Count - 2;
        if (syms.IsErr) Done(syms);
        else if (syms.IsSym && code[1].IsSym) {
            if (n != 1) Done(LVal.Err($"'{form.StrVal}' passed too many arguments or symbols.  Expected 1, got {n}"));
            else Values(code, e, form, LVal.Qexpr(new LList(1) { syms }), 0);
        }
        else if (!syms.IsQExpr || syms.Cells!.Any(s => !s.IsSym)) Done(LVal.Err($"'{form.StrVal}' cannot define non-symbols"));
        else if (syms.Count != n) Done(LVal.Err($"'{form.StrVal}' passed too many arguments or symbols.  Expected {syms.Count}, got {n}"));
        else Values(code, e, form, syms, 0);
    }
    private void Values(LVal code, LEnv e, LVal form, LVal syms, int i) {
        if (i >= syms.Count) { Done(LVal.NIL()); return; }
        Wait(Frame.Do.Def, code, e, i + 2, new[] { form, syms });
        Next(code[i + 2], e);
    }

    // v, the value a frame waited for
    private void Step(Frame f, LVal v) {
        var (code, e, i) = (f.Code, f.Env, f.I);
        switch (f.What) {
            case Frame.Do.Prompt: Done(v); return;
            case Frame.Do.Call: {
                var vals = (LVal[])f.Vals.Clone();
                if (Item(code, e, i, vals, v)) Items(code, e, i + 1, vals);
                return;
            }
            case Frame.Do.If:
                if (v.IsErr) Done(v);
                else if (!v.IsNIL) Next(code[2], e);
                else if (code.Count == 3) Done(LVal.NIL());
                else Next(code[3], e);
                return;
            case Frame.Do.Do:
                if (v.IsErr) Done(v);
                else Body(code, e, i + 1);
                return;
            case Frame.Do.And:
            case Frame.Do.Or:
                if (v.IsErr || v.IsNIL == (f.What == Frame.Do.And) || i == code.Count - 1) { Done(v); return; }
                Wait(f.What, code, e, i + 1, None);
                Next(code[i + 1], e);
                return;
            case Frame.Do.While: {
                if (v.IsErr) { Done(v); return; }
                if (i == 1 && v.IsNIL) { Done(f.Vals[0]); return; }
                var next = i == code.Count - 1 ? 1 : i + 1;
                Wait(Frame.Do.While, code, e, next, i == 1 ? f.Vals : new[] { v });
                Run(code[next], e);
                return;
            }
            case Frame.Do.Let:
                if (v.IsErr) { Done(v); return; }
                e.Put(code[1][i][0].SymName, v);
                Bindings(code, e, i + 1);
                return;
            case Frame.Do.LetBody:
                if (v.IsErr) Done(v);
                else Let(code, e, i + 1);
                return;
            case Frame.Do.Each:
            case Frame.Do.Dotimes: LoopFrom(f, v); return;
            case Frame.Do.Over: OverStep(f, v); return;
            case Frame.Do.Try: {
                if (!v.IsErr || code.Count == 2) { Done(v.IsErr ? LVal.NIL() : v); return; }
                var h = new LEnv(e);
                h.Put("&err", LVal.Str(v.ErrVal));
                h.Put("&code", v.ErrCode != null ? LVal.Atom(v.ErrCode) : LVal.NIL());
                Wait(Frame.Do.Handler, code, h, 2, new[] { LVal.Str(v.ErrVal) });
                Run(code[2], h);
                return;
            }
            case Frame.Do.Handler:
                if (v.IsFun) Apply(v, new[] { f.Vals[0] }, e);
                else Done(v);
                return;
            case Frame.Do.Ship: {
                if (v.IsErr) { Done(v); return; }
                var clause = Builtins.ShipClause(v, code.Cells!.Skip(2).ToList(), out var x);
                if (clause != null) Next(clause, e);
                else Done(x);
                return;
            }
            case Frame.Do.Eval:
                if (v.IsErr) Done(v);
                else if (v.IsQExpr || v.IsSExpr || v.IsSym) {
                    if (v.IsQExpr) Run(v, e);
                    else Next(v, v.ScopeFor(e));
                }
                else Done(v);
                return;
            case Frame.Do.Def: {
                if (i == 1) { Names(code, e, f.Vals[0], v); return; }
                var r = Builtins.Bind(e, f.Vals[0].StrVal, f.Vals[1][i - 2].SymName, v);
                if (r.IsErr) Done(r);
                else Values(code, e, f.Vals[0], f.Vals[1], i - 1);
                return;
            }
        }
    }
}

public partial class Builtins {
    public static LEnv Home = null!;            // (the program's global scope: the built-ins' own)
    internal const string NoPrompt = "'pause': there's no prompt round it, or a built-in is calling the function it's in";
    internal static readonly Func<LEnv, LVal, LVal> PauseFn = (e, a) =>
        LVal.Err(a[0].IsFun ? NoPrompt : "'pause' expects a function");

    private static LVal PromptForm(LEnv e, LVal a) => Machine.Prompt(e, a);

    // The rest of a run as a function
    internal static LVal RestOf(Frame[] frames) {
        var f = LVal.Builtin((e, a) => Machine.Resume(frames, a[0]));
        f.BuiltinName = "rest";
        (f.MinArgs, f.MaxArgs, f.TakesErrors) = (1, 1, true);       // (given an error, it's an error there)
        f.Fn!.Rest = frames;
        return f;
    }
}
