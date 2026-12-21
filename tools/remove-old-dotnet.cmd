@echo off
REM Right-click > "Run as administrator" (or run via elevation prompt):
REM removes .NET SDK/runtime products older than 11, keeping 11.x.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0remove-old-dotnet.ps1"
pause
