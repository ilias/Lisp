export function createConnectionMonitor({
  getSessionId,
  onDisconnected,
  onReconnected,
  intervalMs = 5000,
} = {}) {
  let connected = true;
  let timer = null;

  async function check() {
    const controller = new AbortController();
    const timeout = window.setTimeout(() => controller.abort(), 2500);
    try {
      const response = await fetch("/api/health", { cache: "no-store", signal: controller.signal });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
      await response.json();
      if (!connected) {
        connected = true;
        onReconnected?.(getSessionId());
      }
    } catch (error) {
      if (connected) {
        connected = false;
        onDisconnected?.(error);
      }
    } finally {
      window.clearTimeout(timeout);
    }
  }

  return {
    checkNow: check,
    start() {
      if (timer) return;
      check();
      timer = window.setInterval(check, intervalMs);
    },
    stop() {
      if (!timer) return;
      window.clearInterval(timer);
      timer = null;
    },
    get connected() {
      return connected;
    },
  };
}
