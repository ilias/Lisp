# REPL Guide

Use this page for quick REPL workflows.
For complete REPL behavior and examples, see [reference.md#repl-guide](reference.md#repl-guide).

## Start the REPL

```sh
dotnet run
```

The prompt is `lisp>`. Press Enter to submit a complete expression. For an
incomplete expression, Enter adds an indented continuation line marked `...`.
Up and Down move between input lines; at the first or last line they navigate
history. Home and End move within the current line. To submit after editing an
earlier line, move to the end of the last line and press Enter.

Ctrl+Z undoes an edit and Ctrl+Y redoes it. Pasted text is inserted as one
undoable edit. On terminals that support bracketed paste, multiline paste stays
in the editor until you press Enter. On other terminals, press F2, paste the
text, and press F2 again before reviewing and submitting it.

In an interactive terminal, press Tab after a symbol prefix to complete a
unique match. If there are multiple matches, press Tab twice to list them, then
use Up/Down (or Tab/Shift+Tab) and Enter to choose one. Escape closes the menu;
typing another key closes it and continues editing. Completion includes current
session bindings, macros, special forms, REPL commands, and paths after `:load`.
Paths are entered without quotes, including paths containing spaces.

The current procedure's signature is shown below the input when available.
Press F1 to show documentation for the symbol at the cursor. Press Ctrl+R to
search history, type a search term, and press Ctrl+R again for an older match.
Enter places the match in the input for editing; Escape cancels the search.

Continuation lines are indented according to their open delimiters, except inside
strings and block comments. Matching delimiters across input lines are
highlighted when the cursor is next to one; `--no-color` disables highlighting.
Long inputs scroll within the terminal, and the editor redraws after a resize.
Redirected input remains line-oriented and does not use these interactive
features.

## REPL Commands

```text
:help
:env [pattern]
:doc NAME
:infix NAME PRECEDENCE
:expand EXPR
:load FILE
:time EXPR
:disasm NAME [MODE]
:bench [N]
:history [N]
:history /pattern/
:quit / :exit
```

For example, `:infix modulo 2` enables `{10 modulo 3}` for this session.
`:env` displays registered infix operators and their precedence. Higher
precedence binds more tightly; the numeric library registers comparisons at 0,
`+` and `-` at 1, `*` and `/` at 2, and `**` and `^` at 3.
Equal-precedence operators associate left to right. See
[Infix Arithmetic](reference.md#infix-arithmetic) for details.

During a debugger pause, these commands are also available:

```text
:continue
:step       ; step into
:next       ; step over
:finish     ; step out of the current procedure
:backtrace
:locals
:break [NAME [IF CONDITION]]
```

In the web UI, **Profile expression** runs the selected expression once and
displays a bounded call tree with inclusive function timings and call counts.
Child timings are included in their parents. Use **Export profile JSON** to
download the measured tree; direct primitive operations are attributed to their
enclosing Scheme procedure.

Breakpoint conditions are restricted to variable references, numeric
comparisons (`=`, `<`, `<=`, `>`, `>=`), and boolean operators (`and`, `or`,
`not`); arbitrary Scheme code is not evaluated. Use `:break -NAME` to remove a
breakpoint or `:break clear` to remove all breakpoints. A condition on a VM
procedure is checked at procedure entry, after its parameters are bound. In the web debugger,
**Watch local names** reads values captured in the current frame without
evaluating expressions, and refreshes them at each subsequent pause.

When execution is paused, the runtime retains the current frame environment for inspection. From Scheme, you can use:

```scheme
(call-static 'Lisp.Program 'SetCurrentDebugEnvironment env)
(call-static 'Lisp.Program 'EvalInCurrentDebugEnvironment "(+ x 1)")
```

to evaluate an expression in the paused frame rather than only the global init environment.

`Ctrl+C` interrupts active evaluation. At an idle prompt, `Ctrl+C` exits the REPL.

## Trace Formatting

From Scheme, trace output can be tuned live:

```scheme
(trace #t)
(trace-clear)
(trace-add 'fib)

(trace-indent #t)   ; indent call/return lines by call depth
(trace-code #t)     ; append call-site expression metadata
(trace-source #t)   ; append source location metadata
(trace-compact #t)  ; collapse noisy repeated primitive trace lines
(trace-compact-min 6) ; only summarize runs of 6+ repeated primitive events
```

`trace-code` and `trace-source` are optional and off by default.
`trace-compact` is optional and off by default.

## Tracing Cookbook

Use these presets as copy/paste starting points.

### 1. Minimal trace (high signal, low noise)

```scheme
(trace #t)
(trace-clear)
(trace-add 'target-fn)
(trace-indent #t)
(trace-code #f)
(trace-source #f)
(trace-compact #f)
```

Best when you only need call and return values for one function.

### 2. Recursive debugging (understand call tree)

```scheme
(trace #t)
(trace-clear)
(trace-add 'target-fn)
(trace-add 'helper-fn)
(trace-indent #t)
(trace-code #t)
(trace-source #t)
(trace-compact #f)
```

Best for recursive procedures where you want to follow depth and call-site context.

### 3. Noisy primitives compacted (math-heavy workflows)

```scheme
(trace #t)
(trace-clear)
(trace-add 'target-fn)
(trace-add '+)
(trace-add '-)
(trace-add '*)
(trace-add '<=)
(trace-indent #t)
(trace-code #t)
(trace-source #f)
(trace-compact #t)
(trace-compact-min 6)
```

Best when primitive calls are extremely frequent and full per-call output is too verbose.

## Disassembler Output Notes

`:disasm NAME [MODE]` now prints a VM-oriented layout with:

- `PC` instruction index
- opcode column in readable long form or compact aliases (`ldc`, `ldv`, `jmp`, `ret`, ...)
- net stack effect (`+1`, `-1`, `0`); calls and primitive invocations account for their argument counts
- operand-stack depth (`SP`) on entry to each instruction, relative to the chunk's entry; `?` indicates conflicting depths at a control-flow join and `--` marks unreachable instructions
- basic-block labels (`BNNNN`), with conditional branches showing both their false target and fall-through block
- labeled operands (`const[N]`/`c[N]`, `sym[N]`/`s[N]`, `target=BNNNN`)
- readable primitive names such as `+/2`, with built-in descriptions where available
- short descriptions for all VM opcodes; call details include consumed arguments and result behavior
- optional per-instruction execution counts and total elapsed time

For example, `tail-call` shows that it reuses the current VM frame.
Disassembling a built-in primitive directly (for example, `:disasm +`) also
prints its short description when documented.

Disassembly mode can be selected per call:

```scheme
(disasm f)          ; auto
(disasm f 'full)    ; long opcodes + fuller detail text
(disasm f 'compact) ; short opcodes + denser details
(disasm-threshold 80) ; auto mode uses compact at 80+ instructions
(disasm-threshold)    ; read current threshold
```

Set source-label verbosity from Scheme when needed:

```scheme
(disasm-verbose #t)
(disasm-verbose #f)
```

`disasm-verbose` controls source-label verbosity only; it is independent from `disasm` mode (`auto`/`full`/`compact`).

### Per-instruction profiling

Instruction profiling is opt-in. Enable it before running the code to inspect:

```scheme
(disasm-profile #t)
(my-procedure 10)
(disasm my-procedure)
(disasm-profile #f)
```

Disassembly then includes cumulative execution counts and total elapsed time
for each instruction that ran. Profiling remains enabled across evaluations until
disabled; collected data remains available afterward. Clear the collected
counts and timings with `(disasm-profile 'reset)`. Timing includes per-opcode
timer overhead and is intended for comparison and hotspot discovery, not
benchmark-grade measurement.

## Implementation Mapping

| Area | Primary implementation |
| --- | --- |
| REPL loop and CLI | `source/Interpreter.cs` |
| REPL command handlers | `source/InterpreterHost.cs` |
| Command implementations (`doc`, `disasm`, etc.) | `source/Prim.cs` |
| Runtime history/cancellation state | `source/InterpreterRuntime.cs` |

## Validation

- Run regression suite: `dotnet run tests.ss`
- Run CLI integration checks: `pwsh ./scripts/cli-integration.ps1`

## Navigation

- Full REPL section: [reference.md#repl-guide](reference.md#repl-guide)
- Getting started workflow: [getting-started.md](getting-started.md)
- Debugging and introspection details: [reference.md#introspection](reference.md#introspection)
