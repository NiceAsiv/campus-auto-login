@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\src\portal.ps1" -Uninstall
pause
