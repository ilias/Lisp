export const completions = [
  "define", "lambda", "let", "let*", "letrec", "if", "cond", "case", "begin",
  "set!", "and", "or", "quote", "map", "filter", "fold-right",
  "cons", "car", "cdr", "list", "length", "append", "reverse", "null?",
  "pair?", "number?", "string?", "display", "newline", "apply", "call/cc",
];

const symbolExamples = {
  "!": "(! 5)",
  "!f": "(!f 5)",
  "set-of": "(set-of x (x in '(1 2 3 4)) (even? x))",
  "if": "(if condition\n    consequent\n    alternative)",
  "define": "(define (name x)\n  body)",
  "lambda": "(lambda (x)\n  body)",
  "let": "(let ((name value))\n  body)",
  "let*": "(let* ((name value))\n  body)",
  "cond": "(cond (condition result)\n      (else alternative))",
  "set!": "(set! name value)",
  "when": "(when condition\n  expression)",
  "unless": "(unless condition\n  expression)",
  "map": "(map (lambda (x) x) '(1 2 3))",
  "filter": "(filter even? '(1 2 3 4))",
  "fold-right": "(fold-right + 0 '(1 2 3))",
  "car": "(car '(a b c))",
  "cdr": "(cdr '(a b c))",
  "cons": "(cons 'a '(b c))",
  "list": "(list 1 2 3)",
};

export function symbolAt(text, offset) {
  const delimiter = character => character === undefined || /[\s()[\]{}"'`,;#]/.test(character);
  let position = Math.max(0, Math.min(offset, text.length));
  if (delimiter(text[position])) {
    if (position === 0 || delimiter(text[position - 1])) return null;
    position--;
  }
  let start = position;
  let end = position + 1;
  while (start > 0 && !delimiter(text[start - 1])) start--;
  while (end < text.length && !delimiter(text[end])) end++;
  return text.slice(start, end);
}

export function symbolExample(name) {
  return Object.hasOwn(symbolExamples, name) ? symbolExamples[name] : null;
}

export function exampleInsertion(text, offset, name, example) {
  const lineStart = offset === 0 ? 0 : text.lastIndexOf("\n", offset - 1) + 1;
  const nextLine = text.indexOf("\n", offset);
  let lineEnd = nextLine < 0 ? text.length : nextLine;
  const newline = text.includes("\r\n") ? "\r\n" : "\n";
  if (lineEnd > lineStart && text[lineEnd - 1] === "\r") lineEnd--;
  const line = text.slice(lineStart, lineEnd);
  const indent = /^\s*/.exec(line)[0];
  const snippet = example.replace(/\n/g, `${newline}${indent}`);
  const standalone = [name, `(${name}`, `(${name})`].includes(line.trim());
  return standalone
    ? { start: lineStart + indent.length, end: lineEnd, text: snippet }
    : { start: lineEnd, end: lineEnd, text: `${newline}${indent}${snippet}` };
}

export function shortcutFromEvent(event) {
  if (event.isComposing || event.getModifierState?.("AltGraph")
    || ["Control", "Meta", "Alt", "Shift", "Dead", "Unidentified"].includes(event.key)) return null;
  const modifiers = [];
  if (event.ctrlKey) modifiers.push("ctrl");
  if (event.metaKey) modifiers.push("meta");
  if (event.altKey) modifiers.push("alt");
  if (event.shiftKey) modifiers.push("shift");
  if (!event.ctrlKey && !event.metaKey && !event.altKey
    && !(event.shiftKey && event.key.length > 1)
    && !/^F(?:[1-9]|1\d|2[0-4])$/.test(event.key))
    return null;
  return [...modifiers, encodeURIComponent(event.key.toLowerCase())].join("+");
}

export function validShortcut(binding) {
  if (binding === "") return true;
  if (typeof binding !== "string" || binding.length > 120) return false;
  const parts = binding.split("+");
  const encoded = parts.pop();
  const order = ["mod", "ctrl", "meta", "alt", "shift"];
  if (!encoded || new Set(parts).size !== parts.length
    || parts.some((part, index) => !order.includes(part) || (index > 0 && order.indexOf(parts[index - 1]) >= order.indexOf(part)))
    || (parts.includes("mod") && (parts.includes("ctrl") || parts.includes("meta")))) return false;
  try {
    const key = decodeURIComponent(encoded);
    return key.length > 0 && key.length <= 40 && encodeURIComponent(key) === encoded
      && (parts.some(part => ["mod", "ctrl", "meta", "alt"].includes(part))
        || (parts.includes("shift") && key.length > 1) || /^f(?:[1-9]|1\d|2[0-4])$/.test(key));
  } catch (error) {
    if (error instanceof URIError) return false;
    throw error;
  }
}

export function shortcutMatches(binding, event) {
  if (!binding || !validShortcut(binding)) return false;
  const actual = shortcutFromEvent(event);
  if (!actual) return false;
  if (!binding.startsWith("mod+")) return binding === actual;
  return actual === binding.replace("mod+", "ctrl+") || actual === binding.replace("mod+", "meta+");
}

export function shortcutsConflict(first, second) {
  if (!first || !second) return false;
  const variants = binding => binding.startsWith("mod+")
    ? [binding.replace("mod+", "ctrl+"), binding.replace("mod+", "meta+")] : [binding];
  return variants(first).some(binding => variants(second).includes(binding));
}

export function formatShortcut(binding) {
  if (!binding) return "None";
  const parts = binding.split("+");
  const key = decodeURIComponent(parts.pop());
  const labels = { mod: "Ctrl/⌘", ctrl: "Ctrl", meta: "⌘", alt: "Alt", shift: "Shift" };
  return [...parts.map(part => labels[part]), key === " " ? "Space" : key.length === 1 ? key.toUpperCase() : key].join(" + ");
}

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

export function completionMatches(text, caret, words = completions, usage = new Map()) {
  const inside = analyzeScheme(text).tokens.some(token =>
    (token.type === "string" || token.type === "comment") && token.start < caret && caret <= token.end);
  if (inside) return [];
  const prefix = /[^\s()[\]";'`,]*$/.exec(text.slice(0, caret))[0];
  if (!prefix) return [];
  const query = prefix.toLowerCase();
  const subsequence = word => {
    let index = 0;
    for (const character of word.toLowerCase()) {
      if (character === query[index]) index++;
    }
    return index === query.length;
  };
  return words.filter(word => word !== prefix && subsequence(word))
    .sort((left, right) => {
      const leftPrefix = left.toLowerCase().startsWith(query);
      const rightPrefix = right.toLowerCase().startsWith(query);
      return Number(rightPrefix) - Number(leftPrefix)
        || (usage.get(right) ?? 0) - (usage.get(left) ?? 0) || left.localeCompare(right);
    });
}

export function newlineIndent(text, caret) {
  const lineStart = Math.max(text.lastIndexOf("\n", caret - 1), text.lastIndexOf("\r", caret - 1)) + 1;
  const currentIndent = /^[ \t]*/.exec(text.slice(lineStart, caret))[0];
  const analysis = analyzeScheme(text);
  const inLiteral = analysis.tokens.some(token => {
    if ((token.type !== "comment" && token.type !== "string") || caret < token.start) return false;
    if (caret < token.end) return true;
    if (caret !== token.end || caret !== text.length) return false;
    const literal = text.slice(token.start, token.end);
    if (token.type === "comment") {
      if (!literal.startsWith("#|")) return true;
      let depth = 0;
      for (let index = 0; index < literal.length - 1; index++) {
        const pair = literal.slice(index, index + 2);
        if (pair === "#|") { depth++; index++; }
        else if (pair === "|#") { depth--; index++; }
      }
      return depth > 0;
    }
    if (literal.length < 2 || !literal.endsWith('"')) return true;
    let slashes = 0;
    for (let index = literal.length - 2; index > 0 && literal[index] === "\\"; index--) slashes++;
    return slashes % 2 !== 0;
  });
  if (inLiteral) return currentIndent;
  const opening = analysis.tokens.filter(token => {
    const character = text[token.start];
    const match = analysis.brackets.get(token.start);
    return token.start < caret && "([{".includes(character) && (match === null || match >= caret);
  }).at(-1);
  if (!opening) return currentIndent;
  const openingLineStart = Math.max(text.lastIndexOf("\n", opening.start - 1), text.lastIndexOf("\r", opening.start - 1)) + 1;
  const openingIndent = /^[ \t]*/.exec(text.slice(openingLineStart, opening.start))[0] + "  ";
  return openingIndent.length > currentIndent.length ? openingIndent : currentIndent;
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

const maxImportedDataLength = 1_000_000;
const maxDataNodes = 20_000;
const jsonNumberTag = "__lisp_json_number__";
const jsonNumberSymbol = Symbol("json-number");
const schemeJsonNumberPattern = /^-?(?:0|[1-9]\d*)(?:\.\d*)?(?:[eE][+-]?\d+)?$/;
const maxJsonNumberDigits = 4096;

function quoteSchemeString(value) {
  let result = '"';
  for (const character of value) {
    switch (character) {
      case "\\": result += "\\\\"; break;
      case '"': result += '\\"'; break;
      case "\n": result += "\\n"; break;
      case "\r": result += "\\r"; break;
      case "\t": result += "\\t"; break;
      case "\0": result += "\\0"; break;
      case "\x07": result += "\\a"; break;
      case "\b": result += "\\b"; break;
      default: {
        const codePoint = character.codePointAt(0);
        result += codePoint < 32 || codePoint === 127
          ? `\\x${codePoint.toString(16)};`
          : character;
      }
    }
  }
  return `${result}"`;
}

function replaceJsonNumbers(text, marker) {
  let result = "";
  let inString = false;
  let escaped = false;
  const numberPattern = /-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?/y;
  for (let index = 0; index < text.length; index++) {
    const character = text[index];
    if (inString) {
      result += character;
      if (escaped) escaped = false;
      else if (character === "\\") escaped = true;
      else if (character === '"') inString = false;
      continue;
    }
    if (character === '"') {
      inString = true;
      result += character;
      continue;
    }
    if (character === "-" || /[0-9]/.test(character)) {
      numberPattern.lastIndex = index;
      const number = numberPattern.exec(text);
      if (number) {
        result += `{"${marker}":${JSON.stringify(number[0])}}`;
        index += number[0].length - 1;
        continue;
      }
    }
    result += character;
  }
  return result;
}

function jsonNumberToScheme(value) {
  const match = /^(-?)(\d+)(?:\.(\d+))?(?:[eE]([+-]?\d+))?$/.exec(value);
  if (!match) throw new TypeError("Invalid JSON number.");
  const [, sign, integer, fraction = "", exponentText = "0"] = match;
  if (integer.length + fraction.length > maxJsonNumberDigits) {
    throw new RangeError("A JSON number exceeds the 4,096-digit import limit.");
  }
  const exponent = Number(exponentText);
  const scale = fraction.length - exponent;
  if (!Number.isSafeInteger(exponent) || Math.abs(scale) > maxJsonNumberDigits) {
    throw new RangeError("A JSON number exponent exceeds the import limit.");
  }
  let numerator = BigInt(`${integer}${fraction}`);
  if (sign === "-") numerator = -numerator;
  if (numerator === 0n && sign === "-") return "-0.";
  if (scale < 0) return (numerator * 10n ** BigInt(-scale)).toString();
  if (scale === 0) return numerator.toString();
  let denominator = 10n ** BigInt(scale);
  const gcd = (left, right) => right === 0n ? left : gcd(right, left % right);
  const divisor = gcd(numerator < 0n ? -numerator : numerator, denominator);
  numerator /= divisor;
  denominator /= divisor;
  return denominator === 1n ? numerator.toString() : `${numerator}/${denominator}`;
}

function jsonValueToScheme(value, marker, state, depth = 0) {
  if (depth > 64 || ++state.nodes > maxDataNodes) throw new RangeError("JSON data is too complex to import.");
  if (value === null) return "json-null";
  if (typeof value === "boolean") return value ? "#t" : "#f";
  if (typeof value === "string") return quoteSchemeString(value);
  if (Array.isArray(value)) {
    return `(json-array${value.map(item => ` ${jsonValueToScheme(item, marker, state, depth + 1)}`).join("")})`;
  }
  if (typeof value !== "object") throw new TypeError("Unsupported JSON value.");
  if (typeof value[jsonNumberSymbol] === "string") {
    return jsonNumberToScheme(value[jsonNumberSymbol]);
  }
  const entries = Object.entries(value);
  return `(json-object${entries.map(([key, item]) =>
    ` (${quoteSchemeString(key)} ${jsonValueToScheme(item, marker, state, depth + 1)})`).join("")})`;
}

function parseCsv(text) {
  const rows = [];
  let row = [];
  let field = "";
  let inQuotes = false;
  let afterQuote = false;
  let fieldStart = true;
  let recordStarted = false;
  let cellCount = 0;
  const pushField = () => {
    if (field.length > 65_536) throw new RangeError("A CSV field exceeds the 65,536-character limit.");
    row.push(field);
    field = "";
    fieldStart = true;
    afterQuote = false;
    recordStarted = false;
    if (++cellCount > maxDataNodes) throw new RangeError("CSV data contains too many cells.");
  };
  const pushRow = () => {
    pushField();
    rows.push(row);
    row = [];
    if (rows.length > 10_000) throw new RangeError("CSV data contains too many rows.");
  };

  for (let index = 0; index < text.length; index++) {
    const character = text[index];
    if (inQuotes) {
      if (character === '"') {
        if (text[index + 1] === '"') {
          field += '"';
          index++;
        } else {
          inQuotes = false;
          afterQuote = true;
        }
      } else if (character === "\r" && text[index + 1] === "\n") {
        field += "\r\n";
        index++;
      } else {
        field += character;
      }
      continue;
    }
    if (afterQuote) {
      if (character === ",") {
        row.push(field);
        field = "";
        fieldStart = true;
        afterQuote = false;
        recordStarted = true;
        if (++cellCount > maxDataNodes) throw new RangeError("CSV data contains too many cells.");
      } else if (character === "\r" || character === "\n") {
        pushRow();
        if (character === "\r" && text[index + 1] === "\n") index++;
      } else {
        throw new SyntaxError("Unexpected character after a quoted CSV field.");
      }
      continue;
    }
    if (fieldStart && character === '"') {
      inQuotes = true;
      fieldStart = false;
      recordStarted = true;
    } else if (character === ",") {
      row.push(field);
      field = "";
      fieldStart = true;
      recordStarted = true;
      if (++cellCount > maxDataNodes) throw new RangeError("CSV data contains too many cells.");
    } else if (character === "\r" || character === "\n") {
      pushRow();
      if (character === "\r" && text[index + 1] === "\n") index++;
    } else if (character === '"') {
      throw new SyntaxError("A quote in an unquoted CSV field is invalid.");
    } else {
      field += character;
      fieldStart = false;
      recordStarted = true;
    }
  }
  if (inQuotes) throw new SyntaxError("Unclosed quoted CSV field.");
  if (recordStarted || row.length || field.length || afterQuote) pushRow();
  return rows;
}

export function importDataAsScheme(text, format) {
  if (typeof text !== "string" || text.length > maxImportedDataLength) {
    throw new RangeError("Import data must be text no larger than 1 MB.");
  }
  if (format === "json") {
    let marker = jsonNumberTag;
    while (text.includes(marker)) marker += "_";
    const parsed = JSON.parse(replaceJsonNumbers(text, marker), (_key, value) => {
      if (value && typeof value === "object" && !Array.isArray(value)
        && Object.keys(value).length === 1 && typeof value[marker] === "string") {
        return { [jsonNumberSymbol]: value[marker] };
      }
      return value;
    });
    const result = `'${jsonValueToScheme(parsed, jsonNumberTag, { nodes: 0 })}`;
    if (result.length > 8_000_000) throw new RangeError("Converted Scheme data is too large.");
    return result;
  }
  if (format === "csv") {
    const rows = parseCsv(text);
    const result = `'(${rows.map(row => `(${row.map(quoteSchemeString).join(" ")})`).join(" ")})`;
    if (result.length > 8_000_000) throw new RangeError("Converted Scheme data is too large.");
    return result;
  }
  throw new TypeError("Choose a JSON or CSV file.");
}

function schemeStringValue(token) {
  if (typeof token !== "string" || token[0] !== '"' || token.at(-1) !== '"') {
    throw new TypeError("Only Scheme strings can be converted to text.");
  }
  let result = "";
  for (let index = 1; index < token.length - 1; index++) {
    const character = token[index];
    if (character !== "\\") {
      result += character;
      continue;
    }
    const escaped = token[++index];
    switch (escaped) {
      case "n": result += "\n"; break;
      case "r": result += "\r"; break;
      case "t": result += "\t"; break;
      case "a": result += "\a"; break;
      case "b": result += "\b"; break;
      case "0": result += "\0"; break;
      case '"': result += '"'; break;
      case "\\": result += "\\"; break;
      case "x": {
        const end = token.indexOf(";", index + 1);
        const digits = token.slice(index + 1, end);
        if (end < 0 || !/^[0-9a-f]+$/i.test(digits)) throw new TypeError("Invalid Scheme string escape.");
        const codePoint = Number.parseInt(digits, 16);
        if (codePoint > 0x10ffff) throw new TypeError("Invalid Scheme string code point.");
        result += String.fromCodePoint(codePoint);
        index = end;
        break;
      }
      default:
        if (escaped === undefined) throw new TypeError("Invalid Scheme string escape.");
        result += escaped;
    }
  }
  return result;
}

function rationalToJson(value) {
  const match = /^(-?\d+)\/(\d+)$/.exec(value);
  if (!match || value.length > maxJsonNumberDigits * 2) {
    throw new TypeError("This Scheme rational is too large to export as JSON.");
  }
  let numerator = BigInt(match[1]);
  let denominator = BigInt(match[2]);
  if (denominator === 0n) throw new TypeError("A zero-denominator rational cannot be exported.");
  let twos = 0;
  let fives = 0;
  while (denominator % 2n === 0n) {
    denominator /= 2n;
    twos++;
  }
  while (denominator % 5n === 0n) {
    denominator /= 5n;
    fives++;
  }
  if (denominator !== 1n) throw new TypeError("A repeating Scheme rational cannot be represented losslessly in JSON.");
  const scale = Math.max(twos, fives);
  const scaled = numerator * 2n ** BigInt(scale - twos) * 5n ** BigInt(scale - fives);
  const negative = scaled < 0n;
  const digits = (negative ? -scaled : scaled).toString().padStart(scale + 1, "0");
  const integer = scale ? digits.slice(0, -scale) : digits;
  const fraction = scale ? digits.slice(-scale).replace(/0+$/, "") : "";
  return `${negative ? "-" : ""}${integer}${fraction ? `.${fraction}` : ""}`;
}

export function exportSchemeResultAsJson(value) {
  const state = { nodes: 0 };
  function serialize(item, depth = 0) {
    if (depth > 64 || ++state.nodes > maxDataNodes) throw new RangeError("Scheme data is too complex to export.");
    if (typeof item === "string") {
      if (item === "json-null") return "null";
      if (item.startsWith('"')) return JSON.stringify(schemeStringValue(item));
      if (item === "#t") return "true";
      if (item === "#f") return "false";
      if (/^-?\d+\/\d+$/.test(item)) return rationalToJson(item);
      if (schemeJsonNumberPattern.test(item)) return item.endsWith(".") ? `${item}0` : item;
      throw new TypeError(`Cannot export Scheme symbol or number ${item} as JSON.`);
    }
    if (!Array.isArray(item)) throw new TypeError("Only lists and JSON-compatible values can be exported.");
    if (item[0] === "json-array") {
      return `[${item.slice(1).map(child => serialize(child, depth + 1)).join(",")}]`;
    }
    if (item[0] === "json-object") {
      const keys = new Set();
      const members = item.slice(1).map(entry => {
        if (!Array.isArray(entry) || entry.length !== 2) throw new TypeError("A json-object entry must contain a key and value.");
        const key = schemeStringValue(entry[0]);
        if (keys.has(key)) throw new TypeError(`Duplicate JSON object key: ${key}`);
        keys.add(key);
        return `${JSON.stringify(key)}:${serialize(entry[1], depth + 1)}`;
      });
      return `{${members.join(",")}}`;
    }
    return `[${item.map(child => serialize(child, depth + 1)).join(",")}]`;
  }
  return serialize(value, 0);
}

export function exportSchemeTableAsCsv(value) {
  if (!isTable(value)) throw new TypeError("CSV export requires a non-empty rectangular list of Scheme strings.");
  const rows = value.map(row => row.map(cell => {
    const text = schemeStringValue(cell);
    return /[",\r\n]/.test(text) ? `"${text.replaceAll('"', '""')}"` : text;
  }).join(","));
  return rows.join("\r\n");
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
    const indent = Math.max(0, depth - (/^[)\]}]/.test(trimmed) ? 1 : 0));
    if (indent > 256) throw new Error("Nesting is too deep to format.");
    const formatted = insideLiteral || !trimmed ? line : "  ".repeat(indent) + trimmed;
    while (tokenIndex < analysis.tokens.length && analysis.tokens[tokenIndex].start < lineEnd) {
      const current = analysis.tokens[tokenIndex];
      if (current.type.startsWith("bracket-")) {
        const char = text[current.start];
        depth = Math.max(0, depth + ("([{".includes(char) ? 1 : -1));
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
  const stop = char => char === undefined || /[\s()[\]{}#,'"]/.test(char);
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
    } else if (char === "(" || char === "{") {
      index++;
      type = "open";
    } else if (char === ")" || char === "]" || char === "}") {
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
    if (!close || close.value !== (token.value === "{" ? "}" : ")")) throw new Error("Unclosed or mismatched list.");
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
    return node.value + node.children.map(flat).join(" ") + (node.value === "{" ? "}" : ")");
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
    if (!node.children.length) return node.value + (node.value === "{" ? "}" : ")");
    const firstLineCount = breakForm && !["cond", "begin"].includes(head) ? 2 : 1;
    const first = node.children.slice(0, firstLineCount).map(child => render(child, indent + node.value.length)).join(" ");
    const rest = node.children.slice(firstLineCount).map(child => `\n${" ".repeat(indent + 2)}${render(child, indent + 2)}`).join("");
    return node.value + first + rest + (node.value === "{" ? "}" : ")");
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
      && !tokens[0].type && !/[\s()[\]{}";'`,]/.test(name);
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

