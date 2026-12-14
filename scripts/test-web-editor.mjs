import { strict as assert } from "node:assert";
import { test } from "node:test";
import { analyzeScheme, bracketAtCaret, evaluationErrorRange, invocationAt, readerDiagnostics } from "../Lisp.Web/wwwroot/editor.mjs";
import { completionMatches, symbolAt, symbolExample, exampleInsertion, newlineIndent, shortcutFromEvent, validShortcut, shortcutMatches, shortcutsConflict, formatShortcut, toggleComments, parseListResult, isTable, parseCanvasResult, importDataAsScheme, exportSchemeResultAsJson, exportSchemeTableAsCsv, parseAnsi, formatIndentation, formatScheme, renameIdentifiers, createEditorHistory, limitConsoleLines } from "../Lisp.Web/wwwroot/workspace.mjs";

test("maps evaluation errors in selections to the actual editor location", () => {
  const source = { sourceName: "<web>", startLine: 1, startColumn: 4, endLine: 1, endColumn: 7 };
  assert.deepEqual(evaluationErrorRange(source, "(+ bad 1)", 9, "first\r\n  (+ bad 1)"),
    { start: 12, end: 15, line: 2, column: 6 });
  const multiline = { sourceName: "<web>", startLine: 2, startColumn: 2, endLine: 2, endColumn: 5 };
  assert.deepEqual(evaluationErrorRange(multiline, "(foo\n bad)", 7, "  abc  (foo\n bad)"),
    { start: 13, end: 16, line: 2, column: 2 });
  assert.equal(evaluationErrorRange(source, "(+ bad 1)", 9, "first\r\n  (+ changed 1)"), null);
  assert.equal(evaluationErrorRange({ ...source, sourceName: "file.ss" }, "(+ bad 1)", 9, "first\r\n  (+ bad 1)"), null);
  assert.equal(evaluationErrorRange(source, "(+ bad 1)", null, "(+ bad 1)"), null);
});

test("symbol examples match the symbol at or just before the caret", () => {
  const text = "(set-of x)";
  assert.equal(symbolAt(text, 4), "set-of");
  assert.equal(symbolAt(text, 7), "set-of");
  assert.match(symbolExample(symbolAt(text, 4)), /^\(set-of /);
  assert.equal(symbolAt(text, 0), null);
  assert.equal(symbolExample("unknown"), null);
  assert.equal(symbolExample("toString"), null);
});

test("inserting examples replaces standalone incomplete symbols without overwriting existing calls", () => {
  const example = symbolExample("set-of");
  assert.deepEqual(exampleInsertion("  (set-of\r\nnext", 9, "set-of", example),
    { start: 2, end: 9, text: example });
  assert.deepEqual(exampleInsertion("(set-of x)", 4, "set-of", example),
    { start: 10, end: 10, text: `\n${example}` });
});

test("finds a complete invocation only when the symbol is its head", () => {
  const text = "(list (set-of x (x in '(1 2))))";
  assert.equal(invocationAt(text, text.indexOf("set-of") + 3), "(set-of x (x in '(1 2)))");
  assert.equal(invocationAt(text, text.indexOf("set-of") + 6), "(set-of x (x in '(1 2)))");
  assert.equal(invocationAt("(list set-of)", 8), null);
  assert.equal(invocationAt("(set-of x", 4), null);
  assert.equal(invocationAt('("set-of" x)', 4), null);
  assert.equal(invocationAt("(; comment\n set-of x)", 16), "(; comment\n set-of x)");
});

test("limits total console lines across entries, prioritizing recent entries", () => {
  const texts = ["old\nentry", "first\r\nsecond\rthird\nfourth", "new\n"];
  assert.deepEqual(limitConsoleLines(texts, 3), {
    entries: [null, { text: "first\r\nsecond", partial: true }, { text: "new\n", partial: false }],
    truncated: true,
  });
  assert.deepEqual(limitConsoleLines(texts, 7), {
    entries: texts.map(text => ({ text, partial: false })),
    truncated: false,
  });
  assert.deepEqual(limitConsoleLines(["x".repeat(15000)], 1), {
    entries: [{ text: "x".repeat(15000), partial: false }], truncated: false,
  });
});

test("matches nested lists and vectors at the caret", () => {
  const text = "(list [1 2] #(3))";
  const analysis = analyzeScheme(text);
  assert.deepEqual(bracketAtCaret(analysis, 0), { position: 0, match: text.length - 1 });
  assert.deepEqual(bracketAtCaret(analysis, 7), { position: 6, match: 10 });
  assert.equal(bracketAtCaret(analysis, 0, true), null);
});

test("ignores parentheses inside strings, comments and character literals", () => {
  const text = '(list "(\\" )" #\\) ; (\n #| [ #| ) |# ] |# 1)';
  const analysis = analyzeScheme(text);
  assert.equal(analysis.brackets.size, 2);
  assert.deepEqual(bracketAtCaret(analysis, text.length), { position: text.length - 1, match: 0 });
  assert.ok(analysis.tokens.some(token => token.type === "string"));
  assert.equal(analysis.tokens.filter(token => token.type === "comment").length, 2);
});

test("identifies unmatched and mismatched delimiters without treating them as pairs", () => {
  const analysis = analyzeScheme("([)]");
  assert.equal(analysis.brackets.size, 4);
  for (const match of analysis.brackets.values()) assert.equal(match, null);
});

test("supports infix braces in editor tooling", () => {
  const text = "{value + (2 * 3)}";
  assert.deepEqual(bracketAtCaret(analyzeScheme(text), 0), { position: 0, match: text.length - 1 });
  assert.deepEqual(readerDiagnostics(text).issues, []);
  assert.equal(readerDiagnostics("{1 + 2").issues[0].message, "Unclosed brace");
  assert.equal(readerDiagnostics("}").issues[0].message, "Unexpected closing brace");
  assert.equal(symbolAt(text, 3), "value");
  assert.equal(formatScheme("(+ 1 {2 * 3})"), "(+ 1 {2 * 3})");
  assert.equal(newlineIndent("{1 +", 4), "  ");
  assert.equal(formatIndentation("{1 +\n2}"), "{1 +\n  2}");
});

test("reports reader problems without evaluating code or expanding ranges", () => {
  assert.deepEqual(readerDiagnostics('(list #\\) "[x]" [1..999999999999999999999]) ; )').issues, []);
  const issues = readerDiagnostics('(list "unfinished').issues;
  assert.deepEqual(issues.map(issue => issue.message), ["Unclosed parenthesis", "Unterminated string"]);
  assert.deepEqual(readerDiagnostics('#bad [1..x] #\\unknown )').issues.map(issue => issue.message),
    ["Invalid integer range literal", "Unknown character name: unknown", "Unexpected closing parenthesis"]);
  assert.equal(readerDiagnostics("#q").issues[0].message, "Unknown reader dispatch: #q");
  assert.equal(readerDiagnostics("'").issues[0].message, "Reader prefix requires an expression");
  assert.equal(readerDiagnostics("' ; comment").issues[0].message, "Reader prefix requires an expression");
  assert.deepEqual(readerDiagnostics("#| ( #|) |# |#").issues.map(issue => issue.message), ["Unknown reader dispatch: #|"]);
  assert.equal(readerDiagnostics("(".repeat(101)).truncated, true);
});

test("classifies common syntax while keeping partial input intact", () => {
  const text = '(define n #x2a) ; comment\n(display "unfinished';
  const analysis = analyzeScheme(text);
  assert.equal(analysis.tokens.map(token => text.slice(token.start, token.end)).join(""), text);
  assert.equal(analysis.tokens.find(token => text.slice(token.start, token.end) === "define").type, "keyword");
  assert.equal(analysis.tokens.find(token => text.slice(token.start, token.end) === "#x2a").type, "literal");
  assert.equal(analysis.tokens.at(-1).type, "string");
});

test("colors bracket pairs by nesting depth", () => {
  const analysis = analyzeScheme("(a [b (c)])");
  assert.deepEqual(analysis.tokens.filter(token => token.type.startsWith("bracket-")).map(token => token.type),
    ["bracket-0", "bracket-1", "bracket-2", "bracket-2", "bracket-1", "bracket-0"]);
});

test("toggles comments for selected lines without changing the following line", () => {
  const text = "  one\n  two\nthree";
  const commented = toggleComments(text, 0, 12);
  assert.equal(commented.replacement, "  ; one\n  ; two");
  const modified = commented.replacement + text.slice(commented.end);
  const uncommented = toggleComments(modified, 0, commented.replacement.length);
  assert.equal(uncommented.replacement, "  one\n  two");
  assert.equal(toggleComments("\nabc", 0, 0).start, 0);
});

test("suggests completions only for a nonempty prefix", () => {
  assert.ok(completionMatches("(def", 4).includes("define"));
  assert.deepEqual(completionMatches("(", 1), []);
  assert.deepEqual(completionMatches("; def", 5), []);
  assert.deepEqual(completionMatches('"def', 4), []);
});

test("ranks prefix completions before fuzzy matches", () => {
  assert.deepEqual(completionMatches("mp", 2, ["multiply", "map", "mp-test", "lamp"]),
    ["mp-test", "lamp", "map", "multiply"]);
  assert.deepEqual(completionMatches("mp", 2, ["map", "lamp"], new Map([["map", 2]])), ["map", "lamp"]);
  assert.deepEqual(completionMatches("#| mp |#", 5, ["map"]), []);
});

test("computes newline indentation without interpreting strings or comments as code", () => {
  assert.equal(newlineIndent("(define (f x)", 13), "  ");
  assert.equal(newlineIndent("(x\n    value", 12), "    ");
  assert.equal(newlineIndent('  "test (', 9), "  ");
  assert.equal(newlineIndent("  ; (", 5), "  ");
  const escapedQuote = '(x "a\\"';
  const closedString = '(x "a\\\\"';
  assert.equal(newlineIndent(escapedQuote, escapedQuote.length), "");
  assert.equal(newlineIndent(closedString, closedString.length), "  ");
  assert.equal(newlineIndent("(x #| open", 10), "");
  assert.equal(newlineIndent("(x #| closed |#", 15), "  ");
});

test("records modified shortcuts and detects legacy cross-platform conflicts", () => {
  const event = { key: "+", ctrlKey: true, shiftKey: true };
  assert.equal(shortcutFromEvent(event), "ctrl+shift+%2B");
  assert.equal(formatShortcut("ctrl+shift+%2B"), "Ctrl + Shift + +");
  assert.equal(shortcutMatches("ctrl+shift+%2B", event), true);
  assert.equal(shortcutMatches("mod+shift+%2B", event), true);
  assert.equal(shortcutsConflict("mod+shift+p", "meta+shift+p"), true);
  assert.equal(shortcutsConflict("ctrl+shift+p", "meta+shift+p"), false);
  assert.equal(shortcutFromEvent({ key: "a" }), null);
  assert.equal(shortcutFromEvent({ key: "F8" }), "f8");
  assert.equal(shortcutFromEvent({ key: "ArrowUp", shiftKey: true }), "shift+arrowup");
  assert.equal(validShortcut("shift+arrowup"), true);
  assert.equal(validShortcut("ctrl+%"), false);
});

test("parses bounded list results and identifies rectangular tables", () => {
  assert.deepEqual(parseListResult('((1 "a b") (2 #t))'), [["1", '"a b"'], ["2", "#t"]]);
  assert.equal(isTable(parseListResult("((1 2) (3 4))")), true);
  assert.equal(isTable(parseListResult("(1 (2 3))")), false);
  for (const text of ["(a . b)", "(a", "(a) extra", "(|a b|)", "#(1 2)", "(".repeat(34) + ")".repeat(34)]) {
    assert.equal(parseListResult(text), null);
  }
});

test("indents code without rewriting multiline strings or comments", () => {
  const text = '(define (f x)\n(+ x 1)\n"hello\n  world"\n#| comment\n   unchanged |#\n)';
  assert.equal(formatIndentation(text), '(define (f x)\n  (+ x 1)\n  "hello\n  world"\n  #| comment\n   unchanged |#\n)');
});

test("reflows Scheme forms while preserving reader syntax and literal contents", () => {
  const text = '(define (f x) (if x (list #\\) #(1 2) [1..3]) "a\\n b"))';
  const formatted = formatScheme(text);
  assert.equal(formatted, '(define (f x)\n  (if x\n    (list #\\) #(1 2) [1..3])\n    "a\\n b"))');
  assert.equal(formatScheme(formatted), formatted);
  assert.equal(formatScheme("'(a . b) #d10 `(x ,y ,@z)"), "'(a . b) #d10 `(x ,y ,@z)");
  assert.equal(formatScheme('((\\x.(if x 1 2)) #t)'), '((\\x.(if x 1 2)) #t)');
  assert.equal(formatScheme('\\x.(if x 1 2)'), '\\x.(if x\n     1\n     2)');
});

test("keeps commented forms intact and rejects incomplete or unsafe input", () => {
  const text = '; doc\n(define (f x) ; keep\n (+ x 1))\n(define y (+ 1 2))';
  assert.equal(formatScheme(text), '; doc\n(define (f x) ; keep\n (+ x 1))\n(define y\n  (+ 1 2))');
  assert.equal(formatScheme('(begin ; keep\n (if x 1 2))'), '(begin ; keep\n (if x\n    1\n    2))');
  for (const invalid of ["(a", "(a]", '"unfinished', "#| unclosed", "\\x", "#", "#; 1"]) {
    assert.throws(() => formatScheme(invalid));
  }
});

test("renames identifier tokens but not comments, strings, or parts of other names", () => {
  assert.deepEqual(renameIdentifiers('(foo foo-bar "foo") ; foo', "foo", "bar"),
    { text: '(bar foo-bar "foo") ; foo', count: 1 });
  assert.throws(() => renameIdentifiers("x", "x", "if"));
  assert.throws(() => renameIdentifiers("x", "x", "a b"));
});

test("validates bounded canvas data before rendering", () => {
  const drawing = parseCanvasResult(parseListResult('(canvas 100 50 (line 1 2 3 4 "#ff0000") (text 10 20 "Hi" "#000000"))'));
  assert.equal(drawing.width, 100);
  assert.equal(drawing.commands[1].text, "Hi");
  assert.equal(parseCanvasResult(parseListResult('(canvas 9999 1)')), null);
  assert.equal(parseCanvasResult(parseListResult('(canvas (10) 10)')), null);
  assert.equal(parseCanvasResult(parseListResult('(canvas 10 10 (circle 1 2 -1 "#ffffff"))')), null);
  assert.equal(parseCanvasResult(parseListResult('(canvas 10 10 (rect 0 0 2 2 "red"))')), null);
  assert.equal(parseCanvasResult(parseListResult('(canvas 10 10 (line () 1 2 3 "#000000"))')), null);
});

test("imports typed JSON as quoted Scheme data without rounding numeric literals", () => {
  const json = String.raw`{"name":"A\nB \"quoted\"","items":[1,9007199254740993,true,null,{"n":1.25e+2}]}`;
  const scheme = importDataAsScheme(json, "json");
  assert.equal(scheme, String.raw`'(json-object ("name" "A\nB \"quoted\"") ("items" (json-array 1 9007199254740993 #t json-null (json-object ("n" 125)))))`);
  assert.equal(exportSchemeResultAsJson(parseListResult(scheme.slice(1))),
    String.raw`{"name":"A\nB \"quoted\"","items":[1,9007199254740993,true,null,{"n":125}]}`);
  assert.equal(importDataAsScheme('{"__lisp_json_number__":"keep"}', "json"),
    String.raw`'(json-object ("__lisp_json_number__" "keep"))`);
  assert.equal(importDataAsScheme("0.125", "json"), "'1/8");
  assert.equal(importDataAsScheme("-0", "json"), "'-0.");
  assert.throws(() => importDataAsScheme("1e-4097", "json"));
  assert.throws(() => importDataAsScheme('{"value":NaN}', "json"));
  assert.throws(() => importDataAsScheme("1", "xml"));
});

test("imports CSV with escaped quotes and embedded newlines as string tables", () => {
  const csv = 'name,notes\r\nAlice,"quote ""yes"", line 1\nline 2"\r\n';
  const scheme = importDataAsScheme(csv, "csv");
  const table = parseListResult(scheme.slice(1));
  assert.deepEqual(table, [['"name"', '"notes"'], ['"Alice"', '"quote \\"yes\\", line 1\\nline 2"']]);
  assert.equal(exportSchemeTableAsCsv(table), 'name,notes\r\nAlice,"quote ""yes"", line 1\nline 2"');
  assert.throws(() => importDataAsScheme('"unclosed', "csv"));
  assert.throws(() => importDataAsScheme('a"b', "csv"));
});

test("rejects lossy JSON and CSV exports", () => {
  assert.throws(() => exportSchemeResultAsJson(parseListResult("(symbol)")));
  assert.equal(exportSchemeResultAsJson(parseListResult("(1/2)")), "[0.5]");
  assert.equal(exportSchemeResultAsJson(parseListResult("(1/8)")), "[0.125]");
  assert.equal(exportSchemeResultAsJson(parseListResult("(-0.)")), "[-0.0]");
  assert.throws(() => exportSchemeResultAsJson(parseListResult("(1/3)")));
  assert.throws(() => exportSchemeTableAsCsv(parseListResult('((1 "text"))')));
});

test("handles ANSI color resets and bold without retaining escape sequences", () => {
  assert.deepEqual(parseAnsi("a\u001b[1;31mred\u001b[0mz"), [
    { text: "a", foreground: null, background: null, bold: false },
    { text: "red", foreground: 31, background: null, bold: true },
    { text: "z", foreground: null, background: null, bold: false },
  ]);
  assert.deepEqual(parseAnsi("\u001b[38;5;196;48;2;1;2;3mX"), [
    { text: "X", foreground: "rgb(255, 0, 0)", background: "rgb(1, 2, 3)", bold: false },
  ]);
});

test("undo and redo track edits and discard redo after a new edit", () => {
  const history = createEditorHistory("");
  history.record("one", 3, 3);
  history.record("two", 3, 3);
  assert.equal(history.undo().text, "one");
  assert.equal(history.redo().text, "two");
  assert.equal(history.undo().text, "one");
  history.record("new", 3, 3);
  assert.equal(history.redo(), null);
});
