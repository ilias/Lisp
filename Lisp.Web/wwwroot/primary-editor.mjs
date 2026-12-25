import { analyzeScheme } from "./editor.mjs?v=7";

export function createPrimaryEditor(textarea, CodeMirror) {
  let foldText = null;
  let foldAnalysis = null;
  function foldRange(cm, position) {
    if (foldText === null) {
      foldText = cm.getValue();
      foldAnalysis = analyzeScheme(foldText);
    }
    const start = cm.indexFromPos({ line: position.line, ch: 0 });
    const nextLine = foldText.indexOf("\n", start);
    const end = nextLine < 0 ? foldText.length : nextLine;
    for (let offset = start; offset < end; offset++) {
      if (!"([{".includes(foldText[offset])) continue;
      const close = foldAnalysis.brackets.get(offset);
      if (close != null && nextLine >= 0 && close > nextLine)
        return { from: cm.posFromIndex(offset + 1), to: cm.posFromIndex(close) };
    }
    return null;
  }
  const cm = CodeMirror.fromTextArea(textarea, {
    mode: "scheme",
    lineNumbers: true,
    lineWrapping: true,
    inputStyle: "contenteditable",
    gutters: ["CodeMirror-linenumbers", "CodeMirror-foldgutter"],
    foldGutter: true,
    foldOptions: { rangeFinder: foldRange },
    indentUnit: 2,
    tabSize: 2,
  });
  const input = cm.getInputField();
  const wrapper = cm.getWrapperElement();
  wrapper.querySelector(".CodeMirror-gutters").setAttribute("aria-hidden", "true");
  const events = new EventTarget();
  let programmatic = 0;
  const marks = new Map();

  for (const name of ["aria-label", "aria-describedby", "aria-autocomplete", "aria-controls", "spellcheck", "autocomplete"])
    if (textarea.hasAttribute(name)) input.setAttribute(name, textarea.getAttribute(name));
  if (textarea.hasAttribute("placeholder")) input.setAttribute("aria-placeholder", textarea.getAttribute("placeholder"));
  input.setAttribute("role", "textbox");
  input.setAttribute("aria-multiline", "true");

  function change(action) {
    programmatic++;
    try { cm.operation(action); }
    finally { programmatic--; }
  }

  cm.on("change", () => {
    foldText = null;
    foldAnalysis = null;
    if (!programmatic) events.dispatchEvent(new Event("input"));
  });
  cm.on("scroll", () => events.dispatchEvent(new Event("scroll")));

  return {
    cm,
    element: wrapper,
    input,
    get value() { return cm.getValue(); },
    set value(value) { if (cm.getValue() !== value) change(() => cm.setValue(value)); },
    get selectionStart() { return cm.indexFromPos(cm.getCursor("from")); },
    get selectionEnd() { return cm.indexFromPos(cm.getCursor("to")); },
    get scrollTop() { return cm.getScrollInfo().top; },
    set scrollTop(value) { cm.scrollTo(null, value); },
    get scrollLeft() { return cm.getScrollInfo().left; },
    get title() { return input.title; },
    set title(value) { input.title = value; },
    focus() { cm.focus(); },
    hasFocus() { return cm.hasFocus(); },
    getBoundingClientRect() { return wrapper.getBoundingClientRect(); },
    scrollIntoView(options) {
      wrapper.scrollIntoView(options);
      cm.scrollIntoView(cm.getCursor());
    },
    setAttribute(name, value) { input.setAttribute(name, value); },
    removeAttribute(name) { input.removeAttribute(name); },
    setAnalysis(text, analysis) { foldText = text; foldAnalysis = analysis; },
    addEventListener(type, handler) {
      if (type === "input" || type === "scroll") events.addEventListener(type, handler);
      else input.addEventListener(type, handler, type === "keydown");
    },
    setSelectionRange(start, end) {
      change(() => cm.setSelection(cm.posFromIndex(start), cm.posFromIndex(end)));
    },
    setRangeText(replacement, start, end, selectionMode = "preserve") {
      const oldStart = this.selectionStart;
      const oldEnd = this.selectionEnd;
      change(() => {
        cm.replaceRange(replacement, cm.posFromIndex(start), cm.posFromIndex(end));
        const insertedEnd = start + replacement.length;
        const delta = replacement.length - (end - start);
        const adjust = (position, inside) => position <= start ? position
          : position >= end ? position + delta : inside;
        const from = selectionMode === "select" || selectionMode === "start" ? start
          : selectionMode === "end" ? insertedEnd : adjust(oldStart, start);
        const to = selectionMode === "select" || selectionMode === "end" ? insertedEnd
          : selectionMode === "start" ? start : adjust(oldEnd, insertedEnd);
        cm.setSelection(cm.posFromIndex(from), cm.posFromIndex(to));
      });
    },
    setMarks(group, ranges) {
      cm.operation(() => {
        for (const mark of marks.get(group) ?? []) mark.clear();
        marks.set(group, ranges.filter(range => range.end > range.start).map(range =>
          cm.markText(cm.posFromIndex(range.start), cm.posFromIndex(range.end), { className: range.className })));
      });
    },
  };
}
