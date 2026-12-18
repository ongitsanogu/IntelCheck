@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "WM=%WINDIR%\System32\WinMetadata"
set "OUT=..\Build"
if not exist "%OUT%" mkdir "%OUT%" || exit /b 1
if not defined IC_CC if exist "%ProgramFiles%\Windhawk\Compiler\bin\clang-20.exe" set "IC_CC=%ProgramFiles%\Windhawk\Compiler\bin\clang-20.exe"
if not defined IC_CC set "IC_CC=clang"
"%IC_CC%" --target=x86_64-w64-windows-gnu -Os -s -municode -mwindows Tray.c -o "%OUT%\IntelCheck.Tray.exe" -lshell32 -luser32 || exit /b 1
"%FX%\csc.exe" /nologo /out:"%OUT%\Assets.exe" Assets.cs || exit /b 1
"%OUT%\Assets.exe" || exit /b 1
set WPF=/r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\PresentationFramework.dll" /r:"%FX%\WPF\WindowsBase.dll" /r:System.Xaml.dll
set RT=/r:"%WM%\Windows.Foundation.winmd" /r:"%WM%\Windows.Security.winmd" /r:"%WM%\Windows.Storage.winmd" /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll
"%FX%\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /out:"%OUT%\IntelCheck.exe" /win32manifest:IntelCheck.manifest /win32icon:IntelCheck.ico /resource:"%OUT%\IntelCheck.g.resources" /resource:Privacy.txt,Privacy.txt /resource:UpdateKey.xml,UpdateKey.xml /resource:IanaTlds.txt,IanaTlds.txt %WPF% %RT% /r:System.Security.dll /r:System.Web.Extensions.dll Studio.cs ProfileVault.cs PrivateInput.cs Shell.cs Motion.cs ScanReport.cs Lifecycle.cs EmailAddress.cs Exposure.cs Recovery.cs Experience.cs Privacy.cs UpdateFeed.cs Updates.cs Hello.cs Version.cs || exit /b 1
call BuildSetup.cmd || exit /b 1
copy /y "IntelCheck.ico" "%OUT%\IntelCheck.ico" >nul || exit /b 1
"%FX%\csc.exe" /nologo /codepage:65001 /platform:x64 /out:"%OUT%\VerifyConnected.exe" /r:"%OUT%\IntelCheck.exe" %WPF% /r:System.Security.dll /r:System.Web.Extensions.dll ..\..\VerifyConnected.cs VerifyRelease.cs VerifyUpdates.cs || exit /b 1
echo Built IntelCheck in %OUT%
