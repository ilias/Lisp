import { analyzeScheme, bracketAtCaret, evaluationErrorRange, invocationAt, readerDiagnostics } from "./editor.mjs?v=7";
    import { renderMarkdown } from "./docs.mjs";
    import { completions, completionMatches, symbolAt, symbolExample, exampleInsertion, newlineIndent, shortcutFromEvent, validShortcut, shortcutMatches, shortcutsConflict, formatShortcut, toggleComments, parseListResult, isTable, parseCanvasResult, importDataAsScheme, exportSchemeResultAsJson, exportSchemeTableAsCsv, parseAnsi, formatIndentation, formatScheme, renameIdentifiers, createEditorHistory, limitConsoleLines } from "./workspace.mjs?v=5";
    import { postJson as post, createSessionEnsurer } from "./session-api.mjs?v=3";
    import { showConfirm, showPrompt, showToast } from "./ui.mjs";
    import { createConnectionMonitor } from "./connection.mjs";

    let sessionId = localStorage.getItem("lisp-session-id") || null;
    let busy = false;
    let activeOperation = null;
    const history = [];
    let historyIndex = 0;
    let draft = "";
    const log = document.getElementById("log");
    const form = document.getElementById("form");
    const code = document.getElementById("code");
    const secondaryCode = document.getElementById("secondary-code");
    const secondaryHighlight = document.getElementById("secondary-highlight");
    const splitEditor = document.getElementById("split-editor");
    const toggleSplit = document.getElementById("toggle-split");
    const runSecondary = document.getElementById("run-secondary");
    const snippet = document.getElementById("snippet");
    const completion = document.getElementById("completion");
    const completionDoc = document.getElementById("completion-doc");
    const completionDetail = document.getElementById("completion-detail");
    const symbolInfoDialog = document.getElementById("symbol-info-dialog");
    const symbolInfoTitle = document.getElementById("symbol-info-title");
    const symbolInfoContent = document.getElementById("symbol-info-content");
    const symbolDefinitionButton = document.getElementById("symbol-definition");
    const symbolExamplePanel = document.getElementById("symbol-example");
    const symbolExampleCode = document.getElementById("symbol-example-code");
    const symbolExampleInsert = document.getElementById("symbol-example-insert");
    const symbolExpand = document.getElementById("symbol-expand");
    const symbolExpansion = document.getElementById("symbol-expansion");
    const symbolExpansionCode = document.getElementById("symbol-expansion-code");
    const findTools = document.getElementById("find-tools");
    const toggleFind = document.getElementById("toggle-find");
    const findText = document.getElementById("find-text");
    const replaceText = document.getElementById("replace-text");
    const findStatus = document.getElementById("find-status");
    const compareCode = document.getElementById("compare-code");
    const profileCode = document.getElementById("profile-code");
    const showStats = document.getElementById("show-stats");
    let activeEditor = code;
    let symbolNames = new Set(completions);
    const completionUsage = new Map();
    function newIdentifier() {
      return Array.from(crypto.getRandomValues(new Uint8Array(16)), value => value.toString(16).padStart(2, "0")).join("");
    }
    function createBuffer(name, primary = "", secondary = "") {
      return { id: newIdentifier(), name, primary, secondary, savedPrimary: "", savedSecondary: "", primaryHistory: createEditorHistory(primary),
        secondaryHistory: createEditorHistory(secondary), primaryStart: 0, primaryEnd: 0, secondaryStart: 0,
        secondaryEnd: 0, primaryScroll: 0, secondaryScroll: 0, historyIndex: history.length, historyAtEnd: true, draft: primary };
    }
    let buffers = [createBuffer("Tab 1")];
    let currentBuffer = buffers[0];
    function languageDocumentUri(buffer, editor) {
      return `lisp-web://buffer/${buffer.id}/${editor === code ? "primary" : "secondary"}`;
    }
    const editorHistories = new Map([[code, currentBuffer.primaryHistory], [secondaryCode, currentBuffer.secondaryHistory]]);
    const bufferTabs = document.getElementById("buffer-tabs");
    const bufferPanel = document.getElementById("buffer-panel");
    const newBuffer = document.getElementById("new-buffer");
    const renameBuffer = document.getElementById("rename-buffer");
    const closeBuffer = document.getElementById("close-buffer");
    const duplicateBuffer = document.getElementById("duplicate-buffer");
    const moveBufferLeft = document.getElementById("move-buffer-left");
    const moveBufferRight = document.getElementById("move-buffer-right");
    const tabMenu = document.getElementById("tab-menu");
    let draggedBuffer = null;
    const codeWrap = document.getElementById("code-wrap");
    const workspace = document.querySelector(".workspace");
    const main = document.querySelector("main");
    const sidebar = document.getElementById("learning-sidebar");
    const toggleSidebar = document.getElementById("toggle-sidebar");
    const mobileMenu = document.querySelector(".mobile-menu");
    const mobileMenuToggle = document.getElementById("mobile-menu-toggle");
    const mobileMenuPanel = document.getElementById("mobile-menu-panel");
    function closeMobileMenu() {
      delete mobileMenuPanel.dataset.open;
      mobileMenuToggle.setAttribute("aria-expanded", "false");
    }
    mobileMenuToggle.addEventListener("click", () => {
      const open = mobileMenuToggle.getAttribute("aria-expanded") !== "true";
      mobileMenuToggle.setAttribute("aria-expanded", String(open));
      mobileMenuPanel.dataset.open = String(open);
    });
    document.addEventListener("pointerdown", event => {
      if (!mobileMenu.contains(event.target)) closeMobileMenu();
    });
    document.addEventListener("keydown", event => {
      if (event.key === "Escape" && mobileMenuToggle.getAttribute("aria-expanded") === "true") {
        closeMobileMenu();
        mobileMenuToggle.focus();
      }
    });
    mobileMenu.addEventListener("click", event => {
      if (event.target instanceof Element && event.target.closest(".mobile-menu-panel button")) closeMobileMenu();
    });
    window.addEventListener("resize", () => {
      if (window.matchMedia("(min-width: 761px)").matches) closeMobileMenu();
    });
    const quickExamples = document.getElementById("quick-examples");
    const runHint = document.getElementById("run-hint");
    const executionState = document.getElementById("execution-state");
    const workspaceLayout = document.getElementById("workspace-layout");
    const editorWidth = document.getElementById("editor-width");
    const panelDivider = document.getElementById("panel-divider");
    const focusEditor = document.getElementById("focus-editor");
    const focusConsole = document.getElementById("focus-console");
    const openFileButton = document.getElementById("open-file-button");
    const loadFileButton = document.getElementById("load-file-button");
    const importDataButton = document.getElementById("import-data-button");
    const importDataFile = document.getElementById("import-data-file");
    const highlight = document.getElementById("highlight");
    const parenStatus = document.getElementById("paren-status");
    const cursorPosition = document.getElementById("cursor-position");
    const errorLocationStatus = document.getElementById("error-location-status");
    const inlineError = document.getElementById("inline-error");
    const inlineErrorTitle = document.getElementById("inline-error-title");
    const inlineErrorLocation = document.getElementById("inline-error-location");
    const inlineErrorMessage = document.getElementById("inline-error-message");
    const inlineErrorHint = document.getElementById("inline-error-hint");
    const inlineErrorJump = document.getElementById("inline-error-jump");
    let inlineErrorContext = null;
    const runSelection = document.getElementById("run-selection");
    const status = document.getElementById("status");
    const sessionLabel = document.getElementById("session-label");
    const sessionNotice = document.getElementById("session-notice");
    const submit = form.querySelector("button[type=submit]");
    const stopEvaluation = document.getElementById("stop-evaluation");
    const reset = document.getElementById("reset");
    const clear = document.getElementById("clear");
    const copy = document.getElementById("copy");
    const consoleSearch = document.getElementById("console-search");
    const consolePinned = document.getElementById("console-pinned");
    const runHistory = document.getElementById("run-history");
    const consoleAnnouncement = document.getElementById("console-announcement");
    const consoleFilterEmpty = document.getElementById("console-filter-empty");
    const consoleTruncated = document.getElementById("console-truncated");
    const runExample = document.getElementById("run-example");
    const copyExample = document.getElementById("copy-example");
    const exampleSelection = document.getElementById("example-selection");
    const previous = document.getElementById("previous");
    const next = document.getElementById("next");
    const fontSize = document.getElementById("font-size");
    const theme = document.getElementById("theme");
    const beginnerMode = document.getElementById("beginner-mode");
    const reduceMotion = document.getElementById("reduce-motion");
    const outputLines = document.getElementById("output-lines");
    const draftRecovery = document.getElementById("draft-recovery");
    const autoIndent = document.getElementById("auto-indent");
    const fileInput = document.getElementById("load-file");
    let fileAction = "load";
    const docsDialog = document.getElementById("docs-dialog");
    const docsSelect = document.getElementById("docs-select");
    const docsContent = document.getElementById("docs-content");
    const docsToc = document.getElementById("docs-toc");
    const docsSearch = document.getElementById("docs-search");
    const docsSearchPrevious = document.getElementById("docs-search-previous");
    const docsSearchNext = document.getElementById("docs-search-next");
    const docsSearchStatus = document.getElementById("docs-search-status");
    const allowedDocuments = new Set(Array.from(docsSelect.options, option => option.value).filter(name => name !== "help"));
    const debuggerPanel = document.getElementById("debugger-panel");
    const debuggerLocation = document.getElementById("debugger-location");
    const debuggerCountdown = document.getElementById("debugger-countdown");
    const debuggerDetails = document.getElementById("debugger-details");
    const debuggerWatchNames = document.getElementById("debugger-watch-names");
    const debuggerBreakpointSpec = document.getElementById("debugger-breakpoint-spec");
    let pause = null;
    let pauseTimer = null;
    let debuggerCountdownTimer = null;
    let pauseExpires = 0;
    let analyzedText = null;
    let editorAnalysis;
    let indentPositions = new Set();
    let editorErrorRange = null;
    let editorErrorMessage = "";
    let secondaryError = null;
    const readerCache = new Map();
    const languageVersions = new Map();
    const languageDiagnostics = new Map();
    const languageSyncTimers = new Map();
    const languageDirty = new Set();
    let symbolInfoContext = null;
    let displayedProblems = [];
    let problemsSignature = "";
    let activeConsoleRun = null;
    let consoleRunNumber = 0;
    let selectedExample = null;
    let docsMatches = [];
    let docsMatchIndex = -1;
    const webHelp = `# Welcome to Lisp Lab

Evaluate Scheme in your browser, inspect the result in the console, and keep building on definitions in the same session.

## Run your first expression

1. Select the expression editor and enter \`(+ 1 2 3)\`.
2. Press **Enter** or choose **Run expression**.
3. Read \`6\` in the console. Try \`(define (square x) (* x x))\`, then \`(square 5)\`; definitions remain available during this session.

Use **Examples & tutorial** for runnable samples and a short, checked lesson. Use **Help & docs** to browse the guides, search within a guide, or jump to a section.

## Everyday controls

- **Run selection** evaluates only highlighted code; without a selection, **Run expression** evaluates the editor contents.
- **Editor tools → Suggest** opens matching names with available signatures, documentation, and examples. Choose a suggestion with Up/Down, accept with Enter or Tab, dismiss with Escape, or press Alt+D for details.
- **Symbol info** or F1 shows documentation for the symbol at the caret; **Go to definition** or F12 navigates across open buffers. For macros, **Expand form** shows an expansion without evaluating it. These tools do not inspect unopened files.
- **Problems** lists reader errors, best-effort semantic warnings, and the latest located evaluation error. These checks do not run the code or guarantee that it will evaluate successfully.
- **Clear output** clears the console, not your definitions. **Reset session** starts fresh and removes the current definitions.

| Shortcut | Action |
| --- | --- |
| Enter | Run, or continue an incomplete expression |
| Shift+Enter | Insert a new line |
| Ctrl/⌘+Enter | Run the selection or expression |
| Ctrl/⌘+G | Go to the next problem |
| Ctrl/⌘+/ | Toggle line comments |
| F1 | Show symbol information |
| F12 | Go to definition |
| Alt+↑ / Alt+↓ | Browse expression history |
| Ctrl/⌘+Shift+P | Open the command palette |

Change command shortcuts in **Settings → Keyboard shortcuts**. Browser or operating-system shortcuts may not be available.

## Keep your work organized

Editor tabs and the optional second editor hold separate buffers, but share the same interpreter session. **File**, **Editor tools**, and **Analysis & debug** group file actions, editing, and performance tools. **Find / replace** is beside the Run controls. The divider, **Focus**, and **Stack panels** controls adjust the workspace.

## Run code you trust

Evaluations run on the server. Use this interface only with code you trust, especially when using .NET interop or file and network operations. File pickers read files you choose in your browser; server-side paths cannot be selected through them.

## Explore the guides

- [Documentation index](index.md) — all project guides and references
- [Web UI guide](web-ui.md) — editors, results, debugger, settings, and file workflows
- [Getting started](getting-started.md) — language basics and running the interpreter
- [Language server guide](language-server.md) — editor capabilities and limitations
- [REPL guide](repl.md) — commands, debugging, tracing, and profiling
- [Language guide](language.md) and [standard library](standard-library.md)
- [Examples](examples.md) and the full [reference](reference.md)
- [Interop](interop.md), [embedding](embedding.md), and [architecture](architecture.md)
- [HTTP API reference](api-reference.md) and [autocomplete guide](autocomplete.md)
- [Autocomplete quick reference](autocomplete-quick-reference.md)`;

    async function showDocs() {
      const selected = docsSelect.value;
      docsToc.replaceChildren();
      if (selected === "help") {
        docsContent.replaceChildren(renderMarkdown(webHelp, allowedDocuments));
        updateDocsNavigation();
        return;
      }
      docsContent.textContent = "Loading…";
      updateDocsSearch();
      try {
        const response = await fetch(`/api/docs/${encodeURIComponent(selected)}`);
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        const text = await response.text();
        if (docsSelect.value === selected) {
          docsContent.replaceChildren(renderMarkdown(text, allowedDocuments));
          updateDocsNavigation();
          updateDocsSearch();
        }
      } catch (error) {
        if (docsSelect.value === selected) {
          docsContent.textContent = `Could not load documentation: ${error.message}`;
          updateDocsSearch();
        }
      }
    }

    function updateDocsNavigation() {
      const headings = docsContent.querySelectorAll("h1, h2, h3, h4");
      if (!headings.length) {
        docsToc.textContent = "No sections";
        return;
      }
      const title = document.createElement("h3");
      title.textContent = "On this page";
      const list = document.createElement("ol");
      for (const heading of headings) {
        const item = document.createElement("li");
        item.className = `toc-level-${heading.tagName.slice(1)}`;
        const link = document.createElement("a");
        link.href = `#${heading.id}`;
        link.dataset.anchor = heading.id;
        link.textContent = heading.textContent;
        item.append(link);
        list.append(item);
      }
      docsToc.replaceChildren(title, list);
    }

    function updateDocsSearch() {
      for (const match of docsContent.querySelectorAll(".docs-search-match")) {
        match.classList.remove("docs-search-match", "docs-search-current");
      }
      const query = docsSearch.value.trim().toLocaleLowerCase();
      docsMatches = query
        ? Array.from(docsContent.querySelectorAll("h1, h2, h3, h4, p, pre, li, th, td"))
          .filter(element => element.textContent.toLocaleLowerCase().includes(query))
        : [];
      docsMatchIndex = docsMatches.length ? 0 : -1;
      docsMatches.forEach((element, index) => {
        element.classList.add("docs-search-match");
        if (index === docsMatchIndex) element.classList.add("docs-search-current");
      });
      docsSearchPrevious.disabled = docsMatches.length === 0;
      docsSearchNext.disabled = docsMatches.length === 0;
      docsSearchStatus.textContent = query
        ? docsMatches.length ? `1 of ${docsMatches.length} matches` : "No matches"
        : "Search this guide";
    }

    function moveDocsMatch(direction) {
      if (!docsMatches.length) return;
      docsMatches[docsMatchIndex]?.classList.remove("docs-search-current");
      docsMatchIndex = (docsMatchIndex + direction + docsMatches.length) % docsMatches.length;
      const match = docsMatches[docsMatchIndex];
      match.classList.add("docs-search-current");
      docsSearchStatus.textContent = `${docsMatchIndex + 1} of ${docsMatches.length} matches`;
      match.scrollIntoView({ block: "center" });
    }

    function scrollDocsToAnchor(anchor) {
      if (!anchor) {
        docsContent.scrollTop = 0;
        return;
      }
      requestAnimationFrame(() => {
        const target = document.getElementById(anchor);
        if (target && docsContent.contains(target)) target.scrollIntoView({ block: "start" });
      });
    }

    async function showDocsAtAnchor(anchor) {
      await showDocs();
      scrollDocsToAnchor(anchor);
    }

    const libraryDialog = document.getElementById("library-dialog");
    const librarySearch = document.getElementById("library-search");
    const libraryScope = document.getElementById("library-scope");
    const libraryCategory = document.getElementById("library-category");
    const libraryResults = document.getElementById("library-results");
    const libraryStatus = document.getElementById("library-status");
    const libraryName = document.getElementById("library-name");
    const libraryKind = document.getElementById("library-kind");
    const libraryDoc = document.getElementById("library-doc");
    const libraryInsert = document.getElementById("library-insert");
    let libraryEntries = null;
    let librarySelection = null;
    let libraryRequest = 0;
    let libraryNote = "";

    function renderLibrary() {
      const query = librarySearch.value.trim().toLocaleLowerCase();
      const matches = (libraryEntries ?? []).filter(entry =>
        (!libraryCategory.value || entry.category === libraryCategory.value)
        && `${entry.name}\n${entry.documentation}`.toLocaleLowerCase().includes(query));
      if (!matches.includes(librarySelection)) librarySelection = matches[0] ?? null;
      const fragment = document.createDocumentFragment();
      for (const entry of matches) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "button";
        button.textContent = `${entry.name} — ${entry.category}`;
        button.setAttribute("aria-pressed", String(entry === librarySelection));
        button.addEventListener("click", () => {
          librarySelection = entry;
          renderLibrary();
          libraryResults.querySelector('[aria-pressed="true"]')?.focus();
        });
        fragment.append(button);
      }
      libraryResults.replaceChildren(fragment);
      libraryStatus.textContent = `${matches.length} ${matches.length === 1 ? "entry" : "entries"} found${libraryNote}`;
      libraryName.textContent = librarySelection?.name ?? "No matching entries";
      libraryKind.textContent = librarySelection?.category ?? "";
      libraryDoc.textContent = librarySelection
        ? librarySelection.documentation || "Documentation is not available for this entry."
        : "";
      libraryInsert.disabled = !librarySelection;
    }

    async function loadLibrary() {
      const request = ++libraryRequest;
      libraryEntries = null;
      librarySelection = null;
      libraryResults.replaceChildren();
      libraryName.textContent = "Loading library";
      libraryKind.textContent = "";
      libraryDoc.textContent = "";
      libraryInsert.disabled = true;
      libraryStatus.textContent = "Loading library…";
      libraryCategory.disabled = libraryScope.value === "session";
      libraryNote = "";
      try {
        if (libraryScope.value === "session") {
          if (!sessionId) {
            libraryEntries = [];
            libraryNote = ". Run an expression to start a session, then reload.";
          } else {
            if (busy || pause) throw new Error("Finish the current evaluation or debugger pause, then reload");
            const id = sessionId;
            let data;
            try {
              data = await post("/api/symbols", { sessionId: id });
            } catch (error) {
              if (error.message === "HTTP 404") throw new Error("Session expired; run an expression to start a new session");
              if (error.message === "HTTP 409") throw new Error("Session is evaluating; wait for it to finish");
              throw error;
            }
            if (request !== libraryRequest || !libraryDialog.open) return;
            if (id !== sessionId) throw new Error("Session changed while loading; reload to try again");
            libraryEntries = data.symbols.map(name => ({
              name, category: "Session binding",
              documentation: "This name is bound in the current session. Its value and current documentation are not shown here.",
            }));
            libraryNote = data.symbols.length === 4096 ? ". Session bindings are limited to 4,096 names." : "";
          }
          libraryCategory.value = "";
          renderLibrary();
          return;
        }
        const catResponse = await fetch("/api/library/categories");
        if (!catResponse.ok) throw new Error(`HTTP ${catResponse.status}`);
        const catData = await catResponse.json();
        if (request !== libraryRequest || !libraryDialog.open) return;
        
        const currentCategory = libraryCategory.value;
        libraryCategory.replaceChildren();
        const allOption = document.createElement("option");
        allOption.value = "";
        allOption.textContent = "All categories";
        libraryCategory.appendChild(allOption);
        
        for (const cat of catData.categories) {
          const option = document.createElement("option");
          option.value = cat.name;
          option.textContent = `${cat.name} (${cat.count})`;
          libraryCategory.appendChild(option);
        }
        libraryCategory.value = currentCategory;
        
        const response = await fetch("/api/library");
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        const data = await response.json();
        if (request !== libraryRequest || !libraryDialog.open) return;
        libraryEntries = data.entries;
        renderLibrary();
      } catch (error) {
        if (request !== libraryRequest || !libraryDialog.open) return;
        libraryName.textContent = "Library unavailable";
        libraryStatus.textContent = `Could not load library: ${error.message}. Use Reload to retry.`;
      }
    }

    function openLibrary() {
      if (libraryDialog.open) return;
      libraryDialog.showModal();
      librarySearch.focus();
      loadLibrary();
    }
    document.getElementById("open-library").addEventListener("click", openLibrary);
    document.getElementById("library-close").addEventListener("click", () => libraryDialog.close());
    document.getElementById("library-reload").addEventListener("click", loadLibrary);
    libraryDialog.addEventListener("close", () => { if (!libraryDialog.open) libraryRequest++; });
    librarySearch.addEventListener("input", () => { if (libraryEntries !== null) renderLibrary(); });
    libraryScope.addEventListener("change", loadLibrary);
    libraryCategory.addEventListener("change", () => { if (libraryEntries !== null) renderLibrary(); });
    libraryInsert.addEventListener("click", () => {
      if (!librarySelection) return;
      activeEditor.setRangeText(librarySelection.name, activeEditor.selectionStart, activeEditor.selectionEnd, "end");
      editorChanged(activeEditor);
      libraryDialog.close();
      activeEditor.focus();
    });

    document.getElementById("open-docs").addEventListener("click", () => { docsDialog.showModal(); showDocs(); });
    document.getElementById("close-docs").addEventListener("click", () => docsDialog.close());
    docsSelect.addEventListener("change", showDocs);
    docsSearch.addEventListener("input", updateDocsSearch);
    docsSearchPrevious.addEventListener("click", () => moveDocsMatch(-1));
    docsSearchNext.addEventListener("click", () => moveDocsMatch(1));
    docsSearch.addEventListener("keydown", event => {
      if (event.key === "Enter") {
        event.preventDefault();
        moveDocsMatch(event.shiftKey ? -1 : 1);
      }
    });
    docsToc.addEventListener("click", event => {
      const link = event.target instanceof Element ? event.target.closest("a[data-anchor]") : null;
      if (!link) return;
      event.preventDefault();
      scrollDocsToAnchor(link.dataset.anchor);
    });
    docsContent.addEventListener("click", async event => {
      const link = event.target instanceof Element ? event.target.closest("a[data-document], a[data-anchor]") : null;
      if (!link) return;
      if (link.dataset.document) {
        event.preventDefault();
        docsSelect.value = link.dataset.document;
        await showDocsAtAnchor(link.dataset.anchor);
      } else if (link.dataset.anchor) {
        event.preventDefault();
        scrollDocsToAnchor(link.dataset.anchor);
      }
    });

    const savedFontSize = localStorage.getItem("lisp-font-size");
    if (Array.from(fontSize.options).some(option => option.value === savedFontSize)) {
      fontSize.value = savedFontSize;
    }
    document.documentElement.style.setProperty("--ui-scale", `${fontSize.value}%`);
    const savedTheme = localStorage.getItem("lisp-theme");
    theme.value = ["system", "dark", "light", "contrast"].includes(savedTheme) ? savedTheme : "system";
    document.documentElement.dataset.theme = theme.value;
    const savedBeginnerMode = localStorage.getItem("lisp-beginner-mode");
    beginnerMode.checked = savedBeginnerMode === "enabled";
    document.body.dataset.beginnerMode = String(beginnerMode.checked);
    const savedReduceMotion = localStorage.getItem("lisp-reduce-motion");
    reduceMotion.checked = savedReduceMotion === "enabled";
    document.documentElement.dataset.reduceMotion = String(reduceMotion.checked);
    const savedOutputLines = localStorage.getItem("lisp-output-lines");
    let outputLineLimit = 1000;
    if (savedOutputLines !== null && /^\d+$/.test(savedOutputLines)
      && Number.isSafeInteger(Number(savedOutputLines)) && Number(savedOutputLines) > 0) {
      outputLineLimit = Number(savedOutputLines);
      outputLines.value = String(outputLineLimit);
    }
    const savedWorkspaceLayout = localStorage.getItem("lisp-workspace-layout");
    workspace.dataset.layout = savedWorkspaceLayout === "stacked" ? "stacked" : "side-by-side";
    workspaceLayout.setAttribute("aria-pressed", String(workspace.dataset.layout === "stacked"));
    editorWidth.closest(".width-control").hidden = workspace.dataset.layout === "stacked";
    const savedEditorWidth = Number(localStorage.getItem("lisp-editor-width"));
    if (savedEditorWidth >= 30 && savedEditorWidth <= 70 && savedEditorWidth % 5 === 0) editorWidth.value = String(savedEditorWidth);
    function updateEditorWidth() {
      workspace.style.setProperty("--editor-width", `${editorWidth.value}fr`);
      workspace.style.setProperty("--console-width", `${100 - Number(editorWidth.value)}fr`);
      editorWidth.setAttribute("aria-valuetext", `${editorWidth.value}% editor, ${100 - Number(editorWidth.value)}% console`);
      updateDivider();
    }
    function isSideBySide() {
      return window.matchMedia("(min-width: 1200px)").matches && workspace.dataset.layout === "side-by-side";
    }
    function updateDivider() {
      const sideBySide = isSideBySide();
      const editorHeight = code.getBoundingClientRect().height;
      const consoleHeight = log.getBoundingClientRect().height;
      const total = editorHeight + consoleHeight;
      const value = sideBySide ? Number(editorWidth.value) : total ? Math.round(editorHeight / total * 100) : 50;
      panelDivider.setAttribute("aria-orientation", sideBySide ? "vertical" : "horizontal");
      const minimum = sideBySide || !total ? 30 : Math.min(50, Math.round(400 * parseFloat(getComputedStyle(document.documentElement).fontSize) / total));
      panelDivider.setAttribute("aria-valuemin", String(minimum));
      panelDivider.setAttribute("aria-valuemax", String(100 - minimum));
      panelDivider.setAttribute("aria-valuenow", String(value));
      panelDivider.setAttribute("aria-valuetext", `${value}% editor, ${100 - value}% console`);
    }
    try {
      const saved = JSON.parse(localStorage.getItem("lisp-stacked-panel-heights") || "null");
      if (saved && Number.isFinite(saved.editor) && Number.isFinite(saved.console)
        && saved.editor >= 64 && saved.editor <= 2000 && saved.console >= 64 && saved.console <= 2000) {
        workspace.style.setProperty("--stacked-editor-height", `${saved.editor}px`);
        workspace.style.setProperty("--stacked-console-height", `${saved.console}px`);
        workspace.dataset.stackResized = "true";
      } else if (saved) {
        throw new Error("Invalid saved panel sizes");
      }
    } catch (error) {
      setStatus(`Could not restore panel sizes: ${error.message}`, "error");
    }
    updateEditorWidth();
    editorWidth.addEventListener("input", () => {
      updateEditorWidth();
      try {
        localStorage.setItem("lisp-editor-width", editorWidth.value);
      } catch (error) {
        setStatus(`Could not save editor width: ${error.message}`, "error");
      }
    });
    function setEditorWidth(value) {
      editorWidth.value = String(Math.max(30, Math.min(70, Math.round(value / 5) * 5)));
      editorWidth.dispatchEvent(new Event("input"));
    }
    function setStackedHeight(editorHeight, total) {
      const minimum = 4 * parseFloat(getComputedStyle(document.documentElement).fontSize);
      total = Math.max(total, minimum * 2);
      editorHeight = Math.round(Math.max(minimum, Math.min(total - minimum, editorHeight)));
      const consoleHeight = Math.round(total - editorHeight);
      workspace.style.setProperty("--stacked-editor-height", `${editorHeight}px`);
      workspace.style.setProperty("--stacked-console-height", `${consoleHeight}px`);
      log.style.height = "";
      workspace.dataset.stackResized = "true";
      updateDivider();
      try {
        localStorage.setItem("lisp-stacked-panel-heights", JSON.stringify({ editor: editorHeight, console: consoleHeight }));
      } catch (error) {
        setStatus(`Could not save panel sizes: ${error.message}`, "error");
      }
    }
    let dividerDrag = null;
    panelDivider.addEventListener("pointerdown", event => {
      if (event.button !== 0) return;
      panelDivider.setPointerCapture(event.pointerId);
      dividerDrag = { y: event.clientY, editorHeight: code.getBoundingClientRect().height,
        total: code.getBoundingClientRect().height + log.getBoundingClientRect().height };
      event.preventDefault();
    });
    panelDivider.addEventListener("pointermove", event => {
      if (!panelDivider.hasPointerCapture(event.pointerId)) return;
      if (isSideBySide()) {
        const bounds = workspace.getBoundingClientRect();
        setEditorWidth((event.clientX - bounds.left) / bounds.width * 100);
      } else if (dividerDrag) {
        setStackedHeight(dividerDrag.editorHeight + event.clientY - dividerDrag.y, dividerDrag.total);
      }
    });
    panelDivider.addEventListener("pointerup", event => {
      if (panelDivider.hasPointerCapture(event.pointerId)) panelDivider.releasePointerCapture(event.pointerId);
      dividerDrag = null;
    });
    panelDivider.addEventListener("pointercancel", () => { dividerDrag = null; });
    panelDivider.addEventListener("keydown", event => {
      if (isSideBySide()) {
        const values = { ArrowLeft: Number(editorWidth.value) - 5, ArrowRight: Number(editorWidth.value) + 5, Home: 30, End: 70 };
        if (!(event.key in values)) return;
        event.preventDefault();
        setEditorWidth(values[event.key]);
      } else {
        const editorHeight = code.getBoundingClientRect().height;
        const total = editorHeight + log.getBoundingClientRect().height;
        const values = { ArrowUp: editorHeight - total * .05, ArrowDown: editorHeight + total * .05, Home: 0, End: total };
        if (!(event.key in values)) return;
        event.preventDefault();
        setStackedHeight(values[event.key], total);
      }
    });
    window.addEventListener("resize", updateDivider);
    new ResizeObserver(updateDivider).observe(log);
    for (const [button, panel] of [[focusEditor, "editor"], [focusConsole, "console"]]) {
      button.addEventListener("click", () => {
        const focusing = workspace.dataset.focus !== panel;
        if (focusing) workspace.dataset.focus = panel;
        else delete workspace.dataset.focus;
        button.setAttribute("aria-pressed", String(focusing));
        button.textContent = focusing ? "Exit focus" : "Focus";
        if (!focusing) requestAnimationFrame(updateDivider);
      });
    }
    theme.addEventListener("change", () => {
      document.documentElement.dataset.theme = theme.value;
      try {
        localStorage.setItem("lisp-theme", theme.value);
      } catch (error) {
        setStatus(`Could not save theme: ${error.message}`, "error");
      }
    });
    beginnerMode.addEventListener("change", () => {
      document.body.dataset.beginnerMode = String(beginnerMode.checked);
      try {
        localStorage.setItem("lisp-beginner-mode", beginnerMode.checked ? "enabled" : "disabled");
      } catch (error) {
        setStatus(`Could not save beginner workspace setting: ${error.message}`, "error");
      }
    });
    reduceMotion.addEventListener("change", () => {
      document.documentElement.dataset.reduceMotion = String(reduceMotion.checked);
      try {
        localStorage.setItem("lisp-reduce-motion", reduceMotion.checked ? "enabled" : "disabled");
      } catch (error) {
        setStatus(`Could not save reduced-motion setting: ${error.message}`, "error");
      }
    });
    fontSize.addEventListener("change", () => {
      document.documentElement.style.setProperty("--ui-scale", `${fontSize.value}%`);
      requestAnimationFrame(updateDivider);
      try {
        localStorage.setItem("lisp-font-size", fontSize.value);
      } catch (error) {
        setStatus(`Could not save text size: ${error.message}`, "error");
      }
    });

    function updateSessionLabel() {
      sessionLabel.textContent = sessionId ? `Session ${sessionId.slice(0, 8)} (checked on use)` : "Session starts when needed";
    }

    function showSessionNotice(message) {
      sessionNotice.textContent = message;
      sessionNotice.hidden = false;
    }

    function announceSessionUnavailable() {
      const message = "Previous session is no longer available; its definitions were lost. A fresh session was created.";
      showSessionNotice(message);
      setStatus("Previous session unavailable; a fresh session is ready");
      showToast(message, { type: "info", duration: 6000 });
    }

    function setStatus(message, state = "ready") {
      status.textContent = message;
      status.dataset.state = state;
    }

    function setExecutionState(state) {
      executionState.dataset.state = state;
      executionState.textContent = { ready: "Ready", busy: "Busy", running: "Running", paused: "Paused", stopped: "Stopped" }[state];
    }

    function captureBuffer() {
      Object.assign(currentBuffer, {
        primary: code.value, secondary: secondaryCode.value,
        primaryStart: code.selectionStart, primaryEnd: code.selectionEnd,
        secondaryStart: secondaryCode.selectionStart, secondaryEnd: secondaryCode.selectionEnd,
        primaryScroll: code.scrollTop, secondaryScroll: secondaryCode.scrollTop,
        historyIndex, historyAtEnd: historyIndex === history.length, draft,
      });
    }

    function syncBufferControls() {
      newBuffer.disabled = busy || buffers.length >= 50;
      renameBuffer.disabled = busy;
      duplicateBuffer.disabled = busy || buffers.length >= 50;
      moveBufferLeft.disabled = busy || buffers.indexOf(currentBuffer) === 0;
      moveBufferRight.disabled = busy || buffers.indexOf(currentBuffer) === buffers.length - 1;
      closeBuffer.disabled = busy || buffers.length === 1;
      for (const button of bufferTabs.querySelectorAll("button")) button.disabled = busy;
    }

    function updateBufferLabel(buffer) {
      const button = document.getElementById(`buffer-${buffer.id}`);
      if (!button) return;
      const dirty = buffer.primary !== buffer.savedPrimary || buffer.secondary !== buffer.savedSecondary;
      button.textContent = `${buffer.name}${dirty ? " •" : ""}`;
      const label = dirty ? `${buffer.name} (unsaved changes)` : buffer.name;
      const preview = (buffer.primary || buffer.secondary).slice(0, 160);
      button.title = preview ? `${label}\n${preview}` : label;
      button.setAttribute("aria-label", label);
    }

    function renderBuffers() {
      bufferTabs.replaceChildren();
      for (const buffer of buffers) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "button";
        button.id = `buffer-${buffer.id}`;
        button.setAttribute("role", "tab");
        button.setAttribute("aria-controls", "buffer-panel");
        button.setAttribute("aria-selected", String(buffer === currentBuffer));
        button.tabIndex = buffer === currentBuffer ? 0 : -1;
        button.draggable = !busy;
        button.textContent = buffer.name;
        button.addEventListener("click", () => activateBuffer(buffer));
        button.addEventListener("contextmenu", event => {
          event.preventDefault();
          openTabMenu(buffer);
        });
        button.addEventListener("dragstart", event => {
          if (busy) { event.preventDefault(); return; }
          draggedBuffer = buffer;
          event.dataTransfer.effectAllowed = "move";
          event.dataTransfer.setData("text/plain", buffer.name);
        });
        button.addEventListener("dragover", event => {
          if (!draggedBuffer || draggedBuffer === buffer || busy) return;
          event.preventDefault();
          event.dataTransfer.dropEffect = "move";
          const before = event.clientX < button.getBoundingClientRect().left + button.offsetWidth / 2;
          button.classList.toggle("drop-before", before);
          button.classList.toggle("drop-after", !before);
        });
        button.addEventListener("dragleave", () => button.classList.remove("drop-before", "drop-after"));
        button.addEventListener("drop", event => {
          if (!draggedBuffer || draggedBuffer === buffer || busy) return;
          event.preventDefault();
          const before = event.clientX < button.getBoundingClientRect().left + button.offsetWidth / 2;
          const sourceIndex = buffers.indexOf(draggedBuffer);
          if (sourceIndex < 0) return;
          buffers.splice(sourceIndex, 1);
          const targetIndex = buffers.indexOf(buffer);
          buffers.splice(targetIndex + (before ? 0 : 1), 0, draggedBuffer);
          draggedBuffer = null;
          renderBuffers();
          saveDrafts();
        });
        button.addEventListener("dragend", () => {
          draggedBuffer = null;
          for (const tab of bufferTabs.querySelectorAll(".drop-before, .drop-after"))
            tab.classList.remove("drop-before", "drop-after");
        });
        button.addEventListener("keydown", event => {
          if (event.key === "ContextMenu" || (event.shiftKey && event.key === "F10")) {
            event.preventDefault();
            openTabMenu(buffer);
            return;
          }
          if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
          event.preventDefault();
          const index = buffers.indexOf(buffer);
          const next = event.key === "Home" ? 0 : event.key === "End" ? buffers.length - 1
            : (index + (event.key === "ArrowRight" ? 1 : -1) + buffers.length) % buffers.length;
          activateBuffer(buffers[next]);
          bufferTabs.querySelector('[aria-selected="true"]').focus();
        });
        bufferTabs.append(button);
        updateBufferLabel(buffer);
      }
      bufferPanel.setAttribute("aria-labelledby", `buffer-${currentBuffer.id}`);
      syncBufferControls();
    }

    function activateBuffer(buffer) {
      if (busy || buffer === currentBuffer) return;
      captureBuffer();
      hideSuggestions();
      currentBuffer = buffer;
      code.value = buffer.primary;
      secondaryCode.value = buffer.secondary;
      editorHistories.set(code, buffer.primaryHistory);
      editorHistories.set(secondaryCode, buffer.secondaryHistory);
      code.setSelectionRange(buffer.primaryStart, buffer.primaryEnd);
      secondaryCode.setSelectionRange(buffer.secondaryStart, buffer.secondaryEnd);
      code.scrollTop = buffer.primaryScroll;
      secondaryCode.scrollTop = buffer.secondaryScroll;
      historyIndex = buffer.historyAtEnd ? history.length : Math.min(buffer.historyIndex, history.length);
      draft = buffer.draft;
      activeEditor = code;
      editorErrorRange = null;
      secondaryError = null;
      errorLocationStatus.textContent = "";
      updateHistoryControls();
      updateEditor();
      renderBuffers();
      scheduleLanguageDocumentSync(code, buffer);
      scheduleLanguageDocumentSync(secondaryCode, buffer);
      saveDrafts();
    }

    newBuffer.addEventListener("click", () => {
      if (busy || buffers.length >= 50) return;
      let number = 1;
      while (buffers.some(buffer => buffer.name === `Tab ${number}`)) number++;
      const buffer = createBuffer(`Tab ${number}`);
      buffers.push(buffer);
      activateBuffer(buffer);
      code.focus();
    });
    renameBuffer.addEventListener("click", async () => {
      const name = await showPrompt("Name this editor tab.", {
        title: "Rename editor tab",
        label: "Tab name",
        value: currentBuffer.name,
        confirmLabel: "Rename",
      });
      if (name === null) return;
      if (!name.trim() || name.trim().length > 80) {
        setStatus("Tab name must be between 1 and 80 characters", "error");
        return;
      }
      currentBuffer.name = name.trim();
      renderBuffers();
      saveDrafts();
    });
    duplicateBuffer.addEventListener("click", () => {
      if (busy || buffers.length >= 50) return;
      captureBuffer();
      const buffer = createBuffer(`${currentBuffer.name.slice(0, 75)} copy`, currentBuffer.primary, currentBuffer.secondary);
      buffers.splice(buffers.indexOf(currentBuffer) + 1, 0, buffer);
      activateBuffer(buffer);
      code.focus();
    });
    function moveCurrentBuffer(direction) {
      const index = buffers.indexOf(currentBuffer);
      const target = index + direction;
      if (busy || target < 0 || target >= buffers.length) return;
      [buffers[index], buffers[target]] = [buffers[target], buffers[index]];
      renderBuffers();
      saveDrafts();
    }
    moveBufferLeft.addEventListener("click", () => moveCurrentBuffer(-1));
    moveBufferRight.addEventListener("click", () => moveCurrentBuffer(1));
    closeBuffer.addEventListener("click", async () => {
      if (busy || buffers.length === 1) return;
      captureBuffer();
      if ((currentBuffer.primary || currentBuffer.secondary)
        && !await showConfirm(`Close ${currentBuffer.name} and discard both editor buffers?`, {
          title: "Close editor tab",
          confirmLabel: "Close tab",
          destructive: true,
        })) return;
      closeLanguageDocuments(currentBuffer);
      const index = buffers.indexOf(currentBuffer);
      const next = buffers[index === buffers.length - 1 ? index - 1 : index + 1];
      activateBuffer(next);
      buffers.splice(index, 1);
      renderBuffers();
      saveDrafts();
    });
    function openTabMenu(buffer) {
      if (busy) return;
      activateBuffer(buffer);
      document.getElementById("tab-menu-title").textContent = `Editor tab: ${buffer.name}`;
      document.getElementById("tab-close").disabled = buffers.length === 1;
      document.getElementById("tab-duplicate").disabled = buffers.length >= 50;
      tabMenu.showModal();
    }
    for (const [action, target] of [["tab-save", "save-editor"], ["tab-rename", "rename-buffer"],
      ["tab-duplicate", "duplicate-buffer"], ["tab-close", "close-buffer"]]) {
      document.getElementById(action).addEventListener("click", () => {
        tabMenu.close();
        document.getElementById(target).click();
      });
    }
    document.getElementById("tab-menu-cancel").addEventListener("click", () => tabMenu.close());
    document.getElementById("tab-close-all").addEventListener("click", async () => {
      if (busy) return;
      captureBuffer();
      if (buffers.some(buffer => buffer.primary || buffer.secondary)
        && !await showConfirm("Close all editor tabs and discard their buffers?", {
          title: "Close all tabs",
          confirmLabel: "Close all",
          destructive: true,
        })) return;
      for (const buffer of buffers) closeLanguageDocuments(buffer);
      const fresh = createBuffer("Tab 1");
      buffers = [fresh];
      tabMenu.close();
      activateBuffer(fresh);
      code.focus();
    });

    function serializeDrafts() {
      captureBuffer();
      return JSON.stringify({
        tabs: buffers.map(buffer => ({ name: buffer.name, primary: buffer.primary, secondary: buffer.secondary,
          savedPrimary: buffer.savedPrimary, savedSecondary: buffer.savedSecondary })),
        active: buffers.indexOf(currentBuffer),
      });
    }

    function saveDrafts() {
      if (!draftRecovery.checked) return;
      try {
        sessionStorage.setItem("lisp-drafts", serializeDrafts());
      } catch (error) {
        setStatus(`Could not save drafts: ${error.message}`, "error");
      }
    }

    try {
      draftRecovery.checked = sessionStorage.getItem("lisp-draft-recovery") === "enabled";
      const saved = draftRecovery.checked ? sessionStorage.getItem("lisp-drafts") : null;
      if (saved !== null) {
        const drafts = JSON.parse(saved);
        const entries = Array.isArray(drafts?.tabs) ? drafts.tabs : [drafts];
        if (!entries.length || entries.length > 50 || entries.some(entry =>
          typeof entry?.primary !== "string" || typeof entry?.secondary !== "string"
          || (entry.name !== undefined && (typeof entry.name !== "string" || !entry.name.trim() || entry.name.length > 80))
          || (entry.savedPrimary !== undefined && typeof entry.savedPrimary !== "string")
          || (entry.savedSecondary !== undefined && typeof entry.savedSecondary !== "string")))
          throw new Error("Invalid saved drafts");
        if (drafts.tabs && (!Number.isInteger(drafts.active) || drafts.active < 0 || drafts.active >= entries.length))
          throw new Error("Invalid saved active tab");
        buffers = entries.map((entry, index) => Object.assign(
          createBuffer(entry.name ?? `Tab ${index + 1}`, entry.primary, entry.secondary),
          { savedPrimary: entry.savedPrimary ?? "", savedSecondary: entry.savedSecondary ?? "" }));
        currentBuffer = buffers[drafts.tabs ? drafts.active : 0];
        code.value = currentBuffer.primary;
        secondaryCode.value = currentBuffer.secondary;
        editorHistories.set(code, currentBuffer.primaryHistory);
        editorHistories.set(secondaryCode, currentBuffer.secondaryHistory);
        draft = currentBuffer.draft;
      }
    } catch (error) {
      draftRecovery.checked = false;
      setStatus(`Could not restore drafts: ${error.message}`, "error");
    }
    draftRecovery.addEventListener("change", () => {
      try {
        if (draftRecovery.checked) {
          sessionStorage.setItem("lisp-drafts", serializeDrafts());
          sessionStorage.setItem("lisp-draft-recovery", "enabled");
          setStatus("Draft recovery enabled for this tab");
          showToast("Draft recovery enabled for this tab");
        } else {
          sessionStorage.removeItem("lisp-draft-recovery");
          sessionStorage.removeItem("lisp-drafts");
          setStatus("Draft recovery disabled and saved drafts cleared");
          showToast("Draft recovery disabled");
        }
      } catch (error) {
        draftRecovery.checked = !draftRecovery.checked;
        setStatus(`Could not change draft recovery: ${error.message}`, "error");
      }
    });
    try {
      autoIndent.checked = localStorage.getItem("lisp-auto-indent") !== "off";
    } catch (error) {
      setStatus(`Could not restore auto-indent preference: ${error.message}`, "error");
    }
    autoIndent.addEventListener("change", () => {
      try {
        localStorage.setItem("lisp-auto-indent", autoIndent.checked ? "on" : "off");
      } catch (error) {
        setStatus(`Could not save auto-indent preference: ${error.message}`, "error");
      }
    });
    document.getElementById("clear-drafts").addEventListener("click", () => {
      try {
        sessionStorage.removeItem("lisp-drafts");
        setStatus("Saved drafts cleared; current editor contents are unchanged");
        showToast("Saved drafts cleared");
      } catch (error) {
        setStatus(`Could not clear drafts: ${error.message}`, "error");
      }
    });

    function setSidebarOpen(open) {
      sidebar.hidden = !open;
      main.dataset.sidebar = open ? "open" : "closed";
      toggleSidebar.setAttribute("aria-expanded", String(open));
    }

    setSidebarOpen(localStorage.getItem("lisp-sidebar") === "open");
    const welcome = document.getElementById("welcome");
    try {
      welcome.hidden = localStorage.getItem("lisp-welcome-dismissed") === "yes";
    } catch (error) {
      welcome.hidden = false;
      setStatus(`Could not restore getting started preference: ${error.message}`, "error");
    }
    document.getElementById("show-welcome").addEventListener("click", () => {
      welcome.hidden = false;
      welcome.scrollIntoView({ block: "nearest" });
    });
    document.getElementById("dismiss-welcome").addEventListener("click", () => {
      try {
        localStorage.setItem("lisp-welcome-dismissed", "yes");
        welcome.hidden = true;
      } catch (error) {
        setStatus(`Could not save getting started preference: ${error.message}`, "error");
      }
    });
    document.getElementById("welcome-examples").addEventListener("click", () => {
      if (sidebar.hidden) toggleSidebar.click();
      sidebar.scrollIntoView({ block: "nearest" });
    });
    document.getElementById("welcome-help").addEventListener("click", () => document.getElementById("open-docs").click());
    toggleSidebar.addEventListener("click", () => {
      const open = sidebar.hidden;
      setSidebarOpen(open);
      try {
        localStorage.setItem("lisp-sidebar", open ? "open" : "closed");
      } catch (error) {
        setStatus(`Could not save sidebar preference: ${error.message}`, "error");
      }
      if (open && window.matchMedia("(max-width: 900px)").matches) sidebar.scrollIntoView({ block: "start" });
    });
    function updateDebuggerControls() {
      for (const button of debuggerPanel.querySelectorAll("button")) {
        button.disabled = busy || !pause;
      }
      for (const input of debuggerPanel.querySelectorAll("input")) {
        input.disabled = busy || !pause;
      }
      loadFileButton.disabled = busy || Boolean(pause);
      openFileButton.disabled = busy || Boolean(pause);
      importDataButton.disabled = busy || Boolean(pause);
    }

    workspaceLayout.addEventListener("click", () => {
      const stacked = workspace.dataset.layout !== "stacked";
      workspace.dataset.layout = stacked ? "stacked" : "side-by-side";
      workspaceLayout.setAttribute("aria-pressed", String(stacked));
      editorWidth.closest(".width-control").hidden = stacked;
      requestAnimationFrame(updateDivider);
      try {
        localStorage.setItem("lisp-workspace-layout", workspace.dataset.layout);
      } catch (error) {
        setStatus(`Could not save layout: ${error.message}`, "error");
      }
    });

    function setBusy(value, message = "Ready", evaluating = false) {
      busy = value;
      const state = value && evaluating ? "running" : pause ? "paused" : value ? "busy" : "ready";
      setExecutionState(state);
      syncBufferControls();
      submit.disabled = value;
      runSecondary.disabled = value;
      compareCode.disabled = value;
      profileCode.disabled = value;
      showStats.disabled = value;
      document.getElementById("tutorial-load").disabled = value || tutorialIndex >= tutorialSteps.length;
      document.getElementById("tutorial-check").disabled = value || tutorialIndex >= tutorialSteps.length;
      document.getElementById("tutorial-restart").disabled = value;
      reset.disabled = value;
      updateDebuggerControls();
      syncConsoleControls();
      updateExampleControls();
      updateEditor();
      setStatus(message, value ? "busy" : "ready");
      if (!value && !pause && languageDirty.size) {
        for (const buffer of buffers) {
          for (const editor of [code, secondaryCode]) {
            if (languageDirty.has(languageDocumentUri(buffer, editor)))
              scheduleLanguageDocumentSync(editor, buffer);
          }
        }
      }
    }

    let editableDrawing = null;
    let canvasEditorUpdate = null;
    const canvasEditorDialog = document.getElementById("canvas-editor-dialog");
    const canvasEditorStage = document.getElementById("canvas-editor-stage");
    const canvasTool = document.getElementById("canvas-tool");
    const canvasColor = document.getElementById("canvas-color");
    const canvasText = document.getElementById("canvas-text");

    function renderCanvas(canvas, drawing) {
      canvas.width = drawing.width;
      canvas.height = drawing.height;
      const context = canvas.getContext("2d");
      if (!context) return false;
      context.clearRect(0, 0, canvas.width, canvas.height);
      for (const command of drawing.commands) {
        const [x, y, a, b] = command.numbers;
        context.strokeStyle = command.color;
        context.fillStyle = command.color;
        if (command.kind === "line") {
          context.beginPath();
          context.moveTo(x, y);
          context.lineTo(a, b);
          context.stroke();
        } else if (command.kind === "rect") context.fillRect(x, y, a, b);
        else if (command.kind === "circle") {
          context.beginPath();
          context.arc(x, y, a, 0, Math.PI * 2);
          context.fill();
        } else context.fillText(command.text ?? "", x, y);
      }
      return true;
    }

    function cloneDrawing(drawing) {
      return { width: drawing.width, height: drawing.height,
        commands: drawing.commands.map(command => ({ ...command, numbers: [...command.numbers] })) };
    }

    function canvasSchemeSource(drawing, quoted = true) {
      const commands = drawing.commands.map(command => {
        const args = [...command.numbers];
        if (command.kind === "text") args.push(JSON.stringify(command.text ?? ""));
        args.push(JSON.stringify(command.color));
        return `(${command.kind} ${args.join(" ")})`;
      });
      const body = commands.length ? `\n  ${commands.join("\n  ")}\n` : "";
      return `${quoted ? "'" : ""}(canvas ${drawing.width} ${drawing.height}${body})`;
    }

    function insertEditorText(text) {
      const start = activeEditor.selectionStart;
      const end = activeEditor.selectionEnd;
      const value = activeEditor.value;
      const prefix = start > 0 && !/\s/.test(value[start - 1]) ? "\n" : "";
      const suffix = end < value.length && !/\s/.test(value[end]) ? "\n" : "";
      activeEditor.setRangeText(`${prefix}${text}${suffix}`, start, end, "end");
      recordEditor(activeEditor);
      updateEditor();
      activeEditor.focus();
    }

    function openCanvasEditor(drawing, onUpdate) {
      editableDrawing = cloneDrawing(drawing);
      canvasEditorUpdate = onUpdate;
      if (!renderCanvas(canvasEditorStage, editableDrawing)) {
        setStatus("Canvas editing is unavailable in this browser", "error");
        return;
      }
      canvasColor.value = editableDrawing.commands.at(-1)?.color ?? "#202020";
      canvasEditorDialog.showModal();
    }

    function notifyCanvasChanged() {
      canvasEditorUpdate?.(editableDrawing);
      renderCanvas(canvasEditorStage, editableDrawing);
    }

    canvasEditorStage.addEventListener("click", event => {
      if (!editableDrawing || editableDrawing.commands.length >= 256) {
        setStatus("A canvas can contain at most 256 shapes", "error");
        return;
      }
      const bounds = canvasEditorStage.getBoundingClientRect();
      const x = Math.round(Math.max(0, Math.min(editableDrawing.width - 1,
        (event.clientX - bounds.left) * editableDrawing.width / bounds.width)));
      const y = Math.round(Math.max(0, Math.min(editableDrawing.height - 1,
        (event.clientY - bounds.top) * editableDrawing.height / bounds.height)));
      const kind = canvasTool.value;
      const numbers = kind === "line"
        ? [x, y, Math.min(editableDrawing.width - 1, x + 60), Math.min(editableDrawing.height - 1, y + 40)]
        : kind === "circle" ? [x, y, Math.min(20, editableDrawing.width - x, editableDrawing.height - y)]
          : kind === "rect" ? [x, y, Math.min(60, editableDrawing.width - x), Math.min(40, editableDrawing.height - y)]
            : [x, y];
      editableDrawing.commands.push({ kind, numbers, color: canvasColor.value, text: kind === "text" ? canvasText.value : undefined });
      notifyCanvasChanged();
    });

    document.getElementById("canvas-undo").addEventListener("click", () => {
      if (!editableDrawing?.commands.length) return;
      editableDrawing.commands.pop();
      notifyCanvasChanged();
    });
    document.getElementById("canvas-export-scheme").addEventListener("click", () => {
      if (editableDrawing) downloadText("lisp-canvas.scm", canvasSchemeSource(editableDrawing));
    });
    document.getElementById("canvas-insert-scheme").addEventListener("click", () => {
      if (!editableDrawing) return;
      insertEditorText(canvasSchemeSource(editableDrawing));
      setStatus("Canvas Scheme data inserted in the editor");
    });
    document.getElementById("canvas-export-png").addEventListener("click", () => {
      try {
        canvasEditorStage.toBlob(blob => {
          if (!blob) {
            setStatus("Could not export the canvas as PNG", "error");
            return;
          }
          const url = URL.createObjectURL(blob);
          const link = document.createElement("a");
          link.href = url;
          link.download = "lisp-canvas.png";
          document.body.append(link);
          link.click();
          link.remove();
          setTimeout(() => URL.revokeObjectURL(url), 1000);
          setStatus("Canvas PNG download started");
        }, "image/png");
      } catch (error) {
        setStatus(`Canvas export failed: ${error.message}`, "error");
      }
    });
    document.getElementById("canvas-editor-close").addEventListener("click", () => canvasEditorDialog.close());

    function syncEditorScroll() {
      highlight.scrollTop = code.scrollTop;
      highlight.scrollLeft = code.scrollLeft;
    }

    function updateCursorPosition() {
      const before = code.value.slice(0, code.selectionStart);
      const lines = before.split(/\r\n|\r|\n/);
      cursorPosition.textContent = `Line ${lines.length}, column ${lines.at(-1).length + 1}`;
    }

    function clearErrorLocation() {
      editorErrorRange = null;
      editorErrorMessage = "";
      secondaryError = null;
      errorLocationStatus.textContent = "";
      inlineErrorContext = null;
      inlineError.hidden = true;
      recordEditor(code);
      updateEditor();
    }

    function showErrorLocation(source, expression, editorOffset, editor = code, message = "") {
      if (!source) return;
      const location = `line ${source.startLine}, column ${source.startColumn}`;
      const sourceName = source.sourceName ? `${source.sourceName}: ` : "";
      errorLocationStatus.textContent = `Error at ${sourceName}${location}`;
      const range = evaluationErrorRange(source, expression, editorOffset, editor.value);
      if (!range) return;
      const { start, end } = range;
      errorLocationStatus.textContent = `Error at line ${range.line}, column ${range.column}`;
      if (editor === code) {
        editorErrorRange = { start, end };
        editorErrorMessage = message;
      } else {
        secondaryError = { start, end, message };
      }
      updateEditor();
      if (editor === secondaryCode && splitEditor.hidden) toggleSplit.click();
      if (workspace.dataset.focus === "console") focusConsole.click();
      editor.setSelectionRange(start, start);
      editor.focus();
    }

    function showInlineError(message, source, expression, offset, editor, snapshot) {
      if (snapshot === null || editor.value !== snapshot) return null;
      const range = evaluationErrorRange(source, expression, offset, snapshot);
      const context = { message, source, expression, offset, editor, snapshot, bufferId: currentBuffer.id };
      inlineErrorContext = context;
      inlineErrorTitle.textContent = `Evaluation error in ${editor === code ? "editor" : "second editor"}`;
      inlineErrorLocation.textContent = range ? `Line ${range.line}, column ${range.column}` : "Location unavailable in this editor";
      inlineErrorMessage.textContent = message;
      inlineErrorHint.textContent = "Finding suggestions…";
      inlineErrorJump.hidden = !range;
      inlineError.hidden = false;
      return context;
    }

    inlineErrorJump.addEventListener("click", () => {
      const context = inlineErrorContext;
      if (context && context.bufferId === currentBuffer.id && context.editor.value === context.snapshot)
        showErrorLocation(context.source, context.expression, context.offset, context.editor, context.message);
    });
    document.getElementById("inline-error-docs").addEventListener("click", () => {
      const message = inlineErrorContext?.message ?? "";
      const anchor = /arity|argument|type/i.test(message) ? "standard-library-reference"
        : /unexpected end|eof/i.test(message) ? "literals--data-types" : "language-reference";
      docsSelect.value = "reference";
      docsDialog.showModal();
      void showDocsAtAnchor(anchor);
    });

    function languageVersion(uri, text) {
      let state = languageVersions.get(uri);
      if (!state || state.text !== text) {
        state = { version: (state?.version ?? 0) + 1, text };
        languageVersions.set(uri, state);
      }
      return state.version;
    }

    function offsetForLanguagePosition(text, position) {
      let offset = 0;
      for (let line = 0; line < position.line && offset < text.length; line++) {
        const newline = text.indexOf("\n", offset);
        offset = newline < 0 ? text.length : newline + 1;
      }
      let lineEnd = text.indexOf("\n", offset);
      if (lineEnd < 0) lineEnd = text.length;
      if (lineEnd > offset && text[lineEnd - 1] === "\r") lineEnd--;
      return Math.min(offset + position.character, lineEnd);
    }

    function languagePositionAt(text, offset) {
      const before = text.slice(0, offset);
      const lines = before.split("\n");
      const currentLine = lines.at(-1);
      return { line: lines.length - 1, character: currentLine.endsWith("\r") ? currentLine.length - 1 : currentLine.length };
    }

    function updateEditor() {
      const text = code.value;
      if (inlineErrorContext && (inlineErrorContext.bufferId !== currentBuffer.id
        || inlineErrorContext.editor.value !== inlineErrorContext.snapshot)) {
        inlineErrorContext = null;
        inlineError.hidden = true;
        errorLocationStatus.textContent = "";
      }
      if (text !== analyzedText) {
        editorAnalysis = analyzeScheme(text);
        analyzedText = text;
        indentPositions = new Set();
        for (const match of text.matchAll(/^ +/gm)) {
          for (let index = 0; index < match[0].length; index += 2) indentPositions.add(match.index + index);
        }
      }
      const selected = code.selectionStart !== code.selectionEnd;
      const bracket = bracketAtCaret(editorAnalysis, code.selectionStart, selected);
      displayedProblems = [];
      let truncated = false;
      for (const editor of [code, secondaryCode]) {
        let cached = readerCache.get(editor);
        if (!cached || cached.text !== editor.value) {
          cached = { text: editor.value, ...readerDiagnostics(editor.value) };
          readerCache.set(editor, cached);
        }
        truncated ||= cached.truncated;
        const evaluation = editor === code && editorErrorRange
          ? { ...editorErrorRange, message: editorErrorMessage || "Evaluation error" } : editor === secondaryCode ? secondaryError : null;
        const uri = languageDocumentUri(currentBuffer, editor);
        const languageState = languageDiagnostics.get(uri);
        const serverIssues = languageState?.text === editor.value
          ? languageState.diagnostics.map(diagnostic => ({
            start: offsetForLanguagePosition(editor.value, diagnostic.range.start),
            end: offsetForLanguagePosition(editor.value, diagnostic.range.end),
            message: diagnostic.message,
            severity: diagnostic.severity,
          }))
          : [];
        const issues = [...cached.issues];
        for (const issue of serverIssues) {
          if (!issues.some(existing => existing.start === issue.start && existing.end === issue.end))
            issues.push(issue);
        }
        if (evaluation) issues.push(evaluation);
        editor.setAttribute("aria-invalid", String(issues.some(issue => !issue.severity || issue.severity === 1)));
        editor.title = issues.length ? issues[0].message : "";
        for (const issue of issues) {
          const before = editor.value.slice(0, issue.start).split("\n");
          displayedProblems.push({ editor, ...issue, evaluation: issue === evaluation, line: before.length, column: before.at(-1).length + 1 });
        }
      }
      const signature = JSON.stringify([displayedProblems.map(issue =>
        [issue.editor === code ? 0 : 1, issue.start, issue.end, issue.message, issue.line, issue.column, issue.evaluation, issue.severity]), truncated]);
      if (signature !== problemsSignature) {
        problemsSignature = signature;
        const problems = document.getElementById("problems-list");
        problems.replaceChildren();
        for (const issue of displayedProblems) {
          const button = document.createElement("button");
          button.type = "button";
          button.className = "button";
          button.textContent = `${issue.severity === 2 ? "Warning" : "Error"}: ${issue.editor === code ? "Editor" : "Second editor"}, line ${issue.line}, column ${issue.column}: ${issue.message}`;
          button.addEventListener("click", () => goToProblem(issue));
          problems.append(button);
        }
        if (truncated) {
          const notice = document.createElement("p");
          notice.textContent = "Showing up to 100 reader problems per editor.";
          problems.append(notice);
        }
        if (!problems.hasChildNodes()) problems.textContent = "No problems.";
      }
      document.getElementById("next-problem").disabled = displayedProblems.length === 0;
      const primaryIssues = displayedProblems.filter(issue => issue.editor === code && !issue.evaluation);
      const fragment = document.createDocumentFragment();
      for (const token of editorAnalysis.tokens) {
        const content = text.slice(token.start, token.end);
        const boundaries = [token.start, token.end];
        for (const position of [bracket?.position, bracket?.match]) {
          if (position !== null && position !== undefined && position >= token.start && position < token.end) {
            boundaries.push(position, position + 1);
          }
        }
        if (editorErrorRange) {
          for (const position of [editorErrorRange.start, editorErrorRange.end]) {
            if (position > token.start && position < token.end) boundaries.push(position);
          }
        }
        for (const issue of primaryIssues) {
          for (const position of [issue.start, issue.end]) {
            if (position > token.start && position < token.end) boundaries.push(position);
          }
        }
        boundaries.sort((left, right) => left - right);
        for (let index = 0; index < boundaries.length - 1; index++) {
          const start = boundaries[index];
          const end = boundaries[index + 1];
          if (start === end) continue;
          const classes = [];
          if (token.type) classes.push(`syntax-${token.type}`);
          const issuesAtRange = primaryIssues.filter(issue => start < issue.end && end > issue.start);
          if (issuesAtRange.length)
            classes.push(issuesAtRange.some(issue => issue.severity !== 2) ? "bracket-problem" : "warning-problem");
          if (indentPositions.has(start) && text[start] === " ") classes.push("indent-guide");
          if (bracket && (start === bracket.position || start === bracket.match)) {
            classes.push(bracket.match === null ? "bracket-unmatched" : "bracket-match");
          }

          if (editorErrorRange && start < editorErrorRange.end && end > editorErrorRange.start) classes.push("error-location");
          if (classes.length) {
            const span = document.createElement("span");
            span.className = classes.join(" ");
            span.textContent = text.slice(start, end);
            fragment.appendChild(span);
          } else {
            fragment.appendChild(document.createTextNode(text.slice(start, end)));
          }
        }
      }
      if (text.endsWith("\n")) fragment.appendChild(document.createTextNode(" "));
      const numberedLines = [document.createDocumentFragment()];
      for (const node of fragment.childNodes) {
        const parts = node.textContent.split("\n");
        for (let index = 0; index < parts.length; index++) {
          if (parts[index]) {
            const part = node.nodeType === Node.ELEMENT_NODE ? node.cloneNode(false) : document.createTextNode(parts[index]);
            if (node.nodeType === Node.ELEMENT_NODE) part.textContent = parts[index];
            numberedLines.at(-1).append(part);
          }
          if (index < parts.length - 1) numberedLines.push(document.createDocumentFragment());
        }
      }
      const numberedHighlight = document.createDocumentFragment();
      numberedLines.forEach((content, index) => {
        const line = document.createElement("span");
        line.className = "editor-line";
        line.dataset.line = String(index + 1);
        line.append(content);
        numberedHighlight.append(line);
      });
      highlight.replaceChildren(numberedHighlight);
      const secondaryFragment = document.createDocumentFragment();
      const secondaryIssues = displayedProblems.filter(issue => issue.editor === secondaryCode);
      const secondaryBoundaries = [0, secondaryCode.value.length];
      for (const issue of secondaryIssues) secondaryBoundaries.push(
        Math.min(issue.start, secondaryCode.value.length), Math.min(issue.end, secondaryCode.value.length));
      secondaryBoundaries.sort((left, right) => left - right);
      for (let index = 0; index < secondaryBoundaries.length - 1; index++) {
        const start = secondaryBoundaries[index];
        const end = secondaryBoundaries[index + 1];
        if (start === end) continue;
        const issue = secondaryIssues.find(item => start < item.end && end > item.start);
        const part = secondaryCode.value.slice(start, end);
        if (issue) {
          const span = document.createElement("span");
          span.className = issue.evaluation ? "error-location" : issue.severity === 2 ? "warning-problem" : "bracket-problem";
          span.textContent = part;
          secondaryFragment.append(span);
        } else secondaryFragment.append(document.createTextNode(part));
      }
      if (secondaryCode.value.endsWith("\n")) secondaryFragment.append(document.createTextNode(" "));
      secondaryHighlight.replaceChildren(secondaryFragment);
      secondaryHighlight.scrollTop = secondaryCode.scrollTop;
      secondaryHighlight.scrollLeft = secondaryCode.scrollLeft;
      parenStatus.textContent = bracket ? (bracket.match === null ? "Unmatched bracket" : "Matching brackets") : "";
      parenStatus.dataset.unmatched = String(bracket?.match === null);
      updateCursorPosition();
      runSelection.disabled = busy || !text.slice(code.selectionStart, code.selectionEnd).trim();
      quickExamples.hidden = Boolean(text.trim());
      runHint.textContent = text.slice(code.selectionStart, code.selectionEnd).trim()
        ? "Run expression evaluates the entire editor; Run selection evaluates only the highlighted code."
        : "Run expression evaluates the entire editor. Select code to enable Run selection.";
      syncEditorScroll();
    }

    function goToProblem(issue) {
      if (issue.editor === secondaryCode && splitEditor.hidden) toggleSplit.click();
      if (workspace.dataset.focus === "console") focusConsole.click();
      issue.editor.focus();
      issue.editor.setSelectionRange(issue.start, issue.start);
      if (issue.editor === code) updateEditor();
    }

    function nextProblem() {
      if (!displayedProblems.length) return;
      const current = displayedProblems.findIndex(issue =>
        issue.editor === activeEditor && issue.start > activeEditor.selectionStart);
      const firstOther = displayedProblems.findIndex(issue => issue.editor !== activeEditor);
      goToProblem(displayedProblems[current >= 0 ? current : firstOther >= 0 ? firstOther : 0]);
    }
    document.getElementById("next-problem").addEventListener("click", nextProblem);

    function resizeHighlight() {
      const style = getComputedStyle(code);
      highlight.style.width = `${code.clientWidth + parseFloat(style.borderLeftWidth) + parseFloat(style.borderRightWidth)}px`;
      syncEditorScroll();
    }

    function updateHistoryControls() {
      previous.disabled = historyIndex === 0;
      next.disabled = historyIndex === history.length;
    }

    function moveHistory(direction) {
      if (direction < 0 && historyIndex === history.length) draft = code.value;
      const index = Math.max(0, Math.min(history.length, historyIndex + direction));
      if (index === historyIndex) return;
      historyIndex = index;
      code.value = index === history.length ? draft : history[index];
      recordEditor(code);
      updateHistoryControls();
      updateEditor();
      code.focus();
    }

    const historyDialog = document.getElementById("history-dialog");
    const historySearch = document.getElementById("history-search");
    const historyResults = document.getElementById("history-results");
    const historyStatus = document.getElementById("history-status");
    function renderHistory() {
      const query = historySearch.value.toLowerCase();
      const matches = history.map((expression, index) => ({ expression, index }))
        .filter(item => item.expression.toLowerCase().includes(query)).reverse();
      historyStatus.textContent = matches.length > 100 ? `${matches.length} matches; showing the most recent 100.` : `${matches.length} matches.`;
      historyResults.replaceChildren();
      for (const { expression, index } of matches.slice(0, 100)) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "button";
        button.textContent = expression;
        button.addEventListener("click", () => {
          if (historyIndex === history.length) draft = code.value;
          historyIndex = index;
          code.value = expression;
          clearErrorLocation();
          updateHistoryControls();
          historyDialog.close();
          code.focus();
        });
        historyResults.appendChild(button);
      }
    }
    document.getElementById("history-search-open").addEventListener("click", () => {
      historySearch.value = "";
      renderHistory();
      historyDialog.showModal();
      historySearch.focus();
    });
    document.getElementById("history-close").addEventListener("click", () => historyDialog.close());
    historySearch.addEventListener("input", renderHistory);

    function consoleText(container) {
      const entries = Array.from(container.querySelectorAll(".entry"));
      const omitted = entries.some(entry => entry.dataset.limitOmitted === "true" || entry.dataset.limitPartial === "true");
      const text = entries.filter(entry => entry.dataset.limitOmitted !== "true").map(entry => {
        const label = entry.querySelector(".entry-label")?.textContent ?? "";
        const content = entry.querySelector(".entry-text")?.textContent ?? "";
        return `${label}: ${content}`;
      });
      if (omitted) text.unshift("[Console output truncated]");
      return text.join("\n");
    }

    function downloadText(name, text) {
      const url = URL.createObjectURL(new Blob([text], { type: "text/plain;charset=utf-8" }));
      const link = document.createElement("a");
      link.href = url;
      link.download = name;
      document.body.append(link);
      link.click();
      link.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    }

    document.getElementById("save-editor").addEventListener("click", () => {
      try {
        downloadText("lisp-expression.scm", activeEditor.value);
        captureBuffer();
        if (activeEditor === code) currentBuffer.savedPrimary = code.value;
        else currentBuffer.savedSecondary = secondaryCode.value;
        updateBufferLabel(currentBuffer);
        saveDrafts();
        setStatus("Editor download started");
      } catch (error) {
        setStatus(`Editor download failed: ${error.message}`, "error");
      }
    });
    document.getElementById("export-console").addEventListener("click", () => {
      try {
        downloadText("lisp-console.txt", consoleText(log));
        setStatus("Console download started");
      } catch (error) {
        setStatus(`Console export failed: ${error.message}`, "error");
      }
    });

    function syncConsoleControls() {
      const hasEntries = Boolean(log.querySelector(".entry"));
      clear.disabled = busy || !hasEntries;
      copy.disabled = busy || !hasEntries;
      document.getElementById("export-console").disabled = busy || !hasEntries;
      for (const button of log.querySelectorAll(".console-run-copy")) button.disabled = busy;
      for (const button of log.querySelectorAll(".console-run-again")) button.disabled = busy || Boolean(pause);
    }

    function updateExampleControls() {
      for (const button of document.querySelectorAll(".example")) button.disabled = busy;
      runExample.disabled = busy || !selectedExample;
      copyExample.disabled = busy || !selectedExample;
    }

    function updateConsoleFilter() {
      const query = consoleSearch.value.trim().toLocaleLowerCase();
      const pinnedOnly = consolePinned.getAttribute("aria-pressed") === "true";
      let visibleEntries = 0;
      for (const item of log.children) {
        if (item.classList.contains("console-run")) {
          const allEntries = Array.from(item.querySelectorAll(".entry"));
          const entries = allEntries.filter(entry => entry.dataset.limitOmitted !== "true");
          const matching = entries.filter(entry => entry.textContent.toLocaleLowerCase().includes(query));
          const summaryMatch = item.querySelector("summary").textContent.toLocaleLowerCase().includes(query);
          const visible = (!pinnedOnly || item.dataset.pinned === "true")
            && entries.length > 0 && (!query || summaryMatch || matching.length > 0);
          item.hidden = !visible;
          if (query && visible) item.open = true;
          for (const entry of allEntries) entry.hidden = entry.dataset.limitOmitted === "true"
            || Boolean(query && !summaryMatch && !matching.includes(entry));
          visibleEntries += visible ? (query && !summaryMatch ? matching.length : entries.length) : 0;
        } else {
          const visible = !pinnedOnly && item.dataset.limitOmitted !== "true" && (!query || item.textContent.toLocaleLowerCase().includes(query));
          item.hidden = !visible;
          if (visible) visibleEntries++;
        }
      }
      consoleFilterEmpty.hidden = (!query && !pinnedOnly) || visibleEntries > 0;
    }

    function refreshRunHistory() {
      const selected = runHistory.value;
      const runs = Array.from(log.querySelectorAll(":scope > .console-run")).reverse();
      runHistory.replaceChildren(new Option("Recent runs", ""));
      for (const run of runs) {
        const option = new Option(run.querySelector("summary")?.dataset.baseLabel ?? `Run ${run.dataset.runNumber}`,
          run.dataset.runNumber);
        runHistory.append(option);
      }
      if (runs.some(run => run.dataset.runNumber === selected)) runHistory.value = selected;
    }

    function trimConsole() {
      while (log.children.length > 50) {
        const oldest = Array.from(log.children).find(item => item.dataset.pinned !== "true");
        if (!oldest) break;
        oldest.remove();
      }
      refreshRunHistory();
    }

    function beginConsoleRun(expression, rerun = null) {
      const run = document.createElement("details");
      run.className = "console-run";
      run.open = true;
      const summary = document.createElement("summary");
      const shortExpression = expression.replace(/\s+/g, " ").slice(0, 100);
      const runNumber = ++consoleRunNumber;
      run.dataset.runNumber = String(runNumber);
      summary.dataset.baseLabel = `Run ${runNumber}: ${shortExpression}`;
      summary.textContent = summary.dataset.baseLabel;
      const time = document.createElement("time");
      const started = new Date();
      time.dateTime = started.toISOString();
      time.textContent = ` · ${started.toLocaleTimeString()}`;
      summary.append(time);
      const content = document.createElement("div");
      content.className = "console-run-content";
      const actions = document.createElement("div");
      actions.className = "console-run-actions";
      const copyRun = document.createElement("button");
      copyRun.type = "button";
      copyRun.className = "button console-run-copy";
      copyRun.textContent = "Copy run";
      copyRun.addEventListener("click", async () => {
        try {
          await navigator.clipboard.writeText(consoleText(content));
          setStatus("Run copied");
        } catch (error) {
          setStatus(`Copy failed: ${error.message}`, "error");
        }
      });
      actions.append(copyRun);
      const pin = document.createElement("button");
      pin.type = "button";
      pin.className = "button";
      pin.textContent = "Pin";
      pin.setAttribute("aria-pressed", "false");
      pin.addEventListener("click", () => {
        const pinned = run.dataset.pinned === "true";
        if (!pinned && log.querySelectorAll('.console-run[data-pinned="true"]').length >= 10) {
          setStatus("Unpin a run before pinning another (maximum 10)", "error");
          return;
        }
        run.dataset.pinned = String(!pinned);
        pin.setAttribute("aria-pressed", String(!pinned));
        pin.textContent = pinned ? "Pin" : "Unpin";
        updateConsoleFilter();
      });
      actions.append(pin);
      if (rerun) {
        const runAgain = document.createElement("button");
        runAgain.type = "button";
        runAgain.className = "button console-run-again";
        runAgain.textContent = "Run again";
        runAgain.addEventListener("click", async () => {
          if (busy || pause) return;
          if (await showConfirm("Run this again? Its side effects will occur again in the current session.", {
            title: "Rerun expression",
            confirmLabel: "Run again",
          })) rerun();
        });
        actions.append(runAgain);
      }
      run.append(summary, actions, content);
      log.append(run);
      activeConsoleRun = content;
      trimConsole();
      updateConsoleFilter();
      syncConsoleControls();
      log.scrollTop = log.scrollHeight;
    }

    function endConsoleRun() {
      if (activeConsoleRun) {
        const entries = activeConsoleRun.querySelectorAll(".entry");
        const outcome = activeConsoleRun.querySelector(".error") ? "with an error" : "complete";
        consoleAnnouncement.textContent = `Run ${consoleRunNumber} ${outcome}; ${entries.length} console entries available.`;
      }
      activeConsoleRun = null;
      syncConsoleControls();
    }

    const entryContents = new WeakMap();
    function renderEntryText(content, outputText, className) {
      content.replaceChildren();
      for (const segment of parseAnsi(outputText)) {
        const span = document.createElement("span");
        if (typeof segment.foreground === "number") span.classList.add(`ansi-${segment.foreground}`);
        else if (segment.foreground) span.style.color = segment.foreground;
        if (typeof segment.background === "number") span.classList.add(`ansi-bg-${segment.background}`);
        else if (segment.background) span.style.backgroundColor = segment.background;
        if (segment.bold) span.classList.add("ansi-bold");
        if (className === "result") {
          for (const token of analyzeScheme(segment.text).tokens) {
            const text = segment.text.slice(token.start, token.end);
            if (!token.type && symbolNames.has(text) && !text.startsWith(":")) {
              const link = document.createElement("a");
              link.href = "#";
              link.textContent = text;
              link.title = `Show documentation for ${text}`;
              link.addEventListener("click", event => {
                event.preventDefault();
                if (busy || pause) { setStatus("Finish the current evaluation before looking up documentation", "error"); return; }
                submitExpression(`:doc ${text}`);
              });
              span.append(link);
            } else span.append(document.createTextNode(text));
          }
        } else span.textContent = segment.text;
        content.append(span);
      }
    }

    function renderConsoleLimit() {
      const contents = Array.from(log.querySelectorAll(".entry-text"));
      const records = contents.map(content => entryContents.get(content));
      const limited = limitConsoleLines(records.map(record => record.text), outputLineLimit);
      for (let index = 0; index < contents.length; index++) {
        const content = contents[index];
        const entry = content.closest(".entry");
        const displayed = limited.entries[index];
        entry.dataset.limitOmitted = String(!displayed);
        entry.dataset.limitPartial = String(Boolean(displayed?.partial));
        if (displayed && records[index].rendered !== displayed.text) {
          renderEntryText(content, displayed.text, records[index].className);
          records[index].rendered = displayed.text;
        }
      }
      consoleTruncated.hidden = !limited.truncated;
      updateConsoleFilter();
    }

    outputLines.addEventListener("change", () => {
      const value = Number(outputLines.value);
      if (!/^\d+$/.test(outputLines.value) || !Number.isSafeInteger(value) || value < 1) {
        outputLines.value = String(outputLineLimit);
        setStatus("Max lines must be a positive whole number", "error");
        return;
      }
      outputLineLimit = value;
      outputLines.value = String(value);
      try {
        localStorage.setItem("lisp-output-lines", outputLines.value);
      } catch (error) {
        setStatus(`Could not save output limit: ${error.message}`, "error");
      }
      renderConsoleLimit();
    });

    function append(className, label, text) {
      const entry = document.createElement("div");
      entry.className = "entry " + className;
      const heading = document.createElement("span");
      heading.className = "entry-label";
      heading.textContent = label;
      const content = document.createElement("span");
      content.className = "entry-text";
      const outputText = String(text);
      entryContents.set(content, { text: outputText, className });
      entry.append(heading, content);
      if (className === "result") {
        const resultActions = document.createElement("div");
        resultActions.className = "result-actions visual-result";
        const copyResult = document.createElement("button");
        copyResult.type = "button";
        copyResult.className = "button";
        copyResult.textContent = "Copy displayed result";
        copyResult.addEventListener("click", async () => {
          try {
            await navigator.clipboard.writeText(content.textContent);
            setStatus("Result copied");
          } catch (error) {
            setStatus(`Copy failed: ${error.message}`, "error");
          }
        });
        const exportResult = document.createElement("button");
        exportResult.type = "button";
        exportResult.className = "button";
        exportResult.textContent = "Export displayed result";
        exportResult.addEventListener("click", () => {
          try {
            downloadText("lisp-result.txt", content.textContent);
            setStatus("Result download started");
          } catch (error) {
            setStatus(`Result export failed: ${error.message}`, "error");
          }
        });
        resultActions.append(copyResult, exportResult);
        if (outputText.length > 600 || outputText.split(/\r\n|\r|\n/).length > 10) {
          content.id = `result-${newIdentifier()}`;
          content.classList.add("result-collapsed");
          const toggle = document.createElement("button");
          toggle.type = "button";
          toggle.className = "button";
          toggle.textContent = "Expand result";
          toggle.setAttribute("aria-expanded", "false");
          toggle.setAttribute("aria-controls", content.id);
          toggle.addEventListener("click", () => {
            const collapsed = content.classList.toggle("result-collapsed");
            toggle.setAttribute("aria-expanded", String(!collapsed));
            toggle.textContent = collapsed ? "Expand result" : "Collapse result";
          });
          resultActions.append(toggle);
        }
        entry.append(resultActions);
        const parsed = parseListResult(outputText);
        if (parsed) {
          let drawing = parseCanvasResult(parsed);
          const visual = document.createElement("div");
          visual.className = "visual-result";
          visual.id = `visual-${newIdentifier()}`;
          visual.hidden = true;
          let drawingCanvas = null;
          if (drawing) {
            drawingCanvas = document.createElement("canvas");
            drawingCanvas.setAttribute("aria-label", "Drawing; the original Scheme data is available above");
            if (!renderCanvas(drawingCanvas, drawing)) visual.textContent = "Canvas rendering is unavailable in this browser.";
            else visual.append(drawingCanvas);
          } else if (isTable(parsed)) {
            const table = document.createElement("table");
            table.setAttribute("aria-label", "Result table");
            for (const row of parsed) {
              const tr = table.insertRow();
              for (const value of row) tr.insertCell().textContent = value;
            }
            visual.append(table);
          } else {
            const makeTree = values => {
              const list = document.createElement("ul");
              if (!values.length) {
                const item = document.createElement("li");
                item.textContent = "()";
                list.append(item);
              }
              for (const value of values) {
                const item = document.createElement("li");
                if (Array.isArray(value)) item.append(makeTree(value));
                else item.textContent = value;
                list.append(item);
              }
              return list;
            };
            visual.append(makeTree(parsed));
          }
          const button = document.createElement("button");
          button.type = "button";
          button.className = "button";
          const showLabel = drawing ? "Show drawing" : isTable(parsed) ? "Show table" : "Show list tree";
          button.textContent = showLabel;
          button.setAttribute("aria-expanded", "false");
          button.setAttribute("aria-controls", visual.id);
          button.addEventListener("click", () => {
            visual.hidden = !visual.hidden;
            button.setAttribute("aria-expanded", String(!visual.hidden));
            button.textContent = visual.hidden ? showLabel : "Hide visualization";
          });
          const controls = document.createElement("div");
          controls.className = "visual-result";
          controls.append(button);
          const jsonExport = document.createElement("button");
          jsonExport.type = "button";
          jsonExport.className = "button";
          jsonExport.textContent = "Export JSON";
          jsonExport.addEventListener("click", () => {
            try {
              downloadText("lisp-result.json", exportSchemeResultAsJson(parsed));
              setStatus("Result JSON download started");
            } catch (error) {
              setStatus(`JSON export failed: ${error.message}`, "error");
            }
          });
          controls.append(jsonExport);
          if (isTable(parsed) && parsed.every(row => row.every(cell => cell.startsWith('"') && cell.endsWith('"')))) {
            const csvExport = document.createElement("button");
            csvExport.type = "button";
            csvExport.className = "button";
            csvExport.textContent = "Export CSV";
            csvExport.addEventListener("click", () => {
              try {
                downloadText("lisp-result.csv", exportSchemeTableAsCsv(parsed));
                setStatus("Result CSV download started");
              } catch (error) {
                setStatus(`CSV export failed: ${error.message}`, "error");
              }
            });
            controls.append(csvExport);
          }
          if (drawing) {
            const editButton = document.createElement("button");
            editButton.type = "button";
            editButton.className = "button";
            editButton.textContent = "Edit drawing";
            editButton.addEventListener("click", () => openCanvasEditor(drawing, updated => {
              drawing = updated;
              if (drawingCanvas) renderCanvas(drawingCanvas, drawing);
              const text = canvasSchemeSource(drawing, false);
              content.textContent = text;
              const retained = entryContents.get(content);
              if (retained) retained.text = text;
            }));
            controls.append(editButton);
          }
          entry.append(controls, visual);
        }
      }
      const container = activeConsoleRun ?? log;
      container.appendChild(entry);
      if (activeConsoleRun) {
        const run = activeConsoleRun.closest(".console-run");
        while (activeConsoleRun.children.length > 50) {
          activeConsoleRun.firstElementChild.remove();
          const trimmed = Number(run.dataset.trimmed ?? 0) + 1;
          run.dataset.trimmed = String(trimmed);
          const summary = run.querySelector("summary");
          summary.firstChild.textContent = `${summary.dataset.baseLabel} (${trimmed} earlier entries omitted)`;
        }
      } else {
        trimConsole();
      }
      renderConsoleLimit();
      syncConsoleControls();
      if (!entry.hidden) log.scrollTop = log.scrollHeight;
      return entry;
    }

    function setActiveOperation(operation) {
      activeOperation = operation;
      stopEvaluation.hidden = !operation;
      stopEvaluation.disabled = !operation || operation.stopRequested;
    }

    async function evaluateCancelable(payload) {
      const operation = { id: newIdentifier(), sessionId: null, started: false, stopRequested: false };
      setActiveOperation(operation);
      try {
        const previousSessionId = sessionId;
        const session = await post("/api/session", { sessionId: previousSessionId });
        operation.sessionId = session.sessionId;
        saveSession(session.sessionId);
        if (previousSessionId && previousSessionId !== session.sessionId) announceSessionUnavailable();
        if (operation.stopRequested) return { sessionId: session.sessionId, error: "evaluation interrupted by user" };
        operation.started = true;
        return await post("/api/eval", { ...payload, sessionId: operation.sessionId, operationId: operation.id });
      } finally {
        if (activeOperation === operation) setActiveOperation(null);
      }
    }

    async function resumeCancelable(operationId, action) {
      const operation = { id: operationId, sessionId, started: true, stopRequested: false };
      setActiveOperation(operation);
      try {
        return await post("/api/debug", { sessionId: operation.sessionId, operationId, action });
      } finally {
        if (activeOperation === operation) setActiveOperation(null);
      }
    }

    stopEvaluation.addEventListener("click", async () => {
      const operation = activeOperation;
      if (!operation || operation.stopRequested) return;
      operation.stopRequested = true;
      stopEvaluation.disabled = true;
      setStatus("Stopping evaluation…");
      if (!operation.started) return;
      try {
        const deadline = Date.now() + 5000;
        while (activeOperation === operation && Date.now() < deadline) {
          const result = await post("/api/stop", { sessionId: operation.sessionId, operationId: operation.id });
          if (result.requested) return;
          await new Promise(resolve => setTimeout(resolve, 75));
        }
        if (activeOperation === operation) throw new Error("Evaluation has not started on the server");
      } catch (error) {
        if (activeOperation === operation) {
          operation.stopRequested = false;
          stopEvaluation.disabled = false;
          setStatus(`Could not stop evaluation: ${error.message}`, "error");
        }
      }
    });

    function saveSession(id) {
      sessionId = id;
      localStorage.setItem("lisp-session-id", id);
      updateSessionLabel();
    }

    function showPause(details) {
      pause = details;
      append("output", "Debug", `Paused in ${details.procedure}${details.source ? ` at ${details.source}` : ""}\n${details.expression}\nUse Continue, Step into, Step over, Step out, Stop, Locals, or Backtrace.`);
      debuggerPanel.hidden = false;
      debuggerLocation.textContent = `in ${details.procedure}${details.source ? ` at ${details.source}` : ""}: ${details.expression}`;
      setExecutionState("paused");
      setStatus("Debugger paused");
      pauseExpires = Date.now() + details.timeoutMs;
      debuggerDetails.textContent = "Choose Locals or Backtrace to inspect this pause.";
      updateDebuggerControls();
      syncConsoleControls();
      updateDebuggerCountdown();
      schedulePauseTimeout(details);
    }

    function updateDebuggerCountdown() {
      clearTimeout(debuggerCountdownTimer);
      if (!pause) return;
      const remaining = Math.max(0, pauseExpires - Date.now());
      if (remaining === 0) {
        debuggerCountdown.textContent = "Pause timeout reached; stopping…";
        return;
      }
      const seconds = Math.ceil(remaining / 1000);
      const minutes = Math.floor(seconds / 60);
      debuggerCountdown.textContent = `Auto-stops in ${minutes}:${String(seconds % 60).padStart(2, "0")}`;
      debuggerCountdownTimer = setTimeout(updateDebuggerCountdown, 1000);
    }

    function clearPause() {
      clearTimeout(pauseTimer);
      clearTimeout(debuggerCountdownTimer);
      pause = null;
      setExecutionState(busy ? "running" : "ready");
      debuggerPanel.hidden = true;
      debuggerLocation.textContent = "";
      debuggerCountdown.textContent = "";
      debuggerDetails.textContent = "Choose Locals or Backtrace to inspect a pause.";
      updateDebuggerControls();
      syncConsoleControls();
    }

    function schedulePauseTimeout(details) {
      clearTimeout(pauseTimer);
      pauseTimer = setTimeout(async () => {
        if (!pause || pause.operationId !== details.operationId) return;
        if (busy) {
          schedulePauseTimeout(details);
          return;
        }
        try {
          const data = await post("/api/debug", { sessionId, operationId: details.operationId, action: "stop" });
          if (!pause || pause.operationId !== details.operationId) return;
          clearPause();
          if (data.output) append("output", "Output", data.output.replace(/\r?\n$/, ""));
          append("error", "Error", data.error || "Debugger pause timed out.");
          setStatus("Evaluation failed", "error");
        } catch (error) {
          setStatus(`Debugger status failed: ${error.message}`, "error");
          if (pause && pause.operationId === details.operationId) schedulePauseTimeout(details);
        }
      }, Math.max(5000, pauseExpires - Date.now() + 1000));
    }

    async function recoverSession(id, wasRunning = false) {
      if (!id || id !== sessionId || pause) return;
      if (busy && !activeOperation?.recovered) {
        setTimeout(() => recoverSession(id, wasRunning), 1000);
        return;
      }
      try {
        const state = await post("/api/debug/state", { sessionId: id });
        if (id !== sessionId || pause || (busy && !activeOperation?.recovered)) return;
        if (state.state === "paused") {
          if (activeOperation?.recovered) {
            setActiveOperation(null);
            setBusy(false);
          }
          showPause(state.pause);
        } else if (state.state === "running") {
          if (!state.operationId) throw new Error("Running evaluation has no operation ID");
          if (activeOperation?.id !== state.operationId || !activeOperation.recovered)
            setActiveOperation({ id: state.operationId, sessionId: id, started: true, stopRequested: false, recovered: true });
          if (!busy) setBusy(true, "Evaluation running in another request", true);
          setTimeout(() => recoverSession(id, true), 1000);
        } else {
          if (activeOperation?.recovered) {
            setActiveOperation(null);
            setBusy(false);
          }
          if (!(wasRunning || state.timedOut) || !state.result) return;
          beginConsoleRun("Recovered evaluation");
          if (state.result.output) append("output", "Output", state.result.output.replace(/\r?\n$/, ""));
          if (state.result.error) {
            const stopped = state.result.error === "evaluation interrupted by user";
            append(stopped ? "output" : "error", stopped ? "Status" : "Error", stopped ? "Evaluation stopped." : state.result.error);
            if (!stopped) showErrorLocation(state.result.errorSource, "", null);
            if (stopped) setExecutionState("stopped");
            setStatus(stopped ? "Evaluation stopped" : "Evaluation failed", stopped ? "" : "error");
          } else {
            if (state.result.result !== null) append("result", "Result", state.result.result);
            setStatus("Ready");
          }
          if (state.result.metrics) appendMetrics(state.result.metrics);
          endConsoleRun();
        }
      } catch (error) {
        if (activeOperation?.recovered) {
          setActiveOperation(null);
          setBusy(false);
        }
        setStatus(`Session status failed: ${error.message}`, "error");
      }
    }

    async function inspectPause(action, argument = "") {
      if (!pause || busy) return;
      const operationId = pause.operationId;
      setBusy(true, `Reading ${action}…`);
      let failed = false;
      try {
        const inspection = await post("/api/debug", { sessionId, operationId, action, argument });
        if (pause?.operationId !== operationId) return;
        if (inspection.error) throw new Error(inspection.error);
        debuggerDetails.textContent = inspection.output || "(none available)";
      } catch (error) {
        debuggerDetails.textContent = `Could not load ${action}: ${error.message}`;
        setStatus(`Debugger inspection failed: ${error.message}`, "error");
        failed = true;
      } finally {
        endConsoleRun();
        setBusy(false);
        if (!failed && pause) setStatus("Debugger paused");
      }
    }

    async function runSubmission(expr, fileContent = null, editorOffset = null, sourceEditor = code) {
      const sourceSnapshot = editorOffset === null ? null : sourceEditor.value;
      const sourceBufferId = currentBuffer.id;
      clearErrorLocation();
      beginConsoleRun(expr, () => runSubmission(expr, fileContent));
      append("prompt", "Input", expr);
      history.push(expr);
      historyIndex = history.length;
      draft = code.value;
      updateHistoryControls();
      setBusy(true, "Evaluating…", true);
      const requestStart = performance.now();
      let failed = false;
      let stopped = false;
      let outcome = null;
      try {
        let data;
        const command = expr.split(/\s+/, 1)[0].toLowerCase();
        if (pause) {
          if (command === ":backtrace" || command === ":locals" || command === ":break" || command === ":watch") {
            const inspection = await post("/api/debug", { sessionId, operationId: pause.operationId, action: command.slice(1), argument: expr.slice(command.length).trim() });
            if (inspection.error) throw new Error(inspection.error);
            append("output", "Debug", inspection.output);
            setBusy(false);
            setStatus("Debugger paused");
            return;
          }
          if (command === ":help" || command === ":") {
            append("output", "Help", webHelp);
            setBusy(false);
            setStatus("Debugger paused");
            return;
          }
          if (![":continue", ":step", ":next", ":finish", ":out", ":stop", ":quit", ":exit"].includes(command)) {
            throw new Error("Evaluation is paused. Use a debugger command or reset the session.");
          }
          clearTimeout(pauseTimer);
          stopped = command === ":stop";
          const action = [":stop", ":quit", ":exit"].includes(command) ? "stop"
            : command === ":out" ? "finish" : command.slice(1);
          data = action === "stop"
            ? await post("/api/debug", { sessionId, operationId: pause.operationId, action })
            : await resumeCancelable(pause.operationId, action);
          clearPause();
          if (command === ":quit" || command === ":exit") {
            data = await post("/api/reset", { sessionId });
            append("output", "Session", "Session ended and reset.");
            showSessionNotice("Session reset; previous definitions were cleared. Console output remains.");
          }
        } else if (command === ":quit" || command === ":exit") {
          data = await post("/api/reset", { sessionId });
          append("output", "Session", "Session ended and reset.");
          showSessionNotice("Session reset; previous definitions were cleared. Console output remains.");
        } else {
          data = await evaluateCancelable({ code: fileContent ?? expr, isFile: fileContent !== null, fileName: fileContent !== null ? expr.slice(6) : null });
        }
        saveSession(data.sessionId);
        if ((command === ":help" || command === ":") && !data.error) append("output", "Help", webHelp);
        else if (data.output) append("output", "Output", data.output.replace(/\r?\n$/, ""));
        if (data.error === "evaluation interrupted by user") {
          stopped = true;
          append("output", "Status", "Evaluation stopped.");
        } else if (data.error) {
          const entry = append("error", "Error", data.error);
          showErrorLocation(data.errorSource, expr, sourceEditor.value === sourceSnapshot ? editorOffset : null, sourceEditor, data.error);
          const errorContext = showInlineError(data.error, data.errorSource, expr, editorOffset, sourceEditor, sourceSnapshot);
          let errorHint = "Finding suggestions…";
          
          if (sessionId && data.error) {
            try {
              const suggestResponse = await post("/api/errors/suggest", { sessionId, errorMessage: data.error });
              const suggestion = suggestResponse?.suggestions?.[0];
              errorHint = suggestion
                ? `Suggestion: ${suggestion.suggestion} ${suggestion.explanation}`.trim()
                : "No suggestion is available for this error.";
              if (inlineErrorContext === errorContext && errorContext) inlineErrorHint.textContent = errorHint;
              if (suggestResponse?.suggestions && suggestResponse.suggestions.length > 0) {
                const suggestionsDiv = document.createElement("div");
                suggestionsDiv.className = "error-suggestions";
                for (const suggestion of suggestResponse.suggestions) {
                  const item = document.createElement("p");
                  const heading = document.createElement("strong");
                  heading.textContent = `Suggestion: ${suggestion.suggestion}`;
                  item.append(heading);
                  if (suggestion.explanation) {
                    item.append(` ${suggestion.explanation}`);
                  }
                  suggestionsDiv.append(item);
                }
                entry.append(suggestionsDiv);
              }
            } catch (error) {
              errorHint = `Error guidance unavailable: ${error.message}`;
              if (inlineErrorContext === errorContext && errorContext) inlineErrorHint.textContent = errorHint;
              const notice = document.createElement("div");
              notice.className = "error-suggestions";
              notice.textContent = `Error guidance unavailable: ${error.message}`;
              entry.append(notice);
            }
          }
          
          if (editorOffset !== null && data.errorSource?.sourceName === "<web>"
            && sourceSnapshot.slice(editorOffset, editorOffset + expr.length) === expr) {
            const jump = document.createElement("button");
            jump.type = "button";
            jump.className = "button visual-result";
            jump.textContent = `Go to error in ${sourceEditor === code ? "editor" : "second editor"}`;
            jump.addEventListener("click", () => {
              const buffer = buffers.find(item => item.id === sourceBufferId);
              if (!buffer) {
                setStatus("The editor tab for this error has been closed", "error");
                return;
              }
              if (buffer === currentBuffer) captureBuffer();
              if ((sourceEditor === code ? buffer.primary : buffer.secondary) !== sourceSnapshot) {
                setStatus("The editor has changed since this error; its location may no longer be valid", "error");
                return;
              }
              if (busy) {
                setStatus("Wait for the current evaluation to finish before navigating", "error");
                return;
              }
              activateBuffer(buffer);
              showErrorLocation(data.errorSource, expr, editorOffset, sourceEditor, data.error);
              if (showInlineError(data.error, data.errorSource, expr, editorOffset, sourceEditor, sourceSnapshot))
                inlineErrorHint.textContent = errorHint;
            });
            entry.append(jump);
          }
          failed = true;
        } else if (data.result !== null && data.result !== undefined) {
          append("result", "Result", data.result);
        }
        if (data.metrics) appendMetrics(data.metrics);
        if (data.profile) appendFunctionProfile(data.profile);
        if (data.pause) showPause(data.pause);
        outcome = data;
      } catch (error) {
        append("error", "Error", `Request failed: ${error.message}`);
        if (pause) schedulePauseTimeout(pause);
        failed = true;
      } finally {
        append("output", "Time", `${(performance.now() - requestStart).toFixed(1)} ms request time (includes network)`);
        endConsoleRun();
        if (outcome) {
          for (const uri of languageVersions.keys()) languageDirty.add(uri);
        }
        setBusy(false);
        if (outcome?.pause && debuggerWatchNames.value.trim())
          void inspectPause("watch", debuggerWatchNames.value);
        if (failed) setStatus("Evaluation failed", "error");
        else if (pause) setStatus("Debugger paused");
        else if (stopped) {
          setExecutionState("stopped");
          setStatus("Evaluation stopped");
        }
      }
      return outcome;
    }

    function submitExpression(value, editorBaseOffset = null, sourceEditor = code) {
      const expr = value.trim();
      if (!expr || busy) return;
      if (!pause && /^:load(?:\s|$)/i.test(expr)) {
        if (expr.toLowerCase() !== ":load") {
          append("error", "Error", "Use :load without a path to choose a local file.");
          return;
        }
        openFilePicker();
        return;
      }
      if (!pause && expr.toLowerCase() === ":stop") {
        append("error", "Error", "There is no paused evaluation to stop.");
        return;
      }
      const leadingWhitespace = value.length - value.trimStart().length;
      runSubmission(expr, null, editorBaseOffset === null ? null : editorBaseOffset + leadingWhitespace, sourceEditor);
    }

    function openFilePicker(action = "load") {
      if (busy || pause) return;
      fileAction = action;
      fileInput.value = "";
      fileInput.click();
    }

    openFileButton.addEventListener("click", () => openFilePicker("edit"));
    loadFileButton.addEventListener("click", () => openFilePicker());
    importDataButton.addEventListener("click", () => {
      if (busy || pause) return;
      importDataFile.value = "";
      importDataFile.click();
    });
    importDataFile.addEventListener("change", async () => {
      const file = importDataFile.files[0];
      if (!file) return;
      try {
        if (busy || pause) throw new Error("The session is busy or paused.");
        if (file.size > 1_000_000) throw new RangeError("Import files must be no larger than 1 MB.");
        const extension = file.name.toLowerCase().split(".").at(-1);
        const source = importDataAsScheme(await file.text(), extension);
        insertEditorText(source);
        setStatus(`${file.name} imported as quoted Scheme data`);
      } catch (error) {
        append("error", "Import error", `Could not import data: ${error.message}`);
        setStatus("Data import failed", "error");
      } finally {
        importDataFile.value = "";
      }
    });
    document.getElementById("debug-continue").addEventListener("click", () => submitExpression(":continue"));
    document.getElementById("debug-step").addEventListener("click", () => submitExpression(":step"));
    document.getElementById("debug-next").addEventListener("click", () => submitExpression(":next"));
    document.getElementById("debug-finish").addEventListener("click", () => submitExpression(":finish"));
    document.getElementById("debug-stop").addEventListener("click", () => submitExpression(":stop"));
    document.getElementById("debug-locals").addEventListener("click", () => inspectPause("locals"));
    document.getElementById("debug-backtrace").addEventListener("click", () => inspectPause("backtrace"));
    document.getElementById("debugger-watch-form").addEventListener("submit", event => {
      event.preventDefault();
      inspectPause("watch", debuggerWatchNames.value);
    });
    document.getElementById("debugger-breakpoint-form").addEventListener("submit", event => {
      event.preventDefault();
      submitExpression(`:break ${debuggerBreakpointSpec.value.trim()}`);
    });
    document.getElementById("debugger-breakpoint-list").addEventListener("click", () => submitExpression(":break"));

    form.addEventListener("submit", (event) => {
      event.preventDefault();
      submitExpression(code.value, 0);
    });

    runSelection.addEventListener("click", () => {
      submitExpression(code.value.slice(code.selectionStart, code.selectionEnd), code.selectionStart);
    });

    function appendMetrics(metrics) {
      append("output", "Runtime", `${metrics.elapsedMs.toFixed(3)} ms server elapsed; ${metrics.processAllocatedBytes.toLocaleString()} process-wide allocated bytes (approximate)`);
    }

    async function appendFunctionProfile(report) {
      const entry = document.createElement("div");
      entry.className = "entry output profile-output";
      const heading = document.createElement("span");
      heading.className = "entry-label";
      heading.textContent = "Function profile (inclusive time)";
      const controls = document.createElement("div");
      controls.className = "dialog-controls";
      const exportButton = document.createElement("button");
      exportButton.type = "button";
      exportButton.className = "button";
      exportButton.textContent = "Export profile JSON";
      exportButton.addEventListener("click", () => {
        try {
          downloadText("lisp-profile.json", JSON.stringify(report, null, 2));
          setStatus("Profile JSON download started");
        } catch (error) {
          setStatus(`Profile export failed: ${error.message}`, "error");
        }
      });
      controls.append(exportButton);
      
      const tree = document.createElement("div");
      tree.className = "profile-tree";
      const rootTime = report.functions.reduce((total, node) => total + node.inclusiveMs, 0);
      const addRows = (nodes, depth, parentTime) => {
        for (const node of nodes) {
          const row = document.createElement("div");
          row.className = "profile-row";
          row.style.paddingLeft = `${Math.min(depth, 16) * 12}px`;
          const name = document.createElement("span");
          name.className = "profile-name";
          name.textContent = node.name;
          name.title = node.name;
          const track = document.createElement("span");
          track.className = "profile-bar-track";
          track.setAttribute("aria-label", `${node.inclusiveMs.toFixed(3)} milliseconds inclusive`);
          const bar = document.createElement("span");
          bar.className = "profile-bar";
          bar.style.width = `${parentTime > 0 ? Math.min(100, node.inclusiveMs / parentTime * 100) : 0}%`;
          track.append(bar);
          const meta = document.createElement("span");
          meta.className = "profile-meta";
          meta.textContent = `${node.inclusiveMs.toFixed(3)} ms · ${node.calls} calls`;
          row.append(name, track, meta);
          tree.append(row);
          addRows(node.children, depth + 1, node.inclusiveMs);
        }
      };
      addRows(report.functions, 0, rootTime);
      if (report.truncated) {
        const notice = document.createElement("span");
        notice.className = "profile-meta";
        notice.textContent = "Profile tree truncated at its collection limit.";
        tree.append(notice);
      }
      
      entry.append(heading, controls, tree);
      (activeConsoleRun ?? log).append(entry);
      
      // Try to fetch and display profile analysis
      try {
        const response = await post("/api/profile/analyze", { profile: report });
        if (response && response.hotspots && response.hotspots.length > 0) {
          const analysisDiv = document.createElement("div");
          analysisDiv.className = "entry output profile-output";
          
          const analysisHeading = document.createElement("span");
          analysisHeading.className = "entry-label";
          analysisHeading.textContent = "Profile Analysis";
          analysisDiv.appendChild(analysisHeading);
          
          const analysisList = document.createElement("div");
          analysisList.className = "profile-tree";
          analysisList.style.marginTop = "0.5rem";
          
          // Show hotspots
          const hotspotHeader = document.createElement("div");
          hotspotHeader.style.marginBottom = "0.5rem";
          hotspotHeader.style.fontWeight = "bold";
          hotspotHeader.style.color = "var(--accent)";
          hotspotHeader.textContent = `🔥 Hotspots (Total time: ${response.totalTimeMs.toFixed(1)}ms)`;
          analysisList.appendChild(hotspotHeader);
          
          for (const hotspot of response.hotspots.slice(0, 5)) {
            const item = document.createElement("div");
            item.className = "profile-row";
            
            const nameSpan = document.createElement("span");
            nameSpan.className = "profile-name";
            nameSpan.textContent = hotspot.name;
            nameSpan.title = hotspot.name;
            
            const track = document.createElement("span");
            track.className = "profile-bar-track";
            const bar = document.createElement("span");
            bar.className = "profile-bar";
            bar.style.width = `${hotspot.timePercentage}%`;
            track.append(bar);
            
            const metaSpan = document.createElement("span");
            metaSpan.className = "profile-meta";
            metaSpan.textContent = `${hotspot.timePercentage.toFixed(1)}% · ${hotspot.calls} calls · ${hotspot.avgTimeMs.toFixed(3)}ms avg`;
            
            item.append(nameSpan, track, metaSpan);
            analysisList.appendChild(item);
          }
          
          if (response.coldFunctions && response.coldFunctions.length > 0) {
            const coldHeader = document.createElement("div");
            coldHeader.style.marginTop = "0.8rem";
            coldHeader.style.marginBottom = "0.3rem";
            coldHeader.style.fontWeight = "bold";
            coldHeader.style.color = "var(--muted)";
            coldHeader.textContent = "❄️ Cold functions (high call count, low time)";
            analysisList.appendChild(coldHeader);
            
            const coldList = document.createElement("div");
            coldList.style.paddingLeft = "1rem";
            coldList.style.fontSize = "0.85rem";
            for (const func of response.coldFunctions) {
              const item = document.createElement("div");
              item.textContent = func;
              item.style.color = "var(--muted)";
              coldList.appendChild(item);
            }
            analysisList.appendChild(coldList);
          }
          
          analysisDiv.appendChild(analysisList);
          (activeConsoleRun ?? log).append(analysisDiv);
        }
      } catch (error) {
        // Silently fail - analysis is nice to have but not critical
      }
    }

    compareCode.addEventListener("click", async () => {
      const expressions = [code.value.trim(), secondaryCode.value.trim()];
      if (busy || pause) { setStatus("Finish the current evaluation before comparing", "error"); return; }
      if (expressions.some(expression => !expression || expression.startsWith(":"))) {
        setStatus("Enter a Scheme expression in each editor before comparing", "error");
        return;
      }
      if (!await showConfirm("Run both expressions once, in order, in the current session? Both can change session state.", {
        title: "Compare expressions",
        confirmLabel: "Run comparison",
      })) return;
      setBusy(true, "Comparing expressions…", true);
      const metrics = [];
      try {
        for (const [index, expression] of expressions.entries()) {
          beginConsoleRun(`Comparison ${index + 1}: ${expression}`, () => submitExpression(expression));
          append("prompt", "Input", expression);
          const result = await evaluateCancelable({ code: expression });
          saveSession(result.sessionId);
          if (result.output) append("output", "Output", result.output.replace(/\r?\n$/, ""));
          if (result.result !== null && result.result !== undefined) append("result", "Result", result.result);
          if (result.metrics) { metrics.push(result.metrics); appendMetrics(result.metrics); }
          if (result.pause) {
            showPause(result.pause);
            throw new Error(index === 0
              ? "Comparison paused in the first expression; the second was not run."
              : "Comparison paused in the second expression.");
          }
          if (result.error) {
            append("error", "Error", result.error);
            throw new Error(result.error === "evaluation interrupted by user"
              ? "Comparison stopped; remaining expressions were not run."
              : `Comparison stopped after expression ${index + 1} failed.`);
          }
          if (!result.metrics) throw new Error(`Metrics unavailable for expression ${index + 1}.`);
          endConsoleRun();
        }
        const difference = metrics[1].elapsedMs - metrics[0].elapsedMs;
        append("output", "Compare", `Second minus first: ${difference.toFixed(3)} ms server elapsed. Each expression ran once; results may vary.`);
        setStatus("Comparison complete");
      } catch (error) {
        append("error", "Error", error.message);
        setStatus(error.message, "error");
      } finally {
        endConsoleRun();
        const message = status.textContent;
        const state = status.dataset.state;
        setBusy(false);
        setStatus(message, state);
      }
    });
    profileCode.addEventListener("click", async () => {
      const expression = activeEditor.value.slice(activeEditor.selectionStart, activeEditor.selectionEnd).trim() || activeEditor.value.trim();
      if (!expression || expression.startsWith(":")) { setStatus("Select or enter a Scheme expression to profile", "error"); return; }
      if (await showConfirm("Profile this expression? It will run once and may change session state.", {
        title: "Profile expression",
        confirmLabel: "Profile",
      })) submitExpression(`:profile ${expression}`);
    });
    showStats.addEventListener("click", () => submitExpression(":stats"));

    const ensureLanguageSession = createSessionEnsurer({
      getSessionId: () => sessionId,
      saveSession,
      onExpired: announceSessionUnavailable,
    });

    function applyLanguageDiagnostics(uri, version, text, diagnostics) {
      const current = languageVersions.get(uri);
      if (!current || current.version !== version || current.text !== text)
        return;
      languageDiagnostics.set(uri, { version, text, diagnostics });
      languageDirty.delete(uri);
      updateEditor();
    }

    async function sendLanguageDocument(uri, version, text, refreshPeers = true) {
      if (busy || pause) return;
      await ensureLanguageSession();
      if (busy || pause) return;
      const response = await post("/api/language/document", { sessionId, uri, version, text });
      applyLanguageDiagnostics(uri, version, text, response.diagnostics);
      if (refreshPeers) {
        const peers = [code, secondaryCode]
          .map(editor => ({ uri: languageDocumentUri(currentBuffer, editor), text: editor.value }))
          .filter(peer => peer.uri !== uri && languageVersions.has(peer.uri));
        await Promise.all(peers.map(peer =>
          sendLanguageDocument(peer.uri, languageVersion(peer.uri, peer.text), peer.text, false)));
      }
    }

    function scheduleLanguageDocumentSync(editor, buffer = currentBuffer) {
      const uri = languageDocumentUri(buffer, editor);
      const text = buffer === currentBuffer
        ? editor.value
        : editor === code ? buffer.primary : buffer.secondary;
      const version = languageVersion(uri, text);
      clearTimeout(languageSyncTimers.get(uri));
      languageSyncTimers.delete(uri);
      languageDirty.add(uri);
      if (busy || pause) return;

      languageSyncTimers.set(uri, setTimeout(() => {
        languageSyncTimers.delete(uri);
        sendLanguageDocument(uri, version, text).catch(error => {
          setStatus(`Language diagnostics unavailable: ${error.message}`, "error");
        });
      }, 180));
    }

    function closeLanguageDocuments(buffer) {
      for (const editor of [code, secondaryCode]) {
        const uri = languageDocumentUri(buffer, editor);
        clearTimeout(languageSyncTimers.get(uri));
        languageSyncTimers.delete(uri);
        languageVersions.delete(uri);
        languageDiagnostics.delete(uri);
        languageDirty.delete(uri);
        if (sessionId) {
          post("/api/language/document/close", { sessionId, uri }).catch(error => {
            setStatus(`Could not close language document: ${error.message}`, "error");
          });
        }
      }
      updateEditor();
    }

    async function syncLanguageWorkspace() {
      if (busy || pause)
        throw new Error("Finish the current evaluation before using language tools.");
      await ensureLanguageSession();
      captureBuffer();
      const documents = [];
      for (const buffer of buffers) {
        for (const editor of [code, secondaryCode]) {
          const uri = languageDocumentUri(buffer, editor);
          const text = editor === code ? buffer.primary : buffer.secondary;
          if (!text && !languageVersions.has(uri)) continue;
          clearTimeout(languageSyncTimers.get(uri));
          languageSyncTimers.delete(uri);
          documents.push({ uri, text, version: languageVersion(uri, text) });
        }
      }
      const results = await Promise.all(documents.map(async ({ uri, text, version }) => {
        const response = await post("/api/language/document", { sessionId, uri, version, text });
        applyLanguageDiagnostics(uri, version, text, response.diagnostics);
      }));
      updateEditor();
      return results;
    }

    async function getLanguageSymbolContext(editor) {
      const buffer = currentBuffer;
      const text = editor.value;
      const offset = editor.selectionStart;
      await syncLanguageWorkspace();
      if (buffer !== currentBuffer || editor.value !== text || editor.selectionStart !== offset)
        throw new Error("The editor changed; try again.");
      const uri = languageDocumentUri(buffer, editor);
      const position = languagePositionAt(text, offset);
      const request = { sessionId, uri, line: position.line, character: position.character };
      const symbol = symbolAt(text, offset);
      let symbolEnd = offset;
      while (symbolEnd < text.length && !/[\s()[\]{}"'`,;#]/.test(text[symbolEnd])) symbolEnd++;
      const completionPosition = languagePositionAt(text, symbolEnd);
      const [hoverResponse, definitionResponse, completionResponse] = await Promise.all([
        post("/api/language/hover", request),
        post("/api/language/definition", request),
        symbol ? post("/api/complete", {
          ...request, ...completionPosition, prefix: symbol, text, version: languageVersion(uri, text),
        }) : Promise.resolve(null),
      ]);
      if (buffer !== currentBuffer || editor.value !== text || editor.selectionStart !== offset)
        throw new Error("The editor changed; try again.");
      const candidate = completionResponse?.items?.find(item => item.label === symbol);
      return {
        buffer,
        editor,
        text,
        offset,
        symbol,
        hover: hoverResponse.hover,
        definition: definitionResponse.definition,
        isMacro: candidate?.kind === "Keyword"
          && (candidate.detail === "Scheme macro" || /^\((?:macro|define-syntax)\b/.test(candidate.detail ?? "")),
      };
    }

    function showSymbolInfo(context) {
      symbolInfoContext = context;
      const value = context.hover?.contents?.value;
      const example = symbolExample(context.symbol);
      symbolInfoTitle.textContent = context.symbol ? `Symbol information: ${context.symbol}` : "Symbol information";
      symbolInfoContent.replaceChildren();
      if (value) symbolInfoContent.append(renderMarkdown(value));
      else symbolInfoContent.textContent = "No documentation is available at this position.";
      symbolExamplePanel.hidden = !example;
      symbolExampleInsert.hidden = !example || symbolAt(context.text, context.offset) !== context.symbol;
      symbolExampleCode.textContent = example ?? "";
      symbolDefinitionButton.disabled = !context.definition;
      symbolExpansion.hidden = true;
      symbolExpansionCode.textContent = "";
      const invocation = symbolAt(context.text, context.offset) === context.symbol
        ? invocationAt(context.text, context.offset) : null;
      context.expansionForm = context.isMacro ? invocation ?? example : null;
      symbolExpand.hidden = !context.expansionForm;
      symbolExpand.textContent = invocation ? "Expand form" : "Expand example";
      symbolInfoDialog.showModal();
    }

    async function inspectSymbol(editor = activeEditor) {
      try {
        const context = await getLanguageSymbolContext(editor);
        context.isMacro ||= context.hover?.contents?.value?.includes("**Scheme macro**") ?? false;
        showSymbolInfo(context);
      } catch (error) {
        setStatus(`Symbol information unavailable: ${error.message}`, "error");
      }
    }

    function navigateToDefinition(definition) {
      const match = /^lisp-web:\/\/buffer\/([^/]+)\/(primary|secondary)$/.exec(definition.uri);
      const buffer = match && buffers.find(item => item.id === match[1]);
      if (!buffer) {
        setStatus("The definition is not in an open editor buffer", "error");
        return;
      }
      if (buffer !== currentBuffer) activateBuffer(buffer);
      const editor = match[2] === "primary" ? code : secondaryCode;
      const start = offsetForLanguagePosition(editor.value, definition.range.start);
      const end = offsetForLanguagePosition(editor.value, definition.range.end);
      editor.focus();
      editor.setSelectionRange(start, end);
      editor.scrollIntoView({ block: "nearest" });
      symbolInfoDialog.close();
      setStatus(`Definition found in ${buffer.name}`);
    }

    async function goToDefinition(editor = activeEditor) {
      try {
        const context = await getLanguageSymbolContext(editor);
        if (!context.definition) {
          setStatus("No open-buffer definition found at this position");
          return;
        }
        navigateToDefinition(context.definition);
      } catch (error) {
        setStatus(`Definition lookup unavailable: ${error.message}`, "error");
      }
    }

    document.getElementById("inspect-symbol").addEventListener("click", () => inspectSymbol());
    document.getElementById("go-to-definition").addEventListener("click", () => goToDefinition());
    symbolExampleInsert.addEventListener("click", () => {
      const context = symbolInfoContext;
      const example = context && symbolExample(context.symbol);
      if (!example || context.buffer !== currentBuffer || context.editor.value !== context.text) {
        setStatus("The editor changed; request symbol information again", "error");
        return;
      }
      const insertion = exampleInsertion(context.text, context.offset, context.symbol, example);
      context.editor.setRangeText(insertion.text, insertion.start, insertion.end, "end");
      symbolInfoDialog.close();
      editorChanged(context.editor);
      setStatus("Example inserted without running it");
    });
    symbolDefinitionButton.addEventListener("click", () => {
      if (symbolInfoContext?.definition)
        navigateToDefinition(symbolInfoContext.definition);
    });
    symbolExpand.addEventListener("click", async () => {
      const context = symbolInfoContext;
      if (!context?.expansionForm) return;
      if (busy || pause) {
        setStatus("Finish the current evaluation before expanding a form", "error");
        return;
      }
      if (context.buffer !== currentBuffer || context.editor.value !== context.text) {
        setStatus("The editor changed; request symbol information again", "error");
        return;
      }
      symbolExpand.disabled = true;
      try {
        const outcome = await runSubmission(`:expand ${context.expansionForm}`);
        if (symbolInfoContext !== context) return;
        symbolExpansion.hidden = false;
        symbolExpansionCode.textContent = outcome?.error || outcome?.output?.trim() || "Expansion returned no output.";
      } finally {
        symbolExpand.disabled = false;
      }
    });
    document.getElementById("symbol-info-close").addEventListener("click", () => symbolInfoDialog.close());
    symbolInfoDialog.addEventListener("close", () => { symbolInfoContext = null; });

    function recordEditor(editor) {
      editorHistories.get(editor).record(editor.value, editor.selectionStart, editor.selectionEnd);
      captureBuffer();
      updateBufferLabel(currentBuffer);
      saveDrafts();
      scheduleLanguageDocumentSync(editor, currentBuffer);
    }
    function restoreEditor(editor, direction) {
      const snapshot = editorHistories.get(editor)[direction]();
      if (!snapshot) { setStatus(`Nothing to ${direction}`); return; }
      editor.value = snapshot.text;
      editor.setSelectionRange(snapshot.start, snapshot.end);
      captureBuffer();
      updateBufferLabel(currentBuffer);
      saveDrafts();
      scheduleLanguageDocumentSync(editor, currentBuffer);
      if (editor === code) {
        editorErrorRange = null;
        errorLocationStatus.textContent = "";
        updateEditor();
      } else { secondaryError = null; updateEditor(); }
      editor.focus();
    }
    for (const editor of [code, secondaryCode]) {
      editor.addEventListener("focus", () => { activeEditor = editor; });
      editor.addEventListener("input", () => recordEditor(editor));
      editor.addEventListener("keydown", event => {
        if (event.key === "F1") {
          event.preventDefault();
          inspectSymbol(editor);
        } else if (event.key === "F12") {
          event.preventDefault();
          goToDefinition(editor);
        } else if ((event.ctrlKey || event.metaKey) && !event.altKey && (event.key.toLowerCase() === "z" || event.key.toLowerCase() === "y")) {
          event.preventDefault();
          restoreEditor(editor, event.key.toLowerCase() === "y" || event.shiftKey ? "redo" : "undo");
        } else if ((event.ctrlKey || event.metaKey) && event.key === "/") {
          event.preventDefault();
          commentSelection(editor);
        }
      });
    }

    function editorChanged(editor) {
      recordEditor(editor);
      if (editor === code) clearErrorLocation();
      else { secondaryError = null; updateEditor(); }
      editor.focus();
    }

    function commentSelection(editor) {
      const { start, end, replacement } = toggleComments(editor.value, editor.selectionStart, editor.selectionEnd);
      editor.setRangeText(replacement, start, end, "select");
      editorChanged(editor);
    }

    toggleSplit.addEventListener("click", () => {
      splitEditor.hidden = !splitEditor.hidden;
      toggleSplit.setAttribute("aria-expanded", String(!splitEditor.hidden));
      toggleSplit.textContent = splitEditor.hidden ? "Split editor" : "Hide second editor";
      if (splitEditor.hidden && activeEditor === secondaryCode) {
        activeEditor = code;
        code.focus();
      }
    });
    runSecondary.addEventListener("click", () => {
      const selected = secondaryCode.value.slice(secondaryCode.selectionStart, secondaryCode.selectionEnd);
      submitExpression(selected || secondaryCode.value, selected ? secondaryCode.selectionStart : 0, secondaryCode);
    });
    secondaryCode.addEventListener("keydown", event => {
      if (event.key === "Enter" && !event.ctrlKey && !event.metaKey && !event.altKey && !event.isComposing) {
        event.preventDefault();
        insertIndentedNewline(secondaryCode);
      }
    });
    snippet.addEventListener("change", () => {
      if (!snippet.value) return;
      activeEditor.setRangeText(snippet.value, activeEditor.selectionStart, activeEditor.selectionEnd, "end");
      snippet.value = "";
      editorChanged(activeEditor);
    });
    document.getElementById("toggle-comment").addEventListener("click", () => commentSelection(activeEditor));
    document.getElementById("undo-code").addEventListener("click", () => restoreEditor(activeEditor, "undo"));
    document.getElementById("redo-code").addEventListener("click", () => restoreEditor(activeEditor, "redo"));
    document.getElementById("format-code").addEventListener("click", () => {
      try {
        activeEditor.setRangeText(formatIndentation(activeEditor.value), 0, activeEditor.value.length, "end");
        editorChanged(activeEditor);
      } catch (error) {
        setStatus(`Cannot indent code: ${error.message}`, "error");
      }
    });
    document.getElementById("format-structure").addEventListener("click", () => {
      try {
        const formatted = formatScheme(activeEditor.value);
        activeEditor.setRangeText(formatted, 0, activeEditor.value.length, "end");
        editorChanged(activeEditor);
        setStatus("Code formatted");
      } catch (error) {
        setStatus(`Cannot format code: ${error.message}`, "error");
      }
    });
    const renameDialog = document.getElementById("rename-dialog");
    document.getElementById("rename-code").addEventListener("click", () => {
      document.getElementById("rename-from").value = activeEditor.value.slice(activeEditor.selectionStart, activeEditor.selectionEnd);
      document.getElementById("rename-status").textContent = "";
      renameDialog.showModal();
    });
    document.getElementById("rename-cancel").addEventListener("click", () => renameDialog.close());
    document.getElementById("rename-apply").addEventListener("click", () => {
      try {
        const from = document.getElementById("rename-from").value;
        const to = document.getElementById("rename-to").value;
        const results = [code, secondaryCode].map(editor => renameIdentifiers(editor.value, from, to));
        if (!results.some(result => result.count)) {
          document.getElementById("rename-status").textContent = "No matching identifiers.";
          return;
        }
        for (const [index, editor] of [code, secondaryCode].entries()) {
          if (!results[index].count) continue;
          editor.setRangeText(results[index].text, 0, editor.value.length, "end");
          recordEditor(editor);
        }
        clearErrorLocation();
        renameDialog.close();
        activeEditor.focus();
        setStatus(`Renamed ${results.reduce((total, result) => total + result.count, 0)} tokens in editor buffers`);
      } catch (error) {
        document.getElementById("rename-status").textContent = error.message;
      }
    });
    const modalEditorDialog = document.getElementById("modal-editor");
    const modalEditorOpen = document.getElementById("modal-editor-open");
    const keymap = document.getElementById("keymap");
    let modalEditor;
    let modalTarget;
    let modalOriginal;
    modalEditorOpen.addEventListener("click", async () => {
      modalEditorOpen.disabled = true;
      try {
        if (!modalEditor) {
          await import("./vendor/editor.js");
          modalEditor = window.CodeMirror.fromTextArea(document.getElementById("modal-editor-text"), {
            mode: "scheme",
            lineNumbers: true,
            lineWrapping: true,
            keyMap: keymap.value,
          });
        }
        modalTarget = activeEditor;
        modalOriginal = modalTarget.value;
        modalEditor.setValue(modalOriginal);
        modalEditor.clearHistory();
        modalEditor.setOption("keyMap", keymap.value);
        modalEditorDialog.showModal();
        modalEditor.refresh();
        modalEditor.focus();
      } catch (error) {
        setStatus(`Cannot open advanced editor: ${error.message}`, "error");
      } finally {
        modalEditorOpen.disabled = false;
      }
    });
    keymap.addEventListener("change", () => {
      if (modalEditor) { modalEditor.setOption("keyMap", keymap.value); modalEditor.focus(); }
    });
    document.getElementById("modal-editor-undo").addEventListener("click", () => modalEditor.undo());
    document.getElementById("modal-editor-redo").addEventListener("click", () => modalEditor.redo());
    document.getElementById("modal-editor-apply").addEventListener("click", () => {
      modalTarget.setRangeText(modalEditor.getValue(), 0, modalTarget.value.length, "end");
      editorChanged(modalTarget);
      modalEditorDialog.close();
      modalTarget.focus();
    });
    async function discardModalChanges() {
      return modalEditor.getValue() === modalOriginal || await showConfirm("Discard changes in the advanced editor?", {
        title: "Discard changes",
        confirmLabel: "Discard",
        destructive: true,
      });
    }
    document.getElementById("modal-editor-cancel").addEventListener("click", async () => {
      if (await discardModalChanges()) modalEditorDialog.close();
    });
    modalEditorDialog.addEventListener("cancel", async event => {
      event.preventDefault();
      if (await discardModalChanges()) modalEditorDialog.close();
    });
    toggleFind.addEventListener("click", () => {
      findTools.hidden = !findTools.hidden;
      toggleFind.setAttribute("aria-expanded", String(!findTools.hidden));
      if (!findTools.hidden) findText.focus();
    });
    function findNext() {
      const query = findText.value;
      if (!query) { findStatus.textContent = "Enter text to find."; return false; }
      let index = activeEditor.value.indexOf(query, activeEditor.selectionEnd);
      if (index < 0) index = activeEditor.value.indexOf(query);
      if (index < 0) { findStatus.textContent = "No matches."; return false; }
      activeEditor.focus();
      activeEditor.setSelectionRange(index, index + query.length);
      if (activeEditor === code) updateEditor();
      findStatus.textContent = "Match selected.";
      return true;
    }
    document.getElementById("find-next").addEventListener("click", findNext);
    document.getElementById("replace-next").addEventListener("click", () => {
      if (!findText.value) { findStatus.textContent = "Enter text to find."; return; }
      if (activeEditor.value.slice(activeEditor.selectionStart, activeEditor.selectionEnd) !== findText.value) {
        findNext();
        return;
      }
      activeEditor.setRangeText(replaceText.value, activeEditor.selectionStart, activeEditor.selectionEnd, "end");
      editorChanged(activeEditor);
      findStatus.textContent = "Replaced one match.";
    });
    document.getElementById("replace-all").addEventListener("click", () => {
      const query = findText.value;
      if (!query) { findStatus.textContent = "Enter text to find."; return; }
      const parts = activeEditor.value.split(query);
      if (parts.length === 1) { findStatus.textContent = "No matches."; return; }
      activeEditor.setRangeText(parts.join(replaceText.value), 0, activeEditor.value.length, "end");
      editorChanged(activeEditor);
      findStatus.textContent = `Replaced ${parts.length - 1} matches.`;
    });
    let completionContext = null;
    let completionRequest = 0;
    function hideSuggestions() {
      completion.hidden = true;
      completionDoc.hidden = true;
      completionDetail.hidden = true;
      if (completionContext) completionContext.editor.removeAttribute("aria-activedescendant");
      completionContext = null;
    }
    function positionSuggestions(editor, caret) {
      const bounds = editor.getBoundingClientRect();
      const style = getComputedStyle(editor);
      const mirror = document.createElement("div");
      const copied = ["fontFamily", "fontSize", "fontWeight", "fontStyle", "lineHeight", "letterSpacing",
        "textIndent", "tabSize", "paddingTop", "paddingRight", "paddingBottom", "paddingLeft",
        "borderTopWidth", "borderRightWidth", "borderBottomWidth", "borderLeftWidth"];
      for (const property of copied) mirror.style[property] = style[property];
      Object.assign(mirror.style, {
        position: "fixed", visibility: "hidden", boxSizing: "border-box", borderStyle: "solid",
        whiteSpace: "pre-wrap", overflowWrap: "break-word", top: `${bounds.top}px`,
        left: `${bounds.left}px`, width: `${editor.clientWidth + parseFloat(style.borderLeftWidth) + parseFloat(style.borderRightWidth)}px`,
      });
      mirror.append(document.createTextNode(editor.value.slice(0, caret)));
      const marker = document.createElement("span");
      marker.textContent = "\u200b";
      mirror.append(marker);
      document.body.append(mirror);
      const markerBounds = marker.getBoundingClientRect();
      const x = markerBounds.left - editor.scrollLeft;
      const y = markerBounds.bottom - editor.scrollTop;
      mirror.remove();
      const menuHeight = completion.offsetHeight + completionDoc.offsetHeight + completionDetail.offsetHeight;
      const left = Math.max(4, Math.min(x, innerWidth - Math.max(completion.offsetWidth, completionDoc.offsetWidth, completionDetail.offsetWidth) - 4));
      completion.style.left = `${left}px`;
      const top = y + menuHeight <= innerHeight ? y : markerBounds.top - editor.scrollTop - menuHeight;
      const boundedTop = Math.max(4, Math.min(top, innerHeight - menuHeight - 4));
      completion.style.top = `${boundedTop}px`;
      completionDoc.style.left = `${left}px`;
      completionDoc.style.top = `${boundedTop + completion.offsetHeight}px`;
      completionDetail.style.left = `${left}px`;
      completionDetail.style.top = `${boundedTop + completion.offsetHeight + completionDoc.offsetHeight}px`;
    }
    function selectSuggestion() {
      if (!completion.value || !completionContext) return;
      const { editor, start, end, prefix } = completionContext;
      if (editor.value.slice(start, end) !== prefix || editor.selectionStart !== end || editor.selectionEnd !== end) {
        hideSuggestions();
        setStatus("Text changed; request suggestions again", "error");
        return;
      }
      const value = completion.value;
      completionUsage.set(value, (completionUsage.get(value) ?? 0) + 1);
      hideSuggestions();
      editor.setRangeText(value, start, end, "end");
      editorChanged(editor);
    }
    async function updateSuggestions(editor) {
      const request = ++completionRequest;
      const buffer = currentBuffer;
      const text = editor.value;
      const caret = editor.selectionStart;
      const prefix = /[^\s()[\]";'`,]*$/.exec(text.slice(0, caret))[0];
      
      if (editor.selectionEnd !== caret || !prefix) {
        hideSuggestions();
        return 0;
      }
      
      let allMatches = [];
      if (!busy && !pause) {
        try {
          await ensureLanguageSession();
          if (request !== completionRequest || currentBuffer !== buffer || editor.value !== text
            || editor.selectionStart !== caret || editor.selectionEnd !== caret) return 0;
          const uri = languageDocumentUri(buffer, editor);
          const version = languageVersion(uri, text);
          const position = languagePositionAt(text, caret);
          const response = await post("/api/complete", {
            sessionId, prefix, uri, text, version,
            line: position.line, character: position.character,
          });
          if (Array.isArray(response.diagnostics))
            applyLanguageDiagnostics(uri, version, text, response.diagnostics);
          if (response.items && Array.isArray(response.items)) {
            allMatches = response.items.map(item => ({
              label: item.label,
              kind: item.kind,
              detail: item.detail,
              documentation: item.documentation,
              text: item.label
            }));
          }
        } catch (error) {
          if (request === completionRequest)
            setStatus(`Server suggestions unavailable: ${error.message}`, "error");
        }
      }

      if (request !== completionRequest || currentBuffer !== buffer || editor.value !== text
        || editor.selectionStart !== caret || editor.selectionEnd !== caret) return 0;
      const seen = new Set(allMatches.map(item => item.label));
      for (const label of completionMatches(text, caret, [...symbolNames], completionUsage)) {
        if (!seen.has(label)) allMatches.push({ label, kind: "Variable", text: label });
      }

      const matches = allMatches.slice(0, 30);
      hideSuggestions();
      completion.replaceChildren();
      if (!matches.length) return 0;
      
      for (const [index, match] of matches.entries()) {
        const option = new Option(match.text, match.text);
        option.id = `completion-option-${index}`;
        // Store metadata for display
        option.dataset.kind = match.kind;
        option.dataset.detail = match.detail || "";
        option.dataset.documentation = match.documentation || "";
        completion.add(option);
      }
      
      completion.selectedIndex = 0;
      completionContext = { editor, start: caret - prefix.length, end: caret, prefix };
      completion.hidden = false;
      completionDoc.hidden = false;
      completionDetail.hidden = false;
      editor.setAttribute("aria-activedescendant", completion.options[0].id);
      
      updateCompletionDisplay();
      positionSuggestions(editor, caret);
      return matches.length;
    }
    
    function updateCompletionDisplay() {
      if (completion.selectedIndex >= 0 && completion.selectedIndex < completion.options.length) {
        const option = completion.options[completion.selectedIndex];
        const kind = option.dataset.kind;
        const detail = option.dataset.detail;
        const example = symbolExample(option.value);
        completionDetail.textContent = [detail || `${option.value} (${kind})`, option.dataset.documentation,
          example ? `Example: ${example}` : ""].filter(Boolean).join("\n\n");
      }
    }
    
    for (const editor of [code, secondaryCode]) {
      editor.addEventListener("input", () => updateSuggestions(editor));
      editor.addEventListener("scroll", () => {
        if (completionContext?.editor === editor) positionSuggestions(editor, completionContext.end);
      });
      editor.addEventListener("keydown", event => {
        if (completion.hidden || completionContext?.editor !== editor || event.isComposing) return;
        if (event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey && event.key.toLowerCase() === "d") {
          event.preventDefault();
          completionDoc.click();
          return;
        }
        if (event.ctrlKey || event.metaKey || event.altKey || event.shiftKey) return;
        if (event.key === "Escape") {
          event.preventDefault();
          hideSuggestions();
        } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
          event.preventDefault();
          const direction = event.key === "ArrowDown" ? 1 : -1;
          completion.selectedIndex = (completion.selectedIndex + direction + completion.options.length) % completion.options.length;
          editor.setAttribute("aria-activedescendant", completion.options[completion.selectedIndex].id);
          updateCompletionDisplay();
          positionSuggestions(editor, completionContext.end);
        } else if (event.key === "Enter" || event.key === "Tab") {
          event.preventDefault();
          selectSuggestion();
        }
      });
      editor.addEventListener("blur", () => {
        setTimeout(() => {
          if (document.activeElement !== completion && document.activeElement !== completionDoc && document.activeElement !== editor) hideSuggestions();
        }, 0);
      });
    }
    document.getElementById("complete").addEventListener("click", async () => {
      if (sessionId && !busy && !pause) {
        const id = sessionId;
        try {
          const data = await post("/api/symbols", { sessionId: id });
          if (id === sessionId) {
            symbolNames = new Set([...completions, ...data.symbols]);
            if (data.symbols.length === 4096) setStatus("Session symbol list is limited to 4096 entries");
          }
        } catch (error) {
          setStatus(`Could not load session symbols: ${error.message}`, "error");
          return;
        }
      }
      const matches = await updateSuggestions(activeEditor);
      if (matches) activeEditor.focus();
      else setStatus("No suggestions for the current prefix");
    });
    completion.addEventListener("change", selectSuggestion);
    completion.addEventListener("click", selectSuggestion);
    completionDoc.addEventListener("click", () => {
      if (!completion.value || !completionContext) return;
      if (busy || pause) { setStatus("Finish the current evaluation before looking up documentation", "error"); return; }
      const option = completion.options[completion.selectedIndex];
      const { editor, end } = completionContext;
      const context = {
        buffer: currentBuffer, editor, text: editor.value, offset: end,
        symbol: option.value, definition: null,
        isMacro: option.dataset.kind === "Keyword"
          && (option.dataset.detail === "Scheme macro" || /^\((?:macro|define-syntax)\b/.test(option.dataset.detail)),
        hover: { contents: { value: [option.dataset.detail, option.dataset.documentation].filter(Boolean).join("\n\n") } },
      };
      hideSuggestions();
      showSymbolInfo(context);
    });
    completion.addEventListener("keydown", event => {
      if (event.key === "Escape") {
        event.preventDefault();
        const editor = completionContext?.editor;
        hideSuggestions();
        editor?.focus();
      } else if (event.key === "Enter") {
        event.preventDefault();
        selectSuggestion();
      }
    });
    document.addEventListener("scroll", () => {
      if (completionContext) positionSuggestions(completionContext.editor, completionContext.end);
    }, true);
    window.addEventListener("resize", () => {
      if (completionContext) positionSuggestions(completionContext.editor, completionContext.end);
    });

    const tutorialSteps = [
      { description: "1 of 3: Evaluate an arithmetic expression to get 6.", hint: "A procedure call has the operator first: (+ 1 2 3).", code: "(+ 1 2 3)", result: "6" },
      { description: "2 of 3: Define a function called square.", hint: "A definition remains available for the next step.", code: "(define (square x) (* x x))", result: "square" },
      { description: "3 of 3: Apply square to a list to get (1 4 9).", hint: "Use map with the square function and a quoted list.", code: "(map square '(1 2 3))", result: "(1 4 9)" },
    ];
    let tutorialIndex = 0;
    const tutorialStatus = document.getElementById("tutorial-status");
    function updateTutorial() {
      const step = tutorialSteps[tutorialIndex];
      document.getElementById("tutorial-step").textContent = step ? step.description : "Tutorial complete!";
      document.getElementById("tutorial-hint").textContent = step ? step.hint : "Restart to try the steps again.";
      document.getElementById("tutorial-load").disabled = !step;
      document.getElementById("tutorial-check").disabled = !step;
    }
    document.getElementById("tutorial-load").addEventListener("click", async () => {
      const step = tutorialSteps[tutorialIndex];
      if (!step || busy) return;
      if (code.value.trim() && code.value !== step.code
        && !await showConfirm("Replace the expression in the primary editor?", {
          title: "Load tutorial step",
          confirmLabel: "Replace",
        })) return;
      code.value = step.code;
      clearErrorLocation();
      code.focus();
      tutorialStatus.textContent = "Edit the expression if you like, then run and check it.";
    });
    document.getElementById("tutorial-check").addEventListener("click", async () => {
      const step = tutorialSteps[tutorialIndex];
      if (!step || busy || pause) {
        tutorialStatus.textContent = "Finish the current evaluation before continuing.";
        return;
      }
      const expression = code.value.trim();
      if (!expression || expression.startsWith(":")) {
        tutorialStatus.textContent = "Enter a Scheme expression in the primary editor.";
        return;
      }
      const result = await runSubmission(expression, null, code.value.indexOf(expression));
      if (!result || result.error || result.pause) {
        tutorialStatus.textContent = "The step did not finish successfully. See the console.";
      } else if (result.result !== step.result) {
        tutorialStatus.textContent = `Expected ${step.result}; try again or open the hint.`;
      } else {
        tutorialIndex++;
        tutorialStatus.textContent = "Correct!";
        updateTutorial();
      }
    });
    document.getElementById("tutorial-restart").addEventListener("click", () => {
      tutorialIndex = 0;
      tutorialStatus.textContent = "Tutorial restarted; the interpreter session was not reset.";
      updateTutorial();
    });
    updateTutorial();

    fileInput.addEventListener("change", async () => {
      const file = fileInput.files[0];
      if (!file) return;
      const action = fileAction;
      try {
        const contents = await file.text();
        if (busy || pause) throw new Error("The session is busy or paused.");
        if (action === "edit") {
          if (code.value && code.value !== contents
            && !await showConfirm("Replace the expression in the editor?", {
              title: "Open file",
              confirmLabel: "Replace",
            })) return;
          code.value = contents;
          currentBuffer.savedPrimary = contents;
          historyIndex = history.length;
          draft = contents;
          updateHistoryControls();
          clearErrorLocation();
          code.focus();
          setStatus(`Opened ${file.name} in editor`);
        } else {
          if (!contents.trim()) throw new Error("The selected file is empty.");
          await runSubmission(`:load ${file.name}`, contents);
        }
      } catch (error) {
        append("error", "Error", `Could not ${action === "edit" ? "open" : "load"} file: ${error.message}`);
      }
    });

    reset.addEventListener("click", async () => {
      if (busy || !await showConfirm("Reset the session? All definitions will be lost. Console output will remain.", {
        title: "Reset session",
        confirmLabel: "Reset session",
        destructive: true,
      })) return;
      setBusy(true, "Resetting…");
      try {
        const data = await post("/api/reset", { sessionId });
        clearPause();
        saveSession(data.sessionId);
        append("output", "Session", "Session reset. Definitions have been cleared.");
        showSessionNotice("Session reset; previous definitions were cleared. Console output remains.");
        showToast("Session reset");
      } catch (error) {
        append("error", "Error", `Reset failed: ${error.message}`);
        setBusy(false);
        setStatus("Reset failed", "error");
        return;
      }
      setBusy(false);
      syncLanguageWorkspace().catch(error => {
        setStatus(`Language diagnostics unavailable: ${error.message}`, "error");
      });
      code.focus();
    });

    clear.addEventListener("click", () => {
      if (busy) return;
      log.replaceChildren();
      refreshRunHistory();
      renderConsoleLimit();
      syncConsoleControls();
      showSessionNotice("Output cleared; session definitions are unchanged.");
    });

    copy.addEventListener("click", async () => {
      if (busy) return;
      try {
        await navigator.clipboard.writeText(consoleText(log));
        setStatus("Output copied");
      } catch (error) {
        setStatus(`Copy failed: ${error.message}`, "error");
      }
    });
    consoleSearch.addEventListener("input", updateConsoleFilter);
    runHistory.addEventListener("change", () => {
      if (!runHistory.value) return;
      const run = Array.from(log.querySelectorAll(":scope > .console-run"))
        .find(item => item.dataset.runNumber === runHistory.value);
      if (!run) return;
      consoleSearch.value = "";
      if (consolePinned.getAttribute("aria-pressed") === "true")
        consolePinned.setAttribute("aria-pressed", "false");
      updateConsoleFilter();
      run.open = true;
      run.scrollIntoView({ block: "nearest" });
      runHistory.value = "";
    });
    consolePinned.addEventListener("click", () => {
      consolePinned.setAttribute("aria-pressed", String(consolePinned.getAttribute("aria-pressed") !== "true"));
      updateConsoleFilter();
    });

    previous.addEventListener("click", () => moveHistory(-1));
    next.addEventListener("click", () => moveHistory(1));
    quickExamples.querySelectorAll("[data-example-target]").forEach(button => {
      button.addEventListener("click", () => document.getElementById(button.dataset.exampleTarget).click());
    });
    document.querySelectorAll(".example").forEach((example) => {
      example.addEventListener("click", async () => {
        if (code.value.trim() && code.value !== example.dataset.code
          && !await showConfirm("Replace the expression in the editor?", {
            title: "Load example",
            confirmLabel: "Replace",
          })) return;
        selectedExample?.classList.remove("selected");
        selectedExample = example;
        selectedExample.classList.add("selected");
        code.value = example.dataset.code;
        historyIndex = history.length;
        draft = code.value;
        exampleSelection.textContent = `Selected: ${example.querySelector("strong").textContent}. Expected output: ${example.dataset.output}`;
        updateExampleControls();
        clearErrorLocation();
        updateHistoryControls();
        updateEditor();
        code.focus();
      });
    });

    runExample.addEventListener("click", () => {
      if (!selectedExample || busy) return;
      const sample = selectedExample.dataset.code;
      submitExpression(sample, code.value === sample ? 0 : null);
    });

    copyExample.addEventListener("click", async () => {
      if (!selectedExample || busy) return;
      try {
        await navigator.clipboard.writeText(selectedExample.dataset.code);
        setStatus("Sample code copied");
      } catch (error) {
        setStatus(`Copy failed: ${error.message}`, "error");
      }
    });

    function insertIndentedNewline(editor = code) {
      const indent = autoIndent.checked ? newlineIndent(editor.value, editor.selectionStart) : "";
      editor.setRangeText(`\n${indent}`, editor.selectionStart, editor.selectionEnd, "end");
      editorChanged(editor);
    }

    code.addEventListener("keydown", (event) => {
      if (event.defaultPrevented) return;
      if (event.altKey && (event.key === "ArrowUp" || event.key === "ArrowDown")) {
        event.preventDefault();
        moveHistory(event.key === "ArrowUp" ? -1 : 1);
      } else if (!event.ctrlKey && !event.metaKey && !event.altKey && !event.isComposing
        && (event.key === "(" || event.key === "[" || event.key === "{" || event.key === '"')) {
        const start = code.selectionStart;
        const end = code.selectionEnd;
        const inCommentOrString = editorAnalysis.tokens.some(token =>
          (token.type === "comment" || token.type === "string") && start >= token.start && start < token.end);
        if (!inCommentOrString) {
          event.preventDefault();
          const closer = event.key === "(" ? ")" : event.key === "[" ? "]" : event.key === "{" ? "}" : '"';
          const selection = code.value.slice(start, end);
          code.setRangeText(`${event.key}${selection}${closer}`, start, end, "end");
          code.setSelectionRange(start + 1, start + 1 + selection.length);
          clearErrorLocation();
        }
      } else if (!event.ctrlKey && !event.metaKey && !event.altKey && !event.isComposing
        && (event.key === ")" || event.key === "]" || event.key === "}" || event.key === '"')
        && code.selectionStart === code.selectionEnd && code.value[code.selectionStart] === event.key) {
        event.preventDefault();
        code.setSelectionRange(code.selectionStart + 1, code.selectionStart + 1);
      } else if (event.key === "Backspace" && !event.ctrlKey && !event.metaKey && !event.altKey
        && code.selectionStart === code.selectionEnd) {
        const caret = code.selectionStart;
        const pairs = { "(": ")", "[": "]", "{": "}", '"': '"' };
        if (pairs[code.value[caret - 1]] === code.value[caret]) {
          event.preventDefault();
          code.setRangeText("", caret - 1, caret + 1, "start");
          clearErrorLocation();
        }
      } else if (event.key === "Enter" && !event.isComposing) {
        if (event.ctrlKey || event.metaKey || event.altKey) return;
        event.preventDefault();
        if (event.shiftKey) {
          insertIndentedNewline();
        } else {
          const caret = code.selectionStart;
          const insideIncompleteExpression = editorAnalysis.tokens.some(token => {
            const character = code.value[token.start];
            const match = editorAnalysis.brackets.get(token.start);
            return token.start < caret && "([{".includes(character) && (match === null || match >= caret);
          });
          if (insideIncompleteExpression) insertIndentedNewline();
          else form.requestSubmit();
        }
      }
    });

    code.addEventListener("input", () => {
      editorErrorRange = null;
      errorLocationStatus.textContent = "";
      updateEditor();
    });
    secondaryCode.addEventListener("input", () => {
      secondaryError = null;
      updateEditor();
    });
    code.addEventListener("scroll", syncEditorScroll);
    secondaryCode.addEventListener("scroll", () => {
      secondaryHighlight.scrollTop = secondaryCode.scrollTop;
      secondaryHighlight.scrollLeft = secondaryCode.scrollLeft;
    });
    document.addEventListener("selectionchange", () => {
      if (document.activeElement === code) updateEditor();
      if (completionContext && (completionContext.editor.selectionStart !== completionContext.end
        || completionContext.editor.selectionEnd !== completionContext.end)) hideSuggestions();
    });
    new ResizeObserver(resizeHighlight).observe(code);
    const commandDialog = document.getElementById("command-dialog");
    const commandSearch = document.getElementById("command-search");
    const commandResults = document.getElementById("command-results");
    const commandStatus = document.getElementById("command-status");
    const shortcutsDialog = document.getElementById("shortcuts-dialog");
    const shortcutSettings = document.getElementById("shortcut-settings");
    const shortcutStatus = document.getElementById("shortcut-status");
    const commands = [
      { id: "palette", label: "Open command palette", category: "Workspace", defaultKey: "mod+shift+p", run: openCommands },
      { id: "library", label: "Open library browser", category: "Learning", defaultKey: "", run: openLibrary },
      { id: "examples", label: "Show examples and tutorial", category: "Learning", defaultKey: "", run: () => {
        if (toggleSidebar.getAttribute("aria-expanded") !== "true") toggleSidebar.click();
      } },
      { id: "docs", label: "Open help and docs", category: "Learning", defaultKey: "", run: () => document.getElementById("open-docs").click() },
      { id: "run", label: "Run selection or expression", category: "Evaluation", defaultKey: "mod+enter", editorOnly: true, run: () => {
        const editor = activeEditor;
        const selected = editor.value.slice(editor.selectionStart, editor.selectionEnd);
        submitExpression(selected || editor.value, selected ? editor.selectionStart : 0, editor);
      } },
      { id: "format", label: "Format code", category: "Editing", defaultKey: "", run: () => document.getElementById("format-structure").click() },
      { id: "history", label: "Search expression history", category: "Editing", defaultKey: "", run: () => document.getElementById("history-search-open").click() },
      { id: "clear", label: "Clear console output", category: "Evaluation", defaultKey: "", run: () => clear.click() },
      { id: "reset-session", label: "Reset interpreter session", category: "Evaluation", defaultKey: "", run: () => reset.click() },
      { id: "new-tab", label: "New editor tab", category: "Workspace", defaultKey: "", run: () => newBuffer.click() },
      { id: "close-tab", label: "Close editor tab", category: "Workspace", defaultKey: "", run: () => closeBuffer.click() },
      { id: "next-problem", label: "Next problem", category: "Editing", defaultKey: "mod+g", editorOnly: true, run: nextProblem },
      { id: "theme", label: "Toggle light / dark theme", category: "Appearance", defaultKey: "", run: () => {
        theme.value = theme.value === "light" ? "dark" : "light";
        theme.dispatchEvent(new Event("change"));
      } },
      { id: "beginner-mode", label: "Toggle beginner workspace", category: "Appearance", defaultKey: "", run: () => {
        beginnerMode.checked = !beginnerMode.checked;
        beginnerMode.dispatchEvent(new Event("change"));
      } },
    ];
    function readPaletteIds(key) {
      try {
        const value = JSON.parse(localStorage.getItem(key) ?? "[]");
        if (!Array.isArray(value) || value.some(id => typeof id !== "string" || !commands.some(command => command.id === id)))
          throw new Error("Invalid saved command palette preferences");
        return value;
      } catch (error) {
        setStatus(`Could not restore command palette preferences: ${error.message}`, "error");
        return [];
      }
    }
    let favoriteCommands = new Set(readPaletteIds("lisp-command-favorites"));
    let recentCommands = readPaletteIds("lisp-command-recents").slice(0, 5);
    function savePaletteIds(key, ids) {
      try {
        localStorage.setItem(key, JSON.stringify(ids));
        return true;
      } catch (error) {
        setStatus(`Could not save command palette preferences: ${error.message}`, "error");
        return false;
      }
    }
    const defaultShortcuts = Object.fromEntries(commands.map(command => [command.id, command.defaultKey]));
    let shortcuts = { ...defaultShortcuts };
    try {
      const saved = localStorage.getItem("lisp-shortcuts");
      if (saved !== null) {
        const parsed = JSON.parse(saved);
        const values = commands.map(command => {
          const value = parsed?.[command.id];
          if (value === undefined) return command.defaultKey;
          if (typeof value !== "string") return value;
          if (validShortcut(value)) return value;
          return /^(?:enter|shift\+[pfhlkju])$/.test(value) ? `mod+${value}` : value;
        });
        if (values.some(value => !validShortcut(value))
          || values.some((value, index) => values.slice(index + 1).some(other => shortcutsConflict(value, other))))
          throw new Error("Invalid shortcut settings");
        shortcuts = Object.fromEntries(commands.map((command, index) => [command.id, values[index]]));
      }
    } catch (error) {
      setStatus(`Could not restore shortcuts: ${error.message}`, "error");
    }
    function renderShortcuts() {
      shortcutSettings.replaceChildren();
      for (const command of commands) {
        const row = document.createElement("div");
        row.className = "shortcut-row";
        const label = document.createElement("span");
        label.textContent = command.label;
        const controls = document.createElement("div");
        const record = document.createElement("button");
        record.type = "button";
        record.className = "button";
        record.textContent = `Record: ${formatShortcut(shortcuts[command.id])}`;
        record.setAttribute("aria-label", `Record shortcut for ${command.label}: ${formatShortcut(shortcuts[command.id])}`);
        const clearShortcut = document.createElement("button");
        clearShortcut.type = "button";
        clearShortcut.className = "button";
        clearShortcut.textContent = "Clear";
        clearShortcut.setAttribute("aria-label", `Clear shortcut for ${command.label}`);
        let recording = false;
        const save = value => {
          if (value && Object.entries(shortcuts).some(([id, key]) => id !== command.id && shortcutsConflict(key, value))) {
            shortcutStatus.textContent = "That shortcut is already assigned.";
            return false;
          }
          const updated = { ...shortcuts, [command.id]: value };
          try {
            localStorage.setItem("lisp-shortcuts", JSON.stringify(updated));
            shortcuts = updated;
            shortcutStatus.textContent = "Shortcut saved.";
            renderShortcuts();
            return true;
          } catch (error) {
            shortcutStatus.textContent = `Could not save shortcuts: ${error.message}`;
            return false;
          }
        };
        record.addEventListener("click", () => {
          recording = true;
          record.textContent = "Press a shortcut (Escape to cancel)";
          shortcutStatus.textContent = "Recording shortcut.";
        });
        record.addEventListener("blur", () => {
          if (!recording) return;
          recording = false;
          record.textContent = `Record: ${formatShortcut(shortcuts[command.id])}`;
        });
        record.addEventListener("keydown", event => {
          if (!recording) return;
          event.preventDefault();
          event.stopPropagation();
          if (event.key === "Escape") {
            recording = false;
            record.textContent = `Record: ${formatShortcut(shortcuts[command.id])}`;
            shortcutStatus.textContent = "Recording cancelled.";
            return;
          }
          const value = shortcutFromEvent(event);
          if (!value) {
            if (!["Control", "Meta", "Alt", "Shift"].includes(event.key))
              shortcutStatus.textContent = "Use a modified key or function key.";
            return;
          }
          const key = event.key.toLowerCase();
          if (((event.ctrlKey || event.metaKey) && (key === "/" || (!event.altKey && ["z", "y"].includes(key))))
            || (event.altKey && ["arrowup", "arrowdown", "d"].includes(key))
            || (key === "enter" && event.shiftKey && !event.ctrlKey && !event.metaKey && !event.altKey)) {
            shortcutStatus.textContent = "That shortcut is used by the editor.";
            return;
          }
          if (save(value)) shortcutSettings.querySelectorAll(".shortcut-row")[commands.indexOf(command)]
            ?.querySelector("button")?.focus();
        });
        clearShortcut.addEventListener("click", () => save(""));
        controls.append(record, clearShortcut);
        row.append(label, controls);
        shortcutSettings.append(row);
      }
    }
    function renderCommands() {
      const query = commandSearch.value.trim().toLowerCase();
      commandResults.replaceChildren();
      const matches = commands.filter(item => {
        const searchable = `${item.label} ${item.category}`.toLowerCase();
        let index = 0;
        for (const character of searchable) if (character === query[index]) index++;
        return index === query.length;
      });
      const included = new Set();
      const addGroup = (label, items) => {
        const available = items.filter(item => !included.has(item.id));
        if (!available.length) return;
        const heading = document.createElement("h3");
        heading.textContent = label;
        commandResults.append(heading);
        const group = document.createElement("div");
        group.className = "command-group";
        for (const command of available) {
          included.add(command.id);
          const row = document.createElement("div");
          row.className = "command-row";
          const button = document.createElement("button");
          button.type = "button";
          button.className = "button command-run";
          const binding = formatShortcut(shortcuts[command.id]);
          button.textContent = `${command.label}${shortcuts[command.id] ? ` — ${binding}` : ""}`;
          button.addEventListener("click", () => {
            recentCommands = [command.id, ...recentCommands.filter(id => id !== command.id)].slice(0, 5);
            savePaletteIds("lisp-command-recents", recentCommands);
            commandDialog.close();
            if (command.id !== "palette") command.run();
          });
          const favorite = document.createElement("button");
          favorite.type = "button";
          favorite.className = "button command-favorite";
          favorite.textContent = favoriteCommands.has(command.id) ? "★" : "☆";
          favorite.setAttribute("aria-label", `${favoriteCommands.has(command.id) ? "Remove" : "Add"} ${command.label} ${favoriteCommands.has(command.id) ? "from" : "to"} favorites`);
          favorite.setAttribute("aria-pressed", String(favoriteCommands.has(command.id)));
          favorite.addEventListener("click", () => {
            const wasFavorite = favoriteCommands.has(command.id);
            if (wasFavorite) favoriteCommands.delete(command.id);
            else favoriteCommands.add(command.id);
            if (!savePaletteIds("lisp-command-favorites", Array.from(favoriteCommands))) {
              if (wasFavorite) favoriteCommands.add(command.id);
              else favoriteCommands.delete(command.id);
            }
            renderCommands();
            commandResults.querySelector(".command-favorite")?.focus();
          });
          row.append(button, favorite);
          group.append(row);
        }
        commandResults.append(group);
      };
      addGroup("Favorites", matches.filter(command => favoriteCommands.has(command.id)));
      addGroup("Recent", recentCommands.map(id => matches.find(command => command.id === id)).filter(Boolean));
      for (const category of [...new Set(commands.map(command => command.category))].sort())
        addGroup(category, matches.filter(command => command.category === category));
      if (!commandResults.hasChildNodes()) {
        const empty = document.createElement("p");
        empty.textContent = "No matching commands.";
        commandResults.append(empty);
      }
      commandStatus.textContent = `${included.size} command${included.size === 1 ? "" : "s"} available.`;
    }
    function openCommands() {
      if (commandDialog.open) return;
      commandSearch.value = "";
      renderCommands();
      commandDialog.showModal();
      commandSearch.focus();
    }
    document.getElementById("command-open").addEventListener("click", openCommands);
    document.getElementById("command-close").addEventListener("click", () => commandDialog.close());
    commandSearch.addEventListener("input", renderCommands);
    commandSearch.addEventListener("keydown", event => {
      if (event.key === "Enter") {
        event.preventDefault();
        commandResults.querySelector(".command-run")?.click();
      }
    });
    document.getElementById("shortcuts-open").addEventListener("click", () => {
      shortcutStatus.textContent = "";
      renderShortcuts();
      shortcutsDialog.showModal();
    });
    document.getElementById("shortcuts-close").addEventListener("click", () => shortcutsDialog.close());
    document.getElementById("shortcuts-reset").addEventListener("click", () => {
      try {
        localStorage.setItem("lisp-shortcuts", JSON.stringify(defaultShortcuts));
        shortcuts = { ...defaultShortcuts };
        renderShortcuts();
        shortcutStatus.textContent = "Default shortcuts restored.";
      } catch (error) {
        shortcutStatus.textContent = `Could not reset shortcuts: ${error.message}`;
      }
    });
    document.addEventListener("keydown", event => {
      if (event.isComposing || document.querySelector("dialog[open]")) return;
      const command = commands.find(item => shortcutMatches(shortcuts[item.id], event));
      if (!command || (command.editorOnly && ![code, secondaryCode].includes(event.target))) return;
      event.preventDefault();
      event.stopPropagation();
      command.run();
    }, true);
    renderBuffers();
    updateEditor();
    resizeHighlight();
    codeWrap.classList.add("highlighting");
    document.getElementById("secondary-wrap").classList.add("highlighting");
    updateSessionLabel();
    updateHistoryControls();
    const connectionBanner = document.getElementById("connection-banner");
    const connectionMessage = document.getElementById("connection-message");
    const connectionRetry = document.getElementById("connection-retry");
    const connectionMonitor = createConnectionMonitor({
      getSessionId: () => sessionId,
      onDisconnected: () => {
        connectionBanner.hidden = false;
        connectionMessage.textContent = "Server connection lost. Evaluation requires the server; editor contents remain in this tab.";
        setStatus("Server disconnected", "error");
        showToast("Server connection lost", { type: "error", duration: 6000 });
      },
      onReconnected: async id => {
        connectionBanner.hidden = true;
        connectionMessage.textContent = "Server connection lost. Evaluation requires the server; editor contents remain in this tab.";
        setStatus("Server reconnected");
        showToast("Server connection restored", { type: "success" });
        if (!id) return;
        try {
          const status = await post("/api/session/status", { sessionId: id });
          if (!status.valid) {
            const fresh = await post("/api/session", { sessionId: null });
            localStorage.removeItem("lisp-session-id");
            saveSession(fresh.sessionId);
            append("output", "Session", "The previous server session is no longer available. A fresh session is ready.");
            announceSessionUnavailable();
            return;
          }
          await recoverSession(id, true);
        } catch (error) {
          setStatus(`Session recovery failed: ${error.message}`, "error");
          showToast("Could not recover the previous session", { type: "error" });
        }
      },
    });
    connectionRetry.addEventListener("click", () => connectionMonitor.checkNow());
    document.addEventListener("visibilitychange", () => {
      if (!document.hidden) connectionMonitor.checkNow();
    });
    connectionMonitor.start();
    recoverSession(sessionId);
    code.focus({ preventScroll: true });
    if ("serviceWorker" in navigator && window.isSecureContext) {
      navigator.serviceWorker.register("./service-worker.js").catch(error => {
        setStatus(`Offline shell unavailable: ${error.message}`, "error");
      });
    }
