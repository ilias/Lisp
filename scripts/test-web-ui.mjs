import { strict as assert } from "node:assert";
import { test } from "node:test";
import { showConfirm, showPrompt } from "../Lisp.Web/wwwroot/ui.mjs";
import { createSessionEnsurer } from "../Lisp.Web/wwwroot/session-api.mjs";

test("language tools renew an expired session and share concurrent requests", async () => {
  const previousFetch = globalThis.fetch;
  let sessionId = "expired";
  let requests = 0;
  let expired = 0;
  globalThis.fetch = async (url, options) => {
    requests++;
    assert.equal(url, "/api/session");
    assert.equal(JSON.parse(options.body).sessionId, "expired");
    return { ok: true, json: async () => ({ sessionId: "fresh" }) };
  };
  try {
    const ensure = createSessionEnsurer({
      getSessionId: () => sessionId,
      saveSession: id => { sessionId = id; },
      onExpired: () => { expired++; },
    });
    assert.deepEqual(await Promise.all([ensure(), ensure()]), ["fresh", "fresh"]);
    assert.equal(requests, 1);
    assert.equal(expired, 1);
  } finally {
    globalThis.fetch = previousFetch;
  }
});

class Element extends EventTarget {
  classList = { toggle() {} };
  textContent = "";
  value = "";
  focus() {}
  select() {}
}

class Dialog extends Element {
  open = false;
  showModal() { this.open = true; }
  close() { this.open = false; }
}

function installDocument(prefix) {
  const elements = new Map();
  for (const suffix of ["title", "message", "confirm", "cancel", "input", "label"])
    elements.set(`${prefix}-dialog-${suffix}`, new Element());
  const dialog = new Dialog();
  elements.set(`${prefix}-dialog`, dialog);
  const previous = globalThis.document;
  globalThis.document = { getElementById: id => elements.get(id) };
  return { dialog, elements, restore() { globalThis.document = previous; } };
}

test("Escape cancels confirmation and removes its handlers", async () => {
  const dom = installDocument("confirm");
  try {
    const result = showConfirm("Discard changes?");
    assert.equal(dom.dialog.open, true);
    const event = new Event("keydown", { cancelable: true });
    Object.defineProperty(event, "key", { value: "Escape" });
    dom.dialog.dispatchEvent(event);
    assert.equal(await result, false);
    assert.equal(dom.dialog.open, false);
    assert.equal(event.defaultPrevented, true);
    const next = new Event("keydown", { cancelable: true });
    Object.defineProperty(next, "key", { value: "Escape" });
    dom.dialog.dispatchEvent(next);
    assert.equal(next.defaultPrevented, false);
  } finally {
    dom.restore();
  }
});

test("prompt returns the entered value on confirmation", async () => {
  const dom = installDocument("prompt");
  try {
    const result = showPrompt("Name this tab", { value: "Original" });
    dom.elements.get("prompt-dialog-input").value = "Renamed";
    dom.elements.get("prompt-dialog-confirm").dispatchEvent(new Event("click"));
    assert.equal(await result, "Renamed");
    assert.equal(dom.dialog.open, false);
  } finally {
    dom.restore();
  }
});
