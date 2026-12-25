Work in progress LISP-inspired language.

## Running it

    dotnet run                      the REPL (lib/globals.dl loaded first; exit, or Ctrl-Z, to leave; Ctrl-C stops
                                    what's running, an error: interrupted, :intr)
    dotnet run -- file.dl a b       a program: file.dl run, args {"file.dl" "a" "b"}; its status 0, 1 after an
                                    error (shown on stderr), or (exit n)'s
    dotnet run -- -w file.dl        the same, with warnings (on stderr): def or fun replacing a built-in, or a
                                    global of another kind (a function with a value, or a value with a function)
    dotnet run -- -p file.dl        the same, with a profile (on stderr, when it ends): the calls the time was
                                    in, sampled (each call's place, file:line, and its code)
    dotnet run -- tests/regress/run.dl
                                    the regression suite (from danlang's folder): each file's checks, then the
                                    count; status 1 if any failed

`load` finds `name`, `name.dl`, or, for a bare name, `lib/name.dl` (here, then beside danlang itself).

An error that ends a program is shown with where it was made (the file, the line and the call there) and the calls
of functions it was in (a call in tail position takes its caller's place: it isn't one of them); one at the REPL too.
A file that can't be read says the line (`file.dl:12: missing )}`: the line of the bracket left open).

For speed, publish the Release build (`dotnet publish -c Release`, then `bin/Release/net8.0/win-x64/publish/danlang`,
or `linux-x64` ... for another system): compiled ahead of time, it starts sooner than `dotnet build -c Release`'s
`bin/Release/net8.0/danlang`.  It runs on the newest .NET runtime installed (8 or later).

## The language

In brief, below; `reference.md` is the whole of it, every built-in's arguments, value and errors: the specification
the regression suite checks, for this interpreter and for hylang on the Hydra-16.

**Syntax.**  `(...)` is an S-expression, evaluated: its first item is called with the rest.  `{...}` is a
Q-expression: a list, data until `eval` runs it as code.  `[a b c]` is a list of the values, `(list a b c)`.  `;`
starts a comment.  Strings are `"..."` with escapes (`\n \t \r \0 \a \b \f \v \e \\ \" \xHH`), or here strings,
opened and closed by the same odd number of quotes (`"""say "hi" """`), whose text is as it is (a line's end is LF).
A character is a byte (0-255), and text is bytes: UTF-8 text is its bytes (`(len "é")` is 2), and files and the
console are read and written as they are.  `\name` is a character (`\a`, `\space`, `\lparen`, `\(`, `\bell` ...; a
name it doesn't know is an error), `:name` an atom; names are case-insensitive.  `T` is true; `NIL`, the empty
list, is false (and is the only false value).  `$name` is `(env "name")`, the environment's variable (its name's
case kept; NIL if there's none).  A name against an opening bracket (`f(x)`) is an error.

**The shorthand.**  A prefix right before `(` or `{` is the function it names, the call's first item, as a C-style
call: `?(c a b)` is `(if c a b)`, `?{c a b}` the function body `{if c a b}`.  The prefixes: `?` if, `=` set, `:`
def, `#` hash-create, `@` fn, `.` unpack, `~` format.

**Functions.**  `(fn {x y} {body})` makes one; `(fun {name x y} {body})` defines one.  Given fewer arguments than it
has formals, a function is partially applied (`((add 1) 2)` is 3, for an `add` of two), and so is a built-in given
fewer than it needs (`((eq 1) 1)` is T; not a special form, as `if` or `let`).  Extra arguments, those past the
formals, are `&1`, `&2` ... (the first extra is `&1`) and `&_` (a list of them), for a function whose body names
them; given more arguments than it takes, a function or a built-in is an error.  `(fexpr {x} {body})` makes a
function whose arguments come as they're written, unevaluated; `(eval x)` evaluates one where it was written.

**Scope is lexical.**  A function sees its own variables and those of the scope it was made in, never its caller's,
so closures keep theirs (`(fun {make-adder n} {fn {x} {+ x n}})`).  A Q-expression remembers the scope it was
written in, and `eval` runs it there: code passed to a function (`cond`'s clauses, `repeat`'s body) sees the
variables where it was written.  `(def {x} v)` defines globally; `(set {x} v)` (`=(x v)`) binds in the current
scope; `(set! {x} v)` changes the nearest binding of `x`, wherever it is.  `(let {{a 1} {b (+ a 1)}} body...)` binds
in a scope of its own, in turn; `(let {code})` runs code in one (a Q-expression written there; a name's value is
itself, a list too).

**Tail calls.**  A call in tail position (a function's last expression, through `if`, `do`, `let` and `eval`)
takes its caller's place, so a tail-recursive loop runs in constant space.  Other calls nest 10,000 deep at most:
deeper is an error.

**Errors are values that stop what they reach.**  `(error "message")` makes one; a function called with an error as
an argument is that error (it isn't run); `do`, `let`, `while` and the rest stop at one.  `(try expr handler)` is
expr's value, or, if that's an error, the handler's, evaluated with `&err` the message (a function handler is called
with it); `(try expr)` is NIL then.  `(error-message e)` is an error's message.  Built-ins and fexprs get errors as
values (`error?`, `type-of`).

**Control.**  `if`, `and`, `or` (short-circuited: the value that decided them, `(or x 0)` x unless it's NIL),
`<=>` (on a number's sign, any number of cases), `do`, `while`, `(each f list)` or `(each {x list} body...)`,
`(dotimes n f)` or `(dotimes {i n} body...)`, `(range [from] to [step])`; `map`, `filter`, `foldl`, `foldr`, `any?`,
`all?`, `find`, `count` (built in) and the library's `cond`, `case` and the rest.
A list's items (`fst`, `nth`, `last` ... and what passes them on, as `map`) are as they're written, not evaluated.

**Data.**  Numbers: integers of any size, fixed decimals (`3.14159_26535`), rationals (`720/84`), complex numbers,
and many bases (`#xff`, `#b101`, `#16rFF`, balanced and negative ones; `(to-str n "x")`).  A sum or product is
complex if either number is, else rational, else fixed, else an integer; a quotient is exact (a rational, or an
integer when it's whole; `(/ x)` is 1/x).  Strings (`+` joins a string, first, and anything after it as print shows
it, `(+ "n=" 5)`; with anything else first, `+` adds numbers only; `substring`, `str-split`, `str-join`, `format`,
`str-upper` ...), characters (`char-code`, `code-char`, `alpha?` ...), atoms, symbols (`to-sym`, `gensym`), lists,
and hashes (keys are atoms, strings or integers; tags make them or their entries private, locked, read-only or not
NIL).  A hash is called to look a key up: `(h :k)` is the value at `:k`; a function there is a method, applied to
the arguments that follow with `&0` the hash (`(obj :add 3)`; fewer than its formals: partially applied), and
`hash-call` does the same.  Buffers are bytes, changed in place (`(buffer 16)`, `(buffer "text")`; `(b i)` is byte `i`,
`buffer-put`, `buffer-fill`, `buffer-copy`, `read-buffer`): a hash or a buffer is shared, one value wherever it's
been given; any other value is never changed (a built-in makes a new one).  `type-of` names a value's type; `num?`, `int?`, `string?` and the other type tests are
NIL for anything else.  `cmp`, `<`, `>` and `sort` order every kind of value: numbers, characters, strings, atoms,
symbols, lists, T, then the rest, each by its value.  An index or a count is a whole number (`2.0` too); an index
outside a list or a string (`nth`, `item-at`, `subset`, `substring`, `char-at`) is an error, and a count past its end
takes what there is.

**Input and output.**  `print` (a string's text as it is, spaces between, a newline after) and `write` (no spaces,
no newline); `repr` is a value as the REPL shows it.  Streams: `(open path [:read | :write | :append | :update])`, `close`,
`read-line`, `read-byte`, `read-all`, `print-to`, `write-to`, `seek`, `tell`, and `stdin`, `stdout`, `stderr`.
`(output-of expr...)` is what the expressions printed.  `save` writes a value to be read back; `load` runs a file;
`read` turns text into expressions.

**The system** (what the Hydra-16 has and a PC has too, so a program runs on both).  Files: `read-file`, `read-lines`,
`write-file`, `append-file`, `ls`, `dir` and `stat` (a hash: `:name`, `:length`, `:dir`, `:mtime`), `exists?`, `dir?`,
`file?`, `mkdir`, `remove`, `rename`, `copy-file`, `cd`, `cwd`, `glob` (rc's `*`, `?` and `[...]`).  Programs: `run`
(its exit code), `sh` and `sh-out` (a line for the shell, with input if it's given), `spawn`, `wait`, `kill`,
`pid`.  The environment: `env`, `setenv`, `unsetenv`.  The clock: `time` (seconds since 2000, as the Hydra counts),
`date`, `date-parts`, `seconds-of`, `ticks` and `tick-rate` (200 a second), `sleep` (seconds, a fraction too),
`clock` (seconds since the program started, to the millisecond).  Keys: `key` (raw: a character, or an atom for the
terminal's keys, `:up` ...) and `key?`.
Bits and bytes: `bit-and`, `bit-or`, `bit-xor`, `bit-not`, `shl`, `shr`, `bit?`, `hex`, `bin`, `lo`, `hi`, `word`,
`bytes`, `from-bytes`, `read-bytes`, `write-bytes`.  A failure is the Hydra's error: its text after the name it's
about (`x: not found`) and its code, `(error-code e)` (`:noent`, `:exist`, `:notempty` ...; a program's own errors can
have one: `(error "msg" :code)`; a `try` handler has it as `&code`).  `(platform)` and `(hydra?)` say where it runs.

**Drawing and windows.**  `surface` makes a rectangle of pixels, `surface-line`, `surface-text`, `surface-cells` and others draw on it,
`picture` reads one from a PNG or a BMX file (the Hydra's), and `surface-png` makes a PNG.  `window` opens a window, `window-show` shows a
surface in it, and `window-event` is what its reader does: keys, text, the mouse, another size, close.  Windows are
[SDL](https://www.libsdl.org) 3's (zlib licence), by the package ppy.SDL3-CS (MIT), and loaded only when a program opens one.  They've been
tried on Windows only, not yet on Linux or macOS, though the package has their libraries.

**The library.**  `lib/globals.dl`, loaded first: list functions, `cond` and `case`, math and string helpers (its most
used, `fst`, `map`, `foldl`, `sum`, `==`, `not`, `1+` ..., are built in: `LibraryBuiltins.cs`),
`sort-desc`, `best-of`, `use` (a library loaded once: `(use "dice")`) ...  `lib/dice.dl`: dice for games.
`lib/screen.dl`: the terminal's screen (`cls`, `at`, `color`, `bold`, `cursor-off` ...).  `lib/harn.dl` and `lib/cngh.dl` are
example programs.

Others, each loaded by its name (`(use "events")`); `reference.md`, section 5, has them whole:

    events      what happens, and what's to be done then: keys, timers, connections, Ctrl-C, a program's own events;
                a handler can wait in the middle, and other things go on meanwhile
    idml        IDML, the grid's markup language, read into lists and written again
    looks       How a page's elements are shown: IDML's looks and palettes
    layout      A page laid out in rows of characters, by its looks
    ansi        such rows as a terminal's text, with ANSI's attributes and colours
    textsurf    The grid's text browser
    surf        ... and its graphical one: in a window, with pictures and the mouse
    video       drawing on a surface, with the words of hylang's video library
    ninep       9P2000, Plan 9's file protocol: a client, and a file server made of functions
    grid        documents at SURFs (grid!host/path), by five verbs (select, create, update ...), over 9P
    page        a document as a page: its elements, and its code, run in a closed scope
    talk        a server's conversation with a page's reader, over several pages, written as one function

All but `events` and `video` are the grid, a prototype of another web, after Dylan Beattie's talk "The Web That Never Was".  To try
it, from danlang's folder, in two windows:

    dotnet run -- grid/serve.dl                     its demonstration site, for this machine alone (Ctrl-C ends it)
    dotnet run -- grid/textsurf.dl grid!localhost/      a text browser (? has its keys, q ends it)
    dotnet run -- grid/surf.dl grid!localhost/          a graphical one, in a window (the same keys, and the mouse)

These libraries' tests are `tests/grid/run.dl` (some start a server, so `danlang` has to be on the path).  The Hydra-16's
hylang doesn't have them yet.

## The regression suite

`tests/regress/`: `run.dl` loads `harness.dl` (`check`, `check-error`: fexprs) and then each test file: `reader`,
`eval`, `scope`, `control`, `errors`, `lists`, `strings`, `numbers`, `hashes`, `types`, `io`, `system`, `bits`,
`buffers` and `library`.  Every
built-in and every library function has checks; a new one should too.  The suite is in danlang itself, so another
implementation of the language (hylang, on the Hydra-16) can run it as it is.

## The compatibility corpus and the benchmarks

`tests/compat/cases/`: programs (`name.dl`, run as a program, or `name.repl`, the REPL's input) whose whole output,
stdout, stderr and the exit status, is kept beside each (`name.out`): what this interpreter does, to the byte, its
traces and quirks too, so a change to how it does it (a faster way) can be checked to change nothing.  A bundle is a
build with `lib/` beside it (`tests/compat/compat.sh bundle DIR`); `compat.sh check DIR` runs every case with it and
shows what differs, `compat.sh diff A B` compares two bundles, and `compat.sh expect DIR` keeps the outputs of a new
case (from the build whose behaviour is the one to keep).  `bench/run.sh A B ...`: the benchmarks' times with each
bundle, and each one's speed-up against the first's.
