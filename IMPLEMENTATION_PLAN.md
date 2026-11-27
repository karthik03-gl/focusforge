# FocusForge implementation status

Status legend: **implemented**, **externally gated**, **future release**.

## Windows application — implemented

- .NET 10 Windows Service with delayed automatic start, restart recovery, SQLite migrations, exact-path application rules (allow/block), system-process exclusions, PID/start-time revalidation, and blocked-attempt audit records.
- ACL-protected, length-bounded named pipe with concurrent connection handling, verified client identity for mutations, and an explicit operation allowlist.
- Timed, Pomodoro cycle, and Locked Mode sessions, presets/goals/history, 24/7 protection, time-zone-aware recurring schedules, seven-day local analytics, and seven rolling daily backups.
- Tauri 2/React dashboard and WinForms system-tray agent (`FocusForge.TrayAgent`) for quick focus controls, foreground usage tracking, and blocked-attempt notifications.

## Browser protection — implemented

- Device-wide exact-domain enforcement in service mode through a marker-scoped Windows hosts-file section, with backup, DNS-cache refresh, and clean-shutdown removal.
- Chrome/Edge Manifest V3 extension using declarative network request rules.
- Domain, URL-prefix, wildcard, allow, and block rules with a FocusForge block page.
- Separately built native messaging host exposing only policy sync, website usage, and blocked-attempt reporting.
- YouTube Off, Strict, and Guided modes; video/channel/playlist allowlists; Shorts blocking; recommendation/comment/autoplay suppression; per-session viewing limit.
- Built-in categories (`adult`, `social`, `entertainment`, `gambling`, `games`, `shopping`, `news`), blocklist import, and optional managed `adult` hosts feed (`THIRD_PARTY_NOTICES.md`). The adult filter is a bounded baseline, not a guarantee of comprehensive content classification.

## Engineering and release — implemented

- Node and .NET tests, npm/NuGet vulnerability audits, desktop/extension production builds, WiX v5 MSI project (`WixToolset.Sdk/5.0.2`), CI, draft release workflow, release staging, service/native-host/backup scripts, architecture/threat-model/install documentation, and a production release checklist.
- Chrome and Edge store-extension force-install policy registration in the MSI, parameterized by production store IDs and removed on uninstall.

## Smart App Control & Zero-Cost Windows Mode — implemented

- Pure Node.js 24 + `node:sqlite` local background agent (`apps/local-agent/server.mjs`, `store.mjs`, `process-monitor.mjs`) and inbox PowerShell system-tray controller (`scripts/Tray-Agent.ps1`), using only signed Windows/Node runtimes so it runs locally even with Windows Smart App Control enabled.
- One-click current-user startup installer (`scripts/Install-FocusForge.ps1` / `Uninstall-FocusForge.ps1`), start/stop scripts (`Start-FocusForge.ps1` / `Stop-FocusForge.ps1`), and portable free release packager (`scripts/Stage-Portable.ps1` -> `FocusForge-Portable-win-x64.zip`).
- Browser extension automatically falls back from native messaging to the local background agent API (`http://127.0.0.1:17420/api/extension/*`) when the native host executable is unavailable or blocked.

## Externally gated for signed native-installer distribution

- Smart App Control rejects newly compiled unsigned `.exe`/`.dll` binaries (including `FocusForge.Service.exe`, `FocusForge.TrayAgent.exe`, and `FocusForge.Policy.Tests.dll` locally). Trusted execution of the compiled `.NET` service/MSI on Smart App Control PCs requires a Microsoft-trusted Authenticode certificate.
- Rust/MSVC is installed locally, but Smart App Control blocks unsigned Rust build-script executables, so the native Tauri shell (`focusforge-desktop.exe`) is compiled in CI (`release.yml`).
- Browser store publication is required to obtain production Chrome/Edge extension IDs.
- A production release additionally needs private signing/update keys and clean Windows 10/11 validation. These secrets and trust decisions cannot be fabricated in source code.

## Honest coverage boundary

Exact domain rules apply across browsers in installed service mode when software uses normal Windows name resolution. URL paths, wildcards, block pages, and YouTube controls cover Chrome and Edge profiles with the extension installed. A tamper-resistant whole-device network filter still requires a signed WFP driver or carefully recoverable DNS/VPN layer. FocusForge does not intercept HTTPS or install a root certificate.

## Future release

- Signed whole-device filtering after WFP driver security review.
- Larger licensed/signed category feeds with rollback and false-positive workflow.
- Multiple devices, encrypted cloud synchronization, Android VPN-service implementation, and macOS system extension/agent.
