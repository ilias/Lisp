import { strict as assert } from "node:assert";
import { readFile } from "node:fs/promises";
import { test } from "node:test";
import { runInNewContext } from "node:vm";

const source = await readFile(new URL("../Lisp.Web/wwwroot/service-worker.js", import.meta.url), "utf8");

function worker(fetch) {
  const handlers = new Map();
  const stored = new Map();
  let precached = [];
  const cache = {
    async addAll(urls) { precached = Array.from(urls); },
    async match(key) { return stored.get(typeof key === "string" ? key : key.url); },
    async put(key, value) { stored.set(typeof key === "string" ? key : key.url, value); },
  };
  const self = {
    registration: { scope: "http://localhost:5000/" },
    clients: { async claim() {} },
    addEventListener(name, handler) { handlers.set(name, handler); },
  };
  const caches = { async open() { return cache; }, async keys() { return []; } };
  runInNewContext(source, { self, caches, fetch, URL, console });
  return { handlers, stored, get precached() { return precached; } };
}

test("offline shell caches static assets but never intercepts session APIs", async () => {
  const instance = worker(async () => { throw new Error("offline"); });
  let installed;
  instance.handlers.get("install")({ waitUntil(promise) { installed = promise; } });
  await installed;
  assert.ok(instance.precached.includes("http://localhost:5000/"));
  assert.ok(instance.precached.includes("http://localhost:5000/icon-192.png"));
  assert.ok(instance.precached.includes("http://localhost:5000/workspace.mjs?v=5"));
  assert.ok(instance.precached.includes("http://localhost:5000/editor.mjs?v=7"));
  assert.ok(instance.precached.includes("http://localhost:5000/app.css?v=10"));
  assert.ok(instance.precached.includes("http://localhost:5000/session-api.mjs?v=3"));
  assert.ok(instance.precached.includes("http://localhost:5000/app.mjs?v=10"));
  assert.ok(instance.precached.includes("http://localhost:5000/primary-editor.mjs"));
  assert.ok(instance.precached.includes("http://localhost:5000/vendor/editor.js?v=2"));
  assert.ok(instance.precached.includes("http://localhost:5000/vendor/editor.css?v=2"));
  assert.ok(instance.precached.every(url => !new URL(url).pathname.startsWith("/api/")));

  let intercepted = false;
  for (const method of ["GET", "POST"]) {
    instance.handlers.get("fetch")({
      request: { method, mode: "cors", url: "http://localhost:5000/api/session" },
      respondWith() { intercepted = true; },
    });
  }
  assert.equal(intercepted, false);
});

test("offline navigation returns the cached shell, and fails if it is missing", async () => {
  const instance = worker(async () => { throw new Error("offline"); });
  const request = { method: "GET", mode: "navigate", url: "http://localhost:5000/" };
  const shell = { text: "cached shell" };
  instance.stored.set(request.url, shell);
  let response;
  instance.handlers.get("fetch")({ request, respondWith(promise) { response = promise; } });
  assert.equal(await response, shell);
  instance.stored.clear();
  instance.handlers.get("fetch")({ request, respondWith(promise) { response = promise; } });
  await assert.rejects(response, /offline/);
});

test("online shell requests refresh the cached copy without caching errors", async () => {
  let response = { ok: true, clone() { return { text: "new shell" }; } };
  const instance = worker(async (_request, options) => {
    assert.equal(options.cache, "no-cache");
    return response;
  });
  const request = { method: "GET", mode: "navigate", url: "http://localhost:5000/" };
  instance.stored.set(request.url, { text: "old shell" });
  let result;
  instance.handlers.get("fetch")({ request, respondWith(promise) { result = promise; } });
  assert.equal(await result, response);
  assert.equal(instance.stored.get(request.url).text, "new shell");

  response = { ok: false, status: 500 };
  instance.handlers.get("fetch")({ request, respondWith(promise) { result = promise; } });
  assert.equal(await result, response);
  assert.equal(instance.stored.get(request.url).text, "new shell");
});
