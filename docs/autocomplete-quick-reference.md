# Autocomplete Quick Reference

| Action | Behavior |
| --- | --- |
| Type a token | Request language-aware suggestions for the current editor buffer. |
| Up / Down | Change the selected suggestion. |
| Enter / Tab | Insert the selected suggestion. |
| Escape | Close suggestions without inserting. |
| Alt+D | Show documentation for the selected suggestion. |

The Web UI combines server results with local matches and displays up to 30
items. Server results may include a kind, signature, documentation, and
diagnostics. When the server is unavailable or the session is busy, local
suggestions may still appear.

The browser sends `POST /api/complete` with `sessionId`, `prefix`, `uri`,
`text`, `version`, `line`, and `character`. Lines and character positions are
zero-based. See [Autocomplete and Suggestions](autocomplete.md) and the
[HTTP API reference](api-reference.md#completion).
