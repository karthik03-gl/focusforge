# Security and recovery notes

FocusForge protects a user from casual distraction, not from an administrator deliberately removing it. Its principal risks are over-broad process termination, untrusted IPC, policy corruption, unsafe persistence, privacy overcollection, and incomplete uninstall rollback.

Implemented controls:

- exact full-path matching, start-time revalidation, and hard system exclusions;
- no arbitrary command, script, DLL, or executable launch over IPC;
- bounded JSON messages and explicit operation allowlists;
- SQLite transactions, immutable in-memory policy snapshots, migrations, and seven rolling daily backups;
- aggregate domain/app metrics only; no keystrokes, screenshots, page content, query strings, or message inspection;
- visible service state and documented owner-controlled uninstall/recovery;
- no TLS interception, root certificates, kernel drivers, hidden persistence, or disabled Windows security controls.

The named pipe has explicit LocalSystem/administrator/user ACL entries and mutations require a verifiable impersonation identity. Before production, apply an explicit service SID and database ACL, fuzz IPC/native-message parsing, sign all binaries and update manifests, produce an SBOM, and commission an installer/uninstaller rollback review.
