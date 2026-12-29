@echo off
rem Build the portable Windows ZIP and the MSI installer.
pwsh.exe -NoProfile -File "%~dp0scripts\release\build-windows.ps1" %*
exit /b %errorlevel%
