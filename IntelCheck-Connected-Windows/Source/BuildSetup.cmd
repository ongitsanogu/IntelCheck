@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "OUT=..\Build"
"%FX%\csc.exe" /nologo /codepage:65001 /target:winexe /out:"%OUT%\IntelCheck-Setup.exe" /win32icon:IntelCheck.ico /r:Microsoft.CSharp.dll /resource:"%OUT%\IntelCheck.exe",IntelCheck.exe /resource:"%OUT%\IntelCheck.Tray.exe",IntelCheck.Tray.exe /resource:IntelCheck.ico,IntelCheck.Orbit.2.ico /resource:Privacy.txt,Privacy.txt Setup.cs Version.cs || exit /b 1
"%FX%\csc.exe" /nologo /codepage:65001 /out:"%OUT%\VerifySetup.exe" /r:"%OUT%\IntelCheck-Setup.exe" VerifySetup.cs || exit /b 1
