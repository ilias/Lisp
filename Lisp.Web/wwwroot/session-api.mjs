export async function postJson(url, body) {
  const response = await fetch(url, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`HTTP ${response.status}`);
  return response.json();
}

export async function ensureSession(sessionId) {
  return postJson("/api/session", { sessionId });
}

export function createSessionEnsurer({ getSessionId, saveSession, onExpired }) {
  let pending = null;
  return function ensureCurrentSession() {
    if (!pending) {
      const previousId = getSessionId();
      pending = ensureSession(previousId).then(session => {
        if (getSessionId() === previousId) {
          saveSession(session.sessionId);
          if (previousId && previousId !== session.sessionId) onExpired();
        }
        return getSessionId();
      }).finally(() => { pending = null; });
    }
    return pending;
  };
}
