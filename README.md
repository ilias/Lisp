# Lisp for .NET

Lisp is a Scheme interpreter written in C# for .NET 10.
It focuses on practical Scheme development with a fast VM path, a rich Scheme standard library, macro support, and direct .NET interoperability.

For full language and runtime reference details, see [docs/reference.md](docs/reference.md).
For implementation details and contributor-oriented notes, see [docs/architecture.md](docs/architecture.md).

## Documentation Map

- New to the project: start here in `README.md`
- Complete documentation catalog: [`docs/index.md`](docs/index.md)
- Fast onboarding path: `docs/getting-started.md`
- Browser REPL interface: `docs/web-ui.md`
- Editor language server: `docs/language-server.md`
- Web API and autocomplete: `docs/api-reference.md`, `docs/autocomplete.md`
- Autocomplete quick reference: `docs/autocomplete-quick-reference.md`
- Focused language guide: `docs/language.md`
- Focused standard library guide: `docs/standard-library.md`
- Focused interop guide: `docs/interop.md`
- Focused REPL guide: `docs/repl.md`
- Compact examples with source/test mapping: `docs/examples.md`
- Full language and standard library details: `docs/reference.md`
- VM/compiler/runtime internals: [Architecture and bytecode VM](docs/architecture.md#bytecode-vm)
- Practical recipes: `docs/reference.md` -> `Cookbook`
- Feature coverage overview: `docs/reference.md` -> `Compatibility Snapshot`

If you are onboarding a new contributor, the fastest path is:

1. Read Quick Start in this file.
2. Run `tests.ss` once.
3. Skim `docs/architecture.md` source layout before editing runtime code.

## Why This Project

- Run Scheme code on .NET with minimal setup.
- Use a substantial Scheme library loaded from `init.ss` and `lib/`.
- Mix Scheme and .NET through reflection-based interop.
- Choose between interactive REPL workflows and script-driven CLI workflows.

## Quick Start

### 1. Build

```sh
dotnet build
```

### 2. Start the REPL

```sh
dotnet run
```

### 3. Run a script

```sh
dotnet run tests.ss
```

At startup, `init.ss` and `lib/` are copied and loaded automatically.

## Editor Language Server

The standalone LSP server provides completion, hover, open-buffer definition
lookup, and non-evaluating reader diagnostics to compatible editor clients.
Run it from the repository root:

```sh
dotnet run --project Lisp.LanguageServer
```

See the [language server guide](docs/language-server.md) for supported
capabilities and current limitations. A dedicated VS Code extension is not
included yet.

## Web Interface

`Lisp.Web` runs the interpreter behind a small browser-based REPL (ASP.NET Core minimal API + a static HTML page), with one isolated `InterpreterHost` per browser session.

```sh
dotnet run --project Lisp.Web
```

Then open `http://localhost:5000` (or the port shown at startup).

Enter a complete expression to evaluate it; **Shift+Enter** inserts an indented
line, and Enter continues an expression with an unmatched opening bracket. Auto-indent
can be disabled in **Settings**; it also applies to new lines in the second editor.
Brackets and strings auto-pair. The editor highlights Scheme syntax and matching
brackets, reports the cursor position, and marks source locations for evaluation
errors. When an error has a location in an unchanged editor buffer, **Go to error**
returns to that location. Select code and use **Run selection** or **Ctrl+Enter** (Command+Enter on
macOS) to evaluate only that selection; with no selection, the shortcut runs the whole expression.
The editor keeps the expression for further changes, and **Alt+Up/Down**
or the history buttons recall earlier expressions. Clear output without changing
definitions, or reset the session to start over. Sessions are shared by tabs in the
same browser and expire after inactivity.
Use **Stop** to request cancellation of a running evaluation, including one recovered
after a refresh. Cancellation is cooperative: blocking .NET interop may not stop
immediately, and side effects already performed are not rolled back.
At wide desktop sizes, the editor and console appear side by side; use **Stack panels**
in the top bar to place the console below the editor, or adjust **Editor width** with the slider
(including its arrow keys). Smaller screens stack them automatically. Drag the divider
or use its arrow, Home, and End keys to resize the panels in either layout. Use
the console's bottom-right resize handle to adjust its height directly. Use
**Focus** on a panel to temporarily hide the other panel; use it again to return.
Use **Settings** for **Text size**, **Theme** (dark or light), and session reset.
The browser remembers text size, theme, panel width, and whether the
**Examples & tutorial** sidebar is open. The sidebar is closed initially;
on smaller screens it appears below the workspace when opened.
Editor tabs each retain their own primary and secondary buffers and undo histories;
use **+**, **Rename**, **Duplicate**, the move arrows, and **Close** to manage them.
Drag tabs to reorder them, or right-click a tab (Shift+F10 on a focused tab) for
save, rename, duplicate, close, and close-all actions. Closing all creates an empty
tab and asks for confirmation before discarding nonempty buffers.
A dot indicates that either buffer differs from its last opened or downloaded content;
downloading does not guarantee that the browser saved the file. All editor tabs share the same
interpreter session. Switching tabs is disabled during an evaluation.
**Import JSON/CSV** inserts quoted data at the caret without evaluating it. JSON
objects and arrays become tagged `json-object` and `json-array` lists, JSON null
becomes `json-null`, and booleans and strings keep their types. JSON numbers
become exact Scheme integers or rationals (negative zero remains inexact).
CSV rows become lists of strings. Imports are limited to 1 MB, with numeric
tokens capped at 4,096 digits; CSV uses strict comma/quote parsing and preserves
embedded newlines.
**Settings** also offers opt-in draft recovery for all editor tabs in the current browser tab.
Drafts are kept in browser session storage, which survives refresh but normally ends
when the tab closes; duplicated tabs may start with a copy. **Clear saved drafts**
removes the saved copy without changing the editors; another edit saves them again.
Turning recovery off clears the saved copy.

Console output is grouped by evaluation, with copy-all and filter actions. Each
run can be copied or rerun after confirmation; rerunning repeats its side effects
in the current session. **Export console** downloads the retained output as text.
The console's **Max lines** field sets the total displayed text lines across its
entries (default 1,000). Newer entries take priority, and a partially displayed entry
shows its first lines. Changing the limit updates retained entries without rerunning
them. Copy and export use displayed text and include a notice when truncated.
The console retains a bounded recent history. Examples show expected
results and can be loaded, run, or copied; the mini-lesson demonstrates defining
and reusing a function.

Open **More tools** for templates, formatting, suggestions, file actions,
and performance tools. The editor offers categorized templates, nested-bracket colors, line comment
toggling (Ctrl/Command+/), and a **Suggest** button for common Scheme forms and
procedures. Suggestions appear near the caret while typing; use Up/Down to choose,
Enter or Tab to accept, Escape to dismiss, and Alt+D for documentation on the
selected suggestion. **Suggest** refreshes bindings
from the current idle session (up to 4,096 symbols, with 30 matches shown). Prefix
matches are followed by fuzzy subsequence matches, ranked within each group by
acceptances during the current page visit.
Result symbols known to the suggestion list link to `:doc`. **Find & replace**
and templates operate on the last-focused editor.
**Split editor** opens a second expression editor; its contents are retained when
hidden, and its Run button or the default Ctrl/Command+Enter shortcut evaluates its selection or text.
**Indent code** adjusts leading whitespace, while Undo/Redo (Ctrl/Command+Z and
Ctrl/Command+Shift+Z) keep a bounded edit history. **Format code** reflows Scheme
forms; surrounding layout at comments is preserved while nested forms are formatted,
and incomplete input or unsupported reader syntax is rejected without changing the buffer.
**Search history** searches expressions submitted in this page, with the most
recent 100 matches available to restore. **Rename identifier** replaces
matching tokens in both buffers, including shadowed bindings and quoted symbols;
it does not alter live session bindings. **Vim / Emacs editor** opens the
last-focused buffer in a separate CodeMirror editor; Apply copies the changes
back. The guided tutorial checks each step in the current session.
The **Problems** panel checks both editors as you type for reader issues such as
unclosed parentheses and strings, invalid ranges, and unknown reader dispatches.
It also lists the latest located evaluation error. Select a problem or use
Ctrl/Command+G (by default) to jump to the next one. Checks do not evaluate code
or expand ranges; they are bounded to 100 reader problems per editor and do not
validate every numeric literal, macro, binding, or semantic error.

**Library browser** searches the web profile's startup procedures, primitives,
and macros by name or documentation. Select an entry to see its signature and
documentation (including examples when available), or insert its name into the
last-focused editor. Choose **Session bindings** to browse up to 4,096 current
session names, including redefinitions; this view does not show values or current
documentation. Reload or reopen the browser to refresh the list.

**Commands** opens a searchable command palette (default Ctrl/Command+Shift+P).
Use **Settings → Keyboard shortcuts** to record or clear shortcuts for its
commands; changes are saved in browser local storage. Ctrl, Command, or Alt
combinations, Shift with a non-printing key, and function keys are supported,
except shortcuts used by the editor. Browser- or system-reserved
shortcuts may not be available. Run and next-problem shortcuts apply when an editor has focus.

The header reports evaluation and server connection status. If the server
disconnects, a retry banner preserves the editor workspace and unsaved tab
drafts. Reconnecting checks the session, resumes recovery when possible, and
creates a fresh session if the previous session has expired.

The browser can install Lisp Lab and cache its static interface for offline
access after an online visit. Evaluations and session data still require the
server. Console runs can be pinned or filtered, and displayed results can be
copied or exported individually.

Simple printed list results can be expanded as a tree, or as a table for
rectangular lists. ANSI SGR foreground/background colors and bold are displayed
in console output. A result of the following form offers **Show drawing**:

```scheme
'(canvas 200 120
   (rect 10 10 70 40 "#ff0000")
   (line 0 0 199 119 "#000000")
   (circle 120 60 20 "#008800")
   (text 10 100 "Hello" "#000000"))
```

Coordinates are pixels; colors use six-digit hex strings. Canvas dimensions are
1–2,048 pixels, with at most 256 drawing commands. **Edit drawing** opens a
shape editor: choose a shape and click the canvas to add it, then export Scheme
data or PNG, or insert the Scheme data into the active editor.
List results include JSON export; tagged JSON imports can be exported back with
their data types. Finite-decimal rationals are supported; repeating rationals,
symbols, and other unsupported values are rejected instead of being coerced.
CSV export is offered only for rectangular tables of strings.

Each run shows server elapsed time, approximate process-wide allocated bytes
(which can include other sessions), and browser request time including network
overhead. Server elapsed time includes any debugger pause. **Compare editors**
runs both buffers once, sequentially in the current session, after confirmation:
their side effects persist and can affect later results. **Profile expression**
executes the selected expression once using `:profile`, then shows a bounded
function call tree with inclusive timings and call counts. The tree can be
downloaded as JSON; child and parent times overlap, and primitive operations are
included in their enclosing procedure's time. **Session stats** runs `:stats`.

The generated CodeMirror bundle and its license are included for offline use.
To update it after changing the pinned dependencies, run `npm ci` followed by
`npm run build:editor` in `Lisp.Web`.

Enter `:help` for REPL commands, or use **Help & docs** to browse the bundled
guides, with a section list, in-guide search, formatted content, and clickable
guide links. `:doc NAME`, `:env`, `:expand`, `:time`, `:disasm`, `:stats`,
`:profile`, `:bench`, and `:history` operate on the current session. Use
**Open in editor** to edit a local Scheme file without running it, or **Load file**
or `:load` to choose and evaluate one; server paths are not accepted. **Save editor**
downloads the last-focused buffer as a Scheme file. `:quit`
and `:exit` start a fresh web session.

For interactive debugging, evaluate `(debug #t)` and set a breakpoint with
`:break NAME` or a safe condition such as `:break NAME (> x 100)`. Conditions
support numeric comparisons and `and`, `or`, and `not`; they cannot execute
arbitrary Scheme code. At a pause, use **Continue**, **Step into**, **Step
over**, **Step out**, **Stop**, **Locals**, **Backtrace**, and **Watch local
names**, or the equivalent REPL commands `:continue`, `:step`, `:next`, and
`:finish`. Watches display captured local values without evaluating Scheme
expressions. Conditional breakpoints on VM procedures pause at procedure entry,
so parameter names in the condition are in scope. Step over runs through nested
procedure calls; step out continues until the current procedure returns.
The pause countdown shows when it will be cancelled; resetting the session also
cancels it. The examples include recursion, list filtering, macros, and a
.NET interop sample; interop runs on the server, so only evaluate code you trust.

### Run in a container

```sh
docker build -f Lisp.Web/Dockerfile -t lisp-web .
docker run --rm -p 8080:8080 lisp-web
```

Then open `http://localhost:8080`.

`publish.ps1` also builds the `lisp-web` container image alongside the CLI's `lisp` image (skip both with `-SkipContainer`, or override names with `-ContainerImage`/`-WebContainerImage`).

Publishing requires [Pandoc](https://pandoc.org/installing.html) and
[Typst](https://github.com/typst/typst#installation) in `PATH`. By default, it
generates HTML and PDF copies of the Markdown documentation in each platform's
publish directory. PDF pages use reduced margins and show the source Markdown
filename in the header:

```powershell
.\publish.ps1 -SkipContainer
```

Omit `-SkipContainer` to include the container builds and pushes. To skip PDF
generation (and the Typst requirement), use `-GeneratePdf:$false`:

```powershell
.\publish.ps1 -SkipContainer -GeneratePdf:$false
```

> **Security note:** the interpreter exposes full .NET interop (`call`, `call-static`, `new`, reflection) from Scheme code, so evaluating untrusted input is inherently a code-execution surface. `Lisp.Web` uses the `core` primitive profile to reduce built-in capabilities, but it is not a hard sandbox. Only expose it on a trusted network, and run it in a container with no unnecessary capabilities, mounts, or network access if you expose it publicly.

## Common CLI Workflows

Use `--` to pass arguments through `dotnet run` to the interpreter:

```sh
dotnet run -- --eval "(+ 1 2)"
dotnet run -- --load script.ss --eval "(main)"
dotnet run -- --lib-path ./lib --load app/main.ss
dotnet run -- --primitive-profile core --eval "(+ 1 2)"
dotnet run -- --benchmark 3
dotnet run -- --batch < expressions.ss
dotnet run -- -l script.ss -e "(main)"
dotnet run -- --primitive-profile=core --eval "(+ 1 2)"
dotnet run -- -p=full --eval "(+ 1 2)"
dotnet run -- -- --file-that-starts-with-dash.ss
```

CLI options can be repeated where it makes sense (for example multiple `--load` or `--lib-path`).
If load/eval actions fail, the process exits with a non-zero status.

Values can be passed either as a separate token (`--eval "..."`) or inline (`--eval="..."`).

## CLI Option Reference

The interpreter accepts positional script files and explicit command actions.
Actions are executed in the exact order provided on the command line.

| Long Option | Short Alias | Meaning |
| --- | --- | --- |
| `--help` | `-h` | Print help and exit |
| `--version` | `-v` | Print version and exit |
| `--no-init` | `-n` | Skip loading `init.ss` |
| `--quiet` | `-q` | Suppress startup banner and init status output |
| `--verbose-startup` | `-V` | Show init loading status output |
| `--stats` | `-s` | Print execution stats after each expression |
| `--no-color` | `-C` | Disable ANSI color output |
| `--no-string-quotes` | — | Omit quotes around strings in displayed results |
| `--primitive-profile NAME` | `-p NAME` | Primitive profile: `core` or `full` (default `full`) |
| `--load FILE` | `-l FILE` | Load and evaluate a Scheme file (repeatable) |
| `--eval EXPR` | `-e EXPR` | Evaluate a Scheme expression (repeatable) |
| `--benchmark N` | — | Run a built-in benchmark loop `N` times and exit |
| `--batch` | — | Read Scheme expressions from stdin, evaluate them, and exit |
| `--lib-path DIR` | `-L DIR` | Add a directory to `load` search paths (repeatable) |

Both long and short options also support inline `=` value forms:

- `--primitive-profile=core`
- `-p=core`
- `--eval="(+ 1 2)"`

Positional script files are also supported and run in sequence with `--load` and `--eval` actions.

### CLI Parsing Behavior

- `--` ends option parsing. Every token after it is treated as a positional script file.
- Unknown options return a parse error and include a suggestion when there is a close match.
- `--primitive-profile` is validated strictly. Unsupported names fail with an error listing valid profiles.
- Options that require a value fail fast when the value is missing.
- Options that do not accept values fail when passed with `=`.

### Exit Behavior

- No script actions: starts interactive REPL.
- Any script action (`FILE`, `--load`, `--eval`): executes actions in order and exits.
- Any failed file load or eval action: returns non-zero exit code.

## REPL Basics

The prompt is `lisp>`.
The REPL auto-submits once parentheses are balanced.

```scheme
lisp> (+ 1 2)
3

lisp> (define (fact n)
...   (if (= n 0) 1 (* n (fact (- n 1)))))
lisp> (fact 5)
120
```

### REPL Commands

```text
:help                 Show command help
:env [pattern]        Show environment bindings
:doc NAME             Show docs for a symbol
:expand EXPR          Show macro-expanded form without evaluating
:load FILE            Load and run a Scheme file
:time EXPR            Run expression and print elapsed time
:disasm NAME [MODE]   Disassemble a procedure binding (mode: auto|full|compact)
:history [N]          Show recent submissions
:quit / :exit         Exit the REPL
```

During debugger pauses, you can also use `:continue`, `:step`/`:next`, `:backtrace`, and `:locals` to inspect execution. When a frame is paused, Scheme code can evaluate against that frame via `call-static 'Lisp.Program 'SetCurrentDebugEnvironment` and `call-static 'Lisp.Program 'EvalInCurrentDebugEnvironment`.

`Ctrl+C` interrupts active evaluation. At an idle prompt, `Ctrl+C` exits the REPL.

### Trace Formatting (Optional)

Trace output can be tuned live from Scheme:

```scheme
(trace #t)
(trace-clear)
(trace-add 'fib)

(trace-indent #t)     ; indent call/return lines by call depth
(trace-code #t)       ; append call-site expression metadata
(trace-source #t)     ; append source location metadata
(trace-compact #t)    ; collapse noisy repeated primitive trace lines
(trace-compact-min 6) ; summarize runs of 6+ repeated primitive events
```

For ready-to-use presets, see the Tracing Cookbook in `docs/repl.md`.

## Language Coverage (High-Level)

This interpreter supports a broad practical subset of R5RS/R7RS, including:

- Core forms: `define`, `lambda`, `if`, `cond`, `case`, `begin`, `set!`, `let`, `let*`, `letrec`, `letrec*`, `do`
- Macros: native `macro`, plus `define-syntax` and `syntax-rules`
- Local macro scope: `let-syntax`, `letrec-syntax`
- Continuations and control: `call/cc-full`, `dynamic-wind`, generators
- Multiple values and helpers: `receive`, `case-lambda`, `cut`, `cute`
- Numbers: exact/inexact numeric tower, radix conversion, integer division variants, bit operations
- Data structures: pairs/lists (including dotted pairs), vectors, strings, chars, records, hash tables
- Error handling: `try`, `throw`, R7RS-style `error`, `raise`, `with-exception-handler`, `guard`

## Notable Runtime Capabilities

- Dotted pair/improper list semantics are implemented end-to-end.
- Module/import behavior supports modern import-set combinators (`only`, `except`, `rename`, `prefix`).
- Module tables are interpreter-local for better isolation.
- VM coverage is strong, with tree-walk fallback instrumentation and reporting.
- Stats tooling supports reset, total reporting, and fallback attribution.
- REPL history persists across sessions.

## .NET Interoperability

You can create and manipulate .NET objects directly from Scheme.

### Common Interop Primitives

- Conversion: `->string`, `->int`, `->double`, `->bool`
- Type/reflection: `typeof`, `cast`
- Member access: `.`, `.!`, `..`
- Calls/constructors: `new+`, `call+`, `call-static+`
- Enums and arrays: `enum`, `list->array`, `array->list`

### Module Example

```scheme
(define sb (new 'System.Text.StringBuilder "hello"))
(. sb 'Length)                  ; 5
(.! sb 'Capacity 100)

(define dt (new+ 'System.DateTime 2024 1 1))
(. dt 'Year)                    ; 2024

(define arr (list->array 'System.String '("a" "b" "c")))
(array->list arr)               ; ("a" "b" "c")
```

## Module System

You can organize code with `define-library` and `import`.
Both library-style and compatibility import forms are supported.

### Example

```scheme
(define-library 'math-utils 'square)
(module-define 'math-utils 'square (lambda (x) (* x x)))

(import 'math-utils)
(square 5)                      ; 25

(import '(rename math-utils (square sqr)))
(sqr 6)                         ; 36
```

Import name collisions are explicit errors, not silent overwrites.

## Embedding From CSharp

Use `InterpreterHost` for host-driven evaluation.

```csharp
using Lisp;

var host = new InterpreterHost(primitiveProfile: "full", statsEnabled: false);
host.AddLibraryPath("./lib");
host.LoadInitFromBaseDirectory();

var value = host.Eval("(+ 1 2 3)");
Console.WriteLine(value); // 6

host.EvalFile("examples.ss");
```

Each `InterpreterHost` instance owns its interpreter context, improving isolation for multi-host scenarios.

## Project Layout

### Engine (C#)

- `source/Interpreter.cs`: CLI entry point and REPL
- `source/InterpreterHost.cs`: embeddable host API
- `source/InterpreterContext.cs`: interpreter-local context
- `source/Program.cs`: top-level evaluation and startup flow
- `source/Prim.cs`: built-in primitives and .NET interop
- `source/Util.Parser.cs`: reader/parser
- `source/Util.Printer.cs`: printer and formatting
- `source/BytecodeISA.cs`: VM instruction set
- `source/BytecodeCompiler.cs`: compiler to bytecode
- `source/Vm.cs`: VM execution engine

### Scheme Standard Library

- `init.ss`: startup loader
- `lib/`: Scheme modules (numbers, strings, vectors, ports, records, macros, continuations, hash tables, and more)

## Testing and Validation

The repository includes:

- `tests.ss`: core Scheme regression suite
- `examples.ss`: runnable examples
- `scripts/cli-integration.ps1`: CLI integration checks

A quick smoke test is:

```sh
dotnet run tests.ss
```

A quick CLI integration check is:

```powershell
pwsh ./scripts/cli-integration.ps1
```

A quick fallback smoke check is:

```powershell
pwsh ./scripts/fallback-smoke.ps1
```

To run the same smoke workload against the Release build explicitly:

```powershell
pwsh ./scripts/fallback-smoke.ps1 -Configuration Release
```

## Troubleshooting

- If `load` cannot find a relative file, it resolves relative to the currently evaluated source first, then runtime base and working directory.
- Unknown `#` reader dispatch forms are errors (strict reader behavior).
- For script mode failures, inspect exit code and error output; failures return non-zero.

## License and Author

Author: Ilias H. Mavreas
