# Language Server

The standalone language server implements the Language Server Protocol (LSP)
over standard input and output. It can be used by editor clients that support
launching an LSP process; this repository does not yet include a VS Code
extension.

## Run

From the repository root:

```sh
dotnet run --project Lisp.LanguageServer
```

The server loads the bundled `init.ss` and `lib/` files at startup. LSP protocol
messages use standard `Content-Length` framing on stdin/stdout. Keep stdout
reserved for protocol traffic; diagnostics and interpreter startup output are
not written there.

## Supported features

- Completion from interpreter bindings, Scheme forms, and definitions in open
  documents.
- Hover documentation for built-in primitives and definitions in open
  documents.
- Go to definition for definitions in open documents.
- Reader diagnostics for malformed forms, unmatched closing delimiters, and
  unclosed expressions. Diagnostics do not evaluate the buffer.
- Warning diagnostics (LSP severity 2) for possibly unbound names, argument
  counts of unambiguously defined open-buffer procedures and reliably
  identifiable current session/library closures, and malformed `if`,
  `lambda`, and `set!` forms. Warnings point to the relevant name or target.
  Fixed and dotted-rest procedure parameters are recognized; bindings in
  lambdas, procedure bodies, and `let`, `let*`, `letrec`, `letrec*`, and
  named `let` are considered. Interpreter session bindings and top-level
  definitions in all open buffers are included, including forward references
  and definitions inside top-level `begin` forms.
- Full-document synchronization for open, change, and close events.

Semantic checks are best-effort, not a proof of runtime behavior. They are
skipped while reader errors exist. Quoted and quasiquoted data (including
unquotes), macro definitions and calls, unknown-call operands, library forms,
and several complex forms are not analyzed. Primitive arities and closure
subtypes with nonstandard calling behavior are not inferred. Arity checks are
suppressed when a name is reassigned in an open buffer or has an ambiguous
open-buffer definition, and lexical parameters/bindings shadow outer arities.
Session closure arities use the current fixed or dotted-rest parameter list;
session changes are reflected on the next diagnostics request. Bindings loaded
later or from unopened files may
therefore produce unbound-name warnings. Diagnostics are recomputed when
requested, but the server publishes only for the document receiving an
open, change, or close event; changes in another buffer do not republish it.

The server does not index unopened workspace files, evaluate source, or provide
formatting and rename operations. Completion and definition lookup are
intentionally scoped to startup/session bindings and currently open buffers.
