<p align="center">
  <img src="assets/branding/focusforge-master.png" width="112" alt="FocusForge logo">
</p>

<h1 align="center">FocusForge</h1>

<p align="center">
  A free, local-first focus app for Windows that blocks distracting applications and websites during focus sessions.
</p>

<p align="center">
  <a href="https://github.com/karthik03-gl/focusforge">GitHub repository</a> ·
  <a href="https://github.com/karthik03-gl/focusforge/releases/latest">Download latest release</a>
</p>

FocusForge keeps rules, schedules, and history on your computer. No account or paid browser-store listing is required for manual installation.

![FocusForge dashboard showing healthy protection, application rules, and focus-session controls](docs/images/focusforge-dashboard.png)

## Screenshots

### Focus sessions, website rules, Study Mode, schedules, and analytics

![FocusForge rules, focus-session controls, YouTube Study Mode, schedules, and analytics](docs/images/focusforge-rules-and-sessions.png)

### Website blocking screen

![FocusForge blocked-website screen](docs/images/focusforge-block-page.png)

## What FocusForge can do

- Block selected Windows applications by their exact `.exe` path.
- Block websites in Chrome and Microsoft Edge using the included extension.
- Run timed sessions, Pomodoro cycles, recurring schedules, or 24/7 protection.
- Suppress YouTube Shorts and restrict YouTube to approved study content.
- Show blocked attempts, session history, and seven-day analytics.
- Continue running from the Windows notification area without VS Code.
- Store data locally in `%LOCALAPPDATA%\FocusForge`.

## Free installation for Windows

The portable edition is the easiest option. It needs Windows 10/11 x64 and [Node.js 24 or newer](https://nodejs.org/en/download). It does not need administrator access.

### 1. Download and extract

1. Download `FocusForge-Portable-win-x64.zip` from the [FocusForge Releases page](https://github.com/karthik03-gl/focusforge/releases). If the project owner sent you the ZIP directly, use that file.
2. Right-click the ZIP and select **Extract All**.
3. Move the extracted `FocusForge-Portable-win-x64` folder to a permanent location such as `Documents\FocusForge`.
4. Do not run the application from inside the ZIP.

If Node.js is not installed, install Node.js 24+ from the link above, restart Windows, and continue.

### 2. Install FocusForge

1. Open the extracted folder.
2. Double-click `Install-FocusForge.cmd`.
3. Wait for **FocusForge is installed** to appear.
4. Open **FocusForge** from the Desktop or Start menu.

The installer creates Desktop and Start-menu shortcuts, adds FocusForge to the current user's Windows Startup, starts the local agent, and opens the dashboard at <http://127.0.0.1:17420/>. After this first setup, VS Code and a terminal are not required.

```mermaid
flowchart LR
    A["Extract ZIP"] --> B["Run Install-FocusForge.cmd"]
    B --> C["Open FocusForge shortcut"]
    C --> D["Load extension in each browser profile"]
    D --> E["Add rules and start a session"]
```

### 3. Install the free browser extension manually

Browser security does not allow a Windows application to silently install an unpacked extension. Manual installation is free, but it must be repeated in every Chrome or Edge profile where blocking is required.

#### Google Chrome

1. Keep FocusForge running.
2. Enter `chrome://extensions` in Chrome's address bar.
3. Turn on **Developer mode** in the top-right corner.
4. Click **Load unpacked**.
5. Select the extracted `FocusForge-Portable-win-x64\extension` folder. Select the folder itself, not an individual file or the ZIP.
6. Pin the FocusForge extension from Chrome's Extensions menu.
7. Open the FocusForge popup and confirm that it reports **Connected**.

#### Microsoft Edge

1. Keep FocusForge running.
2. Enter `edge://extensions` in Edge's address bar.
3. Turn on **Developer mode**.
4. Click **Load unpacked**.
5. Select the same extracted `FocusForge-Portable-win-x64\extension` folder.
6. Pin the FocusForge extension and confirm that its popup reports **Connected**.

Repeat these steps for every browser profile you use. Installing it in one Chrome profile does not install it in another Chrome profile or in Edge.

| Browser | Free manual extension | Blocking coverage |
| --- | --- | --- |
| Chrome | Yes | Only profiles where the extension is loaded |
| Microsoft Edge | Yes | Only profiles where the extension is loaded |
| Firefox, Brave, Opera, and others | Not included in the portable release | Not guaranteed by the portable extension |

The extension is required for URL paths, block pages, wildcard rules, YouTube Study Mode, and YouTube limits. Installed Windows-service mode can enforce active exact-domain rules across browsers that use normal Windows DNS, but it requires administrator setup; see [Windows development and service installation](docs/installation/windows-development.md).

## How to use FocusForge

### Block a website

1. Open FocusForge.
2. Select **Website rules** in the left sidebar.
3. Add only the domain, for example `youtube.com` or `instagram.com`—not a search result or a long video URL.
4. Choose **Block** and save the rule.
5. Start a focus session, Pomodoro cycle, or enable 24/7 protection.
6. Open the site in a browser profile containing the FocusForge extension to test it.

Saved rules are enforced only during an active session or while 24/7 protection is enabled.

### Block an application

1. Open **Application rules**.
2. Choose a running application, or enter its exact `.exe` path.
3. Select **Block** and click **Add block**.
4. Start a focus session.

### Allow specific YouTube content

1. Open **Study Mode → YouTube controls**.
2. Choose **Strict — saved content only**. **Block all YouTube** intentionally blocks every YouTube page; **Guided** allows YouTube while hiding selected distractions.
3. Select **Video link or ID**, **Playlist link or ID**, or **Channel link or ID**.
4. Paste the full YouTube link or its ID, then click **Allow content**. Video links, `youtu.be` links, playlist links, `/channel/...` links, and `@handle` channel links are supported.
5. Start a focus session and reload the FocusForge browser extension if it was already running during an update.

If **Block all YouTube** is selected when content is added, FocusForge automatically switches to Strict mode. In Strict or Guided mode, Study Mode evaluates YouTube before a broad `youtube.com` website rule so saved videos, playlists, and channels can open correctly.

### Start a focus session

1. Open **Focus sessions**.
2. Choose a preset and duration.
3. Optionally enter a goal.
4. Click **Start session**.

Locked Mode intentionally prevents an early stop until the session ends. Test ordinary sessions first before using Locked Mode.

## Opening, stopping, and uninstalling

- Open the Desktop or Start-menu **FocusForge** shortcut to use it again.
- Use the FocusForge notification-area icon for quick access.
- Run `Stop-FocusForge.cmd` to stop the portable agent when no Locked Mode session is active.
- Run `Uninstall-FocusForge.cmd` to remove Startup and shortcuts. Saved rules and history are preserved.
- Remove FocusForge from `chrome://extensions` and `edge://extensions` separately.

To also delete local rules, sessions, analytics, and backups, run `scripts\Uninstall-FocusForge.ps1 -RemoveData` from PowerShell. This deletion cannot be undone.

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `Node.js 24 or newer is required` | Install Node.js 24+, restart Windows, then run `Install-FocusForge.cmd` again. Check with `node --version`. |
| Dashboard does not open | Double-click `Start-FocusForge.cmd`, then open <http://127.0.0.1:17420/>. Port `17420` must be available. |
| Extension says **Disconnected** | Start FocusForge, refresh the dashboard, then click **Reload** for FocusForge on the browser's extensions page. |
| Chrome blocks a site but Edge does not | Load the extension in the active Edge profile too. Browser profiles are independent. |
| A website rule does nothing | Enter a domain such as `youtube.com`, make sure a session is active, and test in a normal—not InPrivate/Incognito—window. |
| Extension disappears after moving files | Keep the extracted FocusForge folder in its permanent location, then load the `extension` folder again. |
| Developer-mode warning appears | This is expected for a manually loaded extension. Store publication is optional and is not required for local use. |

## Share or deploy it for free

The simplest free distribution method is GitHub Releases:

1. Double-click `Build-Portable.cmd` in the repository root.
2. Wait for tests and production builds to finish.
3. Find `artifacts\release\FocusForge-Portable-win-x64.zip` and its `.sha256` checksum.
4. Create a GitHub release and attach both files.
5. Send users the release link and this README.

Publishing in the Chrome Web Store or Microsoft Edge Add-ons store is optional. The manually loaded extension works without store registration, but every user must enable Developer mode and load it in each browser profile themselves. Browsers must always obtain the user's consent; deployment cannot silently install an extension on arbitrary personal computers.

## Build from source

Requirements: Windows 10/11 x64, Git, Node.js 24+, and npm.

```powershell
git clone https://github.com/karthik03-gl/focusforge.git
cd focusforge
npm.cmd install
npm.cmd test
npm.cmd run build:desktop
npm.cmd run build:extension
.\scripts\Stage-Portable.ps1
```

Or double-click `Install-FocusForge.cmd` for a local source installation and `Build-Portable.cmd` to produce the distributable ZIP.

Native Windows service and MSI development additionally require .NET 10, Rust stable with the MSVC toolchain, Visual Studio Build Tools with Desktop development with C++, the Windows SDK, WebView2, and WiX 5. See the [release checklist](docs/release/release-checklist.md) before publishing a production release.

## Project structure

- `apps/desktop-ui` — React + Tauri dashboard.
- `apps/local-agent` — portable local background agent.
- `apps/browser-extension` — Chrome/Edge Manifest V3 extension.
- `apps/windows-service` — installed .NET enforcement service.
- `apps/native-messaging-host` — native host for installed service mode.
- `scripts` — setup, startup, uninstall, backup, and release scripts.
- `docs` — installation, troubleshooting, deployment, and release guides.

## Privacy and safety

FocusForge is a transparent productivity tool, not a security boundary against a computer administrator. It does not intercept HTTPS, install a root certificate, use a kernel driver, disable Task Manager, or upload focus history. Application rules terminate only an exact configured executable path while protection is active. Browser filtering uses browser rules and does not decrypt page contents.

Third-party notices are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
