import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { DatabaseSync } from "node:sqlite";

export const CATEGORY_CATALOG = {
  adult: [
    "pornhub.com", "xvideos.com", "xnxx.com", "redtube.com", "youporn.com",
    "xhamster.com", "spankbang.com", "tube8.com", "beeg.com", "brazzers.com",
  ],
  social: [
    "facebook.com", "instagram.com", "x.com", "twitter.com", "tiktok.com",
    "reddit.com", "snapchat.com", "pinterest.com", "threads.net",
  ],
  entertainment: [
    "netflix.com", "hulu.com", "primevideo.com", "disneyplus.com", "twitch.tv",
  ],
  gambling: [
    "bet365.com", "stake.com", "betway.com", "draftkings.com", "fanduel.com",
  ],
  games: [
    "steampowered.com", "epicgames.com", "roblox.com", "miniclip.com", "crazygames.com",
  ],
  shopping: [
    "amazon.com", "ebay.com", "walmart.com", "flipkart.com", "aliexpress.com",
  ],
  news: [
    "cnn.com", "bbc.com", "foxnews.com", "nytimes.com", "news.google.com",
  ],
};

const PROTECTED_FILE_NAMES = new Set([
  "csrss.exe", "dwm.exe", "explorer.exe", "fontdrvhost.exe", "lsass.exe",
  "services.exe", "sihost.exe", "smss.exe", "svchost.exe", "system",
  "taskhostw.exe", "wininit.exe", "winlogon.exe", "powershell.exe", "pwsh.exe",
]);

export function isSystemProtectedPath(executablePath) {
  const fullPath = path.win32.normalize(executablePath.trim());
  const windowsDir = (process.env.SystemRoot || "C:\\Windows").replace(/[\\/]+$/, "") + "\\";
  if (fullPath.toLowerCase().startsWith(windowsDir.toLowerCase())) return true;
  const baseName = path.win32.basename(fullPath).toLowerCase();
  return PROTECTED_FILE_NAMES.has(baseName);
}

export function normalizeExecutablePath(executablePath) {
  return path.win32.normalize(executablePath.trim()).replace(/[\\/]+$/, "").toLowerCase();
}

export function parseBlocklistDomains(content, maximumDomains = 500) {
  if (maximumDomains < 1 || maximumDomains > 100_000) {
    throw new Error("maximumDomains out of range");
  }
  const domains = new Set();
  for (const rawLine of content.split(/\r?\n/)) {
    const line = rawLine.split("#", 1)[0].trim();
    if (!line) continue;
    const parts = line.split(/\s+/);
    let candidate = parts.length > 1 && /^[0-9a-f:.]+$/i.test(parts[0]) ? parts[1] : parts[0];
    candidate = candidate.trim().replace(/\.+$/, "").toLowerCase();
    if (!candidate || candidate === "localhost" || candidate === "localhost.localdomain" || candidate === "broadcasthost" || candidate.includes("*")) {
      continue;
    }
    if (!/^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)+$/.test(candidate)) {
      continue;
    }
    domains.add(candidate);
    if (domains.size >= maximumDomains) break;
  }
  return [...domains].sort();
}

export function normalizeWebsiteValue(kind, rawValue) {
  const value = rawValue.trim();
  if (kind === "domain") {
    let domain = value.replace(/\.+$/, "").toLowerCase();
    if (domain.startsWith("*.")) domain = domain.slice(2);
    if (!/^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)+$/.test(domain)) {
      throw new Error("Enter a valid domain such as example.com.");
    }
    return domain;
  }
  if (kind === "urlPrefix") {
    let parsed;
    try { parsed = new URL(value); } catch { parsed = null; }
    if (!parsed || (parsed.protocol !== "http:" && parsed.protocol !== "https:")) {
      throw new Error("URL prefix rules must begin with http:// or https://.");
    }
    return value;
  }
  if (kind === "wildcard") {
    if (!value.includes("*")) {
      throw new Error("Wildcard rules must contain at least one * character.");
    }
    return value;
  }
  throw new Error("Website rule kind must be domain, urlPrefix, or wildcard.");
}

export function normalizeYouTubeAllowance(kind, rawValue) {
  const value = String(rawValue ?? "").trim();
  if (!value) throw new Error("Paste a YouTube link or enter a content ID.");
  let candidateUrl = value;
  if (/^(?:www\.|m\.|music\.)?youtube\.com\//i.test(candidateUrl) || /^youtu\.be\//i.test(candidateUrl)) {
    candidateUrl = `https://${candidateUrl}`;
  }
  let url = null;
  try {
    const parsed = new URL(candidateUrl);
    const host = parsed.hostname.toLowerCase().replace(/^www\./, "");
    if (host === "youtube.com" || host.endsWith(".youtube.com") || host === "youtu.be") url = parsed;
  } catch { /* the value may already be an ID */ }

  if (url) {
    const host = url.hostname.toLowerCase().replace(/^www\./, "");
    const parts = url.pathname.split("/").filter(Boolean).map((part) => decodeURIComponent(part));
    if (kind === "video") {
      const contentId = host === "youtu.be"
        ? parts[0]
        : url.searchParams.get("v") ?? (["shorts", "embed", "live"].includes(parts[0] ?? "") ? parts[1] : null);
      if (contentId && /^[A-Za-z0-9_-]{1,128}$/.test(contentId)) return contentId;
      throw new Error("That link does not contain a valid YouTube video ID.");
    }
    if (kind === "playlist") {
      const contentId = url.searchParams.get("list");
      if (contentId && /^[A-Za-z0-9_-]{1,128}$/.test(contentId)) return contentId;
      throw new Error("That link does not contain a valid YouTube playlist ID.");
    }
    if (kind === "channel") {
      if (parts[0] === "channel" && parts[1] && /^[A-Za-z0-9_-]{1,128}$/.test(parts[1])) return parts[1];
      if (parts[0]?.startsWith("@") && /^@[A-Za-z0-9._-]{3,100}$/.test(parts[0])) return parts[0].toLowerCase();
      if ((parts[0] === "c" || parts[0] === "user") && parts[1] && /^[A-Za-z0-9._-]{1,100}$/.test(parts[1])) {
        return `${parts[0]}:${parts[1].toLowerCase()}`;
      }
      throw new Error("Paste a YouTube channel page link, channel ID, or @handle.");
    }
  }

  if (kind === "channel") {
    if (/^@[A-Za-z0-9._-]{3,100}$/.test(value)) return value.toLowerCase();
    if (/^(?:c|user):[A-Za-z0-9._-]{1,100}$/.test(value)) return value.toLowerCase();
  }
  if (/^[A-Za-z0-9_-]{1,128}$/.test(value)) return value;
  throw new Error(`Enter a valid YouTube ${kind} link or ID.`);
}

function isBlockingPhase(session, nowMs) {
  if (!session || session.focusMinutes <= 0 || session.breakMinutes <= 0) return true;
  const elapsedMinutes = Math.max(0, (nowMs - session.startsAtMs) / 60_000);
  const cycle = session.focusMinutes + session.breakMinutes;
  return (elapsedMinutes % cycle) < session.focusMinutes;
}

function hourBucketMs(nowMs) {
  const date = new Date(nowMs);
  return Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate(), date.getUTCHours(), 0, 0, 0);
}

export class FocusForgeStore {
  constructor(dataDirectory) {
    this.dataDirectory = path.resolve(dataDirectory);
    this.backupDirectory = path.join(this.dataDirectory, "backups");
    fs.mkdirSync(this.dataDirectory, { recursive: true });
    fs.mkdirSync(this.backupDirectory, { recursive: true });
    this.databasePath = path.join(this.dataDirectory, "focusforge.db");
    this.db = new DatabaseSync(this.databasePath);
    this.db.exec("PRAGMA journal_mode = WAL;");
    this.db.exec("PRAGMA busy_timeout = 5000;");
    this.#initializeSchema();
    this.revision = this.#computeRevision();
  }

  close() {
    this.db.close();
  }

  #initializeSchema() {
    this.db.exec(`
      CREATE TABLE IF NOT EXISTS ApplicationRules (
        Id TEXT PRIMARY KEY,
        ExecutablePath TEXT NOT NULL,
        Action TEXT NOT NULL,
        Enabled INTEGER NOT NULL DEFAULT 1,
        UpdatedAtMs INTEGER NOT NULL
      );
      CREATE INDEX IF NOT EXISTS IX_ApplicationRules_Path ON ApplicationRules(Enabled, ExecutablePath);

      CREATE TABLE IF NOT EXISTS WebsiteRules (
        Id TEXT PRIMARY KEY,
        Kind TEXT NOT NULL,
        Value TEXT NOT NULL,
        Action TEXT NOT NULL,
        Enabled INTEGER NOT NULL DEFAULT 1,
        Category TEXT NULL,
        UpdatedAtMs INTEGER NOT NULL
      );
      CREATE INDEX IF NOT EXISTS IX_WebsiteRules_KindValue ON WebsiteRules(Enabled, Kind, Value);

      CREATE TABLE IF NOT EXISTS FocusSessions (
        Id TEXT PRIMARY KEY,
        Name TEXT NOT NULL,
        StartsAtMs INTEGER NOT NULL,
        EndsAtMs INTEGER NOT NULL,
        Locked INTEGER NOT NULL DEFAULT 0,
        Preset TEXT NULL,
        Goal TEXT NULL,
        Notes TEXT NULL,
        FocusMinutes INTEGER NOT NULL DEFAULT 0,
        BreakMinutes INTEGER NOT NULL DEFAULT 0,
        UpdatedAtMs INTEGER NOT NULL
      );
      CREATE INDEX IF NOT EXISTS IX_FocusSessions_Window ON FocusSessions(StartsAtMs, EndsAtMs);

      CREATE TABLE IF NOT EXISTS ScheduledSessions (
        Id TEXT PRIMARY KEY,
        Name TEXT NOT NULL,
        Enabled INTEGER NOT NULL DEFAULT 1,
        TimeZoneId TEXT NOT NULL,
        DaysOfWeekMask INTEGER NOT NULL,
        StartMinuteOfDay INTEGER NOT NULL,
        DurationMinutes INTEGER NOT NULL,
        Locked INTEGER NOT NULL DEFAULT 0,
        LastStartedAtMs INTEGER NULL,
        UpdatedAtMs INTEGER NOT NULL
      );

      CREATE TABLE IF NOT EXISTS BlockedAttempts (
        Id INTEGER PRIMARY KEY AUTOINCREMENT,
        OccurredAtMs INTEGER NOT NULL,
        Kind TEXT NOT NULL,
        Target TEXT NOT NULL,
        RuleId TEXT NULL
      );
      CREATE INDEX IF NOT EXISTS IX_BlockedAttempts_Occurred ON BlockedAttempts(OccurredAtMs);

      CREATE TABLE IF NOT EXISTS ApplicationSettings (
        Key TEXT PRIMARY KEY,
        Value TEXT NOT NULL,
        UpdatedAtMs INTEGER NOT NULL
      );

      CREATE TABLE IF NOT EXISTS YouTubeAllowances (
        Id TEXT PRIMARY KEY,
        Kind TEXT NOT NULL,
        ContentId TEXT NOT NULL,
        UpdatedAtMs INTEGER NOT NULL,
        UNIQUE(Kind, ContentId)
      );

      CREATE TABLE IF NOT EXISTS WebsiteUsage (
        Id INTEGER PRIMARY KEY AUTOINCREMENT,
        BucketStartMs INTEGER NOT NULL,
        Domain TEXT NOT NULL,
        ActiveSeconds INTEGER NOT NULL
      );
      CREATE INDEX IF NOT EXISTS IX_WebsiteUsage_Bucket ON WebsiteUsage(BucketStartMs, Domain);

      CREATE TABLE IF NOT EXISTS ProcessUsage (
        Id INTEGER PRIMARY KEY AUTOINCREMENT,
        BucketStartMs INTEGER NOT NULL,
        ExecutablePath TEXT NOT NULL,
        ActiveSeconds INTEGER NOT NULL
      );
      CREATE INDEX IF NOT EXISTS IX_ProcessUsage_Bucket ON ProcessUsage(BucketStartMs, ExecutablePath);
    `);

    const now = Date.now();
    const defaults = [
      ["youtube.policy", "off"],
      ["youtube.limitMinutes", "45"],
      ["youtube.hideHome", "true"],
      ["youtube.hideRecommendations", "true"],
      ["youtube.hideComments", "true"],
      ["youtube.disableAutoplay", "true"],
    ];
    const insert = this.db.prepare(
      "INSERT OR IGNORE INTO ApplicationSettings (Key, Value, UpdatedAtMs) VALUES (?, ?, ?)",
    );
    for (const [key, value] of defaults) insert.run(key, value, now);
  }

  #computeRevision() {
    const tables = [
      "ApplicationRules",
      "WebsiteRules",
      "ApplicationSettings",
      "YouTubeAllowances",
      "FocusSessions",
      "ScheduledSessions",
    ];
    let maxTs = 0;
    for (const table of tables) {
      const row = this.db.prepare(`SELECT MAX(UpdatedAtMs) AS v FROM ${table}`).get();
      if (row && typeof row.v === "number" && row.v > maxTs) maxTs = row.v;
    }
    return maxTs;
  }

  #touchRevision() {
    this.revision = Math.max(this.revision + 1, Date.now());
  }

  #getSettingsMap() {
    const map = new Map();
    for (const row of this.db.prepare("SELECT Key, Value FROM ApplicationSettings").all()) {
      map.set(row.Key, row.Value);
    }
    return map;
  }

  #setSetting(key, value, now = Date.now()) {
    this.db.prepare(`
      INSERT INTO ApplicationSettings (Key, Value, UpdatedAtMs) VALUES (?, ?, ?)
      ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value, UpdatedAtMs = excluded.UpdatedAtMs
    `).run(key, String(value), now);
  }

  #getActiveSessionRow(now = Date.now()) {
    return this.db.prepare(
      "SELECT * FROM FocusSessions WHERE StartsAtMs <= ? AND EndsAtMs > ? ORDER BY EndsAtMs ASC LIMIT 1",
    ).get(now, now) ?? null;
  }

  isLockedSessionActive(now = Date.now()) {
    const active = this.#getActiveSessionRow(now);
    return Boolean(active && active.Locked);
  }

  #ensurePolicyMutable(now = Date.now()) {
    if (this.isLockedSessionActive(now)) {
      throw new Error("Policy changes are disabled while Locked Mode is active.");
    }
  }

  #buildYouTubePolicy(settings) {
    const allowances = this.db.prepare("SELECT Kind, ContentId FROM YouTubeAllowances").all();
    const flag = (key, fallback) => {
      const val = settings.get(key);
      return val === "true" ? true : val === "false" ? false : fallback;
    };
    const policy = settings.get("youtube.policy");
    const limit = Number.parseInt(settings.get("youtube.limitMinutes") ?? "45", 10);
    return {
      policy: policy === "strict" || policy === "guided" ? policy : "off",
      viewingLimitMinutes: Number.isFinite(limit) ? Math.min(240, Math.max(5, limit)) : 45,
      hideHome: flag("youtube.hideHome", true),
      hideRecommendations: flag("youtube.hideRecommendations", true),
      hideComments: flag("youtube.hideComments", true),
      disableAutoplay: flag("youtube.disableAutoplay", true),
      allowedVideoIds: allowances.filter((a) => a.Kind === "video").map((a) => a.ContentId),
      allowedChannelIds: allowances.filter((a) => a.Kind === "channel").map((a) => a.ContentId),
      allowedPlaylistIds: allowances.filter((a) => a.Kind === "playlist").map((a) => a.ContentId),
    };
  }

  loadSnapshot(now = Date.now()) {
    const settings = this.#getSettingsMap();
    const active = this.#getActiveSessionRow(now);
    const alwaysOn = settings.get("protection.alwaysOn") === "true";
    const sessionActive = alwaysOn || Boolean(
      active && isBlockingPhase({
        startsAtMs: active.StartsAtMs,
        focusMinutes: active.FocusMinutes,
        breakMinutes: active.BreakMinutes,
      }, now),
    );
    const rules = this.db.prepare("SELECT Id, ExecutablePath, Action, Enabled FROM ApplicationRules WHERE Enabled = 1").all()
      .map((r) => ({ id: r.Id, executablePath: r.ExecutablePath, action: r.Action, enabled: Boolean(r.Enabled) }));
    const websiteRules = this.db.prepare("SELECT Id, Kind, Value, Action, Enabled, Category FROM WebsiteRules WHERE Enabled = 1").all()
      .map((r) => ({ id: r.Id, kind: r.Kind, value: r.Value, action: r.Action, enabled: Boolean(r.Enabled), category: r.Category }));
    return {
      revision: this.revision,
      sessionActive,
      applicationRules: rules,
      websiteRules,
      youTube: this.#buildYouTubePolicy(settings),
      activeSessionName: active ? active.Name : (alwaysOn ? "24/7 Protection" : null),
      activeSessionEndsAtUtc: active ? new Date(active.EndsAtMs).toISOString() : null,
    };
  }

  decideApplication(executablePath, snapshot) {
    if (!snapshot.sessionActive) return { action: "allow", reason: "No active focus session", ruleId: null };
    if (isSystemProtectedPath(executablePath)) return { action: "allow", reason: "Mandatory system safety exclusion", ruleId: null };
    const normalized = normalizeExecutablePath(executablePath);
    const matches = snapshot.applicationRules.filter(
      (rule) => rule.enabled && normalizeExecutablePath(rule.executablePath) === normalized,
    );
    const allow = matches.find((rule) => rule.action === "allow");
    if (allow) return { action: "allow", reason: "Explicit exception matched", ruleId: allow.id };
    const block = matches.find((rule) => rule.action === "block");
    return block
      ? { action: "block", reason: "Active application rule matched", ruleId: block.id }
      : { action: "allow", reason: "No active application rule matched", ruleId: null };
  }

  getDetails(now = Date.now()) {
    const settings = this.#getSettingsMap();
    const active = this.#getActiveSessionRow(now);
    const rules = this.db.prepare("SELECT Id, ExecutablePath, Action, Enabled FROM ApplicationRules ORDER BY ExecutablePath").all()
      .map((r) => ({ id: r.Id, executablePath: r.ExecutablePath, action: r.Action, enabled: Boolean(r.Enabled) }));
    const websiteRules = this.db.prepare("SELECT Id, Kind, Value, Action, Enabled, Category FROM WebsiteRules ORDER BY Value").all()
      .map((r) => ({ id: r.Id, kind: r.Kind, value: r.Value, action: r.Action, enabled: Boolean(r.Enabled), category: r.Category }));
    const schedules = this.db.prepare("SELECT * FROM ScheduledSessions ORDER BY StartMinuteOfDay").all()
      .map((s) => ({
        id: s.Id,
        name: s.Name,
        enabled: Boolean(s.Enabled),
        timeZoneId: s.TimeZoneId,
        daysOfWeekMask: s.DaysOfWeekMask,
        startMinuteOfDay: s.StartMinuteOfDay,
        durationMinutes: s.DurationMinutes,
        locked: Boolean(s.Locked),
      }));
    const history = this.db.prepare("SELECT * FROM FocusSessions WHERE EndsAtMs <= ? ORDER BY EndsAtMs DESC LIMIT 20").all(now)
      .map((s) => ({
        id: s.Id,
        name: s.Name,
        preset: s.Preset,
        goal: s.Goal,
        notes: s.Notes,
        startsAtUtc: new Date(s.StartsAtMs).toISOString(),
        endsAtUtc: new Date(s.EndsAtMs).toISOString(),
        durationMinutes: Math.max(1, Math.round((s.EndsAtMs - s.StartsAtMs) / 60_000)),
      }));
    const sevenDaysAgo = now - 7 * 86_400_000;
    const blockedLast7Days = this.db.prepare("SELECT COUNT(*) AS c FROM BlockedAttempts WHERE OccurredAtMs >= ?").get(sevenDaysAgo).c;
    const applicationBlocks = this.db.prepare("SELECT COUNT(*) AS c FROM BlockedAttempts WHERE OccurredAtMs >= ? AND Kind = 'application'").get(sevenDaysAgo).c;
    const websiteBlocks = this.db.prepare("SELECT COUNT(*) AS c FROM BlockedAttempts WHERE OccurredAtMs >= ? AND Kind = 'website'").get(sevenDaysAgo).c;
    const processUsageSeconds = this.db.prepare("SELECT COALESCE(SUM(ActiveSeconds), 0) AS s FROM ProcessUsage WHERE BucketStartMs >= ?").get(sevenDaysAgo).s;
    const websiteUsageSeconds = this.db.prepare("SELECT COALESCE(SUM(ActiveSeconds), 0) AS s FROM WebsiteUsage WHERE BucketStartMs >= ?").get(sevenDaysAgo).s;
    const topApplications = this.db.prepare(
      "SELECT ExecutablePath AS target, SUM(ActiveSeconds) AS activeSeconds FROM ProcessUsage WHERE BucketStartMs >= ? GROUP BY ExecutablePath ORDER BY activeSeconds DESC LIMIT 5",
    ).all(sevenDaysAgo);
    const topWebsites = this.db.prepare(
      "SELECT Domain AS target, SUM(ActiveSeconds) AS activeSeconds FROM WebsiteUsage WHERE BucketStartMs >= ? GROUP BY Domain ORDER BY activeSeconds DESC LIMIT 5",
    ).all(sevenDaysAgo);

    const extSeenMs = Number.parseInt(settings.get("extension.lastSeenMs") ?? "", 10);
    const adultSuccessMs = Number.parseInt(settings.get("managed.adult.lastSuccessMs") ?? "", 10);
    const adultCount = Number.parseInt(settings.get("managed.adult.count") ?? "0", 10);

    return {
      rules,
      websiteRules,
      youTube: this.#buildYouTubePolicy(settings),
      schedules,
      history,
      analytics: {
        blockedLast7Days,
        applicationBlocks,
        websiteBlocks,
        processUsageSeconds,
        websiteUsageSeconds,
        topApplications,
        topWebsites,
      },
      extension: {
        connected: Number.isFinite(extSeenMs) && (now - extSeenMs) < 120_000,
        lastSeenUtc: Number.isFinite(extSeenMs) ? new Date(extSeenMs).toISOString() : null,
      },
      managedAdultFilter: {
        enabled: settings.get("category.adult.enabled") === "true",
        lastSuccessUtc: Number.isFinite(adultSuccessMs) ? new Date(adultSuccessMs).toISOString() : null,
        count: Number.isFinite(adultCount) ? adultCount : 0,
        source: settings.get("managed.adult.source") ?? null,
        lastError: settings.get("managed.adult.lastError") || null,
      },
      alwaysOn: settings.get("protection.alwaysOn") === "true",
      activeSession: active ? {
        id: active.Id,
        name: active.Name,
        startsAtUtc: new Date(active.StartsAtMs).toISOString(),
        endsAtUtc: new Date(active.EndsAtMs).toISOString(),
        locked: Boolean(active.Locked),
        preset: active.Preset,
        goal: active.Goal,
        focusMinutes: active.FocusMinutes,
        breakMinutes: active.BreakMinutes,
        breakActive: !isBlockingPhase({
          startsAtMs: active.StartsAtMs,
          focusMinutes: active.FocusMinutes,
          breakMinutes: active.BreakMinutes,
        }, now),
      } : null,
    };
  }

  upsertApplicationRule(executablePath, action = "block") {
    this.#ensurePolicyMutable();
    const cleaned = path.win32.normalize(executablePath.trim());
    if (!cleaned.toLowerCase().endsWith(".exe")) {
      throw new Error("Select a Windows executable (.exe).");
    }
    if (action !== "allow" && action !== "block") {
      throw new Error("Application rule action must be allow or block.");
    }
    if (action === "block" && isSystemProtectedPath(cleaned)) {
      throw new Error("Windows system applications cannot be blocked.");
    }
    const normalized = normalizeExecutablePath(cleaned);
    const existing = this.db.prepare("SELECT Id, ExecutablePath FROM ApplicationRules").all()
      .find((row) => normalizeExecutablePath(row.ExecutablePath) === normalized);
    const now = Date.now();
    const id = existing ? existing.Id : crypto.randomUUID();
    if (existing) {
      this.db.prepare("UPDATE ApplicationRules SET ExecutablePath = ?, Action = ?, Enabled = 1, UpdatedAtMs = ? WHERE Id = ?")
        .run(cleaned, action, now, id);
    } else {
      this.db.prepare("INSERT INTO ApplicationRules (Id, ExecutablePath, Action, Enabled, UpdatedAtMs) VALUES (?, ?, ?, 1, ?)")
        .run(id, cleaned, action, now);
    }
    this.#touchRevision();
    return id;
  }

  removeApplicationRule(ruleId) {
    this.#ensurePolicyMutable();
    this.db.prepare("DELETE FROM ApplicationRules WHERE Id = ?").run(ruleId);
    this.#touchRevision();
  }

  upsertWebsiteRule(kind, value, action = "block", category = null) {
    this.#ensurePolicyMutable();
    const normalizedValue = normalizeWebsiteValue(kind, value);
    if (action !== "allow" && action !== "block") {
      throw new Error("Website rule action must be allow or block.");
    }
    const existing = this.db.prepare("SELECT Id FROM WebsiteRules WHERE Kind = ? AND Value = ?").get(kind, normalizedValue);
    const now = Date.now();
    const id = existing ? existing.Id : crypto.randomUUID();
    if (existing) {
      this.db.prepare("UPDATE WebsiteRules SET Action = ?, Enabled = 1, Category = ?, UpdatedAtMs = ? WHERE Id = ?")
        .run(action, category, now, id);
    } else {
      this.db.prepare("INSERT INTO WebsiteRules (Id, Kind, Value, Action, Enabled, Category, UpdatedAtMs) VALUES (?, ?, ?, ?, 1, ?, ?)")
        .run(id, kind, normalizedValue, action, category, now);
    }
    this.#touchRevision();
    return id;
  }

  removeWebsiteRule(ruleId) {
    this.#ensurePolicyMutable();
    this.db.prepare("DELETE FROM WebsiteRules WHERE Id = ?").run(ruleId);
    this.#touchRevision();
  }

  setBuiltInCategory(category, enabled) {
    this.#ensurePolicyMutable();
    const key = category.toLowerCase();
    const domains = CATEGORY_CATALOG[key];
    if (!domains) throw new Error("Unknown built-in category.");
    const label = `Built-in:${key}`;
    const managedLabel = `Managed:${key}`;
    const now = Date.now();

    if (!enabled) {
      this.db.prepare("DELETE FROM WebsiteRules WHERE Category = ? OR Category = ?").run(label, managedLabel);
    } else {
      const existing = new Set(
        this.db.prepare("SELECT Value FROM WebsiteRules WHERE Category = ?").all(label).map((r) => r.Value.toLowerCase()),
      );
      const insert = this.db.prepare(
        "INSERT INTO WebsiteRules (Id, Kind, Value, Action, Enabled, Category, UpdatedAtMs) VALUES (?, 'domain', ?, 'block', 1, ?, ?)",
      );
      for (const domain of domains) {
        if (!existing.has(domain)) insert.run(crypto.randomUUID(), domain, label, now);
      }
    }
    this.#setSetting(`category.${key}.enabled`, enabled ? "true" : "false", now);
    this.#touchRevision();
  }

  importBlocklist(name, content, action = "block") {
    this.#ensurePolicyMutable();
    if (action !== "allow" && action !== "block") {
      throw new Error("Blocklist action must be allow or block.");
    }
    const domains = parseBlocklistDomains(content, 500);
    if (domains.length === 0) throw new Error("The blocklist contained no valid domains.");
    const safeName = name.replace(/[^a-zA-Z0-9_-]/g, "").slice(0, 40);
    if (!safeName) throw new Error("The blocklist name is invalid.");
    const category = `Imported:${safeName}`;
    const now = Date.now();

    this.db.exec("BEGIN");
    try {
      this.db.prepare("DELETE FROM WebsiteRules WHERE Category = ?").run(category);
      const insert = this.db.prepare(
        "INSERT INTO WebsiteRules (Id, Kind, Value, Action, Enabled, Category, UpdatedAtMs) VALUES (?, 'domain', ?, ?, 1, ?, ?)",
      );
      for (const domain of domains) insert.run(crypto.randomUUID(), domain, action, category, now);
      this.#setSetting(`blocklist.${safeName}.count`, String(domains.length), now);
      this.db.exec("COMMIT");
    } catch (error) {
      this.db.exec("ROLLBACK");
      throw error;
    }
    this.#touchRevision();
    return domains.length;
  }

  replaceManagedCategory(categoryName, domains, source) {
    const category = `Managed:${categoryName}`;
    const now = Date.now();
    this.db.exec("BEGIN");
    try {
      this.db.prepare("DELETE FROM WebsiteRules WHERE Category = ?").run(category);
      const insert = this.db.prepare(
        "INSERT INTO WebsiteRules (Id, Kind, Value, Action, Enabled, Category, UpdatedAtMs) VALUES (?, 'domain', ?, 'block', 1, ?, ?)",
      );
      for (const domain of domains) insert.run(crypto.randomUUID(), domain, category, now);
      this.#setSetting(`managed.${categoryName}.lastSuccessMs`, String(now), now);
      this.#setSetting(`managed.${categoryName}.source`, source, now);
      this.#setSetting(`managed.${categoryName}.count`, String(domains.length), now);
      this.#setSetting(`managed.${categoryName}.lastError`, "", now);
      this.db.exec("COMMIT");
    } catch (error) {
      this.db.exec("ROLLBACK");
      throw error;
    }
    this.#touchRevision();
  }

  recordManagedUpdateFailure(categoryName, errorMessage) {
    this.#setSetting(`managed.${categoryName}.lastError`, String(errorMessage).slice(0, 500));
  }

  setYouTubePolicy({ policy, viewingLimitMinutes, hideHome, hideRecommendations, hideComments, disableAutoplay }) {
    this.#ensurePolicyMutable();
    if (!["off", "strict", "guided"].includes(policy)) {
      throw new Error("YouTube policy must be off, strict, or guided.");
    }
    if (!Number.isInteger(viewingLimitMinutes) || viewingLimitMinutes < 5 || viewingLimitMinutes > 240) {
      throw new Error("Viewing limit must be between 5 and 240 minutes.");
    }
    const now = Date.now();
    this.#setSetting("youtube.policy", policy, now);
    this.#setSetting("youtube.limitMinutes", String(viewingLimitMinutes), now);
    if (typeof hideHome === "boolean") this.#setSetting("youtube.hideHome", String(hideHome), now);
    if (typeof hideRecommendations === "boolean") this.#setSetting("youtube.hideRecommendations", String(hideRecommendations), now);
    if (typeof hideComments === "boolean") this.#setSetting("youtube.hideComments", String(hideComments), now);
    if (typeof disableAutoplay === "boolean") this.#setSetting("youtube.disableAutoplay", String(disableAutoplay), now);
    this.#touchRevision();
  }

  addYouTubeAllowance(kind, contentId) {
    this.#ensurePolicyMutable();
    if (!["video", "channel", "playlist"].includes(kind)) {
      throw new Error("YouTube allowance kind must be video, channel, or playlist.");
    }
    contentId = normalizeYouTubeAllowance(kind, contentId);
    const existing = this.db.prepare("SELECT Id FROM YouTubeAllowances WHERE Kind = ? AND ContentId = ?").get(kind, contentId);
    if (existing) return existing.Id;
    const id = crypto.randomUUID();
    this.db.prepare("INSERT INTO YouTubeAllowances (Id, Kind, ContentId, UpdatedAtMs) VALUES (?, ?, ?, ?)")
      .run(id, kind, contentId, Date.now());
    this.#touchRevision();
    return id;
  }

  removeYouTubeAllowance(kind, contentId) {
    this.#ensurePolicyMutable();
    contentId = normalizeYouTubeAllowance(kind, contentId);
    this.db.prepare("DELETE FROM YouTubeAllowances WHERE Kind = ? AND ContentId = ?").run(kind, contentId);
    this.#touchRevision();
  }

  upsertSchedule({ scheduleId, name, timeZoneId, daysOfWeekMask, startMinuteOfDay, durationMinutes, locked }) {
    this.#ensurePolicyMutable();
    if (!name || name.length > 120) throw new Error("name is invalid.");
    if (!Number.isInteger(daysOfWeekMask) || daysOfWeekMask < 1 || daysOfWeekMask > 127) {
      throw new Error("daysOfWeekMask must be between 1 and 127.");
    }
    if (!Number.isInteger(startMinuteOfDay) || startMinuteOfDay < 0 || startMinuteOfDay > 1439) {
      throw new Error("startMinuteOfDay must be between 0 and 1439.");
    }
    if (!Number.isInteger(durationMinutes) || durationMinutes < 5 || durationMinutes > 1440) {
      throw new Error("durationMinutes must be between 5 and 1440.");
    }
    const now = Date.now();
    const id = scheduleId || crypto.randomUUID();
    const existing = scheduleId
      ? this.db.prepare("SELECT Id FROM ScheduledSessions WHERE Id = ?").get(scheduleId)
      : null;
    if (existing) {
      this.db.prepare(
        "UPDATE ScheduledSessions SET Name = ?, TimeZoneId = ?, DaysOfWeekMask = ?, StartMinuteOfDay = ?, DurationMinutes = ?, Locked = ?, Enabled = 1, UpdatedAtMs = ? WHERE Id = ?",
      ).run(name, timeZoneId || "UTC", daysOfWeekMask, startMinuteOfDay, durationMinutes, locked ? 1 : 0, now, id);
    } else {
      this.db.prepare(
        "INSERT INTO ScheduledSessions (Id, Name, Enabled, TimeZoneId, DaysOfWeekMask, StartMinuteOfDay, DurationMinutes, Locked, UpdatedAtMs) VALUES (?, ?, 1, ?, ?, ?, ?, ?, ?)",
      ).run(id, name, timeZoneId || "UTC", daysOfWeekMask, startMinuteOfDay, durationMinutes, locked ? 1 : 0, now);
    }
    this.#touchRevision();
    return id;
  }

  removeSchedule(scheduleId) {
    this.#ensurePolicyMutable();
    this.db.prepare("DELETE FROM ScheduledSessions WHERE Id = ?").run(scheduleId);
    this.#touchRevision();
  }

  startSession({ name, durationMinutes, locked = false, preset = null, goal = null, focusMinutes = 0, breakMinutes = 0 }, now = Date.now()) {
    if (!name || name.length > 120) throw new Error("Session name is invalid.");
    if (!Number.isInteger(durationMinutes) || durationMinutes < 1 || durationMinutes > 1440) {
      throw new Error("Session duration must be between 1 and 1440 minutes.");
    }
    if ((focusMinutes === 0) !== (breakMinutes === 0)) {
      throw new Error("Focus and break minutes must both be set for cycle mode.");
    }
    const existing = this.db.prepare("SELECT Id, Locked FROM FocusSessions WHERE EndsAtMs > ?").all(now);
    if (existing.some((s) => s.Locked)) {
      throw new Error("A locked focus session is already active.");
    }
    for (const s of existing) {
      this.db.prepare("UPDATE FocusSessions SET EndsAtMs = ?, UpdatedAtMs = ? WHERE Id = ?").run(now, now, s.Id);
    }
    const id = crypto.randomUUID();
    this.db.prepare(`
      INSERT INTO FocusSessions (Id, Name, StartsAtMs, EndsAtMs, Locked, Preset, Goal, FocusMinutes, BreakMinutes, UpdatedAtMs)
      VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
    `).run(id, name, now, now + durationMinutes * 60_000, locked ? 1 : 0, preset, goal, focusMinutes, breakMinutes, now);
    this.#touchRevision();
    return id;
  }

  stopActiveSession(now = Date.now()) {
    const sessions = this.db.prepare("SELECT * FROM FocusSessions WHERE StartsAtMs <= ? AND EndsAtMs > ?").all(now, now);
    if (sessions.some((s) => s.Locked)) {
      throw new Error("Locked sessions cannot be stopped early.");
    }
    for (const s of sessions) {
      this.db.prepare("UPDATE FocusSessions SET EndsAtMs = ?, UpdatedAtMs = ? WHERE Id = ?").run(now, now, s.Id);
    }
    this.#touchRevision();
  }

  setAlwaysOn(enabled) {
    this.#ensurePolicyMutable();
    this.#setSetting("protection.alwaysOn", enabled ? "true" : "false");
    this.#touchRevision();
  }

  recordBlockedAttempt(kind, target, ruleId = null, now = Date.now()) {
    this.db.prepare("INSERT INTO BlockedAttempts (OccurredAtMs, Kind, Target, RuleId) VALUES (?, ?, ?, ?)")
      .run(now, kind, target, ruleId);
  }

  getRecentBlockedAttempts(limit = 25) {
    return this.db.prepare("SELECT * FROM BlockedAttempts ORDER BY OccurredAtMs DESC LIMIT ?").all(limit)
      .map((a) => ({
        id: a.Id,
        occurredAtUtc: new Date(a.OccurredAtMs).toISOString(),
        kind: a.Kind,
        target: a.Target,
        ruleId: a.RuleId,
      }));
  }

  recordExtensionHeartbeat(now = Date.now()) {
    this.#setSetting("extension.lastSeenMs", String(now), now);
  }

  recordProcessUsage(executablePath, activeSeconds, now = Date.now()) {
    const bucket = hourBucketMs(now);
    const existing = this.db.prepare("SELECT Id FROM ProcessUsage WHERE BucketStartMs = ? AND ExecutablePath = ?").get(bucket, executablePath);
    if (existing) {
      this.db.prepare("UPDATE ProcessUsage SET ActiveSeconds = ActiveSeconds + ? WHERE Id = ?").run(activeSeconds, existing.Id);
    } else {
      this.db.prepare("INSERT INTO ProcessUsage (BucketStartMs, ExecutablePath, ActiveSeconds) VALUES (?, ?, ?)").run(bucket, executablePath, activeSeconds);
    }
  }

  recordWebsiteUsage(domain, activeSeconds, now = Date.now()) {
    const bucket = hourBucketMs(now);
    const existing = this.db.prepare("SELECT Id FROM WebsiteUsage WHERE BucketStartMs = ? AND Domain = ?").get(bucket, domain);
    if (existing) {
      this.db.prepare("UPDATE WebsiteUsage SET ActiveSeconds = ActiveSeconds + ? WHERE Id = ?").run(activeSeconds, existing.Id);
    } else {
      this.db.prepare("INSERT INTO WebsiteUsage (BucketStartMs, Domain, ActiveSeconds) VALUES (?, ?, ?)").run(bucket, domain, activeSeconds);
    }
  }

  runDueSchedules(now = Date.now()) {
    const schedules = this.db.prepare("SELECT * FROM ScheduledSessions WHERE Enabled = 1").all();
    if (schedules.length === 0 || this.#getActiveSessionRow(now)) return false;

    for (const schedule of schedules) {
      let parts;
      try {
        parts = new Intl.DateTimeFormat("en-US", {
          timeZone: schedule.TimeZoneId || undefined,
          weekday: "short",
          hour: "2-digit",
          minute: "2-digit",
          hour12: false,
        }).formatToParts(new Date(now));
      } catch {
        continue;
      }
      const weekdayMap = { Sun: 0, Mon: 1, Tue: 2, Wed: 3, Thu: 4, Fri: 5, Sat: 6 };
      const dayName = parts.find((p) => p.type === "weekday")?.value;
      const hour = Number.parseInt(parts.find((p) => p.type === "hour")?.value ?? "0", 10) % 24;
      const minute = Number.parseInt(parts.find((p) => p.type === "minute")?.value ?? "0", 10);
      const dayBit = 1 << (weekdayMap[dayName] ?? 0);
      if ((schedule.DaysOfWeekMask & dayBit) === 0) continue;

      const currentMinuteOfDay = hour * 60 + minute;
      const start = schedule.StartMinuteOfDay;
      const end = start + schedule.DurationMinutes;
      if (currentMinuteOfDay < start || currentMinuteOfDay >= end) continue;

      const minutesRemaining = end - currentMinuteOfDay;
      const windowStartMs = now - (currentMinuteOfDay - start) * 60_000;
      if (schedule.LastStartedAtMs && schedule.LastStartedAtMs >= windowStartMs - 60_000) continue;

      const id = crypto.randomUUID();
      this.db.prepare(
        "INSERT INTO FocusSessions (Id, Name, StartsAtMs, EndsAtMs, Locked, Preset, UpdatedAtMs) VALUES (?, ?, ?, ?, ?, 'Scheduled', ?)",
      ).run(id, schedule.Name, now, now + minutesRemaining * 60_000, schedule.Locked ? 1 : 0, now);
      this.db.prepare("UPDATE ScheduledSessions SET LastStartedAtMs = ?, UpdatedAtMs = ? WHERE Id = ?").run(now, now, schedule.Id);
      this.#touchRevision();
      return true;
    }
    return false;
  }

  backupIfNeeded(now = Date.now()) {
    const dateStamp = new Date(now).toISOString().slice(0, 10);
    const backupFile = path.join(this.backupDirectory, `focusforge-${dateStamp}.db`);
    if (fs.existsSync(backupFile)) return;
    const escaped = backupFile.replace(/'/g, "''");
    this.db.exec(`VACUUM INTO '${escaped}'`);
    const oldBackups = fs.readdirSync(this.backupDirectory)
      .filter((name) => /^focusforge-\d{4}-\d{2}-\d{2}\.db$/.test(name))
      .sort()
      .reverse()
      .slice(7);
    for (const file of oldBackups) {
      fs.rmSync(path.join(this.backupDirectory, file), { force: true });
    }
  }
}
