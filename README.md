# IntelCheck for Windows

IntelCheck checks your email addresses, passwords, phone numbers and services for signs of data exposure. Run a one-time check or monitor a watchlist on a schedule. You can use online providers or search your own local files.

The [Windows source](IntelCheck-Connected-Windows/Source) builds IntelCheck 3.1. The packaging script creates a standalone installer and a portable ZIP in the local `dist` folder.

Version 3.1 migrates older Windows-protected profiles to [AES-256-GCM storage](IntelCheck-Connected-Windows/Source/ProfileVault.cs) on load. Per-save random keys are protected with Windows DPAPI for the current user. [Password input](IntelCheck-Connected-Windows/Source/PrivateInput.cs) uses WPF SecurePassword and clears temporary buffers. The SHA-1 fingerprint remains necessary for Pwned Passwords compatibility. Older builds cannot read the upgraded file. Use synthetic profiles for development.

- [Installation, supported input and coverage](IntelCheck-Connected-Windows/README.txt)
- [Privacy notice for the app and public distribution](IntelCheck-Connected-Windows/Source/Privacy.txt)
- [Email validation](IntelCheck-Connected-Windows/Source/EmailAddress.cs)
- [Result interpretation and provider responses](IntelCheck-Connected-Windows/Source/Exposure.cs)
- [Checklist and report export](IntelCheck-Connected-Windows/Source/Recovery.cs)
- [Retention and removal](IntelCheck-Connected-Windows/Source/Privacy.cs)

## Build and test

Use Windows x64, .NET Framework 4.8, Windows Runtime metadata and clang with the MinGW-w64 target. Set IC_CC to the full compiler path if clang is outside PATH. No additional services or account credentials are needed to run offline tests.

~~~powershell
Set-Location .\IntelCheck-Connected-Windows\Source
.\Build.cmd
Set-Location ..\Build
.\VerifySetup.exe
.\VerifyConnected.exe
~~~

Build outputs and screenshot fixtures go under IntelCheck-Connected-Windows\Build. The GUI suite [VerifyConnected.cs](VerifyConnected.cs) and [VerifyRelease.cs](IntelCheck-Connected-Windows/Source/VerifyRelease.cs) use isolated, synthetic profiles. Setup tests stage files and Start menu shortcuts in temporary folders. They leave the installed app and its profile alone. The tests never enroll or prompt for Windows Hello.

To run the additional network test explicitly, use VerifyConnected.exe --live from Build. This uses the documented XposedOrNot example test@example.com, a unique synthetic address at example.com, a public service catalog and a synthetic password hash prefix. It never uses a real phone number or subscription key. Test a real Hello challenge and the optional paid phone route separately on a supported test machine with a consenting account owner.

## Package

From the repository root, run the following in PowerShell.

~~~powershell
.\IntelCheck-Connected-Windows\Source\Package.ps1
~~~

Add -LiveTest to include the example network test. By default the preview is unsigned. For a signed build, supply -SigningThumbprint with a Windows code signing certificate from CurrentUser\My and -SignTool with the Windows SDK signtool.exe path if needed. The script signs the application and native tray before embedding them into setup, signs setup, checks timestamps and Authenticode status, runs the test suites, then verifies each archive entry against the exact built file. No certificate, password or key belongs in source control.

The installer updates the user-local files from its embedded payload. There is no remote update feed. A website, publisher identity and any commercial provider agreements are external to this workspace. Before publishing, verify signing, publish the privacy notice with publisher contact details, review applicable provider plans and confirm your hosted download checksums.

## Maintenance

Refresh IanaTlds.txt with the [IANA ASCII domain list](https://data.iana.org/TLD/tlds-alpha-by-domain.txt) before future builds. Verify the header, count and the IDN email tests. No runtime requests are made for this list. Increment [Version.cs](IntelCheck-Connected-Windows/Source/Version.cs) for a new release. Keep installer and app versions in sync. Rebuild the installer whenever a payload changes.

[Microsoft desktop Hello integration](https://learn.microsoft.com/en-us/uwp/api/windows.security.credentials.ui.userconsentverifier), [XposedOrNot API and limits](https://xposedornot.com/api_doc), [Have I Been Pwned API and attribution](https://haveibeenpwned.com/API/v3), [legacy phone coverage](https://support.haveibeenpwned.com/hc/en-au/articles/15540995196687-Is-it-still-possible-to-search-by-username-or-phone-number) and [recovery guidance](https://consumer.ftc.gov/consumer-alerts/2022/10/have-you-been-affected-data-breach-read).
