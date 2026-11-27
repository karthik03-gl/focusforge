import { spawn } from "node:child_process";
import readline from "node:readline";

const PS_SCRIPT = `
$ErrorActionPreference = 'SilentlyContinue'
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class FocusForgeNative {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}
"@
while ($null -ne ($line = [Console]::In.ReadLine())) {
  if ($line -eq 'QUIT') { break }
  if ($line -eq 'SCAN') {
    $fgExe = $null
    $hwnd = [FocusForgeNative]::GetForegroundWindow()
    if ($hwnd -ne [IntPtr]::Zero) {
      [uint32]$fgPid = 0
      [void][FocusForgeNative]::GetWindowThreadProcessId($hwnd, [ref]$fgPid)
      if ($fgPid -gt 0) {
        try {
          $p = Get-Process -Id $fgPid -ErrorAction Stop
          if ($p.MainModule -and $p.MainModule.FileName) { $fgExe = $p.MainModule.FileName }
        } catch {}
      }
    }
    $procs = @(Get-Process | ForEach-Object {
      try {
        $path = $_.MainModule.FileName
        if ($path) {
          [PSCustomObject]@{
            pid = $_.Id
            name = if ([string]::IsNullOrWhiteSpace($_.MainWindowTitle)) { [System.IO.Path]::GetFileNameWithoutExtension($path) } else { $_.MainWindowTitle }
            executablePath = $path
            startTimeUtc = $_.StartTime.ToUniversalTime().ToString('o')
          }
        }
      } catch {}
    })
    @{ ok = $true; foreground = $fgExe; processes = $procs } | ConvertTo-Json -Compress -Depth 4
  } elseif ($line.StartsWith('KILL ')) {
    $req = $line.Substring(5) | ConvertFrom-Json
    $killed = $false
    try {
      $p = Get-Process -Id ([int]$req.pid) -ErrorAction Stop
      $currPath = $p.MainModule.FileName
      $currStart = $p.StartTime.ToUniversalTime().ToString('o')
      if ($currPath -and $currPath.Equals([string]$req.executablePath, [StringComparison]::OrdinalIgnoreCase) -and $currStart -eq [string]$req.startTimeUtc) {
        Stop-Process -Id $p.Id -Force -ErrorAction Stop
        $killed = $true
      }
    } catch {}
    @{ ok = $true; killed = $killed } | ConvertTo-Json -Compress
  }
}
`;

export class WindowsProcessMonitor {
  constructor() {
    this.child = null;
    this.pending = [];
    this.rl = null;
  }

  start() {
    if (process.platform !== "win32" || this.child) return;
    const encoded = Buffer.from(PS_SCRIPT, "utf16le").toString("base64");
    this.child = spawn("powershell.exe", ["-NoProfile", "-NonInteractive", "-EncodedCommand", encoded], {
      windowsHide: true,
      stdio: ["pipe", "pipe", "ignore"],
    });
    this.rl = readline.createInterface({ input: this.child.stdout });
    this.rl.on("line", (line) => {
      const resolver = this.pending.shift();
      if (!resolver) return;
      try {
        resolver.resolve(JSON.parse(line));
      } catch {
        resolver.resolve(null);
      }
    });
    this.child.on("exit", () => {
      while (this.pending.length > 0) this.pending.shift().resolve(null);
      this.child = null;
      this.rl = null;
    });
  }

  #send(command) {
    if (!this.child || this.child.killed || !this.child.stdin.writable) return Promise.resolve(null);
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        const idx = this.pending.findIndex((item) => item.resolve === resolve);
        if (idx >= 0) this.pending.splice(idx, 1);
        resolve(null);
      }, 4000);
      this.pending.push({
        resolve: (value) => {
          clearTimeout(timer);
          resolve(value);
        },
      });
      this.child.stdin.write(`${command}\n`);
    });
  }

  async scan() {
    if (process.platform !== "win32") return { foreground: null, processes: [] };
    if (!this.child) this.start();
    const res = await this.#send("SCAN");
    return {
      foreground: res?.foreground ?? null,
      processes: Array.isArray(res?.processes) ? res.processes : [],
    };
  }

  async killExact(proc) {
    if (process.platform !== "win32" || !this.child) return false;
    const payload = JSON.stringify({
      pid: proc.pid,
      executablePath: proc.executablePath,
      startTimeUtc: proc.startTimeUtc,
    });
    const res = await this.#send(`KILL ${payload}`);
    return Boolean(res?.killed);
  }

  stop() {
    if (!this.child) return;
    try {
      this.child.stdin.write("QUIT\n");
      this.child.stdin.end();
    } catch { /* ignore */ }
    this.child = null;
  }
}
