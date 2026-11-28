/// <reference path="./types.ts" />

let timer: number | undefined;

function youtubeMode(policy: YouTubePolicy): "off" | "strict" | "guided" {
  return typeof policy.policy === "number"
    ? (["off", "strict", "guided"] as const)[policy.policy] ?? "off"
    : policy.policy;
}

function videoId(url: URL): string | null {
  if (url.hostname === "youtu.be") return url.pathname.split("/").filter(Boolean)[0] ?? null;
  const parts = url.pathname.split("/").filter(Boolean);
  return url.searchParams.get("v")
    ?? (["shorts", "embed", "live"].includes(parts[0] ?? "") ? parts[1] ?? null : null);
}

function channelKeysFromUrl(url: URL): string[] {
  const parts = url.pathname.split("/").filter(Boolean).map((part) => decodeURIComponent(part));
  if (parts[0] === "channel" && parts[1]) return [parts[1]];
  if (parts[0]?.startsWith("@")) return [parts[0].toLowerCase()];
  if ((parts[0] === "c" || parts[0] === "user") && parts[1]) return [`${parts[0]}:${parts[1].toLowerCase()}`];
  return [];
}

function channelKeysFromDocument(): string[] {
  const keys = new Set<string>();
  const channelId = document.querySelector<HTMLMetaElement>('meta[itemprop="channelId"]')?.content;
  if (channelId) keys.add(channelId);
  document.querySelectorAll<HTMLAnchorElement>(
    'ytd-video-owner-renderer a[href^="/channel/"], ytd-video-owner-renderer a[href^="/@"], #owner a[href^="/channel/"], #owner a[href^="/@"]',
  ).forEach((link) => {
    try {
      for (const key of channelKeysFromUrl(new URL(link.href, location.origin))) keys.add(key);
    } catch { /* ignore malformed page links */ }
  });
  return [...keys];
}

function allowanceIncludes(allowances: string[], candidate: string): boolean {
  if (candidate.startsWith("@") || candidate.startsWith("c:") || candidate.startsWith("user:")) {
    return allowances.some((item) => item.toLowerCase() === candidate.toLowerCase());
  }
  return allowances.includes(candidate);
}

async function waitForVideoChannelKeys(expectedHref: string): Promise<string[]> {
  const existing = channelKeysFromDocument();
  if (existing.length > 0) return existing;
  return new Promise((resolve) => {
    let settled = false;
    const finish = (keys: string[]) => {
      if (settled) return;
      settled = true;
      observer.disconnect();
      window.clearTimeout(timeout);
      resolve(keys);
    };
    const observer = new MutationObserver(() => {
      if (location.href !== expectedHref) return finish([]);
      const keys = channelKeysFromDocument();
      if (keys.length > 0) finish(keys);
    });
    observer.observe(document.documentElement, { childList: true, subtree: true });
    const timeout = window.setTimeout(() => finish(channelKeysFromDocument()), 5_000);
  });
}

function redirectBlocked(reason: string, ruleId = "youtube-study", policy?: ExtensionPolicy): void {
  void chrome.runtime.sendMessage({ type: "websiteBlocked", domain: location.hostname, ruleId });
  const query = new URLSearchParams({ url: location.href, reason, ruleId });
  if (policy?.activeSessionName) query.set("session", policy.activeSessionName);
  if (policy?.activeSessionEndsAtUtc) query.set("endsAt", policy.activeSessionEndsAtUtc);
  location.replace(chrome.runtime.getURL(`blocked.html?${query.toString()}`));
}

function addIndicator(mode: string): void {
  if (document.getElementById("focusforge-study-indicator")) return;
  const indicator = document.createElement("div");
  indicator.id = "focusforge-study-indicator";
  indicator.textContent = `FocusForge · ${mode} Study Mode`;
  Object.assign(indicator.style, {
    position: "fixed", right: "16px", bottom: "16px", zIndex: "2147483647",
    padding: "9px 12px", borderRadius: "999px", color: "#fff",
    background: "#5b4bc4", font: "600 12px system-ui", boxShadow: "0 8px 28px #0006",
  });
  document.documentElement.append(indicator);
}

function applyGuided(policy: YouTubePolicy): void {
  const styleId = "focusforge-guided-style";
  let style = document.getElementById(styleId) as HTMLStyleElement | null;
  if (!style) {
    style = document.createElement("style");
    style.id = styleId;
    document.documentElement.append(style);
  }
  const selectors = [
    "ytd-rich-grid-renderer",
    "ytd-browse[page-subtype='home']",
    "ytd-guide-entry-renderer a[title='Shorts']",
    "ytd-reel-shelf-renderer",
  ];
  if (policy.hideRecommendations) selectors.push("#related", "ytd-watch-next-secondary-results-renderer");
  if (policy.hideComments) selectors.push("#comments");
  style.textContent = `${selectors.join(",")} { display: none !important; }`;
  if (policy.disableAutoplay) {
    const video = document.querySelector("video");
    if (video) video.autoplay = false;
  }
}

async function enforce(): Promise<void> {
  const hostname = location.hostname.toLowerCase();
  if (hostname !== "youtube.com" && !hostname.endsWith(".youtube.com") && hostname !== "youtu.be") return;
  const stored = await chrome.storage.local.get("focusForgePolicy");
  const policy = stored.focusForgePolicy as ExtensionPolicy | undefined;
  if (!policy?.sessionActive) {
    if (timer) {
      window.clearInterval(timer);
      timer = undefined;
    }
    document.getElementById("focusforge-study-indicator")?.remove();
    document.getElementById("focusforge-guided-style")?.remove();
    return;
  }
  const mode = youtubeMode(policy.youTube);
  if (mode === "off") return redirectBlocked("YouTube Study Mode is off", "youtube-off", policy);
  if (location.pathname.startsWith("/shorts")) return redirectBlocked("YouTube Shorts are disabled", "youtube-study", policy);

  if (mode === "strict") {
    const url = new URL(location.href);
    const expectedHref = location.href;
    const currentVideo = videoId(url);
    const playlist = url.searchParams.get("list");
    let channelKeys = [...channelKeysFromUrl(url), ...channelKeysFromDocument()];
    let allowed = Boolean((currentVideo && policy.youTube.allowedVideoIds.includes(currentVideo))
      || (playlist && policy.youTube.allowedPlaylistIds.includes(playlist))
      || channelKeys.some((channel) => allowanceIncludes(policy.youTube.allowedChannelIds, channel)));
    if (!allowed && currentVideo && policy.youTube.allowedChannelIds.length > 0 && channelKeys.length === 0) {
      channelKeys = await waitForVideoChannelKeys(expectedHref);
      if (location.href !== expectedHref) return;
      allowed = channelKeys.some((channel) => allowanceIncludes(policy.youTube.allowedChannelIds, channel));
    }
    if (!allowed) return redirectBlocked("This YouTube content is not on your study allowlist", "youtube-study", policy);
  } else {
    applyGuided(policy.youTube);
  }
  addIndicator(mode === "strict" ? "Strict" : "Guided");

  if (timer) window.clearInterval(timer);
  timer = window.setInterval(() => {
    const video = document.querySelector("video");
    if (!video || video.paused || document.hidden) return;
    void chrome.storage.session?.get("focusForgeYouTubeSeconds").then((value) => {
      const seconds = Number(value.focusForgeYouTubeSeconds ?? 0) + 1;
      void chrome.storage.session?.set({ focusForgeYouTubeSeconds: seconds });
      if (seconds >= policy.youTube.viewingLimitMinutes * 60) {
        redirectBlocked("Your educational viewing limit has been reached", "youtube-time-limit", policy);
      }
    }).catch(() => undefined);
  }, 1000);
}

chrome.storage.onChanged.addListener((changes, areaName) => {
  if (areaName === "local" && changes.focusForgePolicy) void enforce();
});
document.addEventListener("yt-navigate-finish", () => void enforce());
window.addEventListener("popstate", () => void enforce());
document.addEventListener("DOMContentLoaded", () => void enforce());
void enforce();
