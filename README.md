# IntelCheck for Windows

Check an email address or password for known leaks, or monitor a watchlist of addresses, passwords, phone numbers and services. Review findings and track recovery steps in one place.

## Download and install

The easiest way to get IntelCheck is to **[download IntelCheck-Setup.exe](https://github.com/ongitsanogu/IntelCheck/releases/latest/download/IntelCheck-Setup.exe)**. You only need this one file.

1. Open **IntelCheck-Setup.exe** and confirm the installation. If an older version is running, choose **Quit** from its tray menu first.
2. IntelCheck opens automatically. You can find it again in the Windows Start menu.

Requires 64-bit Windows and .NET Framework 4.8. The installer is unsigned, so Windows may show an unknown publisher warning. The [latest release](https://github.com/ongitsanogu/IntelCheck/releases/latest) includes the installer checksum and release notes.

[All releases](https://github.com/ongitsanogu/IntelCheck/releases) · [Build from source](#build-from-source) · [Privacy notice](IntelCheck-Connected-Windows/Source/Privacy.txt)

## Preview

![IntelCheck showing three sample findings, scan coverage and a watchlist on the Overview screen](docs/intelcheck.png)

*The dashboard above uses sample data.*

## Updates

Starting with **3.2**, IntelCheck checks GitHub once a day while the app window is open and unlocked in online mode. Open **Settings** to check manually, turn off automatic checks, or choose **Download and install** when a new version is available. IntelCheck verifies the release signature and installer checksum before opening setup. Confirm in setup to finish and keep your watchlist.

If you're running **3.1 or earlier**, [install the latest version](https://github.com/ongitsanogu/IntelCheck/releases/latest) once to get the updater. **Local files** mode pauses update checks. You can always use the release page for manual downloads.

## Before your first check

- Online email checks send the full address to XposedOrNot. Password checks send only the first five characters of a SHA-1 hash to Pwned Passwords.
- To keep checks on your device, choose **Settings → Scan sources → Local files** before entering data. [See supported files and coverage](IntelCheck-Connected-Windows/README.txt).
- One-time results stay out of your watchlist and history. IntelCheck encrypts the saved profile with AES-256-GCM and protects the key with Windows DPAPI. Windows Hello app lock is optional on supported Windows 11 devices.

## Build from source

Prefer to compile IntelCheck yourself? [Download the full source ZIP](https://github.com/ongitsanogu/IntelCheck/archive/refs/heads/main.zip) and extract it, or clone the repository.

```powershell
git clone https://github.com/ongitsanogu/IntelCheck.git
Set-Location IntelCheck
```

Use Windows x64 with .NET Framework 4.8, Windows Runtime metadata and Clang targeting MinGW-w64. Set `IC_CC` to the compiler's full path if it isn't on PATH. From the repository root, run these commands in PowerShell.

```powershell
Set-Location .\IntelCheck-Connected-Windows\Source
.\Build.cmd
Set-Location ..\Build
.\VerifySetup.exe
.\VerifyConnected.exe
```

The build creates `IntelCheck.exe`, its companion `IntelCheck.Tray.exe` and the standalone `IntelCheck-Setup.exe` in `IntelCheck-Connected-Windows\Build`.

[Testing, packaging and publishing updates](docs/development.md) · [Browse the Windows source](IntelCheck-Connected-Windows/Source)
