import { strict as assert } from "node:assert";
import { test } from "node:test";
import { analyzeScheme, bracketAtCaret } from "../Lisp.Web/wwwroot/editor.mjs";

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

test("classifies common syntax while keeping partial input intact", () => {
  const text = '(define n #x2a) ; comment\n(display "unfinished';
  const analysis = analyzeScheme(text);
  assert.equal(analysis.tokens.map(token => text.slice(token.start, token.end)).join(""), text);
  assert.equal(analysis.tokens.find(token => text.slice(token.start, token.end) === "define").type, "keyword");
  assert.equal(analysis.tokens.find(token => text.slice(token.start, token.end) === "#x2a").type, "literal");
  assert.equal(analysis.tokens.at(-1).type, "string");
});
