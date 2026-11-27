# Release checklist

1. Run CI and all security audits from a clean checkout.
2. Build the service, native host, extension, and Tauri desktop shell on an isolated Windows runner.
3. Sign every `.exe`, `.dll`, `.msi`, and updater artifact with the organization Authenticode certificate and RFC 3161 timestamping.
4. Verify signatures with `Get-AuthenticodeSignature` and `signtool verify /pa /all /v`.
5. Submit the MV3 extension to Chrome Web Store and Microsoft Edge Add-ons, then place the assigned extension ID in the native-host installer manifest.
   Configure the GitHub repository variables `CHROME_EXTENSION_ID` and `EDGE_EXTENSION_ID`; the release workflow uses them to build the managed MSI and browser force-install policies.
6. Install on clean Windows 10 and Windows 11 virtual machines with Smart App Control enabled; test install, restart, service recovery, Chrome, Edge, Locked Mode, and uninstall.
7. Publish hashes and a signed release manifest. Release automation must remain draft-only until signing and clean-machine testing pass.

The repository never stores the code-signing certificate, private updater key, or browser-store credentials. Those are release-system secrets.
