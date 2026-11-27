# Windows Smart App Control

This development computer reports Smart App Control as **On**. It has blocked unsigned Tauri native modules and freshly compiled Rust build-script executables with error `0x800711C7`. The current .NET suite executes successfully (22 tests), but that does not grant production trust to unsigned release binaries.

This is expected protection behavior for unknown unsigned binaries. Microsoft recommends signing every distributed EXE, DLL, installer, temporary installer component, script, and uninstaller with a certificate from a provider in the Microsoft Trusted Root Program. Microsoft's Artifact Signing service is the preferred production route.

- Smart App Control overview: <https://learn.microsoft.com/windows/security/application-security/application-control/smart-app-control>
- Signing guidance: <https://learn.microsoft.com/windows/apps/develop/smart-app-control/code-signing-for-smart-app-control>

FocusForge does not attempt to bypass or weaken this policy. The production release phase must obtain trusted signing, sign all artifacts, timestamp signatures, and validate the signed installer on a clean Windows 11 machine with Smart App Control enabled.

The browser preview remains available for interface development, but blocking controls require the native Tauri dashboard and running service.
