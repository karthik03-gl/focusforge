using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace FocusForge.TrayAgent;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _usageTimer = new() { Interval = 5_000 };
    private readonly System.Windows.Forms.Timer _notificationTimer = new() { Interval = 4_000 };
    private readonly Dictionary<string, int> _pendingUsage = new(StringComparer.OrdinalIgnoreCase);
    private long _lastAttemptId;
    private int _ticksSinceFlush;
    private bool _polling;

    public TrayApplicationContext()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open FocusForge", null, (_, _) => OpenDashboard());
        menu.Items.Add("Start 25-minute focus", null, async (_, _) => await StartFocusAsync());
        menu.Items.Add("Stop current session", null, async (_, _) => await StopFocusAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit tray", null, async (_, _) => await ExitAsync());
        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "FocusForge protection",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => OpenDashboard();
        _usageTimer.Tick += async (_, _) => await SampleUsageAsync();
        _notificationTimer.Tick += async (_, _) => await PollAttemptsAsync();
        _usageTimer.Start();
        _notificationTimer.Start();
        _ = InitializeAttemptCursorAsync();
    }

    private static void OpenDashboard()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "FocusForge.exe");
        if (!File.Exists(path))
            path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "FocusForge.exe"));
        if (!File.Exists(path)) return;
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private async Task StartFocusAsync()
    {
        try
        {
            await ServiceClient.RequestAsync("session.start", new
            {
                name = "Quick Focus", durationMinutes = 30, locked = false,
                preset = "Pomodoro", focusMinutes = 25, breakMinutes = 5
            });
            ShowMessage("Focus session started", "FocusForge will protect 25 minutes, then allow a 5-minute break.");
        }
        catch (Exception exception) { ShowMessage("Could not start FocusForge", exception.Message, ToolTipIcon.Warning); }
    }

    private async Task StopFocusAsync()
    {
        try
        {
            await ServiceClient.RequestAsync("session.stop");
            ShowMessage("Focus session stopped", "The current unlocked session has ended.");
        }
        catch (Exception exception) { ShowMessage("Session remains active", exception.Message, ToolTipIcon.Warning); }
    }

    private async Task SampleUsageAsync()
    {
        var path = TryGetForegroundExecutable();
        if (path is not null) _pendingUsage[path] = _pendingUsage.GetValueOrDefault(path) + 5;
        if (++_ticksSinceFlush < 12) return;
        _ticksSinceFlush = 0;
        await FlushUsageAsync();
    }

    private async Task FlushUsageAsync()
    {
        foreach (var (path, seconds) in _pendingUsage.ToArray())
        {
            try
            {
                await ServiceClient.RequestAsync("usage.recordApplication", new
                {
                    executablePath = path, activeSeconds = Math.Min(seconds, 300)
                });
                _pendingUsage.Remove(path);
            }
            catch (Exception) { return; }
        }
    }

    private async Task InitializeAttemptCursorAsync()
    {
        try
        {
            var attempts = await ServiceClient.RequestAsync("attempts.listRecent");
            if (attempts.ValueKind == JsonValueKind.Array && attempts.GetArrayLength() > 0)
                _lastAttemptId = attempts[0].GetProperty("id").GetInt64();
        }
        catch (Exception) { }
    }

    private async Task PollAttemptsAsync()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            var attempts = await ServiceClient.RequestAsync("attempts.listRecent");
            if (attempts.ValueKind != JsonValueKind.Array) return;
            foreach (var attempt in attempts.EnumerateArray().OrderBy(item => item.GetProperty("id").GetInt64()))
            {
                var id = attempt.GetProperty("id").GetInt64();
                if (id <= _lastAttemptId) continue;
                _lastAttemptId = id;
                var kind = attempt.GetProperty("kind").GetString() ?? "distraction";
                var target = attempt.GetProperty("target").GetString() ?? "Blocked item";
                ShowMessage($"Blocked {kind}", Path.GetFileName(target));
            }
        }
        catch (Exception) { }
        finally { _polling = false; }
    }

    private void ShowMessage(string title, string text, ToolTipIcon icon = ToolTipIcon.Info)
    {
        _trayIcon.BalloonTipTitle = title;
        _trayIcon.BalloonTipText = text;
        _trayIcon.BalloonTipIcon = icon;
        _trayIcon.ShowBalloonTip(4_000);
    }

    private async Task ExitAsync()
    {
        _usageTimer.Stop();
        _notificationTimer.Stop();
        await FlushUsageAsync();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        ExitThread();
    }

    private static string? TryGetForegroundExecutable()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return null;
        _ = GetWindowThreadProcessId(window, out var processId);
        if (processId == 0) return null;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            var path = process.MainModule?.FileName;
            return string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception
            or NotSupportedException
            or ArgumentException)
        {
            return null;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
