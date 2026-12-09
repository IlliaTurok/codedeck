@echo off
rem Builds CodeDeck.exe from CodeDeck.cs with the C# compiler that
rem ships with Windows (.NET Framework 4.x). No SDK needed.
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo csc.exe from .NET Framework 4 was not found.
  exit /b 1
)
set FLAGS=/nologo /target:winexe /codepage:65001 /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll

rem The app draws its own icon. Without app.ico: build, export the icon, build again.
if exist app.ico goto build
"%CSC%" %FLAGS% /out:CodeDeck.exe CodeDeck.cs
if errorlevel 1 exit /b 1
start "" /wait CodeDeck.exe --export-icon app.ico
if not exist app.ico exit /b 1

:build
"%CSC%" %FLAGS% /win32icon:app.ico /out:CodeDeck.exe CodeDeck.cs
exit /b %errorlevel%
