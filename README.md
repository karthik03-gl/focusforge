# FocusForge

FocusForge is a local-first Windows productivity blocker. Its enforcement process is a Windows Service, so closing the dashboard does not disable an active policy. The project uses original branding and source code and does not contain Freedom assets or code.

## Implemented application

This repository contains a working local-first implementation:

- a central, deterministic policy engine with executable-path and website-rule matching;
- a .NET 10 Worker Service with SQLite persistence, automatic migrations, health reporting, process monitoring, PID-reuse protection, conservative Windows system-process exclusions, and managed adult blocklist updates (`THIRD_PARTY_NOTICES.md`);
- a versioned, length-limited named-pipe protocol that exposes health, policy reads, and verified policy mutations without accepting arbitrary commands;
- a WinForms system-tray agent (`FocusForge.TrayAgent`) for quick 25/5 Pomodoro focus starts, session stops, foreground app usage sampling, and blocked-attempt notifications;
- a Tauri 2 + React dashboard for application rules (allow/block), website rules, 7 built-in categories, blocklist imports, focus sessions (presets, goals, Pomodoro cycles, Locked Mode, 24/7 mode), YouTube Study Mode, recurring schedules, session history, and 7-day local analytics;
- a Chrome/Edge Manifest V3 extension with dynamic website blocking, a custom block page, Shorts suppression, Guided Mode, strict YouTube allowlists, and per-session viewing limits;
- device-wide exact-domain enforcement in installed service mode through a backup-protected, marker-scoped Windows hosts-file section;
- a length-bounded native messaging host that exposes only extension policy reads, website usage, and blocked-attempt reporting;
- recurring scheduled sessions with time-zone handling, seven-day local analytics, and seven rolling daily SQLite backups;
- Node policy tests, .NET policy/store tests, and a WiX v5 MSI installer definition (`installer/windows/FocusForge.Installer.wixproj`);
- Windows service installation/removal and database backup-restore scripts with automatic start and recovery configuration.

Validated in this workspace: 7 Node policy/integration tests and 22 .NET policy/store/enforcement tests pass, the solution builds with 0 warnings and 0 errors, desktop and extension production builds pass, the packaged portable agent passes a runtime smoke test, and npm/NuGet vulnerability audits are clean. Tauri compilation remains gated locally by Windows Smart App Control `0x800711C7`, which blocks unsigned native modules and Rust build-script executables; it builds in CI.

The dashboard now has functional controls for selecting a running application, adding or removing exact-path block rules, starting or stopping timed focus sessions, and viewing blocked attempts. Policy mutations are validated by the service and restricted through an ACL-protected Windows named pipe with client identity verification.

Website enforcement applies to Chrome/Edge profiles where the extension is installed; it is not a kernel-level or whole-device network filter. Production trust still requires external release assets that cannot be generated from source alone: an Authenticode certificate, browser-store IDs, updater signing keys, and clean-machine release validation. See the [release checklist](docs/release/release-checklist.md).

Installed service mode also applies active exact-domain rules across browsers that use normal Windows name resolution. URL paths, wildcard behavior, block pages, and YouTube Study Mode still require the extension. See [managed browser deployment](docs/installation/managed-browser-deployment.md).

## Prerequisites

- Windows 10/11 x64
- .NET 10 SDK
- Node.js 24+
- Rust stable with the MSVC toolchain
- Visual Studio Build Tools with Desktop development with C++ and the Windows SDK
- WebView2 Runtime
- WiX Toolset 5 (release packaging only)

The present machine has Node.js 24, a repository-local .NET SDK 10.0.404, Rust stable, and the Visual Studio C++/Windows SDK workload. Smart App Control prevents locally generated unsigned Rust build scripts from executing, so the native Tauri shell and MSI must be built by CI or on a trusted signing/build machine. The portable release works with Smart App Control enabled.

## Commands

```powershell
# Runs the dependency-free policy tests now
npm.cmd test

# The repository-local SDK used in this workspace
.\.dotnet\dotnet.exe test .\FocusForge.sln --configuration Release

# After installing .NET 10 system-wide, `dotnet` may be used instead
dotnet test .\FocusForge.sln --configuration Release
npm.cmd install
npm.cmd run build:desktop
npm.cmd run build:extension
```

## Quick Start (Free, Works Even With Windows Smart App Control On)

FocusForge includes a **Smart-App-Control-compatible Windows background agent** (`apps/local-agent`) powered by signed Node.js 24 (`node:sqlite`) and a Windows system-tray icon (`scripts/Tray-Agent.ps1`) — no administrator rights or code-signing certificate required:

```powershell
# Start in the background (opens dashboard at http://127.0.0.1:17420/ + shows system tray icon)
.\scripts\Start-FocusForge.ps1

# Stop the background agent and tray icon anytime (unless Locked Mode is active)
.\scripts\Stop-FocusForge.ps1

# Optional: Install for current user (Windows Startup + Start Menu shortcuts)
.\scripts\Install-FocusForge.ps1

# Optional: Uninstall (preserves local data unless -RemoveData is passed)
.\scripts\Uninstall-FocusForge.ps1

# Stage a zero-cost portable Windows zip for sharing (artifacts\release\FocusForge-Portable-win-x64.zip)
.\scripts\Stage-Portable.ps1
```

For browser blocking, build the extension, open `chrome://extensions` or `edge://extensions`, enable Developer mode, and load `apps\browser-extension\dist` as an unpacked extension. The portable extension connects directly to the local agent; native-host registration is only needed for service mode. See the [portable Windows guide](docs/installation/portable-windows.md).

## Open FocusForge (Developer / Service Mode)

To open the dashboard preview, run this from the repository root and leave the terminal open:

```powershell
npm.cmd --workspace @focusforge/desktop-ui run dev -- --host 127.0.0.1
```

Then open <http://127.0.0.1:1420/>. The browser preview demonstrates the interface but intentionally cannot call native Tauri commands.

To load the browser extension for development:

1. Build it with `npm.cmd run build:extension`.
2. Open `chrome://extensions` or `edge://extensions`.
3. Enable **Developer mode**, choose **Load unpacked**, and select `apps\browser-extension\dist`.
4. Copy the 32-character extension ID shown by the browser.
5. Publish and register the native messaging host:

```powershell
.\.dotnet\dotnet.exe publish .\apps\native-messaging-host\FocusForge.NativeHost.csproj -c Release -o .\artifacts\native-host
.\scripts\Register-NativeHost.ps1 -ExtensionId 'paste_the_32_character_extension_id_here'
```

Restart the browser after registration. The extension popup reports whether it can reach the service.

For the connected native dashboard, install Rust stable (MSVC), Visual Studio Build Tools with Desktop development with C++, and WebView2, then run:

```powershell
$env:FocusForge__DataDirectory = (New-Item -ItemType Directory -Path .\.local-data -Force).FullName
Start-Process -FilePath .\.dotnet\dotnet.exe -ArgumentList @('.\apps\windows-service\bin\Release\net10.0\FocusForge.Service.dll') -WindowStyle Hidden
npm.cmd --workspace @focusforge/desktop-ui run tauri dev
```

On this computer, Windows Smart App Control is **On** and blocks some newly compiled unsigned native modules and Rust build scripts. Do not disable that protection just for this project. A trusted native release requires Authenticode signing with a certificate trusted by Microsoft's Trusted Root Program; see [Application Control troubleshooting](docs/troubleshooting/application-control.md).

Run the service interactively during development:

```powershell
dotnet run --project .\apps\windows-service\FocusForge.Service.csproj
```

Install the published worker as a Windows service from an elevated PowerShell terminal:

```powershell
dotnet publish .\apps\windows-service\FocusForge.Service.csproj -c Release -r win-x64 --self-contained true -o .\artifacts\service
.\scripts\Install-Service.ps1 -ServiceExecutable (Resolve-Path .\artifacts\service\FocusForge.Service.exe)
```

The scripts request administrator privileges only because Windows service registration requires them. See [docs/installation/windows-development.md](docs/installation/windows-development.md) for removal and validation.

## Safety boundary

FocusForge is a transparent productivity tool, not a security boundary against a machine administrator. It does not install a root certificate, intercept HTTPS, disable Task Manager, hide monitoring, use a kernel driver, or terminate processes by name alone. Application enforcement only terminates a configured executable when an active session is present and its normalized full path matches exactly. Browser filtering uses declarative MV3 rules and does not decrypt or inspect HTTPS traffic.
