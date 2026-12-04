export const completions = [
  "define", "lambda", "let", "let*", "letrec", "if", "cond", "case", "begin",
  "set!", "and", "or", "quote", "map", "filter", "fold-right",
  "cons", "car", "cdr", "list", "length", "append", "reverse", "null?",
  "pair?", "number?", "string?", "display", "newline", "apply", "call/cc",
];

export function limitConsoleLines(texts, maxLines) {
  const entries = Array(texts.length).fill(null);
  let remaining = maxLines;
  let truncated = false;
  for (let index = texts.length - 1; index >= 0; index--) {
    if (remaining === 0) { truncated = true; continue; }
    const text = texts[index];
    const breaks = /\r\n|\r|\n/g;
    let lines = 1;
    let match;
    while ((match = breaks.exec(text)) && breaks.lastIndex < text.length) {
      if (lines === remaining) break;
      lines++;
    }
    const partial = Boolean(match && breaks.lastIndex < text.length);
    entries[index] = { text: partial ? text.slice(0, match.index) : text, partial };
    remaining -= lines;
    truncated ||= partial;
  }
  return { entries, truncated };
}

export function completionMatches(text, caret, words = completions) {
  const inside = analyzeScheme(text).tokens.some(token =>
    (token.type === "string" || token.type === "comment") && token.start < caret && caret <= token.end);
  if (inside) return [];
  const prefix = /[^\s()[\]";'`,]*$/.exec(text.slice(0, caret))[0];
  if (!prefix) return [];
  return words.filter(word => word.startsWith(prefix) && word !== prefix);
}

export function toggleComments(text, start, end) {
  const lineStart = start === 0 ? 0 : text.lastIndexOf("\n", start - 1) + 1;
  const last = end > start && text[end - 1] === "\n" ? end - 1 : end;
  const nextLine = text.indexOf("\n", last);
  const lineEnd = nextLine < 0 ? text.length : nextLine;
  const lines = text.slice(lineStart, lineEnd).split("\n");
  const uncomment = lines.filter(line => line.trim()).every(line => /^\s*;/.test(line));
  const replacement = lines.map(line => {
    if (!line.trim()) return line;
    return uncomment ? line.replace(/^(\s*); ?/, "$1") : line.replace(/^(\s*)/, "$1; ");
  }).join("\n");
  return { start: lineStart, end: lineEnd, replacement };
}

// Accept only a bounded subset of printed Scheme lists; unsupported values stay as text.
export function parseListResult(text) {
  if (text.length > 10000) return null;
  let index = 0;
  let count = 0;
  function parse(depth) {
    if (depth > 32 || ++count > 1000) throw new Error("Result is too complex");
    while (/\s/.test(text[index] ?? "")) index++;
    if (text[index] === "(") {
      index++;
      const values = [];
      while (true) {
        while (/\s/.test(text[index] ?? "")) index++;
        if (text[index] === ")") { index++; return values; }
        if (index >= text.length) throw new Error("Unclosed list");
        values.push(parse(depth + 1));
      }
    }
    const start = index;
    if (text[index] === '"') {
      index++;
      while (index < text.length && text[index] !== '"') {
        if (text[index] === "\\") index++;
        index++;
      }
      if (text[index] !== '"') throw new Error("Unclosed string");
      index++;
    } else {
      while (index < text.length && !/[\s()]/.test(text[index])) index++;
      const atom = text.slice(start, index);
      if (!atom || atom === "." || /['"`;,|[\]\\]/.test(atom)
        || (atom.startsWith("#") && !/^#[tf]$/i.test(atom))) throw new Error("Unsupported value");
    }
    return text.slice(start, index);
  }
  try {
    const result = parse(0);
    if (!Array.isArray(result) || text.slice(index).trim()) return null;
    return result;
  } catch {
    return null;
  }
}

export function isTable(value) {
  return value.length > 0 && value.every(row => Array.isArray(row)
    && row.length > 0 && row.length === value[0].length
    && row.every(cell => typeof cell === "string"));
}

export function formatIndentation(text) {
  const analysis = analyzeScheme(text);
  const lines = text.split("\n");
  let offset = 0;
  let depth = 0;
  let tokenIndex = 0;
  return lines.map(line => {
    const lineStart = offset;
    const lineEnd = lineStart + line.length;
    while (tokenIndex < analysis.tokens.length && analysis.tokens[tokenIndex].end <= lineStart) tokenIndex++;
    const token = analysis.tokens[tokenIndex];
    const insideLiteral = token && token.start < lineStart && token.end > lineStart
      && (token.type === "string" || token.type === "comment");
    const trimmed = line.trimStart();
    const indent = Math.max(0, depth - (/^[)\]]/.test(trimmed) ? 1 : 0));
    if (indent > 256) throw new Error("Nesting is too deep to format.");
    const formatted = insideLiteral || !trimmed ? line : "  ".repeat(indent) + trimmed;
    while (tokenIndex < analysis.tokens.length && analysis.tokens[tokenIndex].start < lineEnd) {
      const current = analysis.tokens[tokenIndex];
      if (current.type.startsWith("bracket-")) {
        const char = text[current.start];
        depth = Math.max(0, depth + (char === "(" || char === "[" ? 1 : -1));
      }
      if (current.end > lineEnd) break;
      tokenIndex++;
    }
    offset = lineEnd + 1;
    return formatted;
  }).join("\n");
}

export function formatScheme(text) {
  if (text.length > 200000) throw new Error("The buffer is too large to format.");
  const tokens = [];
  const comments = [];
  let index = 0;
  const stop = char => char === undefined || /[\s()[\]#,'"]/.test(char);
  while (index < text.length) {
    if (tokens.length + comments.length > 10000) throw new Error("The buffer has too many tokens to format.");
    const start = index;
    const char = text[index];
    if (/\s/.test(char)) { index++; continue; }
    if (char === ";" || text.startsWith("#|", index)) {
      if (char === ";") {
        while (index < text.length && !/[\r\n]/.test(text[index])) index++;
      } else {
        let depth = 1;
        index += 2;
        while (index < text.length && depth) {
          if (text.startsWith("#|", index)) { depth++; index += 2; }
          else if (text.startsWith("|#", index)) { depth--; index += 2; }
          else index++;
        }
        if (depth) throw new Error("Unclosed block comment.");
      }
      comments.push({ start, end: index });
      continue;
    }
    let type = "atom";
    if (char === '"') {
      index++;
      let closed = false;
      while (index < text.length) {
        if (text[index] === "\\") index = Math.min(index + 2, text.length);
        else if (text[index++] === '"') { closed = true; break; }
      }
      if (!closed) throw new Error("Unclosed string.");
    } else if (text.startsWith("#\\", index)) {
      index += 2;
      if (index >= text.length) throw new Error("Incomplete character literal.");
      if (/[a-z]/i.test(text[index])) while (index < text.length && /[a-z]/i.test(text[index])) index++;
      else index++;
    } else if (char === "[") {
      index = text.indexOf("]", index + 1);
      if (index < 0) throw new Error("Unclosed range literal.");
      index++;
    } else if (char === "\\") {
      const dot = text.indexOf(".", index + 1);
      if (dot < 0) throw new Error("Incomplete lambda shorthand.");
      index = dot + 1;
      type = "prefix";
    } else if (text.startsWith("#(", index)) {
      index += 2;
      type = "open";
    } else if (char === "(") {
      index++;
      type = "open";
    } else if (char === ")" || char === "]") {
      index++;
      type = "close";
    } else if (char === "'" || char === "`" || char === "," || /^#d/i.test(text.slice(index, index + 2))) {
      index += char === "," && text[index + 1] === "@" ? 2 : char === "#" ? 2 : 1;
      type = "prefix";
    } else if (char === "#") {
      if (!/[botfx]/i.test(text[index + 1] ?? "")) throw new Error("Unsupported or incomplete reader dispatch.");
      index++;
      while (index < text.length && !stop(text[index])) index++;
    } else {
      index++;
      while (index < text.length && !stop(text[index])) index++;
    }
    tokens.push({ type, start, end: index, value: text.slice(start, index) });
  }
  let current = 0;
  function parse(depth = 0) {
    if (depth > 128) throw new Error("Nesting is too deep to format.");
    const token = tokens[current++];
    if (!token) throw new Error("Incomplete expression.");
    if (token.type === "close") throw new Error("Unexpected closing bracket.");
    if (token.type === "prefix") {
      const child = parse(depth + 1);
      return { ...token, child, end: child.end };
    }
    if (token.type !== "open") return token;
    const children = [];
    while (current < tokens.length && tokens[current].type !== "close") children.push(parse(depth + 1));
    const close = tokens[current++];
    if (!close || close.value !== ")") throw new Error("Unclosed or mismatched list.");
    return { ...token, children, end: close.end };
  }
  const nodes = [];
  while (current < tokens.length) nodes.push(parse());
  function hasComment(node) {
    let low = 0;
    let high = comments.length;
    while (low < high) {
      const mid = (low + high) >> 1;
      if (comments[mid].start < node.start) low = mid + 1;
      else high = mid;
    }
    return low < comments.length && comments[low].start < node.end;
  }
  const bodyForms = new Set(["define", "define-syntax", "lambda", "let", "let*", "letrec", "letrec*", "if", "cond", "case", "begin", "when", "unless"]);
  function flat(node) {
    if (node.type === "prefix") return node.value + flat(node.child);
    if (node.type !== "open") return node.value;
    return node.value + node.children.map(flat).join(" ") + ")";
  }
  function render(node, indent) {
    if (hasComment(node)) {
      const children = node.type === "prefix" ? [node.child] : node.children ?? [];
      let output = "";
      let position = node.start;
      for (const child of children) {
        output += text.slice(position, child.start) + render(child, indent + 2);
        position = child.end;
      }
      return output + text.slice(position, node.end);
    }
    if (node.type === "prefix") return node.value + render(node.child, indent + node.value.length);
    if (node.type !== "open") return node.value;
    const oneLine = flat(node);
    const head = node.children[0]?.value?.toLowerCase();
    const breakForm = bodyForms.has(head) && node.children.length > 2;
    if (!breakForm && !/[\r\n]/.test(oneLine) && indent + oneLine.length <= 80) return oneLine;
    if (!node.children.length) return node.value + ")";
    const firstLineCount = breakForm && !["cond", "begin"].includes(head) ? 2 : 1;
    const first = node.children.slice(0, firstLineCount).map(child => render(child, indent + node.value.length)).join(" ");
    const rest = node.children.slice(firstLineCount).map(child => `\n${" ".repeat(indent + 2)}${render(child, indent + 2)}`).join("");
    return node.value + first + rest + ")";
  }
  let result = "";
  let position = 0;
  for (const node of nodes) {
    result += text.slice(position, node.start) + render(node, 0);
    position = node.end;
  }
  return result + text.slice(position);
}

export function renameIdentifiers(text, oldName, newName) {
  const isIdentifier = name => {
    const tokens = analyzeScheme(name).tokens;
    return tokens.length === 1 && tokens[0].start === 0 && tokens[0].end === name.length
      && !tokens[0].type && !/[\s()[\]";'`,]/.test(name);
  };
  if (!isIdentifier(oldName) || !isIdentifier(newName))
    throw new Error("Names must be nonempty Scheme identifiers without delimiters.");
  const analysis = analyzeScheme(text);
  let result = "";
  let count = 0;
  for (const token of analysis.tokens) {
    const part = text.slice(token.start, token.end);
    if (part === oldName && token.type !== "string" && token.type !== "comment"
      && !token.type.startsWith("bracket-")) {
      result += newName;
      count++;
    } else result += part;
  }
  return { text: result, count };
}

export function parseCanvasResult(value) {
  if (!Array.isArray(value) || value[0] !== "canvas" || value.length < 3 || value.length > 259) return null;
  if (typeof value[1] !== "string" || typeof value[2] !== "string") return null;
  const width = Number(value[1]);
  const height = Number(value[2]);
  if (!Number.isInteger(width) || !Number.isInteger(height) || width < 1 || height < 1 || width > 2048 || height > 2048) return null;
  const commands = [];
  for (const item of value.slice(3)) {
    if (!Array.isArray(item)) return null;
    const [kind, ...args] = item;
    const arity = { line: 5, rect: 5, circle: 4, text: 4 }[kind];
    if (!arity || args.length !== arity) return null;
    const colorToken = args.at(-1);
    if (typeof colorToken !== "string" || !/^"#[0-9a-f]{6}"$/i.test(colorToken)) return null;
    const color = colorToken.slice(1, -1);
    if (args.some(arg => typeof arg !== "string")) return null;
    const numericCount = kind === "text" ? 2 : arity - 1;
    const numbers = args.slice(0, numericCount).map(Number);
    if (numbers.some(number => !Number.isFinite(number) || Math.abs(number) > 10000)) return null;
    if ((kind === "rect" && (numbers[2] < 0 || numbers[3] < 0)) || (kind === "circle" && numbers[2] < 0)) return null;
    let text;
    if (kind === "text") {
      try { text = JSON.parse(args[2]); } catch { return null; }
      if (typeof text !== "string" || text.length > 500) return null;
    }
    commands.push({ kind, numbers, color, text });
  }
  return { width, height, commands };
}

export function parseAnsi(text) {
  const segments = [];
  const pattern = /\x1b\[([0-9;]*)m/g;
  let foreground = null;
  let background = null;
  let bold = false;
  let start = 0;
  const color256 = value => {
    if (value < 16) return value < 8 ? 30 + value : 90 + value - 8;
    if (value >= 232) {
      const level = 8 + (value - 232) * 10;
      return `rgb(${level}, ${level}, ${level})`;
    }
    const color = value - 16;
    const channel = index => index === 0 ? 0 : 55 + index * 40;
    return `rgb(${channel(Math.floor(color / 36))}, ${channel(Math.floor(color / 6) % 6)}, ${channel(color % 6)})`;
  };
  for (const match of text.matchAll(pattern)) {
    if (match.index > start) segments.push({ text: text.slice(start, match.index), foreground, background, bold });
    const codes = (match[1] || "0").split(";").map(Number);
    for (let index = 0; index < codes.length; index++) {
      const code = codes[index];
      if (code === 0) { foreground = null; background = null; bold = false; }
      else if (code === 1) bold = true;
      else if (code === 22) bold = false;
      else if (code === 39) foreground = null;
      else if (code === 49) background = null;
      else if ((code >= 30 && code <= 37) || (code >= 90 && code <= 97)) foreground = code;
      else if ((code >= 40 && code <= 47) || (code >= 100 && code <= 107)) background = code - 10;
      else if ((code === 38 || code === 48) && codes[index + 1] === 5 && codes[index + 2] >= 0 && codes[index + 2] <= 255) {
        const color = color256(codes[index + 2]);
        if (code === 38) foreground = color; else background = color;
        index += 2;
      } else if ((code === 38 || code === 48) && codes[index + 1] === 2
        && codes.slice(index + 2, index + 5).length === 3
        && codes.slice(index + 2, index + 5).every(value => value >= 0 && value <= 255)) {
        const color = `rgb(${codes[index + 2]}, ${codes[index + 3]}, ${codes[index + 4]})`;
        if (code === 38) foreground = color; else background = color;
        index += 4;
      }
    }
    start = match.index + match[0].length;
  }
  if (start < text.length) segments.push({ text: text.slice(start), foreground, background, bold });
  return segments;
}

export function createEditorHistory(initialText = "") {
  const maxBytes = 5_000_000;
  const snapshots = [{ text: initialText, start: 0, end: 0 }];
  let index = 0;
  return {
    record(text, start, end) {
      if (snapshots[index].text === text) return;
      snapshots.splice(index + 1);
      snapshots.push({ text, start, end });
      index = snapshots.length - 1;
      let size = snapshots.reduce((sum, snapshot) => sum + snapshot.text.length * 2, 0);
      while (snapshots.length > 1 && (snapshots.length > 100 || size > maxBytes)) {
        size -= snapshots.shift().text.length * 2;
        index--;
      }
    },
    undo() { return index > 0 ? snapshots[--index] : null; },
    redo() { return index + 1 < snapshots.length ? snapshots[++index] : null; },
  };
}
import { analyzeScheme } from "./editor.mjs";

