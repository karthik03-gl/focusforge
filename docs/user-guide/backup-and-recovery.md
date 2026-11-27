# Backup and recovery

FocusForge creates one SQLite backup per UTC day under `%ProgramData%\FocusForge\backups` and retains the seven newest backups. Backups contain policies, aggregate usage records, session history, and settings. They do not contain passwords, keystrokes, screenshots, page contents, or personal messages.

To restore, close the dashboard and run an elevated PowerShell terminal:

```powershell
.\scripts\Restore-DatabaseBackup.ps1 -BackupFile 'C:\ProgramData\FocusForge\backups\focusforge-YYYY-MM-DD.db' -WhatIf
.\scripts\Restore-DatabaseBackup.ps1 -BackupFile 'C:\ProgramData\FocusForge\backups\focusforge-YYYY-MM-DD.db'
```

The script checks the SQLite header, stops the service, preserves the current database as a timestamped recovery copy, restores the selected backup, removes stale WAL sidecars, and restarts the service. The owner can recover manually even when Locked Mode is active; FocusForge does not claim resistance to an administrator.
