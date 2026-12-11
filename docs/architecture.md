# Architecture and Contributor Notes

This document collects implementation details that are useful for contributors, embedders, and anyone working on the interpreter internals.
For a quick setup and runtime workflow guide, see [getting-started.md](getting-started.md).
For user-facing language and library behavior, see [reference.md](reference.md).

## Index

- [Source Layout](#source-layout)
- [Evaluation Pipeline](#evaluation-pipeline)
- [Bytecode VM](#bytecode-vm)
- [Number Types](#number-types)

## Source Layout

The source is primarily split between the C# engine under `source/` and the Scheme standard library under `lib/`.
The standalone stdio language server lives in `Lisp.LanguageServer/`; see
[language-server.md](language-server.md) for its protocol features and scope.

### C# Runtime (`source/`)

| File | Responsibility |
| --- | --- |
| `source/Interpreter.cs` | Console entry point and REPL |
| `source/InterpreterHost.cs` | Instance-oriented host orchestration for CLI/REPL execution |
| `source/InterpreterContext.cs` | Thread-local interpreter context for active program and macro state |
| `source/InterpreterRuntime.cs` | Runtime-scoped REPL state, history, and cancellation handling |
| `source/InitCacheStore.cs` | Process-wide init-file cache snapshots |
| `source/Program.cs` | Init loading, top-level evaluation, stats |
| `source/RuntimeIsolationChecks.cs` | C# helper checks for interpreter state isolation |
| `source/Util.cs` | Reflection helpers and shared utilities |
| `source/Util.Parser.cs` | S-expression reader / parser |
| `source/Util.Printer.cs` | Printer, pretty-printer, numeric display |
| `source/Expressions.cs` | AST nodes and tree-walk evaluation |
| `source/Prim.cs` | Built-in procedures and runtime interop |
| `source/Numeric.cs` | Exact numeric tower and arithmetic helpers |
| `source/BytecodeISA.cs` | Bytecode instruction set: `OpCode`, `Instruction`, `Chunk`, `VmClosure` |
| `source/BytecodeCompiler.cs` | Compiler: tree of `Expression` nodes to `Chunk` bytecode |
| `source/Vm.cs` | VM execution engine (`Execute`) and disassembler |
| `source/Macro.cs` | Macro storage and `syntax-rules` expansion |
| `source/CoreTypes.cs` | Core runtime types such as `Symbol`, `Closure`, and `Pair` |
| `source/Environment.cs` | Lexical environments and tail-call trampoline token |
| `source/Continuations.cs` | Full continuation support |
| `source/Exceptions.cs` | Lisp-specific exception and error object types |
| `source/GlobalUsings.cs` | Shared framework imports |

This keeps parsing, macro expansion, numeric semantics, VM execution, and host integration isolated enough to evolve independently.

### Scheme Library (`lib/`)

The standard library is loaded via `init.ss` and includes modular categories:

- `macros.ss`: Core `let`, `cond`, `case`, `and`, `or`, `do` loops.
- `numbers.ss`: Math primitives like `gcd`, `lcm`, rounding, shifting, logic.
- `pairs.ss`, `vectors.ss`, `strings.ss`, `chars.ss`: Data structure primitives.
- `filesystem.ss`, `ports.ss`: I/O, output, and file operations.
- `records.ss`: Dynamic typed structures mapping to `define-record-type`.
- `continuations.ss`: `call/cc-full`, `dynamic-wind`, loops, sequences.
- `hashtables.ss`: Mutable dictionary bindings for Scheme.

## Evaluation Pipeline

Ordinary expression evaluation follows this path:

```text
Input string
     │
     ▼
 Util.Parse()                     →  object tree (Pair / Symbol / literal)
     │
     ▼
 Macro.Check()                    →  macro-expanded object tree
     │
     ▼
 Expression.Parse()               →  typed AST (Expression subclass tree)
     │
     ▼
 BytecodeCompiler.CompileTop()    →  Chunk (bytecode + constant pool)
     │
     ▼
 Vm.Execute(chunk, env)           →  result object
     │
     ▼
 Util.Dump()                      →  printed representation
```

There are exceptions to this pipeline. Top-level `macro` and `define-syntax`
forms register macro definitions directly. In the normal `Program.Eval` path,
an expanded top-level `DEFINE` is handled by `Define.Eval` rather than by a
top-level bytecode chunk; its value expression is evaluated through the AST
path, although a lambda value creates a compiled `VmClosure`. Other forms,
such as `define-library`, can invoke AST evaluation from a VM instruction.

## Bytecode VM

Lisp Lab uses this project's own **stack-based Scheme bytecode VM**, implemented
in C# and hosted by .NET. It is not the .NET Common Language Runtime's IL
instruction set, and a Scheme `Chunk` is not a .NET assembly. The .NET runtime
executes the VM's C# dispatch loop; the VM in turn executes Scheme instructions.
Ordinary expressions are compiled to chunks at evaluation time. Lambda
bodies are compiled into chunks, including nested prototypes when a lambda is
compiled within another chunk, and executed when called. Some paths still use
the AST evaluator as described below.

### Components and data flow

| Component | Responsibility |
| --- | --- |
| Reader and macro expander | `Util.Parse` reads Scheme data; `Macro.Check` expands macros before `Expression.Parse` constructs the typed AST. |
| `BytecodeCompiler` | Walks `Expression` nodes, emits instructions, patches branch targets and builds nested lambda prototypes. |
| `OpCode` and `Instruction` | An opcode and one integer operand describe each instruction. Operands are indexes, counts, or jump targets depending on the opcode. |
| `Chunk` | Holds the instruction list, constants, symbols, nested prototypes, primitive delegates, AST nodes, and source metadata for one compiled unit. |
| `Vm` and `CallFrame` | `Vm.Execute` dispatches instructions using an operand stack and a call-frame stack. Each frame tracks its chunk, program counter, environment, stack base, and debugging/profiling metadata. |
| `VmClosure` and `Env` | A closure combines a compiled lambda chunk with the environment captured when the lambda is created. Calls extend that environment with parameter bindings. |
| `Primitive` and AST evaluator | Primitives are C# delegates used for built-in operations; the AST evaluator handles fallback expressions and other special runtime paths. |
| `InterpreterContext` | Holds runtime context for debugging, profiling, interruption, source information, and execution counters. |

These are in-process runtime components. The browser UI sends requests to the
web server, which executes Scheme through the same interpreter; the bytecode
VM does not run inside the browser.

### Chunks, stacks and environments

`Chunk.Code` is a list of `Instruction` values, not a serialized byte stream.
The operand refers to the appropriate per-chunk table: for example,
`LOAD_CONST` indexes `Constants`, `LOAD_VAR` indexes `Symbols`, and
`MAKE_CLOSURE` indexes `Prototypes`. `SourceMap` parallels the instruction
list, mapping instructions to expressions for disassembly and diagnostics.
`Params`, `Arity`, `RootExpr`, and `SourceBody` retain lambda and source
information.

Each `Vm.Execute` invocation starts with a growable operand array and a
top-level call frame. Instructions push intermediate values, pop operands,
and leave results on the stack. A call to a `VmClosure` extends the captured
lexical environment and enters the closure's chunk; a non-tail call pushes a
frame, while a tail call reuses the current frame. The VM limits its own call
stack to 10,000 frames. A return restores the caller's stack base and pushes the
returned value.

`Env` stores bindings by interned symbol. `LocalEnvironment` links to an outer
environment: lookups and `set!` walk outward until they find the binding.
Because a closure retains its environment, it can read and update bindings
after the scope in which it was created has returned.

### Instruction Set

| Opcode | Operand | Description |
| --- | --- | --- |
| `LOAD_CONST` | constant index | Push a constant from the chunk's constant pool |
| `LOAD_VAR` | symbol index | Look up a variable in the current environment and push it |
| `STORE_VAR` | symbol index | Pop stack top, mutate an existing binding (`set!`), push symbol |
| `DEFINE_VAR` | symbol index | Pop stack top, create a new binding in the current environment, push symbol |
| `POP` | — | Discard the top of the operand stack |
| `JUMP` | target offset | Unconditional branch to an instruction index |
| `JUMP_IF_FALSE` | target offset | Pop top; jump if it is `#f`, otherwise fall through |
| `RETURN` | — | Pop return value, restore caller frame, push return value to caller |
| `MAKE_CLOSURE` | prototype index | Capture current env and compiled prototype, then push `VmClosure` |
| `CALL` | argc | Call the procedure `argc` positions below the stack top |
| `CALL_LIST` | — | Call a procedure using a prebuilt argument list |
| `TAIL_CALL` | argc | Call in tail position; reuse the current frame for a `VmClosure` |
| `TAIL_CALL_LIST` | — | Tail-position call using a prebuilt argument list |
| `PRIM` | packed `primIdx << 16` with `argc` | Call a built-in C# primitive directly |
| `PRIM_LIST` | primitive index | Call a primitive using a prebuilt argument list |
| `DEFINE_LIBRARY` | AST node index | Execute `define-library` form through dedicated VM opcode |
| `EVAL` | — | Evaluate a runtime datum as Scheme code in the current environment |
| `INTERP` | AST node index | Fall back to tree-walk evaluation for unsupported forms |

The list-call variants are emitted when call arguments include a `,@` splice;
the compiler first builds an argument list. `PRIM` packs the primitive index
into the high 16 bits and the argument count into the low 16 bits. For
`JUMP_IF_FALSE`, only Scheme `#f` takes the false branch.

`INTERP` is an escape hatch for expressions not handled by the compiler.
It evaluates the stored AST node and resolves any resulting tail-call thunks.
`DEFINE_LIBRARY` also calls the stored AST node's evaluator, even though it
has its own opcode. `EVAL` compiles and executes a non-null datum in the current
environment; string values first go through `Program.Eval`. Consequently,
seeing a VM instruction does not mean every operation it invokes runs
exclusively in the dispatch loop.

### A small example

Define and inspect an identity function in the REPL:

```scheme
(define (vm-id x) x)
:disasm vm-id full
```

The compiled lambda body loads `x` from its environment (`LOAD_VAR`) and
returns it (`RETURN`). Conceptually, a call such as `(vm-id 42)` loads the
procedure and argument, then uses `CALL 1`. The VM binds `x` to `42` in a new
environment, executes the lambda chunk, and returns `42` to the caller.
Disassembly also shows source sections and operands; exact formatting and
indexes depend on the chunk and selected display mode.

### Tail-Call Optimization (TCO)

For a `VmClosure`, `TAIL_CALL` reuses the current `CallFrame` in place: it overwrites the `Chunk`, `Pc`, `Env`, and `StackBase` fields rather than pushing a new frame. Compiled mutually recursive and `named let` loops can therefore run without growing the VM call stack with each tail call.

Calls to a tree-walk `Closure` can return `TailCall` tokens, which the VM
resolves in a trampoline. Primitive calls invoke C# delegates directly rather
than pushing a VM closure frame. Frame reuse applies to VM closures; it is not
a guarantee that arbitrary host or AST calls consume no .NET stack space.

### Debugging and instrumentation

The VM uses source mappings and call-site metadata for Scheme stack traces,
debugger pauses, and the disassembler. `InterpreterContext` records counters
such as primitive calls, tail calls, environment frames, `INTERP` execution and
tree-walk closure calls. Interrupt and cancellation checks occur at recorded
iterations, including VM closure calls; cancellation is cooperative and cannot
necessarily interrupt a blocking host call immediately.

Use `:disasm NAME [auto|full|compact]` to inspect a named procedure, and
`:stats` or `:profile` to inspect runtime behavior. See the [REPL guide](repl.md)
and the [`disasm` reference](reference.md#disasm--bytecode-disassembler) for
options and examples.

## Number Types

| C# type | Scheme type | Exactness | Notes |
| --- | --- | --- | --- |
| `System.Int32` | integer | exact | `42`, `-7` |
| `System.Numerics.BigInteger` | integer | exact | automatic overflow promotion |
| `Lisp.Rational` | rational | exact | `p/q` struct, normalized |
| `System.Double` | real | inexact | 64-bit IEEE 754; shortest round-trip printing |
| `System.Numerics.Complex` | complex | inexact | `a+bi` literals |

Real numbers print as the shortest decimal string that round-trips back to the same `double` value. Whole-number doubles always include a decimal point as an inexactness marker (`3.0` to `3.`, `100.0` to `100.`). Special values are `+inf.0`, `-inf.0`, and `+nan.0`.

The arithmetic tower promotes as required: `int` to `BigInteger` on overflow, `int`/`BigInteger`/`Rational` to `double` when mixed with an inexact operand, and any numeric type to `Complex` when mixed with a complex operand.

### BigInteger: Automatic Overflow Promotion

When an `Int32` operation would overflow, the result is promoted transparently to `System.Numerics.BigInteger`. Demotion back to `Int32` happens automatically when the value fits.

```scheme
(+ 2147483647 1)            ; => 2147483648
(- (+ 2147483647 1) 1)      ; => 2147483647
(expt 2 100)                ; => 1267650600228229401496703205376
(** 2 100)                  ; alias for expt
(! 30)                      ; exact factorial result
(fib 100)                   ; exact Fibonacci result
```

BigInteger literals are parsed automatically when a numeric literal exceeds the `Int32` range:

```scheme
99999999999999999999
(exact? 99999999999999999999) ; => #t
```

### Rational: Automatic Exact Fractions

`Lisp.Rational` is a C# struct holding two `BigInteger` fields (`Numer`, `Denom`) kept in normalized form: the GCD is divided out, the denominator is positive, and values with denominator `1` are demoted back to `Int32` or `BigInteger`.

Integer division `/` returns a `Rational` whenever the result is not whole:

```scheme
(/ 1 3)              ; => 1/3
(/ 4 2)              ; => 2
(exact? (/ 1 3))     ; => #t
```

`inexact->exact` converts a `double` to the exact `Rational` represented by the IEEE-754 bit pattern:

```scheme
(inexact->exact 0.1)  ; => 3602879701896397/36028797018963968
(inexact->exact 0.5)  ; => 1/2
```

### Complex: Inexact Pairs

`System.Numerics.Complex` provides hardware-speed complex arithmetic. All complex values are inexact. Operations that produce a result with a zero imaginary part still return a `Complex` unless the constructor was given an exact `0`:

```scheme
(make-rectangular 3.0 0.0)  ; => 3.+0.i
(make-rectangular 3   0)    ; => 3
```

Complex numbers are printed in `a+bi` form with trailing dots on whole-number components to signal inexactness:

```text
3+4i        prints as  3.+4.i
1.5-2.5i    prints as  1.5-2.5i
+i          prints as  0.+1.i
```