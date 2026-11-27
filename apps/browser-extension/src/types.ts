interface WebsiteRule {
  id: string;
  kind: "domain" | "urlPrefix" | "wildcard" | number;
  value: string;
  action: "allow" | "block" | number;
  enabled: boolean;
  category?: string | null;
}

interface YouTubePolicy {
  policy: "off" | "strict" | "guided" | number;
  viewingLimitMinutes: number;
  hideHome: boolean;
  hideRecommendations: boolean;
  hideComments: boolean;
  disableAutoplay: boolean;
  allowedVideoIds: string[];
  allowedChannelIds: string[];
  allowedPlaylistIds: string[];
}

interface ExtensionPolicy {
  revision: number;
  sessionActive: boolean;
  websiteRules: WebsiteRule[];
  youTube: YouTubePolicy;
  activeSessionName?: string | null;
  activeSessionEndsAtUtc?: string | null;
}

interface ExtensionState {
  connected: boolean;
  lastSyncUtc: string | null;
  error: string | null;
  policy: ExtensionPolicy | null;
}
