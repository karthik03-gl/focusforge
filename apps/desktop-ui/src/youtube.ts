export type YouTubeAllowanceKind = "video" | "channel" | "playlist";

function asYouTubeUrl(rawValue: string): URL | null {
  let value = rawValue.trim();
  if (/^(?:www\.|m\.|music\.)?youtube\.com\//i.test(value) || /^youtu\.be\//i.test(value)) {
    value = `https://${value}`;
  }
  try {
    const url = new URL(value);
    const host = url.hostname.toLowerCase().replace(/^www\./, "");
    return host === "youtube.com" || host.endsWith(".youtube.com") || host === "youtu.be" ? url : null;
  } catch {
    return null;
  }
}

function pathParts(url: URL): string[] {
  return url.pathname.split("/").filter(Boolean).map((part) => decodeURIComponent(part));
}

export function normalizeYouTubeAllowance(kind: YouTubeAllowanceKind, rawValue: string): string {
  const value = rawValue.trim();
  if (!value) throw new Error("Paste a YouTube link or enter a content ID.");

  const url = asYouTubeUrl(value);
  if (url) {
    const host = url.hostname.toLowerCase().replace(/^www\./, "");
    const parts = pathParts(url);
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

    if (parts[0] === "channel" && parts[1] && /^[A-Za-z0-9_-]{1,128}$/.test(parts[1])) return parts[1];
    if (parts[0]?.startsWith("@") && /^@[A-Za-z0-9._-]{3,100}$/.test(parts[0])) return parts[0].toLowerCase();
    if ((parts[0] === "c" || parts[0] === "user") && parts[1] && /^[A-Za-z0-9._-]{1,100}$/.test(parts[1])) {
      return `${parts[0]}:${parts[1].toLowerCase()}`;
    }
    throw new Error("Paste a YouTube channel page link, channel ID, or @handle.");
  }

  if (kind === "channel") {
    if (/^@[A-Za-z0-9._-]{3,100}$/.test(value)) return value.toLowerCase();
    if (/^(?:c|user):[A-Za-z0-9._-]{1,100}$/.test(value)) return value.toLowerCase();
  }
  if (/^[A-Za-z0-9_-]{1,128}$/.test(value)) return value;
  throw new Error(`Enter a valid YouTube ${kind} link or ID.`);
}

export function youtubeAllowancePlaceholder(kind: YouTubeAllowanceKind): string {
  if (kind === "video") return "Paste a video link or video ID";
  if (kind === "playlist") return "Paste a playlist link or playlist ID";
  return "Paste a channel link, channel ID, or @handle";
}
