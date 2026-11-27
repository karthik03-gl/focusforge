# System architecture

## Trust boundaries

1. **Windows service (LocalSystem or least-privileged service account):** owns enforcement, schedules, durable policy state, and audit writes. It never displays UI from Session 0.
2. **Desktop/tray user processes:** request typed operations and render status. Closing them cannot stop enforcement.
3. **Native messaging host:** narrow bridge between an installed browser extension and the service. Browser messages are untrusted and schema validated.
4. **Browser extension:** enforces browser-profile URL rules and reports aggregate blocked attempts. It cannot send shell commands or executable paths to run.
5. **SQLite database:** local source of truth with WAL, transactions, schema migrations, backup, and restrictive file ACLs applied at install time.

## Rule priority

1. Mandatory Windows safety exclusions.
2. Explicit allow exceptions.
3. Active strict rules, including YouTube Strict Study Mode.
4. Active category and custom blocking rules.
5. Default allow.

Website matching is host-boundary aware: `example.com` matches itself and `a.example.com`, never `notexample.com`. Application matching is case-insensitive exact normalized path matching. A process identity is `(PID, start time, executable path)`; the service rechecks it immediately before termination.

## Enforcement event flow

The worker loads a validated immutable policy snapshot from SQLite. The polling monitor observes running processes, cheaply rejects processes already checked for the current snapshot, obtains the executable path where Windows permits it, and asks the policy engine for a decision. A block decision is revalidated against PID/start time/path, then the process is terminated and an aggregate attempt is recorded. Policy refreshes do not depend on the dashboard.

Polling is the compatibility fallback. A later Windows build will use process-start events (ETW or WMI) and retain low-frequency polling as recovery. Service control notifications trigger immediate policy/schedule recalculation after power resume.

## IPC

Pipe messages are UTF-8 JSON, one object per line, maximum 16 KiB, with a protocol version and explicit operation allowlist. The pipe ACL permits LocalSystem, administrators, and local interactive users; every mutation additionally requires a verifiable client impersonation identity. The desktop shell has its own operation allowlist. Browser-originated native messages are limited to policy reads and aggregate blocked-attempt reports. Unknown operations and malformed or oversized messages are rejected.

## Coverage statement

The service covers configured desktop executables. The extension covers URLs only in browser profiles where it is installed and enabled. A future DNS component may broaden domain coverage but cannot reliably override every VPN or encrypted-DNS configuration. FocusForge will always show the active enforcement layers.
