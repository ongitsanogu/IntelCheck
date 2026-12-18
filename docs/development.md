# Testing and releases

Build outputs and screenshot fixtures go under IntelCheck-Connected-Windows\Build. The GUI suite [VerifyConnected.cs](../VerifyConnected.cs) and [VerifyRelease.cs](../IntelCheck-Connected-Windows/Source/VerifyRelease.cs) use isolated, synthetic profiles. Setup tests stage files and Start menu shortcuts in temporary folders. They leave the installed app and its profile alone. The tests never enroll or prompt for Windows Hello.

To run the additional network test explicitly, use VerifyConnected.exe --live from Build. This uses the documented XposedOrNot example test@example.com, a unique synthetic address at example.com, a public service catalog and a synthetic password hash prefix. It never uses a real phone number or subscription key. Test a real Hello challenge and the optional paid phone route separately on a supported test machine with a consenting account owner.

## Package

From the repository root, run the following in PowerShell.

~~~powershell
.\IntelCheck-Connected-Windows\Source\Package.ps1
~~~

Add -LiveTest to include the example network test. By default the preview is unsigned. For a signed build, supply -SigningThumbprint with a Windows code signing certificate from CurrentUser\My and -SignTool with the Windows SDK signtool.exe path if needed. The script signs the application and native tray before embedding them into setup, signs setup, checks timestamps and Authenticode status, runs the test suites, then verifies each archive entry against the exact built file. No certificate, password or key belongs in source control.

## Publish an update

1. Increment the first three components in `Version.cs` and keep the fourth at zero. Run `Package.ps1` and review the tests. Use the final packaged installer, including any Authenticode signature, for all remaining steps.
2. Run the signing command below under the Windows account that holds the original IntelCheck update key. Adjust the folder for the new version.

~~~powershell
.\IntelCheck-Connected-Windows\Source\SignUpdate.ps1 -Installer .\dist\IntelCheck-Windows-3.2.0-unsigned\IntelCheck-Setup.exe
~~~

3. Draft a stable GitHub release tagged `vX.Y.Z` on the tested commit. Include the exact HTML comment printed by the signing command in the Markdown release notes. Attach the same **IntelCheck-Setup.exe**, compare GitHub's SHA-256 digest with the packaged file, and publish as latest.
4. Run `.\IntelCheck-Connected-Windows\Build\VerifyConnected.exe --verify-update` from the same build. This checks the public feed, verifies the signed release, downloads the installer into memory and checks that tampering fails. It never launches setup.

The [GitHub releases API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release) provides the version tag, release notes and asset digest. The app checks the [RSA signature](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.rsacryptoserviceprovider.verifydata?view=netframework-4.8.1) over the exact filename, tag and lowercase SHA-256 hash, separated by LF, with no final newline. It then checks the downloaded bytes. This signature is separate from Windows Authenticode.

The private key is non-exportable and belongs to the original Windows user on the release machine under the CNG name `IntelCheck.UpdateSigning.v1`. Only the public key in `UpdateKey.xml` is distributed. Ordinary builds and tests need no private key. Keep access to that account and machine. To change keys, distribute a build containing the new public key signed with the old key before retiring it. If the key is lost, existing users will need to install a new trusted build manually. The signing script's `-Initialize` option is for starting a separate release channel with a new key only.

## Maintenance

Refresh IanaTlds.txt with the [IANA ASCII domain list](https://data.iana.org/TLD/tlds-alpha-by-domain.txt) before future builds. Verify the header, count and the IDN email tests. No runtime requests are made for this list. Increment [Version.cs](../IntelCheck-Connected-Windows/Source/Version.cs) for a new release. Keep installer and app versions in sync. Rebuild the installer whenever a payload changes.

[Microsoft desktop Hello integration](https://learn.microsoft.com/en-us/uwp/api/windows.security.credentials.ui.userconsentverifier), [XposedOrNot API and limits](https://xposedornot.com/api_doc), [Have I Been Pwned API and attribution](https://haveibeenpwned.com/API/v3), [legacy phone coverage](https://support.haveibeenpwned.com/hc/en-au/articles/15540995196687-Is-it-still-possible-to-search-by-username-or-phone-number) and [recovery guidance](https://consumer.ftc.gov/consumer-alerts/2022/10/have-you-been-affected-data-breach-read).
