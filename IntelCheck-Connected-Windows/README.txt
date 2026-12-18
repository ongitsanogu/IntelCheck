IntelCheck for Windows 3.2
Windows x64 • .NET Framework 4.8 • Windows 11 for the optional Windows Hello app lock

INSTALL OR UPDATE
Quit IntelCheck from the tray first. Run IntelCheck-Setup.exe. It contains the entire app and updates the per-user installation in %LOCALAPPDATA%\Programs\IntelCheck. It reuses your Windows-account-encrypted profile. Setup checks the existing version, stages files before replacement and rolls back if a replacement fails. It does not need admin rights or an update server.

From version 3.2, open Settings to check for updates or change automatic checks. Online mode checks GitHub daily while the window is open and unlocked. Choose Download and install to verify and launch setup. Local files mode pauses checks. Manual downloads are at https://github.com/ongitsanogu/IntelCheck/releases/latest.

For portable use, extract the ZIP and open IntelCheck.exe beside IntelCheck.Tray.exe. The installed and portable versions share the same user profile. Run just one version at a time. Update the installed version before using the portable version if you launch IntelCheck at sign-in.

Version 3.1 upgrades older profiles to AES-256-GCM on first open. Windows protects the encryption key for your account. Earlier versions cannot read the upgraded profile. Keep any external backups private. If IntelCheck cannot authenticate a file, it leaves it unchanged.

Archives marked "-unsigned" are development previews. They have no verified publisher signature. The SHA256SUMS file checks file integrity and does not verify the publisher.

FIRST CHECK
Enter an address you own on Overview and select Check my email. You can also choose Check a password instead. With an existing watchlist, use One-time scan. These checks do not save results. Choose Add to watchlist separately to save an email and start monitoring.

IntelCheck checks email format locally, including lengths, common punctuation, dot placement, domain labels and a bundled list of IANA domain endings. Aliases such as name+shopping@example.com and international domain names are supported. Quoted and non-ASCII mailbox names, address literals and private domain endings are outside this format. A valid format cannot tell you whether the mailbox exists or belongs to you. Invalid older addresses are paused and can be corrected in Watchlist.

SOURCES AND LIMITS
Settings switches between Online providers and Local files. Online mode sends the email address to XposedOrNot, the first five hexadecimal characters of a password hash to Pwned Passwords, and compares service domains locally against the public Have I Been Pwned catalog. Phone checks use local notices by default. An optional HIBP subscription key enables limited historical phone checks that send the full number. Use only data you own or may monitor.

In local mode, select a folder with UTF-8 .txt notices up to 2 MiB each or .sha1 files with one complete 40-digit hexadecimal fingerprint per line. Record provider notice in Findings also creates a local source. Source files are read in place. Local checks do not make online provider requests.

A clean check covers only the sources that responded. No coverage and unavailable checks are separate from a no-match result. Scan details shows individual outcomes. Retry failed checks retries only affected, enabled items. A service breach or local text mention does not establish personal exposure. Incident-wide data types describe the provider report, not individual proof.

FINDINGS AND PRIVACY
View details opens a report and recovery checklist. High priority flags known password matches and account reports mentioning passwords or selected financial or ID data. These are IntelCheck review priorities. A reviewed finding stays in the archive and can be reopened.

Privacy Center includes export, deletion, retention, privacy notice and the optional app lock. Reports are unencrypted. Keeping the app locked does not stop monitoring. Closing the window keeps the tray running. Quit from the tray stops background checks and automatic cleanup until the next launch. See Privacy.txt for a fuller description.

DATA SOURCES
XposedOrNot   https://xposedornot.com/api_doc
Have I Been Pwned   https://haveibeenpwned.com/API/v3
Have I Been Pwned breach data is summarized under CC BY 4.0   https://creativecommons.org/licenses/by/4.0/
IANA domain endings   https://data.iana.org/TLD/tlds-alpha-by-domain.txt
The free XposedOrNot endpoint is for personal, low-volume checking. Respect provider limits and terms. Commercial distribution requires a separate review of applicable plans and terms.
