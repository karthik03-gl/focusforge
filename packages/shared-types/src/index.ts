export type WebsiteRuleKind = "domain" | "url-prefix" | "wildcard";
export type RuleAction = "allow" | "block";

export interface WebsiteRule {
  id: string;
  kind: WebsiteRuleKind;
  value: string;
  action: RuleAction;
  enabled: boolean;
}

export interface ApplicationRule {
  id: string;
  executablePath: string;
  action: RuleAction;
  enabled: boolean;
}

export interface PolicySnapshot {
  revision: number;
  sessionActive: boolean;
  websiteRules: readonly WebsiteRule[];
  applicationRules: readonly ApplicationRule[];
}

export interface PolicyDecision {
  action: RuleAction;
  ruleId?: string;
  reason: string;
}

const DEFAULT_ALLOW: PolicyDecision = {
  action: "allow",
  reason: "No active blocking rule matched",
};

function normalizeHost(host: string): string {
  return host.trim().toLowerCase().replace(/^\.+|\.+$/g, "");
}

function domainMatches(host: string, ruleDomain: string): boolean {
  const normalizedHost = normalizeHost(host);
  const normalizedRule = normalizeHost(ruleDomain.replace(/^\*\./, ""));
  return normalizedHost === normalizedRule || normalizedHost.endsWith(`.${normalizedRule}`);
}

function wildcardToRegExp(pattern: string): RegExp {
  const escaped = pattern
    .replace(/[.+?^${}()|[\]\\]/g, "\\$&")
    .replace(/\*/g, ".*");
  return new RegExp(`^${escaped}$`, "i");
}

function websiteRuleMatches(url: URL, rule: WebsiteRule): boolean {
  switch (rule.kind) {
    case "domain":
      return domainMatches(url.hostname, rule.value);
    case "url-prefix": {
      const normalizedPrefix = rule.value.trim().toLowerCase();
      return url.href.toLowerCase().startsWith(normalizedPrefix);
    }
    case "wildcard":
      return wildcardToRegExp(rule.value.trim()).test(url.href);
  }
}

export function decideWebsite(rawUrl: string, policy: PolicySnapshot): PolicyDecision {
  if (!policy.sessionActive) return DEFAULT_ALLOW;

  let url: URL;
  try {
    url = new URL(rawUrl);
  } catch {
    return { action: "allow", reason: "Invalid or unsupported URL" };
  }

  if (url.protocol !== "http:" && url.protocol !== "https:") {
    return { action: "allow", reason: "Only HTTP(S) navigation is evaluated" };
  }

  const matches = policy.websiteRules.filter(
    (rule) => rule.enabled && websiteRuleMatches(url, rule),
  );
  const exception = matches.find((rule) => rule.action === "allow");
  if (exception) {
    return { action: "allow", ruleId: exception.id, reason: "Explicit exception matched" };
  }

  const blocked = matches.find((rule) => rule.action === "block");
  return blocked
    ? { action: "block", ruleId: blocked.id, reason: "Active website rule matched" }
    : DEFAULT_ALLOW;
}

function normalizeWindowsPath(value: string): string {
  return value.trim().replace(/\//g, "\\").replace(/\\+/g, "\\").toLowerCase();
}

export function decideApplication(
  executablePath: string,
  policy: PolicySnapshot,
  isSystemProtected: (path: string) => boolean = () => false,
): PolicyDecision {
  if (!policy.sessionActive) return DEFAULT_ALLOW;
  if (isSystemProtected(executablePath)) {
    return { action: "allow", reason: "Mandatory system safety exclusion" };
  }

  const normalizedPath = normalizeWindowsPath(executablePath);
  const matches = policy.applicationRules.filter(
    (rule) => rule.enabled && normalizeWindowsPath(rule.executablePath) === normalizedPath,
  );
  const exception = matches.find((rule) => rule.action === "allow");
  if (exception) {
    return { action: "allow", ruleId: exception.id, reason: "Explicit exception matched" };
  }

  const blocked = matches.find((rule) => rule.action === "block");
  return blocked
    ? { action: "block", ruleId: blocked.id, reason: "Active application rule matched" }
    : DEFAULT_ALLOW;
}

