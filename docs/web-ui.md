# Web UI Guide

Lisp Lab is a browser-based Scheme editor and REPL. This guide explains the interface, session behavior, and tools available in the web workspace.

## Start here

Enter an expression such as \`(+ 1 2 3)\` in the editor and press **Enter** or **Run expression**. Results and printed output appear in the console. To continue a multi-line form, press **Enter** while the input is incomplete; use **Shift+Enter** to insert a line break.

The welcome panel links to examples and help. Dismiss it when you are ready; **Settings → Getting started** shows it again.

Definitions persist between evaluations. For example, run the definition first, then call it:

\`\`\`scheme
(define (square x) (* x x))
(square 5)
\`\`\`

The primary and secondary editors, editor tabs, and other browser tabs share the same session in this browser. **Clear output** only clears the console. **Reset session** discards the session's definitions and starts a fresh interpreter.

## Editors and buffers

- Use **Run expression** to evaluate the editor contents, or highlight code and use **Run selection** to evaluate only that selection.
- **Split editor** opens a second editor; **Run second expression or selection** evaluates its contents or selection.
- Use **+** to add a buffer and **Tab actions** to rename, duplicate, move, or close it. Drag tabs to reorder them. A tab's context menu also offers buffer actions. Closing prompts for confirmation only when the affected tabs have unsaved changes.
- **More tools** contains templates, suggestions, comment toggling, code indentation and formatting, history search, identifier rename, undo/redo, and a Vim/Emacs editing view.
- **Find / replace** searches or replaces text in the active editor.
- **Open in editor** opens a browser-selected file as a buffer. **Load file** evaluates a browser-selected Scheme file. These actions read the file selected in the browser; they do not let you enter an arbitrary path on the server.
- **Save primary editor** or **Save second editor** downloads the last-focused editor in the current tab; focus the other editor to change the save target. Each editor is saved separately. A dot on a tab indicates changes since it was opened or downloaded.
- The browser warns before leaving when a buffer has unsaved changes, including changes in the advanced editor. Browser support and interaction requirements vary; save important work to a file.
- **Import JSON/CSV** inserts data as quoted Scheme code at the caret; it does not evaluate the imported data. JSON objects and arrays become tagged \`json-object\` and \`json-array\` lists, and JSON null becomes \`json-null\`. JSON numbers are represented as exact integers or rationals where possible; negative zero remains inexact. CSV rows become lists of strings. Imports are limited to 1 MB, and JSON numbers to 4,096 digits.

Identifier rename is textual: it replaces matching tokens in both editor buffers, including shadowed bindings and quoted symbols. It does not update the live interpreter session. Formatting preserves layout around comments; unsupported reader syntax and incomplete input are rejected.

## Completion and problems

Suggestions appear as you type. They include prefix and fuzzy matches; use Up/Down to move, Enter or Tab to accept, Escape to close, and Alt+D to open documentation for the selected suggestion.

The **Problems** panel shows a count and lists reader diagnostics and the latest located evaluation error in both editors. Count changes are also announced to screen readers. A plus sign means the reader checks were truncated. Reader checks do not execute code and are not a complete syntax or semantic analysis. **Next problem** moves to the next listed issue.

Evaluation errors can include suggested next steps, such as checking an unbound name or argument count. Suggestions are hints, not guaranteed fixes.

## Console and results

Use the console search field to filter output. Active search and pinned-only filters are shown above the console header; **Reset filters** clears both, even while Output options is open. **Max lines** limits the displayed text across retained entries, favoring newer output; increase the limit to reveal more. Copy and export use the displayed text, including a truncation notice when present. You can copy or rerun an individual evaluation; rerunning asks for confirmation because it can repeat side effects.

Runs show their local start time and can be pinned (up to 10) to prevent automatic removal as newer runs arrive. **Pinned only** filters the console to pinned runs. Pins last until the console is cleared or the page is reloaded; the line limit can still hide older pinned output. Each result can be copied or exported as displayed, and long results can be expanded or collapsed.

Depending on the result, the console can display lists as trees or tables, export list data as JSON, or export rectangular string tables as CSV. JSON export rejects values it cannot represent without loss, such as symbols and non-terminating rationals.

A Scheme result beginning with \`(canvas width height ...)\` can be rendered as a drawing. Canvas forms support \`line\`, \`rect\`, \`circle\`, and \`text\` commands with six-digit hexadecimal colors. Dimensions are limited to 2,048 pixels and drawings to 256 commands. **Edit drawing** allows adding shapes, undoing the last shape, exporting Scheme or PNG, and inserting the Scheme form into the active editor.

**Compare editors** evaluates both editor contents once, in order, in the current session; definitions and other side effects may change the session. **Profile expression** runs the current expression once and displays a bounded call tree. Timings are inclusive, so a child call's time is also included in its parent. **Export profile JSON** downloads the profile. Session stats include server elapsed time and approximate process-wide allocations.

## Debug an evaluation

Enable breakpoints with \`(debug #t)\`, then use **Breakpoint** in the paused debugger panel or the REPL command \`:break NAME\`. Conditional breakpoints support numeric comparisons and the boolean operators \`and\`, \`or\`, and \`not\`; arbitrary Scheme expressions are not evaluated as conditions.

When an evaluation pauses:

- **Continue** resumes execution; **Step into**, **Step over**, and **Step out** advance at different levels.
- **Locals** and **Backtrace** inspect the current pause.
- **Watch local names** reads captured values from the current frame without evaluating expressions and refreshes at later pauses.
- Add or update a breakpoint in the debugger panel, or list breakpoints.
- **Stop** requests cancellation; **Reset session** also ends the current session.

Paused evaluations are cancelled after five minutes. Cancellation is cooperative: a blocking .NET call can take longer to stop, and completed side effects are not undone. See the [REPL guide](repl.md) for command-line debugger commands and [interop](interop.md) for .NET access.

## Workspace and preferences

Drag the editor/console divider, or focus it and use the arrow keys, to resize the panels. **Focus** expands either panel. **Stack panels** switches between side-by-side and stacked layouts.

**Explore** opens examples and the tutorial, help and docs, and the library browser. Dismiss open menus with Escape or by clicking outside. **Settings** controls text size, theme, auto-indent, and optional draft recovery. Draft recovery is opt-in and stores editor drafts in this browser tab's session storage; clearing drafts removes the saved copy, and closing the tab clears it. Duplicated browser tabs may inherit a copy. **Keyboard shortcuts** records shortcuts for command-palette actions; the configured editor run shortcut appears next to the run controls. Some browser or operating-system shortcuts cannot be intercepted. **Commands** opens a searchable command palette.

The header reports evaluation, session, and server connection state. If the server becomes unavailable, a retry banner appears without clearing editor tabs or unsaved drafts. When the server returns, the UI checks the session: active evaluations resume or recover, and an expired server session is replaced with a fresh session.

On supported browsers, Lisp Lab can be installed from the browser's install menu. After an online visit completes the offline shell installation, the editor interface can reopen without the server; evaluations, session data, and server-backed documentation remain unavailable until it reconnects. Only static interface files are cached, not evaluations or session responses. Draft recovery still uses the separate opt-in tab-only setting.

| Shortcut | Action |
| --- | --- |
| Enter | Run, or continue an incomplete expression |
| Shift+Enter | Insert a new line |
| Ctrl/⌘+Enter | Run the selection or expression |
| Ctrl/⌘+G | Go to the next problem |
| Ctrl/⌘+/ | Toggle line comments |
| Alt+↑ / Alt+↓ | Browse expression history |
| Alt+D | Show documentation for the selected completion |
| Ctrl/⌘+Shift+P | Open the command palette |

Command shortcuts can be changed under **Settings → Keyboard shortcuts**. Ctrl is used on Windows/Linux and Command on macOS.

## Learn and find reference

- **Examples & tutorial** offers runnable samples and a short tutorial. Tutorial checks evaluate code in the current session; restarting the tutorial does not reset that session.
- **Library browser** searches startup procedures, primitives, and macros with their documentation. Choose **Session bindings** to browse up to 4,096 names in the current idle session, including definitions and redefinitions. This view does not show their values or current documentation; reopen or reload it to refresh.
- **Help & docs** provides guide selection, a table of contents, in-guide search, and links between documents.
- Read [Getting started](getting-started.md), the [language guide](language.md), the [standard library guide](standard-library.md), the [REPL guide](repl.md), or the full [reference](reference.md).

## Trust and server execution

Scheme evaluations run on the server. Only use the interface with code you trust, especially when running .NET interop or operations that access files or networks. Browser file pickers provide files selected by the user; they do not expose arbitrary server-side paths.
