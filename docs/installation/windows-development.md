# Windows development installation

Install .NET 10 SDK, Rust stable MSVC, Visual Studio C++ Build Tools/Windows SDK, Node.js 24, WebView2, and (for packaging) WiX 5. Reopen the terminal and verify `dotnet --info`, `rustc --version`, `cargo --version`, and `npm.cmd --version`.

Build and publish using the commands in the root README. For a development service install, open PowerShell as Administrator and run `scripts/Install-Service.ps1`. The script creates `FocusForgeService`, sets automatic delayed start, configures restart recovery, and starts it.

Validate with:

```powershell
Get-Service FocusForgeService
sc.exe qc FocusForgeService
sc.exe qfailure FocusForgeService
```

Remove it from an elevated terminal:

```powershell
.\scripts\Uninstall-Service.ps1
```

The development script removes only the service registration. It intentionally preserves local data for recovery. Production MSI uninstall will offer an explicit preserve/delete-data choice and will restore every networking change it owns.

