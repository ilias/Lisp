const keywords = new Set([
  "define", "define-syntax", "define-library", "lambda", "if", "set!", "begin",
  "let", "let*", "letrec", "letrec*", "cond", "case", "else", "and", "or",
  "quote", "quasiquote", "unquote", "unquote-splicing", "syntax-rules",
  "import", "do", "when", "unless",
]);

const isDelimiter = character => character === undefined || /[\s()[\]";'`,]/.test(character);
const isLetter = character => character !== undefined && /[a-z]/i.test(character);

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
    } else if ("()[]".includes(character)) {
      index++;
      brackets.set(start, null);
      if (character === "(" || character === "[") {
        stack.push({ character, position: start });
      } else if (stack.length) {
        const opening = stack.pop();
        if ((opening.character === "(" && character === ")") || (opening.character === "[" && character === "]")) {
          brackets.set(opening.position, start);
          brackets.set(start, opening.position);
        }
      }
      add(start, index, `bracket-${(character === "(" || character === "[" ? stack.length - 1 : stack.length) % 4}`);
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
