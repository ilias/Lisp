import { strict as assert } from "node:assert";
import { test } from "node:test";
import { createPrimaryEditor } from "../Lisp.Web/wwwroot/primary-editor.mjs";

function editorFixture() {
  const listeners = new Map();
  const input = new EventTarget();
  input.setAttribute = () => {};
  input.removeAttribute = () => {};
  const cm = {
    text: "",
    start: 0,
    end: 0,
    on(name, handler) { listeners.set(name, handler); },
    getInputField() { return input; },
    getWrapperElement() { return { querySelector: () => ({ setAttribute() {} }) }; },
    operation(action) { action(); },
    getValue() { return this.text; },
    setValue(value) { this.text = value; this.start = this.end = 0; listeners.get("change")(); },
    getCursor(which) { return this.posFromIndex(which === "from" ? this.start : this.end); },
    indexFromPos(pos) {
      const lines = this.text.split("\n");
      return lines.slice(0, pos.line).reduce((sum, line) => sum + line.length + 1, 0) + pos.ch;
    },
    posFromIndex(index) {
      const lines = this.text.slice(0, index).split("\n");
      return { line: lines.length - 1, ch: lines.at(-1).length };
    },
    setSelection(start, end) { this.start = this.indexFromPos(start); this.end = this.indexFromPos(end); },
    replaceRange(value, from, to) {
      const start = this.indexFromPos(from);
      const end = this.indexFromPos(to);
      this.text = this.text.slice(0, start) + value + this.text.slice(end);
      listeners.get("change")();
    },
    markText(from, to, options) {
      return { from, to, options, cleared: false, clear() { this.cleared = true; } };
    },
  };
  const textarea = { hasAttribute: () => false };
  let options;
  const editor = createPrimaryEditor(textarea, { fromTextArea: (_textarea, value) => { options = value; return cm; } });
  return { cm, editor, options };
}

test("primary editor replacements preserve selection modes across lines without reporting programmatic edits", () => {
  const { cm, editor } = editorFixture();
  let inputs = 0;
  editor.addEventListener("input", () => inputs++);
  editor.value = "abc\ndef";
  editor.setSelectionRange(1, 5);
  editor.setRangeText("XY", 1, 5, "select");
  assert.equal(editor.value, "aXYef");
  assert.deepEqual([editor.selectionStart, editor.selectionEnd], [1, 3]);
  editor.setRangeText("!", 1, 3, "end");
  assert.deepEqual([editor.value, editor.selectionStart, editor.selectionEnd], ["a!ef", 2, 2]);
  assert.equal(inputs, 0);
  cm.replaceRange("Z", cm.posFromIndex(2), cm.posFromIndex(2));
  assert.equal(inputs, 1);
});

test("replacing diagnostic marks does not clear syntax marks", () => {
  const { cm, editor } = editorFixture();
  editor.value = "(x)";
  const created = [];
  const markText = cm.markText;
  cm.markText = (...args) => { const mark = markText(...args); created.push(mark); return mark; };
  editor.setMarks("syntax", [{ start: 0, end: 1, className: "syntax-bracket-0" }]);
  editor.setMarks("diagnostics", [{ start: 1, end: 2, className: "warning-problem" }]);
  editor.setMarks("diagnostics", []);
  assert.equal(created[0].cleared, false);
  assert.equal(created[1].cleared, true);
});

test("folding finds multiline forms but ignores strings, comments, and character literals", () => {
  const { cm, editor, options } = editorFixture();
  editor.value = '; (\n(display "(")\n#\\(\n(define (f x)\n  (+ x 1))\n';
  const find = options.foldOptions.rangeFinder;
  assert.equal(find(cm, { line: 0, ch: 0 }), null);
  assert.equal(find(cm, { line: 1, ch: 0 }), null);
  assert.equal(find(cm, { line: 2, ch: 0 }), null);
  assert.deepEqual(find(cm, { line: 3, ch: 0 }), {
    from: { line: 3, ch: 1 },
    to: { line: 4, ch: 9 },
  });
  editor.value = "(unclosed\n";
  assert.equal(find(cm, { line: 0, ch: 0 }), null);
});
