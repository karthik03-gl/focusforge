/// <reference path="./types.ts" />

let timer: number | undefined;

function youtubeMode(policy: YouTubePolicy): "off" | "strict" | "guided" {
  return typeof policy.policy === "number"
    ? (["off", "strict", "guided"] as const)[policy.policy] ?? "off"
    : policy.policy;
}

function videoId(url: URL): string | null {
  if (url.hostname === "youtu.be") return url.pathname.split("/").filter(Boolean)[0] ?? null;
  return url.searchParams.get("v");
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
  if (!location.hostname.endsWith("youtube.com") && location.hostname !== "youtu.be") return;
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
    const currentVideo = videoId(url);
    const playlist = url.searchParams.get("list");
    const channel = document.querySelector<HTMLMetaElement>('meta[itemprop="channelId"]')?.content ?? null;
    const allowed = (currentVideo && policy.youTube.allowedVideoIds.includes(currentVideo))
      || (playlist && policy.youTube.allowedPlaylistIds.includes(playlist))
      || (channel && policy.youTube.allowedChannelIds.includes(channel));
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
