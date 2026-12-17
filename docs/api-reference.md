# Lisp.Web HTTP API

The Web UI and its HTTP API are hosted by `Lisp.Web`. JSON request and response
properties use camel case. Unless noted otherwise, request bodies use
`Content-Type: application/json`.

The API is intended for the bundled browser client. It has no separate
authentication layer; do not expose the server to untrusted networks or submit
code you do not trust. Scheme evaluation can use .NET interop and access
server-side resources.

## Endpoints

| Method and path | Purpose |
| --- | --- |
| `GET /api/health` | Server health (`status`, `utc`). |
| `GET /api/docs/{name}` | Read an allowlisted Markdown guide as `text/plain`. Guide names match the Web UI documentation selector. |
| `POST /api/session` | Find or create a session. Body: `{ "sessionId": "..." }`; a missing or expired ID creates a session. Returns `{ "sessionId": "..." }`. |
| `POST /api/session/status` | Check a session. Body: `{ "sessionId": "..." }`; returns `{ "valid": false, "state": "expired" }` or `{ "valid": true, "state": "..." }`. |
| `POST /api/eval` | Evaluate Scheme code or a REPL command. See [Evaluation](#session-and-evaluation). |
| `POST /api/stop` | Request cancellation of a specific running evaluation. |
| `POST /api/reset` | Start a new interpreter session; returns its `sessionId`. |
| `POST /api/debug` | Resume a paused evaluation or request a debugger action. |
| `POST /api/debug/state` | Get current debugger/session evaluation state. |
| `POST /api/symbols` | List bindings for an idle session. |
| `POST /api/complete` | Get completion suggestions, optionally with open-document context. |
| `POST /api/errors/suggest` | Get suggestions for a supplied error message. |
| `GET /api/library` | List library entries, optionally filtered by `category` and `search`. |
| `GET /api/library/categories` | List library categories and entry counts. |
| `POST /api/profile/analyze` | Analyze a function profile report. |
| `POST /api/language/document` | Update open-document text and return diagnostics. |
| `POST /api/language/document/close` | Remove a document from language-service state. |
| `POST /api/language/hover` | Get symbol information at an open-document position. |
| `POST /api/language/definition` | Find a definition at an open-document position. |

Unknown documentation names return `404`. The `/api/docs` route serves only
Markdown files bundled from `docs/`; it does not read arbitrary filesystem
paths.

## Session and evaluation

The session lifecycle requests use `{ "sessionId": "..." }`. Sessions are
isolated interpreter instances; the browser UI shares one session across its
editor tabs.

Evaluation request:

```json
{
  "sessionId": "session-id",
  "code": "(+ 1 2)",
  "isFile": false,
  "fileName": null,
  "operationId": "0123456789abcdef0123456789abcdef"
}
```

`sessionId` may be omitted when `operationId` is omitted; the server creates or
reuses a session. `isFile` defaults to `false`. `fileName` is optional source
metadata. `operationId` is an optional 32-character GUID in `N` format; when
provided, the request must refer to an existing session. The response includes
`sessionId`, `result`, `output`, `error`, `pause`, `errorSource`, `metrics`, and
`profile` (nullable fields are omitted or `null` according to JSON settings).
`metrics` contains `elapsedMs` and `processAllocatedBytes`.

`POST /api/stop` accepts `{ "sessionId": "...", "operationId": "..." }` and
returns `{ "requested": true }` or `{ "requested": false }`. Cancellation is
cooperative and does not roll back side effects.

Debugger requests have the shape
`{ "sessionId": "...", "operationId": "...", "action": "...", "argument": null }`.
The available actions depend on the paused debugger state; see the [REPL
guide](repl.md) and [Web UI guide](web-ui.md).

## Completion

Basic completion request:

```json
{ "sessionId": "session-id", "prefix": "def" }
```

The response contains `items`; each item has `label`, `kind`, `detail`,
`documentation`, and `sortIndex`. Kinds used by the client include `Function`,
`Keyword`, and `Variable`. The endpoint returns at most 50 session-binding
matches for this basic form.

To request completion and diagnostics for an open editor buffer, provide all
the context fields together:

```json
{
  "sessionId": "session-id",
  "prefix": "squ",
  "uri": "file:///editor/main",
  "text": "(define (square x) (* x x))\n(squ)",
  "version": 1,
  "line": 1,
  "character": 4
}
```

The context form returns `items` and `diagnostics`. Its `uri`, `text`, `version`,
`line`, and `character` fields are required together. Lines and character
positions are zero-based. The Web UI combines server results with local
fallback suggestions.

## Language tools

All language-tool requests include `sessionId`. The document update request is
`{ "sessionId": "...", "uri": "...", "version": 1, "text": "..." }`.
`version` must be non-negative. Close requests use `{ "sessionId": "...",
"uri": "..." }`. Hover and definition requests use
`{ "sessionId": "...", "uri": "...", "line": 0, "character": 0 }`.
Position fields are zero-based and must be non-negative.

Document updates return `diagnostics`; hover returns `hover` (possibly `null`),
and definition lookup returns `definition` (possibly `null`). These tools use
open buffers and do not index arbitrary unopened files. See the [language
server guide](language-server.md) for scope and limitations.

## Library, errors, and profiling

`GET /api/library` accepts optional `category` and `search` query parameters.
Search matches entry names and documentation without regard to case. The
response contains `entries`, the full set of `categories`, and the filtered
`total`. Each entry has `name`, `category`, and `documentation`.
`GET /api/library/categories` returns `{ "categories": [{ "name": "...",
"count": 0 }] }`.

`POST /api/errors/suggest` accepts
`{ "sessionId": "...", "errorMessage": "..." }`; the response contains
`suggestions` with `suggestion`, `explanation`, and `confidence` fields.
Suggestions are heuristic guidance, not guaranteed fixes.

`POST /api/profile/analyze` accepts a `profile` with `functions` and
`truncated`. Each function snapshot has `name`, `calls`, `inclusiveMs`, and
`children`. The response contains `hotspots`, `totalTimeMs`, `functionCount`,
and `coldFunctions`. Times are inclusive, so a child function's time is also
counted in its parent.

## Error behavior

Invalid or incomplete request data generally returns `400`; unknown sessions
return `404` on session-bound operations; requests that conflict with an
evaluation in progress may return `409`. The exact response is endpoint
specific and includes an `error` message when supplied by the handler.
