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
- Full-document synchronization for open, change, and close events.

The initial server does not index unopened workspace files, evaluate source,
report unbound identifiers, or provide formatting and rename operations.
Completion and definition lookup are intentionally scoped to the interpreter's
startup bindings and currently open buffers.
