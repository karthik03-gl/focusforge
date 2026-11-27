# Managed browser deployment

FocusForge uses two complementary website-enforcement layers:

- The installed Windows service applies active **domain** block rules through a marker-scoped section of the Windows hosts file. This affects Chrome, Edge, Firefox, Brave, Opera, and other software that uses normal Windows name resolution.
- The browser extension supplies URL-prefix and wildcard rules, the FocusForge block page, YouTube Study Mode, viewing-time limits, and browser usage reporting.

## Store publication is required

Before producing a public MSI, publish the MV3 extension in both the Chrome Web Store and Microsoft Edge Add-ons. Record the stable 32-character ID assigned by each store. Windows Chrome does not silently install a local unpacked extension for ordinary users, and Edge limits unmanaged force installation to store-listed extensions.

Build the installer from an elevated or CI PowerShell environment:

```powershell
.\scripts\Build-Installer.ps1 `
  -ChromeExtensionId 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa' `
  -EdgeExtensionId 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb'
```

The MSI writes its own value (`1000`) under these machine policies:

```text
HKLM\Software\Policies\Google\Chrome\ExtensionInstallForcelist
HKLM\Software\Policies\Microsoft\Edge\ExtensionInstallForcelist
```

The policy values point to the official Chrome and Edge store update services. Browsers install the extensions after a policy refresh or restart. The MSI also installs a native-host manifest that allows both store IDs. Uninstall removes the FocusForge policy values and native-host registration.

For development or an existing non-MSI service installation, apply the same policies from an elevated PowerShell terminal:

```powershell
.\scripts\Install-BrowserPolicies.ps1 `
  -ChromeExtensionId 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa' `
  -EdgeExtensionId 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb'
```

Remove those standalone policies with `scripts\Uninstall-BrowserPolicies.ps1`.

## Coverage and limitations

Domain rules apply only while a focus session or 24/7 protection is active. The service preserves non-FocusForge hosts entries, writes a recovery copy at `%ProgramData%\FocusForge\hosts.before-focusforge`, and removes its managed section during clean shutdown.

Hosts-file enforcement cannot match HTTPS paths and cannot guarantee every possible subdomain. Applications that connect directly to an IP address or use an isolated VPN/proxy resolver can bypass it. Tamper-resistant network enforcement requires a separately reviewed and signed Windows Filtering Platform driver.

Firefox receives device-wide domain enforcement without an extension. Advanced Firefox URL and page controls require a separately tested and Mozilla-signed WebExtension; the Chromium store package must not be represented as Firefox-supported until that work is completed.
