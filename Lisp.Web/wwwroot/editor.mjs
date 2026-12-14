const keywords = new Set([
  "define", "define-syntax", "define-library", "lambda", "if", "set!", "begin",
  "let", "let*", "letrec", "letrec*", "cond", "case", "else", "and", "or",
  "quote", "quasiquote", "unquote", "unquote-splicing", "syntax-rules",
  "import", "do", "when", "unless",
]);

const isDelimiter = character => character === undefined || /[\s()[\]{}";'`,]/.test(character);
const isLetter = character => character !== undefined && /[a-z]/i.test(character);

export function evaluationErrorRange(source, expression, editorOffset, text) {
  if (!source || source.sourceName !== "<web>" || editorOffset === null
    || text.slice(editorOffset, editorOffset + expression.length) !== expression) return null;
  function offsetAt(line, column) {
    let start = 0;
    for (let current = 1; current < line && start < expression.length; current++) {
      const newline = expression.indexOf("\n", start);
      if (newline < 0) return expression.length;
      start = newline + 1;
    }
    const newline = expression.indexOf("\n", start);
    return Math.min(start + Math.max(0, column - 1), newline < 0 ? expression.length : newline);
  }
  const start = editorOffset + offsetAt(source.startLine, source.startColumn);
  const end = editorOffset + offsetAt(source.endLine, source.endColumn);
  const lines = text.slice(0, start).split(/\r\n|\r|\n/);
  return { start, end: Math.max(start + 1, end), line: lines.length, column: lines.at(-1).length + 1 };
}

export function analyzeScheme(text) {
  const tokens = [];
  const brackets = new Map();
  const stack = [];
  let index = 0;

  function add(start, end, type = "") {
    tokens.push({ start, end, type });
  }

  while (index < text.length) {
    const start = index;
    const character = text[index];

    if (character === ";") {
      while (index < text.length && text[index] !== "\n") index++;
      add(start, index, "comment");
    } else if (text.startsWith("#|", index)) {
      let depth = 1;
      index += 2;
      while (index < text.length && depth > 0) {
        if (text.startsWith("#|", index)) { depth++; index += 2; }
        else if (text.startsWith("|#", index)) { depth--; index += 2; }
        else index++;
      }
      add(start, index, "comment");
    } else if (character === '"') {
      index++;
      while (index < text.length) {
        if (text[index] === "\\") index = Math.min(index + 2, text.length);
        else if (text[index++] === '"') break;
      }
      add(start, index, "string");
    } else if (text.startsWith("#\\", index)) {
      index += 2;
      if (isLetter(text[index])) {
        while (isLetter(text[index])) index++;
      } else if (index < text.length) {
        index++;
      }
      add(start, index, "literal");
    } else if ("()[]{}".includes(character)) {
      index++;
      brackets.set(start, null);
      if ("([{".includes(character)) {
        stack.push({ character, position: start });
      } else if (stack.length) {
        const opening = stack.pop();
        if ((opening.character === "(" && character === ")") || (opening.character === "[" && character === "]")
          || (opening.character === "{" && character === "}")) {
          brackets.set(opening.position, start);
          brackets.set(start, opening.position);
        }
      }
      add(start, index, `bracket-${("([{".includes(character) ? stack.length - 1 : stack.length) % 4}`);
    } else if (isDelimiter(character)) {
      index++;
      add(start, index);
    } else {
      index++;
      while (index < text.length && !isDelimiter(text[index]) && !text.startsWith("#|", index)) index++;
      const word = text.slice(start, index);
      const type = keywords.has(word.toLowerCase()) ? "keyword"
        : /^(?:#(?:[bodx])[+-]?[0-9a-f_]+|#[tf]|[+-]?(?:\d|\.\d)|[+-](?:inf|nan)\.0)/i.test(word) ? "literal"
        : word.startsWith(":") ? "command" : "";
      add(start, index, type);
    }
  }

  return { tokens, brackets };
}

export function bracketAtCaret(analysis, position, hasSelection = false) {
  if (hasSelection) return null;
  const current = analysis.brackets.has(position) ? position
    : analysis.brackets.has(position - 1) ? position - 1 : null;
  return current === null ? null : { position: current, match: analysis.brackets.get(current) };
}

export function invocationAt(text, position) {
  const { tokens, brackets } = analyzeScheme(text);
  const index = tokens.findIndex(token => token.start <= position && position < token.end);
  let wordIndex = index;
  if (wordIndex < 0 || !text.slice(tokens[wordIndex].start, tokens[wordIndex].end).trim()
      || "()[]{}".includes(text.slice(tokens[wordIndex].start, tokens[wordIndex].end))) {
    wordIndex = tokens.findIndex(token => token.end === position && token.start < token.end);
  }
  if (wordIndex < 0) return null;
  const word = tokens[wordIndex];
  if (["comment", "string", "literal"].includes(word.type)) return null;
  let previous = wordIndex - 1;
  while (previous >= 0 && (tokens[previous].type === "comment"
    || !text.slice(tokens[previous].start, tokens[previous].end).trim())) previous--;
  if (previous < 0 || text.slice(tokens[previous].start, tokens[previous].end) !== "(") return null;
  const start = tokens[previous].start;
  const end = brackets.get(start);
  return end == null ? null : text.slice(start, end + 1);
}

// Inspect reader syntax without constructing values or expanding range literals.
export function readerDiagnostics(text) {
  const issues = [];
  const stack = [];
  const limit = 100;
  let truncated = false;
  const add = (start, end, message) => {
    if (issues.length < limit) issues.push({ start, end: Math.max(start + 1, end), message });
    else truncated = true;
  };
  const isStop = character => character === undefined || /[\s()[\]{}#,'"]/.test(character);
  let index = 0;
  while (index < text.length) {
    const start = index;
    const char = text[index++];
    if (/\s/.test(char)) continue;
    if (char === ";") {
      while (index < text.length && !/[\r\n]/.test(text[index])) index++;
    } else if (char === '"') {
      let closed = false;
      while (index < text.length) {
        if (text[index] === "\\") index = Math.min(index + 2, text.length);
        else if (text[index++] === '"') { closed = true; break; }
      }
      if (!closed) add(start, index, "Unterminated string");
    } else if (char === "[") {
      while (index < text.length && text[index] !== "]") index++;
      if (text[index] !== "]") {
        add(start, index, "Unclosed range literal");
      } else {
        index++;
        if (!/^\[\s*-?\d(?:_?\d)*\s*\.\.\s*-?\d(?:_?\d)*\s*\]$/.test(text.slice(start, index)))
          add(start, index, "Invalid integer range literal");
      }
    } else if (char === "(" || char === "{") {
      stack.push({ start, char });
    } else if (char === ")" || char === "}") {
      const expected = char === ")" ? "(" : "{";
      if (stack.at(-1)?.char === expected) stack.pop();
      else add(start, index, char === ")" ? "Unexpected closing parenthesis" : "Unexpected closing brace");
    } else if (char === "]") {
      add(start, index, "Unexpected closing bracket");
    } else if (char === "#") {
      const dispatch = text[index++];
      if (dispatch === undefined) {
        add(start, index, "Incomplete reader dispatch");
      } else if (dispatch === "\\") {
        if (index >= text.length) add(start, index, "Incomplete character literal");
        else if (/[a-z]/i.test(text[index])) {
          while (index < text.length && /[a-z]/i.test(text[index])) index++;
          const name = text.slice(start + 2, index).toLowerCase();
          if (name.length > 1 && !["newline", "space", "tab", "nul", "null", "return", "escape",
            "altmode", "delete", "rubout", "backspace", "alarm"].includes(name))
            add(start, index, `Unknown character name: ${name}`);
        } else index++;
      } else if (dispatch === "(") {
        stack.push({ start: index - 1, char: "(" });
      } else if (/[tf]/i.test(dispatch)) {
        if (!isStop(text[index])) {
          while (!isStop(text[index])) index++;
          add(start, index, "Invalid boolean literal; expected #t or #f");
        }
      } else if (/[bodx]/i.test(dispatch)) {
        // Numeric details are left to the reader; consume the token without allocating a value.
        while (!isStop(text[index])) index++;
      } else {
        add(start, index, `Unknown reader dispatch: #${dispatch}`);
        if (dispatch === "|") {
          let depth = 1;
          while (index < text.length && depth) {
            if (text.startsWith("#|", index)) { depth++; index += 2; }
            else if (text.startsWith("|#", index)) { depth--; index += 2; }
            else index++;
          }
        }
      }
    } else if (char === "\\") {
      const dot = text.indexOf(".", index);
      if (dot < 0) { add(start, text.length, "Incomplete lambda shorthand"); break; }
      if (text.slice(index, dot).split(",").some(name => !name.trim()))
        add(start, dot + 1, "Invalid lambda shorthand parameter list");
      index = dot + 1;
    } else if (char === "'" || char === "`" || char === ",") {
      if (char === "," && text[index] === "@") index++;
      let next = index;
      while (next < text.length) {
        if (/\s/.test(text[next])) next++;
        else if (text[next] === ";") {
          while (next < text.length && !/[\r\n]/.test(text[next])) next++;
        } else break;
      }
      if (next >= text.length || text[next] === ")" || text[next] === "]" || text[next] === "}")
        add(start, index, "Reader prefix requires an expression");
    } else {
      while (!isStop(text[index])) index++;
    }
  }
  for (const opening of stack)
    add(opening.start, opening.start + 1, opening.char === "(" ? "Unclosed parenthesis" : "Unclosed brace");
  issues.sort((left, right) => left.start - right.start);
  return { issues, truncated };
}
