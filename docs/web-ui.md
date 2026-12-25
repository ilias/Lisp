# Web UI Guide

Lisp Lab is a browser-based Scheme editor and REPL. This guide explains the interface, session behavior, and tools available in the web workspace.

## Start here

Enter an expression such as \`(+ 1 2 3)\` in the editor and press **Enter** or **Run expression**. Results and printed output appear in the console. To continue a multi-line form, press **Enter** while the input is incomplete; use **Shift+Enter** to insert a line break.

When the primary editor is empty, choose a quick example to load it without running it. The example shows its expected result. **Examples & tutorial** opens more samples and a guided lesson. The welcome panel links to examples and help. Dismiss it when you are ready; **Settings → Getting started** shows it again.

Definitions persist between evaluations. For example, run the definition first, then call it:

\`\`\`scheme
(define (square x) (* x x))
(square 5)
\`\`\`

The primary and secondary editors and editor tabs share the same session. Browser tabs using the same session share its definitions. The console's **Clear output** only clears the console; **Reset session** discards the session's definitions and starts a fresh interpreter, leaving console output intact. A notice appears if a previous session is no longer available and a fresh one is created.

## Editors and buffers

- Use **Run expression** to evaluate the entire primary editor, even when text is selected, or use **Run selection** to evaluate only highlighted code. The run hint beneath the buttons describes the current choices. Ctrl/⌘+Enter runs the selection if present, or the active editor otherwise.
- **Split editor** opens a second editor; **Run second expression or selection** evaluates its contents or selection.
- Use **+** to add a buffer and **Tab actions** to rename, duplicate, move, or close it. Drag tabs to reorder them. A tab's context menu also offers buffer actions.
- **Editor tools** contains templates, suggestions, comment toggling, code indentation and formatting, history search, identifier rename, undo/redo, and a Vim/Emacs editing view. **File** groups file actions, while **Analysis & debug** contains comparison, profiling, and session stats.
- The primary editor uses CodeMirror for line numbers, wrapping, and syntax-highlighted text. Fold a multiline form with its gutter arrow or **Editor tools → Fold / unfold at cursor**. Buffer tabs mark unsaved changes with a dot and expose the state to assistive technology.
- **Find / replace** searches or replaces text in the active editor.
- **Open in editor** opens a browser-selected file as a buffer. **Load file** evaluates a browser-selected Scheme file. These actions read the file selected in the browser; they do not let you enter an arbitrary path on the server.
- **Save editor** downloads the last-focused buffer. A dot on a tab indicates changes since it was opened or downloaded.
- **Import JSON/CSV** inserts data as quoted Scheme code at the caret; it does not evaluate the imported data. JSON objects and arrays become tagged \`json-object\` and \`json-array\` lists, and JSON null becomes \`json-null\`. JSON numbers are represented as exact integers or rationals where possible; negative zero remains inexact. CSV rows become lists of strings. Imports are limited to 1 MB, and JSON numbers to 4,096 digits.

Identifier rename is textual: it replaces matching tokens in both editor buffers, including shadowed bindings and quoted symbols. It does not update the live interpreter session. Formatting preserves layout around comments; unsupported reader syntax and incomplete input are rejected.

## Completion and problems

Suggestions appear as you type. The selected suggestion shows its signature, documentation, and example when available. They include prefix and fuzzy matches; use Up/Down to move, Enter or Tab to accept, Escape to close, and Alt+D to open details for the selected suggestion.

Use **Symbol info** or F1 to show documentation for the symbol at the caret, including built-in procedures and macros such as `set-of`. Documentation may include argument descriptions where provided by the library. When an example template is available, insert it without evaluating it: a standalone symbol is replaced, otherwise the example is added after the current line. For a known macro, **Expand form** shows the expansion of the complete call at the caret; if only a template is available, **Expand example** expands that template. Expansion uses the current session's macro definitions, so evaluate a new macro definition first. It does not evaluate the resulting code and also appears in the console history. **Go to definition** or F12 navigates to a matching definition in any open editor buffer. These language tools synchronize open buffers with the server; they do not inspect unopened files.

The **Problems** panel combines reader errors, best-effort semantic warnings, and the latest located evaluation error in both editors. Warnings can flag possibly unbound names, known procedure argument counts, and some malformed forms. They use session bindings and open buffers, but cannot account for every macro, unopened file, or runtime change; they do not execute code. **Next problem** moves to the next listed issue.

Evaluation errors from an unchanged editor appear beside the code with the reported message, a suggested next step, and a link to the relevant reference section. When the error can be mapped to the editor, its line and column are shown and **Go to error** selects the location. The guidance disappears if that editor changes or another tab is selected; the console retains the error. Suggestions are hints, not guaranteed fixes, and are not available if the guidance request fails.

## Console and results

Use the console search field to filter output. **Max lines** limits the displayed text across retained entries, favoring newer output; increase the limit to reveal more. Copy and export use the displayed text, including a truncation notice when present. You can copy or rerun an individual evaluation; rerunning asks for confirmation because it can repeat side effects.

The console header shows whether an evaluation is ready, running, paused, or stopped, or whether the workspace is busy with another operation. Runs show their local start time and can be pinned (up to 10) to prevent automatic removal as newer runs arrive. **Pinned only** filters the console to pinned runs. Pins last until the console is cleared or the page is reloaded; the line limit can still hide older pinned output. Use **Output options → Jump to run** to open and navigate to a retained run. Each result can be copied or exported as displayed, and long results can be expanded or collapsed.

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

On wide screens, the editor and console sit side by side; narrower screens stack them automatically. Drag the divider, or focus it and use the arrow keys, to resize the panels. **Focus** expands either panel. **Stack panels** switches between side-by-side and stacked layouts.

The top bar offers **Examples & tutorial**; **Explore** opens help and docs, the library browser, and commands. **Settings** controls text size, theme, beginner workspace, reduced motion, auto-indent, and optional draft recovery. Beginner workspace hides the File, Editor tools, and Analysis & debug groups; turn it off in Settings to restore them. The high-contrast theme uses a dark, high-contrast palette. Reduced motion also honors the browser's system preference.

Draft recovery is opt-in and stores editor drafts in this browser tab's session storage; clearing drafts removes the saved copy, and closing the tab clears it. Duplicated browser tabs may inherit a copy. **Keyboard shortcuts** records shortcuts for command-palette actions; some browser or operating-system shortcuts cannot be intercepted. **Commands** opens a searchable, categorized command palette. Use the star beside a command to favorite it; favorites and the five most recently used commands are saved in this browser.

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
| F1 | Show symbol information |
| F12 | Go to definition |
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
