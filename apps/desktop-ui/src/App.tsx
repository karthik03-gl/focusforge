import { invoke } from "@tauri-apps/api/core";
import {
  Activity, AppWindow, Blocks, Clock3, Focus, LayoutDashboard,
  BarChart3, CalendarClock, Globe2, LockKeyhole, Play, Plus, RefreshCw,
  ShieldCheck, ShieldOff, Square, Trash2, Youtube,
} from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { normalizeYouTubeAllowance, youtubeAllowancePlaceholder, type YouTubeAllowanceKind } from "./youtube";

interface ServiceHealth {
  status: "healthy" | "degraded";
  startedAtUtc: string;
  lastPolicyRefreshUtc: string;
  lastProcessScanUtc: string;
  policyRevision: number;
  blockedAttemptsSinceStart: number;
  lastError: string | null;
}

interface ApplicationRule {
  id: string;
  executablePath: string;
  action: "allow" | "block";
  enabled: boolean;
}

interface FocusSession {
  id: string;
  name: string;
  startsAtUtc: string;
  endsAtUtc: string;
  locked: boolean;
  preset: string | null;
  goal: string | null;
  focusMinutes: number;
  breakMinutes: number;
  breakActive: boolean;
}

interface SessionHistory { id: string; name: string; preset: string | null; goal: string | null; notes: string | null; startsAtUtc: string; endsAtUtc: string; durationMinutes: number }

interface PolicyDetails {
  rules: ApplicationRule[];
  websiteRules: WebsiteRule[];
  youTube: YouTubePolicy;
  schedules: Schedule[];
  analytics: Analytics;
  extension: { connected: boolean; lastSeenUtc: string | null };
  managedAdultFilter: { enabled: boolean; lastSuccessUtc: string | null; count: number; source: string | null; lastError: string | null };
  alwaysOn: boolean;
  activeSession: FocusSession | null;
  history: SessionHistory[];
}

interface WebsiteRule { id: string; kind: string; value: string; action: string; enabled: boolean; category: string | null }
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
interface Schedule { id: string; name: string; timeZoneId: string; daysOfWeekMask: number; startMinuteOfDay: number; durationMinutes: number; locked: boolean }
interface UsageItem { target: string; activeSeconds: number }
interface Analytics { blockedLast7Days: number; applicationBlocks: number; websiteBlocks: number; processUsageSeconds: number; websiteUsageSeconds: number; topApplications: UsageItem[]; topWebsites: UsageItem[] }

interface RunningApplication {
  name: string;
  executablePath: string;
}

interface BlockedAttempt {
  id: number;
  occurredAtUtc: string;
  kind: string;
  target: string;
  ruleId: string | null;
}

const sections = [
  ["overview", LayoutDashboard, "Overview"],
  ["sessions", Focus, "Focus sessions"],
  ["applications", Blocks, "Application rules"],
  ["attempts", Activity, "Blocked attempts"],
  ["websites", Globe2, "Website rules"],
  ["youtube", Youtube, "Study Mode"],
  ["schedules", CalendarClock, "Schedules"],
] as const;

const dayLabels = [
  [1, "Sun"],
  [2, "Mon"],
  [4, "Tue"],
  [8, "Wed"],
  [16, "Thu"],
  [32, "Fri"],
  [64, "Sat"],
] as const;

function normalizeYouTubeMode(policy: YouTubePolicy["policy"]): "off" | "strict" | "guided" {
  return typeof policy === "number"
    ? (["off", "strict", "guided"] as const)[policy] ?? "off"
    : policy;
}

function formatDaysMask(mask: number): string {
  if (mask === 127) return "Every day";
  if (mask === 62) return "Weekdays";
  if (mask === 65) return "Weekends";
  const active = dayLabels.filter(([bit]) => (mask & bit) !== 0).map(([, label]) => label);
  return active.length > 0 ? active.join(", ") : "Custom";
}

const isTauriRuntime = "__TAURI_INTERNALS__" in window;

async function request<T>(operation: string, payload?: Record<string, unknown>): Promise<T> {
  if (isTauriRuntime) {
    return invoke<T>("service_request", { operation, payload: payload ?? null });
  }
  let response: Response;
  try {
    response = await fetch("/api/request", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ version: 1, operation, payload: payload ?? null }),
    });
  } catch {
    throw new Error("FocusForge background agent is not running. Start it with scripts\\Start-FocusForge.ps1.");
  }
  const contentType = response.headers.get("content-type") ?? "";
  if (!contentType.includes("application/json")) {
    throw new Error("FocusForge background agent is not running. Start it with scripts\\Start-FocusForge.ps1.");
  }
  const envelope = (await response.json()) as { success?: boolean; data?: T; error?: string };
  if (!response.ok || !envelope.success) {
    throw new Error(envelope.error ?? `Request failed (${response.status})`);
  }
  return envelope.data as T;
}

function formatTime(value?: string) {
  if (!value || value.startsWith("1970-")) return "Not yet";
  return new Intl.DateTimeFormat(undefined, {
    hour: "2-digit", minute: "2-digit", second: "2-digit",
  }).format(new Date(value));
}

function fileName(path: string) {
  return path.split(/[\\/]/).at(-1) ?? path;
}

export default function App() {
  const [health, setHealth] = useState<ServiceHealth | null>(null);
  const [policy, setPolicy] = useState<PolicyDetails>({
    rules: [], websiteRules: [], schedules: [], activeSession: null, history: [], alwaysOn: false,
    youTube: { policy: "off", viewingLimitMinutes: 45, hideHome: true, hideRecommendations: true, hideComments: true, disableAutoplay: true, allowedVideoIds: [], allowedChannelIds: [], allowedPlaylistIds: [] },
    analytics: { blockedLast7Days: 0, applicationBlocks: 0, websiteBlocks: 0, processUsageSeconds: 0, websiteUsageSeconds: 0, topApplications: [], topWebsites: [] },
    extension: { connected: false, lastSeenUtc: null },
    managedAdultFilter: { enabled: false, lastSuccessUtc: null, count: 0, source: null, lastError: null },
  });
  const [applications, setApplications] = useState<RunningApplication[]>([]);
  const [attempts, setAttempts] = useState<BlockedAttempt[]>([]);
  const [activeSection, setActiveSection] = useState<string>("overview");
  const [selectedPath, setSelectedPath] = useState("");
  const [customAppPath, setCustomAppPath] = useState("");
  const [appAction, setAppAction] = useState<"block" | "allow">("block");
  const [duration, setDuration] = useState(25);
  const [sessionName, setSessionName] = useState("Deep Work");
  const [sessionPreset, setSessionPreset] = useState("Deep Work");
  const [sessionGoal, setSessionGoal] = useState("");
  const [pomodoro, setPomodoro] = useState(false);
  const [sessionLocked, setSessionLocked] = useState(false);
  const [websiteValue, setWebsiteValue] = useState("");
  const [websiteKind, setWebsiteKind] = useState("domain");
  const [websiteAction, setWebsiteAction] = useState("block");
  const [blocklistName, setBlocklistName] = useState("My list");
  const [blocklistContent, setBlocklistContent] = useState("");
  const [youTubeMode, setYouTubeMode] = useState("off");
  const [youTubeLimit, setYouTubeLimit] = useState(45);
  const [youTubeHideHome, setYouTubeHideHome] = useState(true);
  const [youTubeHideRecs, setYouTubeHideRecs] = useState(true);
  const [youTubeHideComments, setYouTubeHideComments] = useState(true);
  const [youTubeDisableAutoplay, setYouTubeDisableAutoplay] = useState(true);
  const [youTubeFormSynced, setYouTubeFormSynced] = useState(false);
  const [allowanceKind, setAllowanceKind] = useState<YouTubeAllowanceKind>("video");
  const [allowanceId, setAllowanceId] = useState("");
  const [scheduleName, setScheduleName] = useState("Weekday focus");
  const [scheduleTime, setScheduleTime] = useState("09:00");
  const [scheduleDuration, setScheduleDuration] = useState(60);
  const [scheduleDaysMask, setScheduleDaysMask] = useState(62);
  const [scheduleLocked, setScheduleLocked] = useState(true);
  const [loading, setLoading] = useState(true);
  const [mutating, setMutating] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [now, setNow] = useState(Date.now());

  const refresh = useCallback(async (quiet = false) => {
    if (!quiet) setLoading(true);
    try {
      const [nextHealth, nextPolicy, nextApps, nextAttempts] = await Promise.all([
        request<ServiceHealth>("health.get"),
        request<PolicyDetails>("policy.getDetails"),
        request<RunningApplication[]>("apps.listRunning"),
        request<BlockedAttempt[]>("attempts.listRecent"),
      ]);
      setHealth(nextHealth);
      setPolicy(nextPolicy);
      if (!youTubeFormSynced) {
        setYouTubeMode(normalizeYouTubeMode(nextPolicy.youTube.policy));
        setYouTubeLimit(nextPolicy.youTube.viewingLimitMinutes);
        setYouTubeHideHome(nextPolicy.youTube.hideHome ?? true);
        setYouTubeHideRecs(nextPolicy.youTube.hideRecommendations ?? true);
        setYouTubeHideComments(nextPolicy.youTube.hideComments ?? true);
        setYouTubeDisableAutoplay(nextPolicy.youTube.disableAutoplay ?? true);
        setYouTubeFormSynced(true);
      }
      setApplications(nextApps);
      setAttempts(nextAttempts);
      setError(null);
    } catch (cause) {
      setHealth(null);
      setError(cause instanceof Error ? cause.message : String(cause));
    } finally {
      if (!quiet) setLoading(false);
    }
  }, [youTubeFormSynced]);

  useEffect(() => {
    void refresh();
    const refreshTimer = window.setInterval(() => void refresh(true), 5_000);
    const clockTimer = window.setInterval(() => setNow(Date.now()), 1_000);
    return () => { window.clearInterval(refreshTimer); window.clearInterval(clockTimer); };
  }, [refresh]);

  const act = useCallback(async (operation: string, payload?: Record<string, unknown>): Promise<boolean> => {
    setMutating(true);
    setMessage(null);
    setError(null);
    try {
      await request(operation, payload);
      setMessage(operation === "agent.stop"
        ? "Background agent is stopping."
        : "Saved. The protection service has applied the new policy.");
      if (operation === "agent.stop") {
        setHealth(null);
      } else {
        await refresh(true);
      }
      return true;
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : String(cause));
      return false;
    } finally {
      setMutating(false);
    }
  }, [refresh]);

  const connected = health?.status === "healthy";
  const remaining = useMemo(() => {
    if (!policy.activeSession) return null;
    const seconds = Math.max(0, Math.ceil((new Date(policy.activeSession.endsAtUtc).getTime() - now) / 1000));
    const hours = Math.floor(seconds / 3600);
    const minutes = Math.floor((seconds % 3600) / 60);
    const secs = seconds % 60;
    return `${hours ? `${hours}:` : ""}${String(minutes).padStart(2, "0")}:${String(secs).padStart(2, "0")}`;
  }, [policy.activeSession, now]);

  const activeYouTubeMode = normalizeYouTubeMode(policy.youTube.policy);
  const targetAppPath = customAppPath.trim() || selectedPath;
  const lockedSessionActive = Boolean(policy.activeSession?.locked);
  const canMutate = connected && !mutating && !lockedSessionActive;

  const addYouTubeAllowance = useCallback(async () => {
    try {
      const contentId = normalizeYouTubeAllowance(allowanceKind, allowanceId);
      if (youTubeMode === "off") {
        const enabled = await act("youtube.setPolicy", {
          policy: "strict",
          viewingLimitMinutes: youTubeLimit,
          hideHome: youTubeHideHome,
          hideRecommendations: youTubeHideRecs,
          hideComments: youTubeHideComments,
          disableAutoplay: youTubeDisableAutoplay,
        });
        if (!enabled) return;
        setYouTubeMode("strict");
      }
      if (await act("youtube.addAllowance", { kind: allowanceKind, contentId })) setAllowanceId("");
    } catch (cause) {
      setMessage(null);
      setError(cause instanceof Error ? cause.message : String(cause));
    }
  }, [act, allowanceId, allowanceKind, youTubeDisableAutoplay, youTubeHideComments, youTubeHideHome, youTubeHideRecs, youTubeLimit, youTubeMode]);

  const jumpToSection = useCallback((sectionId: string) => {
    setActiveSection(sectionId);
    document.getElementById(sectionId)?.scrollIntoView({ behavior: "smooth", block: "start" });
  }, []);

  return (
    <div className="app-shell">
      <aside className="sidebar">
        <div className="brand">
          <span className="brand-mark"><img src="/focusforge-logo.png" alt="" /></span>
          <span className="brand-copy"><strong>FocusForge</strong><small>Focus control</small></span>
        </div>
        <nav aria-label="Dashboard sections">
          {sections.map(([id, Icon, label]) => (
            <button
              className={activeSection === id ? "nav-item active" : "nav-item"}
              key={id}
              type="button"
              onClick={() => jumpToSection(id)}
            >
              <Icon size={18} /><span>{label}</span>{activeSection === id && <span className="active-dot" />}
            </button>
          ))}
        </nav>
        <div className="sidebar-status">
          <span className={connected ? "status-orb online" : "status-orb"} />
          <div><strong>{connected ? "Service connected" : "Service unavailable"}</strong><span>{isTauriRuntime ? "Windows protection layer" : "Local background agent"}</span></div>
        </div>
      </aside>

      <main>
        <header id="overview">
          <div><p className="eyebrow">Dashboard</p><h1>Focus control</h1><p className="subtitle">Manage sessions, blocking rules, and schedules from one place.</p></div>
          <div className="header-actions">
            {!isTauriRuntime && connected && (
              <button className="refresh stop-agent" disabled={mutating || lockedSessionActive} title={lockedSessionActive ? "Cannot stop agent during Locked Mode" : "Stop the background FocusForge agent"} onClick={() => void act("agent.stop")} type="button">
                <Square size={14} />Stop agent
              </button>
            )}
            <button className="refresh" onClick={() => void refresh()} disabled={loading} type="button"><RefreshCw size={16} className={loading ? "spinning" : ""} />Refresh</button>
          </div>
        </header>

        <section className={connected ? "hero-card protected" : "hero-card disconnected"}>
          <div className="hero-icon">{connected ? <ShieldCheck size={36} /> : <ShieldOff size={36} />}</div>
          <div className="hero-copy">
            <span className="section-label">System status</span>
            <h2>{policy.activeSession ? policy.activeSession.breakActive ? `${policy.activeSession.name} break` : `${policy.activeSession.name} is active` : policy.alwaysOn ? "Always-on protection is active" : connected ? "Protection is ready" : "Protection needs attention"}</h2>
            <p>{policy.activeSession ? `${policy.rules.length + policy.websiteRules.length} rules remain active when this window is closed.` : "Start a session when you are ready. Your saved rules will be applied automatically."}</p>
          </div>
          <div className="hero-meta"><span>{policy.activeSession ? "Time remaining" : connected ? "Healthy" : "Disconnected"}</span><strong>{remaining ?? health?.blockedAttemptsSinceStart ?? 0}</strong><small>{policy.activeSession ? "current session" : "blocked since start"}</small></div>
        </section>

        {error && <div className="notice error" role="alert">{error}</div>}
        {connected && !policy.extension.connected && <div className="notice warning" role="status"><strong>Browser protection is offline.</strong> Enable the FocusForge extension in Chrome or Edge, then reload it. Portable mode connects directly to this local agent.</div>}
        {message && <div className="notice success" role="status">{message}</div>}

        <section className="metric-grid" aria-label="Service metrics">
          <article className="metric-card"><div className="metric-icon green"><Activity size={18} /></div><span>Last process scan</span><strong>{formatTime(health?.lastProcessScanUtc)}</strong><small>One-second fallback scan</small></article>
          <article className="metric-card"><div className="metric-icon violet"><Blocks size={18} /></div><span>Active rules</span><strong>{policy.rules.length}</strong><small>Exact executable paths</small></article>
          <article className="metric-card"><div className="metric-icon amber"><Clock3 size={18} /></div><span>Policy refresh</span><strong>{formatTime(health?.lastPolicyRefreshUtc)}</strong><small>SQLite-backed snapshot</small></article>
          <article className="metric-card"><div className="metric-icon violet"><Globe2 size={18} /></div><span>Browser extension</span><strong>{policy.extension.connected ? "Connected" : "Missing"}</strong><small>{policy.extension.lastSeenUtc ? `Seen ${formatTime(policy.extension.lastSeenUtc)}` : "No heartbeat received"}</small></article>
        </section>

        <section className="control-grid">
          <article className="panel control-panel" id="applications">
            <div className="panel-heading"><div><span className="section-label">Applications</span><h3>Application rules</h3></div></div>
            <label className="field-label" htmlFor="application">Running application</label>
            <div className="input-row">
              <select id="application" value={selectedPath} onChange={(event) => { setSelectedPath(event.target.value); setCustomAppPath(""); }} disabled={!connected || mutating}>
                <option value="">Select a running application…</option>
                {applications.map((app) => <option value={app.executablePath} key={app.executablePath}>{app.name} — {app.executablePath}</option>)}
              </select>
              <select aria-label="Application rule action" value={appAction} onChange={(event) => setAppAction(event.target.value as "block" | "allow")} disabled={!connected || mutating}>
                <option value="block">Block</option>
                <option value="allow">Allow</option>
              </select>
            </div>
            <label className="field-label" htmlFor="custom-app-path">Or enter exact .exe path</label>
            <div className="input-row">
              <input id="custom-app-path" placeholder="C:\Games\Example\game.exe" value={customAppPath} onChange={(event) => setCustomAppPath(event.target.value)} disabled={!canMutate} />
              <button className="primary" type="button" disabled={!targetAppPath || !canMutate} onClick={() => { void act("applicationRule.upsert", { executablePath: targetAppPath, action: appAction }).then((ok) => { if (ok) { setSelectedPath(""); setCustomAppPath(""); } }); }}><Plus size={16} />{appAction === "allow" ? "Add allow" : "Add block"}</button>
            </div>
            <div className="rule-list">
              {policy.rules.length === 0 && <p className="empty">No application rules yet.</p>}
              {policy.rules.map((rule) => (
                <div className="rule-row" key={rule.id} title={rule.executablePath}>
                  <span className="layer-badge ready"><AppWindow size={17} /></span>
                  <div><strong>{fileName(rule.executablePath)}</strong><small>{rule.action} · {rule.executablePath}</small></div>
                  <button className="icon-button" aria-label={`Remove ${fileName(rule.executablePath)}`} type="button" disabled={!canMutate} onClick={() => void act("applicationRule.remove", { ruleId: rule.id })}><Trash2 size={15} /></button>
                </div>
              ))}
            </div>
          </article>

          <article className="panel control-panel" id="sessions">
            <div className="panel-heading"><div><span className="section-label">Session</span><h3>{policy.activeSession ? "Session in progress" : "Start a focus session"}</h3></div></div>
            <button className={policy.alwaysOn ? "always-on active" : "always-on"} type="button" disabled={!canMutate} onClick={() => void act("protection.setAlwaysOn", { enabled: !policy.alwaysOn })}><ShieldCheck size={15} />24/7 protection {policy.alwaysOn ? "on" : "off"}</button>
            {policy.activeSession ? (
              <div className="session-active"><div className="session-clock">{remaining}</div><strong>{policy.activeSession.name}{policy.activeSession.breakActive ? " · Break" : ""}</strong>{policy.activeSession.goal && <p className="session-goal">{policy.activeSession.goal}</p>}<small>Ends at {formatTime(policy.activeSession.endsAtUtc)}</small><button className="danger" type="button" disabled={mutating || policy.activeSession.locked} onClick={() => void act("session.stop")}><Square size={15} />Stop session</button></div>
            ) : (
              <div className="session-form">
                <label className="field-label" htmlFor="session-preset">Preset</label>
                <select id="session-preset" value={sessionPreset} onChange={(event) => { setSessionPreset(event.target.value); setSessionName(event.target.value === "Custom Session" ? "Custom Session" : event.target.value); }} disabled={!connected || mutating}>{["Deep Work", "College Study", "GATE Preparation", "Programming", "Reading", "Sleep", "Custom Session"].map((preset) => <option key={preset}>{preset}</option>)}</select>
                <label className="field-label" htmlFor="session-name">Session name</label>
                <input id="session-name" value={sessionName} maxLength={120} onChange={(event) => setSessionName(event.target.value)} disabled={!connected || mutating} />
                <label className="field-label" htmlFor="duration">Duration</label>
                <select id="duration" value={duration} onChange={(event) => setDuration(Number(event.target.value))} disabled={!connected || mutating}>
                  {[25, 45, 60, 90, 120].map((minutes) => <option value={minutes} key={minutes}>{minutes} minutes</option>)}
                </select>
                <label className="field-label" htmlFor="session-goal">Focus goal</label>
                <input id="session-goal" value={sessionGoal} maxLength={500} placeholder="What will you finish?" onChange={(event) => setSessionGoal(event.target.value)} disabled={!connected || mutating} />
                <label className="check-row"><input type="checkbox" checked={pomodoro} disabled={!connected || mutating} onChange={(event) => { setPomodoro(event.target.checked); if (event.target.checked && duration < 30) setDuration(60); }} />25/5 Pomodoro cycles</label>
                <label className="check-row"><input type="checkbox" checked={sessionLocked} disabled={!connected || mutating} onChange={(event) => setSessionLocked(event.target.checked)} /><LockKeyhole size={14} />Locked Mode (cannot stop early)</label>
                <button className="primary wide" type="button" disabled={!connected || mutating || !sessionName.trim()} onClick={() => void act("session.start", { name: sessionName.trim(), durationMinutes: duration, locked: sessionLocked, preset: sessionPreset, goal: sessionGoal.trim() || null, focusMinutes: pomodoro ? 25 : 0, breakMinutes: pomodoro ? 5 : 0 })}><Play size={16} />Start focus session</button>
                {policy.rules.length + policy.websiteRules.length === 0 && <small className="hint">Tip: add app/website rules or use YouTube Study Mode.</small>}
              </div>
            )}
          </article>
        </section>

        <section className="feature-grid">
          <article className="panel" id="websites">
            <div className="panel-heading"><div><span className="section-label">Websites</span><h3>Website rules</h3></div><Globe2 size={19} /></div>
            <p className="filter-meta">Domain rules apply in every browser when the Windows service is installed. URL-prefix, wildcard, block-page, and Study Mode features require the browser extension.</p>
            <div className="form-grid three"><select aria-label="Website rule kind" value={websiteKind} disabled={!canMutate} onChange={(event) => setWebsiteKind(event.target.value)}><option value="domain">Domain</option><option value="urlPrefix">URL prefix</option><option value="wildcard">Wildcard</option></select><input aria-label="Website value" placeholder="example.com" value={websiteValue} disabled={!canMutate} onChange={(event) => setWebsiteValue(event.target.value)} /><select aria-label="Website action" value={websiteAction} disabled={!canMutate} onChange={(event) => setWebsiteAction(event.target.value)}><option value="block">Block</option><option value="allow">Allow</option></select></div>
            <button className="primary compact" type="button" disabled={!websiteValue.trim() || !canMutate} onClick={() => { void act("websiteRule.upsert", { kind: websiteKind, value: websiteValue.trim(), action: websiteAction, category: "Custom" }).then((ok) => { if (ok) setWebsiteValue(""); }); }}><Plus size={15} />Add website rule</button>
            <div className="category-row">{["adult", "social", "entertainment", "gambling", "games", "shopping", "news"].map((category) => { const enabled = policy.websiteRules.some((rule) => rule.category === `Built-in:${category}`); return <button className={enabled ? "category active" : "category"} key={category} type="button" disabled={!canMutate} onClick={() => void act("category.set", { category, enabled: !enabled })}>{enabled ? "✓ " : "+ "}{category}</button>; })}</div>
            {policy.managedAdultFilter.enabled && <p className="filter-meta">Managed adult list: {policy.managedAdultFilter.count || "updating"} domains · {policy.managedAdultFilter.lastSuccessUtc ? `updated ${new Date(policy.managedAdultFilter.lastSuccessUtc).toLocaleDateString()}` : "waiting for first update"}{policy.managedAdultFilter.lastError ? ` · warning: ${policy.managedAdultFilter.lastError}` : ""}</p>}
            <details className="importer"><summary>Import a domain or hosts list</summary><input value={blocklistName} maxLength={40} disabled={!canMutate} onChange={(event) => setBlocklistName(event.target.value)} placeholder="List name" /><textarea value={blocklistContent} maxLength={12000} disabled={!canMutate} onChange={(event) => setBlocklistContent(event.target.value)} placeholder={"example.com\n0.0.0.0 distracting.example"} /><button className="secondary compact" type="button" disabled={!blocklistName.trim() || !blocklistContent.trim() || !canMutate} onClick={() => { void act("blocklist.import", { name: blocklistName.trim(), content: blocklistContent, action: "block" }).then((ok) => { if (ok) setBlocklistContent(""); }); }}>Import list</button></details>
            <div className="rule-list">{policy.websiteRules.map((rule) => <div className="rule-row" key={rule.id}><span className="layer-badge ready"><Globe2 size={16} /></span><div><strong>{rule.value}</strong><small>{rule.action} · {rule.kind}</small></div><button className="icon-button" aria-label={`Remove ${rule.value}`} type="button" disabled={!canMutate} onClick={() => void act("websiteRule.remove", { ruleId: rule.id })}><Trash2 size={15} /></button></div>)}</div>
          </article>

          <article className="panel" id="youtube">
            <div className="panel-heading"><div><span className="section-label">Study mode</span><h3>YouTube controls</h3></div><span className="pill ready">{activeYouTubeMode} · {policy.youTube.viewingLimitMinutes}m</span></div>
            <div className="form-grid two"><select aria-label="YouTube Study Mode" value={youTubeMode} disabled={!canMutate} onChange={(event) => setYouTubeMode(event.target.value)}><option value="off">Block all YouTube</option><option value="strict">Strict — saved content only</option><option value="guided">Guided — hide distractions</option></select><input aria-label="Viewing limit in minutes" type="number" min="5" max="240" value={youTubeLimit} disabled={!canMutate} onChange={(event) => setYouTubeLimit(Number(event.target.value))} /></div>
            <div className="yt-flags">
              <label className="check-row"><input type="checkbox" checked={youTubeHideHome} disabled={!canMutate} onChange={(event) => setYouTubeHideHome(event.target.checked)} />Hide home feed</label>
              <label className="check-row"><input type="checkbox" checked={youTubeHideRecs} disabled={!canMutate} onChange={(event) => setYouTubeHideRecs(event.target.checked)} />Hide recommendations</label>
              <label className="check-row"><input type="checkbox" checked={youTubeHideComments} disabled={!canMutate} onChange={(event) => setYouTubeHideComments(event.target.checked)} />Hide comments</label>
              <label className="check-row"><input type="checkbox" checked={youTubeDisableAutoplay} disabled={!canMutate} onChange={(event) => setYouTubeDisableAutoplay(event.target.checked)} />Disable autoplay</label>
            </div>
            <button className="primary compact" type="button" disabled={!canMutate} onClick={() => void act("youtube.setPolicy", { policy: youTubeMode, viewingLimitMinutes: youTubeLimit, hideHome: youTubeHideHome, hideRecommendations: youTubeHideRecs, hideComments: youTubeHideComments, disableAutoplay: youTubeDisableAutoplay })}>Save Study Mode</button>
            <div className="form-grid two allowance"><select aria-label="Allowance kind" value={allowanceKind} disabled={!canMutate} onChange={(event) => setAllowanceKind(event.target.value as YouTubeAllowanceKind)}><option value="video">Video link or ID</option><option value="channel">Channel link or ID</option><option value="playlist">Playlist link or ID</option></select><input aria-label="YouTube link or content ID" placeholder={youtubeAllowancePlaceholder(allowanceKind)} value={allowanceId} disabled={!canMutate} onChange={(event) => setAllowanceId(event.target.value)} onKeyDown={(event) => { if (event.key === "Enter" && allowanceId.trim() && canMutate) void addYouTubeAllowance(); }} /></div>
            <button className="secondary compact" type="button" disabled={!allowanceId.trim() || !canMutate} onClick={() => void addYouTubeAllowance()}><Plus size={15} />Allow content</button>
            <small className="hint">Paste a full YouTube link or its ID. Adding content while “Block all” is selected automatically enables Strict mode.</small>
            <div className="rule-list">{[
              ...policy.youTube.allowedVideoIds.map((contentId) => ({ kind: "video", contentId })),
              ...policy.youTube.allowedChannelIds.map((contentId) => ({ kind: "channel", contentId })),
              ...policy.youTube.allowedPlaylistIds.map((contentId) => ({ kind: "playlist", contentId })),
            ].map((item) => <div className="rule-row" key={`${item.kind}:${item.contentId}`}><span className="layer-badge ready"><Youtube size={16} /></span><div><strong>{item.contentId}</strong><small>Allowed {item.kind}</small></div><button className="icon-button" aria-label={`Remove ${item.contentId}`} type="button" disabled={!canMutate} onClick={() => void act("youtube.removeAllowance", item)}><Trash2 size={15} /></button></div>)}</div>
          </article>

          <article className="panel" id="schedules">
            <div className="panel-heading"><div><span className="section-label">Automation</span><h3>Recurring schedules</h3></div><CalendarClock size={20} /></div>
            <div className="form-grid two"><input value={scheduleName} disabled={!canMutate} onChange={(event) => setScheduleName(event.target.value)} placeholder="Schedule name" /><input type="time" value={scheduleTime} disabled={!canMutate} onChange={(event) => setScheduleTime(event.target.value)} /></div>
            <div className="form-grid two"><input aria-label="Schedule duration" type="number" min="5" max="1440" value={scheduleDuration} disabled={!canMutate} onChange={(event) => setScheduleDuration(Number(event.target.value))} /><label className="check-row"><input type="checkbox" checked={scheduleLocked} disabled={!canMutate} onChange={(event) => setScheduleLocked(event.target.checked)} /><LockKeyhole size={14} />Locked</label></div>
            <div className="day-row" role="group" aria-label="Schedule days">
              {dayLabels.map(([bit, label]) => {
                const selected = (scheduleDaysMask & bit) !== 0;
                return (
                  <button
                    className={selected ? "day-chip active" : "day-chip"}
                    key={label}
                    type="button"
                    disabled={!canMutate}
                    onClick={() => setScheduleDaysMask((prev) => (prev & bit) !== 0 ? (prev ^ bit) || prev : prev | bit)}
                  >
                    {label}
                  </button>
                );
              })}
            </div>
            <button className="primary compact" type="button" disabled={!scheduleName.trim() || scheduleDaysMask === 0 || !canMutate} onClick={() => { const [hours, minutes] = scheduleTime.split(":").map(Number); void act("schedule.upsert", { name: scheduleName.trim(), timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone, daysOfWeekMask: scheduleDaysMask, startMinuteOfDay: hours * 60 + minutes, durationMinutes: scheduleDuration, locked: scheduleLocked }); }}><Plus size={15} />Add schedule</button>
            <div className="rule-list">{policy.schedules.map((schedule) => <div className="rule-row" key={schedule.id}><span className="layer-badge ready"><CalendarClock size={16} /></span><div><strong>{schedule.name}</strong><small>{formatDaysMask(schedule.daysOfWeekMask)} · {String(Math.floor(schedule.startMinuteOfDay / 60)).padStart(2, "0")}:{String(schedule.startMinuteOfDay % 60).padStart(2, "0")} · {schedule.durationMinutes} min{schedule.locked ? " · locked" : ""}</small></div><button className="icon-button" aria-label={`Remove ${schedule.name}`} type="button" disabled={!canMutate} onClick={() => void act("schedule.remove", { scheduleId: schedule.id })}><Trash2 size={15} /></button></div>)}</div>
          </article>

          <article className="panel analytics-card">
            <div className="panel-heading"><div><span className="section-label">Activity</span><h3>Last 7 days</h3></div><BarChart3 size={20} /></div>
            <strong className="analytics-total">{policy.analytics.blockedLast7Days}</strong><span>distractions blocked</span>
            <div className="analytics-split"><div><strong>{policy.analytics.applicationBlocks}</strong><small>Applications</small></div><div><strong>{policy.analytics.websiteBlocks}</strong><small>Websites</small></div></div>
            <div className="usage-summary"><span>App time <strong>{Math.round(policy.analytics.processUsageSeconds / 60)} min</strong></span><span>Web time <strong>{Math.round(policy.analytics.websiteUsageSeconds / 60)} min</strong></span></div>
            {[...policy.analytics.topApplications, ...policy.analytics.topWebsites].slice(0, 4).map((item) => <div className="usage-row" key={item.target}><span>{fileName(item.target)}</span><strong>{Math.round(item.activeSeconds / 60)} min</strong></div>)}
          </article>
        </section>

        <section className="panel attempts-panel" id="attempts">
          <div className="panel-heading"><div><span className="section-label">Recent enforcement</span><h3>Blocked attempts</h3></div><span className="pill ready">Local only</span></div>
          {attempts.length === 0 ? <p className="empty">No blocked attempts recorded yet.</p> : attempts.map((attempt) => (
            <div className="attempt-row" key={attempt.id}><span>{formatTime(attempt.occurredAtUtc)}</span><strong>{fileName(attempt.target)}</strong><small>[{attempt.kind}] {attempt.target}</small></div>
          ))}
        </section>
        <section className="panel history-panel"><div className="panel-heading"><div><span className="section-label">Focus history</span><h3>Recent sessions</h3></div></div>{policy.history.length === 0 ? <p className="empty">Completed sessions will appear here.</p> : policy.history.map((session) => <div className="history-row" key={session.id}><div><strong>{session.name}</strong><small>{session.goal || session.preset || "Focus session"}</small></div><span>{session.durationMinutes} min</span><time>{new Date(session.endsAtUtc).toLocaleDateString()}</time></div>)}</section>
      </main>
    </div>
  );
}
