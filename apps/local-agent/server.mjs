import fs from "node:fs";
import http from "node:http";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { WindowsProcessMonitor } from "./process-monitor.mjs";
import { FocusForgeStore, isSystemProtectedPath, parseBlocklistDomains } from "./store.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const DEFAULT_UI_DIST = path.resolve(__dirname, "../desktop-ui/dist");
const ADULT_SOURCE = "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn-only/hosts";

const MIME_TYPES = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".svg": "image/svg+xml",
  ".png": "image/png",
  ".ico": "image/x-icon",
};

function isAllowedOrigin(origin) {
  if (!origin) return true;
  return origin.startsWith("http://127.0.0.1:")
    || origin.startsWith("http://localhost:")
    || origin.startsWith("chrome-extension://")
    || origin.startsWith("extension://");
}

async function readJsonBody(req, limitBytes = 64 * 1024) {
  const chunks = [];
  let total = 0;
  for await (const chunk of req) {
    total += chunk.length;
    if (total > limitBytes) throw new Error("Request body exceeds 64 KiB limit.");
    chunks.push(chunk);
  }
  const text = Buffer.concat(chunks).toString("utf8").trim();
  return text ? JSON.parse(text) : {};
}

function sendJson(res, statusCode, body, origin) {
  const headers = {
    "Content-Type": "application/json; charset=utf-8",
    "Cache-Control": "no-store",
  };
  if (origin && isAllowedOrigin(origin)) {
    headers["Access-Control-Allow-Origin"] = origin;
    headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
    headers["Access-Control-Allow-Headers"] = "Content-Type";
  }
  res.writeHead(statusCode, headers);
  res.end(JSON.stringify(body));
}

export function createAgentServer(options = {}) {
  const dataDir = options.dataDirectory
    ?? process.env.FocusForge__DataDirectory
    ?? path.join(process.env.LOCALAPPDATA || process.cwd(), "FocusForge");
  const uiDistDir = options.uiDistDir ?? DEFAULT_UI_DIST;
  const store = new FocusForgeStore(dataDir);
  const monitor = options.disableProcessMonitor ? null : new WindowsProcessMonitor();

  const startedAtUtc = new Date().toISOString();
  let lastPolicyRefreshUtc = new Date().toISOString();
  let lastProcessScanUtc = new Date(0).toISOString();
  let blockedAttemptsSinceStart = 0;
  let lastError = null;
  let cachedApps = [];
  let pendingForegroundSeconds = new Map();
  let usageTicks = 0;
  let scanRunning = false;
  let onStopCallback = options.onStop ?? null;

  async function scanProcessesTick() {
    if (!monitor || scanRunning) return;
    scanRunning = true;
    try {
      const { foreground, processes } = await monitor.scan();
      const snapshot = store.loadSnapshot();
      lastPolicyRefreshUtc = new Date().toISOString();
      const dedup = new Map();

      for (const proc of processes) {
        if (!proc?.executablePath || proc.pid === process.pid) continue;
        if (!isSystemProtectedPath(proc.executablePath)) {
          const key = proc.executablePath.toLowerCase();
          if (!dedup.has(key)) dedup.set(key, { name: proc.name, executablePath: proc.executablePath });
        }
        const decision = store.decideApplication(proc.executablePath, snapshot);
        if (decision.action === "block") {
          const killed = await monitor.killExact(proc);
          if (killed) {
            blockedAttemptsSinceStart += 1;
            store.recordBlockedAttempt("application", proc.executablePath, decision.ruleId);
          }
        }
      }

      cachedApps = [...dedup.values()]
        .sort((a, b) => a.name.localeCompare(b.name) || a.executablePath.localeCompare(b.executablePath))
        .slice(0, 200);

      if (foreground && !isSystemProtectedPath(foreground)) {
        pendingForegroundSeconds.set(foreground, (pendingForegroundSeconds.get(foreground) ?? 0) + 2);
      }
      usageTicks += 1;
      if (usageTicks >= 15) {
        usageTicks = 0;
        for (const [exe, secs] of pendingForegroundSeconds.entries()) {
          store.recordProcessUsage(exe, Math.min(secs, 300));
        }
        pendingForegroundSeconds.clear();
      }
      lastProcessScanUtc = new Date().toISOString();
      lastError = null;
    } catch (error) {
      lastError = error instanceof Error ? error.message : String(error);
    } finally {
      scanRunning = false;
    }
  }

  async function updateManagedAdultFeedIfDue() {
    const details = store.getDetails();
    if (!details.managedAdultFilter.enabled) return;
    if (details.managedAdultFilter.lastSuccessUtc) {
      const ageMs = Date.now() - new Date(details.managedAdultFilter.lastSuccessUtc).getTime();
      if (ageMs < 7 * 86_400_000) return;
    }
    try {
      const response = await fetch(ADULT_SOURCE, { signal: AbortSignal.timeout(30_000) });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
      const text = await response.text();
      if (text.length > 10_000_000) throw new Error("Managed blocklist exceeded 10 MB limit.");
      const domains = parseBlocklistDomains(text, 3_000);
      if (domains.length < 1_000) throw new Error("Managed blocklist failed minimum-size validation.");
      store.replaceManagedCategory("adult", domains, ADULT_SOURCE);
    } catch (error) {
      store.recordManagedUpdateFailure("adult", error instanceof Error ? error.message : String(error));
    }
  }

  function handleOperation(operation, payload = {}) {
    const p = payload ?? {};
    switch (operation) {
      case "health.get":
        return {
          status: lastError ? "degraded" : "healthy",
          startedAtUtc,
          lastPolicyRefreshUtc,
          lastProcessScanUtc,
          policyRevision: store.revision,
          blockedAttemptsSinceStart,
          lastError,
        };
      case "policy.getSummary": {
        const snap = store.loadSnapshot();
        return { revision: snap.revision, sessionActive: snap.sessionActive, ruleCount: snap.applicationRules.length };
      }
      case "policy.getDetails":
        return store.getDetails();
      case "apps.listRunning":
        return cachedApps;
      case "attempts.listRecent":
        return store.getRecentBlockedAttempts();
      case "applicationRule.upsert": {
        const exe = String(p.executablePath ?? "").trim();
        if (!exe) throw new Error("executablePath is required.");
        if (options.requireExistingExe !== false && process.platform === "win32" && !fs.existsSync(exe)) {
          throw new Error("Select an existing Windows executable (.exe).");
        }
        return { ruleId: store.upsertApplicationRule(exe, p.action ?? "block") };
      }
      case "applicationRule.remove":
        store.removeApplicationRule(String(p.ruleId ?? ""));
        return { removed: true };
      case "websiteRule.upsert":
        return {
          ruleId: store.upsertWebsiteRule(
            String(p.kind ?? "domain"),
            String(p.value ?? ""),
            String(p.action ?? "block"),
            p.category ? String(p.category) : null,
          ),
        };
      case "websiteRule.remove":
        store.removeWebsiteRule(String(p.ruleId ?? ""));
        return { removed: true };
      case "category.set": {
        const category = String(p.category ?? "").toLowerCase();
        const enabled = Boolean(p.enabled);
        store.setBuiltInCategory(category, enabled);
        if (category === "adult" && enabled && !options.disableNetworkUpdates) {
          void updateManagedAdultFeedIfDue();
        }
        return { category, enabled };
      }
      case "blocklist.import":
        return { imported: store.importBlocklist(String(p.name ?? ""), String(p.content ?? ""), String(p.action ?? "block")) };
      case "youtube.setPolicy":
        store.setYouTubePolicy({
          policy: String(p.policy ?? "off"),
          viewingLimitMinutes: Number(p.viewingLimitMinutes),
          hideHome: typeof p.hideHome === "boolean" ? p.hideHome : undefined,
          hideRecommendations: typeof p.hideRecommendations === "boolean" ? p.hideRecommendations : undefined,
          hideComments: typeof p.hideComments === "boolean" ? p.hideComments : undefined,
          disableAutoplay: typeof p.disableAutoplay === "boolean" ? p.disableAutoplay : undefined,
        });
        return { updated: true };
      case "youtube.addAllowance":
        return { allowanceId: store.addYouTubeAllowance(String(p.kind ?? ""), String(p.contentId ?? "").trim()) };
      case "youtube.removeAllowance":
        store.removeYouTubeAllowance(String(p.kind ?? ""), String(p.contentId ?? "").trim());
        return { removed: true };
      case "schedule.upsert":
        return {
          scheduleId: store.upsertSchedule({
            scheduleId: p.scheduleId ? String(p.scheduleId) : null,
            name: String(p.name ?? "").trim(),
            timeZoneId: String(p.timeZoneId ?? "UTC"),
            daysOfWeekMask: Number(p.daysOfWeekMask),
            startMinuteOfDay: Number(p.startMinuteOfDay),
            durationMinutes: Number(p.durationMinutes),
            locked: Boolean(p.locked),
          }),
        };
      case "schedule.remove":
        store.removeSchedule(String(p.scheduleId ?? ""));
        return { removed: true };
      case "session.start":
        return {
          sessionId: store.startSession({
            name: String(p.name ?? "").trim(),
            durationMinutes: Number(p.durationMinutes),
            locked: Boolean(p.locked),
            preset: p.preset ? String(p.preset) : null,
            goal: p.goal ? String(p.goal) : null,
            focusMinutes: Number(p.focusMinutes ?? 0),
            breakMinutes: Number(p.breakMinutes ?? 0),
          }),
        };
      case "session.stop":
        store.stopActiveSession();
        return { stopped: true };
      case "protection.setAlwaysOn":
        store.setAlwaysOn(Boolean(p.enabled));
        return { updated: true };
      case "agent.stop":
        if (store.isLockedSessionActive()) {
          throw new Error("Cannot stop the FocusForge background agent while Locked Mode is active.");
        }
        setTimeout(() => { void shutdown(); }, 100);
        return { stopping: true };
      default:
        throw new Error("Operation is not allowed.");
    }
  }

  const server = http.createServer(async (req, res) => {
    const origin = req.headers.origin;
    if (!isAllowedOrigin(origin)) {
      sendJson(res, 403, { success: false, error: "Forbidden origin" });
      return;
    }
    if (req.method === "OPTIONS") {
      sendJson(res, 204, {}, origin);
      return;
    }

    const reqUrl = new URL(req.url || "/", "http://127.0.0.1");

    try {
      if (req.method === "POST" && reqUrl.pathname === "/api/request") {
        const body = await readJsonBody(req);
        if (body.version !== 1 || typeof body.operation !== "string") {
          sendJson(res, 400, { version: 1, success: false, data: null, error: "Unsupported protocol version" }, origin);
          return;
        }
        const data = handleOperation(body.operation, body.payload);
        lastPolicyRefreshUtc = new Date().toISOString();
        sendJson(res, 200, { version: 1, success: true, data }, origin);
        return;
      }

      if (req.method === "GET" && reqUrl.pathname === "/api/extension/policy") {
        store.recordExtensionHeartbeat();
        const snap = store.loadSnapshot();
        sendJson(res, 200, {
          success: true,
          data: {
            revision: snap.revision,
            sessionActive: snap.sessionActive,
            websiteRules: snap.websiteRules,
            youTube: snap.youTube,
            activeSessionName: snap.activeSessionName,
            activeSessionEndsAtUtc: snap.activeSessionEndsAtUtc,
          },
        }, origin);
        return;
      }

      if (req.method === "POST" && reqUrl.pathname === "/api/extension/record-blocked") {
        const body = await readJsonBody(req);
        const domain = String(body.domain ?? "").trim().replace(/\.+$/, "").toLowerCase();
        if (!domain || domain.length > 253) throw new Error("The blocked domain is invalid.");
        blockedAttemptsSinceStart += 1;
        store.recordBlockedAttempt("website", domain, body.ruleId ? String(body.ruleId) : null);
        sendJson(res, 200, { success: true, data: { recorded: true } }, origin);
        return;
      }

      if (req.method === "POST" && reqUrl.pathname === "/api/extension/record-usage") {
        const body = await readJsonBody(req);
        const domain = String(body.domain ?? "").trim().replace(/\.+$/, "").toLowerCase();
        const seconds = Number(body.activeSeconds);
        if (!domain || !Number.isInteger(seconds) || seconds < 1 || seconds > 300) {
          throw new Error("Website usage payload is invalid.");
        }
        store.recordWebsiteUsage(domain, seconds);
        sendJson(res, 200, { success: true, data: { recorded: true } }, origin);
        return;
      }

      if (req.method === "GET" && !reqUrl.pathname.startsWith("/api/")) {
        const relPath = reqUrl.pathname === "/" ? "index.html" : reqUrl.pathname.replace(/^\/+/, "");
        const resolved = path.resolve(uiDistDir, relPath);
        const targetFile = resolved.startsWith(uiDistDir) && fs.existsSync(resolved) && fs.statSync(resolved).isFile()
          ? resolved
          : path.join(uiDistDir, "index.html");
        if (!fs.existsSync(targetFile)) {
          res.writeHead(404, { "Content-Type": "text/plain" });
          res.end("Dashboard build not found. Run npm run build:desktop.");
          return;
        }
        const ext = path.extname(targetFile);
        res.writeHead(200, { "Content-Type": MIME_TYPES[ext] || "application/octet-stream" });
        fs.createReadStream(targetFile).pipe(res);
        return;
      }

      sendJson(res, 404, { success: false, error: "Not found" }, origin);
    } catch (error) {
      sendJson(res, 400, {
        version: 1,
        success: false,
        data: null,
        error: error instanceof Error ? error.message : String(error),
      }, origin);
    }
  });

  const scanTimer = monitor ? setInterval(() => { void scanProcessesTick(); }, 1500) : null;
  const scheduleTimer = setInterval(() => { store.runDueSchedules(); }, 15_000);
  const backupTimer = setInterval(() => { store.backupIfNeeded(); }, 3_600_000);

  async function start(port = 17420, host = "127.0.0.1") {
    store.backupIfNeeded();
    if (monitor) {
      monitor.start();
      await scanProcessesTick();
    }
    if (!options.disableNetworkUpdates) void updateManagedAdultFeedIfDue();

    await new Promise((resolve, reject) => {
      server.once("error", reject);
      server.listen(port, host, resolve);
    });
    const addr = server.address();
    const pidPath = path.join(store.dataDirectory, "agent.json");
    fs.writeFileSync(pidPath, JSON.stringify({ pid: process.pid, port: addr.port, startedAtUtc }), "utf8");
    return addr;
  }

  async function shutdown() {
    if (scanTimer) clearInterval(scanTimer);
    clearInterval(scheduleTimer);
    clearInterval(backupTimer);
    monitor?.stop();
    const pidPath = path.join(store.dataDirectory, "agent.json");
    try { fs.rmSync(pidPath, { force: true }); } catch { /* ignore */ }
    await new Promise((resolve) => server.close(() => resolve()));
    store.close();
    if (onStopCallback) {
      const cb = onStopCallback;
      onStopCallback = null;
      cb();
    }
  }

  return { server, store, start, shutdown, handleOperation };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const port = Number.parseInt(process.env.FocusForge__Port ?? "17420", 10);
  const agent = createAgentServer({
    onStop: () => process.exit(0),
  });
  process.on("SIGINT", () => { void agent.shutdown(); });
  process.on("SIGTERM", () => { void agent.shutdown(); });
  const addr = await agent.start(port, "127.0.0.1");
  console.log(`FocusForge background agent listening at http://127.0.0.1:${addr.port}/ (PID ${process.pid})`);
}
