# Autocomplete and Suggestions

The Web UI combines server completions with local suggestions. The server
provides interpreter-aware results, including the current editor's open-buffer
language context; the client adds local symbol and usage-ranked matches.

## Request flow

As the caret moves or text changes, the client extracts the nonempty token
prefix immediately before it. A selection or empty prefix hides the list. When
the session is idle, the browser synchronizes the current editor buffer and
sends `POST /api/complete` with the session ID, prefix, document URI and text,
document version, and zero-based line and character position.

The server validates the session and context, then asks the language service
for matching interpreter and open-buffer symbols, completion details, and
diagnostics. The API response contains `items` and `diagnostics`. If the
session is evaluating, the request conflicts; if server suggestions cannot be
loaded, the UI reports that status and still builds its local suggestions.

The client combines the server results with local matches, removes duplicate
labels, and displays up to 30 entries. Prefix matches are ranked before fuzzy
subsequence matches; accepted suggestions gain ranking weight for the current
page visit. The first entry is selected.

## Using the list

- Use Up and Down to change the selection.
- Press Enter or Tab to insert the selected name.
- Press Escape to close the list.
- Use Alt+D to show documentation for the selected suggestion.

Completion entries can include a kind (`Function`, `Keyword`, or `Variable`),
signature/detail text, and documentation. The detail panel also shows an
example template when one is available.

## API forms

The prefix-only form remains available for clients without editor context:

```json
{ "sessionId": "session-id", "prefix": "def" }
```

It searches the session environment, removes shadowed duplicate names, sorts
exact matches before shorter and then alphabetically ordered names, and returns
up to 50 entries. The Web UI uses the richer open-document form, described in
the [HTTP API reference](api-reference.md#completion).

## Scope and fallback behavior

Suggestions are best-effort. They reflect session bindings and the current
open editor buffer, not every file in a workspace. The browser also contributes
local symbol suggestions, so completions can remain useful when the server is
unavailable or the session is busy. Session-backed language features are
unavailable until the server reconnects.

See the [Web UI guide](web-ui.md) for user workflows and the
[language-server guide](language-server.md) for language-service limits.
