# danlang: the reference

This is danlang's specification: what every implementation (the C# interpreter here, and hylang on the Hydra-16)
must do.  The regression suite, `tests/regress/`, is its executable form: where this text and the suite disagree, one
of them has a bug.  Where the two implementations may differ (the machine's limits, its paths), the last section says
so.

Notation: `(name x y [z])` takes `x` and `y`, and `z` if it's given; `x...` is any number of them.

## 1. Reading

**Text is bytes.**  A character is a byte, 0-255; a string is bytes.  Source files, the console and every file are
read and written as bytes, so UTF-8 text is its bytes (`(len "ÃÂ©")` is 2).  Outside a string or a comment, only ASCII
is allowed.  A space is ASCII's (space, tab, LF, VT, FF, CR); a control character is one below 32, or 127.

| Form | Is |
| --- | --- |
| `; text` | A comment, to the line's end |
| `(a b c)` | An S-expression: evaluated, a call of `a` |
| `{a b c}` | A Q-expression: a list, as it's written (data, or code for `eval`) |
| `[a b c]` | `(list a b c)`: a list of the values; `[]` is NIL |
| `"text"` | A string, with escapes `\n \t \r \0 \a \b \f \v \e \\ \" \xHH` (one or two hex digits); a line's end inside one is an error |
| `"""text"""` | A here string: opened and closed by the same odd number of quotes, its text as it is (escapes not read); a line's end in it is LF |
| `\x` | A character: the character itself, or one of the names below; a bracket too (`\(`, `\]`) |
| `:name` | An atom (its name in lower case) |
| `name` | A symbol (its name in lower case: names are case-insensitive) |
| `T`, `NIL` | True, and the empty list (false) |
| `exit` | The exit value: `(exit n)` ends the program with status `n` |
| `$name` | `(env "name")`: the environment's variable, its name's case kept; NIL if there's none |
| `P(...)`, `P{...}` | A prefix: see below |

**Character names** (case and `-` ignored): `space` `sp`; `tab`; `linefeed` `newline` `lf` `nl`; `return`
`carriagereturn` `cr`; `formfeed` `ff`; `verticaltab` `vtab` `vt` `verticalspace` `vspace` `vs`; `bell`; `backspace`
`bksp`; `null`; `backslash` `bslash` `bs`; `backtick` `btick` `bt`; `quote` `doublequote`; `tick` `singlequote`;
`lparen` `leftparen` `lp`; `rparen` `rightparen` `rp`; `lbrace` `leftcurly` `lcurly` `lc`; `rbrace` `rightcurly`
`rcurly` `rc`; `lbracket` `leftbracket` `lb`; `rbracket` `rightbracket` `rb`; `slash` `sl`; `tilde`; `bang`
`warning` `exclaim` `exclamation` `exclamationpoint`; `at`; `poundsign` `pound` `hash`; `dollarsign` `dollar`
`dollars` `ds`; `percentsign` `percent` `mod` `modulo` `modulus` `pc`; `caret` `uparrow`; `amp` `and` `ampersand`;
`pipe` `or` `vbar` `verticalbar` `vb`; `star` `splat` `mult` `st`; `gt` `greater` `greaterthan`; `lt` `less`
`lessthan`; `comma`; `colon`; `semicolon` `semi` `sc`; `dot` `period` `point`; `qmark` `question` `questionmark`
`qm`; `underbar` `ub` `underscore`; `minus` `hyphen` `dash` `sub` `subtract`; `plus` `add`; `escape` `esc`;
`delete` `del`.  A character with a name prints by one of them: `\backslash` `\backtick` `\bell` `\backspace` `\lf`
`\ff` `\null` `\quote` `\cr` `\rparen` `\lparen` `\rcurly` `\lcurly` `\rbracket` `\lbracket` `\slash` `\space` `\tab`
`\tick` `\tilde` `\vtab` `\bang` `\at` `\hash` `\dollar` `\percent` `\caret` `\amp` `\pipe` `\star` `\gt` `\lt`
`\comma` `\colon` `\semicolon` `\dot` `\qmark` `\underbar` `\minus` `\plus` `\escape` `\delete`; any other as itself
(`\a`).

**The shorthand.**  A prefix right before `(` or `{` is the function it names, put first, as a C-style call:
`?(c a b)` is `(if c a b)`, and `?{c a b}` is `{if c a b}` (a function's body).

| Prefix | Function |
| --- | --- |
| `?` | `if` |
| `=` | `set` |
| `:` | `def` |
| `#` | `hash-create` |
| `@` | `fn` |
| `.` | `unpack` |
| `~` | `format` |

**Numbers.**  `_` is ignored in a number (`1_000_000`).

| Form | Is |
| --- | --- |
| `42`, `-7`, `+5` | An integer, of any size |
| `3.25` | A fixed decimal, with the places written (a digit before the point: `.5` isn't a number) |
| `720/84` | A rational, in lowest terms (`60/7`); an integer when it's whole; both parts integers, in any base; `1/0` is a reader error |
| `#xFF`, `#b101` ... | A named base: `#` and its letter (below), then its digits, a `.` and more for a fraction |
| `#16rFF` | A radix of 2 to 80, its digits `0-9`, `A-Z`, `a-z`, then ``-=+`~!@#$%^&*,;:|?`` (case matters past 36) |
| `#[01]101` | Digits of its own, in order from zero (2 to 80 of them, each once) |
| `#<x...`, `#>x...` | The digits least first, or most first |
| `#=...` | Balanced (a radix or digits of its own): the middle digit is zero |
| `#+...`, `#-...` | A positive base, or a negative one |
| `-#x10` | A sign before `#` |
| `1+2i`, `0.5-1/3i`, `2i` | A complex number: a real part, `+` or `-`, an imaginary part and `i`; or an imaginary part and `i` (`i` alone is a name, `1i` the number) |

A fraction in base 10 is a fixed decimal; in any other base, a rational.  The named bases (balanced and
least-digit-first ones first): `c` `-0+`, `e` `=-0+#`, `g` `~=-0+#*`, `i` `UON`, `j` `WUONM`, `m` `DanielStphrus`
(negative); `b` binary, `t` 3, `q` 4, `v` 5, `f` 6, `s` 7, `o` 8, `n` 9, `d` 10, `x` 16, `z` 36; balanced, most
digit first: `k` (27: `ZYX...N0AB...M`), `y` (53: `zy...a0AB...Z`).  A word that starts like a number and isn't one
is a symbol (`1+`, `1/x`, `1+i`).

**The base.**  `(base "x")` sets the base numbers are shown and read in, everywhere, all the time: what `print`,
`repr`, `to-str` and `format`'s `{}` write, what `val` and `read` read, and a program's own text, from the next
expression read (`load` reads a file an expression at a time, each run before the next is read).  A base is a base
string, as `to-str` takes one: `"x"`, `"16r"`, `"c"`, `"<x"`, `"=16r"`, `"[01]"` ...; one that starts with `#` shows
its prefix as a number is written (`"#x"`: `#xFF`; `"x"`: `FF`).  Decimal at the start (`"d"`).  In a program's text
a bare number starts with a digit `0`-`9`, so that names stay names (in hexadecimal `0FF` is a number, `FF` a name);
a base whose digits aren't those (`c`, `i`, `m` ...) is written with its `#` there.  A number with a `#` of its own
is read in its own base whatever the base is (`#d10` is ten).  In another base than decimal a fraction or a fixed
decimal is written with a radix point when it ends in that base (`0.5` in binary `0.1`), else as a fraction
(`0.1` in hexadecimal `1/A`), and a complex number as its parts in it (in a base whose digits include `+`, `-` or
`i`, in decimal, each part with `#d`); `save` writes a number with its prefix, so it reads back in any base.

**Reader errors.**  An unclosed or wrongly closed bracket (`(1 2]`), an unknown escape or character name, a line's
end in a plain string, a control character, non-ASCII outside a string (in a word too: `a\x01b`), `1/0`, `$(`, and a
name or number right against an opening bracket (`f(x)`, `<(h k)`, `x[1]`, `+#(a)`: a prefix is a word's first
character).  At the REPL, an unclosed bracket or here string asks for another line (the open closers shown,
innermost last: `\t}) <`), the lines so far read again with it; an error ends the expression at once; the input's
end in one is the error `missing }`.

## 2. Values

| `type-of` | Values |
| --- | --- |
| `:number` | Integers, fixed decimals, rationals, complex numbers |
| `:char` | Characters |
| `:string` | Strings |
| `:atom` | Atoms (`:x`) |
| `:symbol` | Symbols (a list's items as written, `gensym`'s, `to-sym`'s) |
| `:list` | Q-expressions, NIL too |
| `:sexpr` | S-expressions (an fexpr's arguments, `read`'s items) |
| `:t` | T |
| `:function` | Functions and built-ins, partially applied ones too |
| `:hash` | Hashes |
| `:buffer` | Buffers (bytes, changed in place) |
| `:stream` | Streams |
| `:error` | Errors |
| `:exit` | `exit` |

**Truth.**  NIL (the empty list, `{}`, `()`) is false; everything else is true.  The tests give T or NIL.

**Sharing.**  A hash or a buffer is changed in place (`hash-put`, `buffer-put` ...), so it's one value wherever it's
been given or kept.  Any other value is never changed: a built-in makes a new one (`tail`, `+`, `reverse` ...), so a
value can be kept and given anywhere and stays what it was.

**Numbers.**  A sum, difference or product is complex if either number is; else rational if either is; else
fixed if either is; else an integer.  A quotient is exact: a rational, or an integer when it's whole (complex if
either is).  A rational whose denominator is 1 is an integer, and a complex number whose imaginary part is 0 is real.
A fixed decimal keeps its places (`(+ 0.5 0.25)` is `0.75`) and prints without zeros at its end (`3`, not `3.0`).

**Equality** (`eq`): numbers by value whatever their kinds (`(eq 1 1.0)`, `(eq 1/2 0.5)`); characters, strings,
atoms and symbols by their text (a character isn't a string); lists item by item, and a Q-expression isn't an
S-expression; T is T; hashes by their entries' keys and values; buffers by their bytes; a stream is itself; functions by their formals
and body, built-ins by which and the values given them; errors by their messages.  Values of different kinds aren't equal.

**Order** (`cmp`, `<`, `>`, `sort`): by kind first, in this order: numbers, characters, strings, atoms, symbols,
Q-expressions, S-expressions, T, functions, hashes, buffers, streams, errors; then by value: numbers by value (a complex
number by its real part, then its imaginary), characters, strings and buffers by their bytes, atoms and symbols by name, lists item by
item (one that's the start of another first).  Equal values are in the same place.

**Printing.**  Two forms: as `print` shows a value (display) and as the REPL does (`repr`).  They differ only for
strings and characters.

| Value | `repr` | `print` |
| --- | --- | --- |
| A string | `"a\nb"`, escaped so it reads back (`\0 \a \b \f \n \r \t \v \e \\ \"`, other control characters `\xHH`; bytes past ASCII as they are) | Its text |
| A character | `\a`, `\space` | The character |
| A number | `42`, `1.5`, `7/2`, `1+2i`, `1i` | The same |
| An atom, a symbol | `:a`, `a` | The same |
| A list | `{1 "a" \b}`, `(+ 1 2)`; empty, `NIL` | Items in `repr` form |
| A function | `<function>(fn {x} {* x 2})` | The same |
| A built-in | `<function>(+)`; partially applied, `<function>(eq 1)` | The same |
| A hash | `<hash>{{:a 1 :tag} :hashtag}` | The same |
| A buffer | `<buffer>{0 1 255}` | The same |
| A stream, T, exit | `<stream>`, `T`, `exit` | The same |
| An error | `Error: message` | The same |

## 3. Evaluation

* **A symbol** is its value, from the innermost scope out (lexical scope); unbound, it's the error `Unbound
  Symbol 'name'`.  **A number, string, character, atom, T, hash, buffer, stream or error** is itself.
* **A Q-expression** is itself, remembering the scope it's evaluated in (one that already remembers one keeps it),
  where `eval` runs it.
* **An S-expression** is a call.  `()` is NIL.  Its first item is evaluated: a function or built-in is called with
  the rest; a hash or a buffer is called (below); `(x)` of anything else is `x`; anything else with arguments is an
  error.
* **A hash called**, `(h key arg...)`: the value at `key` (evaluated).  A function there is a method: it's applied to
  the arguments that follow with `&0` the hash (through which its private entries are had), as any function is: with
  fewer than its formals, it's partially applied.  Any other value is the value, and arguments after it are an error.
* **A buffer called**, `(b i)`: its byte `i` (evaluated: an index, from 0), as `buffer-get` has it.  Anything after
  the index is an error.

**Functions.**  `(fn {formals} {body})` makes a function; its body runs in a new scope of its own whose parent is
the scope the function was made in, so closures keep their variables.

* Its arguments are evaluated left to right; the first error stops them, and is the call's value (the function
  isn't run).
* Given fewer arguments than formals, it's partially applied: a function with those bound, waiting for the rest.
* The arguments past its formals are `&1`, `&2` ... (the first extra is `&1`) and `&_`, a list of them (NIL for
  none).  Given more arguments than formals is an error (`The function takes 1 argument, not 2`), unless its body
  names `&_` or `&N`.
* An fexpr, `(fexpr {formals} {body})`, gets its arguments as they're written, each remembering the caller's scope;
  `(eval x)` evaluates one there.  An fexpr gets errors as values.

**Built-ins** have the arguments they need and the most they take (section 4).  Given fewer, an ordinary built-in is
partially applied (`((eq 1) 1)` is T); given more, it's an error (`'len' takes 1 argument, not 2`).  An ordinary
built-in's arguments are evaluated first, and the first error is the call's value, but `error?`, `type-of`,
`error-message`, `error-code`, `repr`, `print`, `write`, `print-to`, `write-to` and the type tests take errors as
values.  **Special forms**
take their arguments as they're written and are never partially applied: `def`, `set`, `set!`, `let`, `do`, `eval`,
`if`, `and`, `or`, `while`, `each`, `dotimes`, `try`, `<=>`, `output-of`, `defined?`, `expr?`, `prompt`.

**Tail calls.**  A call in tail position takes its caller's place: a function body's last expression, and through
`if`'s branches, `do`'s last, `let`'s last, `eval` and a method.  So a tail-recursive loop runs in constant space.
Other calls nest only so deep (section 6); deeper is the error `Too deep: more than N calls nested`.

**Scope.**  `(def {x y} 1 2)` binds in the global scope; `(set {x} v)` (`=(x v)`) in the current one; `(set! {x} v)`
changes the nearest binding of `x` (unbound: an error).  The names may be one symbol, a list of them, or an
S-expression that evaluates to a list of them; a value for each; anything else is the error `'def' cannot define
non-symbols`.  Each is NIL.

**Errors are values.**  `(error message [code])` makes one; it stops whatever it reaches: a call it's an argument
of, `do`, `let`, `and`, `or`, the loops.  A failure of the system's is its text after the name it's about (`x: not
found`) and its code (`:noent` ...: section 4's system list).  `(try x [handler])` catches one.

**Ctrl-C** stops what's running: at the next call or loop step it's the error `interrupted` (`:intr`), which `try`
can catch; at the prompt it gives up the line.  `(on-note f)` gives it to a function instead, which says whether to
go on (section 4).

**`(exit n)`** ends the program, its status `n` (`exit` alone, at the REPL, ends it).

## 4. The built-ins

Each takes what its form shows; fewer is partial application (but a special form's), more an error.  A count or an
index is a whole number (`2.0` and `4/2` are too); an index outside a list or string is an error; a count past its
end takes what there is; a negative count is an error.

### Definitions and functions

| Built-in | Value |
| --- | --- |
| `(fn {formals} {body})` | A function (section 3); its formals a list of symbols and its body a list, or an error as it's made |
| `(fexpr {formals} {body})` | A function whose arguments come as they're written |
| `(fun {name formals...} {body})` | NIL: `name` defined globally as `(fn {formals...} {body})` |
| `(def names values...)`, `(set ...)`, `(set! ...)` | NIL; special (section 3) |
| `(let {{name value} ...} body...)`, `(let body)` | The last body expression's value, in a scope of its own; the bindings made in turn, each value evaluated there (`{name}` alone is NIL).  A body expression written as a Q-expression is run as code; anything else is evaluated (a name is its value, a list too).  Special; the last in tail position |
| `(do x...)` | The last value (NIL for none); the first error stops it.  Special; the last in tail position |
| `(gensym [prefix])` | A new symbol: `g__1`, `g__2` ..., or `prefix__N` |

### Control

| Built-in | Value |
| --- | --- |
| `(if test then [else])` | `then`'s value if `test` isn't NIL, else `else`'s (NIL if none).  A branch written as a Q-expression is that data, not run.  Special; the branch in tail position |
| `(and x...)` | The first NIL (the rest not evaluated), or the last value; T for none.  An error stops it.  Special |
| `(or x...)` | The first value that isn't NIL (the rest not evaluated), or NIL.  An error stops it.  Special |
| `(<=> n case...)` | `n` a number (as `cmp` gives); each case `{test value}`, the last maybe `{value}` alone: the first whose test is true of `n` (`=`, `<>`, `>`, `<`, `>=` or `=>`, `<=` or `=<`, against 0), its value evaluated; NIL if none.  At least one case.  Special |
| `(while test body...)` | Runs the body while `test` isn't NIL; the last body value, or NIL.  `test` and each body expression: a Q-expression is run as code (in its scope), anything else evaluated.  Special |
| `(each f list)`, `(each {x list} body...)` | NIL: `f` called with each item, or each character of a string; or the body run with `x` each of them (in a scope of its own; a Q-expression run as code).  Special |
| `(dotimes n f)`, `(dotimes {i n} body...)` | NIL: as `each`, over `0` to `n-1` (`n` a count).  Special |
| `(try x [handler])` | `x`'s value, or if it's an error, NIL, or the handler's: evaluated with `&err` the message and `&code` the code (or NIL); a handler that's a function is called with the message.  A Q-expression is run as code.  Special |
| `(error message [code])` | An error: the message as `print` shows it; the code an atom |
| `(error-message x)` | An error's message; NIL for anything else |
| `(error-code x)` | An error's code (an atom); NIL if it has none, or for anything else |

### Continuations

A run can be stopped part-way, and gone on with later: at once, when an answer has come, or in another program.

| Built-in | Value |
| --- | --- |
| `(prompt x...)` | The last value, as `do`'s (NIL for none; the first error stops it), unless a `pause` in it stops it.  Special |
| `(pause f)` | The run is stopped here, and `f` is called with the rest of it, up to the `prompt`: `f`'s value is the `prompt`'s |

**The rest of a run** is a function of one value.  `(k v)` goes on from the `pause`, whose value there is `v`, to the
end of the `prompt`; its value is the run's, or the next `pause`'s `f`'s.

* It can be kept, and called any number of times, each going on from the same place: `(prompt (+ 1 (pause (fn {k} {+ (k
  10) (k 20)}))))` is 32.  Not called, the run is given up: `(prompt (+ 1 (pause (fn {k} {:stopped}))))` is `:stopped`.
* `(k (error "lost"))` is that error at the `pause`, for a `try` round it to catch.
* The run's variables are its own, as a function's are, so one going-on sees what another's `set!` has changed.  (One
  that's been frozen, below, has them as they were then.)
* A `pause` can be anywhere in the run: in calls of calls, a special form, or a function given to `map`, `filter`,
  `foldl`, `foldr`, `any?`, `all?`, `find` or `count`.  In a function another built-in calls (`sort`'s `less`), or with
  no `prompt` round it, it's the error `'pause': there's no prompt round it, or a built-in is calling the function it's
  in`.

What's in a `prompt` runs a few times slower than what isn't, and nests much deeper (section 6).

### Evaluation and lists

| Built-in | Value |
| --- | --- |
| `(eval x)` | A Q-expression run as code, in the scope it remembers; an S-expression or a symbol (an fexpr's argument) evaluated in its scope; anything else itself.  Special; in tail position |
| `(list x...)` | A list of the values (`[x...]`) |
| `(head l)`, `(end l)` | A list of the first item, or the last; an empty list is an error |
| `(tail l)`, `(init l)` | All but the first item, or all but the last; an empty list is an error |
| `(join l...)` | The lists' items in one list (at least one, each a list) |
| `(len x)` | A list's items, a string's bytes, a hash's entries, a buffer's bytes |
| `(item-at l i)` | Item `i` (from 0), as it's written |
| `(subset l i [n])` | `n` items from `i` (to the end without `n`; `i` may be the length: NIL) |
| `(reverse x)` | A list's items, or a string's characters, the other way round |
| `(range to)`, `(range from to [step])` | The numbers from `from` (0) up to, not including, `to`, by `step` (1); down, with a negative step; numbers of any real kind; a step of 0 is an error |
| `(sort l [less])` | The items in order (stable): by `cmp`, or by `less`, a function of two that's true when the first goes first |

### Numbers

| Built-in | Value |
| --- | --- |
| `(+ x...)` | The sum (0 for none); or, the first a string or character, the values as `print` shows them, joined (`(+ "n=" 5)` is `"n=5"`); anything else first: numbers only |
| `(- x...)` | `x` minus the rest; `(- x)` is its negation; 0 for none |
| `(* x...)` | The product; 1 for none |
| `(/ x...)` | `x` divided by the rest, exactly; `(/ x)` is 1/x; 1 for none; by zero, the error `Division by zero.` |
| `(rational.n x)`, `(rational.d x)` | A real number's numerator, or denominator, in lowest terms |
| `(to-rational x)` | A real number as a rational (an integer when it's whole) |
| `(to-fixed x [places])` | A real number as a fixed decimal of `places` (10, 0 to 10000) places, cut short |
| `(truncate x)` | A real number's integer part (toward zero) |
| `(complex re im)` | A complex number of two real numbers (a real number when `im` is 0) |
| `(random n)` | An integer from 0 up to, not including, `n` (an integer, 1 or more) |
| `(fib n)` | The `n`th Fibonacci number (`n` 0 or more) |
| `(base)`, `(base b)` | The base numbers are shown and read in (a base string: `"d"` at the start); `b` makes it the base, and the one before it is the value (to put back).  Section 1, "The base" |
| `(number-bytes x)`, `(bytes-number l)` | A number in the Hydra-16's stored format, its bytes (a list); the number bytes (a list or a buffer) hold, each number in its one form (an error otherwise).  A tag byte, then what it says: an integer of -64 to 63 the tag itself; `$80`-`$8F` or `$90`-`$9F` and a magnitude of 1 to 16 bytes, least first (positive or negative); `$A0` or `$A1`, a length (17-255) and the magnitude; a fixed decimal `$B0`+places (0-15), or `$C0` and its places in two bytes, then its digits, an integer; a rational `$C1`, its numerator, its denominator; a complex number `$C2`, its real part, its imaginary part |
| `(val s)` | The number a string is written as (spaces around it allowed); not one, an error |
| `(sqrt x)`, `(exp x)`, `(log x)` | The square root, e to the `x`, the natural logarithm; a negative number's square root or logarithm is complex (`(sqrt -4)` is `2i`), `(log 0)` an error.  Of a complex number, the principal value (the root whose real part is above 0, the logarithm whose angle is above -pi and at most pi): `(sqrt 3+4i)` is `2+1i` |
| `(sin x)`, `(cos x)`, `(tan x)`, `(atan x)` | The circle's functions, in radians; of a complex number, by cosh and sinh (`(sin 1i)` is `1.17520119364i`), `atan`'s principal value (odd: `(atan -x)` is `-(atan x)`), `(atan 1i)` and `(atan -1i)` errors |
| `(pi)` | Pi |
| `(pow x y)` | `x` to the power `y`: a whole `y` exactly, as the products are (any `x`; `(pow 2 -2)` is `1/4`); else `x` real and 0 or more, exact when the root is rational (`(pow 8 1/3)` is 2, `(pow 0.25 0.5)` 0.5); else (a negative `x`, or a complex `x` or `y`) the principal value, `exp` of `y` times `log x`: `(pow -8 1/3)` is `1+1.73205080757i`, `(pow -4 1/2)` `2i`, `(pow 1i 1i)` the real `0.207879576351`.  0 to a complex power whose real part isn't above 0 is an error |
| `(digits)`, `(digits n)` | The precision of the math functions' answers when they aren't exact: 12 significant digits at the start; `n` (1 to 100) makes it the precision, and the one before it is the value.  Each function is exact when its answer is (a perfect square's root is the root, of `x`'s kind; `(exp 0)` is 1, `(log 1)` 0, `(sin 0)` 0), else a fixed decimal of that many significant digits, correctly rounded (`(pi)` is `3.14159265359`; `(exp 100)` `26881171418200000000000000000000000000000000`); a complex answer's each part so, a part that's exactly 0 known from the argument and given as 0 (`(log 0.6+0.8i)` has no real part).  `exp`'s argument, and a power's `y log x`, at most 20000 from 0 |

### Comparison and types

| Built-in | Value |
| --- | --- |
| `(eq x y)`, `(neq x y)` | Whether they're equal (section 2), or not |
| `(cmp x y)` | -1, 0 or 1, by the order (section 2) |
| `(< x y)`, `(> x y)` | By the order |
| `(type-of x)` | Its type's atom (section 2) |
| `(t? x)`, `(nil? x)`, `(num? x)`, `(int? x)`, `(fixed? x)`, `(rational? x)`, `(complex? x)`, `(atom? x)`, `(symbol? x)`, `(string? x)`, `(char? x)`, `(function? x)`, `(error? x)`, `(qexpr? x)`, `(sexpr? x)` | Whether it's one; NIL for anything else.  `nil?` is true of `()` too |
| `(defined? x)` | Whether the name, as it's written, is bound (T is); `&1`, `&_` ... in this call's scopes only; a list of names, all of them.  Special |
| `(expr? x)` | T when given an expression, NIL when given none.  Special |

### Strings and characters

| Built-in | Value |
| --- | --- |
| `(index-of s sub)`, `(last-index-of s sub)` | Where `sub` (a string or character) is first, or last, in `s`, or -1; for a list, where an equal item is |
| `(substring s i [n])` | `n` bytes from `i` (to the end without `n`; `i` may be the length: `""`) |
| `(char-at s i)` | The character at `i` |
| `(str-split s [sep])` | The pieces between the separators (a string, or a list of strings; default space, tab, LF, CR); empty ones kept |
| `(str-upper s)`, `(str-lower s)` | ASCII's letters changed; a character stays a character |
| `(str-trim s)` | Without the spaces (ASCII's) at its ends |
| `(str-replace s old new)` | Every `old` (not empty) replaced |
| `(str-join l [sep])` | The items as `print` shows them, `sep` between |
| `(str-chars s)` | Its characters, a list |
| `(str-pad-left s n [c])`, `(str-pad-right s n [c])` | `s` made `n` long with `c` (a space; a character or a string of one) before or after it; a longer `s` as it is |
| `(str-repeat s n)` | `s` `n` times |
| `(format text x...)` | The text with each `{}` the next value as `print` shows it, and each `{b}` the next value, a number, in the base `b` names (`{x}`, `{#b}`, `{c}`, `{16r}` ...); `{{` and `}}` a brace; too few values or too many is an error |
| `(char-code c)` | A character's code (or a string of one's), 0-255 |
| `(code-char n)` | The character with code `n`, 0-255 |
| `(alpha? c)`, `(digit? c)`, `(space? c)`, `(upper? c)`, `(lower? c)` | Whether a character is one, or every character of a string that isn't empty (ASCII's classes) |

### Conversion

| Built-in | Value |
| --- | --- |
| `(to-str x [base])` | As `print` shows it; a number in a base (`"x"`, `"#16r"`, `"c"`, `"[01]"`, with `<` `>` `=` `+` `-`), its prefix written when the base string starts with `#` (`"#x"`: `"#xFF"`; `"x"`: `"FF"`): a fraction or a fixed decimal with a radix point when it ends in that base (`"#b0.1"`), else a fraction (`"#x1/#x3"`); a complex number its parts in the base |
| `(repr x)` | As the REPL shows it |
| `(to-sym x)` | A symbol: of a symbol, an atom or a string (its text in lower case) |
| `(to-atom x)` | An atom: of an atom, a symbol, a string or a number (as it prints) |

### Input and output

| Built-in | Value |
| --- | --- |
| `(print x...)` | NIL: the values as `print` shows them, spaces between, LF after, to stdout |
| `(write x...)` | NIL: the same, no spaces, no LF |
| `(output-of x...)` | What the expressions printed to stdout, a string; an error, if one is one.  Special |
| `(read text)` | The expressions in the text, unevaluated, a list; a reader error is an error |
| `(load path...)` | Each file's expressions run at the top level in turn, each read as the one before it has run (so the base one sets holds for those after it); the last value.  A path is as it is, or with `.dl`; a bare name is also looked for in the library's folder.  An error is `file: message` |
| `(save x)`, `(save x path [mode])` | NIL: `x` as it would be read back, printed (a line, ending LF), or written to the file with LF (`:overwrite` or `:append`; an existing file without one is an error; its folder must be there, else `:noent`) |
| `(open path [mode])` | A stream on the file: `:read` (the default), `:write` (made, or emptied), `:append`, `:update` (read and written in place: it must be there, else `:noent`; nothing emptied); a directory is `:isdir` |
| `(close s)` | NIL; the console's streams can't be closed |
| `(read-line [s])` | A line without its LF (a CR before it dropped), from `s` or stdin; NIL at the end |
| `(read-byte [s])`, `(read-all [s])` | A byte (0-255), NIL at the end; or the rest, `""` at the end |
| `(seek s n)`, `(tell s)` | The position set (0 to the length), or the position |
| `(print-to s x...)`, `(write-to s x...)` | As `print` and `write`, to a stream |
| `stdin`, `stdout`, `stderr` | The console's streams |
| `args` | The program's file and its arguments, strings (NIL at the REPL) |

### Hashes

Keys are atoms, strings and integers; an entry has a key, a value and tags (atoms); the hash has tags too.  The
reserved tags: `:__locked` (no entries added or removed), `:__read-only` (nothing changed), `:__private` (an entry
only its methods reach), `:__not_nil` (an entry that can't be NIL).  Putting NIL takes an entry out.

| Built-in | Value |
| --- | --- |
| `(hash-create [entries])`, `#(entries)` | A hash: the entries a list of `{key value tag...}` (each value evaluated) and the hash's tags; a bad entry is an error |
| `(to# entries)`, `(from# h)` | A hash from such a list, or the list from a hash |
| `(hash-get h key)` | The value (NIL if none; NIL for a NIL hash); a private entry is an error |
| `(hash-put h entry...)` | The old value (NIL if none); an entry `{key value tag...}`, its value evaluated (`{tag}` alone: a tag on the hash); several: a list of them.  Anything else, or a non-atom tag, is an error |
| `(hash-remove h key)` | The entry taken out: its value, or NIL |
| `(hash-key? h key)`, `(hash-keys h)`, `(hash-values h)` | Whether it has the key; the keys; the values |
| `(hash-call h key x...)` | As `(h key x...)` (section 3) |
| `(hash-clone h [override...])` | A copy, each override put (a tag, an entry `{key value tag...}` with its value as it is, or a list of them), then the hash's own tags; a bad override is an error |
| `(hash-add-tag h tag...)` | A tag (an atom) on the hash, or `{key tag}` on an entry: whether it was new |
| `(hash-lock h [key...])`, `(hash-make-const h ...)`, `(hash-make-private h ...)`, `(hash-make-not-nil h ...)` | The reserved tags, on the hash or on the keys' entries |
| `(hash-tag? h tag)`, `(hash-locked? h [key])`, `(hash-private? h [key])`, `(hash-const? h [key])` | Whether the hash (or the entry) has it |

### Buffers

A buffer is bytes, changed in place (so it's shared, as a hash is: one value wherever it's been given or kept).  An
index is from 0; a count past the end takes what there is.  A byte is an integer, 0-255, or a character (its code);
anything else is an error, its code `:inval`.

| Built-in | Value |
| --- | --- |
| `(buffer n [fill])`, `(buffer s)`, `(buffer l)`, `(buffer b)` | A new buffer: `n` bytes, each `fill` (0); a string's bytes; a list's (each a byte); another buffer's, a copy |
| `(b i)`, `(buffer-get b i)` | Byte `i` |
| `(buffer-put b i byte)` | Its old byte: byte `i` set |
| `(buffer-fill b byte [i [n]])` | NIL: the bytes from `i` (0) on, `n` of them (to the end), set to `byte` |
| `(buffer-copy to at from [i [n]])` | NIL: `from`'s bytes from `i` (0) on, `n` of them (to its end), put in `to` from `at` (as many as fit); the two may be one buffer, the parts overlapping |
| `(buffer-cmp b at x [i [n]])` | -1, 0 or 1, as `cmp` orders strings: `b`'s bytes from `at` on (as many as there are, at most as many as `x`'s) against `x`'s, a buffer's or a string's, from `i` (0) on, `n` of them (to its end) |
| `(read-buffer s b [at [n]])` | Up to `n` bytes (to `b`'s end) read from the stream into `b` from `at` (0): how many; NIL at the stream's end |
| `(buffer? x)` | Whether it's a buffer |

`len`, `bytes` and `from-bytes` take a buffer too (its length, its bytes as a list, as a string), and `write-bytes` (all
of it, or a part).

### The library's built-ins

| Built-in | Value |
| --- | --- |
| `(not x)` | T for NIL, NIL for anything else |
| `(== x y)`, `(>= x y)`, `(<= x y)` | `eq`, and the order's |
| `(neg? x)`, `(pos? x)`, `(zero? x)`, `(one? x)` | Of a number |
| `(1+ x)`, `(1- x)`, `(abs x)` | Of a number; `abs` of a complex number is its modulus, its distance from 0 (`(abs 3-4i)` is 5) |
| `(cons x l)` | `x` and the list's items, a list |
| `(fst l)`, `(snd l)`, `(thd l)`, `(last l)`, `(nth i l)` | An item, as it's written |
| `(take n l)`, `(drop n l)` | The first `n` items, or all but them |
| `(elem? x l)`, `(in? x l)` | Whether an item is equal to `x` |
| `(map f l)`, `(filter f l)` | `f` of each item; or the items `f` is true of |
| `(foldl f z l)`, `(foldr f z l)` | `f` from the left `(f (f z a) b)`, or from the right `(f a (f b z))` |
| `(any? f l)`, `(all? f l)`, `(find f l)`, `(count f l)` | T at the first item `f` is true of, else NIL; NIL at the first it's false of, else T; that item, else NIL; how many it's true of |
| `(sum l)`, `(product l)` | `+` (from 0), `*` (from 1), over the items |
| `(min x...)`, `(max x...)` | The least, or most, by the order |

### The system

A failure is the system's error: the text after the name it's about, and its code: `:perm` not allowed, `:inval`
invalid argument, `:intr` interrupted, `:nomem` out of memory, `:noent` not found, `:exist` already exists, `:notdir`
not a directory, `:isdir` is a directory, `:notempty` directory not empty, `:nospc` disk full, `:rofs` read-only, `:io`
i/o error, `:noexec` not a program, `:eof` end of file, `:srch` no such task, `:child` no such child (and `:nosys`,
`:busy`, `:range`, `:nametoolong`, `:badf`; the network's `:refused` connection refused, `:timedout` timed out,
`:nohost` no such host).  An argument one can't take is the error saying so, its code `:inval`.  A path is a string (or
an atom's or symbol's name).

| Built-in | Value |
| --- | --- |
| `(read-file path)`, `(read-lines path)` | The file's bytes, a string; or its lines (LF or CR LF; a last one with no LF too) |
| `(write-file path x...)`, `(append-file path x...)` | NIL: the values as `print` shows them, joined, written, or added at its end |
| `(ls [path])`, `(dir [path])` | The names in a directory (`.`), sorted; or their stat records |
| `(stat path)` | A hash: `:name`, `:length`, `:dir` (T for a directory), `:mtime` (seconds since 2000-01-01) |
| `(exists? path)`, `(dir? path)`, `(file? path)` | Whether it's there, a directory, a file |
| `(mkdir path)`, `(remove path)` | NIL: a directory made (its parent must be there); a file or an empty directory removed |
| `(rename from to)`, `(copy-file from to)` | NIL |
| `(cd [path])`, `(cwd)` | NIL: the current directory changed (home); or it |
| `(glob pattern)` | The paths matching, sorted: rc's `*`, `?`, `[...]` (`a-z` ranges, `~` first: none of them) in each part |
| `(run prog arg...)` | The program's exit code, once it's done |
| `(sh line [input])`, `(sh-out line [input])` | A command line run by the shell, which has it as it is, its quotes too: its exit code; or its output, a string |
| `(spawn prog arg...)`, `(wait task)`, `(kill task)`, `(pid)` | A task started (its number); its exit code once it ends; NIL; this one's number |
| `(env [name])`, `(setenv name value)`, `(unsetenv name)` | A variable (NIL if none), or a hash of them all; NIL (a list is its items, spaces between) |
| `(time)`, `(date [t])`, `(date-parts [t])`, `(seconds-of y m d [h mi s])` | Seconds since 2000-01-01; `"YYYY-MM-DD hh:mm:ss"`; a hash of `:year` ... `:weekday`; a time's seconds |
| `(ticks)`, `(tick-rate)`, `(sleep secs)` | The clock's ticks (0-32767, 200 a second); 200; NIL after that long (a fraction too) |
| `(clock)` | The seconds since the program started, a fixed decimal (to the millisecond) |
| `(key)`, `(key?)` | The next key, raw (unechoed, as it comes): a character, or an atom for the terminal's keys (`:up`, `:down`, `:left`, `:right`, `:home`, `:end`, `:ins`, `:del`, `:pgup`, `:pgdn`, `:backtab` (Shift-Tab), `:f1` ... `:f12`), a key past a byte as its UTF-8 bytes, one at a time; whether one is waiting (a read that doesn't wait).  The console is raw from then till the next line is read |
| `(screen-size)` | `{columns lines}`, the console's; NIL if the output isn't one |
| `(on-note f)` | NIL: Ctrl-C's note, `:interrupt`, given to `f` (a function, or NIL for none) at the next call or loop step; what was running goes on if `f`'s value isn't NIL, else (and with none) it's the error `:intr`.  On the Hydra, each note the task gets (but a kill), an atom (`:interrupt`, `:hangup`, `:alarm`, `:brk`) or its number |
| `(bit-and n...)`, `(bit-or n...)`, `(bit-xor n...)`, `(bit-not n)`, `(shl n k)`, `(shr n k)`, `(bit? n k)` | On integers (two's complement, of any size) |
| `(hex n [width])`, `(bin n [width])` | Digits in upper case, at least `width` of them |
| `(lo n)`, `(hi n)`, `(word lo hi)` | A word's low byte, high byte; a word of two bytes |
| `(bytes s)`, `(from-bytes l)` | A string's (or a buffer's) bytes, a list; a string of a list of bytes (or a buffer's) |
| `(read-bytes s n)`, `(write-bytes s l)`, `(write-bytes s b [i [n]])` | Up to `n` bytes from a stream (NIL at its end); NIL: bytes written (a list's, a buffer's from `i` (0) on, `n` of them (to its end)) |
| `(platform)`, `(hydra?)` | `:windows`, `:linux`, `:macos`, `:hydra`; whether it's the Hydra |

### Values as text

| Built-in | Value |
| --- | --- |
| `(freeze x)` | `x` as a text `thaw` reads: NIL, T, a number (in decimal, whatever the base), an atom, a character, a string; a list or a hash of them; a function, with the variables it uses; the rest of a run.  A built-in, a buffer, a stream, or a list with code in it (a symbol or an S-expression) is an error |
| `(thaw text [scope])` | The value.  Nothing in the text is run; code in it is an error.  A function or the rest of a run needs `scope`, a closed one (below), and runs there: in its limits, with what it has by those names |
| `(new-key)` | A key for `seal`, made at random: a string of 64 characters |
| `(seal text key)` | The text with its seal before it (64 characters: HMAC-SHA256 of the text, as UTF-8, in hex), which only `key` makes; a key shorter than 16 is an error |
| `(unseal sealed key)` | The text; or, if anything in it was changed or it's another key's, the error `'unseal': it isn't as it was sealed` (`:perm`) |

`(freeze [1 "two" #({{:a 1}})])` is `"{1 \"two\" (hash {:a 1})}"`, and `(freeze (let {{n 5}} (fn {x} {+ x n})))` is
`"(fn {x} {+ x n} {n 5})"`.

Whoever can change a frozen run can make it do anything its scope can.  Sealed, it goes on as it was, or not at all;
but a seal hides nothing (the text can be read), and doesn't stop the same text being sent twice.

### Closed scopes

| Built-in | Value |
| --- | --- |
| `(new-scope names [options])` | A closed scope, a function: global names of its own, for code that isn't the program's.  `(scope {x...})` runs the expressions there in turn, the last's value its own; `(scope f x...)` calls a function there |

`names` is what the code there has, and all it has: each a name, with the value it has here, or `{name value}`, the
value evaluated here.  Any other is unbound.  `options` is a hash:

| Option | Is |
| --- | --- |
| `:library` | Not NIL: the library (section 5) is loaded there too, a copy of its own; it needs the built-ins it uses among the names |
| `:ms` | The milliseconds a run there may take: past them, the error `Out of time: more than N ms` (`:time`) |
| `:mb` | The megabytes it may add to what's in use: past them, the error `Out of memory: more than N MB` (`:nomem`) |
| `:kb` | The same in kilobytes (`more than N KB`), for hylang above all, whose whole memory is less than a megabyte.  With both, the smaller |

* What it defines stays in it, for the next run there; the program's own names aren't changed.
* What goes in or comes out is data or functions.  A list with a symbol or an S-expression in it is an error (`Code
  can't pass into a scope or out of it: x`), and a hash is a copy.
* A function runs where it was made: one of the program's among the names is how code there reaches anything else, and
  one made there runs there, in its limits, whoever calls it.
* `try` can catch a limit's error there, but the next call of a function, or step of a loop, is that error again, till
  the run has ended.
* Ctrl-C is as firm there: `try` can't put it off, and the error is `interrupted` (`:intr`).  With a function given to
  `on-note`, that's asked first, as ever.
* `(exit n)` there is an error (`:perm`).

`((new-scope {+ *}) {(* 6 (+ 3 4))})` is 42.

### The network

A connection is a stream, read and written as a file is (`read-line`, `read-bytes`, `write-to`, `close` ...), but for
`seek` and `tell`.  A read that finds nothing for 10 seconds is the error `timed out` (`:timedout`); at the other end's
`close`, it's what a file's end is.

| Built-in | Value |
| --- | --- |
| `(dial host port [secs])` | A connection to a host, by its name or its number (a string), made within `secs` (10); or an error: `:refused`, `:timedout`, `:nohost` |
| `(announce port)` | A listener for connections to `port`, from this machine alone; a port that's taken is `:busy` |
| `(accept listener [secs])` | The next connection to it; NIL if none comes within `secs` (without it, as long as it takes) |
| `(ready streams [secs])` | Those in a list of connections and listeners that have something to read (or have ended), or to accept, waited for up to `secs` (0); NIL if none has |

### Drawing and pictures

A surface is a rectangle of pixels to draw on, at most 32,767 on a side.  It's shared and changed in place, as a buffer is.  A colour is
`{red green blue}`, 0-255 each, `"#rrggbb"`, or a terminal's, 0-255.  A place is `x` from the left and `y` from the top, from 0; what's
outside the surface isn't drawn, and isn't an error.  Those that draw use the surface's pen, but for those given colours.

| Built-in | Value |
| --- | --- |
| `(surface w h [colour])` | One, all of it black, or that colour |
| `(surface-size s)`, `(surface-pixel s x y)` | `{width height}`; a pixel's `{red green blue}`, or NIL outside it |
| `(surface-bytes s)` | A buffer: its pixels in rows from the top, 3 bytes each |
| `(surface-pen s [colour])` | Its pen (white to start with), changed if there's a colour: the one it had |
| `(surface-clip s [x y w h])` | The rectangle that can be drawn in (all of it to start with), changed if one's given: the one it had |
| `(surface-clear s [colour])` | NIL: all of it that colour (black) |
| `(surface-plot s x y)`, `(surface-line s x0 y0 x1 y1)` | NIL: a pixel; a line, both its ends too |
| `(surface-box s x0 y0 x1 y1)`, `(surface-bar s x0 y0 x1 y1)` | NIL: a rectangle by two corners, its edge or filled |
| `(surface-circle s x y r)`, `(surface-disc s x y r)` | NIL: a circle by its centre, its edge or filled |
| `(surface-text s x y text [scale])` | NIL: text, 8 by 8 pixels a letter, times `scale` |
| `(surface-cells s x y w h text attributes ink paper)` | NIL: text in cells of `w` by `h` pixels, a letter each, stretched to fit (8 by 16 is its own size), with a layout's attributes (`:bold`, `:dim`, `:italic`, `:underline`, `:reverse`, `:strike`, `:hidden`) |
| `(surface-edge s x y w h sides [two])` | NIL: in a cell, lines from its middle to its sides: `sides` is a sum of 1 up, 2 right, 4 down and 8 left; `two` T: double |
| `(surface-draw s other x y [w h])` | NIL: another surface drawn there, `w` by `h` if they're given |
| `(surface-png s)` | A buffer: it as a PNG file |
| `(picture bytes [colour])` | A surface: a picture file's (a buffer, or a list of bytes), what's transparent in it over the colour (black) |

`picture` reads BMX (the Hydra's: 1, 2, 4 and 8 bits a pixel, not compressed) and PNG.  One that's cut short, wrong, or over 2^25 pixels is the
error `:inval`.  Text is Latin-1's letters and the line-drawing ones of the Hydra's font.

### Windows

| Built-in | Value |
| --- | --- |
| `(window w h title)` | A window opened, `w` by `h` pixels; the error `:nosys` if there can't be one here |
| `(window-size win)` | `{width height}`, as its reader has made it |
| `(window-show win s)` | NIL: a surface shown, its top left the window's |
| `(window-event win [secs])` | What's happened in it, the oldest first, waited for up to `secs` (0); NIL if nothing has |
| `(window-close win)` | NIL: closed (nothing if it is); the others are the error `:badf` then |

| Event | Is |
| --- | --- |
| `{:key k}` | A key that types nothing, as `key` has it: `:up`, `:f1` ..., or a control character (Enter, Tab, Esc, Backspace, Ctrl and a letter) |
| `{:text s}` | Something typed (UTF-8's bytes) |
| `{:mouse x y}` | The mouse moved there |
| `{:press x y n}`, `{:release x y n}` | A button: 1 left, 2 middle, 4 right |
| `{:wheel x y n}` | The wheel, `n` turns: more than 0 away from its reader |
| `{:size w h}` | Its size is another (what's shown is as it was, till more is) |
| `{:close}` | Its reader wants it closed: the program does that, or doesn't |

Ctrl-C in a window is a key, `(code-char 3)`; at the console it's what it always is.  All windows close when the program ends, however it does.

On a screen with small pixels a window is shown larger, by a whole number: the screen's scale, rounded, or less if it wouldn't fit.
`$DANLANG_WINDOW_SCALE` (1 to 16) says otherwise.  Sizes and places are always in the surface's pixels.

Windows are SDL 3's, loaded when a program opens its first.  They've been tried on Windows only: the libraries for Linux and macOS are there, but
nobody has run them yet.  While its reader drags or resizes a window, Windows may keep the program waiting.

For tests, `$DANLANG_WINDOW` `none` makes windows that aren't there; or `$SDL_VIDEO_DRIVER` `dummy` has SDL do so.  `(window-feed win event)`
makes an event happen, and `(window-frame win)` is a surface, what's in the window (NIL before anything's shown).

## 5. The library

`lib/globals.dl` (on the Hydra `/lib/hylang/globals.hl`) is loaded first.  Besides the library's built-ins:

| Name | Is |
| --- | --- |
| `math.pi`, `math.e`, `math.phi`, `math.gamma` | Constants, fixed decimals |
| `flip`, `comp`, `ghost` | `(flip f a b)` is `(f b a)`; `(comp f g x)` is `(f (g x))`; `(ghost f x...)` is `(f x...)` |
| `<>`, `!=` | `neq` |
| `=0`, `=1`, `0?`, `1?` | `zero?`, `one?` |
| `xor` | Of two |
| `>=0`, `<=0`, `>0`, `<0`, `!=0`, `!=1` | Against 0 or 1 |
| `square`, `cube`, `recip`, `inverse` | |
| `trunc` | `truncate` |
| `unpack`, `apply`, `curry` | `(unpack f l)`: `f` called with the list's items |
| `pack`, `uncurry` | `(pack f x...)`: `f` called with a list of them |
| `first` ... `tenth` | `(nth 0)` ... `(nth 9)` |
| `??` | The first argument that isn't NIL |
| `skip`, `split` | `drop`; `(split n l)`: `{(take n l) (drop n l)}` |
| `has-element?` | `(has-element? l x)` |
| `begin`, `block` | `do` |
| `zip`, `flatten`, `distinct` | Pairs; nested lists' items in one; each item once |
| `avg` | A list's mean |
| `cond`, `case` | `(cond {test value}...)`, `(case x {key value}...)`: the first clause whose test is true (whose key equals `x`), its value, each run where it was written; none, an error (`Selection not found`, `Case not found`) |
| `floor`, `ceil`, `round` | Toward minus or plus infinity; the nearest integer, a half away from zero |
| `div`, `mod`, `%`, `divmod` | Rounding down: `(+ (* b (div a b)) (mod a b))` is `a`; `divmod` both |
| `fdiv`, `frecip`, `finverse` | A quotient, a reciprocal, as fixed decimals (`&1` places, 10) |
| `odd?`, `even?`, `positive?`, `negative?`, `+?`, `-?` | Of numbers; anything else is an error |
| `minimum`, `maximum` | Of a list |
| `starts-with?`, `ends-with?`, `contains?` | Of strings |
| `repeat`, `times` | `(repeat n code)`: a list of `n` runs' values |
| `use`, `used` | `(use "name")` loads a library once; `used`, the names |
| `remove-fst`, `remove-all`, `remove-min`, `remove-max` | A list without the first (every) item equal to one; without its least, or most |
| `sort-desc`, `best-of`, `worst-of`, `top`, `bottom` | Most first; the most `n`, the least `n` |
| `between?` (`><?`), `not-between?` (`!><?`), `all-between?` (`*><?`), `all-not-between?` (`*!><?`), `not-all-between?` (`!*><?`) | `(between? a b x)`: `x` from `a` to `b`, either way round |

`lib/dice.dl`: dice for games.  `lib/screen.dl`: the terminal's screen (`cls`, `at`, `color` ...).

`lib/video.dl`: drawing with the words of hylang's video library.  `(draw-on s)` says on which surface; then `(pen colour)`, `(plot x y)`,
`(line x0 y0 x1 y1)`, `(box x0 y0 x1 y1)`, `(bar x0 y0 x1 y1)`, `(circle x y r)`, `(disc x y r)`, `(text x y s)` and `(clear)`.

The libraries below are loaded by `use`: `(use "events")`.  Each loads those it's made with.  The grid's (`idml`,
`looks`, `ninep`, `grid`, `page`, `layout`, `ansi`, `textsurf`, `surf`, `talk`) are a prototype, and may change.

### Events: `lib/events.dl`

An event has a source (any value), a name (an atom) and its data.  Those that happen are kept in order, and
`run-events` gives each to the functions asked for it.

| Name | Is |
| --- | --- |
| `(on source event f)` | NIL: `(f source data)` is called each time `source`'s `event` comes; a source of T is any source |
| `(off source event [f])` | NIL: `f` isn't called any more, or, without it, nothing is |
| `(signal source event [data [default]])` | NIL: it has happened.  `default`, a function like `f`, is called after the handlers, if there are none or one's value is T |
| `(after secs f)`, `(every secs f)` | A timer: `(f)` is called once, that long from now, or again and again |
| `(cancel timer)` | NIL: it isn't any more |
| `(run-events [secs])` | NIL, once `secs` have gone or nothing more can come: nothing signalled, and no timer, connection, key or note asked for; or a handler's error |
| `(stop-events)`, `(clear-events)` | NIL: `run-events` ends after this event, what's left kept for the next; or every handler, timer and event is forgotten |

Some sources signal themselves, while there's a handler for them:

| Source | Event | Data |
| --- | --- | --- |
| A connection or a listener | `:ready`: there's something to read, or to accept.  Its handler off before it's closed | NIL |
| `:keys` | `:press`, a key's | The key, as `key` has it |
| `:notes` | `:interrupt`, Ctrl-C's | NIL |

A handler's error is signalled as its source's `:error`, its data a hash of `:event`, `:message` and `:code`; with no
handler for that, it's `run-events`' own value.

**Waiting.**  A handler can wait in the middle, on its next line, while other events go on: each is run in a `prompt`,
and these `pause` it.  So can code begun by `(start {x...})`, which is NIL as soon as it first waits (or ends).

| Name | Is |
| --- | --- |
| `(await source event)` | The event's data, once it comes |
| `(await-any {{source event}...} [secs])` | The first of several to come, `{source event data}`; NIL if none does within `secs` |
| `(nap secs)` | NIL, that long from now |

```
(use "events")
(start {do
  (print "Your name?")
  (print "Hello," (await :form :name))})
(after 1 (fn {} {signal :form :name "Dan"}))
(run-events)
```

**Tables.**  `(new-events)` is a table of events apart from the program's, for something with its own.  `events-on`,
`events-off`, `events-signal`, `events-after`, `events-every`, `events-cancel`, `events-await`, `events-await-any`,
`events-nap`, `events-start`, `events-run`, `events-stop` and `events-clear` are the functions above with a table
first, and every other argument given (NIL for one that's left out above).  Its `:failed`, `(f source data)`, is called
with the errors no handler takes.

### IDML: `lib/idml.dl`

IDML, the interlinked document markup language, is text with elements in it:

```
~idml{
  ~metadata{ ~title{A page} }
  ~document{
    ~h1{Hello}
    Some ~b{bold} text, and ~link(surf: next.idml){a link}.

    A blank line ends a paragraph.
  }
}
```

* An element is `~name(attribute: value, ...){content}`, with either part or both.  `attribute=value` is the same, and a
  value with a comma or a bracket in it goes in quotes.
* `~~`, `~{` and `~}` are the characters.  A `~` that starts no element is text, and so are braces that balance.
* `~code{...}` is danlang code, left as it is to its own closing brace.
* Text on its own in a document (or in `idml`, `metadata`, `list`, `steps`, `quote`, `form`, `table` or `row`) is made paragraphs, `p`.  So plain
  text is a document already.

A document is read as a list of texts and elements, an element as `{:name {{:attribute "value"}...} content...}`:

| Name | Is |
| --- | --- |
| `(idml-read text)` | The document; or an error that says what line it's on.  `(idml-read "~h1{Hi}")` is `{{:h1 {} "Hi"}}` |
| `(idml-write items)` | A document's text, which reads back as the same document, whatever its texts hold |
| `(idml-attr element :name)` | An attribute's value, a string; NIL if it isn't there |
| `(idml-text element)` | Its text, with that of the elements in it |
| `(idml-find items :name)` | The elements of a name, however deep, in the document's order |

### Looks: `lib/looks.dl`

How a page's elements are shown, by `~look`, `~palette` and `~looks` elements in its `metadata`.  They're specified, each
property and rule, in the Hydra-16's `docs/design/idml.md`, part 3.  `(looks-add s (idml-read "~look(name: warning, like:
quote, ink: alarm)"))` gives `~warning{...}` a look.

| Name | Is |
| --- | --- |
| `(new-looks)` | A set of looks: the first ones.  A set is changed in place |
| `(looks-add set items)` | NIL: the looks and palettes in a list of items taken into it, in order |
| `(looks-in items)`, `(looks-wanted items)` | Those in a document's metadata; and the SURFs its `~looks` ask for |
| `(looks-get set name property)` | A property as it was written, or NIL: `(looks-get set :h1 :text)` is `"bold"` |
| `(looks-set set name property value)` | NIL: a new value, a string or a number; NIL takes it away |
| `(looks-of set name states)` | A hash of the properties' values, with those of the `when`s in `states` (`{:narrow :chosen}`) laid on |
| `(looks-when? set name state)` | T if its look has that `when` |
| `(looks-colour set text)` | A colour, by its name in ANSI or the palette, its number or `#rrggbb`: NIL (the reader's own), 0 to 255, or `{red green blue}` |
| `(colour-near colour n)` | The nearest to it of the terminal's first `n`, 16 or 256 |

### 9P: `lib/ninep.dl`

9P2000, Plan 9's file protocol (Inferno's Styx is the same): a client, and a file server made of functions.  A path is
`"/"` or `"/docs/a.txt"`.  An error is the other end's, with danlang's code where it has one (`:noent`, `:perm` ...).

| Name | Is |
| --- | --- |
| `(p9-connect host port [wait])` | A session with a file server.  `wait`, a function, is called with the connection before each answer is read: it can `pause` till there's one |
| `(p9-close session)` | NIL |
| `(p9-stat session path)` | A hash: `:name`, `:dir`, `:length`, `:mtime`, `:mode` |
| `(p9-list session path)` | A directory's entries, a hash like that for each |
| `(p9-get session path)`, `(p9-put session path text)` | A file's text; or NIL, its text all replaced |
| `(p9-make session path text)`, `(p9-remove session path)` | NIL: a file made, with that text; or removed |
| `(p9-ask session path text)` | The text written to a file, and what's then read from it |
| `(p9-serve port fs log stop?)` | NIL: `fs` served to all who connect (from this machine: `announce`), till Ctrl-C or `(stop?)` isn't NIL.  `(log message reply)` is called for each.  Either may be NIL, but both are given |
| `(p9-session fs)`, `(p9-answer session message)` | A client's state at a server; and the reply to its message, for a server with a connection of its own |
| `(p9-pack message)`, `(p9-unpack bytes)` | A message, `{:type tag field...}`, as its bytes (a string), and back |

`fs` is a hash of functions, an error of theirs the client's:

| Key | Is given, and gives |
| --- | --- |
| `:stat` | A path: a hash of `:dir`, `:length`, `:mtime`, `:write` (it may be changed) and `:submit` (it answers what's written to it); NIL if it isn't there |
| `:list`, `:read` | A path: a directory's names; a file's text |
| `:write`, `:make`, `:remove` | A path and a text; a path and whether it's a directory; a path |
| `:submit` | A path and what was written: the answer |

What a client writes is given to `:write` or `:submit` whole, once it's all there, and 4 MB at the most.

### The grid: `lib/grid.dl`

The grid is documents at SURFs, by five verbs.  The verbs are 9P's own doings, so any 9P file server is a host.

A **SURF** (standard unique resource finder) is `protocol!host:port/path#part`: `grid!cern.ch/hello.idml`.  Left out,
the protocol is `grid`, the port 4743 and the path `/`; in a document, what's left out is the document's own
(`next.idml`, `/notes`, `../`, `#part`).

| Name | Is |
| --- | --- |
| `(surf-parse text [base])` | A SURF as a hash: `:protocol`, `:host`, `:port`, `:path`, `:part` (NIL if none).  `base` is the one it's found in |
| `(surf-text surf)` | Its text, whole: `(surf-text (surf-parse "../b" (surf-parse "grid!h/a/c")))` is `"grid!h/b"` |
| `(grid :select surf)` | A document: a hash of `:surf` (where it was), `:type` (`"text/idml"`, by its name) and `:text`.  A directory's is its `index.idml`, or a list of what's in it |
| `(grid :create surf text)`, `(grid :update surf text)` | NIL: a document made; or one that's there, written again whole |
| `(grid :delete surf)` | NIL: a document removed |
| `(grid :submit surf text)` | The answer to a text, a hash as `:select`'s |
| `(grid-site root [options])` | A file server (`p9-serve`'s `fs`) of a folder's documents.  `options` is a hash: `:write`, the directories whose files a visitor may make, change and remove (`{"/notes"}`), and `:answers`, a hash of what answers a `:submit` (`{"/greeting" f}`, `(f text)` the answer) |

A SURF is given as a text or a hash.  An error has the SURF before it: `grid!localhost/x: No such file or directory`,
its code `:noent`.

### Pages: `lib/page.dl`

A page is a document its reader can act on, with code of its own.

| Name | Is |
| --- | --- |
| `(page-open document)` | A page of what `(grid :select surf)` gave, its code begun |
| `(page-act page id event [data])` | NIL: its reader did something: `:press`ed a button, `:follow`ed a link, or `:change`d an input to `data` (`:edit`: so far) |
| `(page-choose page id)`, `(page-over page id)` | NIL: what its reader's keys act on now; what the mouse is over.  `id` NIL: nothing |
| `(page-size page columns lines)`, `(page-scroll page first lines)` | NIL: how much of it is shown, and from where |
| `(page-key page key)` | T if its code wants the keys the program doesn't, and it's given this one; or NIL |
| `(page-stop page)` | NIL: the document it's going to isn't wanted any more |
| `(page-leave page surf)`, `(page-return page)` | NIL: its reader leaves it, for `surf` (a string, or NIL), or is back |
| `(page-looks page items)` | NIL: its reader's own looks, over the page's |
| `(page-run page secs)` | NIL: what's to happen in it, for `secs` at most (NIL: till nothing more can) |
| `(page-value page id)`, `(page-set page id value)` | An element's value; or NIL, a new one |

A page is a hash: `:surf`, `:title`, `:text` (as it was sent), `:items` (the document as it is now), `:alerts` (what it
has said to its reader), `:changed` (T if it isn't as `page-text` last had it), `:looks` (its set), `:chosen` and `:pressed` (ids), `:no-looks`
(T, then `page-looks`: the first looks alone), `:asking` (how many requests are out)
and `:go`, the document to go to next, if there's one: the program opens it.

An element's id is an atom, `:greeting` for `~span(id: greeting){}`; an input's is its name, if it has no id.

* `~link(surf: s){...}` goes to `s`.
* `~input(type: t, name: n, value: v){label}`: `t` is `text` (if it isn't given), `hidden`, `check` or `button`.  A
  button with `action: submit` submits the form it's in.
* `~form(surf: s, method: m){...}` is submitted to `s` (the page's own SURF, if it isn't given) by the verb `m`
  (`submit`): a hash of its inputs, frozen.  The answer is the page to go to.

**A page's code** is the `~code{...}` in its `~metadata`.  It's run as the page opens, in a closed scope: the
built-ins that work on values, the clock, the library, and these; but no files, shell or console, and no network of its
own.

| Name | Is |
| --- | --- |
| `(on id event f)`, `(off id event)` | NIL: `(f id data)` is called when the element's event comes, in place of what would be done (as well, if its value is T).  The events are below |
| `(signal id event data)` | NIL: an event made to happen, to its handlers alone |
| `(look name property)`, `(set-look name property v)` | A look's property, a string or NIL; or NIL, a new value for it |
| `(value id)`, `(set-value id v)` | An input's value, a form's (a hash) or another element's text; or NIL, a new one: a text, a number, or a list of texts and elements |
| `(attr id :name)`, `(set-attr id :name v)` | An attribute, or NIL, a new value for it (not for its id or name) |
| `(grid verb surf [x])` | As the grid's, but a document or an answer is its text; `x` is frozen, if it isn't a string.  Only the page's own host and port |
| `(surf)`, `(go surf)` | The page's own SURF, a string; or NIL, another page gone to |
| `(alert x)` | NIL: said to the reader |
| `await`, `await-any`, `nap`, `start`, `after`, `every`, `cancel` | As the events', a source an element's id |
| `idml-read`, `idml-write`, `idml-find`, `idml-text`, `idml-attr` | As above |

`grid`, `await` and `nap` wait where they're called, and nothing else in the page waits for them:

```
(on :main-form :submit (fn {element event} {
  set-value :greeting (grid :submit "/greeting" (value element))}))
```

**The events** a page's code can ask for.  `:press`, `:follow`, `:submit`, `:error` and `:failed` have something that's done
without a handler, or with one whose value is T:

| Source | Event | When, and its data |
| --- | --- | --- |
| An element's id | `:press` | A button's pressed, or what a look with `when: pressed` lets be; NIL |
| | `:follow` | A link's followed; the SURF |
| | `:submit` | A form's sent; a hash of its inputs |
| | `:change`, `:edit` | An input's new value; and each one as it's typed |
| | `:choose`, `:leave` | It's what the reader's keys act on; it isn't any more.  NIL |
| | `:over`, `:out` | The mouse comes over it, and goes.  NIL |
| | `:loaded`, `:failed` | A picture's come, NIL; or can't be shown, why |
| `:page` | `:load` | Its code has been run; NIL |
| | `:unload`, `:return` | It's left, for a SURF (or NIL); it's come back to.  What it was waiting for goes on then |
| | `:resize`, `:scroll` | `{columns lines}`; `{first-line lines}` |
| | `:error` | An error nothing caught, `{text code}`; it's an alert, without |
| `:keys` | `:press` | A key the program has no use for |

Of several `:edit`, `:resize` or `:scroll` that haven't been given yet, only the last is.  An `:error` handler's own error is an
alert.

A page's code has 2 seconds for each run (its start, and each handler) and 64 MB in all; past either, it's stopped for
good, and the reader told.  It can have 1,000 handlers and timers, and make 20 requests each time its reader does
something.

### Layout: `lib/layout.dl`

| Name | Is |
| --- | --- |
| `(layout page width [numbers])` | (`numbers` T: with `page-text`'s) The page as rows of characters, a hash: `:rows`, `:actions` and `:places` |
| `(layout-line row)` | A row's text, what's hidden as spaces |
| `(page-text page width)` | `{text controls}`: the page as plain lines, and what a reader can act on, `{kind id}` each, numbered from 1 as in the text |

A row is a list of runs, `{column text style id}`: `id` is that of what's acted on there, or NIL, and a style is
`{attributes ink paper}`, as `{{:bold} "accent" "paper"}`: `looks-colour` has the colours, with the page's `:looks`.
`:actions` are `{kind id row column}` each, in the document's order, the kind `:link`, `:text`, `:check`, `:button` or
`:press`.  `:places` is a hash of the row each id is at.  The page's `:visited` (a list of whole SURFs, strings) and
`:plain` (T: no colours) are the program's to set, for looks' `when`.

A program that shows pictures sets the page's `:pictures`, a function given an `~img` and the columns there's room for.  Its value is
`{columns rows it}`, a picture of that size (`it`: the program's own); `:press`, its content, which can be chosen (the kind `:picture`); or NIL,
its content alone.  The layout then has `:pictures`, `{id row column columns rows it acts-on}` each, and a run has one item more: the id
of the innermost element there with one of its own, or `""`.

### A terminal's text: `lib/ansi.dl`

| Name | Is |
| --- | --- |
| `(ansi-row row looks term)` | A layout's row as text with its styles: ANSI's attributes and colours |
| `(ansi-style style looks term)` | The sequence for a style, from whatever was before |
| `(ansi-out s)` | A page's text (a byte a character, Latin-1's) as UTF-8 |
| `(ansi-term)` | What this terminal can do, by `$NO_COLOR`, `$COLORTERM`, `$WT_SESSION` and `$TERM` |

A terminal is a hash: `:colours` (0, 16, 256 or `:rgb`) and `:attributes`, a list of `:bold`, `:dim`, `:italic`,
`:underline`, `:blink`, `:reverse` and `:strike`.  What it hasn't got is shown by something it has.

### The text browser: `lib/textsurf.dl`

`danlang grid/textsurf.dl grid!localhost/` runs it; `?` has its keys.  Its reader's own files are in `$GRID`, or `.grid` in
the home folder: `looks.idml`, looks laid over every page's, and `surfer.dl`, code, with all of danlang.  That code can
ask for what the browser does, `(on :surfer event f)`, `f` given `:surfer` and the data.  What's done without is done too if
`f`'s value is T:

| Event | Data | Done without |
| --- | --- | --- |
| `:start`, `:end` | NIL | The first page is fetched; nothing |
| `:open` | `{verb surf}`, a document about to be fetched | It's fetched |
| `:opened` | A page, its code not yet run | It's run |
| `:shown`, `:closed` | A page, on the screen for the first time; left | |
| `:failed` | `{surf text code}` | It's said |
| `:ask` | `{verb surf}`, a page's code's | It's asked; if not, the code has the error `:perm` |
| `:alert`, `:stopped` | A page's text; `{page code}`, its code stopped | It's said |
| `:looks` | A page, its looks being made | The reader's are laid on |
| `:key` | A key | It does what it's for |

So `(on :surfer :open (fn {source what} {not (contains? (snd what) "elsewhere")}))` keeps a host's pages out.  The browser is
`surfer`, for `(surfer-go surfer surf)`, `(surfer-key surfer key)` and `(surfer-screen surfer)` (its lines).

### The graphical browser: `lib/surf.dl`

`danlang grid/surf.dl grid!localhost/` runs it: the text browser, in a window, with its keys, its reader's files and its events, and
with pictures, edges drawn as lines, and the mouse.  `m` makes the letters twice as large, or as they were.  The left button acts on
what's under it, the wheel goes through the page, and a page's `:over` and `:out` come from the mouse.  Ctrl-C or closing the window
ends it.

An `~img`'s `surf` is fetched once the page is shown, 32 a page at most, and the page's code told, `:loaded` or `:failed` (its data the
reason).  Only pictures from the page's own host are: another's is shown as its content till its reader chooses it, since asking for it
tells that host who's reading.  Nothing on a page can draw on the browser's own two rows.

One event more than the text browser's:

| Event | Data | Done without |
| --- | --- | --- |
| `:mouse` | `{column row buttons}`, a cell from 0 (row 0 the browser's), and a sum: 1 left, 2 middle, 4 right, 8 the wheel up, 16 down | What the mouse does |

`(new-surf window)` makes a browser, for `(surf-draw b)` and the text browser's functions.

### Conversations: `lib/talk.dl`

`(grid-talk code key [names])` is an answer for `grid-site`'s `:answers`: a conversation with a reader over several
pages, written as one function.  `code` is a list of expressions, run in a closed scope like a page's.  It defines
`talk`, a function of nothing begun for each reader, whose value is the last page; and in it `(ask items)` sends a
page, a list of texts and elements with a form in it, and is the hash of the form's inputs once the reader has
submitted it.  `names` are the scope's others, as `new-scope` has them.

```
(use "talk")
(def {key} (new-key))
(def {hello} (grid-talk {
  (fun {talk} {do
    =(said (ask {{:form {} {:input {{:name "who"}} "Your name?"}}}))
    [[:p {} "Hello, " (said :who)]]})} key))
(p9-serve grid.port (grid-site "site" #([[:answers #([["/hello.idml" hello]])]])) NIL NIL)
```

The server keeps nothing for a reader: the rest of `talk` goes out in the page, frozen and sealed with `key`, and comes
back with the form.  So the reader can go back and answer otherwise, and the server can be stopped and started between
two pages, if its key is kept.  It isn't hidden: a reader who looks can read what's in `talk`'s variables.

### Programs

`grid/textsurf.dl` is a text browser, `danlang grid/textsurf.dl grid!localhost/`, and `grid/surf.dl` a graphical one; `grid/serve.dl` serves
a demonstration site to them, `grid/site/`.

## 6. The two implementations

| | C# danlang | hylang on the Hydra-16 |
| --- | --- | --- |
| Integers | Any size | Up to 255 bytes (about 614 digits) |
| Calls nested (not in tail position) | 10,000 | About 2,500 |
| `range` | 1,000,000 items at most | As memory allows |
| `load`, `use` | `name`, `name.dl`, then `lib/name.dl` | `name`, `name.hl`, then `/lib/hylang/name.hl` |
| `sh`, `sh-out` | `cmd.exe /c` or `/bin/sh -c` | rc (`rc -c`) |
| `stat` | `:name`, `:length`, `:dir`, `:mtime` | Those, and `:mode`, `:qid`, `:dev` |
| `platform` | `:windows`, `:linux`, `:macos` | `:hydra` |
| Ctrl-C | The console's | The window's `interrupt` note |
| Strings, lists, hashes | As memory allows | As memory allows |
| Buffers | As memory allows (`Array.MaxLength` bytes) | As a blob allows (8,184 bytes) |
| `key`, `key?` with input that isn't a console | Its next byte (NIL at its end); whether it's ended | As the console's |
| `clock` | To the millisecond | To the tick (5 ms) |
| Continuations, `freeze` and `thaw`, `seal`, closed scopes, the network, and the libraries from `events` to `talk` | Yes | Not yet |
| Surfaces, `picture` and windows | Yes | Its video library's words, on the screen |
| Calls nested in a `prompt` | 300,000 steps waiting, one or more a call (`:range` past them) | |
