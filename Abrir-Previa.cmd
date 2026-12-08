@echo off
setlocal
cd /d "%~dp0"
set "PS7=%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe"
if not exist "%PS7%" set "PS7=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not exist "%PS7%" set "PS7=pwsh.exe"
"%PS7%" -NoLogo -NoProfile -File "%~dp0Abrir-Previa.ps1" %*
if errorlevel 1 (
 pause
 exit /b 1
)
