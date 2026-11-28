/// <reference path="./types.ts" />

const NATIVE_HOST = "com.focusforge.native";
const LOCAL_AGENT_URL = "http://127.0.0.1:17420";
const DYNAMIC_RULE_START = 10_000;
const state: ExtensionState = {
  connected: false,
  lastSyncUtc: null,
  error: null,
  policy: null,
};

function enumName<T extends string>(value: T | number, names: readonly T[]): T {
  return typeof value === "number" ? names[value] ?? names[0]! : value;
}

function isYouTubeHost(hostname: string): boolean {
  const host = hostname.toLowerCase();
  return host === "youtube.com" || host.endsWith(".youtube.com") || host === "youtu.be";
}

function wildcardRegex(pattern: string): string {
  return `^${pattern.replace(/[.+?^${}()|[\]\\]/g, "\\$&").replace(/\*/g, ".*")}$`;
}

function blockedPage(ruleId: string, reason: string, policy: ExtensionPolicy): string {
  const query = new URLSearchParams({ ruleId, reason });
  if (policy.activeSessionName) query.set("session", policy.activeSessionName);
  if (policy.activeSessionEndsAtUtc) query.set("endsAt", policy.activeSessionEndsAtUtc);
  return `/blocked.html?${query.toString()}`;
}

function toSafeWildcardRegex(pattern: string): string | null {
  const regex = wildcardRegex(pattern);
  // Keep regex bounded for Chrome's RE2 engine used by declarativeNetRequest.
  if (regex.length > 512) return null;
  try {
    new RegExp(regex);
    return regex;
  } catch {
    return null;
  }
}

function ruleMatches(url: URL, rule: WebsiteRule): boolean {
  const kind = enumName(rule.kind, ["domain", "urlPrefix", "wildcard"] as const);
  if (kind === "domain") {
    const domain = rule.value.replace(/^\*\./, "").toLowerCase();
    return url.hostname === domain || url.hostname.endsWith(`.${domain}`);
  }
  if (kind === "urlPrefix") return url.href.startsWith(rule.value);
  return new RegExp(wildcardRegex(rule.value)).test(url.href);
}

const MAX_DYNAMIC_RULES = 4500;

function toDynamicRules(policy: ExtensionPolicy): chrome.declarativeNetRequest.Rule[] {
  if (!policy.sessionActive) return [];
  const rules: chrome.declarativeNetRequest.Rule[] = [];
  let id = DYNAMIC_RULE_START;
  const youtubeMode = enumName(policy.youTube.policy, ["off", "strict", "guided"] as const);
  for (const source of policy.websiteRules.filter((rule) => rule.enabled)) {
    if (rules.length >= MAX_DYNAMIC_RULES - 2) break;
    const actionName = enumName(source.action, ["allow", "block"] as const);
    const kind = enumName(source.kind, ["domain", "urlPrefix", "wildcard"] as const);
    const action: chrome.declarativeNetRequest.RuleAction = actionName === "allow"
      ? { type: chrome.declarativeNetRequest.RuleActionType.ALLOW }
      : {
          type: chrome.declarativeNetRequest.RuleActionType.REDIRECT,
          redirect: { extensionPath: blockedPage(source.id, source.category ?? "Focus session", policy) },
        };
    const condition: chrome.declarativeNetRequest.RuleCondition = {
      resourceTypes: [chrome.declarativeNetRequest.ResourceType.MAIN_FRAME],
    };
    if (kind === "domain") {
      condition.urlFilter = `||${source.value.replace(/^\*\./, "")}^`;
    } else if (kind === "urlPrefix") {
      condition.urlFilter = `|${source.value}`;
    } else {
      const safeRegex = toSafeWildcardRegex(source.value);
      if (!safeRegex) continue;
      condition.regexFilter = safeRegex;
    }
    rules.push({ id: id++, priority: actionName === "allow" ? 200 : 100, action, condition });
  }

  if (youtubeMode === "off") {
    for (const domain of ["youtube.com", "youtu.be"]) {
      rules.push({
        id: id++,
        priority: 150,
        action: {
          type: chrome.declarativeNetRequest.RuleActionType.REDIRECT,
          redirect: { extensionPath: blockedPage("youtube-off", "YouTube Study Mode is off", policy) },
        },
        condition: {
          urlFilter: `||${domain}^`,
          resourceTypes: [chrome.declarativeNetRequest.ResourceType.MAIN_FRAME],
        },
      });
    }
  } else {
    // Let the Study Mode content script evaluate video, playlist, and channel
    // allowances before broad website rules can redirect the main frame.
    for (const domain of ["youtube.com", "youtu.be"]) {
      rules.push({
        id: id++,
        priority: 300,
        action: { type: chrome.declarativeNetRequest.RuleActionType.ALLOW },
        condition: {
          urlFilter: `||${domain}^`,
          resourceTypes: [chrome.declarativeNetRequest.ResourceType.MAIN_FRAME],
        },
      });
    }
  }
  return rules;
}

async function ensureSessionStorageAccess(): Promise<void> {
  if (typeof chrome.storage.session?.setAccessLevel === "function") {
    await chrome.storage.session.setAccessLevel({ accessLevel: "TRUSTED_AND_UNTRUSTED_CONTEXTS" });
  }
}

async function resetYouTubeTimerIfSessionChanged(policy: ExtensionPolicy): Promise<void> {
  const sessionKey = policy.sessionActive
    ? `${policy.activeSessionName ?? ""}:${policy.activeSessionEndsAtUtc ?? ""}`
    : "inactive";
  const stored = await chrome.storage.session.get("focusForgeSessionKey");
  if (stored.focusForgeSessionKey !== sessionKey) {
    await chrome.storage.session.set({
      focusForgeSessionKey: sessionKey,
      focusForgeYouTubeSeconds: 0,
    });
  }
}

async function applyPolicy(policy: ExtensionPolicy): Promise<void> {
  await ensureSessionStorageAccess();
  await resetYouTubeTimerIfSessionChanged(policy);
  const previous = await chrome.declarativeNetRequest.getDynamicRules();
  await chrome.declarativeNetRequest.updateDynamicRules({
    removeRuleIds: previous.filter((rule) => rule.id >= DYNAMIC_RULE_START).map((rule) => rule.id),
    addRules: toDynamicRules(policy),
  });
  state.policy = policy;
  state.connected = true;
  state.lastSyncUtc = new Date().toISOString();
  state.error = null;
  await chrome.storage.local.set({ focusForgeState: state, focusForgePolicy: policy });
}

async function nativeRequest<T>(message: { type: string; [key: string]: unknown }): Promise<T> {
  try {
    return await new Promise<T>((resolve, reject) => {
      chrome.runtime.sendNativeMessage(NATIVE_HOST, message, (response) => {
        const error = chrome.runtime.lastError;
        if (error) reject(new Error(error.message));
        else if (!response?.success) reject(new Error(response?.error ?? "Native host rejected the request"));
        else resolve(response.data as T);
      });
    });
  } catch {
    const endpoint = message.type === "getPolicy"
      ? "/api/extension/policy"
      : message.type === "recordBlockedWebsite"
        ? "/api/extension/record-blocked"
        : message.type === "recordWebsiteUsage"
          ? "/api/extension/record-usage"
          : null;
    if (!endpoint) throw new Error("Unsupported extension message type");
    const response = await fetch(`${LOCAL_AGENT_URL}${endpoint}`, {
      method: message.type === "getPolicy" ? "GET" : "POST",
      headers: { "Content-Type": "application/json" },
      body: message.type === "getPolicy" ? undefined : JSON.stringify(message),
    });
    const envelope = (await response.json()) as { success?: boolean; data?: T; error?: string };
    if (!response.ok || !envelope.success) {
      throw new Error(envelope.error ?? `Local agent returned ${response.status}`);
    }
    return envelope.data as T;
  }
}

async function synchronize(): Promise<void> {
  try {
    await applyPolicy(await nativeRequest<ExtensionPolicy>({ type: "getPolicy", version: 1 }));
  } catch (error) {
    state.connected = false;
    state.error = String(error);
    await chrome.storage.local.set({ focusForgeState: state });
  }
}

async function recordActiveWebsiteUsage(): Promise<void> {
  const [tab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
  if (!tab?.url) return;
  let url: URL;
  try { url = new URL(tab.url); } catch { return; }
  if (url.protocol !== "http:" && url.protocol !== "https:") return;
  await nativeRequest({
    type: "recordWebsiteUsage", version: 1,
    domain: url.hostname, activeSeconds: 30,
  });
}

chrome.runtime.onInstalled.addListener(() => {
  void chrome.alarms.create("focusforge-policy-sync", { periodInMinutes: 0.5 });
  void synchronize();
});
chrome.runtime.onStartup.addListener(() => void synchronize());
chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === "focusforge-policy-sync") {
    void synchronize();
    void recordActiveWebsiteUsage().catch(() => undefined);
  }
});
chrome.webNavigation.onBeforeNavigate.addListener((details) => {
  if (details.frameId !== 0 || !state.policy?.sessionActive) return;
  let url: URL;
  try { url = new URL(details.url); } catch { return; }
  const youtubeMode = enumName(state.policy.youTube.policy, ["off", "strict", "guided"] as const);
  if (youtubeMode === "off"
    && (url.hostname === "youtube.com" || url.hostname.endsWith(".youtube.com") || url.hostname === "youtu.be")) {
    void chrome.storage.session.set({ "focusForgeBlocked:youtube-off": url.hostname });
    void nativeRequest({
      type: "recordBlockedWebsite",
      version: 1,
      domain: url.hostname,
      ruleId: null,
    }).catch(() => undefined);
    return;
  }
  if (youtubeMode !== "off" && isYouTubeHost(url.hostname)) {
    // Strict/Guided Study Mode owns YouTube enforcement and reporting.
    return;
  }
  const matching = state.policy.websiteRules
    .filter((rule) => rule.enabled && ruleMatches(url, rule))
    .sort((left) => enumName(left.action, ["allow", "block"] as const) === "allow" ? -1 : 1)[0];
  if (!matching || enumName(matching.action, ["allow", "block"] as const) !== "block") return;
  void chrome.storage.session.set({ [`focusForgeBlocked:${matching.id}`]: url.hostname });
  void nativeRequest({
    type: "recordBlockedWebsite",
    version: 1,
    domain: url.hostname,
    ruleId: matching.id,
  }).catch(() => undefined);
});
chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if (message?.type === "syncPolicy") {
    void synchronize().then(() => sendResponse({ success: true }));
    return true;
  }
  if (message?.type === "websiteBlocked" && typeof message.domain === "string") {
    void nativeRequest({
      type: "recordBlockedWebsite",
      version: 1,
      domain: message.domain,
      ruleId: typeof message.ruleId === "string" ? message.ruleId : null,
    }).catch(() => undefined);
  }
  return false;
});

void synchronize();
