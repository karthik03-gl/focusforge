# FocusForge portable Windows guide

The portable edition is the recommended free build. It runs entirely on the user's Windows computer, needs no administrator access, and does not upload focus data. Node.js 24 or newer is required.

## Start and use it

1. Extract `FocusForge-Portable-win-x64.zip` to a permanent folder.
2. Run `Install-FocusForge.cmd` once. This adds FocusForge to Windows Startup and creates Desktop and Start Menu shortcuts.
3. Open FocusForge from the new shortcut. The dashboard opens at <http://127.0.0.1:17420/> and a shield icon appears in the Windows notification area.
4. Add exact-path application rules or website rules.
5. Start a timed focus session, a Pomodoro cycle, or enable 24/7 protection. Blocking rules are enforced only while a session or 24/7 protection is active.
6. Run `Stop-FocusForge.cmd` to stop the agent. Locked Mode intentionally prevents an early stop until its session ends.

`Install-FocusForge.cmd` adds current-user Startup and Start Menu entries. `Uninstall-FocusForge.cmd` removes those entries and preserves local data. Run `scripts\Uninstall-FocusForge.ps1 -RemoveData` only when the saved rules, history, and backups should also be deleted.

## Enable Chrome or Edge blocking

1. Open `chrome://extensions` or `edge://extensions`.
2. Enable **Developer mode**.
3. Choose **Load unpacked** and select the extracted `extension` directory.
4. Keep the FocusForge agent running. Open the extension popup to confirm it is connected.

The extension synchronizes with the loopback-only agent at `127.0.0.1:17420`. It affects only browser profiles where it is installed. It does not inspect encrypted page contents or provide whole-device network filtering.

## Build the portable ZIP from source

From the repository root:

```powershell
npm.cmd install
npm.cmd test
npm.cmd run build:desktop
npm.cmd run build:extension
.\scripts\Stage-Portable.ps1
```

The distributable is written to `artifacts\release\FocusForge-Portable-win-x64.zip`.

## Data and troubleshooting

User data is stored in `%LOCALAPPDATA%\FocusForge`. If the dashboard does not open, verify that Node.js 24+ is available with `node --version`, then run `scripts\Start-FocusForge.ps1` from PowerShell to see the startup error. Port `17420` must be available on the local machine.
